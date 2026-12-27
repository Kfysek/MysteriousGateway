using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace MysteriousGateway;
public partial class MainWindow
{
    internal static void CheckClosed(){
        foreach(var name in new[]{"ClassicUO","RazorEnhanced"}){
            var running=Process.GetProcessesByName(name);
            foreach(var p in running)p.Dispose();
            if(running.Length>0)throw new IOException("Zamknij ClassicUO i Razor Enhanced, a potem ponów aktualizację.");
        }
    }
    static void ApplyRE(string archive,string exe,string version,CancellationToken token,string? expected=null){
        string live=Path.GetDirectoryName(exe)!;
        string stage=live+".new-"+Guid.NewGuid(),backup=live+".old-"+Guid.NewGuid();
        GatewayLog.Write($"RE {VersionOf(exe)} -> {version} cel {live}");
        using var input=File.OpenRead(archive);
        if(version==RazorPackage.Baseline)expected=RazorPackage.KnownHash;
        if(expected==null || Convert.ToHexString(SHA256.HashData(input))!=expected)
            throw new InvalidDataException("Niezgodna suma SHA-256 paczki RE.");
        input.Position=0;
        try{
            token.ThrowIfCancellationRequested();
            using(var zip=new ZipArchive(input,ZipArchiveMode.Read,true))Safety.Space(live,zip.Entries.Sum(x=>x.Length));
            input.Position=0;
            ZipFile.ExtractToDirectory(input,stage);
            string next=Path.Combine(stage,"RazorEnhanced.exe");
            if(VersionOf(next)!=version)throw new InvalidDataException("Wersja RE w paczce jest niezgodna z manifestem.");
            void Merge(string folder,bool protect){
                token.ThrowIfCancellationRequested();
                if(File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Wykryto dowiązanie w RE: "+folder);
                foreach(var path in Directory.EnumerateFileSystemEntries(folder)){
                    var attr=File.GetAttributes(path);
                    if(attr.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Wykryto dowiązanie w RE: "+path);
                    var dest=Path.Combine(stage,Path.GetRelativePath(live,path));
                    if(attr.HasFlag(FileAttributes.Directory)){
                        Directory.CreateDirectory(dest);
                        Merge(path,protect || Path.GetFileName(path).ToLowerInvariant() is "scripts" or "profiles" or "config" or "data" or "settings" or "macros");
                    }else if(protect || !File.Exists(dest) || Path.GetExtension(path).ToLowerInvariant() is ".ini" or ".json" or ".db" or ".sqlite" or ".config"){
                        File.Copy(path,dest,true);
                    }
                }
            }
            bool exists=Directory.Exists(live);
            if(exists){
                if(File.Exists(exe) && (!Version.TryParse(VersionOf(exe),out var old)||old>=Version.Parse(version)))
                    throw new IOException("Sprawdź ponownie wersję RE. Lokalna wersja jest nieznana lub już aktualna.");
                Merge(live,false);
            }
            CheckClosed();
            token.ThrowIfCancellationRequested();
            using var tx=new Recovery();
            tx.Before(live,stage,exists?backup:null,true);
            if(exists)Directory.Move(live,backup);
            try{Directory.Move(stage,live);}
            catch{
                if(exists){
                    try{Directory.Move(backup,live);}
                    catch(Exception ex){throw new IOException("Przywróć poprzedni katalog RE z "+backup,ex);}
                }
                tx.Finish();
                throw;
            }
            tx.Finish();
            GatewayLog.Write("RE zainstalowano "+version);
            if(exists)CleanRE(backup);
        }finally{CleanRE(stage);}
    }
    static void CleanRE(string path){
        try{if(Directory.Exists(path))Directory.Delete(path,true);}
        catch(Exception ex){GatewayLog.Error("RE TEMP "+path,ex);}
    }
}
