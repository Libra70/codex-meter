package local.codexmeter;

import android.content.Context;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import com.xiaomi.xms.wearable.Wearable;
import com.xiaomi.xms.wearable.auth.Permission;
import com.xiaomi.xms.wearable.message.OnMessageReceivedListener;
import com.xiaomi.xms.wearable.node.Node;
import com.xiaomi.xms.wearable.service.OnServiceConnectionListener;
import org.json.JSONObject;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.List;

/** SDK callbacks are marshalled to the main looper. A matching watch ACK proves receipt. */
final class BandBridge {
    private static BandBridge instance;
    static synchronized BandBridge get(Context c){if(instance==null)instance=new BandBridge(c.getApplicationContext());return instance;}
    private final Context app;
    private final Handler handler=new Handler(Looper.getMainLooper());
    private final List<Node> nodes=new ArrayList<>();
    private final BandDelivery delivery=new BandDelivery();
    private boolean started,discovering,listening,installingListener;
    private String activeNode="",status="尚未连接手环";
    private long lastDiscovery=-15000,lastRequest=-3000,lastAck;
    private int generation,discoveryId;
    // Reuse one callback across reconnects: a late SDK registration cannot replace it with an obsolete generation.
    private final OnMessageReceivedListener messages=(from,bytes)->handler.post(()->receive(from,bytes));
    private final OnServiceConnectionListener serviceListener=new OnServiceConnectionListener(){
        public void onServiceConnected(){handler.post(()->{if(started)discover();});}
        public void onServiceDisconnected(){handler.post(()->{if(started){clearNode();status="小米运动健康服务已断开";}});}
    };
    private BandBridge(Context app){this.app=app;}
    String status(){return status;}
    long lastAck(){return lastAck;}
    List<Node> nodes(){return new ArrayList<>(nodes);}
    String selectedNode(){return activeNode;}
    private boolean current(int run){return started&&run==generation&&BandOutputs.NATIVE.equals(BandOutputs.mode(app));}
    void start(){handler.post(()->{
        if(!BandOutputs.NATIVE.equals(BandOutputs.mode(app))||!LiveService.running())return;
        try{
            if(!started){started=true;Wearable.getServiceApi(app).registerServiceConnectionListener(serviceListener);}
            discover();
        }catch(RuntimeException e){status=error(e);}
    });}
    void stop(){handler.post(()->{
        boolean wasStarted=started;started=false;discoveryId++;discovering=false;clearNode();nodes.clear();
        if(wasStarted)try{Wearable.getServiceApi(app).unregisterServiceConnectionListener(serviceListener);}catch(RuntimeException ignored){}
        status="手环页面同步已关闭";
    });}
    void choose(String id){handler.post(()->{Store.prefs(app).edit().putString("band_node",id).apply();clearNode();discoveryId++;discovering=false;discover();});}
    private void clearNode(){
        generation++;delivery.clear();lastAck=0;
        if(!activeNode.isEmpty())try{Wearable.getMessageApi(app).removeListener(activeNode);}catch(RuntimeException ignored){}
        activeNode="";listening=false;installingListener=false;
    }
    void check(){handler.post(()->{if(!started)start();else discover();});}
    private void discover(){
        if(!started||discovering)return;
        discovering=true;lastDiscovery=SystemClock.elapsedRealtime();status="正在查询已连接的小米设备…";
        final int request=++discoveryId;
        handler.postDelayed(()->{if(started&&request==discoveryId&&discovering){discoveryId++;discovering=false;status="查询设备超时，请检查小米运动健康";}},10000);
        try{
            Wearable.getNodeApi(app).getConnectedNodes().addOnSuccessListener(list->handler.post(()->{
                if(!started||request!=discoveryId)return;
                discovering=false;nodes.clear();
                if(list!=null)for(Node node:list)if(node!=null&&node.id!=null&&!node.id.isEmpty())nodes.add(node);
                if(nodes.isEmpty()){clearNode();status="未发现设备，请检查手环蓝牙与小米运动健康";return;}
                String wanted=Store.prefs(app).getString("band_node","");Node selected=null;
                for(Node node:nodes)if(node.id.equals(wanted))selected=node;
                // A disconnected selected device must never silently switch to someone else's device.
                if(selected==null&&wanted.isEmpty()&&nodes.size()==1)selected=nodes.get(0);
                if(selected==null){clearNode();status=wanted.isEmpty()?"请选择目标手环":"已选设备不在线，请检查连接或重新选择";return;}
                if(!selected.id.equals(activeNode)){clearNode();activeNode=selected.id;}
                listen();
            })).addOnFailureListener(e->handler.post(()->{if(started&&request==discoveryId){discovering=false;status=error(e);}}));
        }catch(RuntimeException e){discovering=false;status=error(e);}
    }
    private void listen(){
        if(activeNode.isEmpty()||installingListener)return;
        if(listening){sendNew();return;}
        installingListener=true;final String node=activeNode;final int run=generation;
        handler.postDelayed(()->{if(current(run)&&installingListener){clearNode();status="建立手环通道超时，请检查应用安装与权限";}},10000);
        try{
            Wearable.getNodeApi(app).isWearAppInstalled(node).addOnSuccessListener(installed->handler.post(()->{
                if(!current(run))return;
                if(!Boolean.TRUE.equals(installed)){installingListener=false;status="手环尚未安装同签名的额度 RPK";return;}
                try{
                    Wearable.getMessageApi(app).addListener(node,messages).addOnSuccessListener(v->handler.post(()->{
                        if(!current(run)){
                            if(!node.equals(activeNode))try{Wearable.getMessageApi(app).removeListener(node);}catch(RuntimeException ignored){}
                            return;
                        }
                        installingListener=false;listening=true;status="通道已连接，等待手环确认";sendNew();
                    })).addOnFailureListener(e->handler.post(()->{if(current(run)){installingListener=false;status=error(e);}}));
                }catch(RuntimeException e){installingListener=false;status=error(e);}
            })).addOnFailureListener(e->handler.post(()->{if(current(run)){installingListener=false;status=error(e);}}));
        }catch(RuntimeException e){installingListener=false;status=error(e);}
    }
    void push(){handler.post(()->{
        if(!BandOutputs.NATIVE.equals(BandOutputs.mode(app))||!LiveService.running())return;
        if(!started){start();return;}
        if(listening)sendNew();else if(!discovering&&SystemClock.elapsedRealtime()-lastDiscovery>=15000)discover();
    });}
    private void sendNew(){
        if(!started||!listening||activeNode.isEmpty())return;
        delivery.begin(BandOutputs.packet(app),SystemClock.elapsedRealtime());sendPending();
    }
    private void sendPending(){
        if(!started||!listening)return;
        long now=SystemClock.elapsedRealtime();
        if(delivery.timedOut(now)){delivery.clear();status="手环未确认收取，请打开手环额度页面";return;}
        final BandPacket packet=delivery.take(now);if(packet==null)return;
        final int run=generation;
        status="已发送，等待手环确认（"+delivery.attempts()+"/3）";
        try{
            Wearable.getMessageApi(app).sendMessage(activeNode,packet.json().getBytes(StandardCharsets.UTF_8))
                .addOnFailureListener(e->handler.post(()->{
                    if(current(run)&&delivery.isPending(packet)){
                        status=error(e);
                        if(e.getClass().getSimpleName().contains("Disconnected"))clearNode();
                    }
                }));
        }catch(RuntimeException e){status=error(e);clearNode();}
        handler.postDelayed(()->{if(current(run)&&delivery.isPending(packet))sendPending();},BandDelivery.RETRY_MS);
    }
    private void receive(String node,byte[] bytes){
        if(!started||!listening||!activeNode.equals(node)||bytes==null||bytes.length>1024)return;
        try{
            JSONObject message=new JSONObject(new String(bytes,StandardCharsets.UTF_8));
            if(!(message.opt("v") instanceof Number)||message.optDouble("v")!=1)return;
            String type=message.optString("type");
            if("quota.ack".equals(type)&&message.opt("session") instanceof String&&delivery.ack(message.optString("session"),message.opt("sequence"),SystemClock.elapsedRealtime())){
                lastAck=System.currentTimeMillis();status="手环已确认收到额度";
            }else if("quota.request".equals(type)&&SystemClock.elapsedRealtime()-lastRequest>=3000){
                lastRequest=SystemClock.elapsedRealtime();sendNew();RefreshJob.schedule(app,true,message.optBoolean("refreshSource",false));
            }
        }catch(Exception ignored){}
    }
    void authorize(){handler.post(()->{
        if(activeNode.isEmpty()){status="请先检查连接并选择目标设备";return;}
        final int run=generation;
        try{
            // Polling never requests permissions. Only the explicit settings button calls this method.
            Wearable.getAuthApi(app).requestPermission(activeNode,Permission.DEVICE_MANAGER)
                .addOnSuccessListener(v->handler.post(()->{if(current(run)){clearNode();discover();}}))
                .addOnFailureListener(e->handler.post(()->{if(current(run))status=error(e);}));
        }catch(RuntimeException e){status=error(e);}
    });}
    void openWatch(){handler.post(()->{
        if(activeNode.isEmpty()){status="尚未连接目标手环";return;}
        final int run=generation;
        try{Wearable.getNodeApi(app).launchWearApp(activeNode,"/pages/index")
            .addOnFailureListener(e->handler.post(()->{if(current(run))status=error(e);}));}
        catch(RuntimeException e){status=error(e);}
    });}
    static String error(Exception e){
        String type=e.getClass().getSimpleName();
        if(type.contains("Signature"))return "签名校验失败，请安装本次同签名 APK 和 RPK";
        if(type.contains("Permission"))return "小米设备权限未授予，可点授权设备";
        if(type.contains("AppNotInstalled"))return "请安装并设置小米运动健康，或检查手环 RPK";
        if(type.contains("Disconnected"))return "手环未连接或服务暂不可用";
        return "小米手环通道暂不可用（"+type+"）";
    }
}
