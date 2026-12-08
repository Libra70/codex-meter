package local.codexmeter;

import android.app.Activity;
import android.app.AlertDialog;
import android.appwidget.AppWidgetManager;
import android.content.ComponentName;
import android.content.Intent;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.view.View;
import android.view.WindowInsets;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.ScrollView;
import android.widget.Switch;
import android.widget.TextView;
import org.json.JSONObject;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

public final class MainActivity extends Activity {
    final Handler handler=new Handler(Looper.getMainLooper());
    final ExecutorService executor=Executors.newSingleThreadExecutor();
    TextView five,week,fiveReset,weekReset,status,contact;
    ProgressBar fiveBar,weekBar;
    Button refresh;
    Switch live;
    boolean busy,resumed,restoringControls;
    final Runnable tick=new Runnable(){public void run(){if(resumed){fetch();handler.postDelayed(this,30000);}}};
    int dp(float n){return (int)(n*getResources().getDisplayMetrics().density+.5f);}
    TextView text(String s,int size,int color){TextView t=new TextView(this);t.setText(s);t.setTextSize(size);t.setTextColor(color);t.setPadding(0,dp(5),0,dp(5));return t;}
    GradientDrawable bg(int color,int radius){GradientDrawable g=new GradientDrawable();g.setColor(color);g.setCornerRadius(dp(radius));return g;}
    LinearLayout box(){LinearLayout b=new LinearLayout(this);b.setOrientation(LinearLayout.VERTICAL);b.setPadding(dp(20),dp(18),dp(20),dp(18));b.setBackground(bg(0xFF1D3038,20));LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);p.setMargins(0,dp(12),0,dp(8));b.setLayoutParams(p);return b;}
    Button button(String label,LinearLayout parent,View.OnClickListener listener){Button b=new Button(this);b.setText(label);b.setTextColor(0xFF10221E);b.setTextSize(13);b.setAllCaps(false);b.setBackgroundTintList(android.content.res.ColorStateList.valueOf(0xFF6EE7C2));LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,dp(48));p.setMargins(0,dp(8),0,dp(4));parent.addView(b,p);b.setOnClickListener(listener);return b;}
    @Override public void onCreate(Bundle saved){
        super.onCreate(saved);
        ScrollView scroll=new ScrollView(this);scroll.setFillViewport(true);scroll.setBackgroundColor(0xFF101C23);
        LinearLayout root=new LinearLayout(this);root.setOrientation(LinearLayout.VERTICAL);root.setPadding(dp(24),dp(32),dp(24),dp(28));scroll.addView(root);setContentView(scroll);
        if(Build.VERSION.SDK_INT>=30)scroll.setOnApplyWindowInsetsListener((v,insets)->{android.graphics.Insets bars=insets.getInsets(WindowInsets.Type.systemBars());root.setPadding(dp(24),bars.top+dp(24),dp(24),bars.bottom+dp(28));return insets;});
        root.addView(text("CODEX METER",12,0xFF95A6AC));
        TextView title=text("余量，一眼就知道。",26,Color.WHITE);title.setTypeface(null,Typeface.BOLD);root.addView(title);
        root.addView(text("来自你的电脑 · 额度与重置时间",12,0xFF95A6AC));
        LinearLayout f=box();root.addView(f);f.addView(text("五小时剩余",13,0xFF95A6AC));five=text("—",42,0xFF6EE7C2);f.addView(five);fiveBar=new ProgressBar(this,null,android.R.attr.progressBarStyleHorizontal);fiveBar.setMax(100);fiveBar.setProgressTintList(android.content.res.ColorStateList.valueOf(0xFF6EE7C2));f.addView(fiveBar,new LinearLayout.LayoutParams(-1,dp(5)));fiveReset=text("等待同步",12,0xFFB2C1C7);f.addView(fiveReset);
        LinearLayout w=box();root.addView(w);w.addView(text("本周剩余",13,0xFF95A6AC));week=text("—",42,0xFF8FBAF7);w.addView(week);weekBar=new ProgressBar(this,null,android.R.attr.progressBarStyleHorizontal);weekBar.setMax(100);weekBar.setProgressTintList(android.content.res.ColorStateList.valueOf(0xFF8FBAF7));w.addView(weekBar,new LinearLayout.LayoutParams(-1,dp(5)));weekReset=text("等待同步",12,0xFFB2C1C7);w.addView(weekReset);
        status=text("尚未配对",12,0xFF95A6AC);root.addView(status);contact=text("",11,0xFF748B96);root.addView(contact);
        refresh=button("立即刷新",root,v->fetch());
        button("与电脑配对 / 更换配对",root,v->pairDialog());
        button("添加桌面小组件",root,v->new AlertDialog.Builder(this).setTitle("选择小组件布局").setItems(new String[]{"横向 2×1","竖向 1×2"},(d,which)->{
            AppWidgetManager m=AppWidgetManager.getInstance(this);
            if(m.isRequestPinAppWidgetSupported())m.requestPinAppWidget(new ComponentName(this,which==0?MeterWidget.class:TallWidget.class),null,null);
            else new AlertDialog.Builder(this).setMessage("长按手机桌面空白处 → 小组件 → 额度，选择所需布局。具体尺寸由手机桌面网格决定。").setPositiveButton("知道了",null).show();
        }).show());
        live=new Switch(this);live.setText("小组件每分钟同步");live.setTextSize(13);live.setTextColor(Color.WHITE);live.setPadding(0,dp(14),0,dp(10));root.addView(live);
        live.setOnCheckedChangeListener((b,checked)->{
            if(restoringControls)return;
            if(checked){
                if(!Store.paired(this)){live.setChecked(false);status.setText("请先点击与电脑配对");return;}
                if(!BandOutputs.notificationsAllowed(this)){live.setChecked(false);status.setText("请先在系统通知设置允许通知，再开启每分钟同步");return;}
                startLive();
            }else {Store.prefs(this).edit().putBoolean("live",false).apply();LiveService.reconcile(this);}
        });
        button("小米手环 · 同步与连接",root,v->startActivity(new Intent(this,BandActivity.class)));
        button("系统通知设置",root,v->startActivity(new Intent(android.provider.Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(android.provider.Settings.EXTRA_APP_PACKAGE,getPackageName())));
        root.addView(text("开启后保留一条通知，每分钟尝试更新；后台频率仍可能受系统省电影响。关闭时约每 15 分钟尝试同步，点小组件 ↻ 可刷新。",11,0xFF748B96));
        root.addView(text("电脑需保持开机并运行额度悬浮窗。每次更新均显示来源时间；超过 3 分钟的数据会标记为旧数据。时间按手机时区显示。",11,0xFF748B96));
        try { root.addView(text("版本 "+getPackageManager().getPackageInfo(getPackageName(),0).versionName,11,0xFF748B96)); }
        catch (android.content.pm.PackageManager.NameNotFoundException ignored) {}
        RefreshJob.schedule(this,false);render();
    }
    void startLive(){Store.prefs(this).edit().putBoolean("live",true).apply();LiveService.reconcile(this);}
    void pairDialog(){
        EditText edit=new EditText(this);edit.setTextSize(12);edit.setMinLines(3);edit.setMaxLines(6);edit.setHint("粘贴电脑端的 codexmeter:// 配对码");edit.setInputType(android.text.InputType.TYPE_CLASS_TEXT|android.text.InputType.TYPE_TEXT_FLAG_MULTI_LINE|android.text.InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        LinearLayout content=new LinearLayout(this);content.setPadding(dp(20),dp(8),dp(20),0);content.addView(edit,new LinearLayout.LayoutParams(-1,-2));
        AlertDialog dialog=new AlertDialog.Builder(this).setTitle("与电脑配对").setMessage("电脑端齿轮 → 启用手机同步 → 复制配对码。两端需连接同一 Wi-Fi 或私人 VPN。").setView(content).setNegativeButton("取消",null).setPositiveButton("连接",null).create();
        dialog.setOnShowListener(v->dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(button->{try{Store.savePair(this,edit.getText().toString());MeterWidget.updateAll(this);render();fetch();dialog.dismiss();}catch(Exception ex){edit.setError(ex.getMessage());}}));dialog.show();
    }
    void fetch(){
        if(busy||!Store.paired(this))return;busy=true;refresh.setEnabled(false);refresh.setText("正在同步…");
        executor.execute(()->{Store.refresh(this);MeterWidget.updateAll(this);handler.post(()->{busy=false;if(!isDestroyed()){refresh.setEnabled(true);refresh.setText("立即刷新");render();}});});
    }
    void render(){
        JSONObject data=Store.snapshot(this);
        five.setText(Store.percent(data,"fiveHour"));week.setText(Store.percent(data,"weekly"));
        JSONObject f=data.optJSONObject("fiveHour"),w=data.optJSONObject("weekly");
        fiveBar.setProgress(f==null?0:(int)f.optDouble("remainingPercent",0));weekBar.setProgress(w==null?0:(int)w.optDouble("remainingPercent",0));
        fiveReset.setText(Store.reset(data,"fiveHour",false));weekReset.setText(Store.reset(data,"weekly",false));
        String error=Store.prefs(this).getString("error","");
        status.setText(!Store.paired(this)?"请先与电脑配对":!error.isEmpty()?error:Store.stale(data)?"数据已过期 · 请检查电脑连接":"同步正常 · App 打开时每 30 秒更新");
        status.setTextColor(Store.stale(data)||!error.isEmpty()?0xFFF5B879:0xFF95A6AC);
        long sampled=data.optLong("sampledAt",0);
        contact.setText(sampled>0?"额度来源时间："+new SimpleDateFormat("MM-dd HH:mm:ss",Locale.getDefault()).format(new Date(sampled*1000)):"还没有额度数据");
    }
    @Override protected void onResume(){super.onResume();resumed=true;restoringControls=true;live.setChecked(Store.prefs(this).getBoolean("live",false));restoringControls=false;LiveService.reconcile(this);handler.post(tick);render();}
    @Override protected void onPause(){super.onPause();resumed=false;handler.removeCallbacks(tick);}
    @Override protected void onDestroy(){handler.removeCallbacksAndMessages(null);executor.shutdownNow();super.onDestroy();}
}
