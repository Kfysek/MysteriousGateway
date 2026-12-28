using MysteriousGateway;
using System.Net;
using System.Text.Json;

var temp=Directory.CreateTempSubdirectory("MG-Paths-");
try{
    var root=Path.Combine(temp.FullName,"UOMW");
    foreach(var folder in new[]{root,root+"\\",root+"/"}){
        if(InstallPaths.ArchiveFile(folder,"map1.mul")!=Path.Combine(root,"map1.mul"))
            throw new Exception("Path normalization");
        foreach(var name in new[]{@"..\UOMW-other\map1.mul",@"C:\map1.mul",@"\map1.mul","file:stream","..","."}){
            try{InstallPaths.ArchiveFile(folder,name);throw new Exception("Unsafe path: "+name);}
            catch(InvalidDataException){}
        }
    }
    var standard=Path.Combine(root,InstallPaths.DefaultPlugin);
    string plugins=Path.GetDirectoryName(standard)!;
    string Folder(string name)=>Directory.CreateDirectory(Path.Combine(plugins,name)).FullName;
    File.WriteAllText(Path.Combine(Folder("Razor"),"Razor.exe"),"classic");
    File.Copy(typeof(Program).Assembly.Location,Path.Combine(Folder("Fake"),"RazorEnhanced.exe"));
    File.WriteAllText(Path.Combine(Folder("Broken"),"RazorEnhanced.exe"),"bad");
    if(InstallPaths.RazorFolder(root)!=standard)throw new Exception("False RE detection");
    var versions=new Dictionary<string,Version>();
    string Find()=>InstallPaths.FindPlugin(root,path=>versions.GetValueOrDefault(path));
    versions[Folder("RE.old-1234")]=new(9,0);
    versions[Folder(@"Backup\RE")]=new(9,0);
    if(Find()!=standard)throw new Exception("RE backup");
    foreach(string name in new[]{"RE","Razor","RazorEnhamced1.0.0.17","RazorEnhanced10.0.0.3","Asystent MW"}){
        string path=Folder(name);
        versions[path]=new(1,0,0,17);
        if(Find()!=path)throw new Exception("Missing "+name);
        versions.Remove(path);
    }
    versions[Folder("RazorEnhanced10.0.0.3")]=new(1,0,0,3);
    versions[Folder("RE")]=new(1,0,0,17);
    if(Find()!=Folder("RE"))throw new Exception("RE version");
    versions[standard]=new(1,0,0,1);
    if(Find()!=standard)throw new Exception("RE default");
    File.WriteAllText(Path.Combine(Folder("RazorEnhanced"),"RazorEnhanced.exe"),"bad");
    if(InstallPaths.RazorFolder(root)!=standard+"-MG")throw new Exception("RE conflict");
    Console.WriteLine("OK MW trailing separator, traversal rejection, RE discovery");
}finally{temp.Delete(true);}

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
