package local.codexmeter;
import android.app.job.JobInfo;
import android.app.job.JobParameters;
import android.app.job.JobScheduler;
import android.app.job.JobService;
import android.content.ComponentName;
import android.content.Context;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

public final class RefreshJob extends JobService {
    private final ExecutorService executor=Executors.newSingleThreadExecutor();
    static void schedule(Context c,boolean immediate){
        schedule(c,immediate,false);
    }
    static void schedule(Context c,boolean immediate,boolean refreshSource){
        JobScheduler jobs=(JobScheduler)c.getSystemService(JOB_SCHEDULER_SERVICE);
        int id=immediate?102:101;
        if(!immediate&&jobs.getPendingJob(id)!=null)return;
        JobInfo.Builder b=new JobInfo.Builder(id,new ComponentName(c,RefreshJob.class)).setRequiredNetworkType(JobInfo.NETWORK_TYPE_ANY);
        if(refreshSource){android.os.PersistableBundle extras=new android.os.PersistableBundle();extras.putBoolean("refreshSource",true);b.setExtras(extras);}
        if(immediate)b.setOverrideDeadline(0);else b.setPeriodic(15*60*1000L).setPersisted(true);
        jobs.schedule(b.build());
    }
    @Override public boolean onStartJob(JobParameters p){executor.execute(()->{Store.refresh(this,p.getExtras().getBoolean("refreshSource",false));MeterWidget.updateAll(this);jobFinished(p,false);});return true;}
    @Override public boolean onStopJob(JobParameters p){return true;}
    @Override public void onDestroy(){executor.shutdownNow();super.onDestroy();}
}
