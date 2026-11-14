using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BAndroidVisor;

public static class IosBackend
{
    public static bool ValidUdid(string value) => Regex.IsMatch(value, @"\A(?:[0-9a-fA-F]{40}|[0-9a-fA-F]{8}-[0-9a-fA-F]{16})\z");
    public static ProcessStartInfo Command(Toolchain tools, string action, string? udid = null, bool readOnly = true)
    {
        if (action is not ("list" or "watch" or "view" or "pair")) throw new ArgumentException("Acción iOS no válida.");
        if (action is not ("list" or "watch") && (udid == null || !ValidUdid(udid))) throw new ArgumentException("UDID de iPhone no válido.");
        var info = tools.CreateStartInfo(Path.Combine(tools.DirectoryPath, "BAV-iOS.exe"), [action]);
        if (udid != null) info.ArgumentList.Add(udid);
        if (action == "view" && readOnly) info.ArgumentList.Add("--read-only");
        info.RedirectStandardInput = true;
        foreach (var key in info.Environment.Keys.Where(k => k.StartsWith("PYMOBILEDEVICE3", StringComparison.OrdinalIgnoreCase) || k.StartsWith("PYTHON", StringComparison.OrdinalIgnoreCase) || k.Equals("USBMUXD_SOCKET_ADDRESS", StringComparison.OrdinalIgnoreCase)).ToArray()) info.Environment.Remove(key);
        return info;
    }
    public static IReadOnlyList<AndroidDevice> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var devices = new List<AndroidDevice>();
        foreach (var item in document.RootElement.GetProperty("devices").EnumerateArray())
        {
            var id = item.GetProperty("udid").GetString() ?? "";
            if (!ValidUdid(id)) continue;
            var name = item.GetProperty("name").GetString() ?? "iPhone";
            var state = item.GetProperty("state").GetString() == "device" ? "device" : "unauthorized";
            devices.Add(new("ios:" + id, state, "iOS · " + name[..Math.Min(name.Length, 100)]));
        }
        return devices.DistinctBy(d => d.Serial).Take(32).ToArray();
    }
    public static async Task<IReadOnlyList<AndroidDevice>> Devices(Toolchain tools, CancellationToken token)
    {
        var result = await ProcessRunner.Run(Command(tools, "list"), TimeSpan.FromSeconds(60), token, killProcessTree: true);
        if (result.ExitCode != 0) throw new IOException("iPhone: comprueba Apple Mobile Device Service y el controlador USB de Apple.");
        return Parse(result.Output);
    }
}
