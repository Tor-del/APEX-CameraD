using System.Windows;
using System.Windows.Controls;
namespace ApexCamera;
public sealed partial class MainWindow
{
    readonly VirtualCameraDevice virtualCamera=new();TextBlock? virtualStatus;volatile bool virtualBusy;
    async Task VirtualCameraAction(Func<Task> action){if(virtualBusy)return;virtualBusy=true;BuildPage();try{await action();}catch(System.ComponentModel.Win32Exception e)when(e.NativeErrorCode==1223){status.Text=T("Установка отменена","Setup canceled");}catch(Exception e){System.Windows.MessageBox.Show(this,e.Message,Title);}finally{virtualBusy=false;if(!closing)BuildPage();}}
    void VirtualCameraPage(){
        body.Children.Add(Heading(T("Виртуальная камера","Virtual camera")));AddCard("APEX CameraD",Paragraph(T("Экспериментальный вывод для Windows 11. Выберите APEX CameraD в приложении, которому нужна веб-камера.","Experimental output for Windows 11. Select APEX CameraD in an application that needs a webcam.")),Paragraph(T("1280 × 720 · 30 FPS · NV12 / RGB32. Пропорции сохраняются; прозрачные области становятся чёрными.","1280 × 720 · 30 FPS · NV12 / RGB32. Aspect ratio is retained; transparent areas become black.")));
        var controls=new StackPanel();if(!VirtualCameraDevice.Supported)controls.Children.Add(Paragraph(T("Требуется Windows 11. Остальные функции приложения доступны без этого компонента.","Windows 11 is required. Other application features do not need this component.")));
        var install=Btn(T(virtualCamera.Installed?"Обновить компонент…":"Установить компонент…",virtualCamera.Installed?"Update component…":"Install component…"),async()=>await VirtualCameraAction(()=>virtualCamera.Install(false)));install.IsEnabled=VirtualCameraDevice.Supported&&!virtualBusy&&!virtualCamera.Active;controls.Children.Add(install);
        controls.Children.Add(Paragraph(T("Компонент устанавливается один раз с запросом прав администратора. Драйвер ядра и установка сертификатов не требуются.","Component setup requests administrator rights once. No kernel driver or certificate installation is required.")));
        var start=Btn(T(virtualCamera.Active?"Выключить виртуальную камеру":"Включить виртуальную камеру",virtualCamera.Active?"Stop virtual camera":"Start virtual camera"),async()=>await VirtualCameraAction(async()=>{if(virtualCamera.Active)await virtualCamera.Stop();else await virtualCamera.Start();}));start.Name="ToggleVirtualCamera";start.IsEnabled=VirtualCameraDevice.Supported&&virtualCamera.Installed&&!virtualBusy;controls.Children.Add(start);
        if(virtualCamera.Installed){var remove=Btn(T("Удалить компонент…","Remove component…"),async()=>await VirtualCameraAction(()=>virtualCamera.Install(true)));remove.IsEnabled=!virtualBusy&&!virtualCamera.Active;controls.Children.Add(remove);}
        virtualStatus=Paragraph("");virtualStatus.Name="VirtualCameraStatus";controls.Children.Add(virtualStatus);AddCard(T("Подключение","Connection"),controls);UpdateVirtualCameraStatus();
    }
    void UpdateVirtualCameraStatus(){if(virtualStatus==null)return;virtualStatus.Text=virtualBusy?T("Выполняется операция…","Working…"):!virtualCamera.Active?T("Виртуальная камера выключена.","Virtual camera is off."):!pipeline.Wanted?T("Включена. Запустите камеру слева, чтобы передавать изображение.","Enabled. Start capture on the left to send an image."):virtualCamera.ConsumersActive?T("Приложение получает изображение.","An application is receiving video."):T("Включена. Ожидание приложения-получателя; кадры не копируются.","Enabled. Waiting for a consumer; frames are not copied.");}
}
