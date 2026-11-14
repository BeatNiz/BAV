using System.Diagnostics;
using System.Text.Json;

namespace BAndroidVisor;

internal sealed class IosDeviceView : DevicePanel
{
    private readonly Toolchain _tools;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly IosScreen _picture = new();
    private readonly ThemedButton _paste = new() { Text = "Pegar", Width = 58, Height = 26, Enabled = false };
    private readonly ThemedButton _copy = new() { Text = "Copiar", Width = 58, Height = 26, Enabled = false };
    private readonly ThemedButton _home = new() { Text = "⌂", AccessibleName = "Inicio iPhone", Width = 32, Height = 26, Enabled = false };
    private readonly System.Threading.Channels.Channel<string> _commands = System.Threading.Channels.Channel.CreateBounded<string>(128);
    private string? _copyRequest;
    private bool _live;
    private readonly Stopwatch _fpsClock = Stopwatch.StartNew();
    private int _frames, _fps;
    private long _noticeUntil;
    private void Notice(string text) { _state.Text = text; _noticeUntil = Environment.TickCount64 + 4000; }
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
        Options = options with { ClipboardSync = false, External = false };
        Dock = DockStyle.Fill; Padding = new Padding(1);
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, WrapContents = false, AutoScroll = false };
        header.Controls.Add(new Label { Text = device.Model, Width = 90, Height = 26, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft });
        _pair.Visible = device.State == "unauthorized";
        header.Controls.Add(_pair);
        header.Controls.Add(_home); header.Controls.Add(_paste); header.Controls.Add(_copy);
        _home.Click += (_, _) => Send(new { op = "home" });
        _paste.Click += (_, _) => Paste(); _copy.Click += (_, _) => Copy();
        _picture.Command += Send; _picture.PasteRequested += Paste; _picture.CopyRequested += Copy;
        _picture.LostFocus += (_, _) => _copyRequest = null;
        _pair.Click += (_, _) => { if (_pairing.IsCompleted) _pairing = PairAsync(); };
        var help = new ThemedButton { Text = "Ayuda iPhone", Width = 100, Height = 26 };
        help.Click += (_, _) => MessageBox.Show(this, HelpText, "iPhone en BAV", MessageBoxButtons.OK, MessageBoxIcon.Information);
        header.Controls.Add(help);
        var close = new ThemedButton { Text = "×", AccessibleName = "Cerrar sesión iPhone", Width = 32, Height = 26 };
        close.Click += (_, _) => RequestClose(); header.Controls.Add(close);
        _picture.Controls.Add(_message);
        Controls.Add(_picture); Controls.Add(_state); Controls.Add(header);
    }
    internal const string HelpText = "iPhone / iPad por USB\n\niOS 27 o posterior: vídeo HEVC, clics y arrastres táctiles, teclado físico y texto con Copiar/Pegar (Ctrl+C/V). Copiar solicita copiar la selección del campo activo y trae el texto del portapapeles. Pegar envía el texto de Windows al campo activo. No hay sincronización automática ni lectura del portapapeles en segundo plano. Máximo 64 KiB de texto.\n\nSolo lectura desactiva todos los controles. Para una sesión restaurada en solo lectura, ciérrala y ábrela desde Dispositivos desmarcando Solo lectura.\n\nWindows necesita Apple Mobile Device Service y el controlador USB oficial de Apple. Desbloquea el iPhone y acepta Confiar en él. Los servicios de desarrollo requieren modo desarrollador y Developer Disk Image compatible; BAV no modifica permisos ni descarga imágenes.\n\nMientras el vídeo está activo, el servicio de Apple puede impedir usar cámara/micrófono. Cierra el visor para liberarlos. Audio y gestos multitáctiles no incluidos. No abras simultáneamente otro visor externo del mismo iPhone.\n\nEn iOS anterior a 27 se conservan capturas periódicas de solo visualización. iOS 17.0–17.3 requiere un túnel externo no integrado. Contenido protegido o pantalla bloqueada puede impedir captura/control.";
    public override void Start() { if (_started) return; _started = true; _loop = RunAsync(); }
    public override Task ProbeAsync() => Task.CompletedTask;
    public override void UpdateAvailability(string? state)
    {
        if (_lifetime.IsCancellationRequested) return;
        _availability = state;
        _pair.Enabled = state == "unauthorized" && _pairing.IsCompleted;
        _pair.Visible = state == "unauthorized";
        _pair.Text = state == "device" ? "Vinculado" : "Vincular";
        if (state != "device")
        {
            ShowMessage(state == "unauthorized" ? "iPhone sin confianza · pulsa Vincular y acepta Confiar en el dispositivo" : "iPhone desconectado · esperando reconexión USB");
            KillWorker();
        }
    }
    private void ShowMessage(string text)
    {
        SetInput(false); _live = false;
        _state.Text = _message.Text = text; _message.Visible = true;
        var old = _picture.Image; _picture.Image = null; old?.Dispose(); _picture.Invalidate();
    }
    private void SetInput(bool enabled)
    {
        if (!enabled) { _picture.ReleaseInput(); _copyRequest = null; }
        _picture.InputEnabled = _paste.Enabled = _copy.Enabled = _home.Enabled = enabled && !Options.ReadOnly;
    }
    private void Send(object command)
    {
        if (!_picture.InputEnabled || _lifetime.IsCancellationRequested) return;
        if (!_commands.Writer.TryWrite(JsonSerializer.Serialize(command)))
        {
            _state.Text = "Entrada saturada · reconectando para liberar controles";
            _picture.InputEnabled = false;
            try { _process?.StandardInput.Close(); } catch (Exception) { }
        }
    }
    private void Paste()
    {
        if (!_picture.InputEnabled) return;
        try
        {
            if (!Clipboard.ContainsText()) { Notice("El portapapeles de Windows no contiene texto"); return; }
            var text = Clipboard.GetText();
            if (System.Text.Encoding.UTF8.GetByteCount(text) > 65536) { Notice("Máximo 64 KiB de texto"); return; }
            _picture.ReleaseInput(); Send(new { op = "paste", text }); _picture.Focus();
        }
        catch (System.Runtime.InteropServices.ExternalException) { Notice("Portapapeles ocupado; vuelve a intentar"); }
    }
    private void Copy()
    {
        if (!_picture.InputEnabled) return;
        _picture.ReleaseInput(); _copyRequest = Guid.NewGuid().ToString("N");
        Send(new { op = "copy", id = _copyRequest }); _picture.Focus();
    }
    private async Task WriteCommands(Process process, CancellationToken token)
    {
        await foreach (var command in _commands.Reader.ReadAllAsync(token))
        { await process.StandardInput.WriteLineAsync(command.AsMemory(), token); await process.StandardInput.FlushAsync(token); }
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
                    using var process = new Process { StartInfo = IosBackend.Command(_tools, "view", Device.Udid, Options.ReadOnly) };
                    _process = process;
                    using var inputLifetime = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                    Task writer = Task.CompletedTask;
                    try
                    {
                        process.Start();
                        while (_commands.Reader.TryRead(out _)) { }
                        writer = WriteCommands(process, inputLifetime.Token);
                        // Drain diagnostics without retaining device data or screenshot payloads.
                        process.ErrorDataReceived += (_, _) => { };
                        process.BeginErrorReadLine();
                        while (!_lifetime.IsCancellationRequested)
                        {
                            if (writer.IsFaulted) await writer;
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
                                _picture.Rotation = root.TryGetProperty("rotation", out var rotation) ? rotation.GetInt32() : 0;
                                _picture.Invalidate();
                                _frames++;
                                if (_fpsClock.ElapsedMilliseconds >= 1000) { _fps = (int)(_frames * 1000L / _fpsClock.ElapsedMilliseconds); _frames = 0; _fpsClock.Restart(); }
                                if (Environment.TickCount64 >= _noticeUntil)
                                    _state.Text = _live ? $"iPhone · vídeo en directo · {_fps} fps" + (Options.ReadOnly ? " · solo lectura" : " · control activo") : "iPhone · capturas periódicas · solo visualización (requiere iOS 27 para control)";
                            }
                            else if (root.GetProperty("kind").GetString() == "ready")
                            { _live = true; SetInput(root.GetProperty("control").GetBoolean()); }
                            else if (root.GetProperty("kind").GetString() == "clipboard")
                            {
                                if (Visible && _picture.Focused && root.GetProperty("id").GetString() == _copyRequest)
                                {
                                    var text = root.GetProperty("text").GetString() ?? "";
                                    if (System.Text.Encoding.UTF8.GetByteCount(text) <= 65536)
                                        try { if (text.Length > 0) { Clipboard.SetText(text); Notice("Texto del iPhone copiado a Windows"); } else Notice("El portapapeles del iPhone está vacío"); }
                                        catch (System.Runtime.InteropServices.ExternalException) { Notice("Portapapeles de Windows ocupado"); }
                                }
                                _copyRequest = null;
                            }
                            else if (root.GetProperty("kind").GetString() is "ack" or "input_error") Notice(root.GetProperty("message").GetString() ?? "Acción terminada");
                            else ShowMessage(root.GetProperty("message").GetString() ?? "Consulta Ayuda iPhone.");
                        }
                    }
                    finally
                    {
                        SetInput(false); inputLifetime.Cancel();
                        try { await writer; } catch (Exception) { }
                        await ShutdownWorker(process); _process = null;
                    }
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
    private static async Task ShutdownWorker(Process process)
    {
        try
        {
            if (process.HasExited) return;
            // EOF requests teardown, including Apple's remote-observation assertion.
            process.StandardInput.Close();
            var drain = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(22));
            await process.WaitForExitAsync(timeout.Token); await drain;
        }
        catch (Exception)
        { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (Exception) { } }
    }
    public override Task StopAsync() => _stop ??= StopCoreAsync();
    private async Task StopCoreAsync() { SetInput(false); _lifetime.Cancel(); await Task.WhenAll(_loop, _pairing); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _lifetime.Cancel(); KillWorker(); _picture.Image?.Dispose(); _picture.Image = null; _lifetime.Dispose(); }
        base.Dispose(disposing);
    }
}
