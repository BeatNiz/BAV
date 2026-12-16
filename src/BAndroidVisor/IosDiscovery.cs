using System.Diagnostics;
using System.Text.Json;

namespace BAndroidVisor;

// A single worker watches USB so Python extraction and Apple discovery never
// block Android's refresh loop or spawn a process every timer tick.
internal sealed class IosDiscovery(Toolchain tools)
{
    private readonly CancellationTokenSource _lifetime = new();
    private Process? _process;
    private Task _loop = Task.CompletedTask;
    public IReadOnlyList<AndroidDevice> Devices { get; private set; } = [];
    public bool HasInventory { get; private set; }
    public string Status { get; private set; } = "iPhone: buscando USB…";
    public void Start() => _loop = RunAsync();
    private async Task RunAsync()
    {
        try
        {
            while (!_lifetime.IsCancellationRequested)
            {
                try
                {
                    using var process = new Process { StartInfo = IosBackend.Command(tools, "watch") };
                    _process = process;
                    try
                    {
                        process.Start();
                        process.ErrorDataReceived += (_, _) => { }; process.BeginErrorReadLine();
                        while (true)
                        {
                            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                            timeout.CancelAfter(TimeSpan.FromSeconds(60));
                            var line = await process.StandardOutput.ReadLineAsync(timeout.Token);
                            if (line == null || line.Length > 65536) throw new IOException("Sin respuesta iOS");
                            using var json = JsonDocument.Parse(line);
                            HasInventory = !json.RootElement.TryGetProperty("error", out _);
                            if (HasInventory) Devices = IosBackend.Parse(line);
                            Status = !HasInventory ? "iPhone: revisa servicio/controlador Apple · Ayuda iPhone" :
                                Devices.Any(d => !d.Ready) ? "iPhone: abre su recuadro para vincular" : "iPhone: USB disponible";
                        }
                    }
                    finally { Kill(); _process = null; }
                }
                catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { break; }
                catch (Exception) { HasInventory = false; Status = "iPhone: revisa servicio/controlador Apple · Ayuda iPhone"; }
                await Task.Delay(10000, _lifetime.Token);
            }
        }
        catch (OperationCanceledException) { }
    }
    private void Kill()
    {
        try { if (_process != null && !_process.HasExited) _process.Kill(true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
    public async Task StopAsync() { _lifetime.Cancel(); Kill(); await _loop; }
}
