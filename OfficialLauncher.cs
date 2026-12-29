using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace MysteriousGateway;

public partial class MainWindow
{
    async void InstallOfficialLauncher()
    {
        if(busy||launching)return;
        var pick=new OpenFolderDialog{Title="Wybierz folder, w którym MG utworzy katalog ClassicUOLauncher"};
        if(pick.ShowDialog(this)!=true)return;
        var target=Path.Combine(pick.FolderName,"ClassicUOLauncher");
        if(Directory.Exists(target)||File.Exists(target)){
            MessageBox.Show(this,"Katalog już istnieje. Wybierz inne miejsce.\n"+target,"ClassicUOLauncher");
            return;
        }
        var panel=new PanelWindow("ClassicUO Launcher","Źródło: github.com/ClassicUO/deploy • Windows x64"){Owner=this};
        var label=new TextBlock{Text="Pobieranie…",TextWrapping=TextWrapping.Wrap};
        var bar=new ProgressBar{Height=18,Margin=new Thickness(0,10,0,10),IsIndeterminate=true};
        panel.Rows.Children.Add(label);
        panel.Rows.Children.Add(bar);
        using var limit=new CancellationTokenSource(TimeSpan.FromMinutes(10));
        var token=limit.Token;
        panel.Confirm.Content="Anuluj";
        void Cancel(object? sender,EventArgs args)=>limit.Cancel();
        panel.Closed+=Cancel;
        panel.Show();
        busy=true;
        Gate();
        string zip=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".zip");
        try{
            using var http=new HttpClient(new HttpLog(new HttpClientHandler())){Timeout=TimeSpan.FromSeconds(30)};
            using var res=await Feed.Get(http,"ClassicUOLauncher",LauncherPackage.Url,token);
            if(res.RequestMessage?.RequestUri?.Scheme!="https")throw new InvalidDataException("Wymagane HTTPS.");
            long total=res.Content.Headers.ContentLength??0;
            bar.IsIndeterminate=total<=0;
            await using var input=await res.Content.ReadAsStreamAsync(token);
            await using(var output=new FileStream(zip,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true)){
                var buffer=new byte[131072];
                while(await Safety.Read(input,buffer,token) is int n && n>0){
                    if(output.Position+n>256L*1024*1024)throw new InvalidDataException("Zbyt duże archiwum.");
                    await output.WriteAsync(buffer.AsMemory(0,n),token);
                    label.Text=$"Pobieranie… {output.Position/1048576d:F1} MB";
                    if(total>0)bar.Value=100d*output.Position/total;
                }
            }
            label.Text="Rozpakowywanie…";
            bar.IsIndeterminate=true;
            await Task.Run(()=>LauncherPackage.Install(zip,target,token),token);
            label.Text="Zainstalowano ClassicUOLauncher.exe w folderze\n"+target;
            bar.IsIndeterminate=false;
            bar.Value=100;
            var open=new Button{Content="Otwórz folder"};
            open.Click+=(_,_)=>{
                try{Process.Start(new ProcessStartInfo(target){UseShellExecute=true});}
                catch(Exception e){MessageBox.Show(panel,e.Message);}
            };
            panel.Rows.Children.Add(open);
        }catch(Exception e){
            GatewayLog.Error("ClassicUOLauncher",e);
            if(panel.IsVisible){
                bar.Visibility=Visibility.Collapsed;
                label.Text="Nie udało się zainstalować launchera.\n"+e.Message;
            }
        }finally{
            panel.Closed-=Cancel;
            try{File.Delete(zip);}catch(Exception e){GatewayLog.Error("Usuwanie ZIP",e);}
            panel.Confirm.Content="Zamknij";
            busy=false;
            Gate();
        }
    }
}
