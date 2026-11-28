using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexCamera;
public sealed partial class MainWindow
{
    void AddColorEffectControls(EffectOptions effect,List<UIElement> controls,Action<Func<EffectOptions,EffectOptions>> edit){
        void R(string ru,string en,double value,double min,double max,double step,Func<EffectOptions,float,EffectOptions> change)=>controls.Add(Range(T(ru,en),value,min,max,step,v=>edit(e=>change(e,(float)v))));
        void Strength()=>R("Интенсивность, %","Intensity, %",effect.Intensity,0,100,1,(e,v)=>e with{Intensity=v});
        switch(effect.Id){
            case "film_grain":Strength();R("Размер зерна, пкс","Grain size, px",effect.GrainSize,1,8,1,(e,v)=>e with{GrainSize=v});break;
            case "posterize":R("Уровней на канал","Levels per channel",effect.ColorLevels,2,32,1,(e,v)=>e with{ColorLevels=(int)v});Strength();break;
            case "pixelate":R("Размер блока, пкс","Block size, px",effect.PixelSize,2,100,1,(e,v)=>e with{PixelSize=(int)v});break;
            case "color_adjust":R("Гамма","Gamma",effect.Gamma,.1,3,.05,(e,v)=>e with{Gamma=v});R("Контраст, %","Contrast, %",effect.Contrast,-100,100,1,(e,v)=>e with{Contrast=v});R("Яркость, %","Brightness, %",effect.Brightness,-100,100,1,(e,v)=>e with{Brightness=v});break;
            case "monochrome":case "sepia":Strength();break;
            case "vignette":Strength();R("Размер светлой области, %","Clear area size, %",effect.VignetteRadius*100,0,140,1,(e,v)=>e with{VignetteRadius=v/100});R("Растушёвка, %","Feathering, %",effect.VignetteSoftness*100,1,140,1,(e,v)=>e with{VignetteSoftness=v/100});break;
            case "letterbox":controls.Clear();R("Высота каждой полосы, %","Height of each bar, %",effect.BarHeight,0,45,.5,(e,v)=>e with{BarHeight=v});break;
            case "selective_color":
                var color=Btn("",()=>{var picker=ColorDialog(effect.KeyColor,value=>edit(e=>e with{KeyColor=value}));if(picker.ShowDialog()==true)BuildPage();});var label=new StackPanel{Orientation=Orientation.Horizontal};label.Children.Add(new Border{Width=22,Height=22,CornerRadius=new CornerRadius(4),Margin=new Thickness(0,0,10,0),Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(effect.KeyColor))});label.Children.Add(new TextBlock{Text=T("Сохраняемый цвет: ","Preserved color: ")+effect.KeyColor,VerticalAlignment=VerticalAlignment.Center});color.Content=label;System.Windows.Automation.AutomationProperties.SetName(color,T("Выбрать сохраняемый цвет","Choose preserved color"));controls.Add(color);
                R("Допуск оттенка, °","Hue tolerance, °",effect.ColorTolerance,0,180,1,(e,v)=>e with{ColorTolerance=v});R("Мягкость перехода, °","Hue feathering, °",effect.ColorSoftness,.1,90,.5,(e,v)=>e with{ColorSoftness=v});R("Минимальная насыщенность, %","Minimum saturation, %",effect.MinSaturation,0,100,1,(e,v)=>e with{MinSaturation=v});Strength();break;
        }
    }
}
