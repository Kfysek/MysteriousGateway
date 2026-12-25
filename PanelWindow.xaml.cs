using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MysteriousGateway;
public partial class PanelWindow:Window
{
    public PanelWindow(string caption,string note)
    {
        InitializeComponent();
        Heading.Text=Title=caption;
        Note.Text=note;
    }
    public TextBlock Row(string name,string value="Sprawdzam…")
    {
        var grid=new Grid{Height=46};
        grid.Children.Add(new TextBlock{Text=name,VerticalAlignment=VerticalAlignment.Center});
        var text=new TextBlock{Text=value,FontSize=15,FontWeight=FontWeights.SemiBold,
            Foreground=new SolidColorBrush(Color.FromRgb(112,223,199)),
            HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
        grid.Children.Add(text);
        Rows.Children.Add(new Border{Child=grid,BorderBrush=new SolidColorBrush(Color.FromRgb(83,55,36)),BorderThickness=new Thickness(0,0,0,1)});
        return text;
    }
    void MoveWindow(object sender,MouseButtonEventArgs e){if(e.LeftButton==MouseButtonState.Pressed)DragMove();}
    bool choose;
    public void Choose(){choose=true;Confirm.Content="Wybierz folder";Confirm.IsCancel=false;PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)Close();};}
    void Finish(object sender,RoutedEventArgs e){if(choose)DialogResult=true;else Close();}
}
