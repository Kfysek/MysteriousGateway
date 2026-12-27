using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace MysteriousGateway;
internal static partial class CleanInstall
{
    internal record Options(string Parent, bool Razor, bool Old, bool Map, bool Easy, string? Offline=null,bool OnlineOnly=false,bool AddOnly=false);
    internal record Progress(string Task,string File,double Total,double Part);
    record Entry(string name,string group,int size,string hash,int flag);
    record Pack(string Version,int Length,Entry[] Files,string Hash);
    record Binary(string name,string sha,string url);
    static T Read<T>(string name){
        using var s=typeof(CleanInstall).Assembly.GetManifestResourceStream("MysteriousGateway."+name)!;
        return JsonSerializer.Deserialize<T>(s)!;
    }
    static void FixCalls(Span<byte> b,int offset){
        for(int j=0;j<b.Length-4;j++){
            if(b[j]!=232&&b[j]!=233)continue;
            int hi=b[j+4];
            if(hi==0||hi==255){
                int x=BitConverter.ToInt32(b[(j+1)..])-(offset+j+5);
                b[j+1]=(byte)x;b[j+2]=(byte)(x>>8);b[j+3]=(byte)(x>>16);
                b[j+4]=(byte)(hi^((x&8388608)!=0?255:0));
            }
            j+=4;
        }
    }
    static bool Select(Entry f,Options o)=>f.group switch{
        "Patch"=>true,"Main"=>f.name.StartsWith(@"ClassicUO\Data\"),
        "Old"=>o.Old||o.Map,"UOAM"=>o.Map,"Easy"=>o.Easy,
        "Other"=>!f.name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase),_=>false
    };
    static string Safe(string folder,string name){
        var path=Path.GetFullPath(Path.Combine(folder,name));
        if(!path.StartsWith(folder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||name.Contains(':')||Path.IsPathRooted(name))throw new InvalidDataException("Błędna ścieżka archiwum");
        return path;
    }
    static string Hash(Stream stream)=>Convert.ToHexString(SHA256.HashData(stream));
    static string FileHash(string file){using var s=File.OpenRead(file);return Hash(s);}
    static bool Extra(Entry f)=>f.group is "Old" or "Easy" or "UOAM";
    static string Cache(Options o)=>Path.Combine(o.Offline??Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MysteriousGateway","Components","8.0.1");
    static string Cached(Options o,Entry f)=>Path.Combine(Cache(o),f.hash+".bin");
    static void Remember(Options o,Entry f,string path){
        string tmp=Cached(o,f)+"."+Guid.NewGuid()+".tmp";
        try{
            Directory.CreateDirectory(Cache(o));
            File.Copy(path,tmp);
            if(FileHash(tmp)==f.hash)File.Move(tmp,Cached(o,f),true);
        }catch(Exception e){GatewayLog.Error("Cache dodatków",e);}
        finally{try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    static bool ValidCached(Options o,Entry f){
        try{
            var file=new FileInfo(Cached(o,f));
            return file.Exists&&file.Length==f.size&&FileHash(file.FullName)==f.hash;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    internal static bool NeedsBaseDownload(Options o){
        if(!o.AddOnly||!(o.Old||o.Map||o.Easy))return false;
        var pack=Read<Pack[]>("Layout.json")[0];
        return !pack.Files.Where(f=>Extra(f)&&Select(f,o)).All(f=>ValidCached(o,f)) &&
            !Locations(o).Any(d=>d!=null&&File.Exists(Path.Combine(d,"MWShard-8.0.1.exe")));
    }
    static string?[] Locations(Options o)=>[o.Offline,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"),Path.GetTempPath(),Path.Combine(AppContext.BaseDirectory,"Paczki")];
    public static async Task<string> Run(Options options,Action<Progress> report,CancellationToken cancel)
    {
        string target=Path.Combine(options.Parent,"Mysterious World");
        GatewayLog.Write($"INSTALL target={target} RE={options.Razor} old={options.Old} map={options.Map} easy={options.Easy} onlineOnly={options.OnlineOnly}");
        if(Directory.Exists(target)||File.Exists(target))throw new IOException("Folder Mysterious World już istnieje. Wybierz inny katalog nadrzędny.");
        var packs=Read<Pack[]>("Layout.json");
        var cuo=Read<Binary[]>("CUO.json");
        var extras=packs[0].Files.Where(f=>Extra(f)&&Select(f,options)).ToArray();
        bool cached=options.AddOnly&&!options.OnlineOnly&&extras.All(f=>ValidCached(options,f));
        bool needBase=!cached;
        if(options.AddOnly)cuo=[];
        var patched=packs[1].Files.Select(f=>f.name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var disk=new DriveInfo(Path.GetPathRoot(target)!);
        long space=options.AddOnly?(needBase?1_200_000_000L:10_000_000L)+(options.Razor?650_000_000L:0):3_600_000_000L;
        if(disk.AvailableFreeSpace<space)throw new IOException($"Wymagane miejsce: {space/1e9:F2} GB.");
        var work=Path.Combine(options.Parent,".mg-install-"+Guid.NewGuid().ToString("N"));
        var data=Path.Combine(work,"game");
        Directory.CreateDirectory(data);
        using var http=new HttpClient(new HttpLog(new HttpClientHandler())){Timeout=TimeSpan.FromMinutes(90)};
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"MysteriousGateway/{BuildInfo.Number}");
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        // Progress over package verification, decompression, CUO files and disk checks.
        double[] weights=[..Enumerable.Repeat(0.5,cuo.Length),12,54,1,6,options.Razor?3:0,options.Razor?3:0,10];
        if(options.AddOnly)weights=[needBase?18:0,needBase?52:0,0,0,options.Razor?12:0,options.Razor?12:0,6];
        int completed=needBase?0:4;
        string last="";int bucket=-1;
        void Tick(string phase,string file,double part=0){
            if(last!=phase||bucket!=(int)part/10){
                last=phase;bucket=(int)part/10;
                GatewayLog.Write($"STEP {phase} {file} {part:F0}%");
            }
            int stage=completed;
            if(!options.Razor && stage==4+cuo.Length)stage=weights.Length-1;
            double overall=weights.Take(stage).Sum()+weights[stage]*part/100;
            report(new(phase,file,overall*100/weights.Sum(),part));
        }
        async Task<string> Obtain(string name,string sha,string url){
            cancel.ThrowIfCancellationRequested();
            GatewayLog.Write($"FILE {name} sha256={sha}");Tick("Sprawdzam paczkę",name);
            var locations=Locations(options);
            foreach(var dir in locations.Distinct()){
                if(options.OnlineOnly)break;
                if(dir==null)continue;
                string path=Path.Combine(dir,name);
                if(!File.Exists(path))continue;
                using var src=File.OpenRead(path);
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var block=new byte[512*1024];
                int count;
                while((count=src.Read(block))>0){
                    cancel.ThrowIfCancellationRequested();
                    hash.AppendData(block,0,count);
                    if(src.Position%(4*1024*1024)==0)Tick("Sprawdzam paczkę",name,100d*src.Position/src.Length);
                }
                if(Convert.ToHexString(hash.GetHashAndReset())==sha){GatewayLog.Write($"LOCAL OK {path}");completed++;return path;}
                GatewayLog.Write($"LOCAL inna suma {path}");
            }
            if(options.Offline!=null)throw new IOException("Brak zgodnej paczki offline: "+name);
            var tmp=Safe(work,name);
            using var res=await Feed.Get(http,name,url,cancel);
            if(res.RequestMessage?.RequestUri?.Scheme!="https")throw new InvalidDataException();
            await using var input=await res.Content.ReadAsStreamAsync(cancel);
            await using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true)){
                var buf=new byte[131072];long size=res.Content.Headers.ContentLength??0;
                while(await Safety.Read(input,buf,cancel) is int n && n>0){
                    await output.WriteAsync(buf.AsMemory(0,n),cancel);
                    if(output.Position>1_100_000_000L)throw new InvalidDataException("Zbyt duża paczka.");
                    Tick("Pobieranie",name,size>0?Math.Min(99,100d*output.Position/size):0);
                }
            }
            var actual=FileHash(tmp);
            GatewayLog.Write($"DOWNLOADED {name} bytes={new FileInfo(tmp).Length} sha256={actual} match={actual==sha}");
            if(actual!=sha)throw new InvalidDataException("Nieznana wersja paczki: "+name);
            completed++;return tmp;
        }
        try{
            string? stagedPatch=null;
            if(!options.AddOnly && options.Offline==null){
                Version? latest=null;
                try{
                    using var check=new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    using var linked=CancellationTokenSource.CreateLinkedTokenSource(check.Token,cancel);
                    var html=await http.GetByteArrayAsync("https://mw-shard.pl/index.php?exec=show_download",linked.Token);
                    latest=MainWindow.ParseMW(System.Text.Encoding.Latin1.GetString(html));
                }catch(Exception e) when(!cancel.IsCancellationRequested){GatewayLog.Error("MW lista poprawek",e);}
                if(latest>Version.Parse(packs[1].Version)){
                    string name=$"MWShard-{latest}.exe";
                    stagedPatch=Safe(work,name);
                    using var response=await Feed.Get(http,name,"https://mw-shard.pl/download/"+name,cancel);
                    var final=response.RequestMessage!.RequestUri!;
                    if(final.Scheme!="https"||final.Host is not ("mw-shard.pl" or "www.mw-shard.pl"))throw new InvalidDataException("Adres MW");
                    await using var input=await response.Content.ReadAsStreamAsync(cancel);
                    await using var output=new FileStream(stagedPatch,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,131072,true);
                    var buf=new byte[131072];long size=response.Content.Headers.ContentLength??0;
                    while(await Safety.Read(input,buf,cancel) is int n && n>0){
                        await output.WriteAsync(buf.AsMemory(0,n),cancel);
                        if(output.Position>512_000_000)throw new InvalidDataException("Zbyt duża poprawka MW.");
                        Tick("Pobieranie poprawki",name,size>0?100d*output.Position/size:0);
                    }
                    packs[1]=ParsePatch(output,latest.ToString());
                    patched=packs[1].Files.Select(f=>f.name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                }
            }
            string client=Path.Combine(data,"ClassicUO");
            Directory.CreateDirectory(client);
            if(cached)foreach(var f in extras){
                cancel.ThrowIfCancellationRequested();
                string path=Safe(data,f.name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.Copy(Cached(options,f),path);
                result.Add(path,f.hash);
                GatewayLog.Write("CACHE "+f.name);
            }
            foreach(var file in cuo){
                var src=await Obtain(file.name,file.sha,Feed.Diff+file.url);
                var to=Safe(client,file.name);File.Copy(src,to);result.Add(to,file.sha);
            }
            foreach(var pkg in packs.Take(options.AddOnly?(needBase?1:0):2)){
                var name=$"MWShard-{pkg.Version}.exe";
                string source;
                if(pkg==packs[1] && stagedPatch!=null){source=stagedPatch;completed++;}
                else source=await Obtain(name,pkg.Hash,"https://mw-shard.pl/download/"+name);
                using var stream=File.OpenRead(source);
                if(Hash(stream)!=pkg.Hash)throw new InvalidDataException(name);
                stream.Position=833541;
                var decoder=new LzmaBlocks(stream);
                var block=new byte[65536];
                long total=pkg.Files.Sum(f=>(long)f.size),done=0;
                foreach(var f in pkg.Files){
                    cancel.ThrowIfCancellationRequested();
                    bool keep=(!options.AddOnly||f.group is "Old" or "UOAM" or "Easy")&&Select(f,options)&&(pkg.Version!="8.0.1"||!patched.Contains(f.name));
                    bool cacheFile=pkg.Version=="8.0.1"&&Extra(f);
                    string path=Safe(keep?data:work,f.name);
                    if(keep||cacheFile)Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    using var output=(keep||cacheFile)?new FileStream(path,FileMode.CreateNew,FileAccess.Write):null;
                    using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    for(int i=0;i<f.size;i+=block.Length){
                        cancel.ThrowIfCancellationRequested();
                        int n=Math.Min(block.Length,f.size-i);
                        decoder.Fill(block.AsSpan(0,n));
                        if(f.flag==20)FixCalls(block.AsSpan(0,n),i);
                        hash.AppendData(block,0,n);
                        output?.Write(block,0,n);
                        done+=n;
                        if(i%(2*1024*1024)==0||i+n==f.size)Tick("Rozpakowywanie MW "+pkg.Version,f.name,100d*done/total);
                    }
                    if(Convert.ToHexString(hash.GetHashAndReset())!=f.hash)throw new InvalidDataException("Niezgodne dane: "+f.name);
                    if(cacheFile){output!.Dispose();Remember(options,f,path);}
                    if(keep)result.Add(path,f.hash);
                    GatewayLog.Write($"SHA256 OK {pkg.Version} {f.name} bytes={f.size} keep={keep}");
                }
                decoder.Finish();
                if(stream.Position!=833541+pkg.Length)throw new InvalidDataException("Długość strumienia MW");
                completed++;
            }
            if(options.AddOnly)completed=4;
            if(options.Razor){
                Tick("Sprawdzam wersję","Razor Enhanced");
                RazorPackage package;
                try{package=await RazorPackage.Resolve(http,options.Offline!=null,cancel);}
                catch(Exception e) when((e is HttpRequestException or TaskCanceledException) &&
                    !cancel.IsCancellationRequested && !options.OnlineOnly){
                    package=new(RazorPackage.Baseline);
                    if(!Locations(options).Any(d=>d!=null&&File.Exists(Path.Combine(d,package.Name))))throw;
                    GatewayLog.Write("RE: brak manifestu, sprawdzam lokalną paczkę "+package.Name);
                }
                string zipName=package.Name,reHash=await package.HashAsync(http,cancel);
                string source=await Obtain(zipName,reHash,package.Url);
                string re=Path.Combine(client,"Data","Plugins","RazorEnhanced");
                using var file=File.OpenRead(source);
                if(Hash(file)!=reHash)throw new InvalidDataException(zipName);
                file.Position=0;using var zip=new ZipArchive(file,ZipArchiveMode.Read);
                int i=0;
                foreach(var item in zip.Entries){
                    cancel.ThrowIfCancellationRequested();i++;
                    if(item.Name.Length==0)continue;
                    var dest=Safe(re,item.FullName);Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    using var read=item.Open();using var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write);
                    read.CopyTo(output);
                    GatewayLog.Write($"RE {item.FullName} bytes={output.Length}");
                    if(output.Length!=item.Length)throw new InvalidDataException(item.FullName);
                    if(i%20==0)Tick("Razor Enhanced",item.Name,100d*i/zip.Entries.Count);
                }
                if(MainWindow.VersionOf(Path.Combine(re,"RazorEnhanced.exe"))!=package.Version)throw new InvalidDataException(zipName);
                completed++;
            }
            int verified=0;
            foreach(var pair in result){
                cancel.ThrowIfCancellationRequested();
                Tick("Kontrola instalacji",Path.GetFileName(pair.Key),100d*verified++/result.Count);
                if(FileHash(pair.Key)!=pair.Value)throw new InvalidDataException(pair.Key);
            }
            cancel.ThrowIfCancellationRequested();
            if(!options.AddOnly)(State(packs[1],packs[0].Hash) with{Checked=Baseline(data).Keys.Union(patched,StringComparer.OrdinalIgnoreCase).Count(),Differences=[]}).Save(data);
            Directory.Move(data,target);
            GatewayLog.Write($"SUCCESS {target} checked={verified}");
            Tick("Gotowe",options.AddOnly?"Dodatki":"MW "+packs[1].Version,100);
            return target;
        }catch(Exception ex){GatewayLog.Error("INSTALL",ex);throw;}
        finally{
            GatewayLog.Write("Porządkowanie folderu roboczego "+work);
            // Only our unique staging directory, never the chosen parent or a previous installation.
            try{if(Directory.Exists(work)&&Directory.GetParent(work)!.FullName==Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.Parent))&&Path.GetFileName(work).StartsWith(".mg-install-"))Directory.Delete(work,true);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){GatewayLog.Error("cleanup",ex);}
        }
    }
}
