using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace MysteriousGateway;
public partial class MainWindow
{
    static bool MatchesCUO(string folder,Item file){
        var path=Path.Combine(folder,file.Name);
        if(!File.Exists(path))return false;
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(MD5.HashData(stream)).Equals(file.Hash,StringComparison.OrdinalIgnoreCase);
    }
    static void ApplyCUO(string archive,string live,Item[] changed,Item[] manifest,CancellationToken cancel){
        if(!Directory.Exists(live))throw new IOException("Najpierw wybierz zainstalowaną grę.");
        string stage=Path.Combine(live,".mg-"+Guid.NewGuid());
        string backup=Path.Combine(stage,"backup");
        bool preserve=false;
        var done=new Stack<(string path,string? original)>();
        try{
            using(var zip=ZipFile.OpenRead(archive))Safety.Space(live,zip.Entries.Sum(x=>x.Length));
            ZipFile.ExtractToDirectory(archive,stage);
            Directory.CreateDirectory(backup);
            foreach(var item in changed){
                cancel.ThrowIfCancellationRequested();
                if(!MatchesCUO(stage,item))throw new InvalidDataException("Niezgodny plik "+item.Name);
            }
            CheckClosed();
            cancel.ThrowIfCancellationRequested();
            using var tx=new Recovery();
            try{
                foreach(var item in changed){
                    string path=Path.Combine(live,item.Name),src=Path.Combine(stage,item.Name);
                    string? old=null;
                    if(File.Exists(path)){
                        old=Path.Combine(backup,item.Name);

                    }
                    tx.Before(path,src,old);
                    if(old==null)File.Move(src,path);else File.Replace(src,path,old);
                    done.Push((path,old));
                }
                foreach(var item in manifest)
                    if(!MatchesCUO(live,item))throw new IOException("Błąd weryfikacji "+item.Name);
                tx.Finish();
                GatewayLog.Write($"CUO wymieniono {changed.Length}, zgodnych {manifest.Length}");
            }catch{
                foreach(var (path,old) in done){
                    try{
                        if(old==null)File.Delete(path);
                        else File.Move(old,path,true);
                    }catch(Exception ex){preserve=true;GatewayLog.Error("CUO rollback "+path,ex);}
                }
                if(!preserve)tx.Finish();
                if(preserve)throw new IOException("Niepełne przywracanie. Zachowano kopię w "+backup);
                throw;
            }
        }finally{
            if(!preserve && Directory.Exists(stage)){
                try{Directory.Delete(stage,true);}catch(Exception ex){GatewayLog.Error("CUO TEMP "+stage,ex);}
            }
        }
    }
}
