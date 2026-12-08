"""Check the shipped APK/RPK identity and exercise the real Java/JS protocol implementations."""
from pathlib import Path
import hashlib,json,re,subprocess,sys,zipfile
from verify_rpk import verify
from build_band import source_digest,OUTPUT
from versioning import validate
ROOT=Path(__file__).resolve().parents[1]
def run(args):return subprocess.run([str(x) for x in args],cwd=ROOT,check=True,capture_output=True,encoding='utf-8',errors='replace').stdout
def main():
    sys.stdout.reconfigure(encoding='utf-8')
    version,code=validate()
    jdk=next((ROOT/'.tools/jdk').glob('*/bin/java.exe')).parent
    tools=next((ROOT/'.tools/build-tools').rglob('aapt2.exe')).parent
    target=ROOT/'android/build/band-tests';target.mkdir(parents=True,exist_ok=True)
    fixture=target/'fixtures.jsonl'
    print(run([jdk/'javac.exe','--release','8','-encoding','UTF-8','-d',target,ROOT/'android/java/local/codexmeter/BandPacket.java',ROOT/'android/java/local/codexmeter/BandDelivery.java',ROOT/'tests/band/BandContractTest.java']))
    java_result=run([jdk/'java.exe','-cp',target,'local.codexmeter.BandContractTest',fixture]).strip();print(java_result)
    js_result=run(['node',ROOT/'tests/band/protocol.test.cjs',fixture]).strip();print(js_result)
    apk=OUTPUT/'CodexMeter-Android.apk';rpk=OUTPUT/'CodexMeter-Band.rpk'
    build=json.loads((OUTPUT/'band-build.json').read_text(encoding='utf-8'))
    if build.get('version')!=version or build['sourceSha256']!=source_digest() or build['apkSha256']!=hashlib.sha256(apk.read_bytes()).hexdigest() or build['rpkSha256']!=hashlib.sha256(rpk.read_bytes()).hexdigest():raise AssertionError('Artifacts do not match current release source; run build_band.py')
    signatures=run([jdk/'java.exe','-jar',tools/'lib/apksigner.jar','verify','--verbose','--print-certs',apk])
    digest=next(line.split(': ',1)[1].strip() for line in signatures.splitlines()if 'certificate SHA-256 digest:'in line)
    rpk_raw=rpk.read_bytes();rpk_cert=verify(rpk_raw)
    if digest!=rpk_cert:raise AssertionError('APK/RPK signing certificate mismatch')
    damaged=bytearray(rpk_raw);damaged[40]^=1
    try:verify(damaged)
    except Exception:pass
    else:raise AssertionError('Tampered RPK accepted')
    print('PASS: APK signature, RPK RSA signature/content digest, identical signing certificates, tamper rejection')
    with zipfile.ZipFile(rpk)as z:
        manifest=json.loads(z.read('manifest.json'))
        if manifest['package']!='local.codexmeter':raise AssertionError('RPK package mismatch')
        if manifest.get('versionName')!=version or manifest.get('versionCode')!=code:raise AssertionError('RPK version mismatch')
        if any('private' in f.lower() or f.endswith(('.pem','.keystore','.pfx')) for f in z.namelist()):raise AssertionError('Unexpected key file in RPK')
        if any(any(label in z.read(f).decode('utf-8','ignore') for label in ('演示 CODEX','SIM DEMO')) for f in z.namelist()if f.endswith('.js')):raise AssertionError('Preview fixture entered release RPK')
    badging=run([tools/'aapt2.exe','dump','badging',apk])
    if "name='local.codexmeter'"not in badging or f"versionName='{version}'"not in badging or f"versionCode='{code}'"not in badging:raise AssertionError('APK identity/version mismatch')
    with zipfile.ZipFile(apk)as z:
        dex=z.read('classes.dex')
        for name in (b'BandBridge',b'BandActivity',b'BandDelivery',b'com/xiaomi/xms/wearable'):
            if name not in dex:raise AssertionError('Missing bridge/SDK code: '+str(name))
    print('PASS: package identity, required bridge code, SDK inclusion and no key files')
    result={'version':version,'versionCode':code,'apk':hashlib.sha256(apk.read_bytes()).hexdigest(),'rpk':hashlib.sha256(rpk_raw).hexdigest(),'certificateSha256':rpk_cert,'javaChecks':int(re.search(r'PASS: (\d+)',java_result).group(1)),'jsGroups':int(re.search(r'PASS: (\d+) JavaScript',js_result).group(1)),'hardwareVerified':False}
    (OUTPUT/'band-validation.json').write_text(json.dumps(result,indent=2),encoding='utf-8')
if __name__=='__main__':main()
