package local.codexmeter;

import android.app.PendingIntent;
import android.app.AlarmManager;
import android.appwidget.AppWidgetManager;
import android.appwidget.AppWidgetProvider;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.widget.RemoteViews;
import org.json.JSONObject;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

public class MeterWidget extends AppWidgetProvider {
    public static final String REFRESH="local.codexmeter.REFRESH";
    public static final String STALE="local.codexmeter.STALE";
    @Override public void onUpdate(Context c,AppWidgetManager m,int[] ids){updateAll(c);RefreshJob.schedule(c,false);RefreshJob.schedule(c,true);}
    @Override public void onEnabled(Context c){RefreshJob.schedule(c,false);}
    @Override public void onReceive(Context c,Intent i){
        super.onReceive(c,i);
        if(REFRESH.equals(i.getAction())){RefreshJob.schedule(c,true);updateAll(c);}
        else if(STALE.equals(i.getAction()))updateAll(c);
    }
    static void updateAll(Context c){
        update(c,MeterWidget.class,R.layout.widget_horizontal);
        update(c,TallWidget.class,R.layout.widget_vertical);
        long at=(Store.snapshot(c).optLong("sampledAt",0)+181)*1000;
        if(at>System.currentTimeMillis()){
            AlarmManager alarms=(AlarmManager)c.getSystemService(Context.ALARM_SERVICE);
            PendingIntent stale=PendingIntent.getBroadcast(c,888,new Intent(c,MeterWidget.class).setAction(STALE),PendingIntent.FLAG_UPDATE_CURRENT|PendingIntent.FLAG_IMMUTABLE);
            // Inexact alarm only marks old data. No exact-alarm permission or network wakeup.
            alarms.set(AlarmManager.RTC,at,stale);
        }
    }
    static void update(Context c,Class<?> provider,int layout){
        AppWidgetManager m=AppWidgetManager.getInstance(c);
        int[] ids=m.getAppWidgetIds(new ComponentName(c,provider));
        JSONObject data=Store.snapshot(c);
        for(int id:ids){
            RemoteViews v=new RemoteViews(c.getPackageName(),layout);
            String header;
            boolean old=Store.stale(data);
            if(!Store.paired(c))header="点此配对";
            else if(data.optLong("sampledAt",0)<=0)header="尚未同步";
            else header=(old?"旧 · ":"更新 ")+new SimpleDateFormat("HH:mm",Locale.getDefault()).format(new Date(data.optLong("sampledAt")*1000));
            v.setTextViewText(R.id.status,header);
            v.setTextColor(R.id.status,old?0xFFF5B879:0xFF95A6AC);
            v.setTextViewText(R.id.five,"5h "+Store.percent(data,"fiveHour"));
            v.setTextViewText(R.id.week,"周 "+Store.percent(data,"weekly"));
            v.setTextViewText(R.id.five_reset,Store.reset(data,"fiveHour",true));
            v.setTextViewText(R.id.week_reset,Store.reset(data,"weekly",true));
            PendingIntent open=PendingIntent.getActivity(c,0,new Intent(c,MainActivity.class),PendingIntent.FLAG_UPDATE_CURRENT|PendingIntent.FLAG_IMMUTABLE);
            v.setOnClickPendingIntent(R.id.root,open);
            Intent refresh=new Intent(c,provider).setAction(REFRESH);
            v.setOnClickPendingIntent(R.id.refresh,PendingIntent.getBroadcast(c,id,refresh,PendingIntent.FLAG_UPDATE_CURRENT|PendingIntent.FLAG_IMMUTABLE));
            m.updateAppWidget(id,v);
        }
    }
}
