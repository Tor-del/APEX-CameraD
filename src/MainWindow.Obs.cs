using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace ApexCamera;
public sealed partial class MainWindow
{
    TextBlock? obsPresence;
    void ObsPage(){
        body.Children.Add(Heading(T("Вывод в OBS","OBS output")));var options=pipeline.Settings.Obs;
        var opacity=Range(T("Непрозрачность в OBS, %","OBS opacity, %"),options.Opacity*100,0,100,1,v=>Apply(s=>s with{Obs=s.Obs with{Opacity=(float)v/100}}));opacity.Name="ObsOpacity";
        var url=new TextBox{Text=server.ObsUrl,IsReadOnly=true,MinHeight=34,VerticalContentAlignment=VerticalAlignment.Center,Name="ObsUrl"};var linkRow=new Grid{Name="ObsLinkRow"};linkRow.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});linkRow.ColumnDefinitions.Add(new(){Width=GridLength.Auto});linkRow.ColumnDefinitions.Add(new(){Width=GridLength.Auto});linkRow.Children.Add(url);var copy=OutlinedIconButton("\uE8C8",T("Скопировать URL OBS","Copy OBS URL"),()=>System.Windows.Clipboard.SetText(server.ObsUrl));Grid.SetColumn(copy,1);linkRow.Children.Add(copy);var open=OutlinedIconButton("\uE774",T("Открыть в браузере","Open in browser"),()=>{try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(server.ObsUrl){UseShellExecute=true});}catch(Exception e){System.Windows.MessageBox.Show(this,e.Message,Title);}});Grid.SetColumn(open,2);linkRow.Children.Add(open);AddCard(T("Источник «Браузер»","Browser Source"),linkRow,Range(T("Частота браузерного вывода","Browser output FPS limit"),pipeline.Settings.OutputFps,1,60,1,v=>Apply(s=>s with{OutputFps=(int)v})),opacity,Paragraph(T("Меняет только страницу OBS. Предпросмотр не меняется.","Applies only to the OBS page. The preview is unchanged.")));
        var controls=new List<UIElement>{Toggle(T("Подменять вывод, когда человек отсутствует","Replace output when no person is present"),options.AwayEnabled,v=>{Apply(s=>s with{Obs=s.Obs with{AwayEnabled=v}});BuildPage();})};
        if(options.AwayEnabled){
            controls.Add(Range(T("Задержка отсутствия, с","Absence delay, seconds"),options.AbsenceDelay/1000d,0,60,.25,v=>Apply(s=>s with{Obs=s.Obs with{AbsenceDelay=(int)Math.Round(v*1000)}})));
            controls.Add(Choice(T("Что показывать","Show instead"),["transparent","color","image","video"],options.AwayMode,v=>{Apply(s=>s with{Obs=s.Obs with{AwayMode=v,Media=v is "image" or "video"&&s.Obs.Media!=""&&(v=="image"?!AttachmentMedia.IsImage(s.Obs.Media):!AttachmentMedia.IsVideo(s.Obs.Media))?"":s.Obs.Media}});BuildPage();},[T("Прозрачный вывод","Transparent output"),T("Цвет","Color"),T("Изображение","Image"),T("Видео","Video")]));
            if(options.AwayMode=="color"){var color=Btn(options.Color+"  ·  "+T("Выбрать цвет…","Choose color…"),()=>{var picker=ColorDialog(pipeline.Settings.Obs.Color,value=>Apply(s=>s with{Obs=s.Obs with{Color=value}}));if(picker.ShowDialog()==true)BuildPage();});color.Name="ObsAwayColor";controls.Add(color);}
            if(options.AwayMode is "image" or "video"){
                var actions=new WrapPanel{Name="ObsAwayMedia"};actions.Children.Add(Btn(T("Выбрать файл…","Choose file…"),()=>{var dialog=new Microsoft.Win32.OpenFileDialog{Filter=options.AwayMode=="image"?"Images|*.png;*.jpg;*.jpeg;*.bmp":"Videos|*.mp4;*.webm;*.m4v"};if(dialog.ShowDialog()==true){Apply(s=>s with{Obs=s.Obs with{Media=dialog.FileName}});BuildPage();}}));var clear=Btn(T("Убрать файл","Remove file"),()=>{Apply(s=>s with{Obs=s.Obs with{Media=""}});BuildPage();});clear.IsEnabled=options.Media!="";clear.Name="ClearObsAwayMedia";actions.Children.Add(clear);foreach(var action in actions.Children.OfType<Button>())action.Margin=new Thickness(0,3,8,5);controls.Add(actions);controls.Add(Paragraph(options.Media==""?T("Файл не выбран — вывод будет прозрачным","No file selected — transparent output"):Path.GetFileName(options.Media)));if(options.Media!=""&&!File.Exists(options.Media))controls.Add(Paragraph(T("Файл недоступен. Выберите другой файл или уберите выбор.","File unavailable. Choose another file or clear the selection.")));
            }
            controls.Add(Paragraph(T("Подмена действует только в OBS. При обнаружении человека возвращается камера. Видео повторяется без звука.","Replacement applies only in OBS. Detecting a person restores the camera. Video loops silently.")));obsPresence=Paragraph("");controls.Add(obsPresence);
        }
        AddCard(T("Когда человека нет в кадре","When no person is in frame"),controls.ToArray());UpdateObsPresence();
    }
    void UpdateObsPresence(){if(obsPresence==null)return;obsPresence.Text=pipeline.CameraState!="running"?T("Ожидание камеры","Waiting for camera"):pipeline.AwayActive?T("Подмена включена","Replacement active"):pipeline.PersonPresent==true?T("Человек в кадре","Person present"):pipeline.PersonPresent==false?T("Ожидание задержки отсутствия…","Waiting for absence delay…"):T("Ожидание определения присутствия…","Waiting for presence detection…");if(pipeline.Tracking.Segmentation.State=="error")obsPresence.Text=T("Ошибка определения присутствия: ","Presence detection error: ")+pipeline.Tracking.Segmentation.Error;}
}
