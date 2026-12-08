package local.codexmeter;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.os.IBinder;
import android.os.Handler;
import android.os.Looper;
import org.json.JSONObject;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

public final class LiveService extends Service {
    private static volatile boolean running;
    private final Handler handler=new Handler(Looper.getMainLooper());
    private final ExecutorService executor=Executors.newSingleThreadExecutor();
    private volatile boolean stopped;
    private boolean started;
    static boolean running(){return running;}
    static boolean reconcile(Context c){
        boolean wanted=Store.prefs(c).getBoolean("live",false)||BandOutputs.enabled(c);
        if(!wanted||!Store.paired(c)||!BandOutputs.notificationsAllowed(c)){
            c.stopService(new Intent(c,LiveService.class));BandBridge.get(c).stop();return !wanted;
        }
        try{c.startForegroundService(new Intent(c,LiveService.class));Store.prefs(c).edit().remove("band_runtime_error").apply();return true;}
        catch(RuntimeException e){Store.prefs(c).edit().putString("band_runtime_error","后台同步未启动，请在前台重新开启并检查通知设置").apply();return false;}
    }
    private final Runnable tick=new Runnable(){public void run(){
        if(stopped)return;
        executor.execute(()->{
            if(stopped)return;
            Store.refresh(LiveService.this);
            handler.post(()->{if(!stopped){
                MeterWidget.updateAll(LiveService.this);
                ((NotificationManager)getSystemService(NOTIFICATION_SERVICE)).notify(7,notification());
                handler.postDelayed(tick,60000);
            }});
        });
    }};
    Notification notification(){
        JSONObject data=Store.snapshot(this);
        PendingIntent open=PendingIntent.getActivity(this,0,new Intent(this,MainActivity.class),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        PendingIntent stop=PendingIntent.getService(this,1,new Intent(this,LiveService.class).setAction("stop"),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        return new Notification.Builder(this,"live").setSmallIcon(R.drawable.ic_meter).setContentTitle("额度 · 每分钟同步")
            .setContentText("5h "+Store.percent(data,"fiveHour")+"  ·  周 "+Store.percent(data,"weekly")+(Store.stale(data)?" · 旧数据":""))
            .setContentIntent(open).setOngoing(true).setOnlyAlertOnce(true).addAction(new Notification.Action.Builder(null,"停止全部同步",stop).build()).build();
    }
    @Override public int onStartCommand(Intent i,int flags,int id){
        if(i!=null&&"stop".equals(i.getAction())){
            Store.prefs(this).edit().putBoolean("live",false).apply();BandOutputs.disableAll(this);stopSelf();return START_NOT_STICKY;
        }
        if(started)return START_NOT_STICKY;
        started=true;
        NotificationManager m=(NotificationManager)getSystemService(NOTIFICATION_SERVICE);
        m.createNotificationChannel(new NotificationChannel("live","额度后台同步",NotificationManager.IMPORTANCE_LOW));
        try{startForeground(7,notification());}
        catch(RuntimeException e){Store.prefs(this).edit().putString("band_runtime_error","无法显示常驻同步通知，请检查系统通知设置").apply();stopSelf();return START_NOT_STICKY;}
        running=true;
        if(BandOutputs.NATIVE.equals(BandOutputs.mode(this)))BandBridge.get(this).start();
        handler.post(tick);
        return START_NOT_STICKY;
    }
    @Override public void onDestroy(){
        stopped=true;running=false;handler.removeCallbacksAndMessages(null);executor.shutdownNow();BandBridge.get(this).stop();super.onDestroy();
    }
    @Override public IBinder onBind(Intent i){return null;}
}
