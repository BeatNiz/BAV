using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Net;
using System.Net.Sockets;

namespace BAndroidVisor;

public sealed record AndroidDevice(string Serial, string State, string Model, int DisplayId = 0)
{
    public bool IsIos => Serial.StartsWith("ios:", StringComparison.Ordinal);
    public string Udid => IsIos ? Serial[4..] : Serial;
    public bool Ready => State == "device";
    public string Key => DisplayId == 0 || IsIos ? Serial : $"android-display:{DisplayId}:{Serial}";
    public string Caption => IsIos ? Model : $"{Model} · Pantalla {DisplayId}";
    public string Label => $"{Caption} · {Serial} [{State}]";
    public override string ToString() => Label;
}

// A failed enumeration is unknown. Only a valid inventory can confirm removal.
public sealed record DeviceInventory(IReadOnlyList<AndroidDevice>? Android, IReadOnlyList<AndroidDevice>? Apple)
{
    public bool? Present(AndroidDevice device) =>
        (device.IsIos ? Apple : Android)?.Any(d => d.Serial == device.Serial);
}

public static class DeviceParser
{
    public static IReadOnlyList<AndroidDevice> Parse(string output)
    {
        var devices = new Dictionary<string, AndroidDevice>(StringComparer.Ordinal);
        foreach (var line in output.Split('\n'))
        {
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 2 || fields[0].StartsWith("ios:", StringComparison.Ordinal) || fields[0].StartsWith("android-display:", StringComparison.Ordinal) || fields[0] is "List" or "*" || !IsState(fields[1])) continue;
            var model = fields.Skip(2).FirstOrDefault(x => x.StartsWith("model:", StringComparison.Ordinal))?[6..].Replace('_', ' ') ?? "Android";
            devices[fields[0]] = new(fields[0], fields[1], model);
        }
        return devices.Values.OrderBy(x => x.Serial, StringComparer.Ordinal).ToArray();
    }
    private static bool IsState(string state) => state is "device" or "offline" or "unauthorized" or "recovery" or "sideload" or "bootloader" or "no";
}

public sealed record ViewOptions(bool ReadOnly, bool External, int MaxSize = 1600, int Fps = 30, bool ClipboardSync = true, int DisplayId = 0);

public static class AndroidDisplays
{
    // Parse logical displays, not physical port numbers (RG DS port 1 is logical ID 2).
    public static IReadOnlyList<int> Parse(string output) => System.Text.RegularExpressions.Regex.Matches(output,
        @"m(?:Base|Override)DisplayInfo=DisplayInfo\{[^\r\n]*?\bdisplayId\s+(\d+)\b")
        .Select(m => int.TryParse(m.Groups[1].Value, out var id) ? id : -1)
        .Where(id => id >= 0).Distinct().Order().Take(16).ToArray();
}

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
        if (options.DisplayId < 0) throw new ArgumentOutOfRangeException(nameof(options.DisplayId));
        var args = new List<string> {
            $"--serial={serial}", $"--window-title={title}", "--no-audio",
            "--shortcut-mod=lalt", "--force-adb-forward", $"--port={port}",
            "--video-codec=h264", $"--max-size={options.MaxSize}", $"--max-fps={options.Fps}",
            "--no-window-aspect-ratio-lock", "--window-width=480", "--window-height=800"
        };
        args.Add($"--display-id={options.DisplayId}");
        if (options.ReadOnly) args.Add("--no-control");
        if (options.ReadOnly || !options.ClipboardSync) args.Add("--no-clipboard-autosync");
        // Render the first frame away from the desktop. The host moves the window
        // into its panel only after video dimensions are known (safe to resize).
        if (!options.External) args.AddRange(["--window-x=-32000", "--window-y=-32000"]);
        return CreateStartInfo(Scrcpy, args);
    }

    public ProcessStartInfo Navigation(AndroidDevice device, string key, bool legacy = false)
    {
        if (device.IsIos || device.DisplayId < 0 || key is not ("3" or "4" or "187" or "224")) throw new ArgumentException("Control Android no válido.");
        if (legacy && device.DisplayId != 0) throw new NotSupportedException("Android anterior a 10 no permite controlar pantallas secundarias.");
        var args = new List<string> { "-s", device.Serial, "shell", "input" };
        if (!legacy) args.AddRange(["-d", device.DisplayId.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        args.AddRange(["keyevent", key]);
        return CreateStartInfo(Adb, args);
    }

    public async Task<IReadOnlyList<AndroidDevice>> Displays(AndroidDevice device, CancellationToken token)
    {
        if (!device.Ready || device.IsIos) return [device];
        var result = await ProcessRunner.Run(CreateStartInfo(Adb, ["-s", device.Serial, "shell", "dumpsys", "display"]), TimeSpan.FromSeconds(5), token);
        if (result.ExitCode != 0) throw new IOException("No se pudieron consultar las pantallas Android.");
        var ids = AndroidDisplays.Parse(result.Output);
        return ids.Count == 0 ? [device] : ids.Select(id => device with { DisplayId = id }).ToArray();
    }

    public async Task<IReadOnlyList<AndroidDevice>> Devices(CancellationToken cancellationToken)
    {
        var result = await ProcessRunner.Run(CreateStartInfo(Adb, ["devices", "-l"]), TimeSpan.FromSeconds(8), cancellationToken);
        if (result.ExitCode != 0) throw new IOException("ADB: " + result.Error);
        if (!result.Output.Contains("List of devices attached", StringComparison.Ordinal))
            throw new IOException("Respuesta incompleta de ADB.");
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
