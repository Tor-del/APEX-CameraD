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
                pipeline.Update(original with{Ui=original.Ui with{Language=language},Obs=new(AwayEnabled:true,AwayMode:"camera",AwayEffects:[EffectOptions.Create("vhs") with{VhsShift=20},EffectOptions.Create("disintegrate") with{ParticleAmount=70}],AwayDuration:1500,ReturnDuration:800,ReturnAssembly:new(true)),Effects=[EffectOptions.Create("vhs") with{VhsShift=9}],VirtualOutput=new(true,"#00FF00")});
                expandedEffects.Add("away:vhs");page="presence";BuildShell();UpdateLayout();
                var group=Elements(body).Single(e=>e.Name=="AwayEffectGroup");
                if(!Elements(group).Any(e=>e.Name=="AddAwayEffect")||((Expander)Elements(body).Single(e=>e.Name=="ReturnAssemblySettings")).IsExpanded)throw new InvalidOperationException("Away list must be enclosed and return settings initially collapsed");
                var header=Elements(body).OfType<Button>().Single(b=>b.Name=="EffectHeader"&&b.Tag as string=="away:vhs");var card=(FrameworkElement)((FrameworkElement)header.Parent).Parent;
                var sliders=Elements(card).OfType<Slider>().ToArray();sliders[1].Value=22;
                if(pipeline.Settings.Obs.AwayEffects!.Single(e=>e.Id=="vhs").VhsShift!=22||pipeline.Settings.Effects.Single().VhsShift!=9)throw new InvalidOperationException("Away controls modified ordinary effects or failed to save");
                var eye=Elements(card).OfType<Button>().Single(b=>b.Name=="EffectEye");eye.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(pipeline.Settings.Obs.AwayEffects!.Single(e=>e.Id=="vhs").Enabled||!pipeline.Settings.Effects.Single().Enabled)throw new InvalidOperationException("Away eye affects ordinary effects");eye.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                pageScroll!.ScrollToHome();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);await capture(this,"presence-"+language);
                pageScroll.ScrollToEnd();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);await capture(this,"presence-transitions-"+language);
                page="obs";BuildPage();if(Elements(body).Any(e=>e.Name=="ObsAwayColor"))throw new InvalidOperationException("Presence controls remain on OBS page");
                page="vcam";BuildPage();UpdateLayout();var chroma=Elements(body).OfType<CheckBox>().Single(e=>e.Name=="VirtualChromaKeyEnabled");if(chroma.IsChecked!=true)throw new InvalidOperationException("Virtual chroma toggle lost settings");await capture(this,"virtual-chroma-"+language);
                page="camera";pipeline.Update(pipeline.Settings with{Image=original.Image});expandedCameraBlocks.Clear();BuildPage();UpdateLayout();
                if(Elements(body).Single(e=>e.Name=="FramingContent").Visibility!=Visibility.Collapsed||Elements(body).Single(e=>e.Name=="SourceCropContent").Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Camera processing blocks must start collapsed");
                ((Button)Elements(body).Single(e=>e.Name=="SourceCropHeader")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ((Button)Elements(body).Single(e=>e.Name=="FramingHeader")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Apply(s=>s with{Image=s.Image with{Mirror=true,Rotation=90}});var framingToggle=(CheckBox)Elements(body).Single(e=>e.Name=="FramingEnabled");framingToggle.IsChecked=false;
                if(pipeline.Settings.ActiveImage.Rotation!=0||pipeline.Settings.Image.Rotation!=90||Elements(body).Single(e=>e.Name=="FramingContent").Visibility!=Visibility.Visible)throw new InvalidOperationException("Framing toggle must bypass stored values without changing expansion");
                ((Button)Elements(body).Single(e=>e.Name=="FramingHeader")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(pipeline.Settings.Image.Enabled)throw new InvalidOperationException("Framing expansion must not enable processing");
                var sourceLeft=Elements(body).Single(e=>e.Name=="SourceCropLeft");Elements(sourceLeft).OfType<Slider>().Single().Value=160;
                if(pipeline.Settings.SourceCrop.Left!=160||pipeline.Settings.Camera!=original.Camera)throw new InvalidOperationException("Source crop changed capture mode or did not save");var cropToggle=(CheckBox)Elements(body).Single(e=>e.Name=="SourceCropEnabled");cropToggle.IsChecked=false;
                if(pipeline.Settings.SourceCrop.Enabled||pipeline.Settings.SourceCrop.Left!=160||Elements(body).Single(e=>e.Name=="SourceCropContent").Visibility!=Visibility.Visible)throw new InvalidOperationException("Source crop toggle must retain values and leave its spoiler open");
                cropToggle.IsChecked=true;((Button)Elements(body).Single(e=>e.Name=="SourceCropHeader")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!pipeline.Settings.SourceCrop.Enabled||Elements(body).Single(e=>e.Name=="SourceCropContent").Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Collapsing crop must not disable it");
                ((Button)Elements(body).Single(e=>e.Name=="SourceCropHeader")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));sourceLeft.BringIntoView();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);await capture(this,"source-crop-"+language);
                ((CheckBox)Elements(body).Single(e=>e.Name=="SourceCropKeepOutputSize")).IsChecked=true;
                if(!pipeline.Settings.SourceCrop.KeepOutputSize||SourceOutputFormat().Width!=pipeline.Settings.Camera.Width)throw new InvalidOperationException("Fixed-size crop checkbox did not retain the original output format");
                var fixedLeft=Elements(body).Single(e=>e.Name=="SourceCropLeft");Elements(fixedLeft).OfType<Slider>().Single().Value=320;
                if(SourceOutputFormat().Width!=pipeline.Settings.Camera.Width)throw new InvalidOperationException("Changing crop margins changed fixed output dimensions");
                fixedLeft.BringIntoView();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);await capture(this,"source-crop-fixed-"+language);
                var recommended=pipeline.Settings.SourceCrop.Recommendation(pipeline.Settings.Camera.Width,pipeline.Settings.Camera.Height)!.Value;
                ((Button)Elements(body).Single(e=>e.Name=="SourceCropRecommended")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(pipeline.Settings.SourceCrop.OutputResolution!=SourceCropOptions.SizeKey(recommended))throw new InvalidOperationException("Source crop recommendation button did not apply its suggested size");
                var sizeChoice=Elements(Elements(body).Single(e=>e.Name=="SourceCropResolution")).OfType<ComboBox>().Single();sizeChoice.SelectedIndex=Array.FindIndex(SourceCropOptions.StandardSizes,s=>s==(1280,720))+1;
                if(pipeline.Settings.SourceCrop.OutputResolution!="1280x720"||SourceOutputFormat().Width!=1280||SourceOutputFormat().Height!=720)throw new InvalidOperationException("Standard output resolution selector did not apply 720p");
                Elements(body).Single(e=>e.Name=="SourceCropResolution").BringIntoView();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);await capture(this,"source-crop-resolution-"+language);
                pipeline.Update(pipeline.Settings with{SourceCrop=new()});
            }
        }finally{pipeline.Update(original);BuildShell();}
    }
}
