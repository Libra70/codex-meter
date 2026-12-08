const assert=require('assert/strict'),fs=require('fs'),path=require('path'),vm=require('vm');
const protocol=require('../../wearable/vela/src/common/protocol');
const fixtures=fs.readFileSync(process.argv[2],'utf8').trim().split(/\r?\n/).map(JSON.parse);
let checks=0;
function test(name,run){run();checks++;}
const normal=fixtures[0],now=normal.sentAt;
const wire=p=>JSON.stringify(p),copy=p=>JSON.parse(wire(p));
test('Java fixtures decode identically in watch',()=>{for(const p of fixtures)assert.deepEqual(protocol.parse(wire(p)),p);});
test('receipt and duplicate ACK',()=>{
  const s=protocol.initial();s.connected=true;
  assert.equal(protocol.receive(s,wire(normal),now).accepted,true);
  const duplicate=protocol.receive(s,wire(normal),now+6);assert.equal(duplicate.accepted,false);assert.equal(duplicate.ack.sequence,1);
  assert.equal(s.receivedAt,now);
});
test('out-of-order and conflicting sequence',()=>{
  const s=protocol.initial();protocol.receive(s,wire({...normal,sequence:2}),now);
  assert.equal(protocol.receive(s,wire(normal),now).ack,null);
  assert.throws(()=>protocol.receive(s,wire({...normal,sequence:2,remaining:[0,0]}),now),/conflicting/);
});
test('new session and retired session replay',()=>{
  const s=protocol.initial();protocol.receive(s,wire(normal),now);
  const next={...normal,session:'ffffffffffffffff',sentAt:now+1};protocol.receive(s,wire(next),now+1);
  assert.equal(protocol.receive(s,wire({...normal,sentAt:now+2}),now+2).accepted,false);
  assert.equal(s.packet.session,next.session);
});
test('same-time new session waits for new timestamp',()=>{
  const s=protocol.initial();protocol.receive(s,wire(normal),now);
  assert.equal(protocol.receive(s,wire({...normal,session:'ffffffffffffffff'}),now).accepted,false);
});
test('freshness, unknown and disconnected view',()=>{
  const s=protocol.initial();assert.equal(protocol.view(s,now).five,'—');
  s.packet=normal;s.connected=true;
  assert.equal(protocol.view(s,now+180).stale,false);assert.equal(protocol.view(s,now+181).stale,true);
  s.connected=false;assert.equal(protocol.view(s,now).status,'手机已断开');
  assert.equal(protocol.view(s,now+181).status,'手机断开 · 旧数据');
  s.packet=fixtures[1];assert.equal(protocol.view(s,now).five,'—');assert.equal(protocol.view(s,now).stale,true);
});
test('reset passage does not replenish percent',()=>{
  const s=protocol.initial();s.packet=fixtures[2];const v=protocol.view(s,now);
  assert.equal(v.five,'0%');assert.equal(v.week,'100%');assert.equal(v.fiveReset,'等待重置确认');assert.equal(v.weekReset,'重置未知');
});
test('timezone offset matches JVM including DST',()=>{
  const s=protocol.initial();s.packet=fixtures[3];assert.equal(protocol.view(s,now).fiveReset,'01/01 00:30');
  s.packet=fixtures[4];const v=protocol.view(s,now);assert.equal(v.fiveReset,'01/01 20:00');assert.equal(v.weekReset,'01/02 19:00');
});
test('extra properties never persist on watch',()=>{
  assert.equal(Object.keys(protocol.parse(wire({...normal,token:'secret',host:'private'}))).length,Object.keys(normal).length);
});
test('details preserve values, dates, freshness, and reject malformed data',()=>{
  const p=fixtures[5],s=protocol.initial();s.packet=p;s.connected=true;
  const v=protocol.view(s,now);assert.equal(v.buddy,'WB 860');assert.equal(v.buddyExpiry,'exp 01/03');assert.equal(v.card,'Card 01/04');
  assert.equal(protocol.view(s,now+901).buddy,'WB 860 *');
  assert.throws(()=>protocol.parse(wire({...p,details:[-1,null,null,false,null,480,480]})),/details/);
  assert.throws(()=>protocol.parse(wire({...p,details:[1,null,null,false,null,841,480]})),/details/);
});
test('capsule progress is continuous and proportional across arc joins',()=>{
  const arc=68*Math.PI*80/180, width=278;
  for(const n of [0,1,10,25,37.5,50,72,99,100]){
    const v=protocol.trackSegments(n,width);
    const drawn=v.left/100*arc+v.line+v.right/100*arc;
    assert.ok(Math.abs(drawn-(2*arc+width)*n/100)<1e-8);
    assert.ok(v.line>=0&&v.line<=width&&v.left>=0&&v.left<=100&&v.right>=0&&v.right<=100);
  }
  const zero=protocol.trackSegments(null,width), full=protocol.trackSegments(100,width);
  assert.equal(zero.left+zero.line+zero.right,0);assert.equal(full.left,100);assert.equal(full.line,width);assert.equal(full.right,100);
});
test('invalid and oversized data rejected',()=>{
  const edits=[{v:2},{session:[normal.session]},{session:'bad'},{sequence:0},{sequence:1.2},{sequence:9007199254740992},
    {sourceTime:-1},{sentAt:null},{sentAt:253402300800},{sourceTime:now+301},{remaining:[null]},{remaining:['NaN',1]},
    {remaining:[101,0]},{resetAt:[0,null]},{offsetMinutes:[0,0]},{offsetMinutes:[841,0,0]},{stale:'false'}];
  for(const e of edits)assert.throws(()=>protocol.parse(wire({...normal,...e})));
  assert.throws(()=>protocol.parse('x'.repeat(1025)));assert.throws(()=>protocol.parse('null'));
  assert.throws(()=>protocol.parse(wire({...normal,extra:'中'.repeat(300)})),/size/);
  assert.throws(()=>protocol.parse(wire({...normal,extra:'😀'.repeat(220)})),/size/);
  assert.throws(()=>protocol.receive(protocol.initial(),wire({...normal,sentAt:now+301}),now),/future/);
});
test('randomized reordered delivery never rolls back sequence',()=>{
  const s=protocol.initial();let highest=0,seed=42;
  for(let i=0;i<1000;i++){seed=(seed*1664525+1013904223)>>>0;const sequence=seed%500+1;protocol.receive(s,wire({...normal,sequence}),now);highest=Math.max(highest,sequence);assert.equal(s.packet.sequence,highest);}
});
function pageHarness(failChannel=false){
  const source=fs.readFileSync(path.join(__dirname,'../../wearable/vela/src/pages/index/index.ux'),'utf8').match(/<script>([\s\S]*?)<\/script>/)[1]
    .replace(/^import .*;$/gm,'').replace('export default','module.exports =');
  const display=require('../../wearable/vela/src/common/display');
  const intervals=new Set(),timeouts=new Map(),sent=[],cached=[],awake=[];let exits=0,cacheCallback;
  const conn={getReadyState:({success})=>success({status:1}),send:({data,success})=>{sent.push(data);if(success)success();}};
  let next=1;
  const sandbox={module:{exports:{}},require:name=>name.includes('display')?display:name.includes('keep-awake')?require('../../wearable/vela/src/common/keep-awake'):protocol,
    interconnect:{instance:()=>{if(failChannel)throw Error('native bridge unavailable');return conn;}},
    storage:{get:o=>{cacheCallback=o.success;},set:o=>cached.push(o.value)},
    device:{getInfo:({success})=>success({screenWidth:212,screenHeight:520})},
    brightness:{setKeepScreenOn:o=>awake.push(o.keepScreenOn)},app:{terminate:()=>exits++},
    Date:class extends Date{static now(){return now*1000;}},
    setTimeout:(fn,ms)=>{const id=next++;timeouts.set(id,{fn,ms});return id;},clearTimeout:id=>timeouts.delete(id),
    setInterval:fn=>{intervals.add(fn);return fn;},clearInterval:fn=>intervals.delete(fn)};
  vm.runInNewContext(source,sandbox);const d=sandbox.module.exports,a={...d.private,...d};
  const fire=ms=>{for(const [id,t]of [...timeouts])if(t.ms===ms){timeouts.delete(id);t.fn();}};
  return {a,conn,sent,cached,awake,intervals,timeouts,fire,exits:()=>exits,cache:raw=>cacheCallback(raw)};
}
test('ready-before-native startup, receipt, gestures and teardown',()=>{
  const h=pageHarness(),a=h.a;a.onInit();a.onShow();assert.equal(h.awake.includes(true),false);
  a.onReady();assert.ok(a.nodes.length>2);h.fire(200);assert.equal(h.awake.length,0);h.fire(750);assert.equal(h.awake.at(-1),true);
  a.onShow();assert.equal(h.intervals.size,1);
  h.conn.onmessage({data:wire(normal)});assert.equal(h.cached.length,1);assert.equal(h.sent.at(-1).type,'quota.ack');
  h.cache(wire(fixtures[1]));assert.equal(a._state.packet.sequence,normal.sequence);
  a.onSwipe({direction:'up'});assert.equal(a.detail,true);a.onSwipe({direction:'down'});assert.equal(a.detail,false);
  a._lastSwipe=0;a._lastRequest=0;a.onTap();assert.equal(h.sent.at(-1).refreshSource,true);
  a.onSwipe({direction:'right'});assert.equal(h.exits(),1);assert.equal(a.detail,false);
  const sends=h.sent.length;a._lastSwipe=0;a._lastRequest=0;a.onTap();assert.equal(h.sent.length,sends);
  assert.equal(h.timeouts.size,0);assert.equal(h.intervals.size,0);
  assert.equal(a.onBackPress(),false);assert.equal(h.awake.at(-1),false);
  a.onHide();assert.equal(h.intervals.size,0);a.onDestroy();assert.equal(h.timeouts.size,0);
  h.conn.onmessage({data:wire(fixtures[1])});assert.equal(a._state.packet.sequence,normal.sequence);
});
test('native bridge failure still renders and startup failure exits',()=>{
  const h=pageHarness(true),a=h.a;a.onInit();a.onShow();a.onReady();h.fire(200);
  assert.ok(a.nodes.length>2);a.exitApp();assert.equal(h.exits(),1);a.onHide();a.onDestroy();
  const stalled=pageHarness();stalled.a.onInit();stalled.a.onShow();stalled.fire(4000);assert.equal(stalled.exits(),1);
});
test('screen hold starts after ready and releases on hide, resume and back',()=>{
  const h=pageHarness(),a=h.a;a.onInit();a.onShow();a.onReady();a.onHide();h.fire(750);
  assert.equal(h.awake.includes(true),false);
  a.onShow();h.fire(750);assert.equal(h.awake.at(-1),true);
  a.onHide();assert.equal(h.awake.at(-1),false);
  a.onShow();h.fire(750);assert.equal(h.awake.at(-1),true);
  assert.equal(a.onBackPress(),false);assert.equal(h.awake.at(-1),false);
  a.onDestroy();assert.equal(h.intervals.size,0);assert.equal(h.timeouts.size,0);
});
test('late screen API replies cannot retain a hidden page; failures are contained',()=>{
  const calls=[],power=require('../../wearable/vela/src/common/keep-awake').create({setKeepScreenOn:o=>calls.push(o)});
  power.enable();power.release();assert.equal(calls.at(-1).keepScreenOn,false);
  calls[0].success();assert.equal(calls.at(-1).keepScreenOn,false);
  power.enable();calls[1].success();assert.equal(calls.at(-1).keepScreenOn,true);
  power.release();assert.equal(calls.at(-1).keepScreenOn,false);
  const broken=require('../../wearable/vela/src/common/keep-awake').create({setKeepScreenOn:()=>{throw Error('unsupported');}});
  assert.doesNotThrow(()=>{broken.enable();broken.release();});
});
test('native-orientation nodes stay on screen and every sprite exists',()=>{
  const display=require('../../wearable/vela/src/common/display');
  for(const p of fixtures)for(const details of [false,true]){
    const state=protocol.initial();state.packet=p;state.connected=true;
    const nodes=display.render(protocol.view(state,now),p,details,471,'OFFLINE');
    for(const n of nodes){assert.ok(n.x>=0&&n.y>=0&&n.x+n.w<=192.001&&n.y+n.h<=471.001,JSON.stringify(n));
      assert.ok(fs.existsSync(path.join(__dirname,'../../wearable/vela/src',n.src)));}
  }
});
test('static native display slots preserve touch and exit order on redraw',()=>{
  const display=require('../../wearable/vela/src/common/display');
  const page=fs.readFileSync(path.join(__dirname,'../../wearable/vela/src/pages/index/index.ux'),'utf8');
  assert.equal((page.match(/<image src="{{nodes\[/g)||[]).length,64);
  assert.ok(!page.includes('for="{{nodes}}"'));
  assert.ok(!page.includes('@longpress'), 'slow swipes must not trigger long-press exit');
  assert.ok(page.lastIndexOf('<image ')<page.indexOf('<input class="touch"'));
  assert.ok(page.indexOf('<input class="touch"')<page.indexOf('<input class="exit"'));
  assert.match(page,/<input class="exit"[^>]*show="{{detail}}"/);
  assert.equal(display.slots([]).length,64);
  assert.throws(()=>display.slots(Array(65).fill({})),/capacity/);
  for(const p of fixtures)for(const details of [false,true]){
    const state=protocol.initial();state.packet=p;
    assert.equal(display.slots(display.render(protocol.view(state,now),p,details,471,'OFFLINE')).length,64);
  }
});
console.log('PASS: '+checks+' JavaScript cross-language/protocol/lifecycle groups');
