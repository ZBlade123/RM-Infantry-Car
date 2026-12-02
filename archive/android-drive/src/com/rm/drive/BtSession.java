package com.rm.drive;

import android.bluetooth.BluetoothDevice;
import android.bluetooth.BluetoothSocket;
import android.os.SystemClock;

import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.UUID;
import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.TimeUnit;

/** A session owns its reader, writer, and timeout. Closing it cannot touch a replacement socket. */
final class BtSession implements RmWire.Listener {
    interface Events {
        void status(BtSession source, String s);
        void reply(BtSession source, String s);
        void ended(BtSession source, String s);
    }
    private static final UUID SPP = UUID.fromString("00001101-0000-1000-8000-00805f9b34fb");
    final DriveControl control = new DriveControl();
    final BluetoothDevice device;
    private final Events events;
    private final ScheduledExecutorService guard = Executors.newSingleThreadScheduledExecutor();
    private volatile BluetoothSocket socket;
    private volatile boolean closing;
    private volatile long deadline;
    private volatile String reason = "连接已结束";

    BtSession(BluetoothDevice device, Events events) { this.device = device; this.events = events; }
    private static long now() { return SystemClock.elapsedRealtime(); }
    void start() {
        deadline = now() + 11000;
        guard.scheduleWithFixedDelay(() -> {
            long due = deadline;
            if (due != 0 && now() > due) {
                if (!closing) reason = "蓝牙连接或写入超时";
                closing = true; closeSocket();
            }
        }, 50, 50, TimeUnit.MILLISECONDS);
        new Thread(this::run, "rm-bt-writer").start();
    }
    void finish() {
        closing = true;
        control.stop();
        try { guard.schedule(this::closeSocket, 180, TimeUnit.MILLISECONDS); }
        catch (java.util.concurrent.RejectedExecutionException ignored) { /* session already closed */ }
    }
    private void closeSocket() {
        BluetoothSocket s = socket;
        if (s != null) try { s.close(); } catch (IOException ignored) { }
    }
    private void run() {
        try {
            socket = device.createRfcommSocketToServiceRecord(SPP);
            if (closing) return;
            socket.connect();
            deadline = 0;
            if (closing) return;
            InputStream in = socket.getInputStream();
            OutputStream out = socket.getOutputStream();
            events.status(this, "通道已打开 · 等待 RM 3.8 握手");
            new Thread(() -> read(in), "rm-bt-reader").start();
            long opened = now();
            while (!closing) {
                long t = now();
                if (control.setupTimeout(t, opened)) {
                    events.status(this, "只读诊断 · " + control.reason());
                }
                if (control.ready() && control.lost(t)) {
                    reason = "心跳中断 · 已退出驾驶";
                    break;
                }
                byte[] packet = control.next(t);
                if (packet != null) {
                    deadline = t + 800;
                    out.write(packet);
                    control.noteWrite(packet);
                    deadline = 0;
                }
                Thread.sleep(50);
            }
            if (control.identified() && !control.observing()) {
                deadline = now() + 150;
                out.write(RmWire.STOP);
            }
        } catch (Exception e) {
            if (!closing) reason = "连接失败或链路中断 · " + e.getClass().getSimpleName();
        } finally {
            closing = true; closeSocket(); guard.shutdownNow();
            events.ended(this, reason);
        }
    }
    private void read(InputStream in) {
        RmWire.Decoder parser = new RmWire.Decoder(this);
        byte[] chunk = new byte[128];
        try {
            while (!closing) {
                int count = in.read(chunk);
                if (count < 0) break;
                long t = now();
                control.noteRead(chunk, count);
                for (int i = 0; i < count; i++) parser.accept(chunk[i], t);
            }
        } catch (IOException ignored) { }
        if (!closing) { reason = "蓝牙回传已断开"; finish(); }
    }
    public void pong(int major, int minor, int patch) {
        boolean first = !control.identified();
        control.pong(major, minor, patch, now());
        if (first && control.identified()) events.status(this, "RM " + control.version() + " · 正在确认失联保护");
    }
    public void telemetry(boolean link, long uptime, long arrival) { control.telemetry(link, uptime, arrival); }
    public void line(String s) {
        boolean before = control.ready();
        control.line(s, now());
        if (!before && control.ready()) events.status(this, "可驾驶 · RM " + control.version());
        if (s.startsWith("gimbal yaw=")) events.reply(this, s);
    }
}
