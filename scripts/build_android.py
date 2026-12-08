"""Build the native Android app and its official Xiaomi wearable bridge."""
from pathlib import Path
import os, shutil, subprocess, sys, zipfile

ROOT=Path(__file__).resolve().parents[1]
TOOLS=ROOT/'.tools'
BUILD=ROOT/'android'/'build'
def run(args,env=None):
    # aapt2 on Windows does not consistently decode non-ASCII absolute paths.
    # Run in the project root and pass ASCII relative paths to native tools.
    normalized=[str(a.relative_to(ROOT)) if isinstance(a,Path) and a.is_absolute() and a.is_relative_to(ROOT) else str(a) for a in args]
    subprocess.run(normalized,check=True,cwd=ROOT,env=env)

def main():
    sys.stdout.reconfigure(encoding='utf-8')
    from versioning import validate
    validate()
    jdk=next((TOOLS/'jdk').glob('*/bin/java.exe'),None)
    if not jdk: raise SystemExit('Run python scripts/prepare_android.py first')
    java=jdk; jdkroot=jdk.parent.parent
    aapt=next((TOOLS/'build-tools').rglob('aapt2.exe'))
    tools=aapt.parent
    androidjar=next((TOOLS/'platform').rglob('android.jar'))
    sdk=TOOLS/'xiaomi-official/sdk/classes.jar'
    if not sdk.exists():raise SystemExit('Run python scripts/prepare_xiaomi.py first')
    BUILD.mkdir(parents=True,exist_ok=True)
    gen=BUILD/'generated';classes=BUILD/'classes';dex=BUILD/'dex'
    for folder in (gen,classes,dex):
        if not folder.resolve().is_relative_to(ROOT.resolve()):raise ValueError('Unsafe generated output path')
        if folder.exists():shutil.rmtree(folder)
        folder.mkdir()
    resources=BUILD/'resources.zip';unsigned=BUILD/'unsigned.apk'
    run([aapt,'compile','--dir',ROOT/'android/res','-o',resources])
    run([aapt,'link','-o',unsigned,'--manifest',ROOT/'android/AndroidManifest.xml','-I',androidjar,'--java',gen,'--min-sdk-version','26','--target-sdk-version','35',resources])
    sources=list((ROOT/'android/java').rglob('*.java'))+list(gen.rglob('*.java'))
    classpath=os.pathsep.join(str(p.relative_to(ROOT)) for p in (androidjar,sdk))
    run([jdkroot/'bin/javac.exe','--release','8','-encoding','UTF-8','-classpath',classpath,'-d',classes,*sources])
    classfiles=list(classes.rglob('*.class'))
    run([java,'-cp',tools/'lib/d8.jar','com.android.tools.r8.D8','--release','--min-api','26','--lib',androidjar,'--output',dex,sdk,*classfiles])
    with zipfile.ZipFile(unsigned,'a',zipfile.ZIP_DEFLATED) as z:
        for file in dex.glob('*.dex'): z.write(file,file.name)
    aligned=BUILD/'aligned.apk'
    run([tools/'zipalign.exe','-f','-p','4',unsigned,aligned])
    from prepare_signing import ensure_signing_key
    key,passfile=ensure_signing_key()
    env=os.environ.copy();env['METER_KEY_PASSWORD']=passfile.read_text().strip()
    out=ROOT/'dist'/'构建文件';out.mkdir(parents=True,exist_ok=True)
    apk=out/'CodexMeter-Android.apk'
    run([java,'-jar',tools/'lib/apksigner.jar','sign','--ks',key,'--ks-key-alias','meter','--ks-pass','env:METER_KEY_PASSWORD','--key-pass','env:METER_KEY_PASSWORD','--out',apk,aligned],env)
    run([java,'-jar',tools/'lib/apksigner.jar','verify','--verbose',apk])
    run([aapt,'dump','badging',apk])
    print('Built: '+str(apk))
if __name__=='__main__': main()
