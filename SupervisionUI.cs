using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MysteriousGateway;

public partial class MainWindow
{
    long outageEpoch;
    bool counting;
    Action? restoreBars;

    PanelWindow WatchPrompt(int? slot=null){
        var w=new PanelWindow(slot.HasValue ? $"Nadzór wielu sesji • Sesja {slot}" : "Graj z nadzorem",
            slot.HasValue ? "Po wznowieniu MG wyłączy Auto Login przy zamknięciu klienta. Profil Razor Enhanced może być wspólny dla kilku sesji." : "MG nie zapisuje hasła. ClassicUO może pozostawić Auto Login włączone."){Owner=this,Height=554};
        w.Rows.Height=236;
        void Note(string label,string text){
            w.Rows.Children.Add(new TextBlock{Text=label,Foreground=Brushes.Wheat,FontWeight=FontWeights.SemiBold});
            w.Rows.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=13,Margin=new Thickness(0,3,0,12)});
        }
        Note("Automatyczne logowanie",slot.HasValue ? "Dla każdej sesji użyj innego konta i włącz Save Account w ClassicUO. MG nie zapisuje hasła. Jeśli gra nie znajdzie ostatniej postaci, może wybrać pierwszą." : "Włącz Save Account w ClassicUO. Nadzór obejmuje jednego klienta. Gra wybierze ostatnią postać. Jeśli jej nie znajdzie, może wybrać pierwszą.");
        Note("Powrót do gry","Po rozłączeniu lub zamknięciu gry masz 10 sekund na anulowanie. MG wznowi grę po potwierdzeniu dostępności MW.");
        Note("Gdy gra się zawiesi","Po 10 s bez odpowiedzi masz jeszcze 10 s na anulowanie. MG może wymusić zamknięcie gry nawet przy aktywnym połączeniu. Możesz stracić niezapisane ustawienia.");
        var parent=(StackPanel)w.Confirm.Parent;
        parent.Children.Remove(w.Confirm);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        w.Confirm.Content="Wróć";
        w.Confirm.Width=110;
        w.Confirm.IsDefault=false;
        w.Confirm.Foreground=Brushes.Bisque;
        var accept=new Button{Content="Włącz nadzór i graj",Margin=new Thickness(12,0,0,0)};
        accept.Click+=(_,_)=>w.DialogResult=true;
        buttons.Children.Add(w.Confirm);
        buttons.Children.Add(accept);
        parent.Children.Add(buttons);
        return w;
    }
    async void StartWatch(object sender,RoutedEventArgs e){
        if(watch!=null||!Play.IsEnabled||WatchPrompt().ShowDialog()!=true)return;
        await LaunchClient(Poll,info=>{_=Supervise(info);},true);
    }
    void StopWatch(object sender,RoutedEventArgs e)=>watch?.Cancel();

    void ShowSupervision(bool enabled){
        WatchButton.Visibility=enabled?Visibility.Hidden:Visibility.Visible;
        Play.Visibility=enabled?Visibility.Collapsed:Visibility.Visible;
        CancelWatch.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
        if(enabled){
            var before=(Job.Text,TotalText.Text,PartName.Text,PartText.Text,Total.Value,Part.Value);
            restoreBars=()=>{
                Job.Text=before.Item1;TotalText.Text=before.Item2;
                PartName.Text=before.Item3;PartText.Text=before.Item4;
                Total.Value=before.Item5;Part.Value=before.Item6;
            };
        }else{
            EndCountdown();
            restoreBars?.Invoke();
            restoreBars=null;
        }
    }
    bool raisedForCountdown;
    void EndCountdown(){
        counting=false;
        if(raisedForCountdown){
            raisedForCountdown=false;
            Topmost=false;
        }
        foreach(var bar in new[]{Total,Part})bar.BeginAnimation(ProgressBar.ValueProperty,null);
    }
    void WatchStatus(string message){
        EndCountdown();
        Job.Text="Nadzór ClassicUO";
        TotalText.Text="Aktywny";
        PartName.Text=message;
        PartText.Text="";
        Total.Value=100;
        Part.Value=message=="Połączenie aktywne"?100:0;
        Gate();
    }
    void BeginCountdown(bool hung){
        counting=true;
        Gate();
        // Windows can deny foreground activation. Keep the cancel button visible
        // above the game for the whole countdown even if focus stays in CUO.
        if(!Topmost){
            raisedForCountdown=true;
            Topmost=true;
        }
        SetForegroundWindow(hwnd);
        Activate();
        if(IsActive)CancelWatch.Focus();
        Job.Text=hung?"Restart zawieszonej gry za":"Wznowienie gry za";
        PartName.Text="Czas na anulowanie";
        Countdown(10000);
        var animation=new DoubleAnimation(100,0,TimeSpan.FromSeconds(10)){FillBehavior=FillBehavior.HoldEnd};
        foreach(var bar in new[]{Total,Part}){
            bar.IsIndeterminate=false;
            bar.Maximum=100;
            bar.BeginAnimation(ProgressBar.ValueProperty,animation);
        }
    }
    void Countdown(long left){
        TotalText.Text=$"{(left+999)/1000} s";
        PartText.Text=$"{(left+99)/100}%";
    }
}
