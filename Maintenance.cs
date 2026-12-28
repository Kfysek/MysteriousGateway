using System.IO;
using System.Diagnostics;
namespace MysteriousGateway;
public partial class MainWindow
{
    const string PluginDir=InstallPaths.DefaultPlugin;
    static readonly string[] Keep=[@"ClassicUO\Data\Profiles",@"ClassicUO\settings.json",PluginDir+@"\Scripts",PluginDir+@"\Profiles",PluginDir+@"\Config",PluginDir+@"\Backup",PluginDir+@"\Data",PluginDir+@"\Settings",PluginDir+@"\Macros"];
    static bool Under(string path,string parent)=>path.Equals(parent,StringComparison.OrdinalIgnoreCase)||path.StartsWith(parent+@"\",StringComparison.OrdinalIgnoreCase);
    static void CheckPath(string root,string relative){
        string path=root;
        foreach(string part in relative.Split(Path.DirectorySeparatorChar)){
            path=Path.Combine(path,part);
            if((File.Exists(path)||Directory.Exists(path))&&File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Wykryto dowiązanie: "+path);
        }
    }
    static void MergeInstall(string live,string source,bool add,bool snapshot,CancellationToken cancel){
        string backups=Path.Combine(live,"MG-Backup","Instalacja-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..8]);
        CheckPath(live,Path.GetRelativePath(live,backups));
        var undo=new Stack<(string file,string? original)>();
        void CopyUser(string rel){
            cancel.ThrowIfCancellationRequested();CheckPath(live,rel);
            string from=Path.Combine(live,rel);
            if(Directory.Exists(from)){
                foreach(var child in Directory.EnumerateFileSystemEntries(from))CopyUser(Path.GetRelativePath(live,child));
            }else if(File.Exists(from)){
                var dest=Path.Combine(backups,"Profile",rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);File.Copy(from,dest);
            }
        }
        string plugin=Path.GetRelativePath(live,InstallPaths.RazorFolder(live));
        string MapPlugin(string rel)=>Under(rel,PluginDir)?plugin+rel[PluginDir.Length..]:rel;
        if(snapshot)foreach(var path in Keep)CopyUser(MapPlugin(path));
        bool Newer(string rel){
            string a=Path.Combine(live,MapPlugin(rel)),b=Path.Combine(source,rel);
            return File.Exists(a)&&File.Exists(b)&&Version.TryParse(VersionOf(a),out var local)&&Version.TryParse(VersionOf(b),out var next)&&local>next;
        }
        bool newerCUO=Newer(@"ClassicUO\ClassicUO.exe"),newerRE=Newer(PluginDir+@"\RazorEnhanced.exe");
        var prior=MWState.Load(live);
        var next=MWState.Load(source);
        if(!add && (next==null||Version.TryParse(prior?.Version,out var v)&&v>Version.Parse(next.Version!)))
            throw new IOException("Nie znaleziono odpowiedniej wersji MW do reinstalacji.");
        if(!add)(next! with{Checked=0}).Save(source);
        using var tx=new Recovery();
        try{
            foreach(var src in Directory.EnumerateFiles(source,"*",SearchOption.AllDirectories).OrderBy(f=>Path.GetFileName(f)==MWState.Name)){
                cancel.ThrowIfCancellationRequested();
                string rel=Path.GetRelativePath(source,src),mapped=MapPlugin(rel),dest=Path.Combine(live,mapped);
                CheckPath(live,mapped);
                if(newerRE&&Under(rel,PluginDir)||newerCUO&&Path.GetDirectoryName(rel)=="ClassicUO")continue;
                bool exists=File.Exists(dest);
                if(exists&&(add||Keep.Any(k=>Under(rel,k))||Under(rel,PluginDir)&&Path.GetExtension(rel).ToLowerInvariant() is ".json" or ".ini" or ".db" or ".config"))continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                string? old=null;
                if(exists){
                    old=Path.Combine(backups,"Poprzednie",mapped);
                    Directory.CreateDirectory(Path.GetDirectoryName(old)!);
                    tx.Before(dest,src,old);
                    File.Replace(src,dest,old);
                }else{tx.Before(dest,src,null);File.Move(src,dest);}
                undo.Push((dest,old));
            }
            tx.Finish();
            GatewayLog.Write($"Instalacja: {undo.Count} plików. Kopie {backups}");
        }catch{
            bool error=false;
            foreach(var (file,original) in undo){
                try{if(original==null)File.Delete(file);else File.Move(original,file,true);}
                catch(Exception e){GatewayLog.Error("Przywracanie",e);error=true;}
            }
            if(!error)tx.Finish();
            if(error)throw new IOException("Niepełne przywrócenie. Kopie w "+backups);
            throw;
        }
        // Keep only genuinely different previous files and the requested profile snapshot.
        foreach(var (file,original) in undo){
            if(original==null)continue;
            try{
                if(new FileInfo(file).Length!=new FileInfo(original).Length)continue;
                using(var a=File.OpenRead(file))using(var b=File.OpenRead(original)){
                    if(!System.Security.Cryptography.SHA256.HashData(a).SequenceEqual(System.Security.Cryptography.SHA256.HashData(b)))continue;
                }
                File.Delete(original);
            }catch(Exception e){GatewayLog.Error("Kopia instalacji",e);}
        }
    }
    static async Task<string> Maintain(string live,CleanInstall.Options options,bool snapshot,Action<CleanInstall.Progress> report,CancellationToken cancel){
        CheckClosed();
        var staging=Path.Combine(live,".mg-setup-"+Guid.NewGuid());
        try{
            var data=await CleanInstall.Run(options with{Parent=staging},p=>report(p with{Total=p.Total*.92}),cancel);
            CheckClosed();
            report(new("Zapisywanie plików","Zachowuję dane użytkownika",94,0));
            MergeInstall(live,data,options.AddOnly,snapshot,cancel);
            return live;
        }finally{CleanRE(staging);}
    }
}
