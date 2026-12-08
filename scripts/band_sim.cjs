// Read the installed official simulator API rather than relying on IDE UI automation.
const fs=require('fs'),path=require('path'),os=require('os'),crypto=require('crypto'),{spawn}=require('child_process');
const root=path.resolve(__dirname,'..'),realBase=path.join(root,'.tools/vela-sim');
let base=realBase;
// The vendor emulator uses legacy Windows path handling. A junction keeps every resource in the project.
if(process.platform==='win32'&&/[^\x00-\x7f]/.test(realBase)){
  base=path.join(os.tmpdir(),'codexmeter-vela-'+crypto.createHash('sha256').update(root).digest('hex').slice(0,8));
  if(!fs.existsSync(base))fs.symlinkSync(realBase,base,'junction');
  if(fs.realpathSync(base)!==fs.realpathSync(realBase))throw Error('Unexpected simulator junction target');
}
const {VvdManager}=require(path.join(root,'wearable/vela/node_modules/@aiot-toolkit/emulator/lib/vvd'));
const vvdHome=path.join(base,'vvd'),sdkHome=path.join(base,'sdk');
const manager=new VvdManager({vvdHome,sdkHome});
(async()=>{
  const width=Number(process.argv[2]||192),height=Number(process.argv[3]||490);
  const visible=process.argv.includes('--window');
  if(!Number.isInteger(width)||!Number.isInteger(height)||width<100||height<100||width>600||height>800)throw Error('Invalid display size');
  const name=`quota_${width}_${height}`;
  manager.createVvd({name,arch:'arm',width:String(width),height:String(height),density:'160',shape:'rectangle',customLcdRadius:'0',imageType:'vela-watch-5.0',imageDir:path.join(sdkHome,'system-images/vela-watch-5.0')});
  // The current vendor launcher also probes its fixed ~/.vela/vvd directory despite custom AVD_HOME.
  const registry=path.join(os.homedir(),'.vela/vvd');fs.mkdirSync(registry,{recursive:true});
  const registered=path.join(registry,name+'.ini');
  if(fs.existsSync(registered)&&!fs.readFileSync(registered,'utf8').includes('codexmeter-vela-'))throw Error('Existing simulator name belongs to another project');
  fs.copyFileSync(path.join(vvdHome,name+'.ini'),registered);
  // This prepares the per-instance images. Launch with shell:false and windowsHide:true below.
  await manager.getVvdStartCmd({vvdName:name,grpcPort:28554,serialPort:5580,debugPort:10065,qtHideWindow:!visible});
  const executable=path.join(sdkHome,'emulator/windows-x86_64/emulator.exe');
  const args=['-vela','-avd',name,...(visible?[]:['-no-window']),'-no-audio','-no-snapshot','-grpc','28554','-grpc-use-token','-port','5580','-show-kernel','-network-user-mode-options','hostfwd=tcp:127.0.0.1:10065-10.0.2.15:101','-qemu','-semihosting'];
  const out=fs.openSync(path.join(base,name+'.stdout.log'),'w'),err=fs.openSync(path.join(base,name+'.stderr.log'),'w');
  const child=spawn(executable,args,{cwd:sdkHome,windowsHide:!visible,detached:true,stdio:['ignore',out,err],env:{...process.env,ANDROID_AVD_HOME:vvdHome,ANDROID_SDK_ROOT:sdkHome,ANDROID_EMULATOR_HOME:base,VELA_AVD_HOME:vvdHome}});
  child.on('error',e=>{console.error(e.message);process.exitCode=1;});
  child.on('spawn',()=>{fs.writeFileSync(path.join(base,'process.json'),JSON.stringify({pid:child.pid,name,width,height,grpc:28554,serial:'emulator-5580'}));child.unref();fs.closeSync(out);fs.closeSync(err);console.log(`Headless Xiaomi simulator started: ${name}, PID ${child.pid}`);});
})().catch(e=>{console.error(e);process.exitCode=1;});
