using BAndroidVisor;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

var count = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL: " + name);
    count++;
    Console.WriteLine("PASS: " + name);
}
var devices = DeviceParser.Parse("""
* daemon started successfully *
List of devices attached
USB001 device product:test model:Pixel_8 device:husky transport_id:1
192.168.1.10:5555 device model:Galaxy_S23 transport_id:2
locked unauthorized transport_id:3
lost offline transport_id:4
emulator-5554 device product:sdk model:Android_SDK

""");
Check(devices.Count == 5, "USB, TCP, emulator, unauthorized and offline parsed");
Check(devices.Count(x => x.Ready) == 3, "Only authorized devices are ready");
Check(devices.Single(x => x.Serial == "USB001").Model == "Pixel 8", "Model formatting");
Check(DeviceParser.Parse("List of devices attached\n").Count == 0, "Empty list");
Check(DeviceParser.Parse("a device\na offline").Single().State == "offline", "Duplicate serial coalesced");
Check(DeviceParser.Parse("adb: error: cannot connect\nmalformed").Count == 0, "Diagnostic lines ignored");

var tools = new Toolchain(Path.Combine(Path.GetTempPath(), "visor-tools"));
var serial = "serial with spaces & calc.exe";
var start = tools.Mirror(serial, "test title", new(true, false), 50000);
Check(!start.UseShellExecute && start.ArgumentList.Contains("--serial=" + serial), "Untrusted serial stays one argument; no shell");
Check(start.ArgumentList.Contains("--no-control"), "Read-only disables scrcpy controls");
Check(start.ArgumentList.Contains("--no-audio") && start.ArgumentList.Contains("--no-clipboard-autosync"), "Read-only disables clipboard sync");
Check(!tools.Mirror("a", "b", new(false, true), 50001).ArgumentList.Contains("--no-control"), "Interactive session enabled");
Check(start.ArgumentList.Contains("--port=50000") && start.ArgumentList.Contains("--force-adb-forward"), "Explicit per-device tunnel");
Check(!tools.Mirror("a", "b", new(false, false), 50001).ArgumentList.Contains("--no-clipboard-autosync"), "Ctrl+V sync enabled in interactive sessions");
Check(tools.Mirror("a", "b", new(false, false, ClipboardSync: false), 50001).ArgumentList.Contains("--no-clipboard-autosync"), "Clipboard opt-out honored");
using (var first = new PortLease())
using (var second = new PortLease())
{
    Check(first.Port != second.Port, "Simultaneous devices receive different ports");
    first.ReleaseSocket();
    using var third = new PortLease();
    Check(third.Port != first.Port && third.Port != second.Port, "Logical lease persists through launch");
}
Check(start.Environment["ADB_SERVER_SOCKET"] == "tcp:localhost:5037", "Explicit local ADB endpoint");
Check(start.Environment["ADB"] == tools.Adb, "Explicit bundled ADB");

var directory = Path.Combine(Path.GetTempPath(), "BAndroidVisor-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
try
{
    var manifest = new Dictionary<string, string>();
    foreach (var name in new[] { "adb.exe", "scrcpy.exe", "scrcpy-server", "AdbWinApi.dll", "AdbWinUsbApi.dll" })
    {
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, "test fixture " + name);
        manifest[name] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    }
    File.WriteAllText(Path.Combine(directory, "integrity.json"), JsonSerializer.Serialize(manifest));
    var fixture = new Toolchain(directory);
    fixture.Verify(); Check(true, "Valid integrity manifest accepted");
    var extra = Path.Combine(directory, "unexpected.dll");
    File.WriteAllText(extra, "unexpected");
    var extraRejected = false;
    try { fixture.Verify(); } catch (InvalidDataException) { extraRejected = true; }
    Check(extraRejected, "Unexpected dependency rejected");
    File.Delete(extra);
    File.AppendAllText(Path.Combine(directory, "adb.exe"), "tampered");
    var rejected = false;
    try { fixture.Verify(); } catch (InvalidDataException) { rejected = true; }
    Check(rejected, "Modified executable rejected");
    manifest.Clear(); manifest["../outside"] = "bad";
    File.WriteAllText(Path.Combine(directory, "integrity.json"), JsonSerializer.Serialize(manifest));
    rejected = false;
    try { fixture.Verify(); } catch (InvalidDataException) { rejected = true; }
    Check(rejected, "Incomplete manifest rejected");
}
finally { Directory.Delete(directory, true); }

var shell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
var process = new ProcessStartInfo(shell) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-Command", "Start-Sleep -Seconds 30" }) process.ArgumentList.Add(arg);
var clock = Stopwatch.StartNew();
var timedOut = false;
try { await ProcessRunner.Run(process, TimeSpan.FromMilliseconds(200), CancellationToken.None); } catch (TimeoutException) { timedOut = true; }
Check(timedOut && clock.Elapsed < TimeSpan.FromSeconds(5), "Hung command times out");
using var cancelled = new CancellationTokenSource();
cancelled.Cancel();
var canceled = false;
try { await ProcessRunner.Run(process, TimeSpan.FromSeconds(30), cancelled.Token); } catch (OperationCanceledException) { canceled = true; }
Check(canceled, "Cancellation preserved");
MosaicSplitChecks.Run(Check);
var layoutPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
try
{
    string[][] a = [["Lenovo"]], b = [["Samsung"]];
    var layout = new DeviceLayoutStore(layoutPath);
    layout.Resize(a, b, true, .7);
    layout.Resize(a, b, false, .4);
    layout.Save();
    layout = new DeviceLayoutStore(layoutPath);
    Check(Math.Abs(layout.Ratio(a,b,true)-.7)<.00001, "Device widths survive restart");
    Check(Math.Abs(layout.Ratio(b,a,true)-.3)<.00001, "Widths follow serial, not tab order");
    Check(Math.Abs(layout.Ratio(a,b,false)-.4)<.00001, "Device heights saved independently");
    string[][] c = [["Third"]];
    layout.Resize(a,c,true,.6);
    Check(Math.Abs(layout.Ratio(a,b,false)-.4)<.00001, "Changing neighbors preserves height");
    File.WriteAllText(layoutPath, "{broken");
    Check(new DeviceLayoutStore(layoutPath).Ratio(a,b,true)==.5, "Corrupt preferences safely use defaults");
}
finally { File.Delete(layoutPath); }
var sessionPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
try
{
    var store = new SessionStore(sessionPath);
    Check(store.Load().Devices.Length == 0, "Missing session starts empty");
    var saved = new SavedSession { Mode = 2, Theme = 1, Quality = 2, ActiveSerial = "B", ClipboardSync = false,
        Devices = [new("A", "Tablet", new(true, false, 1024, 20, false)), new("B", "Phone", new(false, true, 2400, 60))] };
    store.Save(saved);
    var restored = store.Load();
    Check(restored.Mode == 2 && restored.Theme == 1 && restored.Quality == 2 && restored.ActiveSerial == "B", "View, theme, quality and active tab restored");
    Check(restored.Devices.Select(d => d.Serial).SequenceEqual(new[] { "A", "B" }), "Session preserves device order");
    Check(restored.Devices[0].Options.ReadOnly && !restored.Devices[0].Options.ClipboardSync && restored.Devices[1].Options.External, "Per-device safety and external options restored");
    store.Save(saved with { Devices = [] });
    Check(store.Load().Devices.Length == 0, "Closing all panels persists empty session");
    File.WriteAllText(sessionPath, "{broken");
    Check(store.Load().Devices.Length == 0, "Corrupt session recovers safely");
    var bounded = SessionStore.Sanitize(saved with { Mode = 99, Width = -1, Devices = [saved.Devices[0], saved.Devices[0], new("", "", new(false,false))] });
    Check(bounded.Mode == 2 && bounded.Width == 820 && bounded.Devices.Length == 1, "Session rejects duplicates and invalid bounds");
    File.WriteAllText(sessionPath, "{\"Devices\":null}");
    Check(store.Load().Devices.Length == 0, "Null saved device list handled");
}
finally { File.Delete(sessionPath); }
Check(DeviceStatus.Availability(null).Contains("Desconectado"), "Missing device waits for reconnection");
Check(DeviceStatus.Availability("unauthorized").Contains("Sin autorización"), "Authorization distinguished from offline");
Check(DeviceStatus.Availability("offline").Contains("sin respuesta"), "Offline status explained");
Check(DeviceStatus.Screen("mWakefulness=Asleep", "showing=true secure=true").Contains("apagada"), "Sleeping display takes precedence over lock");
Check(DeviceStatus.Screen("mWakefulness=Awake", "mIsShowing=true secure=true").Contains("protegido"), "Secure lock identified");
Check(DeviceStatus.Screen("mWakefulness=Awake", "showing=false secure=true").Contains("encendida"), "Configured PIN does not imply active lock");
Check(DeviceStatus.Screen("unknown", "unknown").Contains("no disponible"), "Unknown screen status not guessed");
Check(Enumerable.Range(1, 20).Select(DeviceStatus.RetrySeconds).Take(4).SequenceEqual(new[] {3,6,12,24}) && DeviceStatus.RetrySeconds(20)==30, "Retries back off and are capped");
Check(tools.Mirror("a", "b", new(false, false, ClipboardSync: false), 50001).ArgumentList.Contains("--shortcut-mod=lalt"), "Explicit paste shortcut independent of auto sync");
var udid = "00008110-0000000000000001";
Check(IosBackend.ValidUdid(udid) && IosBackend.ValidUdid(new string('a',40)), "Modern and legacy Apple identifiers accepted");
Check(!IosBackend.ValidUdid("--help") && !IosBackend.ValidUdid("../bad") && !IosBackend.ValidUdid(udid + "\n"), "Apple identifiers reject options, paths and trailing newline");
var iosDevices = IosBackend.Parse("{\"devices\":[{\"udid\":\""+udid+"\",\"name\":\"iPhone\",\"state\":\"device\"},{\"udid\":\"bad\",\"name\":\"Bad\",\"state\":\"device\"}]}");
Check(iosDevices.Count == 1 && iosDevices[0].IsIos && iosDevices[0].Ready && iosDevices[0].Udid == udid, "Apple devices use distinct persisted identity");
Check(!new AndroidDevice(udid,"device","Android").IsIos, "Android serial cannot collide with Apple identity");
var iosCommand = IosBackend.Command(tools, "view", udid);
Check(!iosCommand.UseShellExecute && iosCommand.CreateNoWindow && iosCommand.ArgumentList.SequenceEqual(new[] { "view", udid, "--read-only" }), "iPhone subprocess uses explicit target and read-only mode without shell");
bool badIosCommand = false;
try { IosBackend.Command(tools, "unsupported", udid); } catch (ArgumentException) { badIosCommand = true; }
Check(badIosCommand, "iPhone bridge rejects unsupported commands");
var mixed = SessionStore.Sanitize(new SavedSession { Devices = [new("android", "Android", new(false,false)), new("ios:"+udid,"iPhone",new(true,false))] });
Check(mixed.Devices.Length == 2 && mixed.Devices[1].Serial == "ios:"+udid && mixed.Devices[1].Options.ReadOnly, "Mixed session preserves iPhone identity and read-only options");
Check(DeviceParser.Parse("ios:" + udid + " device model:Android").Count == 0, "ADB cannot impersonate a reserved iOS identity");
Check(!iosCommand.Environment.ContainsKey("USBMUXD_SOCKET_ADDRESS"), "Apple backend ignores remote usbmux environment overrides");
SessionLifecycleChecks.Run(Check);
var fit = IosScreen.Fit(new(1000, 500), new(400, 800));
Check(fit == new Rectangle(375, 0, 250, 500), "iPhone letterbox preserves aspect and centers touch area");
Check(!fit.Contains(new Point(300, 100)), "Letterbox does not target the iPhone");
Check(IosScreen.Map(fit.Location, fit, 0) == Point.Empty, "Portrait touch origin maps correctly");
Check(IosScreen.Map(fit.Location, fit, 90) == new Point(0, 65535), "Landscape touch inverses clockwise rotation");
Check(IosScreen.Map(fit.Location, fit, 270) == new Point(65535, 0), "Opposite landscape touch mapping");
Check(IosScreen.Map(new Point(5000, 5000), fit, 0) == new Point(65535, 65535), "Captured drag clamps outside screen");
Check(IosScreen.Hid(Keys.A) == 4 && IosScreen.Hid(Keys.Z) == 29 && IosScreen.Hid(Keys.Enter) == 40 && IosScreen.Hid(Keys.Left) == 80, "Physical keyboard maps to USB HID");
Check(!IosBackend.Command(tools, "view", udid, false).ArgumentList.Contains("--read-only"), "Interactive iPhone explicitly opts into control");
var screenIds = AndroidDisplays.Parse("mBaseDisplayInfo=DisplayInfo{\"Built-in\", displayId 0, real 640 x 480}\nmOverrideDisplayInfo=DisplayInfo{\"Built-in\", displayId 0}\nmBaseDisplayInfo=DisplayInfo{\"HDMI\", displayId 2, real 640 x 480}\nmDisplayId=9");
Check(screenIds.SequenceEqual(new[] { 0, 2 }), "Logical displays deduplicate and preserve nonconsecutive IDs");
Check(AndroidDisplays.Parse("DisplayDeviceInfo{uniqueId=local:1} displayId -1").Count == 0, "Physical ports and invalid IDs do not become logical displays");
var dual0 = new AndroidDevice("dual-device", "device", "Dual", 0);
var dual2 = dual0 with { DisplayId = 2 };
Check(dual0.Key == dual0.Serial && dual2.Key != dual0.Key && dual2.Serial == dual0.Serial, "Per-screen identity preserves legacy main display and shared ADB serial");
Check(tools.Mirror(dual2.Serial, "screen", new(false, false, DisplayId: 2), 50002).ArgumentList.Contains("--display-id=2"), "Mirror explicitly targets secondary display");
Check(tools.Navigation(dual2, "4").ArgumentList.SequenceEqual(new[] { "-s", "dual-device", "shell", "input", "-d", "2", "keyevent", "4" }), "Navigation targets the selected display and physical device");
Check(tools.Navigation(dual0, "3").ArgumentList.Contains("0"), "Main display navigation does not follow secondary focus");
Check(!tools.Navigation(dual0, "3", true).ArgumentList.Contains("-d"), "Legacy single-display navigation remains compatible");
bool unsafeLegacy = false;
try { tools.Navigation(dual2, "4", true); } catch (NotSupportedException) { unsafeLegacy = true; }
Check(unsafeLegacy, "Legacy secondary navigation never falls back to another screen");
var dualSaved = SessionStore.Sanitize(new SavedSession { ActiveSerial = dual2.Key, Devices = [new(dual0.Serial, "Dual", new(false,false)), new(dual2.Serial,"Dual",new(false,false,DisplayId:2)), new(dual2.Serial,"Dual",new(false,false,DisplayId:2)), new("bad","Bad",new(false,false,DisplayId:-1))] });
Check(dualSaved.Devices.Length == 2 && dualSaved.ActiveSerial == dual2.Key, "Restored session keeps two displays and rejects exact duplicates or invalid display IDs");
var dualRestored = SessionStore.Sanitize(JsonSerializer.Deserialize<SavedSession>(JsonSerializer.Serialize(dualSaved))!);
Check(dualRestored.Devices[1].Options.DisplayId == 2, "Display identity survives JSON session roundtrip");
var oldOptions = JsonSerializer.Deserialize<ViewOptions>("{\"ReadOnly\":false,\"External\":false}");
Check(oldOptions!.DisplayId == 0, "Old sessions default to physical display zero");
var dualLayoutPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
try {
    var dl = new DeviceLayoutStore(dualLayoutPath);
    dl.Resize([[dual0.Key]], [[dual2.Key]], false, .7); dl.Save();
    Check(Math.Abs(new DeviceLayoutStore(dualLayoutPath).Ratio([[dual2.Key]], [[dual0.Key]], false)-.3)<.00001, "Screen sizes persist independently even within one device");
} finally { File.Delete(dualLayoutPath); }
var appleView = new AndroidDevice("ios:12345678-1234567890123456", "device", "iPhone");
var otherView = new AndroidDevice("other", "device", "Other");
var openViews = new[] { dual0, dual2, appleView, otherView };
var unplugged = new DeviceInventory([otherView], [appleView]);
Check(openViews.Where(d => unplugged.Present(d) == false).SequenceEqual(new[] { dual0, dual2 }), "Unplugging closes every panel of only the missing device");
Check(new DeviceInventory([dual0], []).Present(dual2) == true, "Temporary secondary video loss preserves its panel");
Check(new DeviceInventory([dual0 with { State = "offline" }], []).Present(dual2) == true, "Offline but still enumerated allows recovery");
Check(new DeviceInventory(null, []).Present(dual0) == null && new DeviceInventory(null, []).Present(appleView) == false, "ADB failure does not mask confirmed Apple removal");
Check(new DeviceInventory([], null).Present(appleView) == null && new DeviceInventory([], null).Present(dual0) == false, "Apple startup or failure is not a disconnect");
Check(new DeviceInventory([dual0], [appleView]).Present(dual2) == true, "Reconnected device can restore its second panel");
var tvBox = DeviceParser.Parse("192.0.2.10:5555 device model:TV_Box\n192.0.2.11:5555 offline model:Fire_TV").First(d => d.Ready);
foreach (var key in new[] { "19", "20", "21", "22", "23" })
    Check(tools.Navigation(tvBox, key).ArgumentList.SequenceEqual(new[] { "-s", "192.0.2.10:5555", "shell", "input", "-d", "0", "keyevent", key }), "TV key targets the correct ADB endpoint " + key);
Check(!tools.Mirror(tvBox.Serial, "TV", new(false, true), 50001).ArgumentList.Any(a => a.StartsWith("--window-width") || a.StartsWith("--window-height") || a.StartsWith("--capture-orientation")), "Independent viewer allows native landscape and portrait sizing");
Console.WriteLine($"All {count} checks passed.");
