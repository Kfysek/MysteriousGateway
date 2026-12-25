#if SELFTEST
using System.IO;
namespace MysteriousGateway;
internal static partial class CleanInstall{
    internal static async Task TestCache(string live,string dir){
        var o=new Options(dir,false,true,true,false,dir,AddOnly:true);
        var files=Read<Pack[]>("Layout.json")[0].Files.Where(f=>Extra(f)&&Select(f,o)).ToArray();
        foreach(var f in files)Remember(o,f,Safe(live,f.name));
        if(NeedsBaseDownload(o)||!files.All(f=>ValidCached(o,f)))throw new Exception("cache not found");
        string target=await Run(o,_=>{},default);
        if(files.Any(f=>FileHash(Safe(target,f.name))!=f.hash))throw new Exception("cache add");
        File.WriteAllText(Cached(o,files[0]),"test");
        if(ValidCached(o,files[0]))throw new Exception("bad cache");
    }
}
#endif
