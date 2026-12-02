package com.rm.drive;

import java.nio.charset.StandardCharsets;
import java.util.HexFormat;
import java.util.ArrayList;
import java.util.List;
import java.util.Arrays;

final class DriveTest {
    static void check(boolean condition, String why) { if (!condition) throw new AssertionError(why); }
    static String text(byte[] data) { return new String(data, StandardCharsets.US_ASCII); }
    static byte[] hex(String s) { return HexFormat.of().parseHex(s); }
    public static void main(String[] args) {
        List<String> seen = new ArrayList<>();
        RmWire.Decoder decoder = new RmWire.Decoder(new RmWire.Listener() {
            public void pong(int a, int b, int c) { seen.add(a+"."+b+"."+c); }
            public void line(String s) { seen.add(s); }
            public void telemetry(boolean link,long uptime,long arrival) { seen.add("telemetry"); }
        });
        byte[] capture = hex("A55AD18207030800F24102004E"); // repository field capture
        byte[] bad = capture.clone(); bad[12] ^= 1;
        for (byte b : bad) decoder.accept(b,0);
        check(seen.isEmpty(),"CRC damaged");
        decoder.accept(0xa5,0); decoder.accept(0x5a,0);
        for (byte b : capture) decoder.accept(b,400);
        for (byte b : "keepalive on\r\n".getBytes(StandardCharsets.US_ASCII)) decoder.accept(b,405);
        check(seen.equals(Arrays.asList("3.8.0","keepalive on")),"fragmented frame + mixed text " + seen);
        DriveControl d = new DriveControl();
        d.pong(3,8,0,0); d.input(100,100,0,0);
        check(!d.identified(),"unsolicited frame");
        check(text(d.next(0)).equals("ping\r\n"),"text ping via multi-character dispatcher");
        d.line("keepalive on",40); d.pong(3,7,0,50);
        check(!d.ready() && !d.identified() && d.next(50)==null,"no movement without handshake");
        d.pong(3,8,0,100); check(d.next(100)==RmWire.STOP,"stop on identification");
        check(d.next(150)==RmWire.WATCHDOG,"request watchdog");
        d.line("PONG",175); check(!d.ready(),"banner is not confirmation");
        d.line("keepalive on",190); check(d.ready(),"confirmed");
        d.input(300,-150,0,200); check(text(d.next(200)).equals("v 300 -150 0\r\n"),"direction");
        d.input(0,0,0,220); d.input(-300,0,300,230);
        check(d.next(250)==RmWire.STOP,"release has priority over new input");
        check(text(d.next(300)).equals("v -300 0 300\r\n"),"resume");
        d.requestStatus(); check(d.next(430)==RmWire.STOP,"expired UI input stops");
        check(d.next(480)==RmWire.STATUS,"status only at rest");
        check(d.next(530)==null,"no queued velocity");
        d.input(5000,-5000,100,600); check(text(d.next(600)).equals("v 1000 -1000 100\r\n"),"clamp");
        d.stop(); check(d.next(650)==RmWire.STOP,"stop takes priority over ping");
        check(d.lost(2501) && d.next(2501)==null,"lost return link");
        DriveControl quiet = new DriveControl();
        quiet.noteWrite(quiet.next(0));
        check(quiet.setupTimeout(6501, 0), "initial timeout switches to listen-only");
        check(quiet.report().contains("0 字节") && quiet.report().contains("握手请求 1"), "silent link evidence");
        quiet.pong(3,8,0,6600); quiet.line("keepalive on",6605); quiet.input(300,0,0,6700);
        check(!quiet.ready() && quiet.next(6700)==null, "late bytes cannot arm a timed-out session");
        DriveControl slow = new DriveControl(); slow.next(0); slow.pong(3,8,0,6400);
        check(!slow.setupTimeout(6501,0), "late valid PONG gets a full protection window");
        check(slow.next(6501)==RmWire.STOP && slow.next(6551)==RmWire.WATCHDOG,"request protection");
        slow.pong(3,8,0,12500);
        check(slow.setupTimeout(12901,0) && slow.report().contains("保护回执超时"),"distinguish protection timeout");
        check(slow.next(13000)==null,"no periodic sends in listen-only mode");
        DriveControl stale = new DriveControl(); stale.next(0); stale.pong(3,8,0,50);
        stale.next(100); stale.next(150); stale.line("keepalive on",3000);
        check(!stale.ready(),"stale PONG cannot enable driving");
        stale.pong(3,8,0,3100); stale.line("keepalive on",3120);
        check(stale.ready(),"both returning in the protection window enable driving");
        DriveControl other = new DriveControl(); other.next(0); other.noteRead(capture,capture.length); other.pong(3,7,9,400);
        check(other.setupTimeout(6700,0) && other.report().contains("3.7.9") && other.report().contains("13 字节"),"version mismatch evidence");
        DriveControl junk = new DriveControl(); junk.next(0); junk.noteRead(bad,bad.length); junk.line("err: unknown cmd",10);
        check(junk.setupTimeout(6700,0) && junk.report().contains("未识别") && junk.report().contains("err: unknown cmd"), "unrecognized bytes and text retained");
        check(!d.setupTimeout(10000,0) && d.lost(10000),"driving link loss still disconnects");
        // The phone supplied 20 bytes; the tail below is synthetic, including its CRC.
        byte[] telemetry = hex("A55A2A8114000000000000000084030000CC10000084030000BB");
        final DriveControl duringHandshake = new DriveControl();
        List<String> frames = new ArrayList<>();
        RmWire.Decoder mixed = new RmWire.Decoder(new RmWire.Listener() {
            public void line(String s) { duringHandshake.line(s,850); }
            public void pong(int a,int b,int c) { frames.add("PONG"); duringHandshake.pong(a,b,c,880); }
            public void telemetry(boolean link,long uptime,long arrival) {
                frames.add(link + "/" + uptime);
                duringHandshake.telemetry(link,uptime,arrival);
            }
        });
        duringHandshake.noteWrite(duringHandshake.next(0));
        for (int i=0;i<20;i++) mixed.accept(telemetry[i],85);
        check(frames.isEmpty(),"a screenshot prefix is not a validated frame");
        for (int i=20;i<telemetry.length;i++) mixed.accept(telemetry[i],100);
        check(frames.equals(Arrays.asList("false/4300")),"recognize CRC-checked telemetry in screenshot format");
        byte[] corruptTelem=telemetry.clone(); corruptTelem[16]=1;
        for(byte b:corruptTelem) mixed.accept(b,200);
        check(frames.size()==1,"corrupt LINK flag not evidence");
        for(byte b:telemetry) mixed.accept(b,580);
        check(duringHandshake.next(650)==null,"defer repeat query briefly until telemetry has cleared UART TX");
        for(byte b:telemetry) mixed.accept(b,685);
        check(duringHandshake.next(700)==RmWire.PING,"probe after telemetry");
        duringHandshake.noteWrite(RmWire.PING);
        check(duringHandshake.next(710)==null,"status query in a different telemetry interval");
        for(byte b:telemetry) mixed.accept(b,800);
        check(duringHandshake.next(810)==RmWire.STATUS,"one independent read-only text query");
        duringHandshake.noteWrite(RmWire.STATUS);
        for(byte b:"gimbal yaw=90.0 pitch=90.0 homing=0 follow=0\r\n".getBytes(StandardCharsets.US_ASCII)) mixed.accept(b,850);
        check(duringHandshake.report().contains("已收到车况文本") && !duringHandshake.ready(),"text response stays diagnostic");
        for(byte b:capture) mixed.accept(b,880);
        check(duringHandshake.identified() && !duringHandshake.ready(),"PONG still required in mixed stream");
        DriveControl oneWay=new DriveControl(); oneWay.noteWrite(oneWay.next(0));
        oneWay.telemetry(true,300,10); // startup may set LINK independently
        oneWay.telemetry(false,4200,100); oneWay.telemetry(false,4300,200);
        check(oneWay.setupTimeout(6500,0) && oneWay.report().contains("0/2"),"sample only active setup after boot");
        oneWay.telemetry(true,11000,6700);
        check(oneWay.report().contains("0/2") && oneWay.next(6800)==null,"passive data cannot change setup evidence or trigger sends");
        // Same received byte count as the field report, using synthetic complete telemetry frames.
        DriveControl replay=new DriveControl();
        RmWire.Decoder replayDecoder=new RmWire.Decoder(new RmWire.Listener() {
            public void line(String s) { throw new AssertionError("unexpected text"); }
            public void pong(int a,int b,int c) { throw new AssertionError("unexpected version"); }
            public void telemetry(boolean link,long uptime,long arrival) { replay.telemetry(link,uptime,arrival); }
        });
        int queries=0, pings=0;
        for(int now=0;now<=13100;now+=50) {
            if(now>0 && now%100==0) {
                replay.noteRead(telemetry,telemetry.length);
                for(byte b:telemetry) replayDecoder.accept(b,now);
            }
            replay.setupTimeout(now,0);
            byte[] sent=replay.next(now);
            if(sent!=null) {
                check(now<6500 && (sent==RmWire.PING || sent==RmWire.STATUS),"only read probes until timeout");
                replay.noteWrite(sent);
                if(sent==RmWire.PING) pings++; else queries++;
            }
        }
        check(queries==1 && pings>=8 && replay.observing() && !replay.ready(),"telemetry alone remains diagnostic");
        check(replay.report().contains("3406 字节") && replay.report().contains("131 帧") && replay.report().contains("版本回包超时"),"3406-byte telemetry evidence");
        System.out.println("PASS: captured PONG, CRC, mixed stream, handshake gates, motion, stop priority, stale input, status, link loss, independent setup timers, CRC-checked telemetry, LINK sampling, read-only status probe, 3406-byte replay");
    }
}
