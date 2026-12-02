using System.Buffers.Binary;
using RMRemote;

static void Check(string name, bool condition)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
}

var protocol = new RmProtocol();
var velocity = protocol.BuildVelocity(300, -200, 0);
Check("VEL frame header and fields", velocity[0] == 0xA5 && velocity[1] == 0x5A
      && velocity[3] == RmProtocol.Vel && velocity[4] == 6
      && BinaryPrimitives.ReadInt16LittleEndian(velocity.AsSpan(5)) == 300
      && BinaryPrimitives.ReadInt16LittleEndian(velocity.AsSpan(7)) == -200);
Check("CRC covers sequence through payload", RmProtocol.Crc8(velocity.AsSpan(2, velocity.Length - 3)) == velocity[^1]);

var stream = new RmProtocol();
var ping = stream.Build(RmProtocol.RspPong, [3, 8, 0, 1, 2, 3, 4]);
var fragmented = stream.Feed([0x11, .. velocity[..4]]);
Check("partial frame waits for rest", fragmented.Count == 0);
var parsed = stream.Feed([.. velocity[4..], .. ping]);
Check("fragmented and adjacent frames parse", parsed.Count == 2
      && parsed[0].Command == RmProtocol.Vel && parsed[1].Command == RmProtocol.RspPong);

var capturedPong = new RmProtocol().Feed(Convert.FromHexString("A55AD18207030800F24102004E"));
Check("captured firmware PONG frame is accepted", capturedPong.Count == 1
      && capturedPong[0].Sequence == 0xD1 && capturedPong[0].Command == RmProtocol.RspPong
      && capturedPong[0].Payload.SequenceEqual(new byte[] { 3, 8, 0, 0xF2, 0x41, 0x02, 0x00 }));

var pingIntervalField = typeof(RmProtocol).GetField("PingIntervalMs");
var pingInterval = pingIntervalField is null ? -1 : (int)pingIntervalField.GetRawConstantValue()!;
var pingPhases = Enumerable.Range(0, 4).Select(i => i * pingInterval % 100).ToArray();
Check("PING retries alternate against 100 ms firmware telemetry", pingPhases.SequenceEqual([0, 50, 0, 50]));
Check("PING retry interval remains within handshake timeout", pingInterval >= 200 && pingInterval <= 500);

var bad = (byte[])ping.Clone();
bad[^1] ^= 0xFF;
Check("bad CRC frame is dropped", new RmProtocol().Feed(bad).Count == 0);

var mixed = new RmProtocol();
var lines = new List<string>();
mixed.TextReceived += lines.Add;
var textThenFrame = System.Text.Encoding.ASCII.GetBytes("ready\r\n").Concat(ping).ToArray();
var mixedFrames = mixed.Feed(textThenFrame);
Check("text response and binary frame share stream", lines.SequenceEqual(["ready"])
      && mixedFrames.Count == 1 && mixedFrames[0].Command == RmProtocol.RspPong);

var telemPayload = new byte[20];
BinaryPrimitives.WriteUInt16LittleEndian(telemPayload, 0);
BinaryPrimitives.WriteInt16LittleEndian(telemPayload.AsSpan(2), 100);
BinaryPrimitives.WriteInt16LittleEndian(telemPayload.AsSpan(4), -50);
BinaryPrimitives.WriteInt16LittleEndian(telemPayload.AsSpan(6), 10);
BinaryPrimitives.WriteInt16LittleEndian(telemPayload.AsSpan(8), 900);
BinaryPrimitives.WriteUInt32LittleEndian(telemPayload.AsSpan(12), 1234);
BinaryPrimitives.WriteInt16LittleEndian(telemPayload.AsSpan(16), 910);
var telem = RmTelemetry.Parse(telemPayload);
Check("telemetry fields decode", telem?.Vx == 100 && telem.Vy == -50
      && telem.Wz == 10 && telem.Pitch10 == 900 && telem.Yaw10 == 910
      && telem.UptimeMs == 1234 && telem.BatteryMv == 0);

Check("truncated telemetry cannot unlock driving", RmTelemetry.Parse(telemPayload[..18]) is null);
var stale = new RmProtocol();
stale.Feed([0xA5, 0x5A, 0, 0x81, 32], 100);
Check("partial frame expires before a fresh PONG", stale.Feed(ping, 200).Count == 1);

var controls = new RemoteControlState();
controls.Reset(0, offline: true);
controls.Heartbeat(0);
controls.SetKey(DriveKey.Forward, true);
Check("new session cannot move before operator resumes", controls.Velocity(0) == (0, 0, 0));
Check("held direction prevents resume", !controls.TryResume(0));
controls.SetKey(DriveKey.Forward, false);
Check("offline rehearsal can resume", controls.TryResume(0));
controls.HighSpeed = true;
controls.SetKey(DriveKey.Forward, true);
Check("speed button is independent of physical Shift", controls.Velocity(0) == (600, 0, 0));
controls.HighSpeed = false;
controls.SetKey(DriveKey.Boost, true);
Check("held Shift temporarily boosts", controls.Velocity(0) == (600, 0, 0));
controls.SetKey(DriveKey.Boost, false);
Check("releasing Shift returns to selected preset", controls.Velocity(0) == (300, 0, 0));
controls.SetKey(DriveKey.Backward, true);
Check("opposing directions cancel", controls.Velocity(0) == (0, 0, 0));
controls.SetKey(DriveKey.Backward, false);
controls.Stop();
Check("emergency remains latched with W held", controls.Velocity(0) == (0, 0, 0) && !controls.TryResume(0));
controls.ClearKeys();
Check("explicit resume restores control", controls.TryResume(0));
controls.SetKey(DriveKey.Left, true);
Check("A maps to positive firmware vy", controls.Velocity(0) == (0, 300, 0));
Check("stalled UI cannot keep driving", controls.Velocity(251) == (0, 0, 0) && controls.Stopped);
controls.Heartbeat(252);
Check("UI recovery cannot auto resume", controls.Velocity(252) == (0, 0, 0));
controls.ClearKeys();
Check("explicit resume after UI stall", controls.TryResume(252));
controls.SetKey(DriveKey.Forward, true);
controls.Heartbeat(600);
Check("late heartbeat cannot conceal a UI stall", controls.Stopped && controls.Velocity(600) == (0, 0, 0));

controls.Reset(1000, offline: false);
controls.Heartbeat(1000);
Check("open COM alone cannot unlock", !controls.TryResume(1000));
Check("unrelated firmware is rejected", !controls.AcceptPong([1, 0, 0, 0, 0, 0, 0], 1000));
controls.Reset(1000, offline: false);
Check("current source firmware PONG is accepted", controls.AcceptPong([3, 8, 0, 0, 0, 0, 0], 1000));
Check("PONG alone cannot unlock", !controls.TryResume(1000));
telemPayload[11] = 0x05;
controls.AcceptTelemetry(RmTelemetry.Parse(telemPayload)!, 1000);
Check("firmware boot lock prevents resume", !controls.TryResume(1000));
telemPayload[11] = 0x01;
controls.AcceptTelemetry(RmTelemetry.Parse(telemPayload)!, 1001);
controls.Heartbeat(1001);
Check("verified PONG and unlocked telemetry allow resume", controls.TryResume(1001));
controls.SetKey(DriveKey.Forward, true);
Check("verified connection can send motion", controls.Velocity(1001) == (300, 0, 0));
telemPayload[11] = 0x03;
controls.AcceptTelemetry(RmTelemetry.Parse(telemPayload)!, 1002);
Check("low-voltage telemetry latches stop", controls.Stopped && controls.Velocity(1002) == (0, 0, 0));
controls.Heartbeat(1503);
Check("telemetry gap is detected", controls.ConnectionIssue(1503) is not null);
controls.Reset(2000, offline: false);
Check("handshake timeout is detected", controls.ConnectionIssue(4001) is not null);

if (args.Length == 1)
{
    var encoder = new RmProtocol();
    var commands = new[] { encoder.BuildVelocity(300, -200, -600), encoder.BuildServo(1200, 450),
        encoder.Build(RmProtocol.Ping, []), encoder.BuildToggle(RmProtocol.Telem, true), encoder.Build(RmProtocol.Stop, []) };
    var start = new System.Diagnostics.ProcessStartInfo(args[0]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    start.ArgumentList.Add(Convert.ToHexString(commands.SelectMany(x => x).ToArray()));
    using var child = System.Diagnostics.Process.Start(start)!;
    var output = child.StandardOutput.ReadToEnd();
    child.WaitForExit();
    Check("original C parser accepts C# VEL/SERVO/PING/TELEM/STOP", child.ExitCode == 0);
    var decoder = new RmProtocol();
    var replies = output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        .SelectMany(line => decoder.Feed(Convert.FromHexString(line), 100)).ToArray();
    Check("C-built PONG decoded by C#", replies.Length == 2 && replies[0].Command == RmProtocol.RspPong
        && replies[0].Payload.Take(3).SequenceEqual(new byte[] { 3, 8, 0 }));
    var reply = RmTelemetry.Parse(replies[1].Payload);
    Check("C-built telemetry fields and flags decoded by C#", reply is { BatteryMv: 7400, Vx: 300, Vy: -200, Wz: -600,
        Pitch10: 450, Yaw10: 1200, UptimeMs: 123456, BatteryValid: true, LinkAlive: true });
}
Console.WriteLine("All protocol and control tests passed.");
