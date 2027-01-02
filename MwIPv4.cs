using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace MysteriousGateway;

// Keep the standard handler (including proxy and TLS policy) for other sites.
internal sealed class MwIPv4 : DelegatingHandler
{
    readonly HttpMessageInvoker mw;
    internal static readonly HttpRequestOptionsKey<long> RequestId=new("MG.RequestId");
    internal static bool IsMW(string host)=>host.Equals("mw-shard.pl",StringComparison.OrdinalIgnoreCase)
        ||host.Equals("www.mw-shard.pl",StringComparison.OrdinalIgnoreCase);

    internal MwIPv4(HttpMessageHandler standard,DecompressionMethods decompression,Action<string> log)
        :base(standard)
    {
        mw=new HttpMessageInvoker(new SocketsHttpHandler{
            AutomaticDecompression=decompression,
            ConnectCallback=(ctx,ct)=>{
                ctx.InitialRequestMessage.Options.TryGetValue(RequestId,out long id);
                return Connect(ctx.DnsEndPoint,id,log,ct);
            }
        });
    }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        =>IsMW(req.RequestUri!.IdnHost)?mw.SendAsync(req,ct):base.SendAsync(req,ct);
    protected override void Dispose(bool disposing){
        if(disposing)mw.Dispose();
        base.Dispose(disposing);
    }

    internal static async ValueTask<Stream> Connect(DnsEndPoint endpoint,long id,Action<string> log,CancellationToken ct,
        Func<string,AddressFamily,CancellationToken,Task<IPAddress[]>>? resolve=null)
    {
        // A proxy or a redirect to another host must retain normal address selection.
        if(!IsMW(endpoint.Host)){
            log($"HTTP #{id} MW proxy/redirect: system address selection");
            var normal=new Socket(SocketType.Stream,ProtocolType.Tcp){NoDelay=true};
            try{
                await normal.ConnectAsync(endpoint,ct).ConfigureAwait(false);
                return new NetworkStream(normal,true);
            }catch{normal.Dispose();throw;}
        }
        var sw=Stopwatch.StartNew();
        var addresses=await (resolve??Dns.GetHostAddressesAsync)(endpoint.Host,AddressFamily.InterNetwork,ct).ConfigureAwait(false);
        log($"HTTP #{id} MW IPv4 DNS {endpoint.Host} {sw.ElapsedMilliseconds}ms");
        SocketException? last=null;
        foreach(var ip in addresses.Where(a=>a.AddressFamily==AddressFamily.InterNetwork).Distinct()){
            ct.ThrowIfCancellationRequested();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var remote=new IPEndPoint(ip,endpoint.Port);
            var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp){NoDelay=true};
            sw.Restart();
            log($"HTTP #{id} MW IPv4 TCP start {remote}");
            try{
                await socket.ConnectAsync(remote,timeout.Token).ConfigureAwait(false);
                log($"HTTP #{id} MW IPv4 TCP OK {socket.RemoteEndPoint} {sw.ElapsedMilliseconds}ms");
                return new NetworkStream(socket,true);
            }catch(Exception e){
                socket.Dispose();
                log($"HTTP #{id} MW IPv4 TCP {remote} {sw.ElapsedMilliseconds}ms {e.GetType().Name}");
                if(e is not SocketException se)throw;
                last=se;
            }
        }
        throw last??new SocketException((int)SocketError.HostNotFound);
    }
}
