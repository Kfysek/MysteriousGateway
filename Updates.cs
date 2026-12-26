using Microsoft.Win32;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;

namespace MysteriousGateway;
public partial class MainWindow
{
    const string Repo="https://raw.githubusercontent.com/";
    const string CUOBase=Repo+"ClassicUO/deploy/main/client/";
    record Item(string Name,Uri Source,string? Hash=null);
    record ReleaseInfo(string Version,string Note,string? Package=null,Item[]? Files=null,bool Current=false,Item[]? Manifest=null);
    static ReleaseInfo Same(string version,string note)=>new(version,note,Current:true);
    static ReleaseInfo Package(string version,string note,Uri url){
        var file=Path.GetFileName(url.AbsolutePath);
        return new(version,note,file,[new(file,url)]);
    }
    internal static Version? ParseMW(string html)=>Regex.Matches(html,@"(?i)<a\b[^>]*\bhref\s*=\s*['""]?(?:https://(?:www\.)?mw-shard\.pl/|/?|\./)download/MWShard-(\d+\.\d+\.\d+)\.exe(?=['""\s>?#])")
        .Select(m=>Version.Parse(m.Groups[1].Value)).Max();
    async Task<ReleaseInfo> LatestMW(){
        var html=Encoding.Latin1.GetString(await Http.GetByteArrayAsync("https://mw-shard.pl/index.php?exec=show_download"));
        var latest=ParseMW(html)??throw new InvalidDataException();
        if(latest<new Version(8,0,9))throw new InvalidDataException();
        if(Version.TryParse(mw?.Version,out var local)){
            if(local==latest)return Same(latest.ToString(),"Wersja z manifestu MW");
            if(local>latest)return new(latest.ToString(),"Lokalna wersja jest nowsza");
        }
        return Package(latest.ToString(),"Lokalnie: "+(mw?.Version??"nieznana")+" • Zastąpi pliki poprawki",new Uri($"https://mw-shard.pl/download/MWShard-{latest}.exe"));
    }
    static ReleaseInfo CompareRE(XElement xml,string installed){
        var v=Version.Parse(xml.Element("version")!.Value.Trim());
        if(Version.TryParse(installed,out var local)){
            if(local==v)return Same(v.ToString(),"Zainstalowano najnowszą wersję");
            if(local>v)return new(v.ToString(),"Lokalna wersja jest nowsza");
        }
        var url=new Uri(xml.Element("url")!.Value.Trim());
        if(url.AbsoluteUri!=$"https://github.com/UltimaTools/RazorEnhanced/releases/download/v{v}/RazorEnhanced-{v}.zip")throw new InvalidDataException("Nieznany adres paczki RE");
        return Package(v.ToString(),"Lokalnie: "+installed,url);
    }
    async Task<ReleaseInfo> LatestRE()=>CompareRE(XElement.Parse(await Http.GetStringAsync(Repo+"UltimaTools/razorenhanced.github.io/main/RazorEnhancedAutoUpdater.xml")),VersionOf(Razor));
    async Task<ReleaseInfo> LatestCUO()=>await CompareCUO(XElement.Parse(await Http.GetStringAsync(CUOBase+"win-x64_manifest.xml")));
    async Task<ReleaseInfo> CompareCUO(XElement xml){
        var release=xml.Elements("release").Single(x=>bool.Parse(x.Attribute("latest")!.Value)&&!bool.Parse(x.Attribute("beta")!.Value));
        var version=Version.Parse(release.Attribute("version")!.Value);
        var list=new List<Item>();
        var changed=new List<Item>(); bool exeMatch=false;
        foreach(var f in release.Descendants("file")){
            var name=f.Attribute("filename")!.Value;
            var hash=f.Attribute("hash")!.Value.ToLowerInvariant();
            var rel=f.Attribute("url")!.Value;
            if(!Regex.IsMatch(name,@"^[A-Za-z0-9_-][A-Za-z0-9._-]*$")||!Regex.IsMatch(hash,"^[0-9a-f]{32}$")||
               rel!=hash[^2..]+"/"+name+"_"+hash||list.Any(x=>StringComparer.OrdinalIgnoreCase.Equals(x.Name,name)))throw new InvalidDataException("Nieprawidłowy wpis manifestu CUO");
            list.Add(new(name,new Uri(Feed.Diff+rel),hash));
            var path=Path.Combine(Path.GetDirectoryName(Client)!,name);
            if(!File.Exists(path)){changed.Add(list[^1]);continue;}
            using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,65536,true);
            bool same=Convert.ToHexString(await MD5.HashDataAsync(input)).Equals(hash,StringComparison.OrdinalIgnoreCase);
            if(name=="ClassicUO.exe")exeMatch=same;
            if(!same)changed.Add(list[^1]);
        }
        if(!list.Any(i=>i.Name=="ClassicUO.exe")||!list.Any(i=>i.Name=="cuo.dll"))throw new InvalidDataException();
        string title=exeMatch?VersionOf(Client):"wyd. "+version;
        if(changed.Count==0)return Same(title,$"Wydanie {version} • zgodne pliki: {list.Count}");
        return new(title,$"Pliki różnią się od wydania stabilnego {version}. Do aktualizacji: {changed.Count} z {list.Count}.",$"ClassicUO-{version}.zip",changed.ToArray(),Manifest:list.ToArray());
    }
    void SetResult(PanelWindow w,TextBlock text,ReleaseInfo info){
        text.Text=info.Version;
        text.Margin=new Thickness(0,0,119,0);
        var grid=(Grid)text.Parent;
        grid.ToolTip=info.Note;
        if(info.Package==null){
            grid.Children.Add(new TextBlock{Text=info.Current?"✓  Aktualne":"Nowsza lokalnie",FontSize=13,
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,
                Foreground=info.Current?Brushes.LightGreen:Brushes.Wheat});
        }else{
            string installed=info.Manifest!=null?VersionOf(Client):info.Package.StartsWith("RazorEnhanced-")?info.Note.Replace("Lokalnie: ",""):mw?.Version??"nieznana";
            int missing=info.Manifest==null?0:info.Files!.Count(f=>!File.Exists(Path.Combine(Path.GetDirectoryName(Client)!,f.Name)));
            bool repair=info.Manifest!=null&&info.Version==installed;
            text.Text=repair?installed+"\n"+(missing>0?$"Brak plików: {missing}":$"Zmienione: {info.Files!.Length}"):installed+"\n→ "+info.Version;
            text.FontSize=13;text.TextAlignment=TextAlignment.Right;
            var b=new Button{Content=repair?"Napraw":info.Manifest!=null?"Aktualizuj":info.Package.StartsWith("RazorEnhanced-")?(installed=="brak"?"Zainstaluj":"Aktualizuj"):"Aktualizuj",Width=101,FontSize=13,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            grid.Children.Add(b);
            b.Click+=async (_,_)=>await Save(w,b,info,text,Http);
        }
    }
    async Task ShowVersion(PanelWindow w,TextBlock row,Task<ReleaseInfo> request){
        try{var release=await request;GatewayLog.Write($"UPDATE {release.Version} {release.Note} {release.Package}");SetResult(w,row,release);}
        catch(Exception ex){GatewayLog.Error("UPDATE",ex);row.Text="Brak danych";row.Foreground=Brushes.SandyBrown;row.ToolTip=ex.Message;}
    }
    PanelWindow UpdateWindow()=>new PanelWindow("Aktualizacje","✓  Wersja zgodna z najnowszym wydaniem.\nPrzed aktualizacją zamknij grę i Razor Enhanced."){Owner=this,Width=540};
    void Update(object sender,RoutedEventArgs e){
        ++scanGeneration;
        var w=UpdateWindow();
        var mw=w.Row("Patch MW");var cuo=w.Row("ClassicUO");var re=w.Row("Razor Enhanced");
        w.Loaded+=async (_,_)=>await Task.WhenAll(ShowVersion(w,mw,LatestMW()),ShowVersion(w,cuo,LatestCUO()),ShowVersion(w,re,LatestRE()));
        w.ShowDialog();
        if(ready)_=News(++scanGeneration);
    }
    PanelWindow AboutWindow(){
        var w=new PanelWindow("Mysterious Gateway","Nieoficjalny launcher społeczności Mysterious World.\nProjekt niezależny od administracji serwera."){Owner=this};
        w.Row("Wersja Lite","0.5.1 Beta");w.Row("Autor","KFY");w.Row("Współpraca programistyczna","ChatGPT (OpenAI)");
        return w;
    }
    void About(object sender,RoutedEventArgs e)=>AboutWindow().ShowDialog();
    async Task Save(PanelWindow w,Button button,ReleaseInfo info,TextBlock row,HttpClient transport){
        if(Recovery.Pending){MessageBox.Show("Uruchom ponownie MG, aby przywrócić pliki.");return;}
        bool cuo=info.Manifest!=null;
        string folder=Path.GetDirectoryName(Client)!;
        var ext=Path.GetExtension(info.Package!);
        bool re=info.Package!.StartsWith("RazorEnhanced-"); string target=Razor;
        bool patch=!cuo&&!re;
        if(patch){
            if(!LooksLikeMW(root)){MessageBox.Show(w,"Najpierw wskaż katalog gry.");return;}
            var prompt=new PanelWindow("Poprawka MW "+info.Version,"MG pominie zgodne pliki. Przed zastąpieniem własnych zmian poprosi o zgodę i utworzy kopię."){Owner=w};
            prompt.Rows.Children.Add(new TextBlock{Text="Pobrać i zainstalować poprawkę w folderze?\n"+root,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10)});
            var cancel=new Button{Content="Pomiń",Width=175};cancel.Click+=(_,_)=>prompt.Close();prompt.Rows.Children.Add(cancel);
            prompt.Choose();prompt.Confirm.Content="Aktualizuj";
            if(prompt.ShowDialog()!=true)return;
            scanGeneration++;
        }
        w.Rows.IsEnabled=false;button.IsEnabled=false;
        using var limit=new CancellationTokenSource(TimeSpan.FromMinutes(30));
        void Cancel(object? s,EventArgs e)=>limit.Cancel();
        w.Closed+=Cancel;
        string tmp=Path.Combine(Path.GetTempPath(),"MG-"+Guid.NewGuid()+".tmp");
        try{
            CheckClosed();
            var files=info.Files!;
            await using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)){
                using var archive=files[0].Hash!=null?new ZipArchive(output,ZipArchiveMode.Create,true):null;
                for(int index=0;index<files.Length;index++){
                    var file=files[index];
                    button.Content=archive==null?"Łączenie…":$"{index+1}/{files.Length}";
                    using var res=await Feed.Get(transport,file.Name,file.Source.AbsoluteUri,limit.Token);
                    var dest=res.RequestMessage!.RequestUri!;
                    if(patch && dest.Host is not ("mw-shard.pl" or "www.mw-shard.pl"))throw new IOException("Nieoczekiwany adres MW.");
                    if(dest.Scheme!="https"||!(dest.Host==file.Source.Host||dest.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "www.mw-shard.pl"))throw new IOException("Nieoczekiwany adres.");
                    await using var input=await res.Content.ReadAsStreamAsync(limit.Token);
                    await using var entry=archive?.CreateEntry(file.Name,CompressionLevel.Fastest).Open();
                    using var digest=IncrementalHash.CreateHash(HashAlgorithmName.MD5);
                    long bytes=0;
                    long? size=res.Content.Headers.ContentLength;
                    if(size.HasValue)Safety.Space(tmp,size.Value);
                    var buf=new byte[65536];
                    while(await Safety.Read(input,buf,limit.Token) is int n && n>0){
                        if(bytes==0 && archive==null && n>=2 && (ext==".exe"?(buf[0]!=77||buf[1]!=90):(buf[0]!=80||buf[1]!=75)))throw new InvalidDataException("Niepoprawny format.");
                        if(archive!=null)digest.AppendData(buf,0,n);
                        await (entry??output).WriteAsync(buf.AsMemory(0,n),limit.Token);
                        bytes+=n;
                        if(patch && bytes>512_000_000)throw new IOException("Zbyt duża poprawka MW.");
                        if(cuo)button.Content=size>0?$"{(index*100+bytes*100/size.Value)/files.Length}%":$"{index+1}/{files.Length}";
                        else if(patch)button.Content=size>0?$"{bytes*50/size.Value}%":$"{bytes/1048576d:F1} MiB";
                        else button.Content=size>0?$"{bytes*100/size.Value}%":$"{bytes/1048576d:F1} MiB";
                    }
                    if(bytes==0||size.HasValue&&bytes!=size)throw new IOException("Niepełny plik.");
                    if(file.Hash!=null&&!Convert.ToHexString(digest.GetHashAndReset()).Equals(file.Hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Niezgodny plik "+file.Name);
                }
            }
            limit.Token.ThrowIfCancellationRequested();
            {
                button.Content="Instaluję…";
                void Wait(object? sender,System.ComponentModel.CancelEventArgs args)=>args.Cancel=true;
                w.Closing+=Wait;
                try{
                    if(patch){
                        var progress=new Progress<int>(p=>{if(!button.IsEnabled && button.Content?.ToString()!="✓ Aktualne" && p<100)button.Content=$"{50+p/2}%";});
                        bool ConfirmMods(string[] files)=>Dispatcher.Invoke(()=>{
                            var dialog=new PanelWindow("Zmodyfikowane pliki","Przed zastąpieniem tych plików MG zapisze ich kopie w MG-Backup w folderze gry."){Owner=w};
                            dialog.Rows.Children.Add(new ScrollViewer{Height=94,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                                Content=new TextBlock{Text=string.Join("\n",files),TextWrapping=TextWrapping.Wrap}});
                            var skip=new Button{Content="Pomiń",Width=175};skip.Click+=(_,_)=>dialog.Close();
                            dialog.Rows.Children.Add(skip);dialog.Choose();dialog.Confirm.Content="Kopiuj i aktualizuj";
                            return dialog.ShowDialog()==true;
                        });
                        string? prior=mw?.Backup;
                        var state=await Task.Run(()=>CleanInstall.Patch(tmp,info.Version,root,((IProgress<int>)progress).Report,limit.Token,CheckClosed,ConfirmMods));
                        if(state.Backup!=null && state.Backup!=prior){
                            w.Note.Text="Kopia zmienionych plików w MG-Backup. Najedź tutaj, aby zobaczyć ścieżkę.";
                            w.Note.ToolTip=Path.Combine(root,state.Backup);
                        }
                        ShowMW(state,false);
                        Job.Text="Zainstalowano poprawkę MW "+state.Version;
                    }else await Task.Run(()=>{
                        if(cuo)ApplyCUO(tmp,folder,files,info.Manifest!,limit.Token);
                        else ApplyRE(tmp,target,info.Version,limit.Token);
                    });
                }
                finally{w.Closing-=Wait;}
                var grid=(Grid)button.Parent;
                row.Text=cuo?VersionOf(Client):info.Version;row.FontSize=15;
                grid.ToolTip="Zainstalowano "+row.Text;
                button.Content="✓ Aktualne";
                button.Foreground=Brushes.LightGreen;
                Plugin.IsEnabled=File.Exists(Razor);
                Versions.Text=$"ClassicUO   {VersionOf(Client)}     ◆     Razor Enhanced   {VersionOf(Razor)}";
                return;
            }


        }catch(OperationCanceledException) when(!limit.IsCancellationRequested && patch){
            button.Content="Aktualizuj";button.IsEnabled=true;GatewayLog.Write("MW pominięto");
        }catch(Exception ex){
            GatewayLog.Error("SAVE",ex);button.Content="Ponów";button.IsEnabled=true;
            if(Recovery.Pending){ready=false;Gate();}
            if(w.IsVisible)MessageBox.Show(w,ex.Message,patch?"Aktualizacja MW nie powiodła się":cuo?"Aktualizacja CUO nie powiodła się":re?"Aktualizacja RE nie powiodła się":"Nie udało się pobrać");
        }finally{
            w.Rows.IsEnabled=true;w.Closed-=Cancel;
            try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
