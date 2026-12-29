using MysteriousGateway;
using System.Net;
using System.Text.Json;

if(args is ["mock-client"]){
    Thread.Sleep(350);
    File.WriteAllText("settings.json","""{"auto_login":true,"other":42}""");
    return;
}
if(args is ["cleanup-test",var mode]){
    using var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!){
        ArgumentList={"mock-client"},UseShellExecute=false,CreateNoWindow=true
    })!;
    var worker=AutoLoginCleanup.Watch(child,Environment.CurrentDirectory,Console.WriteLine);
    if(mode=="client-first"){ child.WaitForExit(); worker.Join(); }
    return;
}
if(args is ["test-autologin"]){
    var scratch=Directory.CreateTempSubdirectory("MG-AutoLogin-");
    try{
        var file=Path.Combine(scratch.FullName,"settings.json");
        foreach(var order in new[]{"client-first","gateway-first"}){
            File.Delete(file);
            using var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!){
                ArgumentList={"cleanup-test",order},WorkingDirectory=scratch.FullName,UseShellExecute=false
            })!;
            if(!process.WaitForExit(10000)||process.ExitCode!=0)throw new Exception(order);
            using var json=JsonDocument.Parse(File.ReadAllText(file));
            if(json.RootElement.GetProperty("auto_login").GetBoolean()||json.RootElement.GetProperty("other").GetInt32()!=42)
                throw new Exception(order);
            Console.WriteLine("OK "+order);
        }
        foreach(var sample in new[]{"""{"auto_login":false}""","""{"other":true}""","{"}){
            File.WriteAllText(file,sample);
            try{AutoLoginCleanup.Disable(file);}catch(JsonException) when(sample=="{"){}
            if(File.ReadAllText(file)!=sample)throw new Exception("unexpected rewrite");
        }
        Console.WriteLine("OK unchanged settings");
    }finally{ scratch.Delete(true); }
    return;
}
var temp=Directory.CreateTempSubdirectory("MG-Paths-");
try{
    var root=Path.Combine(temp.FullName,"UOMW");
    if(Environment.GetEnvironmentVariable("MG_TEST_LAUNCHER_ZIP") is {Length:>0} officialZip){
        var testDir=Path.Combine(temp.FullName,"OfficialLauncher");
        LauncherPackage.Install(officialZip,testDir,default);
        using var archive=System.IO.Compression.ZipFile.OpenRead(officialZip);
        using var original=archive.Entries.Single(e=>e.Name==LauncherPackage.Exe).Open();
        using var installed=File.OpenRead(Path.Combine(testDir,LauncherPackage.Exe));
        if(!System.Security.Cryptography.SHA256.HashData(original).SequenceEqual(System.Security.Cryptography.SHA256.HashData(installed)))
            throw new Exception("Launcher contents changed");
        Console.WriteLine($"OK official launcher extracted and verified ({installed.Length} bytes)");
    }
    var launcherZip=Path.Combine(temp.FullName,"launcher.zip");
    var destination=Path.Combine(temp.FullName,"ClassicUOLauncher");
    foreach(var prefix in new[]{"","win-x64/","../"}){
        File.Delete(launcherZip);
        using(var archive=System.IO.Compression.ZipFile.Open(launcherZip,System.IO.Compression.ZipArchiveMode.Create)){
            using var stream=archive.CreateEntry(prefix+LauncherPackage.Exe).Open();
            stream.Write("MZtest"u8);
        }
        if(prefix=="../"){
            try{LauncherPackage.Install(launcherZip,destination,default);throw new Exception("Unsafe zip accepted");}
            catch(IOException){}
            catch(InvalidDataException){}
            if(File.Exists(Path.Combine(temp.FullName,LauncherPackage.Exe)))throw new Exception("Escaped staging");
            continue;
        }
        LauncherPackage.Install(launcherZip,destination,default);
        var launcher=Path.Combine(destination,LauncherPackage.Exe);
        if(File.ReadAllText(launcher)!="MZtest")throw new Exception("Launcher extraction");
        File.WriteAllText(launcher,"existing");
        try{LauncherPackage.Install(launcherZip,destination,default);throw new Exception("Replaced launcher");}
        catch(IOException){}
        if(File.ReadAllText(launcher)!="existing")throw new Exception("Lost launcher");
        Directory.Delete(destination,true);
    }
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
