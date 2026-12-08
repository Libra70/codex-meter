"""Inject physical touch samples into this project's Vela emulator only.

The installed vendor kernel uses a 32-byte touch_sample_s (verified from its
DWARF types). /dev/utouch accepts pixel coordinates, unlike the emulator's
goldfish input device, whose gRPC events use a different coordinate range.
"""
from pathlib import Path
import argparse,json,struct,subprocess,tempfile,time

ROOT=Path(__file__).resolve().parents[1]
ADB=ROOT/'wearable/vela/node_modules/@miwt/adb/bin/win/adb.exe'

def command(*args,timeout=10):
    result=subprocess.run([str(ADB),'-s','emulator-5580',*args],capture_output=True,text=True,encoding='utf-8',errors='replace',timeout=timeout)
    if result.returncode or 'Command execution error' in result.stdout:raise RuntimeError(result.stdout+result.stderr)
    return result.stdout

def encode(x,y,flag,gesture_code=0,stamp=0):
    # Use zero timestamp for the kernel's injection path; host monotonic time
    # is unrelated to guest uptime. Explicit padding matches the SDK ABI.
    return struct.pack('<iiBBhhhhHHHQ',1,0,0,flag|8|16|32,x,y,1,1,gesture_code,int(not flag&4),0,stamp)

def sample(x,y,flag,gesture_code=0):
    raw=encode(x,y,flag,gesture_code)
    with tempfile.NamedTemporaryFile(suffix='.bin',delete=False) as f:
        f.write(raw);name=Path(f.name)
    try:
        command('push',str(name),'/data/quota-test-touch.bin')
        command('shell','cat /data/quota-test-touch.bin > /dev/utouch')
    finally:name.unlink(missing_ok=True)

def gesture(action,x=None,y=None):
    config=json.loads((ROOT/'.tools/vela-sim/process.json').read_text())
    if config.get('serial')!='emulator-5580':raise RuntimeError('Only the project emulator can receive input')
    width,height=config['width'],config['height']
    if 'Emulator-Vela' not in command('shell','getprop'):raise RuntimeError('Vela emulator identity not confirmed')
    x=round(width/2) if x is None else x;y=round(height/2) if y is None else y
    if action in ('tap','long'):
        sample(x,y,1);time.sleep(1.4 if action=='long' else .12);sample(x,y,4)
    else:
        start,end={'up':((x,round(height*.78)),(x,round(height*.22))),
                   'down':((x,round(height*.22)),(x,round(height*.78))),
                   'right':((round(width*.1),y),(round(width*.9),y))}[action]
        stamp=int(float(command('shell','cat /proc/uptime').strip())*1_000_000)
        points=[encode(*start,1,stamp=stamp)]
        for step in range(1,9):
            points.append(encode(round(start[0]+(end[0]-start[0])*step/8),round(start[1]+(end[1]-start[1])*step/8),2,stamp=stamp+step*25000))
        points.append(encode(*end,4,stamp=stamp+225000))
        with tempfile.TemporaryDirectory() as temp:
            data=Path(temp)/'touch.bin';script=Path(temp)/'touch.sh';data.write_bytes(b''.join(points))
            script.write_text('\n'.join(f'dd if=/data/quota-gesture.bin of=/dev/utouch bs=32 count=1 skip={i}\nusleep 25000' for i in range(len(points)))+'\n',encoding='utf-8')
            command('push',str(data),'/data/quota-gesture.bin');command('push',str(script),'/data/quota-gesture.sh')
            command('shell','sh /data/quota-gesture.sh')

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('action',choices=['tap','long','up','down','right']);parser.add_argument('--x',type=int);parser.add_argument('--y',type=int)
    args=parser.parse_args();gesture(args.action,args.x,args.y);print('Vela emulator touch: '+args.action)
