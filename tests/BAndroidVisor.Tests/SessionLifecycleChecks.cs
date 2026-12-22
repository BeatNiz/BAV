using BAndroidVisor;
using System.Diagnostics;

internal static class SessionLifecycleChecks
{
    public static void Run(Action<bool, string> check)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var log = new List<string>();
                var tools = new Toolchain(Path.Combine(Path.GetTempPath(), "BAV-missing-" + Guid.NewGuid()));
                using var view = new DeviceView(new("test", "offline", "Test"), tools, new(false, false), log.Add);
                var rows = view.Controls.OfType<FlowLayoutPanel>().ToArray();
                var header = rows.Single(r => r.Controls.OfType<Button>().Any(b => b.Text == "TV"));
                var remote = rows.Single(r => r != header);
                var toggle = header.Controls.OfType<Button>().Single(b => b.Text == "TV");
                check(!remote.Visible, "TV controls start collapsed");
                toggle.PerformClick();
                check(remote.Visible && remote.Controls.Count == 5 && remote.Controls.Cast<Control>().All(c => !c.Enabled), "Offline TV cannot send directional commands");
                foreach (var size in new Size[] { new(360, 780), new(768, 1024), new(1280, 720), new(1920, 1080), new(3840, 2160) })
                {
                    view.Size = size;
                    view.PerformLayout();
                    var screen = view.Controls.OfType<Panel>().Single(c => c.Dock == DockStyle.Fill);
                    check(screen.Width == view.DisplayRectangle.Width && screen.Top >= remote.Bottom && screen.Height > 0 &&
                        header.Controls.Cast<Control>().All(c => c.Right <= header.ClientSize.Width), $"Android viewport and controls fit {size}");
                }
                toggle.PerformClick();
                check(!remote.Visible, "TV controls collapse without restarting video");
                using var readOnly = new DeviceView(new("tv", "offline", "TV"), tools, new(true, false), log.Add);
                check(!readOnly.Controls.OfType<FlowLayoutPanel>().SelectMany(r => r.Controls.OfType<Button>()).Any(b => b.Visible && b.Text == "TV"), "No remote in read-only mode");
                view.Start(); view.Start();
                Pump(100);
                check(log.Count == 0, "Offline session does not launch a process");
                view.UpdateAvailability("device");
                Pump(4300);
                check(log.Count(line => line.StartsWith("[test]")) == 2, "Failed launch retries once, duplicate Start does not duplicate loops");
                var watch = Stopwatch.StartNew();
                var stop = view.StopAsync();
                while (!stop.IsCompleted && watch.ElapsedMilliseconds < 2000) Pump(10);
                stop.GetAwaiter().GetResult();
                check(watch.ElapsedMilliseconds < 2000, "Closing cancels pending reconnect delay");
                var count = log.Count;
                view.UpdateAvailability("device");
                Pump(200);
                check(log.Count == count, "Closed view cannot restart after device returns");
                using var ios = new IosDeviceView(new("ios:00008110-0000000000000001", "offline", "iPhone"), tools, new(false, true, ClipboardSync: true), log.Add);
                check(!ios.Options.ReadOnly && !ios.Options.ClipboardSync && !ios.Options.External, "iPhone respects control choice and disables implicit clipboard sync");
                var beforeIos = log.Count;
                ios.Start(); ios.Start(); Pump(100);
                check(log.Count == beforeIos, "Disconnected iPhone does not launch capture");
                var iosStop = ios.StopAsync();
                var iosWatch = Stopwatch.StartNew();
                while (!iosStop.IsCompleted && iosWatch.ElapsedMilliseconds < 2000) Pump(10);
                check(iosStop.IsCompletedSuccessfully, "Closing iPhone cancels its reconnect wait");
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(15000)) throw new TimeoutException("Session lifecycle test stalled");
        if (failure != null) throw new Exception("Session lifecycle regression", failure);
    }
    private static void Pump(int milliseconds)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < milliseconds) { Application.DoEvents(); Thread.Sleep(10); }
    }
}
