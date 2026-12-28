using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace MysteriousGateway;
public partial class MainWindow
{
    CancellationTokenSource? setup;
    async void Install(object sender,RoutedEventArgs e)
    {
        if(setup!=null){setup.Cancel();return;}
        if(busy||launching)return;
        bool exists=LooksLikeMW(root),add=false;
        if(exists){
            var menu=new PanelWindow("Instalacja","Profile, ustawienia i skrypty pozostaną na miejscu.\nZamknij grę i Razor Enhanced przed rozpoczęciem."){Owner=this,Height=550};
            menu.Rows.Height=230;
            int mode=0;
            void Choice(string label,string hint,int value){
                var button=new Button{Content=label,Width=310,Margin=new Thickness(0,3,0,2)};
                button.Click+=(_,_)=>{mode=value;menu.Close();};
                menu.Rows.Children.Add(button);
                menu.Rows.Children.Add(new TextBlock{Text=hint,HorizontalAlignment=HorizontalAlignment.Center,Foreground=Brushes.Wheat,FontSize=12,Margin=new Thickness(0,0,0,6)});
            }
            Choice("Doinstaluj","Dodaj brakujące składniki do obecnej gry",1);
            Choice("Reinstaluj","Ponownie zainstaluj grę w tym samym folderze",2);
            Choice("Instaluj w innym folderze","Utwórz osobną instalację bez zmiany poprzedniej",3);
            menu.ShowDialog();if(mode==0)return;
            add=mode==1;
            if(mode==3)exists=false;
        }
        string action=add?"Doinstaluj":exists?"Reinstaluj":"Zainstaluj";
        var panel=new PanelWindow(action,exists?root:"Wybierz folder nadrzędny. MG utworzy w nim katalog Mysterious World."){Owner=this,Height=544};
        panel.Rows.Height=224;
        CheckBox Option(string label,bool value=false,bool fixedValue=false){
            var box=new CheckBox{Content=label,IsChecked=value,IsEnabled=!fixedValue,Foreground=Brushes.Wheat,Margin=new Thickness(12,4,0,4)};
            panel.Rows.Children.Add(box);return box;
        }
        Option("Mysterious World",true,true);Option("ClassicUO",true,true);
        bool hasOld=exists&&File.Exists(Path.Combine(root,"client.exe"));
        bool hasRE=exists&&File.Exists(Razor);
        bool hasMap=exists&&File.Exists(Path.Combine(root,@"UO-AutoMap\uoam.exe"));
        bool hasEasy=exists&&File.Exists(Path.Combine(root,@"EasyUO\EUOX.exe"));
        var razor=Option("Razor Enhanced",hasRE);
        razor.ToolTip="Zalecany asystent do gry";
        var old=Option("Stary klient Ultima Online",hasOld);
        var map=Option("UO AutoMap (wymaga starego klienta)",hasMap);
        var easy=Option("EasyUO",hasEasy);

        var copy=exists&&!add?Option("Dodatkowa kopia profili i skryptów w MG-Backup",true):null;
        var cancel=new Button{Content="Anuluj",Width=175,Margin=new Thickness(0,5,0,0)};
        cancel.Click+=(_,_)=>panel.Close();panel.Rows.Children.Add(cancel);
        panel.Choose();panel.Confirm.Content=action;
        void Sync(){
            panel.Confirm.IsEnabled=!add||razor.IsChecked==true&&!hasRE||old.IsChecked==true&&!hasOld||map.IsChecked==true&&!hasMap||easy.IsChecked==true&&!hasEasy;
            if(add)panel.Note.Text=hasOld&&hasMap&&hasRE&&hasEasy?"Wszystkie składniki są już zainstalowane.":"Dodane zostaną tylko brakujące składniki. Odznaczenie nie usuwa już zainstalowanych dodatków.";
        }
        map.Checked+=(_,_)=>old.IsChecked=true;
        old.Unchecked+=(_,_)=>map.IsChecked=false;
        if(map.IsChecked==true)old.IsChecked=true;
        foreach(var c in new[]{razor,old,map,easy}){c.Checked+=(_,_)=>Sync();c.Unchecked+=(_,_)=>Sync();}
        Sync();
        if(panel.ShowDialog()!=true)return;
        string parent=root;
        if(!exists){
            var pick=new OpenFolderDialog{Title="Wybierz folder nadrzędny dla Mysterious World"};
            if(pick.ShowDialog(this)!=true)return;
            parent=pick.FolderName;
            string target=Path.Combine(parent,"Mysterious World");
            if(Directory.Exists(target)||File.Exists(target)||Under(target,Path.TrimEndingDirectorySeparator(root))){
                MessageBox.Show(this,"Wybierz inny folder nadrzędny poza obecną grą. Katalog docelowy musi być nowy.\n"+target);
                return;
            }
        }
        bool snapshot=copy?.IsChecked==true;
        var options=new CleanInstall.Options(parent,razor.IsChecked==true&&(!add||!hasRE),old.IsChecked==true&&(!add||!hasOld),map.IsChecked==true&&(!add||!hasMap),easy.IsChecked==true&&(!add||!hasEasy),OnlineOnly:exists&&!add,AddOnly:add);
        string dest=exists?root:Path.Combine(parent,"Mysterious World");
        if(CleanInstall.NeedsBaseDownload(options)){
            var question=new PanelWindow("Pobranie dodatków","Po rozpakowaniu MG usunie pobraną paczkę. Zachowa około 4 MB dodatków na przyszłość."){Owner=this};
            question.Rows.Children.Add(new TextBlock{Text="Brak lokalnej kopii wybranych dodatków. MG musi pobrać pełną paczkę MW 8.0.1 (około 800 MB).",TextWrapping=TextWrapping.Wrap,Height=88});
            var skip=new Button{Content="Anuluj",Width=175};skip.Click+=(_,_)=>question.Close();question.Rows.Children.Add(skip);
            question.Choose();question.Confirm.Content="Pobierz";question.Confirm.IsDefault=false;skip.IsDefault=true;
            if(question.ShowDialog()!=true)return;
        }
        if(exists&&!add){
            var confirm=new PanelWindow("Potwierdź reinstalację","Własne profile i skrypty pozostaną w grze. Pominięte dodatki pozostaną bez zmian."){Owner=this};
            confirm.Rows.Children.Add(new TextBlock{Text="MG pobierze wybrane składniki od nowa i zastąpi pliki w folderze\n"+dest+"\n\n"+(snapshot?"Dodatkowa kopia profili i skryptów w MG-Backup.":"Bez dodatkowej kopii profili i skryptów."),TextWrapping=TextWrapping.Wrap,Height=95});
            var back=new Button{Content="Anuluj",Width=175};back.Click+=(_,_)=>confirm.Close();confirm.Rows.Children.Add(back);
            confirm.Confirm.IsDefault=false;back.IsDefault=true;
            confirm.Choose();confirm.Confirm.Content="Reinstaluj";
            if(confirm.ShowDialog()!=true)return;
        }
        using var cts=new CancellationTokenSource();setup=cts;
        busy=true;Gate();InstallButton.Content="Anuluj";Plugin.IsEnabled=false;
        Total.Value=Part.Value=0;TotalText.Text=PartText.Text="0%";Job.Text=action;PartName.Text="Sprawdzam wymagania…";
        Result.Text=dest;
        var ui=new Progress<CleanInstall.Progress>(p=>{
            if(setup!=cts)return;
            Job.Text=p.Task;PartName.Text=p.File;Total.Value=p.Total;Part.Value=p.Part;
            TotalText.Text=$"{(int)p.Total}%";PartText.Text=$"{(int)p.Part}%";
        });
        bool completed=false;
        try{
            root=await Task.Run(()=>exists?Maintain(root,options,snapshot,((IProgress<CleanInstall.Progress>)ui).Report,cts.Token):CleanInstall.Run(options,((IProgress<CleanInstall.Progress>)ui).Report,cts.Token));
            completed=true;
            ShowPath();
            Directory.CreateDirectory(Path.GetDirectoryName(Pref)!);
            File.WriteAllText(Pref,root);
        }catch(OperationCanceledException){Result.Text="Anulowano instalację.";Job.Text="Anulowano";}
        catch(Exception ex){GatewayLog.Error("SETUP",ex);Job.Text=completed?"Nie zapisano wyboru folderu":"Przerwano instalację";Result.Text=ex.Message;MessageBox.Show(this,ex.Message+"\n\nDziennik MG\n"+GatewayLog.Hint,Job.Text);}
        finally{
            setup=null;busy=false;InstallButton.Content="Instaluj";Gate();Plugin.IsEnabled=File.Exists(Razor);
        }
        if(completed)await VerifyFiles(add);
    }
}
