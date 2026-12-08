package local.codexmeter;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Paths;
import java.util.ArrayList;
import java.util.List;

public final class BandContractTest {
    static int checks;
    static final String SESSION="0123456789abcdef";
    static final long NOW=1704067200;
    static void check(boolean ok,String name){if(!ok)throw new AssertionError(name);checks++;}
    static BandPacket packet(long seq,long source,long now,Double five,Double week,Long fiveReset,Long weekReset,int offset,boolean stale){return new BandPacket(SESSION,seq,source,now,five,week,fiveReset,weekReset,offset,stale);}
    static void rejects(Runnable r){boolean failed=false;try{r.run();}catch(IllegalArgumentException e){failed=true;}check(failed,"invalid envelope rejected");}
    public static void main(String[] args)throws Exception{
        List<String> fixtures=new ArrayList<>();
        BandPacket normal=packet(1,NOW,NOW,37.5,99.9,NOW+3600,NOW+86400,480,false);fixtures.add(normal.json());
        check(!normal.stale&&normal.fiveHour==37.5,"fresh values preserved");
        BandPacket unknown=packet(2,0,NOW,Double.NaN,Double.POSITIVE_INFINITY,null,-1L,480,false);fixtures.add(unknown.json());
        check(unknown.stale&&unknown.fiveHour==null&&unknown.weekly==null&&unknown.weekReset==null,"unknown values preserved");
        BandPacket clamped=packet(3,NOW,NOW,-1.,101.,NOW-1,Long.MAX_VALUE,0,false);fixtures.add(clamped.json());
        check(clamped.fiveHour==0&&clamped.weekly==100&&clamped.weekReset==null,"invalid values normalized");
        check(!packet(4,NOW-180,NOW,1.,2.,null,null,0,false).stale,"freshness inclusive boundary");
        check(packet(5,NOW-181,NOW,1.,2.,null,null,0,false).stale,"freshness expires");
        BandPacket negative=packet(6,NOW,NOW,1.,2.,NOW+3600,NOW+7200,-30,false);fixtures.add(negative.json());
        check(negative.notificationBody().contains("01-01 00:30"),"negative half-hour timezone");
        BandPacket dst=new BandPacket(SESSION,7,NOW,NOW,3.,4.,NOW+86400,NOW+172800,new int[]{-240,-240,-300},false);fixtures.add(dst.json());
        BandPacket details=packet(8,NOW,NOW,72.,43.,NOW+3600,NOW+86400,480,false).details(860.,NOW+172800,NOW,false,NOW+259200,480,480);fixtures.add(details.json());
        check(details.json().contains("\"details\":[860.0,"),"details delivered in compact allowlist");
        check(dst.notificationBody().contains("01-01 20:00")&&dst.notificationBody().contains("01-02 19:00"),"per-event DST offsets");
        check(clamped.notificationBody().contains("等待确认"),"past reset not invented");
        check(normal.fingerprint().equals(packet(8,NOW+1,NOW+1,37.5,99.9,NOW+3600,NOW+86400,480,false).fingerprint()),"polling alone does not duplicate notifications");
        check(!normal.fingerprint().equals(packet(9,NOW+3600,NOW+3600,37.5,99.9,NOW+3600,NOW+86400,480,false).fingerprint()),"reset boundary changes notification");
        check(!BandPacket.shouldMirror("same","same",1,600001,false),"unchanged notification suppressed");
        check(!BandPacket.shouldMirror("a","b",1000,300999,false),"notification throttled before five minutes");
        check(BandPacket.shouldMirror("a","b",1000,301000,false),"notification eligible after five minutes");
        check(BandPacket.shouldMirror("a","a",1000,1001,true),"explicit test notification allowed");
        check(BandPacket.shouldMirror("a","b",1000,999,false),"wall clock rollback recovers notification policy");
        for(String s:fixtures)check(s.getBytes(StandardCharsets.UTF_8).length<=900&&!s.contains("token")&&!s.contains("host"),"small credential-free allowlist");
        rejects(()->packet(0,NOW,NOW,0.,0.,null,null,0,false));
        rejects(()->packet(9007199254740992L,NOW,NOW,0.,0.,null,null,0,false));
        rejects(()->packet(1,NOW+301,NOW,0.,0.,null,null,0,false));
        rejects(()->packet(1,NOW,NOW,0.,0.,null,null,-841,false));
        rejects(()->packet(1,NOW,Long.MAX_VALUE,0.,0.,null,null,0,false));
        BandDelivery d=new BandDelivery();d.begin(normal,100);
        check(d.take(100)==normal&&d.attempts()==1,"first send immediate");
        check(d.take(6099)==null,"retry waits six seconds");
        check(!d.ack("ffffffffffffffff",1,500)&&!d.ack(SESSION,2,500),"wrong receipt cannot confirm delivery");
        check(!d.ack(SESSION,"1",500)&&!d.ack(SESSION,1.5,500)&&!d.ack(SESSION,Double.NaN,500),"coerced or fractional ACK cannot confirm delivery");
        check(d.take(6100)==normal&&d.take(12100)==normal,"three attempts reuse identical packet");
        check(!d.timedOut(18099)&&d.timedOut(18100)&&d.take(18100)==null,"bounded ACK timeout");
        d.begin(normal,20000);check(d.ack(SESSION,1,20001)&&d.take(99999)==null,"valid ACK stops retries");
        check(!d.ack(SESSION,1,20002),"duplicate ACK ignored");
        d.begin(normal,30000);d.begin(unknown,30001);
        check(!d.ack(SESSION,1,30002)&&d.take(30002)==unknown,"new data supersedes in-flight old packet");
        d.clear();check(d.take(99999)==null&&!d.timedOut(99999),"stop clears pending retry");
        Files.write(Paths.get(args[0]),fixtures,StandardCharsets.UTF_8);
        System.out.println("PASS: "+checks+" Java packet/notification/ACK checks");
    }
}
