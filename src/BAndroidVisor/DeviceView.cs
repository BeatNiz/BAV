using System.Diagnostics;

namespace BAndroidVisor;

internal sealed class DeviceView : Panel
{
    private readonly Toolchain _tools;
    private readonly ViewOptions _options;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Panel _screen = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(20, 23, 29) };
    private readonly Label _message = new() { Dock = DockStyle.Fill, ForeColor = Color.Silver, TextAlign = ContentAlignment.MiddleCenter };
    private readonly Button _popout = new() { Text = "Separar", AutoSize = true };
    private readonly System.Windows.Forms.Timer _fitTimer = new() { Interval = 400 };
    private readonly ToolTip _tips = new();
    private Process? _process;
    private PortLease? _port;
    private Task _launch = Task.CompletedTask;
    private Task? _stop;
    private nint _window;
    private long _originalStyle;
    private bool _embedded;
    private Form? _owner;
    private readonly TaskCompletionSource _videoReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public AndroidDevice Device { get; }
    public event Action<DeviceView>? CloseRequested;

    public DeviceView(AndroidDevice device, Toolchain tools, ViewOptions options, Action<string> log)
    {
        Device = device; _tools = tools; _options = options; _log = log;
        Dock = DockStyle.Fill; Padding = new Padding(1); Margin = new Padding(1);
        _screen.Tag = "video"; _message.Tag = "video";
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, AutoScroll = true, WrapContents = false };
        var titleLabel = new Label { Text = device.Model + (options.ReadOnly ? " · Lectura" : ""), AutoEllipsis = true, Width = 140, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
        _tips.SetToolTip(titleLabel, device.Serial); header.Controls.Add(titleLabel);
        foreach (var item in new[] { ("←", "4", "Atrás"), ("⌂", "3", "Inicio"), ("▣", "187", "Recientes"), ("☀", "224", "Despertar pantalla") })
        {
            var button = new Button { Text = item.Item1, AccessibleName = item.Item3, Width = 32, Height = 26, Margin = new Padding(1), Enabled = !options.ReadOnly };
            _tips.SetToolTip(button, item.Item3);
            button.Click += async (_, _) =>
            {
                button.Enabled = false;
                try
                {
                    var result = await ProcessRunner.Run(_tools.CreateStartInfo(_tools.Adb, ["-s", Device.Serial, "shell", "input", "keyevent", item.Item2]), TimeSpan.FromSeconds(4), _lifetime.Token);
                    if (result.ExitCode != 0) _log("No se pudo enviar la tecla: " + result.Error);
                    else if (item.Item2 == "224")
                    {
                        // Android dismisses only non-secure keyguards. PIN/password
                        // protection stays under Android's control. WAKEUP never toggles off.
                        var unlock = await ProcessRunner.Run(_tools.CreateStartInfo(_tools.Adb,
                            ["-s", Device.Serial, "shell", "wm", "dismiss-keyguard"]), TimeSpan.FromSeconds(4), _lifetime.Token);
                        if (unlock.ExitCode != 0) _log("Android mantiene el bloqueo; desbloquea en el visor: " + unlock.Error);
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { _log(ex.Message); }
                finally { if (!button.IsDisposed) button.Enabled = !options.ReadOnly; }
            };
            header.Controls.Add(button);
        }
        _popout.Enabled = false;
        _popout.AutoSize = false; _popout.Text = "↗"; _popout.AccessibleName = "Separar";
        _popout.Width = 32; _popout.Height = 26; _popout.Margin = new Padding(1);
        _tips.SetToolTip(_popout, "Separar ventana");
        _popout.Click += (_, _) => Detach();
        header.Controls.Add(_popout);
        var close = new Button { Text = "×", AccessibleName = "Cerrar sesión", Width = 32, Height = 26, Margin = new Padding(1) };
        _tips.SetToolTip(close, "Cerrar sesión");
        close.Click += (_, _) => CloseRequested?.Invoke(this);
        header.Controls.Add(close);
        _screen.Controls.Add(_message);
        Controls.Add(_screen); Controls.Add(header);
        LocationChanged += (_, _) => { if (_embedded) NativeWindow.Fit(_window, _screen); };
        _screen.Resize += (_, _) => { if (_embedded) NativeWindow.Fit(_window, _screen); };
        _screen.VisibleChanged += (_, _) => { if (_embedded) NativeWindow.Fit(_window, _screen); };
        _fitTimer.Tick += (_, _) => { if (_embedded) NativeWindow.Fit(_window, _screen); };
        _fitTimer.Start();
    }

    public void Start() => _launch = LaunchAsync();
    private async Task LaunchAsync()
    {
        try
        {
            _message.Text = "Conectando por ADB…";
            var title = $"BAV · {Device.Model} · {Device.Serial} · " + Guid.NewGuid().ToString("N")[..8];
            _port = new PortLease();
            _process = new Process { StartInfo = _tools.Mirror(Device.Serial, title, _options, _port.Port) };
            _process.OutputDataReceived += (_, e) => ReceiveLog(e.Data);
            _process.ErrorDataReceived += (_, e) => ReceiveLog(e.Data);
            _port.ReleaseSocket();
            _process.Start();
            _process.BeginOutputReadLine(); _process.BeginErrorReadLine();
            var exited = _process.WaitForExitAsync(_lifetime.Token);
            var ready = _videoReady.Task.WaitAsync(TimeSpan.FromSeconds(25), _lifetime.Token);
            if (await Task.WhenAny(exited, ready) == exited) throw new IOException("El motor finalizó antes del primer fotograma.");
            await ready;
            // scrcpy opens its HWND before video dimensions exist. Wait for the first
            // texture and one event-loop turn before resizing to avoid division by zero.
            await Task.Delay(200, _lifetime.Token);
            var deadline = Stopwatch.StartNew();
            while (deadline.Elapsed < TimeSpan.FromSeconds(25))
            {
                _lifetime.Token.ThrowIfCancellationRequested();
                if (_process.HasExited) throw new IOException("El visor terminó. Consulta Diagnóstico; comprueba la autorización ADB.");
                _window = NativeWindow.Find(_process.Id, title);
                if (_window != 0) break;
                await Task.Delay(100, _lifetime.Token);
            }
            if (_window == 0) throw new TimeoutException("No apareció la ventana de video en 25 segundos.");
            NativeWindow.DisableFileDrop(_window);
            NativeWindow.ApplyBranding(_window);
            if (!_options.External)
            {
                try
                {
                    _originalStyle = NativeWindow.Embed(_window, _screen);
                    _embedded = true; _message.Visible = false; _popout.Enabled = true;
                    _owner = FindForm();
                    if (_owner != null) { _owner.LocationChanged += OwnerMoved; _owner.SizeChanged += OwnerMoved; }
                }
                catch (Exception ex)
                {
                    throw new IOException("No se pudo integrar el visor en el panel.", ex);
                }
            }
            else _message.Text = "Visor abierto en ventana independiente. Puedes moverlo a otro monitor.";
            _ = MonitorExitAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _message.Text = ex.Message + " Cierra este visor y vuelve a abrirlo para reintentar.";
            _log($"[{Device.Serial}] {ex}");
            await StopProcessAsync();
        }
    }

    private async Task MonitorExitAsync()
    {
        try
        {
            if (_process == null) return;
            await _process.WaitForExitAsync(_lifetime.Token);
            if (_lifetime.IsCancellationRequested || IsDisposed) return;
            _log($"[{Device.Serial}] El motor finalizó con código {_process.ExitCode}.");
            _embedded = false; _window = 0; _popout.Enabled = false;
            _message.Text = "Sesión finalizada o dispositivo desconectado. Cierra este visor y vuelve a abrirlo para reconectar.";
            _message.Visible = true;
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (Exception ex) { _log(ex.Message); }
    }

    private void Detach()
    {
        if (!_embedded) return;
        NativeWindow.Detach(_window, _originalStyle);
        _embedded = false; _popout.Enabled = false;
        _message.Text = "Visor abierto en ventana independiente. Cierra y abre la sesión para volver a integrarlo.";
        _message.Visible = true;
    }
    private void ReceiveLog(string? line)
    {
        if (line == null) return;
        _log($"[{Device.Serial}] {line}");
        if (line.Contains("INFO: Texture", StringComparison.Ordinal)) _videoReady.TrySetResult();
    }

    public Task StopAsync() => _stop ??= StopCoreAsync();
    private void OwnerMoved(object? sender, EventArgs e) { if (_embedded) NativeWindow.Fit(_window, _screen); }
    private async Task StopCoreAsync()
    {
        _lifetime.Cancel();
        await _launch;
        await StopProcessAsync();
    }
    private async Task StopProcessAsync()
    {
        var process = _process;
        if (process == null) return;
        try
        {
            if (!process.HasExited)
            {
                if (_window != 0 && NativeWindow.IsWindow(_window)) NativeWindow.PostMessage(_window, 0x0010, 0, 0);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await process.WaitForExitAsync(timeout.Token); }
                catch (OperationCanceledException) { if (!process.HasExited) process.Kill(); }
            }
        }
        catch (Exception ex) { _log("No se pudo cerrar el visor: " + ex.Message); }
        finally { process.Dispose(); _process = null; _port?.Dispose(); _port = null; _window = 0; _embedded = false; }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_owner != null) { _owner.LocationChanged -= OwnerMoved; _owner.SizeChanged -= OwnerMoved; _owner = null; }
            _tips.Dispose(); _fitTimer.Dispose(); _lifetime.Cancel(); _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
