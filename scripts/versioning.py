"""One release version, with monotonically increasing Android and Vela version codes."""
from pathlib import Path
import json,re,sys,xml.etree.ElementTree as ET

ROOT=Path(__file__).resolve().parents[1]

def release():
    version=ET.parse(ROOT/'Directory.Build.props').getroot().findtext('./PropertyGroup/Version')
    match=re.fullmatch(r'(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)',version or '')
    if not match:raise ValueError('Release version must be major.minor.patch')
    major,minor,patch=map(int,match.groups())
    if major>2000 or minor>999 or patch>999:raise ValueError('Version component exceeds the version-code range')
    code=major*1_000_000+minor*1_000+patch
    if code<1 or code>2_100_000_000:raise ValueError('Version code is outside Android limits')
    return version,code

def validate():
    version,code=release()
    manifest=ET.parse(ROOT/'android/AndroidManifest.xml').getroot()
    ns='{http://schemas.android.com/apk/res/android}'
    if manifest.get(ns+'versionName')!=version or manifest.get(ns+'versionCode')!=str(code):raise ValueError('Android version differs; run python scripts/versioning.py --sync')
    vela=json.loads((ROOT/'wearable/vela/src/manifest.json').read_text(encoding='utf-8'))
    if vela.get('versionName')!=version or vela.get('versionCode')!=code:raise ValueError('Band version differs; run python scripts/versioning.py --sync')
    package=json.loads((ROOT/'wearable/vela/package.json').read_text(encoding='utf-8'))
    lock=json.loads((ROOT/'wearable/vela/package-lock.json').read_text(encoding='utf-8'))
    if package.get('version')!=version or lock.get('version')!=version or lock.get('packages',{}).get('',{}).get('version')!=version:raise ValueError('Band build version differs; run python scripts/versioning.py --sync')
    return version,code

def replace_version(file,pattern,replacement,count):
    path=ROOT/file
    content=path.read_text(encoding='utf-8')
    updated,n=re.subn(pattern,lambda match:match.group(1)+str(replacement)+match.group(2),content,count=count)
    if n!=count:raise ValueError('Unexpected version format: '+str(file))
    path.write_text(updated,encoding='utf-8',newline='\n')

def synchronize():
    version,code=release()
    ns='{http://schemas.android.com/apk/res/android}'
    android=ET.parse(ROOT/'android/AndroidManifest.xml').getroot()
    vela=json.loads((ROOT/'wearable/vela/src/manifest.json').read_text(encoding='utf-8'))
    if int(android.get(ns+'versionCode','0'))>code or int(vela.get('versionCode',0))>code:
        raise ValueError('Refusing to lower installed-app version codes')
    replace_version('android/AndroidManifest.xml',r'(android:versionName=")[^"]*(")',version,1)
    replace_version('android/AndroidManifest.xml',r'(android:versionCode=")\d+(")',code,1)
    replace_version('wearable/vela/src/manifest.json',r'("versionName"\s*:\s*")[^"]*(")',version,1)
    replace_version('wearable/vela/src/manifest.json',r'("versionCode"\s*:\s*)\d+(\s*[,}])',code,1)
    replace_version('wearable/vela/package.json',r'("version"\s*:\s*")[^"]*(")',version,1)
    replace_version('wearable/vela/package-lock.json',r'("version"\s*:\s*")[^"]*(")',version,2)
    validate()

if __name__=='__main__':
    if sys.argv[1:] == ['--sync']:synchronize()
    elif sys.argv[1:] not in ([],['--check']):raise SystemExit('Usage: versioning.py [--sync|--check]')
    version,code=validate()
    print('Unified version '+version+'; Android/Vela versionCode '+str(code))
