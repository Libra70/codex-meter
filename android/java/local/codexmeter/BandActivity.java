package local.codexmeter;

import android.app.Activity;
import android.content.Intent;
import android.graphics.Color;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.provider.Settings;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.RadioButton;
import android.widget.RadioGroup;
import android.widget.ScrollView;
import android.widget.TextView;
import com.xiaomi.xms.wearable.node.Node;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

/** Opt-in settings. No dialogs, SDK permission request, or external app launch occurs automatically. */
public final class BandActivity extends Activity {
    private final Handler handler=new Handler(Looper.getMainLooper());
    private TextView status,note,ack;
    private RadioGroup modes,devices;
    private boolean rendering;
    private String deviceKey="";
    private final Runnable tick=new Runnable(){public void run(){render();handler.postDelayed(this,1000);}};
    int dp(int n){return Math.round(n*getResources().getDisplayMetrics().density);}
    TextView text(String value,int size){TextView t=new TextView(this);t.setText(value);t.setTextSize(size);t.setTextColor(0xFFB2C1C7);t.setPadding(0,dp(6),0,dp(6));return t;}
    void button(LinearLayout root,String title,Runnable action){Button b=new Button(this);b.setText(title);b.setAllCaps(false);root.addView(b,new LinearLayout.LayoutParams(-1,-2));b.setOnClickListener(v->action.run());}
    void open(Intent intent){try{startActivity(intent);}catch(RuntimeException e){note.setText("这个入口暂不可用，请从系统设置手动打开。");}}
    @Override public void onCreate(Bundle b){
        super.onCreate(b);
        ScrollView scroll=new ScrollView(this);LinearLayout root=new LinearLayout(this);root.setOrientation(1);root.setPadding(dp(22),dp(24),dp(22),dp(30));root.setBackgroundColor(0xFF101C23);scroll.addView(root);setContentView(scroll);
        if(android.os.Build.VERSION.SDK_INT>=30)scroll.setOnApplyWindowInsetsListener((v,insets)->{android.graphics.Insets bars=insets.getInsets(android.view.WindowInsets.Type.systemBars());root.setPadding(dp(22),bars.top+dp(24),dp(22),bars.bottom+dp(30));return insets;});
        TextView title=text("小米手环",24);title.setTextColor(Color.WHITE);root.addView(title);
        root.addView(text("手机从电脑读取额度，再通过小米运动健康同步给手环。不会读取账号密码或替换表盘。",13));
        modes=new RadioGroup(this);
        String[] labels={"关闭手环同步","手环独立额度页 · Vela 快应用","通知转发 · 兼容其他型号"};
        for(int i=0;i<labels.length;i++){RadioButton radio=new RadioButton(this);radio.setId(100+i);radio.setText(labels[i]);radio.setTextSize(14);radio.setTextColor(Color.WHITE);modes.addView(radio);}
        root.addView(modes);
        note=text("",12);note.setTextColor(0xFFF5B879);root.addView(note);
        modes.setOnCheckedChangeListener((group,id)->{
            if(rendering)return;
            String mode=id==101?BandOutputs.NATIVE:id==102?BandOutputs.MIRROR:BandOutputs.OFF;
            if(!BandOutputs.OFF.equals(mode)&&(!Store.paired(this)||!BandOutputs.notificationsAllowed(this))){
                note.setText(!Store.paired(this)?"请先返回首页与电脑配对，再选择手环模式。":"请先通过下方系统通知设置允许通知，再开启手环同步。");render();return;
            }
            note.setText("");BandOutputs.setMode(this,mode);render();
        });
        status=text("",14);root.addView(status);ack=text("",12);root.addView(ack);
        root.addView(text("目标设备",13));devices=new RadioGroup(this);root.addView(devices);
        button(root,"检查连接",()->{BandBridge.get(this).check();render();});
        button(root,"授权所选小米设备",()->{BandBridge.get(this).authorize();render();});
        button(root,"在手环打开额度页",()->BandBridge.get(this).openWatch());
        button(root,"同步当前额度",()->{BandOutputs.afterRefresh(this);RefreshJob.schedule(this,true);render();});
        button(root,"发送一条额度通知",()->{if(BandOutputs.MIRROR.equals(BandOutputs.mode(this)))BandOutputs.mirror(this,true);else note.setText("先选择通知转发模式，再发送测试通知。");});
        button(root,"系统通知设置",()->open(new Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE,getPackageName())));
        button(root,"打开小米运动健康",()->{
            Intent launch=getPackageManager().getLaunchIntentForPackage("com.mi.health");
            if(launch==null)launch=getPackageManager().getLaunchIntentForPackage("com.xiaomi.wearable");
            if(launch==null)note.setText("未找到小米运动健康，请保留手环现有绑定并安装官方应用。");else open(launch);
        });
        root.addView(text("独立额度页需要支持 Vela 快应用的手环、可安装 RPK 的固件，以及同一发布包里的 APK + RPK。不能只凭产品代数确认兼容。手环额度页打开时会请求同步；离线仍显示来源时间，超过三分钟标记旧数据。",12));
        root.addView(text("通知模式：在小米运动健康或 Zepp Life 的应用通知中允许「额度」。自动变化最多每五分钟发一条；通知历史不能当作实时额度。手机通知静音仍可能触发手环振动，取决于手环设置。",12));
        root.addView(text("关闭模式会取消额度转发通知；常驻通知中的「停止全部同步」会同时关闭小组件每分钟模式与手环模式。手机重启后不会自动恢复常驻服务，打开 App 后恢复已选设置。",12));
        button(root,"返回额度首页",()->finish());render();
    }
    void render(){
        rendering=true;
        String mode=BandOutputs.mode(this);
        modes.check(BandOutputs.NATIVE.equals(mode)?101:BandOutputs.MIRROR.equals(mode)?102:100);
        BandBridge bridge=BandBridge.get(this);
        status.setText(BandOutputs.NATIVE.equals(mode)?bridge.status():BandOutputs.MIRROR.equals(mode)?"通知转发已选择 · 请在绑定 App 开启「额度」通知":"手环同步已关闭");
        String error=Store.prefs(this).getString("band_runtime_error","");
        String received=bridge.lastAck()>0?"最近手环确认："+new SimpleDateFormat("MM-dd HH:mm:ss",Locale.getDefault()).format(new Date(bridge.lastAck())):"尚未取得手环收取确认";
        ack.setText((LiveService.running()?"每分钟同步运行中":"后台同步尚未运行")+"\n"+received+(error.isEmpty()?"":"\n"+error));
        StringBuilder key=new StringBuilder(mode);
        for(Node node:bridge.nodes())key.append('|').append(node.id).append(':').append(node.name);
        key.append('|').append(bridge.selectedNode());
        if(!deviceKey.equals(key.toString())){
            deviceKey=key.toString();devices.removeAllViews();
            for(Node node:bridge.nodes()){
                RadioButton radio=new RadioButton(this);radio.setText(node.name==null?"小米设备":node.name);radio.setTextColor(Color.WHITE);radio.setChecked(node.id.equals(bridge.selectedNode()));
                radio.setOnClickListener(v->bridge.choose(node.id));devices.addView(radio);
            }
        }
        rendering=false;
    }
    @Override protected void onResume(){super.onResume();LiveService.reconcile(this);handler.post(tick);}
    @Override protected void onPause(){handler.removeCallbacks(tick);super.onPause();}
    @Override protected void onDestroy(){handler.removeCallbacksAndMessages(null);super.onDestroy();}
}
