// Reconcile late native replies with the current page visibility.
function create(native) {
  var wanted=false,issued=false,touched=false,epoch=0;
  function set(on,force) {
    wanted=on;
    if(!force && issued===on)return;
    issued=on;touched=true;var turn=++epoch;
    try {
      native.setKeepScreenOn({keepScreenOn:on,
        success:function(){if(turn!==epoch && on!==wanted)set(wanted,true);},
        fail:function(){if(turn===epoch)issued=null;}
      });
    }catch(_){if(turn===epoch)issued=null;}
  }
  return {enable:function(){set(true,false);},release:function(){if(touched)set(false,false);}};
}
module.exports={create:create};
