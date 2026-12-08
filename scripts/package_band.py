"""Package only validated public artifacts, guides and simulator images; no signing or pairing data."""
from pathlib import Path
import hashlib,json,shutil,subprocess,sys,zipfile
from versioning import validate
from build_band import OUTPUT
ROOT=Path(__file__).resolve().parents[1]
def main():
    sys.stdout.reconfigure(encoding='utf-8')
    subprocess.run([sys.executable,str(ROOT/'scripts/test_band.py')],cwd=ROOT,check=True)
    version,_=validate();name='CodexMeter-XiaomiBand-v'+version
    files={
      'CodexMeter-Android.apk':OUTPUT/'CodexMeter-Android.apk',
      'CodexMeter-Band.rpk':OUTPUT/'CodexMeter-Band.rpk',
      'band-validation.json':OUTPUT/'band-validation.json',
      'band-build.json':OUTPUT/'band-build.json',
      'deploy_band.ps1':ROOT/'scripts/deploy_band.ps1',
      '使用说明.txt':ROOT/'docs/band/使用说明.md'}
    for filename in ('PLAN.md','RESEARCH.md','DESIGN.md','REVIEW.md','THIRD_PARTY_NOTICES.md','simulator-band9-demo.png','simulator-pro-demo.png','simulator-cache-demo.png'):
        files['docs/'+filename]=ROOT/'docs/band'/filename
    stage=OUTPUT/'band'/name;stage.mkdir(parents=True,exist_ok=True)
    for relative,source in files.items():
        target=stage/relative;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(source,target)
    checksum=''.join(hashlib.sha256((stage/relative).read_bytes()).hexdigest()+'  '+relative+'\n' for relative in sorted(files))
    (stage/'SHA256.txt').write_text(checksum,encoding='utf-8')
    names=sorted([*files,'SHA256.txt']);archive=OUTPUT/(name+'.zip')
    with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED,compresslevel=9)as z:
        for relative in names:z.write(stage/relative,relative)
    with zipfile.ZipFile(archive)as z:
        if sorted(z.namelist())!=names or z.testzip():raise AssertionError('Archive content mismatch')
        for relative,source in files.items():
            if hashlib.sha256(z.read(relative)).digest()!=hashlib.sha256(source.read_bytes()).digest():raise AssertionError('Archive file mismatch: '+relative)
    digest=hashlib.sha256(archive.read_bytes()).hexdigest()
    archive.with_suffix('.zip.sha256.txt').write_text(digest+'  '+archive.name+'\n',encoding='utf-8')
    print('Validated band bundle: '+str(archive)+' ('+str(archive.stat().st_size)+' bytes)')
if __name__=='__main__':main()
