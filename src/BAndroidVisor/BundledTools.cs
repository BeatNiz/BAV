using System.IO.Compression;
using System.Security.Cryptography;

namespace BAndroidVisor;

internal static class BundledTools
{
    public static Toolchain Prepare()
    {
        using var payload = typeof(BundledTools).Assembly.GetManifestResourceStream("BAV.tools.zip")
            ?? throw new InvalidDataException("El EXE no contiene el motor ADB.");
        var fingerprint = Convert.ToHexString(SHA256.HashData(payload));
        payload.Position = 0;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BAV", "runtime");
        Directory.CreateDirectory(root);
        RejectLink(root);
        var destination = Path.Combine(root, fingerprint);
        using var mutex = new Mutex(false, "Local\\BAV-runtime-" + fingerprint);
        var acquired = false;
        try
        {
            try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(90)); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) throw new TimeoutException("Otra instancia está preparando el motor. Vuelve a abrir BAV.");
            using var archive = new ZipArchive(payload, ZipArchiveMode.Read);
            var manifestEntry = archive.GetEntry("integrity.json") ?? throw new InvalidDataException("Falta la integridad del motor.");
            string trustedManifest;
            using (var reader = new StreamReader(manifestEntry.Open())) trustedManifest = reader.ReadToEnd();
            if (!Directory.Exists(destination))
            {
                var stage = Path.Combine(root, fingerprint + "-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(stage);
                foreach (var entry in archive.Entries)
                {
                    if (entry.Name != entry.FullName || entry.Name is "." or "..") throw new InvalidDataException("Ruta inválida dentro del motor.");
                    using var input = entry.Open();
                    using var output = new FileStream(Path.Combine(stage, entry.Name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    input.CopyTo(output);
                }
                new Toolchain(stage).Verify();
                Directory.Move(stage, destination);
            }
            RejectLink(destination);
            foreach (var file in Directory.EnumerateFiles(destination)) RejectLink(file);
            if (File.ReadAllText(Path.Combine(destination, "integrity.json")) != trustedManifest)
                throw new InvalidDataException("Se modificó el manifiesto de la caché de BAV.");
            var tools = new Toolchain(destination);
            tools.Verify();
            return tools;
        }
        finally { if (acquired) mutex.ReleaseMutex(); }
    }
    private static void RejectLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("La caché de BAV no admite enlaces: " + path);
    }
}
