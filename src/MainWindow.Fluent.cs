using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ApexCamera;

public sealed partial class MainWindow
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    void StyleTitleBar(Window window)
    {
        AppIcon.Apply(window);
        void Apply()
        {
            var dark = pipeline.Settings.Ui.Theme == "dark" || (pipeline.Settings.Ui.Theme == "system" && foreground == System.Windows.Media.Brushes.WhiteSmoke);
            int enabled = dark ? 1 : 0;
            DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 20, ref enabled, 4);
            int rounded = 2;
            DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 33, ref rounded, 4);
        }

        if (new WindowInteropHelper(window).Handle != 0)
            Apply();
        else
            window.SourceInitialized += (_, _) => Apply();
    }
}
