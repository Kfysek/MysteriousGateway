using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MysteriousGateway;
internal record MWState(string? Version,Dictionary<string,string> Files,string? PackageHash=null,string? BaseHash=null,int Checked=0,string[]? Differences=null,string? Backup=null){
    internal const string Name="mg-manifest.json";
    internal static MWState? Load(string root){
        try{
            var path=Path.Combine(root,Name);
            if(!File.Exists(path)||new FileInfo(path).Length>262144)return null;
            var state=JsonSerializer.Deserialize<MWState>(File.ReadAllText(path));
            if(state?.Files==null || state.Version!=null && (!System.Version.TryParse(state.Version,out _)||state.Files.Count==0)
                ||state.Files.Any(x=>!CleanInstall.DataName(x.Key)||x.Value==null||x.Value.Length!=64))return null;
            return state;
        }catch(Exception e){GatewayLog.Error("MW manifest",e);return null;}
    }
    internal void Save(string root){
        var file=Path.Combine(root,Name);
        string tmp=file+Guid.NewGuid()+".tmp";
        try{
            File.WriteAllText(tmp,JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));
            File.Move(tmp,file,true);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
internal static partial class CleanInstall
{
    internal static bool DataName(string name)=>Regex.IsMatch(name,@"\A[a-zA-Z0-9_-][a-zA-Z0-9_.-]*\.(mul|enu|idx|uop|def|rgn|ver|txt|dat)\z",RegexOptions.IgnoreCase);
    static MWState State(Pack patch,string? baseHash)=>new(patch.Version,patch.Files.ToDictionary(f=>f.name,f=>f.hash),patch.Hash,baseHash);
    internal static Dictionary<string,string> Baseline(string root){
        var options=new Options(root, false,File.Exists(Path.Combine(root,"client.exe")),
            Directory.Exists(Path.Combine(root,"UO-AutoMap")),Directory.Exists(Path.Combine(root,"EasyUO")));
        return Read<Pack[]>("Layout.json")[0].Files
            .Where(f=>Select(f,options) && (f.group!="Old"||options.Old))
            .ToDictionary(f=>f.name,f=>f.hash,StringComparer.OrdinalIgnoreCase);
    }
    internal static IEnumerable<MWState> Known(){
        var packs=Read<Pack[]>("Layout.json");
        var names=packs[1].Files.Select(f=>f.name).ToHashSet();
        yield return new("8.0.9",State(packs[1],null).Files);
        yield return new("8.0.8",Read<Dictionary<string,string>>("MW808.json"));
        yield return new("8.0.1",packs[0].Files.Where(f=>names.Contains(f.name)).ToDictionary(f=>f.name,f=>f.hash));
    }
    // Inno Setup 6.5.2, single solid LZMA2 data stream with LZMA1 metadata.
    static Pack ParsePatch(Stream input,string version){
        if(input.Length<834000||input.Length>512_000_000)throw new InvalidDataException("Rozmiar paczki MW.");
        input.Position=0;string digest=Hash(input);
        var known=Read<Pack[]>("Layout.json")[1];
        if(version==known.Version && digest==known.Hash)return known;
        if(version=="8.0.9"||version=="8.0.8" && digest!="BDD5F324A259173B4350E94A1C37A212CCED2C9C2F3449773A90AED596BBF402")
            throw new InvalidDataException("Niezgodna suma paczki MW "+version);
        var tail=new byte[Math.Min(input.Length,4_194_304)];
        input.Position=input.Length-tail.Length;input.ReadExactly(tail);
        int start=tail.AsSpan().LastIndexOf("Inno Setup Setup Data (6.5.2)"u8);
        var error=new InvalidDataException("Nieobsługiwany format poprawki MW. Sprawdź dostępność nowszego MG.");
        if(start<0)throw error;
        int cursor=start+117;
        var decoder=new LzmaBlocks(Stream.Null);
        byte[] Metadata(){
            int size=BitConverter.ToInt32(tail,cursor+4);
            if(size<10||size>65536||tail[cursor+8]!=1)throw error;
            cursor+=9;
            using var raw=new MemoryStream();
            while(size>0){
                int take=Math.Min(4096,size-4);
                if(take<=0)throw error;
                raw.Write(tail,cursor+4,take);cursor+=take+4;size-=take+4;
            }
            return decoder.Metadata(raw.ToArray());
        }
        var header=Metadata();var table=Metadata();
        int count=table.Length/89;
        if(count<1||count>512||table.Length%89!=0||BitConverter.ToInt32(header,292)!=version.Length*2||
            Encoding.Unicode.GetString(header,296,version.Length*2)!=version)throw error;
        var entries=new List<Entry>();
        int length=checked((int)(input.Length-tail.Length+start-833541));
        int pos=0,offset=0;
        var prefix=Encoding.Unicode.GetBytes(@"{app}\");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while(entries.Count<count){
            int next=header.AsSpan(pos).IndexOf(prefix);
            if(next<0)throw error;
            int begin=pos+next;pos=begin+prefix.Length;
            int bytes=BitConverter.ToInt32(header,begin-4);
            if(bytes<14||bytes>500||bytes%2!=0)continue;
            string name=Encoding.Unicode.GetString(header,pos,bytes-prefix.Length);
            if(!DataName(name))continue;
            int id=entries.Count;
            if(BitConverter.ToInt32(header,begin+bytes+109)!=id||!names.Add(name))throw error;
            int p=id*89;
            long size=BitConverter.ToInt64(table,p+24);
            if(size<=0||size+offset>1_500_000_000L||size>1_500_000_000L||table[p+88]!=16||
                BitConverter.ToInt64(table,p+16)!=offset||BitConverter.ToInt64(table,p+32)!=length+1)throw error;
            entries.Add(new(name,"Patch",(int)size,Convert.ToHexString(table,p+40,32),16));
            offset+=(int)size;
        }
        return new(version,length,entries.ToArray(),digest);
    }
    internal static MWState Patch(string source,string version,string root,Action<int> progress,CancellationToken cancel,Action check,Func<string[],bool> confirm){
        using var stream=File.OpenRead(source);
        var pkg=ParsePatch(stream,version);
        string work=Path.Combine(root,".mg-patch-"+Guid.NewGuid());
        var saved=MWState.Load(root);
        var state=State(pkg,saved?.BaseHash);
        var priorHashes=Known().Select(k=>k.Files).Append(Baseline(root)).ToArray();
        var modified=new List<string>();
        var pending=new List<Entry>();
        var observed=new Dictionary<string,string?>(StringComparer.OrdinalIgnoreCase);
        foreach(var f in pkg.Files){
            cancel.ThrowIfCancellationRequested();
            string path=Safe(root,f.name);
            string? hash=File.Exists(path)?FileHash(path):null;
            if(hash==f.hash)continue;
            pending.Add(f);
            observed.Add(f.name,hash);
            if(hash!=null&&!priorHashes.Any(v=>v.TryGetValue(f.name,out var known)&&hash==known))modified.Add(f.name);
        }
        var diffs=saved?.Differences?.Except(state.Files.Keys,StringComparer.OrdinalIgnoreCase).ToArray();
        state=state with{Checked=saved?.Checked??0,Differences=diffs,Backup=saved?.Backup};
        if(pending.Count==0){
            cancel.ThrowIfCancellationRequested();
            state.Save(root);
            GatewayLog.Write("MW już zgodne z paczką "+version);
            return state;
        }
        if(modified.Count>0 && !confirm(modified.ToArray()))throw new OperationCanceledException();
        GatewayLog.Write($"PATCH MW {version} {pkg.Hash} files={pkg.Files.Length}");
        bool retain=false;
        try{
            Safety.Space(root,pkg.Files.Sum(f=>(long)f.size)+modified.Sum(x=>new FileInfo(Safe(root,x)).Length));
            Directory.CreateDirectory(work);
            stream.Position=833541;
            var decoder=new LzmaBlocks(stream);
            byte[] buf=new byte[65536];
            long done=0,total=pkg.Files.Sum(f=>(long)f.size);
            int last=-1;
            foreach(var f in pkg.Files){
                using var output=new FileStream(Safe(work,f.name),FileMode.CreateNew,FileAccess.Write);
                using var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                for(int left=f.size;left>0;){
                    cancel.ThrowIfCancellationRequested();
                    int n=Math.Min(left,buf.Length);decoder.Fill(buf.AsSpan(0,n));
                    output.Write(buf,0,n);sha.AppendData(buf,0,n);done+=n;left-=n;
                    int current=(int)(done*90/total);
                    if(last!=current)progress(last=current);
                }
                if(Convert.ToHexString(sha.GetHashAndReset())!=f.hash)throw new InvalidDataException(f.name);
            }
            decoder.Finish();
            if(stream.Position!=833541+pkg.Length)throw new InvalidDataException("Niepełna poprawka MW.");
            check();cancel.ThrowIfCancellationRequested();
            string? backup=null;
            if(modified.Count>0){
                string parent=Path.Combine(root,"MG-Backup");
                Directory.CreateDirectory(parent);
                if(File.GetAttributes(parent).HasFlag(FileAttributes.ReparsePoint))throw new IOException("MG-Backup jest dowiązaniem.");
                backup=Path.Combine(parent,$"{DateTime.Now:yyyy-MM-dd_HHmmss}_{version}_{Guid.NewGuid():N}");
                Directory.CreateDirectory(backup);
                foreach(var name in modified){
                    var copy=Safe(backup,name);
                    File.Copy(Safe(root,name),copy);
                    if(FileHash(copy)!=observed[name])throw new IOException("Nie potwierdzono kopii "+name);
                }
                state=state with{Backup=Path.GetRelativePath(root,backup)};
                GatewayLog.Write("MW kopia zmian "+backup+" "+string.Join(", ",modified));
            }
            check();cancel.ThrowIfCancellationRequested();
            using var tx=new Recovery();
            var undo=new Stack<(string path,string? old)>();
            try{
                foreach(var f in pending){
                    string path=Safe(root,f.name),src=Safe(work,f.name);
                    string? old=File.Exists(path)?src+".bak":null;
                    if((old==null?null:FileHash(path))!=observed[f.name])throw new IOException("Plik zmienił się w trakcie aktualizacji: "+f.name);
                    tx.Before(path,src,old);
                    if(old!=null)File.Replace(src,path,old);else File.Move(src,path);
                    undo.Push((path,old));
                    if(old!=null&&FileHash(old)!=observed[f.name])throw new IOException("Równoczesna zmiana "+f.name);
                    if(FileHash(path)!=f.hash)throw new IOException(f.name);
                    progress(90+9*undo.Count/pending.Count);
                }
                state.Save(work);
                string manifest=Path.Combine(root,MWState.Name),srcManifest=Path.Combine(work,MWState.Name);
                string? previous=File.Exists(manifest)?srcManifest+".bak":null;
                tx.Before(manifest,srcManifest,previous);
                if(previous==null)File.Move(srcManifest,manifest);else File.Replace(srcManifest,manifest,previous);
                undo.Push((manifest,previous));
                tx.Finish();
            }catch{
                foreach(var (path,old) in undo){
                    try{if(old==null)File.Delete(path);else File.Move(old,path,true);}
                    catch(Exception ex){GatewayLog.Error("MW rollback",ex);retain=true;}
                }
                if(!retain)tx.Finish();
                if(retain)throw new IOException("Niepełne przywrócenie. Kopie w "+work);
                throw;
            }
            return state;
        }finally{
            try{if(!retain&&Directory.Exists(work))Directory.Delete(work,true);}catch(Exception e){GatewayLog.Error("MW cleanup",e);}
        }
    }
}
