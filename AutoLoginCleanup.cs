using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MysteriousGateway;

internal static class AutoLoginCleanup
{
    // Keep an independent process handle even if supervision is cancelled.
    // A foreground thread survives normal WPF shutdown without keeping the UI alive.
    internal static Thread Watch(Process game, string directory, Action<string> log, string? slotPath=null)
    {
        Process? client = null;
        try
        {
            client = Process.GetProcessById(game.Id);
            _ = client.Handle;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            client?.Dispose();
            if (!game.HasExited) throw;
            client = null;
        }
        var worker = new Thread(() =>
        {
            try
            {
                using (client) client?.WaitForExit();
                var path = slotPath ?? Path.Combine(directory, "settings.json");
                for (int attempt = 0; ; attempt++)
                {
                    try { log(Disable(path)); break; }
                    catch (IOException) when (attempt < 10) { Thread.Sleep(150); }
                }
            }
            catch (Exception ex) { log("Auto Login: blad " + ex.GetType().Name); }
        }) { Name = "CUO Auto Login cleanup", IsBackground = false };
        worker.Start();
        return worker;
    }

    internal static string Disable(string path)
    {
        if (!File.Exists(path)) return "Auto Login: brak settings.json";
        var options = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
        var settings = JsonNode.Parse(File.ReadAllText(path), documentOptions: options)?.AsObject()
            ?? throw new JsonException();
        bool found = false, changed = false;
        foreach (var key in settings.Select(pair => pair.Key).ToArray())
        {
            if (!key.Equals("auto_login", StringComparison.OrdinalIgnoreCase) &&
                !key.Equals("autologin", StringComparison.OrdinalIgnoreCase)) continue;
            found = true;
            if (settings[key]?.GetValue<bool>() != true) continue;
            settings[key] = false;
            changed = true;
        }
        if (!changed) return found ? "Auto Login: OFF" : "Auto Login: brak klucza";
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Replace(temp, path, null);
        }
        finally { File.Delete(temp); }
        return "Auto Login: ON -> OFF";
    }
}
