package com.rm.drive;

/** One controller per socket. UI publishes only the latest vector, the writer samples it at 20 Hz. */
final class DriveControl {
    private int vx, vy, wz;
    private long leaseUntil, lastPong, nextPing, nextGuard;
    private boolean pingSent, identified, guardRequested, ready, stopPending, statusPending;
    private static final long SETUP_WINDOW_MS = 6500;
    private long firstPongAt, receivedBytes, pingsWritten, guardsWritten;
    private long lastTelemetryAt = -1, lastPingAt, telemetryFrames, sampledFrames, linkFrames;
    private boolean statusProbeIssued, statusProbeWritten, statusReplySeen;
    private String version = "", receivedVersion = "", lastLine = "", timeoutReason = "";
    private final StringBuilder prefix = new StringBuilder();

    synchronized void noteWrite(byte[] packet) {
        if (packet == RmWire.PING) pingsWritten++;
        if (packet == RmWire.WATCHDOG) guardsWritten++;
        if (packet == RmWire.STATUS && statusProbeIssued && !ready) statusProbeWritten = true;
    }
    synchronized void noteRead(byte[] chunk, int count) {
        final String hex = "0123456789ABCDEF";
        for (int i = 0; i < count && receivedBytes + i < 20; i++) {
            int b = chunk[i] & 255;
            if (prefix.length() != 0) prefix.append(' ');
            prefix.append(hex.charAt(b >> 4)).append(hex.charAt(b & 15));
        }
        receivedBytes += count;
    }
    synchronized void telemetry(boolean link, long uptime, long now) {
        telemetryFrames++;
        lastTelemetryAt = now;
        // LINK covers any valid line received in the previous 500 ms. Ignore startup and passive traffic.
        long sincePing = now - lastPingAt;
        if (!identified && !observing() && pingsWritten > 0 && uptime > 500 && sincePing >= 75 && sincePing <= 475) {
            sampledFrames++;
            if (link) linkFrames++;
        }
    }
    synchronized boolean observing() { return !timeoutReason.isEmpty(); }
    synchronized boolean setupTimeout(long now, long openedAt) {
        if (ready || observing() || now - (identified ? firstPongAt : openedAt) < SETUP_WINDOW_MS) return false;
        if (identified) timeoutReason = "保护回执超时";
        else if (!receivedVersion.isEmpty()) timeoutReason = "固件版本不匹配";
        else if (receivedBytes == 0) timeoutReason = "未收到主控数据";
        else if (telemetryFrames > 0) timeoutReason = "已收到遥测，版本回包超时";
        else timeoutReason = "已收数据，未识别版本回包";
        return true;
    }
    synchronized String reason() { return timeoutReason; }
    synchronized String report() {
        return (observing() ? "超时时的结果　" + timeoutReason + "\n" : "")
            + "已写入蓝牙通道　握手请求 " + pingsWritten + " 次，保护请求 " + guardsWritten + " 次\n"
            + "通道接收　" + receivedBytes + " 字节\n最近有效版本回包　" + (receivedVersion.isEmpty() ? "无" : receivedVersion)
            + "\n失联保护回执　" + (ready ? "已确认" : "未确认")
            + "\n有效遥测　" + telemetryFrames + " 帧"
            + "\n主控近期收过指令　" + linkFrames + "/" + sampledFrames + " 帧（握手采样）"
            + "\n只读查询　" + (statusReplySeen ? "已收到车况文本" : statusProbeWritten ? "已发送，未收到车况文本" : "未发送")
            + "\n首段数据　" + (prefix.length() == 0 ? "无" : prefix.toString())
            + "\n最近文本　" + (lastLine.isEmpty() ? "无" : lastLine);
    }

    synchronized void pong(int major, int minor, int patch, long now) {
        receivedVersion = major + "." + minor + "." + patch;
        if (observing() || !pingSent || major != 3 || minor != 8) return;
        version = receivedVersion;
        lastPong = now;
        if (!identified) {
            firstPongAt = now;
            stopPending = true;
        }
        identified = true;
    }
    synchronized void line(String text, long now) {
        lastLine = text;
        if (statusProbeIssued && text.startsWith("gimbal yaw=") && text.contains(" pitch=")) statusReplySeen = true;
        if (!observing() && guardRequested && !lost(now) && text.equals("keepalive on")) ready = true;
    }
    synchronized boolean ready() { return ready; }
    synchronized boolean identified() { return identified; }
    synchronized String version() { return version; }
    synchronized boolean lost(long now) { return identified && now - lastPong > 2400; }

    synchronized void stop() {
        vx = vy = wz = 0;
        stopPending = identified;
    }
    synchronized void requestStatus() { statusPending = ready; }
    synchronized void input(int forward, int left, int turn, long now) {
        if (!ready) return;
        if (forward == 0 && left == 0 && turn == 0 && moving()) stopPending = true;
        vx = forward; vy = left; wz = turn;
        leaseUntil = now + 200;
    }
    private boolean moving() { return vx != 0 || vy != 0 || wz != 0; }
    synchronized byte[] next(long now) {
        if (observing()) return null;
        if (moving() && now >= leaseUntil) stop();
        if (stopPending) { stopPending = false; return RmWire.STOP; }
        if (ready && lost(now)) return null;
        if (identified && !ready && now >= nextGuard) {
            guardRequested = true;
            nextGuard = now + 450;
            return RmWire.WATCHDOG;
        }
        if (now >= nextPing) {
            // Firmware drops even PONG when UART TX is busy. Prefer just after a complete telemetry frame.
            // Bound the wait so intermittent telemetry can never suppress handshake retries.
            long age = now - lastTelemetryAt;
            if (!identified && pingSent && lastTelemetryAt >= 0 && age > 55 && age < 180 && now - nextPing < 150)
                return null;
            lastPingAt = now;
            pingSent = true;
            nextPing = now + 650;
            return RmWire.PING;
        }
        if (!identified && !statusProbeIssued && pingsWritten >= 2 && lastTelemetryAt >= 0
                && now - lastTelemetryAt <= 55 && now - lastPingAt >= 100) {
            statusProbeIssued = true;
            return RmWire.STATUS;
        }
        if (ready && moving()) return RmWire.velocity(vx, vy, wz);
        if (ready && statusPending) { statusPending = false; return RmWire.STATUS; }
        return null;
    }
}
