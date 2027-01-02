using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

namespace MysteriousGateway;

internal static class BuildInfo
{
    internal static readonly string Number=typeof(BuildInfo).Assembly.GetName().Version!.ToString(3);
    internal static string Label=>Number+" Beta";
}

internal static class GatewayLog
{
    static readonly object Sync=new();
    static readonly string Profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string FileName {get;private set;}="";
    public static string Hint=>FileName.Length>0?FileName:"Nie udało się utworzyć dziennika.";
    internal static string Clean(string value){
        if(!string.IsNullOrEmpty(Profile))value=value.Replace(Profile,"%USERPROFILE%",StringComparison.OrdinalIgnoreCase);
        value=Regex.Replace(value,@"(?i)https?://[^\s]+",m=>{
            if(!Uri.TryCreate(m.Value,UriKind.Absolute,out var u))return "[URL]";
            return u.Scheme+"://"+u.Host+u.AbsolutePath;
        });
        return value.Replace("\r","").Replace("\n"," | ");
    }
    public static void Start(){
        foreach(var dir in new[]{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Path.GetTempPath()}){
            try{
                var root=Path.Combine(dir,"MysteriousGateway","Logs");
                Directory.CreateDirectory(root);
                var path=Path.Combine(root,$"Gateway-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Environment.ProcessId}.log");
                using(File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read)){}
                FileName=path;try{Safety.Prune(root);}catch(Exception e){Error("Logi",e);}break;
            }catch(Exception){}
        }
        Write($"START MG {BuildInfo.Label} • {Environment.OSVersion} • .NET {Environment.Version} • x64={Environment.Is64BitProcess}");
    }
    public static void Write(string message){
        try{
            lock(Sync){
                if(FileName.Length>0)File.AppendAllText(FileName,$"{DateTimeOffset.Now:O} {Clean(message)}{Environment.NewLine}",Encoding.UTF8);
            }
        }catch(Exception){}
    }
    public static void Error(string area,Exception ex)=>Write($"ERROR {area} {ex.GetType().Name} 0x{ex.HResult:X8} {ex.Message} {ex.StackTrace}");
}

internal sealed class HttpLog(HttpMessageHandler inner):DelegatingHandler(
    inner is HttpClientHandler standard ? new MwIPv4(standard,standard.AutomaticDecompression,GatewayLog.Write) : inner
)
{
    static long seq;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
        long id=Interlocked.Increment(ref seq);
        var uri=req.RequestUri!;
        req.Options.Set(MwIPv4.RequestId,id);
        var endpoint=uri.GetLeftPart(UriPartial.Path)+(uri.Query.StartsWith("?exec=show_download",StringComparison.Ordinal)?" [MW Download]":"");
        var watch=Stopwatch.StartNew();
        GatewayLog.Write($"HTTP #{id} {req.Method} {endpoint}");
        try{
            var response=await base.SendAsync(req,cancel).ConfigureAwait(false);
            GatewayLog.Write($"HTTP #{id} {(int)response.StatusCode} {endpoint} host={response.RequestMessage?.RequestUri?.Host} bytes={response.Content.Headers.ContentLength} age={response.Headers.Age} {watch.ElapsedMilliseconds}ms");
            return response;
        }catch(Exception ex){GatewayLog.Error($"HTTP #{id}",ex);throw;}
    }
}

internal static class Feed
{
    internal const string Base="https://raw.githubusercontent.com/ClassicUO/deploy/main/";
    internal const string Diff=Base+"client/diff/";
    public static async Task<HttpResponseMessage> Get(HttpClient http,string name,string url,CancellationToken cancel){
        using var request=new HttpRequestMessage(HttpMethod.Get,url);
        if(request.RequestUri!.Host=="mw-shard.pl")request.Headers.Referrer=new Uri("https://mw-shard.pl/index.php?exec=show_download");
        var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel);
        if(response.IsSuccessStatusCode)return response;
        var code=response.StatusCode;
        response.Dispose();
        throw new HttpRequestException($"HTTP {(int)code} • {name}\n{GatewayLog.Clean(url)}",null,code);
    }
}
