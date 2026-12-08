"""Download isolated official Android/JDK tools; no system installation or PATH changes."""
from pathlib import Path
import concurrent.futures, hashlib, urllib.request, zipfile, xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT / '.tools'
TOOLS.mkdir(exist_ok=True)

def install(name, url, digest, algorithm, dest):
    target = TOOLS / dest
    if (target / '.ready').exists():
        print(name + ' already available', flush=True)
        return
    archive = TOOLS / (name + '.zip')
    if not archive.exists():
        print('Downloading ' + name, flush=True)
        urllib.request.urlretrieve(url, archive)
    h = hashlib.new(algorithm)
    with archive.open('rb') as f:
        for block in iter(lambda: f.read(1024*1024), b''): h.update(block)
    if h.hexdigest().lower() != digest.lower():
        raise RuntimeError(name + ' checksum mismatch; remove the incomplete .zip and retry')
    target.mkdir(exist_ok=True, parents=True)
    with zipfile.ZipFile(archive) as z:
        # All archives are official packages; still reject traversal entries.
        for n in z.namelist():
            if not (target / n).resolve().is_relative_to(target.resolve()): raise ValueError('Invalid archive path')
        z.extractall(target)
    (target / '.ready').write_text('ok')
    print(name + ' ready', flush=True)

def main():
    repo = ET.fromstring(urllib.request.urlopen('https://dl.google.com/android/repository/repository2-3.xml', timeout=40).read())
    jobs=[]
    packages={'platforms;android-35':'platform','build-tools;35.0.0':'build-tools','platform-tools':'platform-tools'}
    for package in repo.findall('remotePackage'):
        path=package.attrib['path']
        if path not in packages: continue
        for a in package.findall('.//archive'):
            if a.findtext('host-os') not in (None, 'windows'): continue
            c=a.find('complete')
            jobs.append((packages[path], 'https://dl.google.com/android/repository/'+c.findtext('url'), c.findtext('checksum'), 'sha1', packages[path]))
    jdk='https://aka.ms/download-jdk/microsoft-jdk-17.0.21.0.2-windows-x64.zip'
    checksum=urllib.request.urlopen(jdk+'.sha256sum.txt',timeout=40).read().decode().split()[0]
    jobs.append(('jdk',jdk,checksum,'sha256','jdk'))
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        for result in pool.map(lambda a: install(*a),jobs): pass
    print('Android build tools ready.',flush=True)

if __name__=='__main__': main()
