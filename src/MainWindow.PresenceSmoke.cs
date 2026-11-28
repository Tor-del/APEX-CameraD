using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApexCamera;
public sealed partial class MainWindow
{
    async Task PresenceSmoke(Func<FrameworkElement,string,Task> capture){
        var original=pipeline.Settings;
        IEnumerable<FrameworkElement> Elements(DependencyObject node){if(node is FrameworkElement e)yield return e;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Elements(VisualTreeHelper.GetChild(node,i)))yield return child;}
        try{
            foreach(var language in new[]{"ru","en"}){
                pipeline.Update(original with{Ui=original.Ui with{Language=language},Obs=new(AwayEnabled:true,AwayMode:"color",AwayEffect:"disintegrate",ReturnEffect:"reintegrate"),VirtualOutput=new(true,"#00FF00")});
                page="presence";BuildShell();UpdateLayout();
                var choices=Elements(body).OfType<ComboBox>().ToArray();
                if(choices.Length!=3||choices[1].Items.Count!=EffectCatalog.Ids.Length+1||choices[1].SelectedIndex!=18||choices[2].SelectedIndex!=19)throw new InvalidOperationException("Presence transition selectors are missing or incorrect");
                pageScroll!.ScrollToHome();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);await capture(this,"presence-"+language);
                pageScroll.ScrollToEnd();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);await capture(this,"presence-transitions-"+language);
                page="obs";BuildPage();if(Elements(body).Any(e=>e.Name=="ObsAwayColor"))throw new InvalidOperationException("Presence controls remain on OBS page");
                page="vcam";BuildPage();UpdateLayout();var chroma=Elements(body).OfType<CheckBox>().Single(e=>e.Name=="VirtualChromaKeyEnabled");
                if(chroma.IsChecked!=true)throw new InvalidOperationException("Virtual chroma key toggle did not restore settings");
                await capture(this,"virtual-chroma-"+language);
            }
        }finally{pipeline.Update(original);BuildShell();}
    }
}
