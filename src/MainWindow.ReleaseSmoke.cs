using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace ApexCamera;
public sealed partial class MainWindow
{
    async Task ReleaseSmoke(Func<FrameworkElement,string,Task> capture){
        IEnumerable<FrameworkElement> Elements(DependencyObject node){if(node is FrameworkElement element)yield return element;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Elements(VisualTreeHelper.GetChild(node,i)))yield return child;}
        var original=pipeline.Settings;page="about";BuildPage();await capture(this,"about");
        var close=CloseDialog(false,out var remember);close.Show();await capture(close,"close-confirmation");if(remember.IsChecked==true)throw new InvalidOperationException("Close suppression is checked by default");close.Close();
        var update=new ReleaseUpdate("v9.9.9","9.9.9","https://github.com/Tor-del/APEX-CameraD/releases/download/v9.9.9/APEX-Camera-Setup-9.9.9-x64.exe","https://github.com/Tor-del/APEX-CameraD/releases/tag/v9.9.9");var dialog=UpdateDialog(update);dialog.Show();await capture(dialog,"update-dialog");dialog.Close();
        var skip=UpdateDialog(update);_ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,()=>((Button)Elements(skip).Single(e=>e.Name=="SkipUpdate")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));skip.ShowDialog();if(pipeline.Settings.Ui.SkippedRelease!=update.Tag||store.Load().Ui.SkippedRelease!=update.Tag)throw new InvalidOperationException("Skipping an update was not persisted");
        var consent=AccessDialog(new("test","APEX ChatD","read","A1B2-C3D4",DateTimeOffset.UtcNow.AddMinutes(2),[new("chatd.like","Лайк для ChatD","hands","thumbs_up","right"),new("chatd.smile","Улыбка для ChatD","face","smile")]));consent.Show();await capture(consent,"access-gestures");consent.Close();
        page="hands";BuildPage();int count=pipeline.Settings.RecognitionRules.Length;var create=RecognitionRuleDialog("hands");create.Show();await capture(create,"new-gesture");create.Close();
        create=RecognitionRuleDialog("hands");_ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,()=>{((TextBox)Elements(create).Single(e=>e.Name=="NewGestureName")).Text="Лайк для стрима";((Button)Elements(create).Single(e=>e.Name=="ConfirmNewGesture")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));});create.ShowDialog();if(pipeline.Settings.RecognitionRules.Length!=count+1)throw new InvalidOperationException("Creating a gesture failed");
        var added=pipeline.Settings.RecognitionRules.Last();var card=Elements(body).OfType<Border>().Single(e=>e.Name=="GestureCard"&&(string)e.Tag==added.Id+":");card.BringIntoView();await capture(this,"custom-gesture");((Button)Elements(card).Single(e=>e.Name=="DeleteRecognitionRule")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));store.Save(pipeline.Settings);if(pipeline.Settings.RecognitionRules.Length!=count||store.Load().RecognitionRules.Any(r=>r.Id==added.Id))throw new InvalidOperationException("Deleting a gesture failed");
        pipeline.Update(original);
    }
}
