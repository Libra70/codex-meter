"""Exercise the signed release on the isolated official Vela emulator."""
from pathlib import Path
import argparse,hashlib,json,subprocess,time
from PIL import Image
from band_input import ROOT,command,gesture

OUT=ROOT/'research/native-check'
REPORT={'hardwareVerified':False,'checks':[]}

def capture(name):
    path=OUT/(name+'.png')
    subprocess.run(['node',str(ROOT/'scripts/band_capture.cjs'),str(path)],cwd=ROOT,check=True,capture_output=True,timeout=10)
    with Image.open(path) as picture:
        rgb=picture.convert('RGB');pixels=list(rgb.getdata())
    cyan=sum(g>140 and b>140 and r<90 for r,g,b in pixels)
    return path,cyan

def expect_screen(name,details):
    deadline=time.monotonic()+8
    while True:
        path,cyan=capture(name)
        if path.stat().st_size>3000 and (cyan==0 if details else cyan>10):
            if not details:
                with Image.open(path) as picture:
                    rgb=picture.convert('RGB');w,h=rgb.size
                    track=[(x,y) for y in range(h) for x in range(w) if (lambda r,g,b:(r>=50 and g>=25 and b<40 and r>g*1.5) or (r<50 and g>=60 and b>=65))(*rgb.getpixel((x,y)))]
                if not track:raise AssertionError(name+': no capsule tracks')
                left,top=min(x for x,y in track),min(y for x,y in track)
                right,bottom=max(x for x,y in track),max(y for x,y in track)
                if min(left,top,w-1-right,h-1-bottom)<2:raise AssertionError(name+': track cropped at screen edge')
            REPORT['checks'].append({'check':name,'passed':True,'cyanPixels':cyan,'screenshot':str(path.relative_to(ROOT))})
            return
        if time.monotonic()>deadline:raise AssertionError(f'{name}: expected details={details}, cyanPixels={cyan}, PNG bytes={path.stat().st_size}')
        time.sleep(.5)

def launch(package):
    command('shell','am start '+package)
    deadline=time.monotonic()+40
    while time.monotonic()<deadline:
        dump=command('shell','am dump')
        if package in dump and '[resumed]' in dump:return
        time.sleep(1)
    raise AssertionError('Release did not reach resumed state')

def expect_exit(package,name):
    deadline=time.monotonic()+5
    while time.monotonic()<deadline:
        if package not in command('shell','am dump'):
            REPORT['checks'].append({'check':name,'passed':True});return
        time.sleep(.3)
    raise AssertionError(name+': app remained active')

def main():
    args=argparse.ArgumentParser();args.add_argument('--rpk',type=Path,required=True);args.add_argument('--cycles',type=int,default=5);options=args.parse_args()
    OUT.mkdir(parents=True,exist_ok=True)
    artifact=options.rpk.resolve()
    REPORT.update(rpkSha256=hashlib.sha256(artifact.read_bytes()).hexdigest(),startedAt=time.strftime('%Y-%m-%d %H:%M:%S'),input='SDK touchscreen ABI, /dev/utouch, physical pixel coordinates')
    if 'Emulator-Vela' not in command('shell','getprop'):raise AssertionError('Not a Vela emulator')
    if 'bAllValid: true' in command('shell','pm get local.codexmeter'):
        command('shell','am stop local.codexmeter')
        command('shell','pm uninstall -f local.codexmeter',timeout=45)
    command('push',str(artifact),'/data/native-release.rpk')
    installed=command('shell','pm install /data/native-release.rpk',timeout=45)
    if '(success 0)' not in installed:raise AssertionError(installed)
    package='local.codexmeter'
    REPORT['powerBefore']=command('shell','pmconfig')
    launch(package);expect_screen('release-main',False)
    time.sleep(1)
    REPORT['powerDuring']=command('shell','pmconfig')
    gesture('tap',109,20);time.sleep(1);expect_screen('home-top-does-not-exit',False)
    for i in range(options.cycles):
        gesture('up');time.sleep(1);expect_screen(f'cycle-{i+1}-details',True)
        gesture('up');time.sleep(1);expect_screen(f'cycle-{i+1}-main',False)
    gesture('tap');time.sleep(1);expect_screen('offline-tap-remains-visible',False)
    time.sleep(12);expect_screen('offline-timers-remain-visible',False)
    gesture('up');time.sleep(1);expect_screen('details-before-exit',True)
    gesture('tap',109,20);expect_exit(package,'detail-button-exits')
    REPORT['powerAfterButton']=command('shell','pmconfig')
    launch(package);expect_screen('reopen-before-longpress',False)
    gesture('long');time.sleep(1);expect_screen('longpress-does-not-exit',False)
    gesture('right');expect_exit(package,'right-swipe-exits')
    REPORT['powerAfterBack']=command('shell','pmconfig')
    REPORT['passed']=True

if __name__=='__main__':
    try:main()
    except Exception as error:
        REPORT.update(passed=False,error=str(error));raise
    finally:
        OUT.mkdir(parents=True,exist_ok=True)
        (OUT/'report.json').write_text(json.dumps(REPORT,ensure_ascii=False,indent=2),encoding='utf-8')
        print(json.dumps(REPORT,ensure_ascii=True))
