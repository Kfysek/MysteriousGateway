using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MysteriousGateway;
public partial class MainWindow : Window
{
    static readonly HttpClient Http = new(new HttpLog(new HttpClientHandler{AutomaticDecompression=DecompressionMethods.All})){Timeout=TimeSpan.FromSeconds(10),MaxResponseContentBufferSize=2_000_000};
    static readonly string Pref=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MysteriousGateway","folder.txt");
    string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Ultima Online - MW Shard");
    string Client=>Path.Combine(root,"ClassicUO","ClassicUO.exe");
    string Razor=>Path.Combine(InstallPaths.RazorFolder(root),"RazorEnhanced.exe");
    string diagnostic="";
    bool busy,polling,launching,ready;
    long checkedAt;
    MWState? mw;
    int scanGeneration;
    int PollInterval=>Shard.IntervalMs(current.Available&&diagnostic.Length==0,
        watch!=null||slots.Any(s=>s.Stop!=null),hidden||WindowState==WindowState.Minimized);
    // Allow a click during the display interval. Actual launches still require a fresh read.
    bool DisplayCurrent=>Environment.TickCount64-checkedAt<PollInterval||polling&&current.Available;
    bool Fresh => Environment.TickCount64-checkedAt+current.Age.TotalMilliseconds<30000;
    Shard current=new("Brak danych","—");
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(1)};
    public MainWindow()
    {
        InitializeComponent();
        BuildSlots();
        Footer.Text+=BuildInfo.Label;
        Http.DefaultRequestHeaders.UserAgent.ParseAdd($"Mozilla/5.0 (Windows NT 10.0; Win64; x64) MysteriousGateway/{BuildInfo.Number}");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        SetupTray();
#if SELFTEST
        Detect();
        Loaded+=async (_,_)=> await Test();
#else
        Loaded+=async (_,_)=>{timer.Start();
            var status=Poll();
            Detect();GatewayLog.Write($"Folder {root}");
            await Task.WhenAll(status,VerifyFiles(false));};
        timer.Tick+=async (_,_)=>{
            var elapsed=Environment.TickCount64-checkedAt;
            if(!launching && !polling && elapsed>=PollInterval)await Poll();
            else Gate();
        };
#endif
        Closing+=(_,e)=>{if(setup!=null){e.Cancel=true;setup.Cancel();Result.Text="Anulowanie instalacji…";}};
        Closed+=(_,_)=>{timer.Stop();watch?.Cancel();StopSlots();};
    }
    void Gate()
    {
        GateSlots();
        WatchButton.IsEnabled=false;
        if(slots.Any(s=>s.Stop!=null)){
            Play.IsEnabled=Updates.IsEnabled=FolderButton.IsEnabled=InstallButton.IsEnabled=false;
            Reason.Text="Nadzór wielu sesji • sterowanie po lewej";
            return;
        }
        if(watch!=null){
            Play.IsEnabled=Updates.IsEnabled=FolderButton.IsEnabled=InstallButton.IsEnabled=false;
            Reason.Text=counting?"Anulowanie zatrzyma automatyczne wznowienie.":"Nadzór aktywny • jeden klient";
            return;
        }
        if(Recovery.Pending&&setup==null){
            Play.IsEnabled=Updates.IsEnabled=FolderButton.IsEnabled=InstallButton.IsEnabled=false;
            Reason.Text="Trwa wymiana plików. Po błędzie uruchom MG ponownie.";return;
        }
        bool fresh=DisplayCurrent;
        InstallButton.IsEnabled=setup!=null||(!busy&&!launching);
        FolderButton.IsEnabled=!busy&&!launching;
        Updates.IsEnabled=!busy&&!launching;
        string why=launching?"Potwierdzanie statusu przed startem…":

          diagnostic.Length>0?diagnostic:!fresh||!current.Available?"Start wymaga potwierdzenia dostępności serwera.":
          busy?"Trwa sprawdzanie plików.":!ready?"Wybierz folder gry lub użyj przycisku Instaluj.":"";
        WatchButton.IsEnabled=Play.IsEnabled=why.Length==0;
        Reason.Text=Play.IsEnabled?"mw-shard.pl   •   5001":why;
    }
    bool firstPoll=true;
    Task? refreshTask;
    Task Poll()=>refreshTask is {IsCompleted:false}?refreshTask:refreshTask=ReadStatus();
    async Task ReadStatus()
    {

        polling=true;Gate();
        var initial=firstPoll;firstPoll=false;
        using(var trace=initial?new StartupTrace():null)
            (current,diagnostic)=initial?await Shard.Startup(Http):await Shard.Read(Http);
        GatewayLog.Write($"STATUS {current.State} gracze={current.Count} age={current.Age} przedStartem={launching} {diagnostic}");
        if(!current.Available||diagnostic.Length>0)outageEpoch++;
        checkedAt=Environment.TickCount64;
        Status.Text=current.State;
        Status.Foreground=new SolidColorBrush(current.State switch {
          "Dostępny"=>Color.FromRgb(104,224,132),"Uruchamianie"=>Colors.Gold,
          "Niedostępny"=>Color.FromRgb(255,144,63),_=>Colors.Silver});
        Players.Text=$"Gracze online   {current.Count}";
        polling=false;TrayStatus();Gate();
    }
    PanelWindow ToolWindow(){
        var w=new PanelWindow("Narzędzia","Pełna weryfikacja odczyta pliki gry i odświeży zapamiętaną wersję MW."){Owner=this};
        w.Rows.Children.Add(new System.Windows.Controls.TextBlock{Text="Folder gry",Foreground=Brushes.Wheat});
        w.Rows.Children.Add(new System.Windows.Controls.TextBlock{Text=LooksLikeMW(root)?root:"Nie wybrano instalacji",TextWrapping=TextWrapping.Wrap,Height=54,ToolTip=root});
        var line=new System.Windows.Controls.StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        w.Rows.Children.Add(line);
        void ActionButton(string label,RoutedEventHandler action){
            var b=new System.Windows.Controls.Button{Content=label,Margin=new Thickness(3),FontSize=13};
            b.Click+=(sender,e)=>{w.Close();action(this,e);};line.Children.Add(b);
        }
        ActionButton("Zmień folder",Folder);ActionButton("Sprawdź pliki",CheckFiles);ActionButton("Logi",Logs);
        var launcher=new System.Windows.Controls.Button{Content="Zainstaluj oficjalny launcher ClassicUO",Margin=new Thickness(3)};
        launcher.Click+=(_,_)=>{w.Close();InstallOfficialLauncher();};
        w.Rows.Children.Add(launcher);
        SoundOption(w);
        w.Rows.Height=double.NaN;
        w.Note.Height=double.NaN;
        w.Note.Margin=new Thickness(0,12,0,14);
        w.SizeToContent=System.Windows.SizeToContent.Height;
        return w;
    }
    void ToolsPanel(object sender,RoutedEventArgs e)=>ToolWindow().ShowDialog();
    void Logs(object sender,RoutedEventArgs e)
    {
        try{
            if(GatewayLog.FileName.Length==0)throw new IOException(GatewayLog.Hint);
            Process.Start(new ProcessStartInfo(Path.GetDirectoryName(GatewayLog.FileName)!){UseShellExecute=true});
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Dziennik MG");}
    }
    async void Refresh(object sender,RoutedEventArgs e){if(!launching) await Poll();}
    async void Folder(object sender,RoutedEventArgs e)
    {
        if(busy||launching)return;
        var d=new OpenFolderDialog{InitialDirectory=Directory.Exists(root)?root:"",Title="Wybierz główny katalog MW z plikami map1.mul i Cliloc.enu"};
        if(d.ShowDialog()!=true)return;
        if(!LooksLikeMW(d.FolderName)){MessageBox.Show(this,"Wybierz główny katalog MW, zawierający map1.mul, Cliloc.enu oraz ClassicUO\\ClassicUO.exe.","Nie rozpoznano instalacji");return;}
        root=d.FolderName;GatewayLog.Write($"Wybór folderu {root}");
        ShowPath();
        try{Directory.CreateDirectory(Path.GetDirectoryName(Pref)!);File.WriteAllText(Pref,root);}catch(Exception){MessageBox.Show("Nie udało się zapisać wybranej ścieżki.");}
        await VerifyFiles(false);
    }
    internal static string VersionOf(string file)=>File.Exists(file)?FileVersionInfo.GetVersionInfo(file).FileVersion??"?":"brak";
    async void CheckFiles(object sender,RoutedEventArgs e)=>await VerifyFiles();
    void ShowMW(MWState state,bool cached){
        mw=state;
        Job.Text=cached?"Mysterious World":"Weryfikacja MW zakończona";
        PartName.Text=cached?"Pliki gry":"Sprawdzono dane instalacji MW";
        Total.Value=Part.Value=100;TotalText.Text=PartText.Text="100%";
        Result.Text=state.Version==null?"Nieznana wersja MW. Wybierz Aktualizacje, aby zainstalować poprawkę.":
            cached?$"Mysterious World   {state.Version}":$"MW {state.Version}   •   Sprawdzono pliki ({state.Checked})";
        if(state.Differences is {Length:>0} diff)Result.Text+=$"\nZmienione lub brakujące pliki: {diff.Length}. Szczegóły w logach.";
        Result.ToolTip=string.Join("\n",(state.Differences??[]).Take(12));
    }
    async Task VerifyFiles(bool force=true){
        if(busy||launching)return;
        int generation=++scanGeneration;ResetNews();
        busy=true;ready=false;mw=null;Gate();
        bool ask=false;
        try{
            bool hadPlugin=Plugin.IsEnabled && Plugin.IsChecked==true;
            Versions.Text=$"ClassicUO   {VersionOf(Client)}     ◆     Razor Enhanced   {VersionOf(Razor)}";
            Plugin.IsEnabled=File.Exists(Razor);
            GatewayLog.Write($"RE ścieżka {Razor} obecny={Plugin.IsEnabled}");
            Plugin.IsChecked=Plugin.IsEnabled&&(!force||hadPlugin);
            Total.Value=Part.Value=0;TotalText.Text=PartText.Text="0%";PartName.Text="";Job.Text="Weryfikacja plików MW";
            if(!LooksLikeMW(root)){Result.Text="Wybierz folder gry lub zainstaluj MW.";return;}
            var saved=MWState.Load(root);
            if(!force && saved is {Checked:>0}){
                ShowMW(saved,true);GatewayLog.Write("MW odczyt manifestu "+saved.Version);
            }else{
                GatewayLog.Write("MW pełna kontrola "+root);
                var candidates=CleanInstall.Known().ToList();
                if(saved?.Version!=null && !candidates.Any(x=>x.Version==saved.Version))candidates.Insert(0,saved);
                var hashes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                var baseline=CleanInstall.Baseline(root);
                var files=candidates.SelectMany(x=>x.Files.Keys).Concat(baseline.Keys).Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(n=>new FileInfo(Path.Combine(root,n))).Where(f=>f.Exists).ToArray();
                long total=files.Sum(x=>x.Length),done=0;
                var buffer=new byte[512*1024];
                Result.Text="Sprawdzanie sum SHA-256…";
                foreach(var f in files){
                    using var input=new FileStream(f.FullName,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
                    using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    PartName.Text=f.Name;
                    while(await input.ReadAsync(buffer) is int n && n>0){
                        hash.AppendData(buffer,0,n);done+=n;
                        Part.Value=100d*input.Position/input.Length;Total.Value=100d*done/Math.Max(1,total);
                        PartText.Text=$"{(int)Part.Value}%";TotalText.Text=$"{(int)Total.Value}%";
                    }
                    hashes[Path.GetRelativePath(root,f.FullName)]=Convert.ToHexString(hash.GetHashAndReset());
                }
                var detected=candidates.FirstOrDefault(c=>c.Files.All(f=>hashes.GetValueOrDefault(f.Key)==f.Value));
                var state=new MWState(detected?.Version,detected?.Files??new(),detected?.Version==saved?.Version?saved?.PackageHash:null,saved?.BaseHash);
                if(detected!=null)foreach(var pair in detected.Files)baseline[pair.Key]=pair.Value;
                var differences=baseline.Where(x=>hashes.GetValueOrDefault(x.Key)!=x.Value).Select(x=>x.Key).ToArray();
                foreach(var name in differences)GatewayLog.Write("MW "+(hashes.ContainsKey(name)?"zmieniony ":"brak ")+name);
                state=state with{Checked=baseline.Count,Differences=differences,Backup=saved?.Backup};
                ShowMW(state,false);ask=state.Version==null;
#if !SELFTEST
                try{state.Save(root);}catch(Exception e){GatewayLog.Error("MW zapis",e);Result.Text+=" Nie zapisano manifestu.";}
#endif
            }
        }catch(Exception e){GatewayLog.Error("VERIFY",e);Result.Text="Nie udało się rozpoznać wersji MW. "+e.Message;}
        finally{ready=LooksLikeMW(root);busy=false;Gate();GatewayLog.Write("VERIFY "+Result.Text);}
#if !SELFTEST
        if(ask && IsVisible&&WindowState!=WindowState.Minimized){
            var dialog=new PanelWindow("Nieznana wersja MW","MG zachowa kopie zastępowanych modyfikacji.\nMożesz pominąć ten krok i grać."){Owner=this};
            dialog.Rows.Children.Add(new System.Windows.Controls.TextBlock{Text="Nie rozpoznano wersji plików gry.\n\nMG może pobrać i zainstalować najnowszą poprawkę MW. Sprawdź dostępne wydanie w Aktualizacjach.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10)});
            dialog.Choose();dialog.Confirm.Content="Pomiń";
            var go=new System.Windows.Controls.Button{Content="Aktualizacje",Width=175};

            dialog.Rows.Children.Add(go);
            bool open=false;go.Click+=(_,_)=>{open=true;dialog.Close();};
            dialog.ShowDialog();
            if(open){Update(this,new RoutedEventArgs());return;}
        }
        if(ready){
            if(refreshTask is {IsCompleted:false} status)await status;
            if(!closed && generation==scanGeneration && ready)_=News(generation);
        }
#endif
    }
    async void Launch(object sender,RoutedEventArgs e)=>await LaunchClient(Poll,StartClient);

    void StartClient(ProcessStartInfo info)
    {
        using var game=Process.Start(info)??throw new IOException("Nie uruchomiono ClassicUO.");
        GatewayLog.Write($"START CUO pid={game.Id} RE={Plugin.IsChecked}");
        if(!hidden)WindowState=WindowState.Minimized;
    }

    async Task LaunchClient(Func<Task> refresh,Action<ProcessStartInfo> start,bool supervised=false)
    {
        if(closed||!Play.IsEnabled||launching||busy)return;
        GatewayLog.Write("GRAJ • ponowne sprawdzenie");launching=true;Gate();
        try{
            await refresh();
            if(closed||busy||!ready||Recovery.Pending)return;
            if(diagnostic.Length>0||!current.Available||!Fresh||Environment.TickCount64-checkedAt>3000){
                if(hidden)RestoreTray();
                return;
            }
            var p=new ProcessStartInfo(Client){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Client)!};
            foreach(string a in new[]{"-ip","mw-shard.pl","-port","5001","-uopath",root,"-no_server_ping","-encryption","0","-plugins",Plugin.IsChecked==true?Razor:"","-clientversion","6.0.14.3","-reconnect","False"})p.ArgumentList.Add(a);
            if(supervised){
                p.ArgumentList.Add("-skiploginscreen");
                p.ArgumentList.Add("-autologin");
                p.ArgumentList.Add("True");
                GatewayLog.Write("NADZÓR CUO skiploginscreen autologin=True reconnect=False");
            }
            start(p);
        }catch(Exception ex){GatewayLog.Error("START CUO",ex);MessageBox.Show(ex.Message,"Nie udało się uruchomić CUO");}
        finally{launching=false;Gate();}
    }
}
