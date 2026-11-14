using System.Diagnostics;
using System.Text.Json;

namespace BAndroidVisor;

internal sealed class IosDeviceView : DevicePanel
{
    private readonly Toolchain _tools;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly PictureBox _picture = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Tag = "video", AccessibleName = "Pantalla iPhone, solo visualización" };
    private readonly Label _message = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Tag = "video", Padding = new Padding(24) };
    private readonly Label _state = new() { Dock = DockStyle.Bottom, Height = 22, AutoEllipsis = true };
    private readonly ThemedButton _pair = new() { Text = "Vincular", Width = 82, Height = 26 };
    private Process? _process;
    private Task _loop = Task.CompletedTask, _pairing = Task.CompletedTask;
    private Task? _stop;
    private bool _started;
    private string? _availability;
    public override AndroidDevice Device { get; }
    public override ViewOptions Options { get; }
    public IosDeviceView(AndroidDevice device, Toolchain tools, ViewOptions options, Action<string> log)
    {
        Device = device; _tools = tools; _log = log; _availability = device.State;
        _pair.Enabled = device.State == "unauthorized";
        Options = options with { ReadOnly = true, ClipboardSync = false, External = false };
        Dock = DockStyle.Fill; Padding = new Padding(1);
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, WrapContents = false, AutoScroll = true };
        header.Controls.Add(new Label { Text = device.Model, Width = 150, Height = 26, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft });
        header.Controls.Add(_pair);
        _pair.Click += (_, _) => { if (_pairing.IsCompleted) _pairing = PairAsync(); };
        var help = new ThemedButton { Text = "Ayuda iPhone", Width = 100, Height = 26 };
        help.Click += (_, _) => MessageBox.Show(this, HelpText, "iPhone en BAV", MessageBoxButtons.OK, MessageBoxIcon.Information);
        header.Controls.Add(help);
        var close = new ThemedButton { Text = "×", AccessibleName = "Cerrar sesión iPhone", Width = 32, Height = 26 };
        close.Click += (_, _) => RequestClose(); header.Controls.Add(close);
        _picture.Controls.Add(_message);
        Controls.Add(_picture); Controls.Add(_state); Controls.Add(header);
    }
    internal const string HelpText = "iPhone / iPad por USB · solo visualización\n\nBAV incorpora pymobiledevice3. Windows necesita Apple Mobile Device Service y el controlador USB de Apple (instalación oficial de Apple).\n\nDesbloquea el iPhone. Vincular solicita la confianza; acepta Confiar en el propio teléfono. BAV no acepta permisos por ti.\n\nLa captura necesita servicios de desarrollo: modo desarrollador cuando iOS lo exige y una Developer Disk Image compatible. Deben prepararse con las herramientas oficiales/documentadas; BAV no cambia esos ajustes ni descarga imágenes automáticamente.\n\niOS 17.4+ usa un túnel USB en el proceso. iOS 17.0–17.3 no está soportado por este túnel de Windows. Versiones anteriores usan DVT por USB.\n\nLa imagen se actualiza mediante capturas periódicas (aprox. 1 por segundo, según el dispositivo). No es vídeo de 30 fps. Puedes mezclar Android y iPhone en mosaico o pestañas.\n\nEsta versión no envía clics, teclado, audio ni portapapeles al iPhone. El control/vídeo de iOS 27+ documentado por pymobiledevice3 todavía no está integrado en BAV. El bloqueo o contenido protegido puede impedir la captura.";
    public override void Start() { if (_started) return; _started = true; _loop = RunAsync(); }
    public override Task ProbeAsync() => Task.CompletedTask;
    public override void UpdateAvailability(string? state)
    {
        if (_lifetime.IsCancellationRequested) return;
        _availability = state;
        _pair.Enabled = state == "unauthorized" && _pairing.IsCompleted;
        _pair.Text = state == "device" ? "Vinculado" : "Vincular";
        if (state != "device")
        {
            ShowMessage(state == "unauthorized" ? "iPhone sin confianza · pulsa Vincular y acepta Confiar en el dispositivo" : "iPhone desconectado · esperando reconexión USB");
            KillWorker();
        }
    }
    private void ShowMessage(string text)
    {
        _state.Text = _message.Text = text; _message.Visible = true;
        var old = _picture.Image; _picture.Image = null; old?.Dispose();
    }
    private async Task PairAsync()
    {
        _pair.Enabled = false;
        ShowMessage("Desbloquea el iPhone y acepta Confiar cuando lo solicite.");
        try
        {
            var result = await ProcessRunner.Run(IosBackend.Command(_tools, "pair", Device.Udid), TimeSpan.FromSeconds(55), _lifetime.Token, killProcessTree: true);
            using var json = JsonDocument.Parse(result.Output);
            if (!_lifetime.IsCancellationRequested) ShowMessage(json.RootElement.GetProperty("message").GetString() ?? "Revisa la confianza en el iPhone.");
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!_lifetime.IsCancellationRequested) ShowMessage("No se completó la vinculación. Revisa el iPhone y el cable USB."); }
        finally { if (!_pair.IsDisposed) _pair.Enabled = !_lifetime.IsCancellationRequested && _availability == "unauthorized"; }
    }
    private async Task RunAsync()
    {
        try
        {
            while (!_lifetime.IsCancellationRequested)
            {
                if (_availability != "device")
                {
                    UpdateAvailability(_availability);
                    await Task.Delay(1000, _lifetime.Token); continue;
                }
                ShowMessage("Conectando con los servicios de captura de iOS…");
                try
                {
                    using var process = new Process { StartInfo = IosBackend.Command(_tools, "view", Device.Udid) };
                    _process = process;
                    try
                    {
                        process.Start();
                        // Drain diagnostics without retaining device data or screenshot payloads.
                        process.ErrorDataReceived += (_, _) => { };
                        process.BeginErrorReadLine();
                        while (!_lifetime.IsCancellationRequested)
                        {
                            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                            timeout.CancelAfter(TimeSpan.FromSeconds(60));
                            var line = await process.StandardOutput.ReadLineAsync(timeout.Token);
                            if (line == null) break;
                            if (line.Length > 8_000_000) throw new InvalidDataException("Respuesta iOS demasiado grande.");
                            using var json = JsonDocument.Parse(line);
                            var root = json.RootElement;
                            if (root.GetProperty("kind").GetString() == "frame")
                            {
                                if (_availability != "device") break;
                                using var data = new MemoryStream(Convert.FromBase64String(root.GetProperty("data").GetString()!));
                                using var decoded = Image.FromStream(data, true, true);
                                if (decoded.Width > 1600 || decoded.Height > 1600) throw new InvalidDataException("Captura fuera de límites.");
                                var next = new Bitmap(decoded); var old = _picture.Image;
                                _picture.Image = next; old?.Dispose(); _message.Visible = false;
                                _state.Text = "iPhone conectado · capturas periódicas · solo visualización";
                            }
                            else ShowMessage(root.GetProperty("message").GetString() ?? "Consulta Ayuda iPhone.");
                        }
                    }
                    finally { KillWorker(); _process = null; }
                }
                catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    _log("Visor iPhone: " + ex.GetType().Name);
                    ShowMessage("No se pudo capturar el iPhone. Consulta Ayuda iPhone; se reintentará automáticamente.");
                }
                // Preserve the actionable error while waiting; never show a stale frame.
                if (!_message.Visible) ShowMessage("Captura iPhone interrumpida · esperando reconexión");
                await Task.Delay(10000, _lifetime.Token);
            }
        }
        catch (OperationCanceledException) { }
    }
    private void KillWorker()
    {
        try { if (_process != null && !_process.HasExited) _process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
    public override Task StopAsync() => _stop ??= StopCoreAsync();
    private async Task StopCoreAsync() { _lifetime.Cancel(); KillWorker(); await Task.WhenAll(_loop, _pairing); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _lifetime.Cancel(); KillWorker(); _picture.Image?.Dispose(); _picture.Image = null; _lifetime.Dispose(); }
        base.Dispose(disposing);
    }
}
