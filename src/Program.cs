using System.IO;
using System.Windows;
namespace ApexCamera;
internal static class Program
{
    [STAThread] public static void Main(string[] args){
        if(args.Length==2&&args[0] is "--install-vcam" or "--remove-vcam"){try{VirtualCameraDevice.SetupComponent(args[1],args[0]=="--remove-vcam");}catch(Exception e){System.Windows.MessageBox.Show(e.Message,"APEX CameraD");Environment.ExitCode=1;}return;}
        if(args.Length==2&&args[0]=="--vcam-host"&&int.TryParse(args[1],out var parent)){Environment.ExitCode=Task.Run(()=>VirtualCameraHost.RunNative(parent)).GetAwaiter().GetResult();return;}
        args=AppRestart.WaitForPreviousInstance(args);
        bool smoke=args.Length is 2 or 3&&args[0]=="--ui-smoke";
        using var mutex=new Mutex(true,smoke?@"Local\APEXCameraD.UiSmoke":@"Local\APEXCameraD.Desktop",out var first);if(!first)return;
        var app=new System.Windows.Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.DispatcherUnhandledException+=(_,e)=>{if(smoke){File.WriteAllText(args[1]+".error.txt",e.Exception.ToString());Environment.ExitCode=1;app.Shutdown();}else System.Windows.MessageBox.Show(e.Exception.Message,"APEX CameraD");e.Handled=true;};
        try{var store=smoke?new SettingsStore(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!,"ui-smoke-data")):null;var window=new MainWindow(store,smoke?17482:17381,smoke);if(smoke)window.Loaded+=async(_,_)=>{await Task.Delay(800);try{await window.UiSmoke(args[1],args.Length==3?args[2]:null);}catch(Exception e){File.WriteAllText(args[1]+".error.txt",e.ToString());Environment.ExitCode=1;}finally{await window.Exit();}};app.Run(window);}catch(Exception e){File.WriteAllText(Path.Combine(Path.GetTempPath(),"APEX-CameraD-startup-error.txt"),e.ToString());if(smoke)File.WriteAllText(args[1]+".error.txt",e.ToString());else System.Windows.MessageBox.Show(e.Message,"APEX CameraD");Environment.ExitCode=1;}
    }
}
