using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace ApexCamera;
public static class StartupBrand
{
    public static Window Show(){
        var content=new Grid{Clip=new RectangleGeometry(new Rect(0,0,640,360),18,18)};
        content.Children.Add(new Image{Source=SourceSlate.Brand(),Stretch=Stretch.UniformToFill});
        content.Children.Add(new Border{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(16),Padding=new Thickness(8,3,8,3),CornerRadius=new CornerRadius(5),Background=new SolidColorBrush(Color.FromArgb(180,24,27,33)),Child=new TextBlock{Name="SplashVersion",Text="v"+AppInfo.Version,Foreground=Brushes.LightGray,FontSize=12}});
        var window=new Window{Title="APEX CameraD",Width=640,Height=360,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Brushes.Transparent,Content=content};window.Show();window.Dispatcher.Invoke(()=>{},DispatcherPriority.Render);return window;
    }
}
