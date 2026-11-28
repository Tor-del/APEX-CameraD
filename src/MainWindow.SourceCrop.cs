using System.Windows;
using System.Windows.Controls;
namespace ApexCamera;
public sealed partial class MainWindow
{
    TextBlock? sourceCropSummary;Button? sourceCropRecommendation;
    void SourceCropCard(){
        var crop=pipeline.Settings.SourceCrop;int width=pipeline.Actual?.Width??pipeline.Settings.Camera.Width,height=pipeline.Actual?.Height??pipeline.Settings.Camera.Height;
        var left=Range(T("Слева, пкс","Left, px"),crop.Left,0,width-2,2,v=>Apply(s=>s with{SourceCrop=s.SourceCrop with{Left=(int)v}}));left.Name="SourceCropLeft";
        var right=Range(T("Справа, пкс","Right, px"),crop.Right,0,width-2,2,v=>Apply(s=>s with{SourceCrop=s.SourceCrop with{Right=(int)v}}));right.Name="SourceCropRight";
        var top=Range(T("Сверху, пкс","Top, px"),crop.Top,0,height-2,2,v=>Apply(s=>s with{SourceCrop=s.SourceCrop with{Top=(int)v}}));top.Name="SourceCropTop";
        var bottom=Range(T("Снизу, пкс","Bottom, px"),crop.Bottom,0,height-2,2,v=>Apply(s=>s with{SourceCrop=s.SourceCrop with{Bottom=(int)v}}));bottom.Name="SourceCropBottom";
        var keepSize=Toggle(T("Использовать типовое разрешение выхода","Use a standard output resolution"),crop.KeepOutputSize,v=>{Apply(s=>s with{SourceCrop=s.SourceCrop with{KeepOutputSize=v}});BuildPage();});keepSize.Name="SourceCropKeepOutputSize";
        var controls=new List<UIElement>{Paragraph(T("Обрезает исходный кадр до распознавания, кадрирования и эффектов. Отступы заданы от краёв изображения камеры до отражения и поворота.","Trims the source before recognition, framing and effects. Margins refer to the camera image before mirror and rotation.")),keepSize};
        if(crop.KeepOutputSize){
            var keys=new[]{"source"}.Concat(SourceCropOptions.StandardSizes.Select(SourceCropOptions.SizeKey)).ToArray();
            var labels=new[]{T("Входное разрешение (по умолчанию)","Input resolution (default)")}.Concat(SourceCropOptions.StandardSizes.Select(s=>$"{s.Width} × {s.Height}")).ToArray();
            var sizes=Choice(T("Размер выхода","Output size"),keys,crop.OutputResolution,v=>{Apply(s=>s with{SourceCrop=s.SourceCrop with{OutputResolution=v}});BuildPage();},labels);sizes.Name="SourceCropResolution";controls.Add(sizes);
            sourceCropRecommendation=Btn("",()=>{int w=pipeline.Actual?.Width??pipeline.Settings.Camera.Width,h=pipeline.Actual?.Height??pipeline.Settings.Camera.Height;if(pipeline.Settings.SourceCrop.Recommendation(w,h) is {} recommended){Apply(s=>s with{SourceCrop=s.SourceCrop with{OutputResolution=SourceCropOptions.SizeKey(recommended)}});BuildPage();}});sourceCropRecommendation.Name="SourceCropRecommended";controls.Add(sourceCropRecommendation);
            controls.Add(Paragraph(T("Рекомендация выбирает наибольшой типовой размер, помещающийся в обрезанную область без увеличения. Она применяется только по кнопке. Область вписывается с сохранением пропорций, свободные поля прозрачные.","The recommendation selects the largest standard size that fits the cropped region without upscaling. Apply it with the button. The region is fitted without distortion; padding is transparent.")));
        }
        controls.AddRange([left,right,top,bottom,sourceCropSummary=Paragraph(""),Paragraph(crop.KeepOutputSize?T("Изменение отступов сохраняет выбранный размер. Смена самого разрешения меняет формат виртуальной камеры; получателю может понадобиться переподключение.","Changing margins retains the selected size. Selecting a different resolution changes the virtual camera format; a receiving app may need to reconnect."):T("Размер вывода зависит от обрезки и округляется до чётных значений. Для стабильного формата включите типовое разрешение выхода.","Output size follows the crop and is rounded to even dimensions. Enable a standard output resolution for a stable format.")),Btn(T("Сбросить обрезку источника","Reset source crop"),()=>{Apply(s=>s with{SourceCrop=new(Enabled:s.SourceCrop.Enabled,KeepOutputSize:s.SourceCrop.KeepOutputSize,OutputResolution:s.SourceCrop.OutputResolution)});BuildPage();})]);
        CameraProcessingCard("SourceCrop",T("Обрезка источника","Source crop"),crop.Enabled,v=>Apply(s=>s with{SourceCrop=s.SourceCrop with{Enabled=v}}),controls.ToArray());UpdateSourceCropSummary();
    }
    void UpdateSourceCropSummary(){
        if(sourceCropSummary==null)return;var format=SourceOutputFormat();int width=pipeline.Actual?.Width??pipeline.Settings.Camera.Width,height=pipeline.Actual?.Height??pipeline.Settings.Camera.Height;sourceCropSummary.Text=T("Камера: ","Camera: ")+width+" × "+height+T(" → выход: "," → output: ")+format.Width+" × "+format.Height;
        if(sourceCropRecommendation!=null){var crop=pipeline.Settings.SourceCrop;var recommendation=crop.Recommendation(width,height);sourceCropRecommendation.Content=recommendation is {} size?T("Применить рекомендацию: ","Apply recommendation: ")+size.Width+" × "+size.Height:T("Нет размера без увеличения","No size available without upscaling");sourceCropRecommendation.IsEnabled=crop.Enabled&&recommendation is {} r&&crop.OutputSize(width,height)!=r;}
    }
}
