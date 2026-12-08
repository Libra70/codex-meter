// All assets are already rotated. Native view bounds stay inside the physical screen.
var glyphs = require('./glyphs');
var BASE_HEIGHT = 471;
function width(text, profile) {
  var widths = glyphs[profile].widths, sum = 0;
  for (var i=0;i<text.length;i++) sum += widths[text.charAt(i)] || widths['?'];
  return sum;
}
function text(nodes, value, profile, x, y, height) {
  var style=glyphs[profile], scale=height/BASE_HEIGHT;
  for(var i=0;i<value.length;i++){
    var c=value.charAt(i), w=style.widths[c];
    if(!w){c='?';w=style.widths[c];}
    if(c!==' ')nodes.push({src:'/common/display/'+profile+'-'+c.charCodeAt(0).toString(16)+'.png',
      x:192-y-style.height,y:x*scale,w:style.height,h:w*scale});
    x+=w;
  }
}
function reset(value) { return /^\d\d\/\d\d \d\d:\d\d$/.test(value) ? value : value==='等待重置确认'?'WAIT':'—'; }
function render(view, packet, details, height, status) {
  var nodes=[], values=packet?packet.remaining:[null,null];
  if(!details){
    for(var i=0;i<2;i++)nodes.push({src:'/common/display/'+(i===0?'five':'week')+Math.round(values[i]===null?0:values[i])+'.png',x:0,y:0,w:192,h:height});
    text(nodes,view.five,'cyan',225-width(view.five,'cyan'),38,height);
    text(nodes,view.week,'orange',225-width(view.week,'orange'),92,height);
    text(nodes,reset(view.fiveReset),'white',240,54,height);
    text(nodes,reset(view.weekReset),'white',240,108,height);
    if(status)text(nodes,status,'grey',235-width(status,'grey')/2,143,height);
  }else{
    var profile=width(view.buddy,'detail')+width(view.buddyExpiry,'grey')>340?'compact':'detail';
    text(nodes,view.buddy,profile,65,40,height);
    text(nodes,view.buddyExpiry,'grey',75+width(view.buddy,profile),55,height);
    text(nodes,view.card,'detail',65,98,height);
    if(view.buddy.indexOf('*')>=0||view.card.indexOf('*')>=0)text(nodes,'* STALE','grey',190,145,height);
  }
  return nodes;
}
function slots(nodes) {
  if(nodes.length>64)throw Error('Display node capacity exceeded');
  var padded=nodes.slice();
  while(padded.length<64)padded.push({src:'/common/display/empty.png',x:0,y:0,w:1,h:1});
  return padded;
}
module.exports={render:render,slots:slots};
