package local.codexmeter;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
public final class BootReceiver extends BroadcastReceiver {
    @Override public void onReceive(Context c,Intent i){RefreshJob.schedule(c,false);MeterWidget.updateAll(c);}
}
