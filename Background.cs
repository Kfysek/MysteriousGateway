using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Drawing=System.Drawing;

namespace MysteriousGateway;

internal sealed class ReturnAlert
{
    bool waiting;
    public bool Observe(string state,bool minimized){
        if(state is "Niedostępny" or "Uruchamianie")waiting=true;
        if(state!="Dostępny")return false;
        bool notify=waiting&&minimized;
        waiting=false;
        return notify;
    }
}

public partial class MainWindow
{
    readonly ReturnAlert alert=new();
    const int Callback=0x8000+81;
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct NotifyData{
        public int Size; public IntPtr Window; public int Id,Flags,Message; public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Tip;
        public int State,Mask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string Info;
        public int Timeout;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string Title;
        public int InfoFlags; public Guid Guid; public IntPtr BalloonIcon;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,EntryPoint="Shell_NotifyIconW",ExactSpelling=true)]
    static extern bool Notify(int command,ref NotifyData data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr window);
    readonly int taskbar=RegisterWindowMessage("TaskbarCreated");
    IntPtr hwnd;
    NotifyData Data()=>new(){Size=Marshal.SizeOf<NotifyData>(),Window=hwnd,Id=1,Message=Callback,Flags=7,Tip=$"MW • {current.State} • Gracze online: {current.Count}",Icon=badge?.Handle??IntPtr.Zero,Info="",Title=""};
    void RemoveTray(){
        if(hwnd==IntPtr.Zero)return;
        var data=Data();Notify(2,ref data);
    }
    IntPtr TrayMessage(IntPtr handle,int message,IntPtr wp,IntPtr lp,ref bool handled){
        if(!hidden||closed)return IntPtr.Zero;
        if(message==taskbar&&taskbar!=0){
            var data=Data();if(!Notify(0,ref data))Dispatcher.BeginInvoke(RestoreTray);
        }else if(message==Callback){
            handled=true;
            switch(lp.ToInt32()&0xffff){
                case 0x202:case 0x405:case 0x400:case 0x401:Dispatcher.BeginInvoke(RestoreTray);break;
                case 0x205:
                    SetForegroundWindow(hwnd);
                    var menu=new System.Windows.Controls.ContextMenu();
                    var open=new System.Windows.Controls.MenuItem{Header="Otwórz Mysterious Gateway"};
                    open.Click+=(_,_)=>RestoreTray();menu.Items.Add(open);
                    var play=new System.Windows.Controls.MenuItem{Header="Graj"};
                    play.SetBinding(IsEnabledProperty,new System.Windows.Data.Binding("IsEnabled"){Source=Play});
                    play.Click+=Launch;
                    menu.Items.Add(play);
                    var exit=new System.Windows.Controls.MenuItem{Header="Zamknij"};
                    exit.Click+=(_,_)=>{RestoreTray();Close();};menu.Items.Add(exit);
                    menu.IsOpen=true;
                    break;
            }
        }
        return IntPtr.Zero;
    }
    Drawing.Icon? badge;
    WindowState restoreTo=WindowState.Normal;
    bool hidden,closed;
    static string Quiet=>Path.Combine(Path.GetDirectoryName(Pref)!,"silent.flag");
    void SoundOption(PanelWindow w){
        var box=new System.Windows.Controls.CheckBox{Content="Dźwięk powiadomienia o dostępności MW",IsChecked=!File.Exists(Quiet),
            Foreground=Brushes.Wheat,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,10,0,0)};
        box.Click+=(_,_)=>{
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(Quiet)!);
                if(box.IsChecked==true)File.Delete(Quiet);else File.WriteAllText(Quiet,"1");
            }catch(Exception e){box.IsChecked=!File.Exists(Quiet);GatewayLog.Error("Dźwięk",e);MessageBox.Show(w,"Nie udało się zapisać ustawienia.");}
        };
        w.Rows.Children.Add(box);
    }
    void SetupTray(){
        SourceInitialized+=(_,_)=>{
            hwnd=new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hwnd)?.AddHook(TrayMessage);
        };
        StateChanged+=(_,_)=>{
            if(WindowState!=WindowState.Minimized){restoreTo=WindowState;return;}
            if(hidden||closed)return;
            try{
                SetBadge();
                var data=Data();
                if(!Notify(0,ref data))throw new IOException("Zasobnik systemowy jest niedostępny.");
                hidden=true;Hide();
            }catch(Exception e){GatewayLog.Error("Tray",e);RestoreTray();}
        };
        Closed+=(_,_)=>{closed=true;RemoveTray();badge?.Dispose();};
    }
    void RestoreTray(){
        if(closed)return;
        hidden=false;RemoveTray();Show();WindowState=restoreTo;
        SetForegroundWindow(hwnd);
        Activate();
        if(!IsActive)Dispatcher.InvokeAsync(()=>{
            if(!closed && !hidden && !IsActive){
                bool previous=Topmost;
                try{Topmost=true;Activate();}
                finally{Topmost=previous;}
            }
        },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);
    static Drawing.Icon StatusIcon(string state){
        using var resource=Application.GetResourceStream(new Uri("pack://application:,,,/Gateway.ico")).Stream;
        using var icon=new Drawing.Icon(resource,32,32);
        using var bitmap=icon.ToBitmap();
        using(var g=Drawing.Graphics.FromImage(bitmap)){
            g.SmoothingMode=Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var color=state switch{"Dostępny"=>Drawing.Color.LimeGreen,"Uruchamianie"=>Drawing.Color.Gold,"Niedostępny"=>Drawing.Color.DarkOrange,_=>Drawing.Color.Silver};
            using var brush=new Drawing.SolidBrush(color);
            g.FillEllipse(Drawing.Brushes.Black,16,16,16,16);
            g.FillEllipse(brush,18,18,12,12);
        }
        var handle=bitmap.GetHicon();
        try{using var temp=Drawing.Icon.FromHandle(handle);return (Drawing.Icon)temp.Clone();}
        finally{DestroyIcon(handle);}
    }
    void SetBadge(){
        var next=StatusIcon(current.State);badge?.Dispose();badge=next;
    }
    void TrayStatus(){
        if(closed)return;
        bool notify=alert.Observe(current.State,hidden);
        if(!hidden)return;
        try{
            SetBadge();var data=Data();
            if(notify){
                data.Flags|=16;data.Timeout=7000;
                data.InfoFlags=1|(File.Exists(Quiet)?16:0);
                data.Title="Mysterious World jest dostępny";
                data.Info=$"Gracze online: {current.Count}. Kliknij, aby otworzyć launcher.";
            }
            if(!Notify(1,ref data)&&!Notify(0,ref data))RestoreTray();
        }catch(Exception e){GatewayLog.Error("Powiadomienie",e);RestoreTray();}
    }
    void ResetNews(){
        Updates.Content="Aktualizacje";Updates.ToolTip=null;
        Updates.ClearValue(System.Windows.Controls.Control.ForegroundProperty);
    }
    async Task News(int generation,Func<Task<ReleaseInfo>>? testMW=null,Func<Task<ReleaseInfo>>? testCUO=null,Func<Task<ReleaseInfo>>? testRE=null){
        var labels=new List<string>();
        var missing=new List<string>();
        async Task Probe(string name,Func<Task<ReleaseInfo>> request){
            try{
                var info=await request();
                if(info.Package!=null)labels.Add(name+(info.Manifest!=null&&info.Version==VersionOf(Client)?" • naprawa":" • "+info.Version));
            }catch(Exception e){missing.Add(name);GatewayLog.Error("Wersja "+name,e);}
        }
        var tasks=new List<Task>{Probe("MW",testMW??LatestMW),Probe("ClassicUO",testCUO??LatestCUO)};
        if(testRE!=null||File.Exists(Razor))tasks.Add(Probe("Razor Enhanced",testRE??LatestRE));
        await Task.WhenAll(tasks);
        if(generation!=scanGeneration||closed)return;
        ResetNews();
        if(labels.Count>0){
            Updates.Content=$"Aktualizacje ({labels.Count})";
            Updates.Foreground=Brushes.Gold;
        }
        if(missing.Count>0)labels.Add("Nie udało się sprawdzić: "+string.Join(", ",missing));
        Updates.ToolTip=labels.Count==0?"Wszystkie składniki aktualne":string.Join("\n",labels);
    }
}
