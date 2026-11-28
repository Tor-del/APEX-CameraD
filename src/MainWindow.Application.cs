using System.Windows;
using System.Windows.Controls;
namespace ApexCamera;
public sealed partial class MainWindow
{
    bool closePrompt,checkingUpdates;
    readonly CancellationTokenSource applicationStop=new();
    bool ConfirmClose(bool toTray){
        if(!pipeline.Settings.Ui.ConfirmExit)return true;
        var dialog=CloseDialog(toTray,out var remember);
        if(dialog.ShowDialog()!=true)return false;if(remember.IsChecked==true){Apply(s=>s with{Ui=s.Ui with{ConfirmExit=false}});store.Save(pipeline.Settings);}return true;
    }
    Window CloseDialog(bool toTray,out CheckBox remember){
        var dialog=SimpleDialog(T(toTray?"Скрыть приложение?":"Завершить приложение?",toTray?"Hide application?":"Exit application?"),out var panel);
        panel.Children.Add(Heading(dialog.Title,23));panel.Children.Add(Paragraph(T(toTray?"Приложение продолжит работать в трее.":"Камера, распознавание и видеовывод будут остановлены.",toTray?"The application will keep running in the system tray.":"Camera, recognition and video output will stop.")));
        remember=new CheckBox{Content=T("Больше не спрашивать","Don't ask again"),Foreground=foreground,Margin=new Thickness(0,8,0,16),Name="RememberClose"};panel.Children.Add(remember);
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};var cancel=Btn(T("Отмена","Cancel"),()=>dialog.DialogResult=false);cancel.IsCancel=true;cancel.Margin=new Thickness(0,0,8,0);row.Children.Add(cancel);var accept=Btn(T(toTray?"Скрыть":"Завершить",toTray?"Hide":"Exit"),()=>dialog.DialogResult=true);row.Children.Add(accept);panel.Children.Add(row);
        return dialog;
    }
    async Task RequestClose(bool toTray=false){if(closing||closePrompt)return;closePrompt=true;try{if(!IsVisible)ShowWindow();if(!ConfirmClose(toTray))return;if(toTray)Hide();else await Exit();}finally{closePrompt=false;}}
    void SetStartWithWindows(bool enabled){try{if(!smokeMode)StartupRegistration.Set(enabled);Apply(s=>s with{Ui=s.Ui with{StartWithWindows=enabled}});store.Save(pipeline.Settings);}catch(Exception e){System.Windows.MessageBox.Show(this,e.Message,Title);BuildPage();}}
    void AboutPage(){
        body.Children.Add(Heading(T("О приложении","About")));AddCard("APEX Camera",Paragraph(T("Версия ","Version ")+AppInfo.Version),Paragraph(T("Автор: Tor-del\nНаписано при поддержке OpenAI Codex.","Created by Tor-del\nWritten with support from OpenAI Codex.")),Btn("GitHub · Tor-del/APEX-CameraD",()=>OpenGitHub(AppInfo.Repository)),Btn(T("Проверить обновления","Check for updates"),async()=>await CheckUpdates(true)));
        AddCard(T("Компоненты и лицензии","Components & licenses"),Paragraph(T("Нативный C# / Direct3D 11. Распознавание выполняется локально с ONNX Runtime и DirectML. Лицензии компонентов и моделей находятся в папке licenses и docs/THIRD-PARTY-NOTICES.md.","Native C# / Direct3D 11. Recognition runs locally with ONNX Runtime and DirectML. Component and model licenses are included in licenses and docs/THIRD-PARTY-NOTICES.md.")));
    }
    void OpenGitHub(string url){try{AppInfo.OpenLink(url);}catch(Exception e){System.Windows.MessageBox.Show(this,e.Message,Title);}}
    async Task CheckUpdates(bool manual){
        if(checkingUpdates||closing)return;checkingUpdates=true;
        try{var update=await new ReleaseUpdates().Check(AppInfo.Version,applicationStop.Token);if(closing)return;if(update==null){if(manual)System.Windows.MessageBox.Show(this,T("Установлена актуальная версия.","You're up to date."),Title);return;}if(!manual&&pipeline.Settings.Ui.SkippedRelease==update.Tag)return;ShowWindow();UpdateDialog(update).ShowDialog();}
        catch(OperationCanceledException){}catch(Exception e){if(manual&&!closing)System.Windows.MessageBox.Show(this,T("Не удалось проверить обновления: ","Could not check for updates: ")+e.Message,Title);}finally{checkingUpdates=false;}
    }
    Window UpdateDialog(ReleaseUpdate update){
        var dialog=SimpleDialog(T("Доступно обновление","Update available"),out var panel);panel.Children.Add(Heading("APEX Camera "+update.Version,23));panel.Children.Add(Paragraph(T("Текущая версия: ","Installed version: ")+AppInfo.Version));panel.Children.Add(Paragraph(T("Установщик откроется в браузере и будет загружен из GitHub Releases.","The installer will open in your browser and download from GitHub Releases.")));panel.Children.Add(Btn(T("Что нового","Release notes"),()=>OpenGitHub(update.ReleaseUrl)));
        var row=new WrapPanel();var download=Btn(T("Скачать установщик","Download installer"),()=>{try{AppInfo.OpenLink(update.InstallerUrl);dialog.DialogResult=true;}catch(Exception e){System.Windows.MessageBox.Show(dialog,e.Message,Title);}});download.Name="DownloadUpdate";var later=Btn(T("Не сейчас","Not now"),()=>dialog.DialogResult=false);later.Name="DeferUpdate";later.IsCancel=true;var skip=Btn(T("Пропустить релиз","Skip this release"),()=>{Apply(s=>s with{Ui=s.Ui with{SkippedRelease=update.Tag}});store.Save(pipeline.Settings);dialog.DialogResult=false;});skip.Name="SkipUpdate";foreach(var b in new[]{download,later,skip}){b.Margin=new Thickness(0,4,8,4);row.Children.Add(b);}panel.Children.Add(row);return dialog;
    }
}
