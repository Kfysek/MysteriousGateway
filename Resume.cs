using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace MysteriousGateway;

internal static partial class SessionProbe
{
    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(IntPtr table,ref int size,bool sort,int family,int tableClass,uint reserved);
    // MIB_TCPROW_OWNER_PID has six DWORD fields. Remote port is in network order.
    internal static bool Connected(int pid)
    {
        int size=0;
        for(int i=0;i<4;i++){
            int capacity=size;
            var ptr=capacity==0?IntPtr.Zero:Marshal.AllocHGlobal(capacity);
            try{
                uint result=GetExtendedTcpTable(ptr,ref size,false,2,5,0);
                if(result==122 && size>0 && size<=16777216)continue;
                if(result!=0||capacity<4)throw new IOException($"Odczyt TCP niedostępny ({result}).");
                int count=Marshal.ReadInt32(ptr);
                if(count<0||count>(capacity-4)/24)throw new IOException("Niepełna tabela TCP.");
                for(int n=0;n<count;n++){
                    int off=4+n*24;
                    if(Marshal.ReadInt32(ptr,off+20)==pid && Marshal.ReadInt32(ptr,off)==5 &&
                       Marshal.ReadByte(ptr,off+16)==(5001>>8) && Marshal.ReadByte(ptr,off+17)==(5001&255))return true;
                }
                return false;
            }finally{Marshal.FreeHGlobal(ptr);}
        }
        throw new IOException("Nie udało się potwierdzić stanu TCP.");
    }
    delegate bool Callback(IntPtr window,IntPtr data);
    [DllImport("user32.dll",SetLastError=true)] static extern bool EnumWindows(Callback callback,IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder title,int size);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder name,int size);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool PostMessage(IntPtr window,uint msg,IntPtr w,IntPtr l);
    internal static int Rank(string cls,string title){
        if(title.Contains("Razor",StringComparison.OrdinalIgnoreCase) && !cls.Equals("SDL_app",StringComparison.OrdinalIgnoreCase))return 0;
        if(cls.Equals("SDL_app",StringComparison.OrdinalIgnoreCase)||cls.Equals("SDL3_app",StringComparison.OrdinalIgnoreCase))return 2;
        if(cls.StartsWith("WindowsForms",StringComparison.OrdinalIgnoreCase)||cls=="#32770")return 0;
        return title.Contains("ClassicUO",StringComparison.OrdinalIgnoreCase)?1:0;
    }
    // Optional Windows ghost mapping. Never send messages to or terminate the owner of the ghost.
    [DllImport("user32.dll")] static extern IntPtr GhostWindowFromHungWindow(IntPtr w);
    [DllImport("user32.dll")] static extern IntPtr HungWindowFromGhostWindow(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr w);
    internal static IntPtr Ghost(IntPtr original){
        if(original==IntPtr.Zero)return IntPtr.Zero;
        try{
            var ghost=GhostWindowFromHungWindow(original);
            return ghost!=IntPtr.Zero && HungWindowFromGhostWindow(ghost)==original?ghost:IntPtr.Zero;
        }catch(EntryPointNotFoundException){return IntPtr.Zero;}
    }
    internal static async Task VerifyGone(IntPtr original,IntPtr ghost){
        if(original==IntPtr.Zero)return;
        for(int i=0;i<30 && (IsWindow(original)||(ghost!=IntPtr.Zero&&IsWindow(ghost)));i++)await Task.Delay(100);
        bool originalGone=!IsWindow(original);
        string shadow=ghost==IntPtr.Zero?"not-observed":IsWindow(ghost)?"present":"gone";
        GatewayLog.Write($"NADZÓR po zakończeniu oknoZniknęło={originalGone} ghost={shadow}");
        if(!originalGone||shadow=="present")throw new IOException("Okno nadal istnieje. Sprawdź komunikat systemowy.");
    }
    static int Identify(IntPtr w,int pid,bool log,IntPtr known=default){
        GetWindowThreadProcessId(w,out uint owner);
        if(owner!=pid||(!IsWindowVisible(w) && (known!=w||Ghost(w)==IntPtr.Zero)))return 0;
        var cls=new StringBuilder(256);
        var title=new StringBuilder(1024);
        GetClassName(w,cls,cls.Capacity);
        GetWindowText(w,title,title.Capacity);
        int rank=Rank(cls.ToString(),title.ToString());
        if(log)GatewayLog.Write($"NADZÓR okno PID={pid} SDL={rank==2} tytulCUO={rank==1} RE={title.ToString().Contains("Razor",StringComparison.OrdinalIgnoreCase)}");
        return rank;
    }
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr w);
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SendMessageTimeout(IntPtr w,uint message,IntPtr wp,IntPtr lp,uint flags,uint timeout,out IntPtr result);
    internal enum Health { OK, Dialog, NoResponse, Unknown }
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr w);
    internal static Health Inspect(int pid,out IntPtr target,IntPtr known){
        target=IntPtr.Zero;
        bool dialog=false;
        bool shadowed=known!=IntPtr.Zero && Ghost(known)!=IntPtr.Zero;
        var candidates=new List<(IntPtr w,int score)>();
        bool ok=EnumWindows((w,_)=>{
            GetWindowThreadProcessId(w,out uint owner);
            if(owner!=pid||!IsWindowVisible(w))return true;
            var cls=new StringBuilder(128);
            GetClassName(w,cls,cls.Capacity);
            if(cls.ToString()=="#32770")dialog=true;
            int rank=Identify(w,pid,false);
            if(rank>0)candidates.Add((w,rank));
            return true;
        },IntPtr.Zero);
        if(shadowed && candidates.Count==0){
            int score=Identify(known,pid,false,known);
            if(score>0)candidates.Add((known,score));
        }
        if(!ok||candidates.Count==0)return dialog?Health.Dialog:Health.Unknown;
        var best=candidates.OrderByDescending(c=>c.score).First();
        if(candidates.Count(c=>c.score==best.score)>1)return Health.Unknown;
        if(dialog||(!IsWindowEnabled(best.w) && !(shadowed&&best.w==known)))return Health.Dialog;
        if(best.score==2)target=best.w;
        var probe=SendMessageTimeout(best.w,0,IntPtr.Zero,IntPtr.Zero,0x21,400,out _);
        int error=Marshal.GetLastWin32Error();
        if(probe!=IntPtr.Zero)return Health.OK;
        if(error!=1460 && error!=0)return Health.Unknown;
        return Health.NoResponse;
    }
    internal static bool StillHung(int pid,IntPtr window)=>window!=IntPtr.Zero && Identify(window,pid,false,window)==2 && (IsWindowEnabled(window)||Ghost(window)!=IntPtr.Zero) && IsHungAppWindow(window);
    internal static void RequestClose(Process game,Func<bool>? link=null){
        int pid=game.Id;
        var windows=new List<(IntPtr handle,int rank)>();
        bool ok=EnumWindows((w,_)=>{
            int rank=Identify(w,pid,true);
            if(rank>0)windows.Add((w,rank));
            return true;
        },IntPtr.Zero);
        int error=Marshal.GetLastWin32Error();
        if(game.HasExited)return;
        if(!ok)throw new IOException($"Nie można odczytać listy okien. Błąd {error}.");
        if(windows.Count==0)throw new IOException("Nie znaleziono okna gry w procesie ClassicUO.");
        int best=windows.Max(x=>x.rank);
        var matches=windows.Where(x=>x.rank==best).ToArray();
        if(matches.Length!=1)throw new IOException($"Nie można wybrać okna gry. Pasuje {matches.Length} okien.");
        var handle=matches[0].handle;
        if(link?.Invoke()??Connected(pid))throw new IOException("Połączenie wróciło przed zamknięciem klienta.");
        if(game.HasExited)return;
        if(Identify(handle,pid,false)!=best)throw new IOException("Okno gry zmieniło się podczas sprawdzania.");
        if(!PostMessage(handle,0x0010,IntPtr.Zero,IntPtr.Zero))
            throw new IOException($"Windows odrzucił WM_CLOSE. Błąd {Marshal.GetLastWin32Error()}.");
    }
}
internal sealed class HangGuard
{
    long first,last;
    int count;
    internal IntPtr Window {get; private set;}
    internal long Duration=>last-first;
    internal bool Ready=>count>=10 && Duration>=20000;
    internal void Reset(){first=last=count=0;Window=IntPtr.Zero;}
    internal void Sample(long now,IntPtr handle,SessionProbe.Health health){
        if(handle==IntPtr.Zero||health!=SessionProbe.Health.NoResponse){Reset();return;}
        if(handle!=Window||now-last>3500){Reset();first=now;Window=handle;}
        last=now;count++;
    }
}
internal sealed class LinkState
{
    long? since;
    internal double Progress(long now)=>Armed?100:since.HasValue?Math.Clamp((now-since.Value)/50d,0,100):0;
    internal bool Armed {get;private set;}
    internal bool Lost(bool connected,long now){
        if(connected==Armed){since=null;return false;}
        since??=now;
        if(now-since<(Armed?2000:5000))return false;
        since=null;
        if(Armed)return true;
        Armed=true;
        return false;
    }
}

public partial class MainWindow
{
    CancellationTokenSource? watch;
    bool AvailableNow()=>!closed && ready && !busy && !Recovery.Pending && current.Available &&
        diagnostic.Length==0 && Fresh && Environment.TickCount64-checkedAt<=3000;
    async Task Supervise(ProcessStartInfo info){
        using var source=new CancellationTokenSource();
        watch=source;
        var token=source.Token;
        bool pluginEnabled=Plugin.IsEnabled;
        Plugin.IsEnabled=false;
        ShowSupervision(true);
        Gate();
        string end="Nadzór anulowany.";
        var attempts=new Queue<long>();
        try{

            while(true){
                token.ThrowIfCancellationRequested();

                try{CheckClosed();}catch(IOException){throw new IOException("Zamknij pozostałe okna ClassicUO i RE przed włączeniem nadzoru.");}
                if(!AvailableNow())throw new IOException("Nie potwierdzono dostępności MW.");
                using var game=Process.Start(info)??throw new IOException("Nie uruchomiono klienta.");
                AutoLoginCleanup.Watch(game, info.WorkingDirectory, message => GatewayLog.Write(message));
                long started=Environment.TickCount64;
                long Age()=>Environment.TickCount64-started;
                void Log(string text)=>GatewayLog.Write($"NADZÓR PID={game.Id} t={Age()/1000}s {text}");
                Log($"start wznowienia={attempts.Count}");
                if(!hidden)WindowState=WindowState.Minimized;
                bool Connected()=>!game.HasExited && SessionProbe.Connected(game.Id);
                var hang=new HangGuard();
                IntPtr knownWindow=IntPtr.Zero,observedGhost=IntPtr.Zero;
                bool? last=null;
                SessionProbe.Health? health=null;
                long nextProbe=0,badSince=0;
                bool warned=false;
                async Task Inspect(bool force=false){
                    if(game.HasExited||(!force&&Age()<nextProbe))return;
                    nextProbe=Age()+1000;
                    IntPtr window=IntPtr.Zero;
                    var h=await Task.Run(()=>SessionProbe.Inspect(game.Id,out window,knownWindow),token);
                    token.ThrowIfCancellationRequested();
                    if(game.HasExited)return;
                    if(h==SessionProbe.Health.OK && window!=IntPtr.Zero){knownWindow=window;observedGhost=IntPtr.Zero;}
                    if(h==SessionProbe.Health.NoResponse && window!=IntPtr.Zero){
                        var shadow=SessionProbe.Ghost(window);
                        if(shadow!=IntPtr.Zero && shadow!=observedGhost){Log("Windows ghost wykryty");observedGhost=shadow;}
                    }
                    hang.Sample(Age(),window,h);
                    if(h!=health){
                        Log($"okno={h} TCP={Connected()}");
                        health=h;
                        badSince=Age();
                        if(h==SessionProbe.Health.OK && warned){
                            warned=false;Result.Text="Okno odpowiada. Nadzór jest aktywny.";
                        }
                    }
                    if(!warned && h!=SessionProbe.Health.OK && Age()-badSince>=8000){
                        warned=true;
                        Log($"ostrzeżenie stan={h} czas={Age()-badSince}ms");
                        Result.Text=h switch{
                            SessionProbe.Health.Dialog=>"Wykryto okno dialogowe. Sprawdź komunikat klienta.",
                            SessionProbe.Health.NoResponse=>"Okno nie odpowiada. MG czeka na odzyskanie kontroli.",
                            _=>"Nie udało się rozpoznać okna. Sprawdź klienta."};
                        RestoreTray();
                    }
                }
                var state=new LinkState();
                WatchStatus("Oczekiwanie na połączenie");
                Result.Text="Nadzór • PID "+game.Id+" • połącz się w ciągu 2 minut.";
                bool restarted=false;
                while(!restarted){
                    while(!game.HasExited){
                        await Task.Delay(500,token);
                        if(game.HasExited)break;
                        bool active=Connected();

                        if(last!=active){Log($"TCP={active} uzbrojony={state.Armed}");last=active;}
                        bool was=state.Armed;
                        if(state.Lost(active,Environment.TickCount64))break;
                        if(!state.Armed){
                            Part.Value=state.Progress(Environment.TickCount64);
                            PartName.Text=active?"Przejmowanie nadzoru":"Oczekiwanie na połączenie";
                            PartText.Text=$"{Part.Value:0}%";
                        }
                        if(!was&&state.Armed){
                            Log("stabilne TCP");
                            WatchStatus("Połączenie aktywne");
                            Result.Text=$"Nadzór działa • PID {game.Id}";
                        }
                        if(state.Armed)await Inspect();
                        if(hang.Duration>=10000 && SessionProbe.StillHung(game.Id,hang.Window))break;
                        if(!state.Armed && Age()>120000)
                            throw new IOException("Brak stabilnego połączenia przez 2 minuty. Sprawdź logowanie.");
                    }
                    if(game.HasExited)Log($"wyjście kod={game.ExitCode} 0x{game.ExitCode:X8}");
                    if(!state.Armed)throw new IOException("Klient zamknięty przed potwierdzeniem połączenia.");
                    long now=Environment.TickCount64;
                    while(attempts.Count>0 && now-attempts.Peek()>600000)attempts.Dequeue();
                    if(attempts.Count>=3)throw new IOException("Limit 3 wznowień w 10 minut. Sprawdź klienta.");
                    bool liveHang=Connected();
                    string reason=game.HasExited?"Klient zamknięty":liveHang?"Klient nie odpowiada":"Utracono połączenie";
                    Log(reason+" • odliczanie 10 s");
                    Result.Text=reason+". Kliknij „Anuluj nadzór”, aby zatrzymać wznowienie.";
                    RestoreTray();
                    long start=Age(),nextCheck=start+10000;
                    BeginCountdown(liveHang);
                    var first=Poll();
                    long epoch=outageEpoch;
                    bool firstRead=true,positive=false;
                    while(true){
                        token.ThrowIfCancellationRequested();
                        if(!game.HasExited)await Inspect();
                        bool online=Connected();
                        if(!online)liveHang=false;
                        if(online && (!liveHang || hang.Duration<10000)){
                            Log("przerwano odliczanie po odzyskaniu odpowiedzi lub TCP");
                            break;
                        }
                        long left=10000-(Age()-start);
                        if(left>0){
                            Countdown(left);
                            await Task.Delay(80,token);
                            continue;
                        }
                        if(counting)WatchStatus("Sprawdzanie dostępności MW…");
                        if(!game.HasExited && health!=SessionProbe.Health.OK && !hang.Ready){
                            if(hang.Window!=IntPtr.Zero){
                                WatchStatus("Potwierdzanie zawieszenia");
                                Part.Value=Math.Min(100,hang.Duration/200d);
                                PartText.Text=$"{hang.Duration/1000} / 20 s";
                            }else{
                                WatchStatus("Oczekiwanie na okno gry");
                                Result.Text="Okno dialogowe lub niepewny stan. Nie wymuszam zamknięcia.";
                            }
                            await Task.Delay(300,token);
                            continue;
                        }
                        if(Age()<nextCheck){await Task.Delay(300,token);continue;}
                        if(firstRead){
                            await first.WaitAsync(token);
                            positive=current.Available && Fresh && diagnostic.Length==0 && epoch==outageEpoch;
                            firstRead=false;
                        }
                        await Poll().WaitAsync(token);
                        token.ThrowIfCancellationRequested();
                        bool confirmed=positive && epoch==outageEpoch && AvailableNow();
                        Log($"MW={current.State} potwierdzono={confirmed} proces={!game.HasExited}");
                        positive=AvailableNow();
                        epoch=outageEpoch;
                        nextCheck=Age()+Shard.RetryMs;
                        if(!confirmed){
                            WatchStatus("Oczekiwanie na dostępność MW");
                            Result.Text="Czekam na dwa potwierdzenia dostępności. Możesz anulować nadzór.";
                            continue;
                        }
                        if(!game.HasExited){
                            await Inspect(true);
                            token.ThrowIfCancellationRequested();
                            if(!AvailableNow()||epoch!=outageEpoch)continue;
                            if(!game.HasExited){
                                if(Connected() && (!liveHang || hang.Duration<10000))break;
                                if(health==SessionProbe.Health.OK){
                                    if(Connected())break;
                                    WatchStatus("Zamykanie klienta…");
                                    SessionProbe.RequestClose(game,Connected);
                                    Log("wysłano WM_CLOSE");
                                }else if(hang.Ready && SessionProbe.StillHung(game.Id,hang.Window)){
                                    if(!liveHang && Connected())break;
                                    token.ThrowIfCancellationRequested();
                                    if(game.HasExited||closed)continue;
                                    var lastGhost=SessionProbe.Ghost(hang.Window);
                                    if(lastGhost!=IntPtr.Zero)observedGhost=lastGhost;
                                    game.Kill(false);
                                    Log($"wymuszone zamknięcie po {hang.Duration}ms aktywneTCP={liveHang}");
                                }else{
                                    Log("brak potwierdzenia zawieszenia, bez wymuszenia");
                                    continue;
                                }
                                try{await game.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(10),token);}
                                catch(TimeoutException){throw new IOException("Klient nadal działa. Nie uruchomiono drugiej kopii.");}
                                Log($"zamknięty kod={game.ExitCode}");
                                if(hang.Ready)await SessionProbe.VerifyGone(hang.Window,observedGhost);
                                await Poll().WaitAsync(token);
                                token.ThrowIfCancellationRequested();
                            }
                        }
                        if(epoch==outageEpoch && game.HasExited && AvailableNow()){
                            attempts.Enqueue(Environment.TickCount64);
                            Log("wznowienie zatwierdzone");
                            restarted=true;
                            break;
                        }
                        positive=false;
                    }
                    if(!restarted){
                        Log("pozostawiam klienta, kontynuuję nadzór");
                        WatchStatus("Połączenie aktywne");
                        Result.Text="Nadzór działa dalej.";
                        hang.Reset();last=true;
                    }
                }
            }
        }catch(OperationCanceledException) when(token.IsCancellationRequested){GatewayLog.Write("NADZÓR anulowano");}
        catch(Exception ex){GatewayLog.Error("NADZÓR",ex);end=ex.Message;if(!closed)RestoreTray();}
        finally{
            watch=null;
            GatewayLog.Write("NADZÓR stop");
            if(!closed){
                ShowSupervision(false);
                Plugin.IsEnabled=pluginEnabled;

                Result.Text=end;
                Gate();
            }
        }
    }
}
