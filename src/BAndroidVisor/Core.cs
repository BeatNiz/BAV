using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Net;
using System.Net.Sockets;

namespace BAndroidVisor;

public sealed record AndroidDevice(string Serial, string State, string Model)
{
    public bool IsIos => Serial.StartsWith("ios:", StringComparison.Ordinal);
    public string Udid => IsIos ? Serial[4..] : Serial;
    public bool Ready => State == "device";
    public string Label => $"{Model} · {Serial} [{State}]";
    public override string ToString() => Label;
}

public static class DeviceParser
{
    public static IReadOnlyList<AndroidDevice> Parse(string output)
    {
        var devices = new Dictionary<string, AndroidDevice>(StringComparer.Ordinal);
        foreach (var line in output.Split('\n'))
        {
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 2 || fields[0].StartsWith("ios:", StringComparison.Ordinal) || fields[0] is "List" or "*" || !IsState(fields[1])) continue;
            var model = fields.Skip(2).FirstOrDefault(x => x.StartsWith("model:", StringComparison.Ordinal))?[6..].Replace('_', ' ') ?? "Android";
            devices[fields[0]] = new(fields[0], fields[1], model);
        }
        return devices.Values.OrderBy(x => x.Serial, StringComparer.Ordinal).ToArray();
    }
    private static bool IsState(string state) => state is "device" or "offline" or "unauthorized" or "recovery" or "sideload" or "bootloader" or "no";
}

public sealed record ViewOptions(bool ReadOnly, bool External, int MaxSize = 1600, int Fps = 30, bool ClipboardSync = true);

public sealed class Toolchain
{
    public string DirectoryPath { get; }
    public string Adb => Path.Combine(DirectoryPath, "adb.exe");
    public string Scrcpy => Path.Combine(DirectoryPath, "scrcpy.exe");
    public Toolchain(string directory) => DirectoryPath = Path.GetFullPath(directory);

    public void Verify()
    {
        var manifest = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(DirectoryPath, "integrity.json")))
            ?? throw new InvalidDataException("Falta el manifiesto de integridad.");
        foreach (var required in new[] { "adb.exe", "scrcpy.exe", "scrcpy-server", "AdbWinApi.dll", "AdbWinUsbApi.dll" })
            if (!manifest.ContainsKey(required)) throw new InvalidDataException($"Falta la dependencia: {required}");
        foreach (var file in Directory.EnumerateFiles(DirectoryPath))
            if (Path.GetFileName(file) != "integrity.json" && !manifest.ContainsKey(Path.GetFileName(file)))
                throw new InvalidDataException($"Archivo no reconocido en dependencias: {Path.GetFileName(file)}");
        foreach (var entry in manifest)
        {
            if (Path.GetFileName(entry.Key) != entry.Key || entry.Key is "." or "..") throw new InvalidDataException("Ruta de dependencia no válida.");
            using var stream = File.OpenRead(Path.Combine(DirectoryPath, entry.Key));
            if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(entry.Value, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Integridad incorrecta: {entry.Key}. Ejecuta Setup.ps1 y vuelve a compilar.");
        }
    }

    public ProcessStartInfo CreateStartInfo(string executable, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = DirectoryPath, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var arg in arguments) info.ArgumentList.Add(arg);
        // Always use the bundled binaries and the local ADB server, without inherited overrides.
        foreach (var variable in new[] { "ADB_SERVER_SOCKET", "ANDROID_ADB_SERVER_PORT", "ANDROID_ADB_SERVER_ADDRESS", "ANDROID_SERIAL", "SCRCPY_SERVER_PATH", "ADB", "SDL_VIDEODRIVER", "SDL_RENDER_DRIVER" })
            info.Environment.Remove(variable);
        info.Environment["ADB"] = Adb;
        info.Environment["SCRCPY_SERVER_PATH"] = Path.Combine(DirectoryPath, "scrcpy-server");
        info.Environment["ADB_SERVER_SOCKET"] = "tcp:localhost:5037";
        info.Environment["PATH"] = DirectoryPath + Path.PathSeparator + Environment.GetFolderPath(Environment.SpecialFolder.System);
        return info;
    }

    public ProcessStartInfo Mirror(string serial, string title, ViewOptions options, int port)
    {
        if (string.IsNullOrWhiteSpace(serial)) throw new ArgumentException("Selecciona un dispositivo ADB.");
        if (port is < 1024 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        var args = new List<string> {
            $"--serial={serial}", $"--window-title={title}", "--no-audio",
            "--shortcut-mod=lalt", "--force-adb-forward", $"--port={port}",
            "--video-codec=h264", $"--max-size={options.MaxSize}", $"--max-fps={options.Fps}",
            "--no-window-aspect-ratio-lock", "--window-width=480", "--window-height=800"
        };
        if (options.ReadOnly) args.Add("--no-control");
        if (options.ReadOnly || !options.ClipboardSync) args.Add("--no-clipboard-autosync");
        // Render the first frame away from the desktop. The host moves the window
        // into its panel only after video dimensions are known (safe to resize).
        if (!options.External) args.AddRange(["--window-x=-32000", "--window-y=-32000"]);
        return CreateStartInfo(Scrcpy, args);
    }

    public async Task<IReadOnlyList<AndroidDevice>> Devices(CancellationToken cancellationToken)
    {
        var result = await ProcessRunner.Run(CreateStartInfo(Adb, ["devices", "-l"]), TimeSpan.FromSeconds(8), cancellationToken);
        if (result.ExitCode != 0) throw new IOException("ADB: " + result.Error);
        return DeviceParser.Parse(result.Output);
    }
}

// Lease a distinct ephemeral loopback port per session. Retain the logical lease until exit.
// Release the socket immediately before scrcpy launches so ADB can bind it.
public sealed class PortLease : IDisposable
{
    private static readonly HashSet<int> InUse = [];
    private static readonly object Gate = new();
    private TcpListener? _listener;
    public int Port { get; }
    private bool _disposed;
    public PortLease()
    {
        lock (Gate)
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Server.ExclusiveAddressUse = true;
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                if (InUse.Add(port)) { Port = port; _listener = listener; return; }
                listener.Stop();
            }
        }
        throw new IOException("No se pudo reservar un puerto local para el visor.");
    }
    public void ReleaseSocket() { _listener?.Stop(); _listener = null; }
    public void Dispose()
    {
        lock (Gate)
        {
            if (_disposed) return;
            ReleaseSocket(); InUse.Remove(Port); _disposed = true;
        }
    }
}

public sealed record CommandResult(int ExitCode, string Output, string Error);
public static class ProcessRunner
{
    public static async Task<CommandResult> Run(ProcessStartInfo info, TimeSpan timeout, CancellationToken cancellationToken, bool killProcessTree = false)
    {
        using var process = new Process { StartInfo = info };
        process.Start();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try { await process.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException)
        {
            // Never kill the shared ADB server or another application's process tree.
            try { if (!process.HasExited) process.Kill(killProcessTree); } catch (InvalidOperationException) { }
            if (cancellationToken.IsCancellationRequested) throw;
            throw new TimeoutException("ADB no respondió en el tiempo previsto.");
        }
        return new(process.ExitCode, await output, await error);
    }
}
