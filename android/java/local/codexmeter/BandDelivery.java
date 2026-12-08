package local.codexmeter;

/** Monotonic-clock ACK/retry policy, independent of Android and the Bluetooth transport. */
public final class BandDelivery {
    public static final int MAX_ATTEMPTS=3;
    public static final long RETRY_MS=6000;
    private BandPacket pending;
    private int attempts;
    private long nextDue,lastAck;
    public void begin(BandPacket packet,long now){pending=packet;attempts=0;nextDue=now;}
    public BandPacket take(long now){
        if(pending==null||now<nextDue||attempts>=MAX_ATTEMPTS)return null;
        attempts++;nextDue=now+RETRY_MS;return pending;
    }
    public boolean timedOut(long now){return pending!=null&&attempts>=MAX_ATTEMPTS&&now>=nextDue;}
    public boolean ack(String session,long sequence,long now){
        if(pending==null||!pending.session.equals(session)||pending.sequence!=sequence)return false;
        pending=null;lastAck=now;return true;
    }
    public boolean ack(String session,Object sequence,long now){
        if(!(sequence instanceof Number))return false;
        double n=((Number)sequence).doubleValue();
        if(Double.isNaN(n)||Double.isInfinite(n)||n<1||n>9007199254740991L||n!=Math.rint(n))return false;
        return ack(session,((Number)sequence).longValue(),now);
    }
    public boolean isPending(BandPacket packet){return pending==packet;}
    public void clear(){pending=null;attempts=0;nextDue=0;}
    public int attempts(){return attempts;}
    public long lastAck(){return lastAck;}
}
