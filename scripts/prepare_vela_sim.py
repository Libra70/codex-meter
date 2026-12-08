"""Download Xiaomi's versioned Windows simulator without installing drivers or changing PATH."""
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor
import hashlib,json,urllib.request,zipfile
ROOT=Path(__file__).resolve().parents[1]
BASE='https://vela-ide.cnbj3-fusion.mi-fds.com/vela-ide/'
PARTS={
    'emulator':('emulator/v0.1.0/windows-x86_64.zip','emulator'),
    'image':('system-images/vela-watch-5.0/20250716/vela-watch-5.0.zip','system-images/vela-watch-5.0'),
    'skins':('skins/v0.0.10/skins.zip','skins'),
    'qa':('qa/v0.0.1/qa.zip','qa')}

def main():
    root=ROOT/'.tools/vela-sim';cache=root/'downloads';cache.mkdir(parents=True,exist_ok=True)
    def prepare(item):
        name,(url,target)=item;archive=cache/(name+'.zip');destination=root/'sdk'/target
        if not archive.exists():
            partial=archive.with_suffix('.partial');print('Downloading '+name,flush=True)
            with urllib.request.urlopen(BASE+url,timeout=60)as response,partial.open('wb')as out:
                while chunk:=response.read(1024*1024):out.write(chunk)
            partial.replace(archive)
        if not destination.exists():
            with zipfile.ZipFile(archive)as z:
                bad=z.testzip()
                if bad:raise RuntimeError('Invalid simulator archive: '+str(bad))
                # Refuse path traversal before extracting vendor archives.
                for entry in z.infolist():
                    if not (destination/entry.filename).resolve().is_relative_to(destination.resolve()):raise ValueError('Unsafe archive path')
                destination.mkdir(parents=True,exist_ok=True);z.extractall(destination)
        result={'url':BASE+url,'bytes':archive.stat().st_size,'sha256':hashlib.sha256(archive.read_bytes()).hexdigest()}
        print('Ready '+name+' '+str(result['bytes'])+' bytes',flush=True);return name,result
    with ThreadPoolExecutor(max_workers=4)as pool:results=dict(pool.map(prepare,PARTS.items()))
    (root/'downloads.json').write_text(json.dumps(results,indent=2),encoding='utf-8')
    print('Simulator resources ready inside .tools/vela-sim',flush=True)
if __name__=='__main__':main()
