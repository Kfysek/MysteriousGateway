using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MysteriousGateway;

internal static partial class SessionProbe
{
    internal static string Character(int pid){
        var game=new List<string>();
        var razor=new List<string>();
        if(!EnumWindows((window,_)=>{
            GetWindowThreadProcessId(window,out var owner);
            if(owner!=pid)return true;
            var text=new StringBuilder(512);
            GetWindowText(window,text,text.Capacity);
            var title=text.ToString();
            var cls=new StringBuilder(128);
            GetClassName(window,cls,cls.Capacity);
            if(title.Contains("Enhanced Razor",StringComparison.OrdinalIgnoreCase))
                razor.Add(Regex.Match(title,@"^(.+?) \(.+?\) - Enhanced Razor\b",RegexOptions.IgnoreCase).Groups[1].Value.Trim());
            else if(Rank(cls.ToString(),title)==2)
                game.Add(Regex.Match(title,@"^(.+?) - ClassicUO(?: \[dev\])? - \d",RegexOptions.IgnoreCase).Groups[1].Value.Trim());
            return true;
        },0))return "";
        return SlotRules.Match(game,razor);
    }
}

public partial class MainWindow
{
    sealed class Slot(int id)
    {
        public readonly int Id=id;
        public readonly TextBlock Title=new(){Foreground=Brushes.Wheat,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
        public readonly TextBlock State=new(){Foreground=Brushes.Bisque,FontSize=12,Text="Wolna sesja",TextTrimming=TextTrimming.CharacterEllipsis};
        public readonly Button Action=new(){Content="Uruchom",Width=96,Height=31,Padding=new Thickness(4,2,4,2),FontSize=13};
        public readonly ProgressBar Bar=new(){Height=10,Margin=new Thickness(0,3,0,5),Foreground=Brushes.MediumSeaGreen};
        public CancellationTokenSource? Stop;
        public Process? Game;
        public Thread? Cleanup;
        public string Name="";
        public string Path="";
        public long Due;
        public int Generation;
        public void Show(string state,double value=0){
            Title.Text=$"{Id:00}    "+(Name.Length==0?"ClassicUO":Name);
            State.Text=state;State.ToolTip=state;
            Bar.Value=Math.Clamp(value,0,100);
            Bar.Foreground=Due>0?Brushes.OrangeRed:value<100?Brushes.Goldenrod:Brushes.MediumSeaGreen;
        }
    }
    readonly Slot[] slots=Enumerable.Range(1,5).Select(id=>new Slot(id)).ToArray();
    readonly SemaphoreSlim slotQueue=new(1,1);
    static long Clock=>Environment.TickCount64;
    void BuildSlots(){
        foreach(var s in slots){
            var box=new StackPanel{Height=55};
            var line=new DockPanel();
            DockPanel.SetDock(s.Action,Dock.Right);line.Children.Add(s.Action);
            var labels=new StackPanel();labels.Children.Add(s.Title);labels.Children.Add(s.State);
            line.Children.Add(labels);box.Children.Add(line);box.Children.Add(s.Bar);
            SlotList.Children.Add(box);
            s.Show("Osobne konto CUO");
            s.Action.Click+=async(_,_)=>{
                if(s.Stop!=null){s.Stop.Cancel();return;}
                if(!CanStartSlot()||s.Game is {HasExited:false}||s.Cleanup?.IsAlive==true)return;
                if(WatchPrompt(s.Id).ShowDialog()!=true||!CanStartSlot()||s.Stop!=null)return;
                await RunSlot(s);
            };
        }
    }
    void ToggleSlots(object sender,RoutedEventArgs e){
        bool show=SlotPanel.Visibility!=Visibility.Visible;
        SlotPanel.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        BrandPanel.Visibility=show?Visibility.Collapsed:Visibility.Visible;
    }
    bool CanStartSlot()=>!closed&&watch==null&&!busy&&!launching&&ready&&setup==null&&!Recovery.Pending&&DisplayCurrent&&current.Available&&diagnostic.Length==0&&Plugin.IsEnabled;
    void GateSlots(){
        MultiButton.IsEnabled=watch==null;
        int n=slots.Count(s=>s.Stop!=null);
        MultiButton.Content=n==0?"Nadzór wielu sesji  •  1–5":$"Pokaż sesje   •   {n}/5";
        foreach(var s in slots){
            bool active=s.Stop!=null;
            s.Action.Content=active?"Anuluj":"Uruchom";
            s.Action.IsEnabled=active?!s.Stop!.IsCancellationRequested:CanStartSlot()&&s.Game is not {HasExited:false}&&s.Cleanup?.IsAlive!=true;
            s.Action.ToolTip=active?"Zatrzymaj nadzór, zostaw grę otwartą":"Wymaga dostępnego MW i zainstalowanego RE";
        }
    }
    void StopSlots(){foreach(var s in slots)s.Stop?.Cancel();}
    void RaiseSlots(){
        if(closed)return;
        SlotPanel.Visibility=Visibility.Visible;BrandPanel.Visibility=Visibility.Collapsed;
        RestoreTray();Topmost=true;Activate();
    }
    void ClearDue(Slot s){
        s.Due=0;
        if(!closed&&slots.All(x=>x.Due==0)&&!counting)Topmost=false;
    }
    static string SlotPath(int id){
        string home=Path.GetDirectoryName(Pref)!;
        string old=Path.Combine(home,"TestCUO-01",$"slot-{id}.json");
        if(File.Exists(old))return old;
        return Path.Combine(home,"Sessions",$"slot-{id}.json");
    }
    void CheckSessions(){
        foreach(string exe in new[]{"ClassicUO","TwoCUO","Storm3","ResumePair"}){
            foreach(var p in Process.GetProcessesByName(exe))using(p){
                if(exe!="ClassicUO"||!slots.Any(s=>s.Game is {HasExited:false} g&&g.Id==p.Id))
                    throw new IOException("Zamknij zewnętrzne CUO i testery.");
            }
        }
    }
    async Task FreshSlotStatus(Slot s,bool resume,CancellationToken ct){
        long epoch=outageEpoch;
        int hits=0;
        do{
            s.Show(resume?$"Czekam na MW • potwierdzenie {hits+1}/2":"Potwierdzam dostępność MW");
            await Poll().WaitAsync(ct);ct.ThrowIfCancellationRequested();
            if(epoch!=outageEpoch){hits=0;epoch=outageEpoch;}
            if(AvailableNow()){
                if(!resume||++hits>=2)return;
            }else{
                hits=0;
                if(!resume)throw new IOException("Nie potwierdzono MW.");
            }
            await Task.Delay(hits==0?Shard.RetryMs:5000,ct);
        }while(true);
    }
    async Task StartSlot(Slot s,bool resume,CancellationToken ct){
        await FreshSlotStatus(s,resume,ct);
        ct.ThrowIfCancellationRequested();
        CheckSessions();
        if(resume&&closingSlots.Pending){
            while(closingSlots.Pending)await Task.Delay(200,ct);
            await FreshSlotStatus(s,true,ct);
        }
        if(!File.Exists(Razor)||!AvailableNow())throw new IOException("Sprawdź RE i status MW.");
        if(!File.Exists(s.Path)){
            if(resume)throw new IOException("Brak konfiguracji konta.");
            Directory.CreateDirectory(Path.GetDirectoryName(s.Path)!);
            using var file=new FileStream(s.Path,FileMode.CreateNew,FileAccess.Write);
            file.Write("{}"u8);
        }
        var info=new ProcessStartInfo(Client){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Client)!};
        foreach(var arg in SlotRules.Args(s.Path,root,Razor,resume))info.ArgumentList.Add(arg);
        var game=Process.Start(info)??throw new IOException("Błąd startu CUO.");
        s.Game=game;s.Generation++;
        GatewayLog.Write($"SESJA {s.Id} start {s.Generation} PID={game.Id} auto={resume}");
        if(resume)s.Cleanup=AutoLoginCleanup.Watch(game,info.WorkingDirectory,m=>GatewayLog.Write($"SESJA {s.Id} {m}"),s.Path);
        string previous=s.Name;
        long since=0,start=Clock;
        string candidate="";
        while(Clock-start<120000){
            await Task.Delay(350,ct);
            if(game.HasExited)throw new IOException("Zamknięto przed zalogowaniem.");
            var n=SessionProbe.Connected(game.Id)?SessionProbe.Character(game.Id):"";
            if(n!=candidate||n==""){since=Clock;candidate=n;}
            if(n==""){s.Show(resume?"Wznawiam • czekam na postać":"Zaloguj się • włącz Save Account");continue;}
            if(since==0)since=Clock;
            s.Show($"Przejmowanie nadzoru • {n}",(Clock-since)/50d);
            if(Clock-since<5000)continue;
            if(resume&&n!=previous)throw new IOException("Inna postać po wznowieniu. Sprawdź CUO.");
            s.Name=n;
            if(slots.Any(x=>x!=s&&x.Stop!=null&&x.Name==n))throw new IOException("Ta postać ma już nadzór.");
            s.Show("Nadzór aktywny",100);
            return;
        }
        throw new IOException("Brak potwierdzenia postaci przez 2 min.");
    }
    readonly SemaphoreSlim closeQueue=new(1,1);
    readonly SlotOrder closingSlots=new();
    readonly SlotOrder returns=new();
    async Task<bool> WaitLoss(Slot s,CancellationToken ct){
        var game=s.Game!;
        long lost=0,probe=0;
        var hang=new HangGuard();
        IntPtr known=0;
        async Task Inspect(){
            if(game.HasExited||Clock<probe)return;
            probe=Clock+1000;
            IntPtr w=0;
            var state=await Task.Run(()=>SessionProbe.Inspect(game.Id,out w,known),ct);
            ct.ThrowIfCancellationRequested();
            if(state==SessionProbe.Health.OK&&w!=0)known=w;
            hang.Sample(Clock,w,state);
        }
        bool Connected()=>!game.HasExited&&SessionProbe.Connected(game.Id);
        while(true){
            await Task.Delay(350,ct);
            if(!game.HasExited){
                await Inspect();
                bool up=Connected();
                if(up)lost=0;else if(lost==0)lost=Clock;
                if((up||Clock-lost<2000)&&hang.Duration<10000){
                    if(up&&hang.Duration==0){
                        var n=SessionProbe.Character(game.Id);
                        if(n!=""&&n!=s.Name)s.Name=n;
                    }
                    s.Show(!up?"Sprawdzam połączenie":hang.Duration>0?"Okno nie odpowiada":"Nadzór aktywny",100);
                    continue;
                }
            }
            closingSlots.Add(s.Id,Clock);
            s.Due=Clock+10000;RaiseSlots();
            bool wasHung=hang.Duration>=10000;
            bool recovered=false;
            while(Clock<s.Due){
                await Inspect();
                if(Connected()&&(!wasHung||hang.Duration==0)){recovered=true;break;}
                long left=Math.Max(0,s.Due-Clock);
                s.Show($"Wznowienie za {(left+999)/1000} s • możesz anulować",left/100d);
                await Task.Delay(125,ct);
            }
            ClearDue(s);
            if(recovered){closingSlots.Remove(s.Id);continue;}
            s.Show("Kolejka zamykania");
            while(!closingSlots.First(s.Id))await Task.Delay(150,ct);
            await closeQueue.WaitAsync(ct);
            try{
                ct.ThrowIfCancellationRequested();
                if(!game.HasExited){
                    if(Connected()&&!wasHung)continue;
                    if(wasHung){
                        while(!game.HasExited&&hang.Duration>0&&!hang.Ready){
                            await Task.Delay(300,ct);await Inspect();
                        }
                        if(!game.HasExited){
                            if(!hang.Ready||!SessionProbe.StillHung(game.Id,hang.Window))continue;
                            var ghost=SessionProbe.Ghost(hang.Window);
                            game.Kill(false);
                            await game.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
                            await SessionProbe.VerifyGone(hang.Window,ghost);
                        }
                    }else if(!game.HasExited)SessionProbe.RequestClose(game,Connected);
                }
                s.Show("Czekam na zapis profilu RE");
                await game.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
                await Task.Delay(1200);
                if(s.Cleanup is Thread worker)await Task.Run(()=>worker.Join());
                s.Cleanup=null;
                s.Game=null;game.Dispose();
                returns.Add(s.Id,Clock);
                return true;
            }finally{closingSlots.Remove(s.Id);closeQueue.Release();}
        }
    }
    async Task ReleaseAfterExit(Slot s,Process p,int generation){
        try{
            await p.WaitForExitAsync();
            if(s.Generation==generation&&s.Cleanup is Thread worker)await Task.Run(()=>worker.Join());
            if(s.Generation==generation&&s.Game==p){s.Game=null;s.Cleanup=null;}
            p.Dispose();if(!closed)Gate();
        }catch(Exception e){GatewayLog.Error("Slot exit",e);}
    }
    async Task RunSlot(Slot s){
        using var source=new CancellationTokenSource();
        var ct=source.Token;
        s.Stop=source;s.Name="";s.Path=SlotPath(s.Id);Gate();
        s.Show("Przygotowanie sesji");
        string end="Nadzór anulowany";
        var attempts=new Queue<long>();
        try{
            bool resume=false;
            while(true){
                s.Show("Kolejka logowania");
                while(closingSlots.Pending||(resume&&!returns.First(s.Id))||(!resume&&returns.Pending))
                    await Task.Delay(200,ct);
                await slotQueue.WaitAsync(ct);
                try{
                    if(resume){
                        while(attempts.Count>0&&Clock-attempts.Peek()>=600000)attempts.Dequeue();
                        if(attempts.Count>=3)throw new IOException("Limit 3 wznowień w 10 minut.");
                        attempts.Enqueue(Clock);
                    }
                    await StartSlot(s,resume,ct);
                }finally{returns.Remove(s.Id);slotQueue.Release();}
                resume=await WaitLoss(s,ct);
            }
        }catch(OperationCanceledException){}
        catch(Exception e){
            end=e.Message;GatewayLog.Error($"SESJA {s.Id}",e);
            if(!closed){RestoreTray();BrandPanel.Visibility=Visibility.Collapsed;SlotPanel.Visibility=Visibility.Visible;}
        }finally{
            ClearDue(s);
            closingSlots.Remove(s.Id);returns.Remove(s.Id);
            s.Stop=null;s.Show(end);
            if(s.Game is Process p){
                int generation=s.Generation;
                _=ReleaseAfterExit(s,p,generation);
            }
            GatewayLog.Write($"SESJA {s.Id} stop");
            if(!closed)Gate();
        }
    }
}
