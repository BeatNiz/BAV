namespace BAndroidVisor;

internal sealed class MainForm : Form
{
    private Toolchain _tools = null!;
    private readonly SessionStore _sessionStore = new(SessionStore.DefaultPath);
    private SavedSession _saved = new();
    private bool _sessionReady;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 3000 };
    private readonly CheckedListBox _devices = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, CheckOnClick = true, HorizontalScrollbar = true, IntegralHeight = false };
    private readonly ThemedButton _open = new() { Text = "Abrir seleccionados", Dock = DockStyle.Top, Height = 42, Enabled = false };
    private readonly ThemedButton _refresh = new() { Text = "Actualizar dispositivos", Dock = DockStyle.Top, Height = 35, Enabled = false };
    private readonly CheckBox _readOnly = new() { Text = "Solo lectura", AutoSize = true };
    private readonly CheckBox _clipboard = new() { Text = "Copiar y pegar texto (PC ↔ Android)", AutoSize = true, Checked = true };
    private readonly CheckBox _external = new() { Text = "Ventanas independientes", AutoSize = true };
    private readonly ThemedComboBox _quality = new() { Width = 270, AccessibleName = "Calidad de imagen" };
    private readonly ThemedComboBox _mode = new() { Width = 210, AccessibleName = "Vista" };
    private readonly FlowLayoutPanel _tabs = new() { Dock = DockStyle.Top, Height = 34, AutoScroll = true, WrapContents = false, Visible = false };
    private readonly Panel _deck = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(20, 23, 29) };
    private readonly Label _empty = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.LightGray, Text = "BAV\n\nSelecciona uno o varios dispositivos USB y pulsa Abrir.\n\nUsa Pestañas o Mosaico para organizar los visores." };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 22, Padding = new Padding(4, 2, 0, 0), Text = "Verificando dependencias…" };
    private readonly TextBox _diagnostic = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, Dock = DockStyle.Fill, WordWrap = false };
    private readonly List<DevicePanel> _views = [];
    private readonly Dictionary<string, (DateTime At, IReadOnlyList<AndroidDevice> Screens)> _displayCache = [];
    private DevicePanel? _active;
    private readonly List<SavedDevice> _waiting = [];
    private IReadOnlyList<AndroidDevice> _lastAndroid = [];
    private readonly HashSet<DevicePanel> _stopping = [];
    private readonly Panel _parking = new() { Visible = false };
    private readonly DeviceLayoutStore _layout = new();
    private bool _refreshing, _closing, _closed;
    private IosDiscovery? _iosDiscovery;
    private IReadOnlyList<AndroidDevice> _iosDevices = [];
    private string _iosStatus = "iPhone: comprobando USB";
    private readonly Panel _sidebar = new() { Dock = DockStyle.Left, Width = 252, Padding = new Padding(6) };
    private readonly ThemedComboBox _theme = new() { Width = 95, AccessibleName = "Tema" };


    public MainForm()
    {
        Text = "BAV · Android y iPhone"; Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterScreen; Size = new Size(1280, 850); MinimumSize = new Size(820, 500);
        Font = new Font("Segoe UI", 9);
        _open.Primary = true; _open.Height = 32; _open.Text = "Abrir";
        _refresh.Height = 28; _refresh.Text = "Actualizar USB";
        _quality.Width = 230; _mode.Width = 160;
        var options = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 158, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        options.Controls.Add(_readOnly); options.Controls.Add(_external); options.Controls.Add(_clipboard);
        _readOnly.CheckedChanged += (_, _) => _clipboard.Enabled = !_readOnly.Checked;
        _quality.Items.AddRange(["Equilibrado · 1600 / 30 fps", "Ligero · 1024 / 20 fps", "Detalle · 2400 / 60 fps"]); _quality.SelectedIndex = 0;
        options.Controls.Add(_quality);
        options.Controls.Add(new Label { Text = "Opciones para sesiones nuevas.\nAutoriza la depuración en cada Android.", AutoSize = true });
        var deviceFrame = new ThemedBorderPanel { Dock = DockStyle.Fill };
        deviceFrame.Controls.Add(_devices);
        var openFrame = new Panel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(0, 3, 0, 3) };
        _open.Dock = DockStyle.Fill; openFrame.Controls.Add(_open);
        var refreshFrame = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(0, 0, 0, 4) };
        _refresh.Dock = DockStyle.Fill; refreshFrame.Controls.Add(_refresh);
        _sidebar.Controls.Add(deviceFrame); _sidebar.Controls.Add(openFrame); _sidebar.Controls.Add(refreshFrame); _sidebar.Controls.Add(options);
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, WrapContents = false, Padding = new Padding(2) };
        var devicesButton = new ThemedButton { Text = "Dispositivos", AutoSize = true, Height = 26 };
        devicesButton.Click += (_, _) => _sidebar.Visible = !_sidebar.Visible;
        toolbar.Controls.Add(devicesButton);
        _mode.Items.AddRange(["Pestañas", "Mosaico", "Mosaico vertical"]); _mode.SelectedIndex = 0; toolbar.Controls.Add(_mode);
        _theme.Items.AddRange(["Oscuro", "Claro"]); _theme.SelectedIndex = 0; toolbar.Controls.Add(_theme);
        var diagnostics = new ThemedButton { Text = "Diagnóstico", AutoSize = true, Height = 26 };
        diagnostics.Click += (_, _) => ShowDiagnostics(); toolbar.Controls.Add(diagnostics);
        var help = new ThemedButton { Text = "Ayuda", AutoSize = true, Height = 26 };
        help.Click += (_, _) => MessageBox.Show(this, "Marca dispositivos y pulsa Abrir. Dispositivos muestra u oculta la lista.\n\nHaz clic en la imagen para usar el ratón y teclado. En Android con varias pantallas, marca cada Pantalla ID que quieras abrir. Los controles se dirigen al dispositivo y pantalla del panel; encendido y portapapeles pueden ser compartidos.\n\n← Atrás · ⌂ Inicio · ▣ Recientes · ☀ Despertar · Pegar: texto del PC · ↗ Separar · × Cerrar\n\nPulsa ☀ para despertar la pantalla y retirar un bloqueo sin clave. Si tiene PIN o contraseña, Android lo seguirá solicitando. El clic derecho sobre la pantalla también puede despertarla; el izquierdo es un toque normal.\n\nEl modo Solo lectura desactiva la interacción. Audio desactivado. Copia texto en Windows, haz clic en un campo del Android y pulsa Ctrl+V. Copiar texto en Android también actualiza el portapapeles de la PC. Puedes desactivar Copiar y pegar texto antes de abrir una sesión; Alt+V permite pegar manualmente.\n\nEn mosaico, arrastra los separadores para repartir el espacio. Mosaico vertical apila las pantallas. Doble clic en un separador reparte a partes iguales. Se recuerdan las proporciones de ancho y alto por dispositivo y pantalla, incluso al reiniciar BAV.\n\nLas pestañas ocultas mantienen su conexión. Si el dispositivo desaparece, sus visores se cierran y se vuelven a abrir cuando regresa. Al reiniciar se recuperan los visores y sus opciones. Cierra un recuadro con × para quitarlo de la sesión guardada.\n\nBAV incluye el motor y lo verifica en una caché local al arrancar.", "Uso de BAV", MessageBoxButtons.OK, MessageBoxIcon.Information);
        toolbar.Controls.Add(help);
        var iosHelp = new ThemedButton { Text = "iPhone", AutoSize = true, Height = 26 };
        iosHelp.Click += (_, _) => MessageBox.Show(this, IosDeviceView.HelpText, "iPhone en BAV", MessageBoxButtons.OK, MessageBoxIcon.Information);
        toolbar.Controls.Add(iosHelp);
        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(2) };
        content.Controls.Add(_deck); content.Controls.Add(_tabs);
        Controls.Add(_parking); Controls.Add(content); Controls.Add(_sidebar); Controls.Add(toolbar); Controls.Add(_status);
        _deck.Tag = "video"; _empty.Tag = "video"; _deck.Controls.Add(_empty);
        _theme.SelectedIndexChanged += (_, _) => ApplyTheme();
        _mode.SelectedIndexChanged += (_, _) => ArrangeViews();
        _open.Click += (_, _) => OpenSelected();
        _refresh.Click += async (_, _) => { _displayCache.Clear(); await RefreshDevicesAsync(); };
        _poll.Tick += async (_, _) => await RefreshDevicesAsync();
        Shown += async (_, _) => { ApplyTheme(); await InitializeAsync(); };
        FormClosing += OnClosing;
        _saved = _sessionStore.Load();
        _waiting.AddRange(_saved.Devices);
        _mode.SelectedIndex = _saved.Mode; _theme.SelectedIndex = _saved.Theme;
        _quality.SelectedIndex = _saved.Quality; _readOnly.Checked = _saved.ReadOnly;
        _clipboard.Checked = _saved.ClipboardSync; _external.Checked = _saved.External;
        var area = Screen.FromControl(this).WorkingArea;
        Size = new Size(Math.Min(_saved.Width, area.Width), Math.Min(_saved.Height, area.Height));
        foreach (var combo in new[] { _mode, _theme, _quality }) combo.SelectedIndexChanged += (_, _) => SaveSession();
        foreach (var check in new[] { _readOnly, _clipboard, _external }) check.CheckedChanged += (_, _) => SaveSession();
        ResizeEnd += (_, _) => SaveSession();
        ApplyTheme();
    }

    private void SaveSession()
    {
        if (!_sessionReady || _closing) return;
        var size = WindowState == FormWindowState.Normal ? Size : RestoreBounds.Size;
        try { _sessionStore.Save(new SavedSession
        {
            Mode = _mode.SelectedIndex, Theme = _theme.SelectedIndex, Quality = _quality.SelectedIndex,
            ReadOnly = _readOnly.Checked, ClipboardSync = _clipboard.Checked, External = _external.Checked,
            Width = size.Width, Height = size.Height, ActiveSerial = _active?.Device.Key,
            Devices = _views.Select(v => new SavedDevice(v.Device.Serial, v.Device.Model, v.Options)).Concat(_waiting).Take(8).ToArray()
        }); }
        catch (Exception ex) { Log("No se pudo guardar la sesión: " + ex.Message); }
    }

    private void AddView(AndroidDevice device, ViewOptions options)
    {
        options = options with { DisplayId = device.DisplayId };
        DevicePanel view = device.IsIos ? new IosDeviceView(device, _tools, options, Log) : new DeviceView(device, _tools, options, Log);
        view.CloseRequested += async current => await CloseViewAsync(current);
        _views.Add(view); _active = view;
        ArrangeViews(); view.Start();
    }

    private void ApplyTheme()
    {
        Theme.Dark = _theme.SelectedIndex != 1;
        Theme.Apply(this);
        HighlightTabs();
    }

    private void HighlightTabs()
    {
        foreach (ThemedButton tab in _tabs.Controls)
        { tab.Selected = tab.Tag == _active; tab.Invalidate(); }
    }

    private async Task InitializeAsync()
    {
        try
        {
            _tools = await Task.Run(BundledTools.Prepare);
            if (_closing) return;
            ArrangeViews();
            _iosDiscovery = new IosDiscovery(_tools); _iosDiscovery.Start();
            _sessionReady = true;
            _open.Enabled = _refresh.Enabled = true;
            await RefreshDevicesAsync();
            if (!_closing) _poll.Start();
        }
        catch (Exception ex)
        {
            if (_closing) return;
            _status.Text = "Dependencias no disponibles o modificadas.";
            Log(ex.Message);
            MessageBox.Show(this, ex.Message + "\n\nVuelve a compilar con scripts/Build.ps1. La caché local está en %LOCALAPPDATA%/BAV/runtime.", "No se pudo iniciar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task RefreshDevicesAsync()
    {
        if (_refreshing || _closing) return;
        _refreshing = true;
        try
        {
            var androidTask = _tools.Devices(_lifetime.Token);
            IReadOnlyList<AndroidDevice>? android = null;
            try { android = _lastAndroid = await androidTask; }
            catch (Exception ex) when (ex is not OperationCanceledException) { Log("ADB: " + ex.Message); }
            if (_closing) return;
            _iosDevices = _iosDiscovery?.Devices ?? [];
            _iosStatus = _iosDiscovery?.Status ?? "iPhone: iniciando…";
            var inventory = new DeviceInventory(android, _iosDiscovery?.HasInventory == true ? _iosDevices : null);
            var missing = _views.Where(v => inventory.Present(v.Device) == false && !_stopping.Contains(v)).ToArray();
            foreach (var view in missing)
            {
                _displayCache.Remove(view.Device.Serial);
                _waiting.Add(new(view.Device.Serial, view.Device.Model, view.Options));
            }
            await Task.WhenAll(missing.Select(CloseViewAsync));
            if (_closing) return;
            var screens = await Task.WhenAll(_lastAndroid.Select(DiscoverScreens));
            var devices = screens.SelectMany(x => x).Concat(_iosDevices).ToArray();
            if (_closing) return;
            var previous = _devices.Items.Cast<AndroidDevice>().Select(x => x.Label);
            if (!previous.SequenceEqual(devices.Select(x => x.Label)))
            {
                var checkedSerials = _devices.CheckedItems.Cast<AndroidDevice>().Select(x => x.Key).ToHashSet();
                var selected = (_devices.SelectedItem as AndroidDevice)?.Key;
                _devices.BeginUpdate(); _devices.Items.Clear();
                foreach (var device in devices)
                {
                    var index = _devices.Items.Add(device, checkedSerials.Contains(device.Key));
                    if (device.Key == selected) _devices.SelectedIndex = index;
                }
                _devices.EndUpdate();
            }
            var previousActive = _active;
            var restored = false;
            foreach (var saved in _waiting.ToArray())
            {
                if (_views.Count >= 8) break;
                var device = new AndroidDevice(saved.Serial, "disconnected", saved.Model, saved.Options.DisplayId);
                if (inventory.Present(device) != true) continue;
                _waiting.Remove(saved);
                if (_views.Any(v => v.Device.Key == device.Key)) continue;
                AddView(device, saved.Options);
                restored = true;
            }
            if (restored)
            {
                _active = previousActive ?? _views.FirstOrDefault(v => v.Device.Key == _saved.ActiveSerial) ?? _active;
                if (previousActive == null) _sidebar.Visible = false;
                ArrangeViews();
                SaveSession();
            }
            foreach (var view in _views.ToArray())
            {
                if (inventory.Present(view.Device) != true || _stopping.Contains(view)) continue;
                var state = devices.FirstOrDefault(d => d.Key == view.Device.Key)?.State;
                if (state == null && !view.Device.IsIos)
                {
                    var physical = _lastAndroid.FirstOrDefault(d => d.Serial == view.Device.Serial);
                    state = physical?.Ready == true ? "display-missing" : physical?.State;
                }
                view.UpdateAvailability(state);
            }
            await Task.WhenAll(_views.ToArray().Select(v => v.ProbeAsync()));
            if (_closing) return;
            _status.Text = $"USB · {(android == null ? "ADB sin respuesta" : $"{android.Count(x => x.Ready)} Android")} · {_iosDevices.Count} iPhone/iPad · {_views.Count} visores · {_iosStatus}";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!_closing) { _status.Text = "Error al consultar ADB: " + ex.Message; Log(ex.Message); } }
        finally { _refreshing = false; }
    }

    private async Task<IReadOnlyList<AndroidDevice>> DiscoverScreens(AndroidDevice device)
    {
        if (!device.Ready) { _displayCache.Remove(device.Serial); return [device]; }
        if (_displayCache.TryGetValue(device.Serial, out var cached) && DateTime.UtcNow - cached.At < TimeSpan.FromSeconds(15)) return cached.Screens;
        try
        {
            var screens = await _tools.Displays(device, _lifetime.Token);
            _displayCache[device.Serial] = (DateTime.UtcNow, screens);
            return screens;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Log("Pantallas Android: " + ex.Message);
            var fallback = cached.Screens ?? new[] { device };
            _displayCache[device.Serial] = (DateTime.UtcNow, fallback);
            return fallback;
        }
    }

    private void OpenSelected()
    {
        var selection = _devices.CheckedItems.Cast<AndroidDevice>().ToList();
        if (selection.Count == 0 && _devices.SelectedItem is AndroidDevice selected) selection.Add(selected);
        if (selection.Count == 0) { _status.Text = "Selecciona al menos un dispositivo de la lista."; return; }
        foreach (var device in selection)
        {
            if (!device.Ready && !device.IsIos)
            {
                _status.Text = $"{device.Serial}: {device.State}. Autoriza la depuración o revisa la conexión.";
                Log(_status.Text); continue;
            }
            var existing = _views.FirstOrDefault(x => x.Device.Key == device.Key);
            if (existing != null) { _active = existing; continue; }
            if (_views.Count >= 8) { Log("Límite de 8 visores simultáneos. Cierra una sesión antes de abrir otra."); break; }
            var quality = _quality.SelectedIndex switch { 1 => (1024, 20), 2 => (2400, 60), _ => (1600, 30) };
            AddView(device, new(_readOnly.Checked, _external.Checked, quality.Item1, quality.Item2, _clipboard.Checked));
        }
        ArrangeViews();
        if (_views.Count > 0) _sidebar.Visible = false;
        SaveSession();
    }

    private async Task CloseViewAsync(DevicePanel view)
    {
        if (!_stopping.Add(view)) return;
        view.Enabled = false;
        try { await view.StopAsync(); }
        finally { _stopping.Remove(view); }
        if (_closing) return;
        _views.Remove(view); _deck.Controls.Remove(view); view.Dispose();
        if (_active == view) _active = _views.LastOrDefault();
        if (_views.Count == 0) _sidebar.Visible = true;
        ArrangeViews(); SaveSession();
    }

    private void ArrangeViews()
    {
        _deck.SuspendLayout();
        // Detach sessions before disposing the old layout: changing the view must
        // never dispose a DeviceView or restart its scrcpy process.
        foreach (var view in _views)
        {
            view.Visible = false;
            _parking.Controls.Add(view);
        }
        _empty.Parent?.Controls.Remove(_empty);
        foreach (Control old in _deck.Controls.Cast<Control>().ToArray()) old.Dispose();
        var mosaic = _mode.SelectedIndex > 0;
        if (_views.Count == 0) _deck.Controls.Add(_empty);
        else if (!mosaic)
        {
            if (_active != null) { _deck.Controls.Add(_active); _active.Visible = true; }
        }
        else
        {
            var vertical = _mode.SelectedIndex == 2;
            var rows = new List<Control>();
            var groups = new List<string[]>();
            for (var i = 0; i < _views.Count; i += vertical ? 1 : 2)
            {
                Control row = _views[i];
                if (!vertical && i + 1 < _views.Count)
                    row = Split(row, _views[i + 1], Orientation.Vertical, [[_views[i].Device.Key]], [[_views[i + 1].Device.Key]]);
                rows.Add(row);
                groups.Add(_views.Skip(i).Take(vertical ? 1 : 2).Select(v => v.Device.Key).ToArray());
            }
            Control root = rows[^1];
            for (var i = rows.Count - 2; i >= 0; i--)
                root = Split(rows[i], root, Orientation.Horizontal, [groups[i]], groups.Skip(i + 1).ToArray());
            _deck.Controls.Add(root);
            foreach (var view in _views) view.Visible = true;
        }
        foreach (Control tab in _tabs.Controls.Cast<Control>().ToArray()) tab.Dispose();
        foreach (var view in _views)
        {
            var tab = new ThemedButton { Text = view.Device.Caption + " · " + view.Device.Serial, AutoSize = true, Height = 26, Tag = view, Margin = new Padding(1) };
            tab.Click += (_, _) => { _active = view; ArrangeViews(); SaveSession(); };
            _tabs.Controls.Add(tab);
        }
        _tabs.Visible = _views.Count > 0 && !mosaic;
        Theme.Apply(_deck); Theme.Apply(_tabs); HighlightTabs();
        _deck.ResumeLayout(true);
    }

    private Control Split(Control first, Control second, Orientation orientation, string[][] firstDevices, string[][] secondDevices)
    {
        var horizontalSpace = orientation == Orientation.Vertical;
        var split = new MosaicSplit(orientation, _layout.Ratio(firstDevices, secondDevices, horizontalSpace),
            ratio => { _layout.Resize(firstDevices, secondDevices, horizontalSpace, ratio);
                try { _layout.Save(); } catch (Exception ex) { Log("No se pudo guardar el tamaño: " + ex.Message); } });
        split.Panel1.Controls.Add(first);
        split.Panel2.Controls.Add(second);
        return split;
    }

    private void Log(string message)
    {
        if (_closing || IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(() => Log(message)); } catch (InvalidOperationException) { }
            return;
        }
        if (_diagnostic.TextLength > 50000) _diagnostic.Text = _diagnostic.Text[^25000..];
        _diagnostic.AppendText($"{DateTime.Now:HH:mm:ss} {message[..Math.Min(message.Length, 3000)]}{Environment.NewLine}");
    }

    private void ShowDiagnostics()
    {
        using var dialog = new Form { Icon = Branding.AppIcon, Text = "Diagnóstico · solo en memoria", Size = new Size(850, 500), StartPosition = FormStartPosition.CenterParent };
        var copy = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Both, WordWrap = false, Text = _diagnostic.Text };
        dialog.Padding = new Padding(12);
        var frame = new ThemedBorderPanel { Dock = DockStyle.Fill }; frame.Controls.Add(copy);
        dialog.Controls.Add(frame); Theme.Apply(dialog); dialog.Shown += (_, _) => Theme.Apply(dialog); dialog.ShowDialog(this);
    }

    private async void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (_closed) return;
        e.Cancel = true;
        if (_closing) return;
        SaveSession();
        _closing = true; _poll.Stop(); _lifetime.Cancel(); Enabled = false;
        await Task.WhenAll(_views.Select(v => v.StopAsync()).Append(_iosDiscovery?.StopAsync() ?? Task.CompletedTask));
        _closed = true; Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var view in _views) if (!view.IsDisposed) view.Dispose();
            _empty.Dispose(); _poll.Dispose(); _lifetime.Dispose(); _diagnostic.Dispose();
        }
        base.Dispose(disposing);
    }
}
