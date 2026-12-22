using System.Diagnostics;

namespace BAndroidVisor;

internal sealed class DeviceView : DevicePanel
{
    private readonly Toolchain _tools;
    private readonly ViewOptions _options;
    public override ViewOptions Options => _options with { External = _detached || _options.External };
    private bool _detached, _running, _started;
    private bool? _legacyInput;
    private readonly List<Button> _navigation = [];
    private string? _availability;
    private readonly Label _state = new() { Dock = DockStyle.Bottom, Height = 22, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ThemedButton _paste = new() { Text = "Pegar", AccessibleName = "Pegar texto en este dispositivo", Width = 48, Height = 26, Margin = new Padding(1), Enabled = false };
    private DateTime _lastProbe = DateTime.MinValue;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Panel _screen = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(20, 23, 29) };
    private readonly Label _message = new() { Dock = DockStyle.Fill, ForeColor = Color.Silver, TextAlign = ContentAlignment.MiddleCenter };
    private readonly ThemedButton _popout = new() { Text = "Separar", AutoSize = true };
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
    public override AndroidDevice Device { get; }


    public DeviceView(AndroidDevice device, Toolchain tools, ViewOptions options, Action<string> log)
    {
        Device = device; _availability = device.State; _tools = tools; _options = options; _log = log;
        Dock = DockStyle.Fill; Padding = new Padding(1); Margin = new Padding(1);
        _screen.Tag = "video"; _message.Tag = "video";
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, AutoScroll = true, WrapContents = false };
        var titleLabel = new Label { Text = device.Caption + (options.ReadOnly ? " · Lectura" : ""), AutoEllipsis = true, Width = 140, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
        _tips.SetToolTip(titleLabel, device.Serial); header.Controls.Add(titleLabel);
        var remote = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, Visible = false, WrapContents = false };
        var tv = new ThemedButton { Text = "TV", AccessibleName = "Mostrar u ocultar mando de TV", Width = 34, Height = 26, Margin = new Padding(1), Visible = !options.ReadOnly };
        _tips.SetToolTip(tv, tv.AccessibleName);
        tv.Click += (_, _) =>
        {
            tv.Selected = !tv.Selected;
            remote.Visible = tv.Selected;
            tv.Invalidate();
        };
        header.Controls.Add(tv);
        foreach (var item in new[] { ("←", "4", "Atrás"), ("⌂", "3", "Inicio"), ("▣", "187", "Recientes"), ("☀", "224", "Despertar pantalla"),
            ("◀", "21", "Izquierda"), ("▲", "19", "Arriba"), ("OK", "23", "Seleccionar"), ("▼", "20", "Abajo"), ("▶", "22", "Derecha") })
        {
            var button = new ThemedButton { Text = item.Item1, AccessibleName = item.Item3, Width = 32, Height = 26, Margin = new Padding(1), Enabled = false };
            _tips.SetToolTip(button, item.Item3);
            button.Click += async (_, _) =>
            {
                if (!_running || _availability != "device" || _options.ReadOnly) return;
                button.Enabled = false;
                try
                {
                    if (_legacyInput == null)
                    {
                        var sdk = await ProcessRunner.Run(_tools.CreateStartInfo(_tools.Adb, ["-s", Device.Serial, "shell", "getprop", "ro.build.version.sdk"]), TimeSpan.FromSeconds(4), _lifetime.Token);
                        _legacyInput = int.TryParse(sdk.Output.Trim(), out var level) && level < 29;
                    }
                    var result = await ProcessRunner.Run(_tools.Navigation(Device, item.Item2, _legacyInput.Value), TimeSpan.FromSeconds(4), _lifetime.Token);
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
                finally { if (!button.IsDisposed) button.Enabled = !options.ReadOnly && _running && _availability == "device"; }
            };
            var row = item.Item2 is "19" or "20" or "21" or "22" or "23" ? remote : header;
            row.Controls.Add(button); _navigation.Add(button);
        }
        _paste.Click += (_, _) =>
        {
            if (_options.ReadOnly || !_running || _availability != "device") return;
            try
            {
                if (!Clipboard.ContainsText()) { _state.Text = "El portapapeles de Windows no contiene texto."; return; }
                NativeWindow.PasteClipboard(_window);
                _state.Text = "Pegado solicitado · selecciona primero un campo de texto en Android";
            }
            catch (Exception ex) { _state.Text = "No se pudo pegar: " + ex.Message; }
        };
        _tips.SetToolTip(_paste, "Pegar texto del PC en este Android (también con sincronización desactivada)");
        header.Controls.Add(_paste);
        _popout.Enabled = false;
        _popout.AutoSize = false; _popout.Text = "↗"; _popout.AccessibleName = "Separar";
        _popout.Width = 32; _popout.Height = 26; _popout.Margin = new Padding(1);
        _tips.SetToolTip(_popout, "Separar ventana");
        _popout.Click += (_, _) => Detach();
        header.Controls.Add(_popout);
        var close = new ThemedButton { Text = "×", AccessibleName = "Cerrar sesión", Width = 32, Height = 26, Margin = new Padding(1) };
        _tips.SetToolTip(close, "Cerrar sesión");
        close.Click += (_, _) => RequestClose();
        header.Controls.Add(close);
        header.SizeChanged += (_, _) =>
        {
            int buttonsWidth = header.Controls.Cast<Control>().Where(c => c != titleLabel && (c != tv || !options.ReadOnly)).Sum(c => c.Width + c.Margin.Horizontal);
            titleLabel.Width = Math.Clamp(header.ClientSize.Width - buttonsWidth - titleLabel.Margin.Horizontal, LogicalToDeviceUnits(38), LogicalToDeviceUnits(140));
        };
        _screen.Controls.Add(_message);
        Controls.Add(_screen); Controls.Add(_state); Controls.Add(remote); Controls.Add(header);
        LocationChanged += (_, _) => { if (_embedded) NativeWindow.Fit(_window, _screen); };
        _screen.Resize += (_, _) => { if (_embedded) NativeWindow.Fit(_window, _screen); };
        _screen.VisibleChanged += (_, _) => { if (_embedded) NativeWindow.Fit(_window, _screen); };
        _fitTimer.Tick += (_, _) => { if (_embedded) NativeWindow.Fit(_window, _screen); };
        _fitTimer.Start();
    }

    public override void Start() { if (_started) return; _started = true; _launch = RunAsync(); }

    public override void UpdateAvailability(string? state)
    {
        if (_lifetime.IsCancellationRequested) return;
        _availability = state;
        _paste.Enabled = _running && state == "device" && !_options.ReadOnly;
        foreach (var button in _navigation) button.Enabled = _paste.Enabled;
        if (state != "device")
        {
            _state.Text = _message.Text = DeviceStatus.Availability(state);
            if (!_running) _message.Visible = true;
            if (_window != 0) NativeWindow.PostMessage(_window, 0x0010, 0, 0);
        }
    }

    public override async Task ProbeAsync()
    {
        if (!_running || _availability != "device" || DateTime.UtcNow - _lastProbe < TimeSpan.FromSeconds(9)) return;
        _lastProbe = DateTime.UtcNow;
        var process = _process;
        try
        {
            var power = await ProcessRunner.Run(_tools.CreateStartInfo(_tools.Adb, ["-s", Device.Serial, "shell", "dumpsys", "power"]), TimeSpan.FromSeconds(3), _lifetime.Token);
            var policy = await ProcessRunner.Run(_tools.CreateStartInfo(_tools.Adb, ["-s", Device.Serial, "shell", "dumpsys", "window", "policy"]), TimeSpan.FromSeconds(3), _lifetime.Token);
            if (!_lifetime.IsCancellationRequested && _running && _process == process && _availability == "device")
                _state.Text = DeviceStatus.Screen(power.ExitCode == 0 ? power.Output : "", policy.ExitCode == 0 ? policy.Output : "");
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!_lifetime.IsCancellationRequested && _running) _state.Text = "Conectado · estado de pantalla no disponible"; }
    }

    private async Task RunAsync()
    {
        int failures = 0;
        try
        {
            while (!_lifetime.IsCancellationRequested)
            {
                if (_availability != "device")
                {
                    _state.Text = _message.Text = DeviceStatus.Availability(_availability);
                    _message.Visible = true;
                    await Task.Delay(1000, _lifetime.Token);
                    continue;
                }
                try { await LaunchAsync(); failures = 0; }
                catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { break; }
                catch (Exception ex) { failures++; _log($"[{Device.Serial}] {ex.Message}"); }
                finally { await StopProcessAsync(); }
                if (_lifetime.IsCancellationRequested) break;
                var seconds = DeviceStatus.RetrySeconds(failures);
                _state.Text = _message.Text = _availability == "device"
                    ? $"Visor interrumpido · reintentando en {seconds} s (ver Diagnóstico)"
                    : DeviceStatus.Availability(_availability);
                _message.Visible = true;
                await Task.Delay(TimeSpan.FromSeconds(seconds), _lifetime.Token);
            }
        }
        catch (OperationCanceledException) { }
    }
    private async Task LaunchAsync()
    {
        {
            var videoReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _state.Text = _message.Text = "Conectando por ADB…";
            _message.Visible = true;
            _legacyInput = null;
            var title = $"BAV · {Device.Caption} · {Device.Serial} · " + Guid.NewGuid().ToString("N")[..8];
            _port = new PortLease();
            _process = new Process { StartInfo = _tools.Mirror(Device.Serial, title, Options, _port.Port) };
            _process.OutputDataReceived += (_, e) => ReceiveLog(e.Data, videoReady);
            _process.ErrorDataReceived += (_, e) => ReceiveLog(e.Data, videoReady);
            _port.ReleaseSocket();
            _process.Start();
            _process.BeginOutputReadLine(); _process.BeginErrorReadLine();
            var exited = _process.WaitForExitAsync(_lifetime.Token);
            var ready = videoReady.Task.WaitAsync(TimeSpan.FromSeconds(25), _lifetime.Token);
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
            if (!Options.External)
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
            _running = true; _paste.Enabled = !_options.ReadOnly;
            foreach (var button in _navigation) button.Enabled = _paste.Enabled;
            _state.Text = "Conectado · comprobando pantalla…"; _lastProbe = DateTime.MinValue;
            await _process.WaitForExitAsync(_lifetime.Token);
            _log($"[{Device.Serial}] El motor finalizó con código {_process.ExitCode}.");
        }
    }

    private void Detach()
    {
        if (!_embedded) return;
        NativeWindow.Detach(_window, _originalStyle);
        _detached = true;
        _embedded = false; _popout.Enabled = false;
        _message.Text = "Visor abierto en ventana independiente. Cierra y abre la sesión para volver a integrarlo.";
        _message.Visible = true;
    }
    private void ReceiveLog(string? line, TaskCompletionSource videoReady)
    {
        if (line == null) return;
        _log($"[{Device.Serial}] {line}");
        if (line.Contains("INFO: Texture", StringComparison.Ordinal)) videoReady.TrySetResult();
    }

    public override Task StopAsync() => _stop ??= StopCoreAsync();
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
        finally {
            _running = false; _paste.Enabled = false; _popout.Enabled = false;
            foreach (var button in _navigation) button.Enabled = false;
            if (_owner != null) { _owner.LocationChanged -= OwnerMoved; _owner.SizeChanged -= OwnerMoved; _owner = null; }
            NativeWindow.Forget(_window);
            process.Dispose(); _process = null; _port?.Dispose(); _port = null; _window = 0; _embedded = false; }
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
