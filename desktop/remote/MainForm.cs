using System.Drawing.Drawing2D;
using System.IO.Ports;
using System.Runtime.InteropServices;

namespace RMRemote;

internal sealed class MainForm : Form
{
    private static readonly Color Background = Color.FromArgb(18, 25, 31), Card = Color.FromArgb(28, 38, 46);
    private static readonly Color Raised = Color.FromArgb(43, 57, 68), Ink = Color.FromArgb(232, 239, 243);
    private static readonly Color Muted = Color.FromArgb(156, 175, 186), Mint = Color.FromArgb(81, 215, 178);
    private static readonly Color Amber = Color.FromArgb(249, 192, 94), Red = Color.FromArgb(243, 103, 111);
    private readonly object gate = new();
    private readonly RemoteControlState state = new();
    private readonly ComboBox ports = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly CheckBox offline = new() { Text = "离线演练", Checked = true, AutoSize = true };
    private readonly Button connect = MakeButton("连接", 84), refresh = MakeButton("刷新串口", 96);
    private readonly Button resume = MakeButton("恢复操控", 112), low = MakeButton("低速 300", 108), high = MakeButton("高速 600", 108);
    private readonly Label connection = MakeLabel("离线演练 · 不发送串口");
    private readonly Label motion = MakeLabel("已停止", 23, true), speed = MakeLabel("低速档"), vector = MakeLabel("VX 0   VY 0   WZ 0");
    private readonly Label target = MakeLabel("目标  Yaw 90.0° / Pitch 90.0°"), hint = MakeLabel("在网格内按住右键并移动");
    private readonly Label version = MakeLabel("固件：未连接"), battery = MakeLabel("电池：无数据"), controller = MakeLabel("主控：无数据");
    private readonly Label reported = MakeLabel("软件报告角：无数据"), actualVelocity = MakeLabel("底盘指令：无数据"), uptime = MakeLabel("运行：无数据");
    private readonly RichTextBox log = new() { ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false, Dock = DockStyle.Fill, BackColor = Card, ForeColor = Muted };
    private readonly AimPanel aim = new() { Dock = DockStyle.Fill };
    private readonly DirectionPad pad = new() { Dock = DockStyle.Fill };
    private readonly System.Windows.Forms.Timer uiTimer = new() { Interval = 50 };
    private CancellationTokenSource? cancellation;
    private Task? pump;
    private bool busy, linked, aiming, closeAllowed, closing, pendingStop, servoDirty;
    private int yaw = 900, pitch = 900;
    private Point lastMouse;
    private string stopReason = "请松开操控键，然后点击恢复操控";
    private string portName = "";

    public MainForm()
    {
        Text = "RM 步兵战车 · 电脑操控端";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1160, 720); MinimumSize = new Size(1020, 700);
        StartPosition = FormStartPosition.CenterScreen; BackColor = Background; ForeColor = Ink;
        Font = new Font("Microsoft YaHei UI", 10); KeyPreview = true;
        BuildLayout();
        AddLog("电脑端构建：" + typeof(MainForm).Module.ModuleVersionId.ToString("N")[..12]);
        state.Reset(Environment.TickCount64, true); RefreshPorts();
        refresh.Click += (_, _) => RefreshPorts();
        connect.Click += async (_, _) => { if (linked) await DisconnectAsync("已断开"); else await ConnectAsync(); };
        offline.CheckedChanged += (_, _) =>
        {
            lock (gate) { state.Reset(Environment.TickCount64, offline.Checked); servoDirty = false; }
            stopReason = "模式已切换，请点击恢复操控"; Render();
        };
        resume.Click += (_, _) => ResumeControl();
        low.Click += (_, _) => { lock (gate) state.HighSpeed = false; };
        high.Click += (_, _) => { lock (gate) state.HighSpeed = true; };
        KeyDown += OnKeyDown;
        KeyPress += (_, e) => e.Handled = true;
        KeyUp += (_, e) => { lock (gate) state.SetKey(MapKey(e.KeyCode), false); };
        Deactivate += (_, _) => StopControl("窗口失去焦点，请重新恢复操控", true);
        FormClosing += OnClosing;
        uiTimer.Tick += (_, _) => { lock (gate) state.Heartbeat(Environment.TickCount64); Render(); };
        uiTimer.Start();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 5 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 0)); Controls.Add(root);
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3 };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        var title = MakeLabel("RM 步兵战车  /  键鼠驾驶台", 21, true); title.Margin = Padding.Empty;
        header.Controls.Add(title, 0, 0);
        header.Controls.Add(resume, 1, 0); resume.BackColor = Mint; resume.ForeColor = Background;
        var emergency = MakeButton("急停  Space / X", 144); emergency.BackColor = Red; emergency.ForeColor = Background;
        emergency.Click += (_, _) => StopControl("手动急停，请松键后恢复");
        header.Controls.Add(emergency, 2, 0); root.Controls.Add(header, 0, 0);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        bar.Controls.AddRange([ports, refresh, connect, MakeLabel("9600 · 8N1"), offline, connection]);
        offline.Margin = new Padding(12, 8, 12, 0); root.Controls.Add(bar, 0, 1);
        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Margin = new Padding(0, 8, 0, 0) };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 29)); content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 29)); root.Controls.Add(content, 0, 2);
        var drive = Section("drive", 5);
        drive.RowStyles.Add(new RowStyle(SizeType.Absolute, 44)); drive.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        drive.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); drive.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        drive.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
        drive.Controls.Add(MakeLabel("底盘驾驶", 14, true), 0, 0); drive.Controls.Add(motion, 0, 1); drive.Controls.Add(pad, 0, 2);
        var speeds = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false }; speeds.Controls.AddRange([low, high]);
        drive.Controls.Add(speeds, 0, 3); drive.Controls.Add(Stack(speed, vector), 0, 4); content.Controls.Add(drive, 0, 0);
        var gimbal = Section("gimbal", 6);
        gimbal.RowStyles.Add(new RowStyle(SizeType.Absolute, 44)); gimbal.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        gimbal.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); gimbal.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        gimbal.RowStyles.Add(new RowStyle(SizeType.Absolute, 46)); gimbal.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        gimbal.Controls.Add(MakeLabel("鼠标云台", 14, true), 0, 0); gimbal.Controls.Add(hint, 0, 1);
        gimbal.Controls.Add(aim, 0, 2); gimbal.Controls.Add(target, 0, 3);
        var center = MakeButton("云台回中  R", 150); center.Click += (_, _) => CenterAim(); gimbal.Controls.Add(center, 0, 4);
        var limits = MakeLabel("Yaw 0–180° · Pitch 20–160°"); limits.ForeColor = Muted; gimbal.Controls.Add(limits, 0, 5);
        content.Controls.Add(gimbal, 1, 0);
        aim.MouseDown += AimDown; aim.MouseMove += AimMove;
        aim.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) EndAim(); };
        aim.MouseCaptureChanged += (_, _) => { if (aiming && !aim.Capture) EndAim(); };
        var status = Section("status", 2);
        status.RowStyles.Add(new RowStyle(SizeType.Absolute, 44)); status.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        status.Controls.Add(MakeLabel("车辆状态", 14, true), 0, 0);
        var info = Stack(version, controller, battery, actualVelocity, reported, uptime, MakeLabel("软件报告角不等于实测位置"), MakeLabel("发射功能：首版锁定"));
        info.AutoScroll = true; foreach (Control child in info.Controls) child.Margin = new Padding(0, 0, 0, 16);
        status.Controls.Add(info, 0, 1); content.Controls.Add(status, 2, 0);
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        var help = MakeLabel("W/S 前后 · A/D 横移 · Q/E 转向 · Shift 提速 · Esc 停车断开", 9); help.ForeColor = Muted;
        footer.Controls.Add(help, 0, 0);
        var logs = new CheckBox { Text = "通信记录", AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
        logs.CheckedChanged += (_, _) => root.RowStyles[4].Height = logs.Checked ? 130 : 0;
        footer.Controls.Add(logs, 1, 0); root.Controls.Add(footer, 0, 3); root.Controls.Add(log, 0, 4);
    }

    private static Label MakeLabel(string text, float size = 10, bool bold = false) => new()
    { Text = text, AutoSize = true, ForeColor = Ink, Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular), Margin = new Padding(0, 6, 8, 0) };
    private static Button MakeButton(string text, int width) => new()
    { Text = text, Width = width, Height = 36, FlatStyle = FlatStyle.Flat, BackColor = Raised, ForeColor = Ink, TabStop = false, Cursor = Cursors.Hand };
    private static FlowLayoutPanel Stack(params Control[] children)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        panel.Controls.AddRange(children);
        panel.SizeChanged += (_, _) => { foreach (Control child in panel.Controls) child.MaximumSize = new Size(Math.Max(50, panel.ClientSize.Width - 16), 0); };
        return panel;
    }
    private static TableLayoutPanel Section(string name, int rows) => new()
    { Name = name, Dock = DockStyle.Fill, BackColor = Card, Padding = new Padding(14), Margin = new Padding(0, 0, 10, 0), ColumnCount = 1, RowCount = rows };

    private void RefreshPorts()
    {
        var selected = ports.Text;
        try
        {
            ports.Items.Clear();
            ports.Items.AddRange(SerialPort.GetPortNames().Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToArray());
            if (ports.Items.Contains(selected)) ports.SelectedItem = selected; else if (ports.Items.Count > 0) ports.SelectedIndex = 0;
        }
        catch (Exception ex) { AddLog("串口枚举失败：" + ex.Message); }
    }
    private async Task ConnectAsync()
    {
        if (busy || offline.Checked || ports.SelectedItem is not string port) return;
        busy = true; Render();
        var device = new SerialPort(port, RemoteControlState.BaudRate, Parity.None, 8, StopBits.One)
        { ReadTimeout = 100, WriteTimeout = 100, Handshake = Handshake.None, DtrEnable = false, RtsEnable = false };
        try
        {
            await Task.Run(device.Open);
            if (closing) { device.Dispose(); return; }
            lock (gate) { state.Reset(Environment.TickCount64, false); pendingStop = servoDirty = false; }
            portName = port; linked = true; cancellation = new CancellationTokenSource();
            pump = Task.Run(() => PumpAsync(device, cancellation.Token));
            stopReason = "等待固件握手与遥测，然后手动恢复"; AddLog($"已打开 {port} · 9600 8N1，核验当前源码协议");
        }
        catch (Exception ex) { device.Dispose(); stopReason = "连接失败：" + ex.Message; AddLog(stopReason); }
        finally { busy = false; Render(); }
    }
    private async Task DisconnectAsync(string reason)
    {
        if (busy) return;
        busy = true; StopControl(reason, true); cancellation?.Cancel();
        if (pump is not null) await pump;
        cancellation?.Dispose(); cancellation = null; pump = null; linked = false;
        lock (gate) state.Reset(Environment.TickCount64, offline.Checked);
        busy = false; stopReason = reason; AddLog(reason); Render();
    }

    // The worker exclusively owns the serial port, parser and frame sequence.
    private async Task PumpAsync(SerialPort device, CancellationToken token)
    {
        var protocol = new RmProtocol();
        protocol.TextReceived += line => Post(() => { if (cancellation?.Token == token) AddLog("固件：" + line); });
        void Write(byte[] frame) => device.Write(frame, 0, frame.Length);
        void Stop() { Write(protocol.Build(RmProtocol.Stop, [])); Write(protocol.BuildVelocity(0, 0, 0)); }
        string? fault = null;
        try
        {
            Stop(); Write(protocol.Build(RmProtocol.Ping, [])); Write(protocol.BuildToggle(RmProtocol.Telem, true));
            var lastPing = Environment.TickCount64;
            var lastSend = lastPing;
            var sentStopped = true;
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(10));
            var bytes = new byte[1024];
            while (await timer.WaitForNextTickAsync(token))
            {
                var now = Environment.TickCount64; var count = Math.Min(bytes.Length, device.BytesToRead);
                // Latch a stale session before fresh input can hide a gap in telemetry.
                lock (gate) state.Velocity(now);
                if (count > 0)
                {
                    count = device.Read(bytes, 0, count);
                    foreach (var frame in protocol.Feed(bytes.AsSpan(0, count), now))
                        lock (gate)
                        {
                            if (frame.Command == RmProtocol.RspPong) state.AcceptPong(frame.Payload, now);
                            if (frame.Command == RmProtocol.RspTelem && RmTelemetry.Parse(frame.Payload) is { } t) state.AcceptTelemetry(t, now);
                        }
                }
                lock (gate)
                {
                    var v = state.Velocity(now); var issue = state.ConnectionIssue(now);
                    if (pendingStop || (!sentStopped && state.Stopped) || issue is not null)
                    { Stop(); pendingStop = false; servoDirty = false; }
                    if (issue is not null) throw new IOException(issue);
                    if (now - lastSend >= 50)
                    {
                        Write(protocol.BuildVelocity(v.vx, v.vy, v.wz));
                        if (!state.Stopped && servoDirty) { Write(protocol.BuildServo((short)yaw, (short)pitch)); servoDirty = false; }
                        lastSend = now;
                    }
                    if (state.Stopped) servoDirty = false;
                    sentStopped = state.Stopped;
                }
                if (now - lastPing >= RmProtocol.PingIntervalMs) { Write(protocol.Build(RmProtocol.Ping, [])); lastPing = now; }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { fault = "通信已停止：" + ex.Message; lock (gate) state.Stop(); }
        finally
        {
            try { Stop(); Write(protocol.BuildToggle(RmProtocol.Telem, false)); } catch { /* Firmware timeout covers a lost link. */ }
            device.Dispose();
        }
        if (fault is not null) Post(async () => { if (!closing && linked && cancellation?.Token == token) await DisconnectAsync(fault); });
    }

    private void Render()
    {
        var now = Environment.TickCount64;
        lock (gate)
        {
            var v = state.Velocity(now);
            connect.Text = linked ? "断开" : "连接"; connect.Enabled = !busy && (linked || (!offline.Checked && ports.SelectedItem is not null));
            ports.Enabled = refresh.Enabled = !linked && !busy && !offline.Checked; offline.Enabled = !linked && !busy;
            resume.Enabled = !busy && state.Stopped && state.Ready(now) && (offline.Checked || linked);
            connection.Text = busy ? "正在处理连接…" : offline.Checked ? "离线演练 · 不发送串口" : linked ? (state.Ready(now) ? portName + " · 固件已验证" : portName + " · 等待主控就绪") : "实车模式 · 未连接";
            connection.ForeColor = offline.Checked ? Amber : state.Ready(now) && linked ? Mint : Muted;
            motion.Text = state.Stopped ? "已停止" : v == (0, 0, 0) ? "操控就绪" : "行驶中"; motion.ForeColor = state.Stopped ? Amber : Mint;
            speed.Text = (state.HighSpeed || state.Boosting ? "高速 600" : "低速 300") + (state.Boosting ? " · Shift" : "");
            low.BackColor = state.HighSpeed ? Raised : Color.FromArgb(44, 90, 79); high.BackColor = state.HighSpeed ? Color.FromArgb(44, 90, 79) : Raised;
            vector.Text = $"VX {v.vx}   VY {v.vy}   WZ {v.wz}"; pad.Keys = state.Keys; pad.Invalidate();
            aim.Yaw = yaw; aim.Pitch = pitch; aim.Invalidate(); target.Text = $"目标  Yaw {yaw / 10.0:0.0}° / Pitch {pitch / 10.0:0.0}°";
            hint.Text = state.Stopped ? "先恢复操控，再按住右键移动" : aiming ? "正在调整 · 松开右键保持目标" : "在网格内按住右键并移动";
            version.Text = offline.Checked ? "固件：离线，无硬件数据" : "固件：" + state.Version;
            if (state.Telemetry is { } t)
            {
                controller.Text = t.LowVoltage ? "主控：欠压停车" : t.BootLocked ? "主控：启动锁定" : !t.LinkAlive ? "主控：链路失联" :
                    state.Ready(now) ? "主控：已就绪" : "主控：有遥测，未就绪";
                battery.Text = t.BatteryValid ? $"电池：{t.BatteryMv / 1000.0:0.00} V" : "电池：电压检测未接入";
                actualVelocity.Text = $"底盘指令：VX {t.Vx}\nVY {t.Vy} / WZ {t.Wz}";
                reported.Text = $"软件报告角：\nYaw {t.Yaw10 / 10.0:0.0}° / Pitch {t.Pitch10 / 10.0:0.0}°";
                uptime.Text = $"主控运行：{TimeSpan.FromMilliseconds(t.UptimeMs):hh\\:mm\\:ss}";
            }
            else { controller.Text = "主控：无数据"; battery.Text = "电池：无数据"; actualVelocity.Text = "底盘指令：无数据"; reported.Text = "软件报告角：无数据"; uptime.Text = "运行：无数据"; }
            Text = "RM 步兵战车 · " + (state.Stopped ? stopReason : offline.Checked ? "离线演练" : "键鼠操控");
        }
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    private void ResumeControl()
    {
        var held = new[] { Keys.W, Keys.A, Keys.S, Keys.D, Keys.Q, Keys.E, Keys.ShiftKey, Keys.Space, Keys.X, Keys.RButton };
        if (held.Any(k => (GetAsyncKeyState((int)k) & 0x8000) != 0))
        { stopReason = "请先松开方向键、Shift、急停键和鼠标右键"; AddLog(stopReason); return; }
        lock (gate)
        {
            state.ClearKeys(); state.Heartbeat(Environment.TickCount64);
            if (!state.TryResume(Environment.TickCount64)) return;
            if (state.Telemetry is { } t)
            {
                yaw = Math.Clamp((int)t.Yaw10, RemoteControlState.YawMin, RemoteControlState.YawMax);
                pitch = Math.Clamp((int)t.Pitch10, RemoteControlState.PitchMin, RemoteControlState.PitchMax);
            }
            servoDirty = false;
        }
        AddLog(offline.Checked ? "演练已就绪" : "操控已恢复"); ActiveControl = null; Render();
    }
    private static DriveKey MapKey(Keys key) => key switch
    {
        Keys.W => DriveKey.Forward, Keys.S => DriveKey.Backward, Keys.A => DriveKey.Left, Keys.D => DriveKey.Right,
        Keys.Q => DriveKey.TurnLeft, Keys.E => DriveKey.TurnRight, Keys.ShiftKey => DriveKey.Boost, _ => DriveKey.None
    };
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.X or Keys.Space) StopControl("键盘急停，请松键后恢复");
        else if (e.KeyCode == Keys.Escape) { StopControl("Esc 停车"); if (linked) _ = DisconnectAsync("Esc 已停车断开"); }
        else if (e.KeyCode == Keys.R) CenterAim();
        else if (MapKey(e.KeyCode) != DriveKey.None) { lock (gate) state.SetKey(MapKey(e.KeyCode), true); }
        else return;
        // Keep KeyUp events available so releasing a direction always clears it.
        e.Handled = true;
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if ((keyData & Keys.KeyCode) == Keys.Space) { StopControl("空格急停，请松键后恢复"); return true; }
        if ((keyData & Keys.KeyCode) == Keys.Escape) { StopControl("Esc 停车"); if (linked) _ = DisconnectAsync("Esc 已停车断开"); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    private void StopControl(string reason, bool clearKeys = false)
    {
        lock (gate) { state.Stop(); if (clearKeys) state.ClearKeys(); pendingStop = true; servoDirty = false; }
        EndAim(); stopReason = reason; Render();
    }
    private void CenterAim()
    {
        lock (gate) { if (state.Stopped || !state.Ready(Environment.TickCount64)) return; yaw = pitch = 900; servoDirty = true; }
    }
    private void AimDown(object? sender, MouseEventArgs e)
    {
        lock (gate) if (e.Button != MouseButtons.Right || state.Stopped || !state.Ready(Environment.TickCount64)) return;
        ActiveControl = null; aiming = true; aim.Capture = true; Cursor.Clip = aim.RectangleToScreen(aim.ClientRectangle); lastMouse = Cursor.Position;
    }
    private void AimMove(object? sender, MouseEventArgs e)
    {
        if (!aiming) return;
        if ((Control.MouseButtons & MouseButtons.Right) == 0) { EndAim(); return; }
        lock (gate)
        {
            if (state.Stopped || !state.Ready(Environment.TickCount64)) { EndAim(); return; }
            var current = Cursor.Position; var dx = current.X - lastMouse.X; var dy = current.Y - lastMouse.Y;
            if (dx == 0 && dy == 0) return;
            yaw = Math.Clamp(yaw + dx * 2, RemoteControlState.YawMin, RemoteControlState.YawMax);
            pitch = Math.Clamp(pitch - dy * 2, RemoteControlState.PitchMin, RemoteControlState.PitchMax);
            servoDirty = true; lastMouse = aim.PointToScreen(new Point(aim.Width / 2, aim.Height / 2)); Cursor.Position = lastMouse;
        }
    }
    private void EndAim()
    {
        if (!aiming) return;
        aiming = false; aim.Capture = false; Cursor.Clip = Rectangle.Empty;
    }
    private void Post(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(action); } catch (InvalidOperationException) { }
    }
    private void AddLog(string text)
    {
        log.AppendText($"[{DateTime.Now:HH:mm:ss}] {text}{Environment.NewLine}");
        if (log.Lines.Length > 120) log.Text = string.Join(Environment.NewLine, log.Lines.TakeLast(100));
        log.SelectionStart = log.TextLength; log.ScrollToCaret();
    }
    private async void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (closeAllowed) return;
        e.Cancel = true; if (closing) return;
        closing = true; StopControl("正在关闭", true);
        while (busy) await Task.Delay(25);
        await DisconnectAsync("关闭前停车"); uiTimer.Stop(); uiTimer.Dispose(); EndAim(); closeAllowed = true; Close();
    }
    private sealed class AimPanel : Panel
    {
        public int Yaw { get; set; } = 900; public int Pitch { get; set; } = 900;
        public AimPanel() { DoubleBuffered = true; BackColor = Background; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; using var grid = new Pen(Raised);
            for (var x = 0; x < Width; x += 28) g.DrawLine(grid, x, 0, x, Height);
            for (var y = 0; y < Height; y += 28) g.DrawLine(grid, 0, y, Width, y);
            using var pen = new Pen(Mint, 2); var cx = Width / 2; var cy = Height / 2;
            g.DrawEllipse(pen, cx - 28, cy - 28, 56, 56); g.DrawLine(pen, cx - 40, cy, cx + 40, cy); g.DrawLine(pen, cx, cy - 40, cx, cy + 40);
            var px = 10 + (Width - 20) * Yaw / 1800; var py = 10 + (Height - 20) * (1600 - Pitch) / 1400;
            using var brush = new SolidBrush(Amber); g.FillEllipse(brush, px - 4, py - 4, 8, 8);
        }
    }
    private sealed class DirectionPad : Panel
    {
        public DriveKey Keys { get; set; }
        public DirectionPad() { DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); var cell = Math.Min(65, Math.Min(Width / 3, Height / 3)); if (cell < 20) return;
            var items = new[] { ("Q ↶", DriveKey.TurnLeft, 0, 0), ("W ↑", DriveKey.Forward, 1, 0), ("E ↷", DriveKey.TurnRight, 2, 0), ("A ←", DriveKey.Left, 0, 1), ("S ↓", DriveKey.Backward, 1, 1), ("D →", DriveKey.Right, 2, 1) };
            foreach (var (text, key, col, row) in items)
            {
                var rect = new Rectangle((Width - 3 * cell) / 2 + col * cell + 3, (Height - 2 * cell) / 2 + row * cell + 3, cell - 6, cell - 6);
                using var fill = new SolidBrush((Keys & key) != 0 ? Mint : Raised); e.Graphics.FillRectangle(fill, rect);
                TextRenderer.DrawText(e.Graphics, text, Font, rect, (Keys & key) != 0 ? Background : Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }
}
