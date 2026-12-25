using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MysteriousGateway;
internal static class Safety
{
    internal static void Space(string path,long bytes,long? simulated=null){
        long available=simulated??new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;
        if(bytes<0||available<bytes+16_777_216L)throw new IOException($"Brak miejsca na dysku {Path.GetPathRoot(path)}. Potrzeba około {bytes/1048576+17} MB.");
    }
    internal static async Task<int> Read(Stream input,byte[] buffer,CancellationToken cancel,int timeout=45000){
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout);
        try{return await input.ReadAsync(buffer.AsMemory(),limit.Token);}
        catch(OperationCanceledException) when(!cancel.IsCancellationRequested){throw new IOException("Przerwa w pobieraniu. Sprawdź połączenie i spróbuj ponownie.");}
    }
    internal static void Prune(string folder){
        foreach(var file in new DirectoryInfo(folder).EnumerateFiles("Gateway-*.log")){
            if(Regex.IsMatch(file.Name,@"^Gateway-\d{8}-\d{6}-\d{3}-\d+\.log$")&&file.LastWriteTimeUtc<DateTime.UtcNow.AddDays(-30)){
                try{file.Delete();}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
}

// One write-ahead log for the current user's exclusive launcher session.
internal sealed class Recovery:IDisposable
{
#if SELFTEST
    static readonly string Folder=Path.Combine(Path.GetTempPath(),"MG-safety-"+Environment.ProcessId);
#else
    static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MysteriousGateway");
#endif
    static readonly string Journal=Path.Combine(Folder,"pending-v1.jsonl");
    internal static bool Pending=>File.Exists(Journal);
    sealed record Step(string Live,string Source,string? Old,bool DirectorySwap);
    readonly FileStream log;
    public Recovery(){
        Directory.CreateDirectory(Folder);
        log=new FileStream(Journal,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
    }
    public void Before(string live,string source,string? old,bool directory=false){
        var bytes=Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new Step(live,source,old,directory))+"\n");
        log.Write(bytes);log.Flush(true);
    }
    public void Finish(){log.Dispose();File.Delete(Journal);}
    public void Dispose()=>log.Dispose();
    internal static void Restore(){
        if(!Pending)return;
        var raw=File.ReadAllText(Journal);
        // An incomplete last line never reached the corresponding filesystem operation.
        var steps=raw[..(raw.LastIndexOf('\n')+1)].Split('\n',StringSplitOptions.RemoveEmptyEntries)
            .Select(line=>JsonSerializer.Deserialize<Step>(line)??throw new InvalidDataException()).Reverse().ToArray();
        foreach(var step in steps){
            bool Exists(string p)=>step.DirectorySwap?Directory.Exists(p):File.Exists(p);
            void Move(string a,string b){if(step.DirectorySwap)Directory.Move(a,b);else File.Move(a,b);}
            if(!Path.IsPathFullyQualified(step.Live)||!Path.IsPathFullyQualified(step.Source)||
               !Directory.Exists(Path.GetDirectoryName(step.Live)))throw new IOException("Niedostępny folder gry: "+step.Live);
            if(step.Old!=null&&!Exists(step.Old)){
                if(!Exists(step.Live))throw new IOException("Nie znaleziono kopii: "+step.Old);
                continue;
            }
            if(step.Old==null&&Exists(step.Source))continue;
            if(Exists(step.Live)){
                string aside=step.Live+".mg-interrupted-"+Guid.NewGuid().ToString("N");
                Move(step.Live,aside);
                GatewayLog.Write("Zachowano przerwaną wersję "+aside);
            }
            if(step.Old!=null)Move(step.Old,step.Live);
        }
        File.Delete(Journal);
        GatewayLog.Write("Przywrócono stan po przerwaniu operacji");
    }
}
