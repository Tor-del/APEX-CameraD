using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexCamera;
public sealed partial class MainWindow
{
    readonly HashSet<string> expandedEffects=[];
    Button? effectAddButton;ContextMenu? openEffectMenu;
    Button IconButton(string glyph,string name,Action action){var b=Btn(name,action);b.Width=34;b.MinHeight=32;b.Padding=new Thickness(0);b.Margin=new Thickness(3,0,0,0);b.BorderThickness=new Thickness(0);b.ToolTip=name;b.Content=new TextBlock{Text=glyph,FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),FontSize=16,HorizontalAlignment=HorizontalAlignment.Center};return b;}
    Button OutlinedIconButton(string glyph,string label,Action action){var button=IconButton(glyph,label,action);button.BorderThickness=new Thickness(1);button.SetResourceReference(Control.BorderBrushProperty,"ApexControlBorder");button.Width=38;button.Height=36;button.Padding=new Thickness(8);button.Margin=new Thickness(8,0,0,0);return button;}
    void AddEffectButton(){
        var missing=EffectCatalog.Ids.Where(id=>!pipeline.Settings.Effects.Any(e=>e.Id==id)).ToArray();Button? add=null;
        add=Btn(T("＋ Добавить эффект","＋ Add effect"),()=>{if(add==null)return;var menu=new ContextMenu{Resources=Resources,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,HorizontalOffset=0,VerticalOffset=4};if(!SystemParameters.HighContrast){menu.Style=(Style)FindResource(typeof(ContextMenu));menu.ItemContainerStyle=(Style)FindResource(typeof(MenuItem));}foreach(var id in missing){var captured=id;var item=new MenuItem{Header=EffectName(id)};item.Click+=(_,_)=>{menu.IsOpen=false;expandedEffects.Add(captured);Apply(s=>s with{Effects=[..s.Effects,EffectOptions.Create(captured)]});BuildPage();};menu.Items.Add(item);}openEffectMenu=menu;add.ContextMenu=menu;menu.PlacementTarget=add;menu.IsOpen=true;});
        effectAddButton=add;
        add.HorizontalAlignment=HorizontalAlignment.Left;add.IsEnabled=missing.Length>0;body.Children.Add(add);
        if(pipeline.Settings.Effects.Length==0)body.Children.Add(Paragraph(T("Список пока пуст. Добавьте эффект; его заголовок разворачивает настройки, глаз включает и выключает обработку.","The list is empty. Add an effect; click its title to expand settings, or its eye icon to enable and disable it.")));
    }
    void AddEffectCard(EffectOptions effect,List<UIElement> controls){
        var id=effect.Id;var stack=new StackPanel();var content=new StackPanel{Margin=new Thickness(16,0,16,12),Visibility=expandedEffects.Contains(id)?Visibility.Visible:Visibility.Collapsed};foreach(var control in controls)content.Children.Add(control);
        var header=new Grid{Margin=new Thickness(8)};header.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        var title=Btn("",()=>{if(!expandedEffects.Remove(id))expandedEffects.Add(id);content.Visibility=expandedEffects.Contains(id)?Visibility.Visible:Visibility.Collapsed;});
        void UpdateTitle(){bool open=expandedEffects.Contains(id);title.Content=(open?"⌄  ":"›  ")+EffectName(id);System.Windows.Automation.AutomationProperties.SetName(title,T(open?"Свернуть настройки: ":"Развернуть настройки: ",open?"Collapse settings: ":"Expand settings: ")+EffectName(id));}
        title.Click+=(_,_)=>UpdateTitle();title.HorizontalAlignment=HorizontalAlignment.Stretch;title.HorizontalContentAlignment=HorizontalAlignment.Left;title.FontWeight=FontWeights.SemiBold;title.Background=Brushes.Transparent;title.BorderThickness=new Thickness(0);title.Margin=new Thickness(0);UpdateTitle();header.Children.Add(title);
        bool enabled=effect.Enabled;Button? eye=null;
        void UpdateEye(){if(eye==null)return;var name=T(enabled?"Выключить эффект":"Включить эффект",enabled?"Disable effect":"Enable effect");eye.ToolTip=name;System.Windows.Automation.AutomationProperties.SetName(eye,name);((TextBlock)eye.Content).Text=enabled?"\uE890":"\uED1A";title.Opacity=enabled?1:.55;}
        eye=IconButton("",T("Включить / выключить эффект","Toggle effect"),()=>{enabled=!enabled;Apply(s=>s with{Effects=s.Effects.Select(e=>e.Id==id?e with{Enabled=enabled}:e).ToArray()});UpdateEye();});UpdateEye();Grid.SetColumn(eye,1);header.Children.Add(eye);
        var remove=IconButton("\uE74D",T("Удалить эффект","Remove effect"),()=>{expandedEffects.Remove(id);Apply(s=>s with{Effects=s.Effects.Where(e=>e.Id!=id).ToArray()});BuildPage();});Grid.SetColumn(remove,2);header.Children.Add(remove);stack.Children.Add(header);stack.Children.Add(content);
        body.Children.Add(new Border{Background=card,CornerRadius=new CornerRadius(8),BorderBrush=(Brush)Resources["ApexBorder"],BorderThickness=new Thickness(1),Margin=new Thickness(0,8,0,4),Child=stack});
    }
}
