package local.codexmeter;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import org.json.JSONObject;
import org.json.JSONArray;
import java.security.SecureRandom;
import java.util.TimeZone;

final class BandOutputs {
    static final String OFF="off",NATIVE="native",MIRROR="mirror";
    static String mode(Context c){return Store.prefs(c).getString("band_mode",OFF);}
    static boolean enabled(Context c){return NATIVE.equals(mode(c))||MIRROR.equals(mode(c));}
    static boolean notificationsAllowed(Context c){return ((NotificationManager)c.getSystemService(Context.NOTIFICATION_SERVICE)).areNotificationsEnabled();}
    static synchronized void setMode(Context c,String mode){
        if(!OFF.equals(mode)&&!NATIVE.equals(mode)&&!MIRROR.equals(mode))return;
        Store.prefs(c).edit().putString("band_mode",mode).apply();
        if(!NATIVE.equals(mode))BandBridge.get(c).stop();
        if(!MIRROR.equals(mode))((NotificationManager)c.getSystemService(Context.NOTIFICATION_SERVICE)).cancel(23);
        LiveService.reconcile(c);
        if(enabled(c))afterRefresh(c);
    }
    static synchronized BandPacket packet(Context c){
        String session=Store.prefs(c).getString("band_session","");
        if(!session.matches("[a-f0-9]{16}")){
            byte[] b=new byte[8];new SecureRandom().nextBytes(b);StringBuilder s=new StringBuilder();
            for(byte n:b)s.append(String.format(java.util.Locale.ROOT,"%02x",n&255));session=s.toString();
        }
        long oldSequence=Store.prefs(c).getLong("band_sequence",0);
        if(oldSequence<0||oldSequence>=9007199254740991L){
            byte[] b=new byte[8];new SecureRandom().nextBytes(b);StringBuilder s=new StringBuilder();
            for(byte n:b)s.append(String.format(java.util.Locale.ROOT,"%02x",n&255));session=s.toString();oldSequence=0;
        }
        long seq=oldSequence+1;
        Store.prefs(c).edit().putString("band_session",session).putLong("band_sequence",seq).apply();
        JSONObject data=Store.snapshot(c),five=data.optJSONObject("fiveHour"),week=data.optJSONObject("weekly");
        long now=System.currentTimeMillis()/1000,at=data.optLong("sampledAt",0);
        if(at<0||at>now+300)at=0;
        boolean stale=Store.stale(data)||!Store.prefs(c).getString("error","").isEmpty();
        TimeZone zone=TimeZone.getDefault();Long fiveAt=reset(five),weekAt=reset(week);
        int[] offsets={zone.getOffset((at>0?at:now)*1000)/60000,zone.getOffset((fiveAt!=null?fiveAt:now)*1000)/60000,zone.getOffset((weekAt!=null?weekAt:now)*1000)/60000};
        JSONObject wb=data.optJSONObject("workBuddy");
        Double balance=wb==null||wb.isNull("totalRemaining")?null:wb.optDouble("totalRemaining",Double.NaN);
        Long expiry=validEpoch(wb==null?0:wb.optLong("nextExpiry",0));
        Long sample=validEpoch(wb==null?0:wb.optLong("sampledAt",0));
        boolean wbStale=wb==null||wb.optBoolean("stale",true)||sample==null||now-sample>900||sample>now+300||!Store.prefs(c).getString("error","").isEmpty();
        Long card=null;JSONArray cards=data.optJSONArray("cards");
        if(cards!=null)for(int i=0;i<cards.length();i++){
            JSONObject row=cards.optJSONObject(i);if(row==null||!"available".equalsIgnoreCase(row.optString("status")))continue;
            Long candidate=validEpoch(row.optLong("expiresAt",0));
            if(candidate!=null&&candidate>now&&(card==null||candidate<card))card=candidate;
        }
        int wbZone=zone.getOffset((expiry==null?now:expiry)*1000)/60000,cardZone=zone.getOffset((card==null?now:card)*1000)/60000;
        return new BandPacket(session,seq,at,now,percent(five),percent(week),fiveAt,weekAt,offsets,stale)
            .details(balance,expiry,sample,wbStale,card,wbZone,cardZone);
    }
    static Long validEpoch(long n){return n>0&&n<=253402300799L?n:null;}
    static Double percent(JSONObject w){if(w==null||w.isNull("remainingPercent"))return null;double n=w.optDouble("remainingPercent",Double.NaN);return Double.isNaN(n)?null:n;}
    static Long reset(JSONObject w){long n=w==null?0:w.optLong("resetsAt",0);return n>0&&n<=253402300799L?n:null;}
    static void afterRefresh(Context c){
        Context app=c.getApplicationContext();String mode=mode(app);
        if(NATIVE.equals(mode)&&LiveService.running())BandBridge.get(app).push();
        else if(MIRROR.equals(mode))mirror(app,false);
    }
    static synchronized void mirror(Context c,boolean force){
        if(!MIRROR.equals(mode(c))||!notificationsAllowed(c))return;
        BandPacket p=packet(c);
        if(!force&&p.sourceTime==0)return;
        String fingerprint=p.fingerprint();long now=System.currentTimeMillis();
        if(!BandPacket.shouldMirror(Store.prefs(c).getString("band_mirror_fingerprint",""),fingerprint,Store.prefs(c).getLong("band_mirror_posted",0),now,force))return;
        NotificationManager m=(NotificationManager)c.getSystemService(Context.NOTIFICATION_SERVICE);
        NotificationChannel channel=new NotificationChannel("band_mirror","手环额度通知",NotificationManager.IMPORTANCE_DEFAULT);
        channel.setDescription("用于小米运动健康的应用通知转发；自动变化最多每五分钟发送一次");
        channel.setSound(null,null);channel.enableVibration(false);m.createNotificationChannel(channel);
        PendingIntent open=PendingIntent.getActivity(c,23,new Intent(c,BandActivity.class),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        Notification n=new Notification.Builder(c,"band_mirror").setSmallIcon(R.drawable.ic_meter).setContentTitle(p.notificationTitle())
            .setContentText(p.notificationBody()).setStyle(new Notification.BigTextStyle().bigText(p.notificationBody()))
            .setContentIntent(open).setAutoCancel(false).setOnlyAlertOnce(!force).setVisibility(Notification.VISIBILITY_PRIVATE).setShowWhen(true).build();
        if(force)m.cancel(23);
        try{m.notify(23,n);}catch(SecurityException e){return;}
        Store.prefs(c).edit().putString("band_mirror_fingerprint",fingerprint).putLong("band_mirror_posted",now).apply();
    }
    static synchronized void disableAll(Context c){
        Store.prefs(c).edit().putString("band_mode",OFF).apply();
        BandBridge.get(c).stop();((NotificationManager)c.getSystemService(Context.NOTIFICATION_SERVICE)).cancel(23);
    }
}
