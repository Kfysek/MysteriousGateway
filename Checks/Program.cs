using MysteriousGateway;
using System.Net;
using System.Text.Json;

foreach(var (first,second,expected,count) in new[]{
    ("timeout","Dostępny","Dostępny",2),
    ("network","network",Shard.Unknown,2),
    ("stale","stale",Shard.Unknown,2),
    ("429","Dostępny",Shard.Unknown,1),
    ("Uruchamianie","Dostępny","Uruchamianie",1),
    ("Niedostępny","Dostępny","Niedostępny",1)
}){
    var handler=new Mock(first,second);
    using var client=new HttpClient(handler);
    var (status,_)=await Shard.Read(client);
    if(status.State!=expected || handler.Calls!=count)throw new Exception(first);
    Console.WriteLine($"OK {first} -> {status.State} ({count})");
}
var package=new RazorPackage("1.0.0.18");
string hash=new('a',64);
foreach(string digest in new[]{"sha256:"+hash,"sha256:bad",""}){
    string json=JsonSerializer.Serialize(new{tag_name="v"+package.Version,assets=new[]{new{browser_download_url=package.Url,digest}}});
    using var client=new HttpClient(new Mock(json,""));
    try{
        string result=await package.HashAsync(client,default);
        if(digest.Length!=71 || result!=hash.ToUpperInvariant())throw new Exception("RE digest");
    }catch(InvalidDataException) when(digest.Length!=71){}
}
using(var offline=new HttpClient(new Mock("network","network"))){
    var local=await RazorPackage.Resolve(offline,true,default);
    if(await local.HashAsync(offline,default)!=RazorPackage.KnownHash)throw new Exception("offline");
}
Console.WriteLine("OK RE digest + offline");

sealed class Mock(string first,string second):HttpMessageHandler
{
    internal int Calls;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
        string value=Calls++==0?first:second;
        if(value=="timeout")throw new TaskCanceledException();
        if(value=="network")throw new HttpRequestException();
        var res=new HttpResponseMessage(value=="429"?HttpStatusCode.TooManyRequests:HttpStatusCode.OK){RequestMessage=req};
        if(value=="stale"){res.Headers.Age=TimeSpan.FromSeconds(30);value="Dostępny";}
        res.Content=new StringContent(value.StartsWith('{')?value:$"<table><tr><td>Status</td><td>{value}</td></tr></table>");
        return Task.FromResult(res);
    }
}
