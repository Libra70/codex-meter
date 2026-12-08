package local.codexmeter;

import android.content.Context;
import android.content.SharedPreferences;
import android.net.Uri;
import org.json.JSONObject;
import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.net.URL;
import java.security.MessageDigest;
import java.security.cert.CertificateException;
import java.security.cert.X509Certificate;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;
import java.util.concurrent.atomic.AtomicBoolean;
import javax.net.ssl.HttpsURLConnection;
import javax.net.ssl.SSLContext;
import javax.net.ssl.TrustManager;
import javax.net.ssl.X509TrustManager;

final class Store {
    private static final Object LOCK = new Object();
    private static final AtomicBoolean FETCHING = new AtomicBoolean();
    static SharedPreferences prefs(Context c) { return c.getSharedPreferences("meter", Context.MODE_PRIVATE); }
    static final class Pair {
        final String host, token, fingerprint;
        final int port;
        Pair(String input) throws Exception {
            Uri uri = Uri.parse(input.trim());
            if (!"codexmeter".equals(uri.getScheme()) || !"pair".equals(uri.getHost())) throw new Exception("请粘贴电脑端复制的完整配对码");
            host = uri.getQueryParameter("host"); token = uri.getQueryParameter("token"); fingerprint = uri.getQueryParameter("fp");
            port = Integer.parseInt(uri.getQueryParameter("port"));
            if (host == null || host.length()>253 || !host.matches("[a-zA-Z0-9][a-zA-Z0-9.\\-]*") || port < 1 || port > 65535
                || token == null || !token.matches("[0-9a-fA-F]{64}") || fingerprint == null || !fingerprint.matches("[0-9a-fA-F]{64}")) throw new Exception("配对码不完整或格式错误");
        }
    }
    static boolean paired(Context c) { return !prefs(c).getString("pair", "").isEmpty(); }
    static void savePair(Context c, String value) throws Exception {
        new Pair(value);
        synchronized (LOCK) {
            String old = prefs(c).getString("pair", "");
            if (!old.equals(value.trim())) prefs(c).edit().putString("pair", value.trim()).remove("snapshot").remove("error").apply();
        }
    }
    static JSONObject snapshot(Context c) {
        try { return new JSONObject(prefs(c).getString("snapshot", "{}")); } catch (Exception e) { return new JSONObject(); }
    }
    static boolean stale(JSONObject data) { long now=System.currentTimeMillis()/1000,at=data.optLong("sampledAt",0); return data.optBoolean("stale", true) || at<=0 || now-at>180 || at>now+300; }
    static String percent(JSONObject data, String key) {
        JSONObject w=data.optJSONObject(key);
        if (w==null || w.isNull("remainingPercent")) return "—";
        double n=w.optDouble("remainingPercent",Double.NaN);
        if (Double.isNaN(n)||Double.isInfinite(n)) return "—";
        n=Math.min(100,Math.max(0,n));
        return String.format(Locale.getDefault(), n==Math.rint(n)?"%.0f%%":"%.1f%%",n);
    }
    static String reset(JSONObject data, String key, boolean compact) {
        JSONObject w=data.optJSONObject(key);
        long t=w==null?0:w.optLong("resetsAt",0);
        if(t<=0)return "重置时间未知";
        if(t<=System.currentTimeMillis()/1000)return compact?"待更新":"已到重置时间，等待电脑更新";
        return new SimpleDateFormat(compact?"MM-dd HH:mm":"MM-dd HH:mm:ss",Locale.getDefault()).format(new Date(t*1000))+(compact?"":" 重置");
    }
    static String refresh(Context c) { return refresh(c,false); }
    static String refresh(Context c, boolean refreshSource) {
        SharedPreferences p=prefs(c);
        String code=p.getString("pair", "");
        if(code.isEmpty())return "请先与电脑配对";
        if(!FETCHING.compareAndSet(false,true))return null;
        HttpsURLConnection conn=null;
        try {
            Pair pair=new Pair(code);
            SSLContext tls=SSLContext.getInstance("TLS");
            tls.init(null,new TrustManager[]{new X509TrustManager(){
                public X509Certificate[] getAcceptedIssuers(){return new X509Certificate[0];}
                public void checkClientTrusted(X509Certificate[] chain,String auth)throws CertificateException{throw new CertificateException("No client certificates");}
                public void checkServerTrusted(X509Certificate[] chain,String auth)throws CertificateException{
                    try{
                        if(chain==null||chain.length==0)throw new CertificateException("No server certificate");
                        byte[] digest=MessageDigest.getInstance("SHA-256").digest(chain[0].getEncoded());
                        byte[] expected=new byte[32];
                        for(int i=0;i<32;i++)expected[i]=(byte)Integer.parseInt(pair.fingerprint.substring(i*2,i*2+2),16);
                        if(!MessageDigest.isEqual(digest,expected))throw new CertificateException("Pairing certificate mismatch");
                        chain[0].checkValidity();
                    }catch(Exception ex){throw new CertificateException(ex);}
                }
            }},null);
            conn=(HttpsURLConnection)new URL("https://"+pair.host+":"+pair.port+(refreshSource?"/v1/refresh":"/v1/usage")).openConnection();
            conn.setSSLSocketFactory(tls.getSocketFactory());
            // Identity is the exact SHA-256 pinned certificate, rather than a public DNS hostname.
            conn.setHostnameVerifier((hostname,session)->hostname.equals(pair.host));
            conn.setConnectTimeout(5000);conn.setReadTimeout(refreshSource?35000:5000);conn.setInstanceFollowRedirects(false);
            conn.setRequestProperty("Authorization","Bearer "+pair.token);
            conn.setRequestProperty("Accept","application/json");
            int status=conn.getResponseCode();
            if(status==401)throw new Exception("配对已失效，请从电脑复制新的配对码");
            if(status!=200)throw new Exception("电脑同步服务返回 "+status);
            ByteArrayOutputStream bytes=new ByteArrayOutputStream();
            try(InputStream stream=conn.getInputStream()){
                byte[] b=new byte[2048];int n;
                while((n=stream.read(b))!=-1){bytes.write(b,0,n);if(bytes.size()>65536)throw new Exception("同步数据过大");}
            }
            JSONObject data=new JSONObject(bytes.toString("UTF-8"));
            if(data.optInt("schemaVersion")!=1)throw new Exception("请更新手机 App，数据格式不兼容");
            synchronized(LOCK){if(code.equals(p.getString("pair","")))p.edit().putString("snapshot",data.toString()).remove("error").putLong("lastContact",System.currentTimeMillis()).apply();}
            return null;
        } catch(Exception ex){
            String error=ex instanceof javax.net.ssl.SSLException?"证书验证失败，请重新配对并检查手机时间":
                ex instanceof java.io.IOException?"无法连接电脑，请检查电脑是否开机、同步开关、Wi-Fi 和防火墙":ex.getMessage();
            synchronized(LOCK){if(code.equals(p.getString("pair","")))p.edit().putString("error",error==null?"同步失败":error).apply();}
            return error;
        } finally {if(conn!=null)conn.disconnect();FETCHING.set(false);BandOutputs.afterRefresh(c);}
    }
}
