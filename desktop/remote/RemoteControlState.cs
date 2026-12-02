namespace RMRemote;

[Flags]
internal enum DriveKey
{
    None = 0, Forward = 1, Backward = 2, Left = 4, Right = 8,
    TurnLeft = 16, TurnRight = 32, Boost = 64
}

// Static limits follow Core/Inc/rm_config.h; PONG cannot discover these values.
internal sealed class RemoteControlState
{
    public const int BaudRate = 9600;
    public const int YawMin = 0, YawMax = 1800, PitchMin = 200, PitchMax = 1600, Center = 900;
    private DriveKey keys;
    private long started, lastPong = -1, lastTelemetry = -1, heartbeat;
    private bool offline, incompatible;
    public bool Stopped { get; private set; } = true;
    public bool HighSpeed { get; set; }
    public bool Boosting => (keys & DriveKey.Boost) != 0;
    public DriveKey Keys => keys;
    public RmTelemetry? Telemetry { get; private set; }
    public string Version { get; private set; } = "未验证";

    public void Reset(long now, bool offline)
    {
        this.offline = offline;
        started = heartbeat = now;
        lastPong = lastTelemetry = -1;
        incompatible = false;
        Version = "未验证";
        Telemetry = null;
        HighSpeed = false;
        keys = DriveKey.None;
        Stopped = true;
    }

    public void Heartbeat(long now)
    {
        if (now - heartbeat > 250) Stop();
        heartbeat = now;
    }
    public void SetKey(DriveKey key, bool pressed)
    {
        if (pressed) keys |= key;
        else keys &= ~key;
    }
    public void ClearKeys() => keys = DriveKey.None;
    public void Stop() => Stopped = true;

    public bool AcceptPong(byte[] payload, long now)
    {
        if (payload.Length != 7) return false;
        Version = $"{payload[0]}.{payload[1]}.{payload[2]}";
        if (payload[0] != 3 || payload[1] != 8)
        {
            incompatible = true;
            Stop();
            return false;
        }
        lastPong = now;
        return true;
    }

    public void AcceptTelemetry(RmTelemetry telemetry, long now)
    {
        Telemetry = telemetry;
        lastTelemetry = now;
        if (!telemetry.LinkAlive || telemetry.LowVoltage || telemetry.BootLocked) Stop();
    }

    public bool Ready(long now) => now - heartbeat <= 250 && (offline ||
        (!incompatible && lastPong >= 0 && now - lastPong <= 2000 &&
         lastTelemetry >= 0 && now - lastTelemetry <= 500 &&
         Telemetry is { LinkAlive: true, BootLocked: false, LowVoltage: false }));

    public bool TryResume(long now)
    {
        if (!Ready(now) || keys != DriveKey.None) return false;
        Stopped = false;
        return true;
    }

    public (short vx, short vy, short wz) Velocity(long now)
    {
        if (!Ready(now)) Stop();
        if (Stopped) return (0, 0, 0);
        var speed = HighSpeed || Boosting ? 600 : 300;
        return ((short)(((keys & DriveKey.Forward) != 0 ? speed : 0) - ((keys & DriveKey.Backward) != 0 ? speed : 0)),
                (short)(((keys & DriveKey.Left) != 0 ? speed : 0) - ((keys & DriveKey.Right) != 0 ? speed : 0)),
                (short)(((keys & DriveKey.TurnLeft) != 0 ? speed : 0) - ((keys & DriveKey.TurnRight) != 0 ? speed : 0)));
    }

    public string? ConnectionIssue(long now)
    {
        if (offline) return null;
        if (incompatible) return $"固件 {Version} 不匹配当前源码协议（需要 3.8.x）";
        if (lastPong < 0 && now - started > 2000) return "握手超时：没有收到有效 PONG";
        if (lastPong >= 0 && now - lastPong > 2000) return "固件 PONG 已超时";
        if (lastTelemetry < 0 && now - started > 2000) return "没有收到完整遥测";
        if (lastTelemetry >= 0 && now - lastTelemetry > 500) return "遥测超过 500ms 未更新";
        return null;
    }
}
