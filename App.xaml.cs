using System.Configuration;
using System.Data;
using System.Windows;

namespace MysteriousGateway;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{

    static readonly Mutex Instance=new(false,@"Local\MysteriousGateway-KFY-v1");
    public App(){
#if !SELFTEST
        bool acquired;
        try{acquired=Instance.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
        if(!acquired){
            MessageBox.Show("Mysterious Gateway jest już uruchomiony.","Mysterious Gateway");
            Environment.Exit(0);
        }
#endif
        GatewayLog.Start();
#if !SELFTEST
        try{
            if(Recovery.Pending){
                global::MysteriousGateway.MainWindow.CheckClosed();
                Recovery.Restore();
                MessageBox.Show("Przywrócono pliki po przerwaniu operacji. Uruchom weryfikację w Narzędziach.","Mysterious Gateway");
            }
        }catch(Exception e){
            GatewayLog.Error("Odzyskiwanie",e);
            MessageBox.Show("Nie udało się dokończyć odzyskiwania. Zamknij grę i RE, sprawdź dostęp do dysku i ponownie uruchom MG.\n"+e.Message,"Mysterious Gateway");
            Environment.Exit(1);
        }
#endif
        DispatcherUnhandledException+=(_,e)=>GatewayLog.Error("UI",e.Exception);
        AppDomain.CurrentDomain.UnhandledException+=(_,e)=>{if(e.ExceptionObject is Exception ex)GatewayLog.Error("CRASH",ex);};
        Exit+=(_,e)=>GatewayLog.Write($"EXIT {e.ApplicationExitCode}");
    }
#if INSTALLTEST
    protected override void OnStartup(StartupEventArgs e)
    {
        string log="install-test.log";
        try{
            int last=-1;
            var options=new CleanInstall.Options(System.IO.Path.GetFullPath("../MG-Test"),true,false,false,false,System.IO.Path.GetFullPath("../MG-OfflineCache"));
            var path=CleanInstall.Run(options,p=>{int n=(int)p.Total;if(last!=n){last=n;System.IO.File.AppendAllText(log,$"{n} {p.Task} {p.File}\n");}},default).GetAwaiter().GetResult();
            System.IO.File.AppendAllText(log,"SUCCESS "+path);
            System.Environment.Exit(0);
        }catch(Exception ex){System.IO.File.AppendAllText(log,ex.ToString());System.Environment.Exit(1);}
    }
#endif
}
