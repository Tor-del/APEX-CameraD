using System.Windows.Controls;
namespace ApexCamera;
public sealed partial class MainWindow
{
    TextBlock? sourceCropSummary;
    void SourceCropCard(){
        var crop=pipeline.Settings.SourceCrop;int width=pipeline.Actual?.Width??pipeline.Settings.Camera.Width,height=pipeline.Actual?.Height??pipeline.Settings.Camera.Height;
        var left=Range(T("Слева, пкс","Left, px"),crop.Left,0,width-2,2,v=>Apply(s=>s with{SourceCrop=s.SourceCrop with{Left=(int)v}}));left.Name="SourceCropLeft";
        var right=Range(T("Справа, пкс","Right, px"),crop.Right,0,width-2,2,v=>Apply(s=>s with{SourceCrop=s.SourceCrop with{Right=(int)v}}));right.Name="SourceCropRight";
        var top=Range(T("Сверху, пкс","Top, px"),crop.Top,0,height-2,2,v=>Apply(s=>s with{SourceCrop=s.SourceCrop with{Top=(int)v}}));top.Name="SourceCropTop";
        var bottom=Range(T("Снизу, пкс","Bottom, px"),crop.Bottom,0,height-2,2,v=>Apply(s=>s with{SourceCrop=s.SourceCrop with{Bottom=(int)v}}));bottom.Name="SourceCropBottom";
        CameraProcessingCard("SourceCrop",T("Обрезка источника","Source crop"),crop.Enabled,v=>Apply(s=>s with{SourceCrop=s.SourceCrop with{Enabled=v}}),Paragraph(T("Обрезает исходный кадр до распознавания, кадрирования и эффектов. Отступы заданы от краёв изображения камеры до отражения и поворота.","Trims the source before recognition, framing and effects. Margins refer to the camera image before mirror and rotation.")),left,right,top,bottom,sourceCropSummary=Paragraph(""),Paragraph(T("Размер вывода меняется. Для виртуальной камеры он округляется до чётных значений. После изменения размера виртуальная камера перезапускается; получателю может понадобиться переподключение.","Output dimensions change and are rounded to even values for virtual camera formats. Changing dimensions restarts the virtual camera; a receiving app may need to reconnect.")),Btn(T("Сбросить обрезку источника","Reset source crop"),()=>{Apply(s=>s with{SourceCrop=new(Enabled:s.SourceCrop.Enabled)});BuildPage();}));
        UpdateSourceCropSummary();
    }
    void UpdateSourceCropSummary(){if(sourceCropSummary==null)return;var format=SourceOutputFormat();int width=pipeline.Actual?.Width??pipeline.Settings.Camera.Width,height=pipeline.Actual?.Height??pipeline.Settings.Camera.Height;sourceCropSummary.Text=T("Камера: ","Camera: ")+width+" × "+height+T(" → выход: "," → output: ")+format.Width+" × "+format.Height;}
}
