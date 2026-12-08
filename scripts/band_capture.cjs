const fs=require('fs'),path=require('path');
const root=path.resolve(__dirname,'..'),mods=path.join(root,'wearable/vela/node_modules');
const ini=require(path.join(mods,'ini'));
const {createGrpcClient}=require(path.join(mods,'@aiot-toolkit/emulator/lib/vvd/grpc'));
const running=path.join(process.env.LOCALAPPDATA,'Temp/avd/running');
const record=JSON.parse(fs.readFileSync(path.join(root,'.tools/vela-sim/process.json')));
let conf;
for(const file of fs.readdirSync(running)){
  if(!/^pid_\d+\.ini$/.test(file))continue;
  const p=ini.parse(fs.readFileSync(path.join(running,file),'utf8'));
  if(p['avd.name']===record.name){try{process.kill(Number(file.match(/\d+/)[0]),0);conf=p;}catch{}}
}
if(!conf)throw Error('No live simulator found');
const out=path.resolve(process.argv[2]||path.join(root,'research/band-simulator.png'));
const agent=createGrpcClient(conf);
if(process.argv[2]==='--stop'){
  agent.client.setVmState({state:'SHUTDOWN'},agent.getAuthMeta(),{deadline:Date.now()+5000},error=>{agent.close();if(error)throw error;console.log('Requested clean simulator shutdown');});
}else agent.client.getScreenshot({format:'PNG'},agent.getAuthMeta(),{deadline:Date.now()+5000},(error,response)=>{
  agent.close();if(error)throw error;
  fs.mkdirSync(path.dirname(out),{recursive:true});fs.writeFileSync(out,response.image);
  console.log(JSON.stringify({path:out,width:response.width,height:response.height,bytes:response.image.length}));
});
