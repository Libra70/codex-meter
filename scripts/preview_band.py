"""Build an isolated simulator fixture; never overwrite the real release package."""
from pathlib import Path
import json,shutil,subprocess,sys,time,re
ROOT=Path(__file__).resolve().parents[1]
def main():
    sys.stdout.reconfigure(encoding='utf-8')
    variant=sys.argv[1] if len(sys.argv)>1 else 'normal'
    if variant not in ('normal','details','old','unknown','low','minimal','touch'):raise ValueError('Unknown preview')
    source=ROOT/'wearable/vela';project=ROOT/'.tools/band-preview'
    for name in ('src','sign','build','dist'):
        folder=project/name
        if not folder.resolve().is_relative_to(ROOT.resolve()):raise ValueError('Unsafe preview path')
        if folder.exists():shutil.rmtree(folder)
    project.mkdir(parents=True,exist_ok=True)
    shutil.copytree(source/'src',project/'src');shutil.copytree(source/'sign',project/'sign')
    shutil.copy2(source/'package.json',project/'package.json')
    if not (project/'node_modules').exists():
        subprocess.run(['node','-e',"require('fs').symlinkSync(process.argv[1],process.argv[2],'junction')",str(source/'node_modules'),str(project/'node_modules')],check=True)
    manifest=json.loads((source/'src/manifest.json').read_text(encoding='utf-8'))
    manifest['package']='local.codexmeter.preview'+manifest['versionName'].replace('.','')+variant+str(time.time_ns()%100000)
    manifest['name']='额度演示'
    (project/'src/manifest.json').write_text(json.dumps(manifest,ensure_ascii=False),encoding='utf-8')
    now=int(time.time())
    packet={'v':1,'type':'quota.snapshot','session':'0000000000000001','sequence':1,'sourceTime':now-8,'sentAt':now,
      'remaining':[72,43],'resetAt':[now+3600,now+604800],'offsetMinutes':[480,480,480],'stale':False,
      'details':[860,now+172800,now,False,now+345600,480,480]}
    if variant=='old':packet.update(sourceTime=now-86400,stale=True,resetAt=[now-60,now+604800])
    if variant=='unknown':packet.update(sourceTime=0,remaining=[None,None],resetAt=[None,None],stale=True)
    if variant=='low':packet.update(remaining=[0,9.9])
    page=project/'src/pages/index/index.ux';content=page.read_text(encoding='utf-8')
    (project/'src/app.ux').write_text("<script>export default {lastError:'',onError(e){this.lastError=String(e.message);}};</script>",encoding='utf-8')
    seed='this._state = protocol.initial();'
    content=content.replace(seed,seed+' this._state.packet=protocol.parse('+json.dumps(json.dumps(packet))+'); this._state.connected=true; this._conn={send:args=>{if(args.success)args.success();}};'+(' this.detail=true;' if variant=='details' else ''))
    content=re.sub(r'  connectPhone\(\) \{[\s\S]*?\n  cancelTimer','  connectPhone() {},\n  cancelTimer',content)
    if '--power-probe' in sys.argv:
        content=content.replace('screenHeight: 440,','powerProbe: "WAIT", probeWanted: true, screenHeight: 440,')
        content=content.replace('keepAwake.create(brightness)',"keepAwake.create({setKeepScreenOn:o=>{let completed=false;brightness.setKeepScreenOn({keepScreenOn:o.keepScreenOn,success:()=>{completed=true;if(this._alive)this.powerProbe=o.keepScreenOn?'ON OK':'OFF OK';if(o.success)o.success();},fail:()=>{completed=true;if(this._alive)this.powerProbe='API FAIL';if(o.fail)o.fail();}});if(!completed && this._alive)this.powerProbe=o.keepScreenOn?'ON RETURNED':'OFF RETURNED';}})")
        content=content.replace('  queueScreen() {',"  toggleProbe() { this.probeWanted=!this.probeWanted;if(this.probeWanted)this._quotaHold.enable();else this._quotaHold.release(); },\n  queueScreen() {")
        content=content.replace('</stack>','<text style="left:2px;top:42px;width:188px;height:24px;color:#ffffff;font-size:12px;">{{powerProbe}}</text><input type="button" value="Toggle" style="left:50px;top:6px;width:92px;height:24px;" @click="toggleProbe"></input></stack>',1)
    if '--diagnostics' in sys.argv:
        content=content.replace('screenHeight: 440,','debugText: "READY", screenHeight: 440,')
        content=content.replace('  onSwipe(event) {',"  onSwipe(event) { this.debugText='SWIPE '+event.direction;")
        content=content.replace('  onTap() {',"  onTap() { this.debugText='TAP';")
        content=content.replace('  paint() {',"  paint() { if(this.$app.$def.lastError)this.debugText=this.$app.$def.lastError;")
        content=content.replace('</stack>','<text style="left:2px;top:42px;width:188px;height:65px;color:#ff00ff;font-size:12px;">{{debugText}}</text></stack>',1)
    content=content.replace('</stack>','<text class="preview-mark">SIM DEMO</text></stack>',1).replace('</style>','.preview-mark { left: 4px; top: 4px; color: #738694; font-size: 9px; }</style>')
    if variant=='minimal':content='<template><div style="width:192px;height:100%;background-color:#18334c;justify-content:center;align-items:center;"><text style="color:#ffffff;font-size:32px;">SIM DEMO</text></div></template><script>export default {};</script>'
    if variant=='touch':content='<template><div style="width:192px;height:100%;background-color:#18334c;flex-direction:column;justify-content:center;align-items:center;" @swipe="hit"><text style="color:#ffffff;font-size:24px;">SIM DEMO {{count}}</text><input type="button" value="Tap" @click="hit" style="width:160px;height:80px;" /></div></template><script>export default {private:{count:0},hit(){this.count++;}};</script>'
    page.write_text(content,encoding='utf-8')
    # The preview uses the assets copied from the already-built band source.
    result=subprocess.run(['npm.cmd','--ignore-scripts','run','release'],cwd=project,capture_output=True,encoding='utf-8',errors='replace')
    target=project/'dist'/(manifest['package']+'.release.'+manifest['versionName']+'.rpk')
    if result.returncode or 'build error' in result.stdout or not target.exists():print(result.stdout);raise RuntimeError('Preview build failed')
    print(str(target))
if __name__=='__main__':main()
