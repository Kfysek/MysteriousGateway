using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Xml.Linq;

namespace MysteriousGateway;

internal sealed record RazorPackage(string Version)
{
    internal const string Baseline="1.0.0.17";
    internal const string KnownHash="48EEB208B6A2E30364F981E7B5B8DBE863DD281755DC803A15314A9B83E8DC1C";
    internal const string Manifest="https://raw.githubusercontent.com/UltimaTools/razorenhanced.github.io/main/RazorEnhancedAutoUpdater.xml";
    internal string Name=>$"RazorEnhanced-{Version}.zip";
    internal string Url=>$"https://github.com/UltimaTools/RazorEnhanced/releases/download/v{Version}/{Name}";

    internal static RazorPackage Parse(XElement xml)
    {
        if(!System.Version.TryParse(xml.Element("version")?.Value.Trim(),out var v)
            || v<System.Version.Parse(Baseline))throw new InvalidDataException("Nieobsługiwana wersja RE.");
        var package=new RazorPackage(v.ToString());
        if(xml.Element("url")?.Value.Trim()!=package.Url)throw new InvalidDataException("Nieznany adres paczki RE.");
        return package;
    }

    internal async Task<string> HashAsync(HttpClient http,CancellationToken cancel)
    {
        if(Version==Baseline)return KnownHash;
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(12));
        string api=$"https://api.github.com/repos/UltimaTools/RazorEnhanced/releases/tags/v{Version}";
        using var response=await http.GetAsync(api,limit.Token);
        response.EnsureSuccessStatusCode();
        if(response.RequestMessage?.RequestUri?.AbsoluteUri!=api)throw new InvalidDataException("Przekierowanie API RE.");
        using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(limit.Token));
        var release=json.RootElement;
        if(release.GetProperty("tag_name").GetString()=="v"+Version)
            foreach(var asset in release.GetProperty("assets").EnumerateArray())
                if(asset.GetProperty("browser_download_url").GetString()==Url &&
                   asset.TryGetProperty("digest",out var field) && field.GetString() is {Length:71} hash &&
                   hash.StartsWith("sha256:",StringComparison.Ordinal) && hash[7..].All(Uri.IsHexDigit))
                    return hash[7..].ToUpperInvariant();
        throw new InvalidDataException("Brak potwierdzonej sumy SHA-256 dla "+Name);
    }

    internal static async Task<RazorPackage> Resolve(HttpClient http,bool offline,CancellationToken cancel)
    {
        if(offline)return new(Baseline);
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        return Parse(XElement.Parse(await http.GetStringAsync(Manifest,limit.Token)));
    }
}
