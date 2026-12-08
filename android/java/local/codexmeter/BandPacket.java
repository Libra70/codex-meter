package local.codexmeter;

import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;
import java.util.SimpleTimeZone;

/** Small, credential-free protocol. Pure Java so the wire contract can be tested on a JVM. */
public final class BandPacket {
    public final String session;
    public final long sequence, sourceTime, sentAt;
    public final Double fiveHour, weekly;
    public final Long fiveReset, weekReset;
    public final int timezoneMinutes;
    private final int fiveResetOffset,weekResetOffset;
    public final boolean stale;
    private Double buddyBalance;
    private Long buddyExpiry,buddySample,cardExpiry;
    private boolean buddyStale,detailsIncluded;
    private int buddyOffset,cardOffset;
    public BandPacket(String session,long sequence,long sourceTime,long sentAt,Double fiveHour,Double weekly,
                      Long fiveReset,Long weekReset,int timezoneMinutes,boolean stale) {
        this(session,sequence,sourceTime,sentAt,fiveHour,weekly,fiveReset,weekReset,new int[]{timezoneMinutes,timezoneMinutes,timezoneMinutes},stale);
    }
    public BandPacket(String session,long sequence,long sourceTime,long sentAt,Double fiveHour,Double weekly,
                      Long fiveReset,Long weekReset,int[] offsets,boolean stale) {
        if(session==null||!session.matches("[a-f0-9]{16}")||sequence<1||sequence>9007199254740991L)throw new IllegalArgumentException("Invalid envelope");
        if(sourceTime<0||sourceTime>253402300799L||sentAt<1||sentAt>253402300799L||sourceTime>sentAt+300||offsets==null||offsets.length!=3)throw new IllegalArgumentException("Invalid time");
        for(int offset:offsets)if(offset < -840||offset>840)throw new IllegalArgumentException("Invalid timezone");
        this.session=session;this.sequence=sequence;this.sourceTime=sourceTime;this.sentAt=sentAt;
        this.fiveHour=percent(fiveHour);this.weekly=percent(weekly);this.fiveReset=epoch(fiveReset);this.weekReset=epoch(weekReset);
        this.timezoneMinutes=offsets[0];this.fiveResetOffset=offsets[1];this.weekResetOffset=offsets[2];this.stale=stale||sourceTime==0||sentAt-sourceTime>180;
    }
    static Double percent(Double d){return d==null||Double.isNaN(d)||Double.isInfinite(d)?null:Math.max(0,Math.min(100,d));}
    static Long epoch(Long n){return n==null||n<=0||n>253402300799L?null:n;}
    static String number(Double d){return d==null?"null":Double.toString(d);}
    BandPacket details(Double balance,Long expiry,Long sample,boolean old,Long card,int buddyZone,int cardZone){
        detailsIncluded=true;buddyBalance=balance!=null&&Double.isFinite(balance)&&balance>=0&&balance<=1e12?balance:null;
        buddyExpiry=epoch(expiry);buddySample=epoch(sample);buddyStale=old;cardExpiry=epoch(card);
        buddyOffset=Math.max(-840,Math.min(840,buddyZone));cardOffset=Math.max(-840,Math.min(840,cardZone));return this;
    }
    public String json(){
        String s="{\"v\":1,\"type\":\"quota.snapshot\",\"session\":\""+session+"\",\"sequence\":"+sequence+
            ",\"sourceTime\":"+sourceTime+",\"sentAt\":"+sentAt+",\"remaining\":["+number(fiveHour)+","+number(weekly)+
            "],\"resetAt\":["+(fiveReset==null?"null":fiveReset)+","+(weekReset==null?"null":weekReset)+
            "],\"offsetMinutes\":["+timezoneMinutes+","+fiveResetOffset+","+weekResetOffset+"],\"stale\":"+stale+
            (detailsIncluded?",\"details\":["+number(buddyBalance)+","+buddyExpiry+","+buddySample+","+buddyStale+","+cardExpiry+","+buddyOffset+","+cardOffset+"]":"")+"}";
        if(s.getBytes(StandardCharsets.UTF_8).length>900)throw new IllegalStateException("Packet too large");
        return s;
    }
    static String pct(Double d){return d==null?"—":String.format(Locale.ROOT,d==Math.rint(d)?"%.0f%%":"%.1f%%",d);}
    String date(Long time,int offset){
        if(time==null)return "未知";
        if(time<=sentAt)return "等待确认";
        SimpleDateFormat f=new SimpleDateFormat("MM-dd HH:mm",Locale.ROOT);
        f.setTimeZone(new SimpleTimeZone(offset*60000,"phone"));
        return f.format(new Date(time*1000));
    }
    public String notificationTitle(){return "Codex 5h "+pct(fiveHour)+" · 周 "+pct(weekly)+(stale?" · 旧数据":"");}
    public String notificationBody(){
        SimpleDateFormat f=new SimpleDateFormat("MM-dd HH:mm",Locale.ROOT);f.setTimeZone(new SimpleTimeZone(timezoneMinutes*60000,"phone"));
        String updated=sourceTime>0?f.format(new Date(sourceTime*1000)):"尚未取得";
        return "5h重置 "+date(fiveReset,fiveResetOffset)+"\n周重置 "+date(weekReset,weekResetOffset)+"\n来源 "+updated+(stale?"，请检查电脑连接":"");
    }
    /** Excludes sentAt/sequence so notifications do not repeat merely because a poll ran. */
    public String fingerprint(){return number(fiveHour)+"|"+number(weekly)+"|"+fiveReset+"|"+weekReset+"|"+stale+"|"+timezoneMinutes+","+fiveResetOffset+","+weekResetOffset+"|"+(fiveReset!=null&&fiveReset<=sentAt)+"|"+(weekReset!=null&&weekReset<=sentAt);}
    public static boolean shouldMirror(String previous,String next,long lastPosted,long now,boolean force){
        return force||(!next.equals(previous)&&(lastPosted==0||now-lastPosted>=300000||now<lastPosted));
    }
}
