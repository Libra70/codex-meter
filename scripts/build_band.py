"""Build both signed artifacts and reject false-success CLI exits or stale RPKs."""
from pathlib import Path
import shutil,subprocess,json,sys,hashlib
from datetime import datetime,timezone
from versioning import validate
ROOT=Path(__file__).resolve().parents[1]
OUTPUT=ROOT/'dist'/'构建文件'

def source_digest():
    files=[]
    for name in ('android/java','android/res','wearable/vela/src'):
        files.extend(p for p in (ROOT/name).rglob('*')if p.is_file())
    files.extend(ROOT/name for name in ('Directory.Build.props','android/AndroidManifest.xml','wearable/vela/package.json','wearable/vela/package-lock.json','scripts/build_android.py','scripts/prepare_signing.py','scripts/prepare_xiaomi.py','scripts/build_band.py','scripts/versioning.py','scripts/generate_band_assets.ps1','scripts/generate_band_view.py'))
    digest=hashlib.sha256()
    for file in sorted(files):digest.update(file.relative_to(ROOT).as_posix().encode('utf-8')+b'\0'+hashlib.sha256(file.read_bytes()).digest())
    return digest.hexdigest()

def main():
    sys.stdout.reconfigure(encoding='utf-8')
    version,_=validate()
    subprocess.run([sys.executable,str(ROOT/'scripts/generate_band_view.py')],cwd=ROOT,check=True)
    subprocess.run(['powershell','-NoProfile','-ExecutionPolicy','Bypass','-File',str(ROOT/'scripts/generate_band_assets.ps1')],cwd=ROOT,check=True)
    from prepare_xiaomi import main as prepare
    prepare()
    subprocess.run([sys.executable,str(ROOT/'scripts/build_android.py')],cwd=ROOT,check=True)
    project=ROOT/'wearable/vela'
    if not (project/'node_modules/.bin/aiot.cmd').exists():subprocess.run(['npm.cmd','ci','--ignore-scripts','--no-audit','--no-fund'],cwd=project,check=True)
    # aiot 2.0.5 cannot replace an existing build directory on Windows and still exits 0 on failure.
    for folder in (project/'build',project/'dist',ROOT/'wearable/.temp_vela'):
        resolved=folder.resolve()
        if not resolved.is_relative_to(ROOT.resolve()) or resolved.name not in ('build','dist','.temp_vela'):raise ValueError('Unsafe generated output path')
        if folder.exists():shutil.rmtree(folder)
    result=subprocess.run(['npm.cmd','run','release'],cwd=project,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,encoding='utf-8',errors='replace')
    print(result.stdout)
    manifest=json.loads((project/'src/manifest.json').read_text(encoding='utf-8'))
    rpk=project/'dist'/f"{manifest['package']}.release.{manifest['versionName']}.rpk"
    if result.returncode or 'build error' in result.stdout or not rpk.exists():raise RuntimeError('RPK build failed')
    OUTPUT.mkdir(parents=True,exist_ok=True)
    shutil.copy2(rpk,OUTPUT/'CodexMeter-Band.rpk')
    state={'version':version,'builtAtUtc':datetime.now(timezone.utc).isoformat(),'sourceSha256':source_digest(),
           'apkSha256':hashlib.sha256((OUTPUT/'CodexMeter-Android.apk').read_bytes()).hexdigest(),
           'rpkSha256':hashlib.sha256((OUTPUT/'CodexMeter-Band.rpk').read_bytes()).hexdigest()}
    (OUTPUT/'band-build.json').write_text(json.dumps(state,indent=2),encoding='utf-8')
    print('Signed APK and RPK built. Run scripts/test_band.py before distribution.')
if __name__=='__main__':main()
