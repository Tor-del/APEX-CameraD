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
            case "aura":controls.Clear();controls.Add(Paragraph(T("Сияние вокруг человека","Glow around the person")));var aura=Btn(T("Цвет ауры: ","Aura color: ")+effect.AuraColor,()=>{var picker=ColorDialog(effect.AuraColor,v=>edit(e=>e with{AuraColor=v}));if(picker.ShowDialog()==true)BuildPage();});controls.Add(aura);R("Размер, пкс","Size, px",effect.AuraRadius,1,160,1,(e,v)=>e with{AuraRadius=v});Strength();R("Частота пульсации, Гц","Pulse frequency, Hz",effect.AuraPulseSpeed,0,4,.1,(e,v)=>e with{AuraPulseSpeed=v});R("Сила пульсации, %","Pulse amount, %",effect.AuraPulseAmount,0,100,1,(e,v)=>e with{AuraPulseAmount=v});break;
            case "outline":
                R("Толщина, пкс","Width, px",effect.OutlineWidth,.5,32,.5,(e,v)=>e with{OutlineWidth=v});R("Чувствительность, %","Sensitivity, %",effect.OutlineSensitivity,0,100,1,(e,v)=>e with{OutlineSensitivity=v});R("Мягкость, %","Softness, %",effect.OutlineSoftness,1,100,1,(e,v)=>e with{OutlineSoftness=v});
                var ink=Btn("",()=>{var picker=ColorDialog(effect.OutlineColor,value=>edit(e=>e with{OutlineColor=value}));if(picker.ShowDialog()==true)BuildPage();});var swatch=new StackPanel{Orientation=Orientation.Horizontal};swatch.Children.Add(new Border{Width=22,Height=22,CornerRadius=new CornerRadius(4),Margin=new Thickness(0,0,10,0),Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(effect.OutlineColor))});swatch.Children.Add(new TextBlock{Text=T("Цвет контура: ","Outline color: ")+effect.OutlineColor,VerticalAlignment=VerticalAlignment.Center});ink.Content=swatch;System.Windows.Automation.AutomationProperties.SetName(ink,T("Выбрать цвет контура","Choose outline color"));controls.Add(ink);Strength();break;
            case "cartoon":
                R("Сглаживание деталей, %","Detail smoothing, %",effect.CartoonSmoothness,0,100,1,(e,v)=>e with{CartoonSmoothness=v});R("Радиус сглаживания, пкс","Smoothing radius, px",effect.CartoonRadius,1,8,.5,(e,v)=>e with{CartoonRadius=v});R("Уровней тона","Tone levels",effect.ColorLevels,2,32,1,(e,v)=>e with{ColorLevels=(int)v});Strength();break;
            case "film_grain":Strength();R("Размер зерна, пкс","Grain size, px",effect.GrainSize,1,8,1,(e,v)=>e with{GrainSize=v});break;
            case "posterize":R("Уровней на канал","Levels per channel",effect.ColorLevels,2,32,1,(e,v)=>e with{ColorLevels=(int)v});Strength();break;
            case "pixelate":R("Размер блока, пкс","Block size, px",effect.PixelSize,2,100,1,(e,v)=>e with{PixelSize=(int)v});break;
            case "color_adjust":R("Гамма","Gamma",effect.Gamma,.1,3,.05,(e,v)=>e with{Gamma=v});R("Контраст, %","Contrast, %",effect.Contrast,-100,100,1,(e,v)=>e with{Contrast=v});R("Яркость, %","Brightness, %",effect.Brightness,-100,100,1,(e,v)=>e with{Brightness=v});R("Оттенок, °","Hue, °",effect.Hue,-180,180,1,(e,v)=>e with{Hue=v});break;
            case "monochrome":case "sepia":Strength();break;
            case "vignette":Strength();R("Размер светлой области, %","Clear area size, %",effect.VignetteRadius*100,0,140,1,(e,v)=>e with{VignetteRadius=v/100});R("Растушёвка, %","Feathering, %",effect.VignetteSoftness*100,1,140,1,(e,v)=>e with{VignetteSoftness=v/100});break;
            case "letterbox":controls.Clear();R("Высота каждой полосы, %","Height of each bar, %",effect.BarHeight,0,45,.5,(e,v)=>e with{BarHeight=v});break;
            case "selective_color":
                var color=Btn("",()=>{var picker=ColorDialog(effect.KeyColor,value=>edit(e=>e with{KeyColor=value}));if(picker.ShowDialog()==true)BuildPage();});var label=new StackPanel{Orientation=Orientation.Horizontal};label.Children.Add(new Border{Width=22,Height=22,CornerRadius=new CornerRadius(4),Margin=new Thickness(0,0,10,0),Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(effect.KeyColor))});label.Children.Add(new TextBlock{Text=T("Сохраняемый цвет: ","Preserved color: ")+effect.KeyColor,VerticalAlignment=VerticalAlignment.Center});color.Content=label;System.Windows.Automation.AutomationProperties.SetName(color,T("Выбрать сохраняемый цвет","Choose preserved color"));controls.Add(color);
                R("Допуск оттенка, °","Hue tolerance, °",effect.ColorTolerance,0,180,1,(e,v)=>e with{ColorTolerance=v});R("Мягкость перехода, °","Hue feathering, °",effect.ColorSoftness,.1,90,.5,(e,v)=>e with{ColorSoftness=v});R("Минимальная насыщенность, %","Minimum saturation, %",effect.MinSaturation,0,100,1,(e,v)=>e with{MinSaturation=v});Strength();break;
        }
    }
}
