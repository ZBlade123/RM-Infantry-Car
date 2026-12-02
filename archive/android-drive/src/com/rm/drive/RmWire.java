package com.rm.drive;

import java.nio.charset.StandardCharsets;

/** Wire vocabulary for the chassis console, paired with rm_protocol.c and rm_remote.c. */
final class RmWire {
    static final byte[] STOP = ascii("x\r\n");
    static final byte[] WATCHDOG = ascii("keep 1\r\n");
    static final byte[] STATUS = ascii("g\r\n");

    private static byte[] ascii(String value) { return value.getBytes(StandardCharsets.US_ASCII); }

    static byte[] velocity(int vx, int vy, int wz) {
        return ascii("v " + clamp(vx) + " " + clamp(vy) + " " + clamp(wz) + "\r\n");
    }
    private static int clamp(int x) { return Math.max(-1000, Math.min(1000, x)); }

    // A multi-character request reaches the firmware's text command dispatcher.
    static final byte[] PING = ascii("ping\r\n");

    private static int crc(byte[] b, int start, int end) {
        int c = 0;
        for (int i = start; i < end; i++) {
            c ^= b[i] & 255;
            for (int bit = 0; bit < 8; bit++) c = (c << 1 ^ ((c & 128) == 0 ? 0 : 7)) & 255;
        }
        return c;
    }

    interface Listener {
        void pong(int major, int minor, int patch);
        void line(String text);
        void telemetry(boolean link, long uptime, long arrival);
    }
    static final class Decoder {
        private final Listener listener;
        private final byte[] frame = new byte[38]; // 32-byte maximum payload
        private int n;
        private long lastByte;
        private final StringBuilder text = new StringBuilder();
        Decoder(Listener listener) { this.listener = listener; }

        void accept(int value, long now) {
            int v = value & 255;
            if (now - lastByte > 250 && n > 0) n = 0;
            lastByte = now;
            if (n == 0) {
                if (v == 0xa5) { frame[n++] = (byte) v; text.setLength(0); }
                else if (v == 13 || v == 10) {
                    if (text.length() != 0) listener.line(text.toString());
                    text.setLength(0);
                } else if (v >= 32 && v < 127 && text.length() < 128) text.append((char) v);
                return;
            }
            if (n == 1 && v != 0x5a) { n = v == 0xa5 ? 1 : 0; return; }
            frame[n++] = (byte) v;
            int len = frame[4] & 255;
            if (n == 5 && len > 32) { n = 0; return; }
            if (n >= 6 && n == len + 6) {
                if (crc(frame, 2, n-1) == v) {
                    int command = frame[3] & 255;
                    if (command == 0x82 && len == 7) {
                        listener.pong(frame[5] & 255, frame[6] & 255, frame[7] & 255);
                    } else if (command == 0x81 && len == 20) {
                        long uptime = 0;
                        for (int i = 3; i >= 0; i--) uptime = (uptime << 8) | (frame[17+i] & 255);
                        listener.telemetry((frame[16] & 1) != 0, uptime, now);
                    }
                }
                n = 0;
            }
        }
    }
}
