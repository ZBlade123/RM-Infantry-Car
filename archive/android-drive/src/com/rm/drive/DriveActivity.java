package com.rm.drive;

import android.Manifest;
import android.app.Activity;
import android.app.AlertDialog;
import android.bluetooth.BluetoothAdapter;
import android.bluetooth.BluetoothDevice;
import android.bluetooth.BluetoothManager;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.SystemClock;
import android.provider.Settings;
import android.view.Gravity;
import android.view.HapticFeedbackConstants;
import android.view.MotionEvent;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

import java.util.ArrayList;

public final class DriveActivity extends Activity implements BtSession.Events {
    private static final int BG = 0xff0d1b24, PANEL = 0xff142630, TEAL = 0xff78dfcb, AMBER = 0xffffc578;
    private final Handler handler = new Handler();
    private BtSession session, retryAfterClose;
    private String lastReport;
    private Stick drive, trainer;
    private Button link, brake, speed, query, pulse;
    private TextView state, vector, angles, feedback;
    private boolean locked, liveInput, leftHeld, rightHeld;
    private float right, forward, pan, tilt, yaw, pitch;
    private int pace = 300, shots;
    private long lastTick;
    private String lastVector = "", lastAngle = "";
    private final Runnable tick = new Runnable() {
        @Override public void run() {
            long now = SystemClock.elapsedRealtime();
            float dt = Math.min(100, now-lastTick) / 1000f;
            lastTick = now;
            yaw = Math.max(-90, Math.min(90, yaw+pan*60*dt));
            pitch = Math.max(-60, Math.min(60, pitch+tilt*60*dt));
            showAngles(); publish(); handler.postDelayed(this, 50);
        }
    };
    @Override public void onCreate(Bundle saved) {
        super.onCreate(saved);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON | WindowManager.LayoutParams.FLAG_FULLSCREEN);
        makeScreen();
    }
    @Override protected void onResume() { super.onResume(); lastTick = SystemClock.elapsedRealtime(); handler.post(tick); }
    @Override protected void onPause() { handler.removeCallbacks(tick); disconnect("离线练习"); super.onPause(); }
    @Override public void onWindowFocusChanged(boolean focused) {
        super.onWindowFocusChanged(focused);
        if (!focused && drive != null) clearInputs();
    }
    private int dp(float n) { return (int)(n*getResources().getDisplayMetrics().density+.5f); }
    private GradientDrawable fill(int color, int radius) {
        GradientDrawable bg = new GradientDrawable(); bg.setColor(color); bg.setCornerRadius(dp(radius)); return bg;
    }
    private LinearLayout group(boolean vertical) {
        LinearLayout row = new LinearLayout(this); row.setMotionEventSplittingEnabled(true);
        row.setOrientation(vertical ? LinearLayout.VERTICAL : LinearLayout.HORIZONTAL); return row;
    }
    private TextView text(String value, int size, int color) {
        TextView t = new TextView(this); t.setText(value); t.setTextSize(size); t.setTextColor(color);
        t.setGravity(Gravity.CENTER_VERTICAL); t.setMaxLines(2); return t;
    }
    private Button button(String name, int color, Runnable click) {
        Button b = new Button(this); b.setAllCaps(false); b.setText(name); b.setTextSize(14); b.setSingleLine();
        b.setMinWidth(0); b.setMinimumWidth(0); b.setMinHeight(0); b.setMinimumHeight(0);
        b.setPadding(dp(5), 0, dp(5), 0); b.setTextColor(0xff10202a); b.setBackground(fill(color, 9));
        if (click != null) b.setOnClickListener(v -> click.run());
        return b;
    }
    private void item(LinearLayout row, View v, float weight) {
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, -1, weight); p.setMargins(dp(2), 0, dp(2), 0); row.addView(v, p);
    }
    private LinearLayout panel(LinearLayout body, String name, int accent) {
        LinearLayout p = group(true); p.setPadding(dp(8),dp(4),dp(8),dp(5)); p.setBackground(fill(PANEL, 14)); item(body,p,1);
        TextView t = text(name, 16, accent); t.setTypeface(Typeface.DEFAULT_BOLD); p.addView(t, -1, dp(24)); return p;
    }
    private void makeScreen() {
        LinearLayout root = group(true); root.setPadding(dp(8), dp(3), dp(8), dp(3)); root.setBackgroundColor(BG);
        LinearLayout top = group(false); root.addView(top, -1, dp(43));
        state = text("离线练习", 15, TEAL); item(top,state,2.7f);
        link = button("连接蓝牙", TEAL, () -> { if (session == null) chooseDevice(); else disconnect("已断开 · 离线练习"); }); item(top,link,1);
        query = button("连接记录", 0xffccd9df, () -> {
            if (session != null && liveInput) {
                session.control.requestStatus();
                feedback.setText("停车后查询，等候车端回传…");
            } else showReport();
        }); item(top,query,.95f);
        brake = button("急停", 0xffff9187, () -> setBrake(!locked)); item(top,brake,.85f);
        LinearLayout body = group(false); LinearLayout.LayoutParams mid = new LinearLayout.LayoutParams(-1,0,1); mid.setMargins(0,dp(5),0,0); root.addView(body,mid);
        LinearLayout a = panel(body,"底盘驾驶",TEAL);
        vector = text("",12,0xffcee1e9); a.addView(vector,-1,dp(20));
        drive = new Stick(this,TEAL,"底盘摇杆，向上前进，左右平移", (x,y) -> { right = x; forward = y; publish(); });
        a.addView(drive,new LinearLayout.LayoutParams(-1,0,1));
        LinearLayout ops = group(false); a.addView(ops,-1,dp(41));
        item(ops,turnKey(true),1);
        speed = button("低速 300",0xffc7e1df, () -> { pace = pace == 300 ? 600 : pace == 600 ? 1000 : 300; speed.setText(pace == 300 ? "低速 300" : pace == 600 ? "中速 600" : "高速 1000"); publish(); }); item(ops,speed,1.25f);
        item(ops,turnKey(false),1);
        LinearLayout b = panel(body,"云台演练 · 仅手机",AMBER);
        angles = text("",12,0xffe6d6c0); b.addView(angles,-1,dp(20));
        trainer = new Stick(this,AMBER,"模拟云台方向",(x,y) -> {pan=x;tilt=y;}); b.addView(trainer,new LinearLayout.LayoutParams(-1,0,1));
        LinearLayout sim = group(false); b.addView(sim,-1,dp(41));
        item(sim,button("回中",0xffe4d6be, () -> { trainer.reset(); yaw=pitch=0; showAngles(); }),.7f);
        pulse = button("模拟发射 · 0",AMBER, () -> { pulse.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY); pulse.setText("模拟发射 · " + ++shots); }); item(sim,pulse,1.4f);
        feedback = text("左杆平移，按住左转或右转旋转，松手停车。",12,0xffb3c4cd); root.addView(feedback,-1,dp(27));
        setContentView(root); query.setEnabled(false); showAngles(); publish();
    }
    private Button turnKey(final boolean left) {
        Button b = button(left ? "左转" : "右转", 0xffa5c7d2, null);
        b.setOnTouchListener((v,e) -> {
            int a=e.getActionMasked();
            if (a == MotionEvent.ACTION_DOWN || a == MotionEvent.ACTION_UP || a == MotionEvent.ACTION_CANCEL || a == MotionEvent.ACTION_POINTER_UP) {
                boolean on = a == MotionEvent.ACTION_DOWN && !locked;
                if (left) leftHeld=on; else rightHeld=on;
                b.setPressed(on); publish();
            }
            return true;
        }); return b;
    }
    private void showAngles() {
        String s = "偏航 " + Math.round(yaw) + "°    俯仰 " + Math.round(pitch) + "°";
        if (!s.equals(lastAngle)) { angles.setText(s); lastAngle=s; }
    }
    private void publish() {
        int vx = locked ? 0 : Math.round(forward*pace), vy = locked ? 0 : Math.round(-right*pace);
        int wz = locked || leftHeld == rightHeld ? 0 : leftHeld ? pace : -pace;
        if (session != null && liveInput) session.control.input(vx,vy,wz,SystemClock.elapsedRealtime());
        String s = "前 " + vx + "    左 " + vy + "    转 " + wz;
        if (!s.equals(lastVector)) { vector.setText(s); lastVector=s; }
    }
    private void clearInputs() {
        leftHeld=rightHeld=false; drive.reset(); trainer.reset();
        if (session != null) session.control.stop();
    }
    private void setBrake(boolean on) {
        locked=on; clearInputs(); brake.setText(on ? "解除急停" : "急停"); drive.setEnabled(!on);
        feedback.setText(on ? "已锁定底盘输入" : "重新推动摇杆开始驾驶");
    }
    private void disconnect(String note) {
        BtSession old=session; session=null; liveInput=false; retryAfterClose=null;
        if (old != null) lastReport = note + "\n" + old.control.report();
        if (old != null) old.finish();
        setBrake(false); state.setText(note); link.setText("连接蓝牙"); query.setText("连接记录"); query.setEnabled(lastReport != null);
        feedback.setText("左杆平移，按住左转或右转旋转，松手停车。");
    }
    private void showReport() {
        final BtSession source = session;
        String report = source == null ? lastReport : state.getText() + "\n" + source.control.report();
        if (report == null) return;
        AlertDialog.Builder dialog = new AlertDialog.Builder(this).setTitle("连接记录 · 1.2")
            .setMessage(report).setNegativeButton("关闭", null).setNeutralButton("复制", (d, w) -> {
                ClipboardManager clipboard = (ClipboardManager)getSystemService(CLIPBOARD_SERVICE);
                if (clipboard != null) clipboard.setPrimaryClip(ClipData.newPlainText("麦轮驾驶台连接记录", report));
            });
        if (source != null && source.control.observing()) dialog.setPositiveButton("重新连接", (d, w) -> {
            if (session != source) return;
            retryAfterClose = source;
            state.setText("正在重新连接…");
            source.finish();
        });
        dialog.show();
    }
    private void chooseDevice() {
        clearInputs();
        if (Build.VERSION.SDK_INT >= 31 && checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(new String[]{Manifest.permission.BLUETOOTH_CONNECT}, 17); return;
        }
        try {
            BluetoothManager m = (BluetoothManager)getSystemService(BLUETOOTH_SERVICE);
            BluetoothAdapter bt = m == null ? null : m.getAdapter();
            if (bt == null) { state.setText("本机无经典蓝牙 · 可离线练习"); return; }
            ArrayList<BluetoothDevice> devices = new ArrayList<>();
            if (bt.isEnabled()) for (BluetoothDevice d : bt.getBondedDevices())
                if (d.getType() != BluetoothDevice.DEVICE_TYPE_LE) devices.add(d);
            String[] labels = new String[devices.size()];
            for (int i=0;i<labels.length;i++) {
                BluetoothDevice d=devices.get(i); labels[i]=(d.getName()==null ? "蓝牙设备" : d.getName()) + "   " + d.getAddress();
            }
            AlertDialog.Builder dialog = new AlertDialog.Builder(this).setTitle("选择已配对的车载蓝牙");
            if (devices.isEmpty()) dialog.setMessage("请在系统蓝牙设置中配对车载模块（本车为 JDY-33），再返回连接。");
            else dialog.setItems(labels,(dlg,i) -> connect(devices.get(i)));
            dialog.setNegativeButton("取消",null).setNeutralButton("蓝牙设置",(dlg,i) -> startActivity(new Intent(Settings.ACTION_BLUETOOTH_SETTINGS))).show();
        } catch (SecurityException e) { state.setText("缺少附近设备权限 · 可离线练习"); }
    }
    @Override public void onRequestPermissionsResult(int code,String[] perms,int[] results) {
        super.onRequestPermissionsResult(code,perms,results);
        if (code==17 && results.length>0 && results[0]==PackageManager.PERMISSION_GRANTED) chooseDevice();
        else state.setText("需要附近设备权限才能连接");
    }
    private void connect(BluetoothDevice device) {
        disconnect("正在打开蓝牙通道…"); query.setEnabled(true); link.setText("断开");
        session=new BtSession(device,this); session.start();
    }
    @Override public void status(BtSession source,String s) { runOnUiThread(() -> {
        if (session != source) return;
        clearInputs();
        liveInput = source.control.ready();
        state.setText(s); query.setEnabled(true); query.setText(liveInput ? "读车况" : "连接记录");
        if (source.control.observing()) feedback.setText("点「连接记录」查看回包或重新连接。驾驶已锁定。");
    }); }
    @Override public void reply(BtSession source,String s) { runOnUiThread(() -> {
        if(session==source && liveInput) feedback.setText(s.replace("gimbal yaw=","车端偏航 ").replace(" pitch=","°   俯仰 ").replace(" homing=","°   回中 ").replace(" follow=","   跟随 "));
    }); }
    @Override public void ended(BtSession source,String s) { runOnUiThread(() -> {
        if (session != source) return;
        boolean retry = retryAfterClose == source;
        disconnect(s);
        if (retry) connect(source.device);
        else feedback.setText("点「连接记录」查看本次通信。");
    }); }
}
