using System.Reflection;
using RMRemote;
internal static class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Check(string name, bool passed) { if (!passed) throw new Exception(name); Console.WriteLine("PASS: " + name); }
    private static object Field(MainForm form, string name) => typeof(MainForm).GetField(name, Private)!.GetValue(form)!;
    private static void Call(MainForm form, string name, params object?[] args) =>
        typeof(MainForm).GetMethods(Private).Single(m => m.Name == name && m.GetParameters().Length == args.Length
            && m.GetParameters().Select((p, i) => p.ParameterType.IsInstanceOfType(args[i])).All(x => x)).Invoke(form, args);
    private static IEnumerable<Control> All(Control control) => control.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(All(c)));
    private static void Layout(Control control) { control.CreateControl(); control.PerformLayout(); foreach (Control c in control.Controls) Layout(c); }
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var form = new MainForm();
        var state = (RemoteControlState)Field(form, "state");
        ((System.Windows.Forms.Timer)Field(form, "uiTimer")).Stop();
        var ports = (ComboBox)Field(form, "ports");
        Call(form, "RefreshPorts");
        var portNames = ports.Items.Cast<string>().ToArray();
        Check("the refreshed COM dropdown does not repeat port names",
            portNames.Length == portNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var size in new[] { new Size(1160, 720), new Size(1004, 661) })
        {
            form.ClientSize = size; Layout(form); Call(form, "Render"); Layout(form);
            foreach (var c in All(form).Where(c => c is Button || c is Label || c is ComboBox || c is CheckBox))
            {
                if (c.Parent is ScrollableControl { AutoScroll: true }) continue;
                Check($"{size.Width}: {c.Text.Split('\n')[0]} fits parent ({c.Bounds}, parent {c.Parent!.ClientSize})", c.Left >= 0 && c.Top >= 0 && c.Right <= c.Parent!.ClientSize.Width + 1 && c.Bottom <= c.Parent.ClientSize.Height + 1);
            }
            var logs = All(form).OfType<CheckBox>().Single(c => c.Text == "通信记录");
            logs.Checked = true; Layout(form);
            Check("expanded log has usable space", ((RichTextBox)Field(form, "log")).Height >= 100);
            Check("aim remains usable with expanded log", ((Control)Field(form, "aim")).Height >= 60);
            logs.Checked = false;
        }
        var offlineToggle = (CheckBox)Field(form, "offline");
        offlineToggle.Checked = false;
        var stamp = Environment.TickCount64;
        state.AcceptTelemetry(new RmTelemetry(0, 0, 0, 0, 0, 0, 0, 1, 0), stamp);
        Call(form, "Render");
        Check("telemetry without a verified PONG cannot display a ready controller",
            ((Label)Field(form, "controller")).Text != "主控：已就绪");
        offlineToggle.Checked = true;
        state.Reset(Environment.TickCount64, true); Check("offline starts stopped", state.Stopped);
        Call(form, "ResumeControl");
        Check("explicit resume works", !state.Stopped);
        var press = new KeyEventArgs(Keys.W);
        Call(form, "OnKeyDown", form, press);
        Check("driving does not suppress release events", !press.SuppressKeyPress);
        Check("keyboard W reaches state", state.Velocity(Environment.TickCount64) == (300, 0, 0));
        Call(form, "OnKeyUp", new KeyEventArgs(Keys.W));
        Check("releasing W clears motion", state.Velocity(Environment.TickCount64) == (0, 0, 0));
        Call(form, "OnKeyDown", form, new KeyEventArgs(Keys.W));
        Call(form, "OnKeyDown", form, new KeyEventArgs(Keys.X));
        Check("X latches stop while W held", state.Stopped && state.Keys.HasFlag(DriveKey.Forward));
        Call(form, "StopControl", "focus lost", true);
        Check("focus loss clears input", state.Keys == DriveKey.None && state.Stopped);
        Call(form, "ResumeControl");
        typeof(Button).GetMethod("OnClick", Private)!.Invoke(Field(form, "high"), [EventArgs.Empty]);
        Call(form, "OnKeyDown", form, new KeyEventArgs(Keys.W));
        Check("high preset survives direction key", state.Velocity(Environment.TickCount64) == (600, 0, 0));
        Console.WriteLine("All WinForms layout and interaction checks passed.");
    }
}
