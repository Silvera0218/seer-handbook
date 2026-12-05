using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

internal static class BattleForecastSheet
{
    sealed class Sheet : Window
    {
        readonly ScrollViewer body=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
        internal readonly Button Done;

        internal Sheet(Window owner,string title,FrameworkElement content,bool canApply)
        {
            Owner=owner;Title=title;WindowStyle=WindowStyle.None;AllowsTransparency=true;
            ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.Manual;
            UseLayoutRounding=true;
            BattleHud.Apply(this);Background=Brushes.Transparent;
            if(owner!=null)FontFamily=owner.FontFamily;
            Rect bounds=ClientBounds(owner);
            Left=bounds.Left;Top=bounds.Top;Width=bounds.Width;Height=bounds.Height;
            bool compact=bounds.Width<620;
            var shade=new Grid {Background=new SolidColorBrush(Color.FromArgb(72,18,24,32))};
            var page=new DockPanel();
            var bar=BattleUI.Columns(60,-1,60);
            var cancel=Command("取消",Close,false);
            BattleUI.Place(bar,cancel,0);
            var heading=BattleHud.Text(title,17,BattleHud.Ink);
            heading.FontWeight=FontWeights.SemiBold;heading.TextAlignment=TextAlignment.Center;
            BattleUI.Place(bar,heading,1);
            Done=Command("完成",()=>DialogResult=true,true);Done.IsDefault=canApply;
            Done.Visibility=canApply?Visibility.Visible:Visibility.Hidden;BattleUI.Place(bar,Done,2);
            var header=new Border {Child=bar,Padding=new Thickness(2,1,2,7),
                BorderBrush=BattleHud.Line,BorderThickness=new Thickness(0,0,0,1)};
            DockPanel.SetDock(header,Dock.Top);page.Children.Add(header);
            body.Content=content;body.Margin=new Thickness(5,5,5,0);
            body.MaxHeight=Math.Max(80,bounds.Height-(compact?83:118));page.Children.Add(body);
            var card=new Border {Child=page,Padding=compact?new Thickness(12,6,12,15):new Thickness(16,7,16,17),
                Background=BattleHud.Panel,CornerRadius=compact?new CornerRadius(17,17,0,0):new CornerRadius(15),
                VerticalAlignment=compact?VerticalAlignment.Bottom:VerticalAlignment.Center,
                HorizontalAlignment=compact?HorizontalAlignment.Stretch:HorizontalAlignment.Center};
            if(!compact)card.Width=Math.Min(442,bounds.Width-36);
            shade.Children.Add(card);Content=shade;
            shade.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==shade){Close();e.Handled=true;}};
            PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
        }

        static Rect ClientBounds(Window owner)
        {
            var content=owner==null?null:owner.Content as FrameworkElement;
            var source=content==null?null:PresentationSource.FromVisual(content);
            if(source==null || source.CompositionTarget==null)return SystemParameters.WorkArea;
            Point screen=content.PointToScreen(new Point(0,0));
            Point origin=source.CompositionTarget.TransformFromDevice.Transform(screen);
            return new Rect(origin,new Size(Math.Max(1,content.ActualWidth),Math.Max(1,content.ActualHeight)));
        }

        static Button Command(string text,Action action,bool bold)
        {
            var button=BattleHud.Button(text,action,false);
            button.Background=Brushes.Transparent;button.BorderThickness=new Thickness(0);button.Foreground=BattleHud.Accent;
            button.MinHeight=44;button.MinWidth=50;button.Padding=new Thickness(3,0,3,0);
            button.FontSize=15;button.FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal;
            AutomationProperties.SetName(button,text);return button;
        }

        internal void Detach() {body.Content=null;}
    }

    internal static void ShowConditions(Window owner,BattleForecast layer,Action updated)
    {
        var visibility=layer.Visibility;
        var sheet=new Sheet(owner,"试算条件",layer,true);
        bool accepted=false;
        Action validate=()=>sheet.Done.IsEnabled=layer.Valid;
        layer.Visibility=Visibility.Visible;layer.BeginEdit();layer.DraftChanged+=validate;
        try {
            validate();
            accepted=sheet.ShowDialog()==true && layer.Valid;
        } finally {
            layer.DraftChanged-=validate;sheet.Detach();layer.Visibility=visibility;
            layer.FinishEdit(accepted,updated);
        }
    }

    // Each row is a button. The list's selection is committed after the sheet closes;
    // moving keyboard focus or canceling never chooses a different battle move.
    internal static void PickMove(Window owner,BattleMoveStrip strip,string side,Action updated)
    {
        var original=strip.SelectedItem;
        var oldPanel=strip.ItemsPanel;var oldTemplate=strip.ItemTemplate;var oldStyle=strip.ItemContainerStyle;
        var visibility=strip.Visibility;
        strip.ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(typeof(StackPanel)));
        strip.ItemTemplate=MoveRow();strip.ItemContainerStyle=MoveContainer();
        strip.Visibility=Visibility.Visible;
        var sheet=new Sheet(owner,"选择"+(side??"")+"技能",strip,false);
        BattleChoice picked=null;
        RoutedEventHandler select=(s,e)=>{
            var row=e.OriginalSource as Button;
            var choice=row==null?null:row.DataContext as BattleChoice;
            if(choice!=null){picked=choice;e.Handled=true;sheet.DialogResult=true;}
        };
        strip.AddHandler(ButtonBase.ClickEvent,select);
        bool accepted=false;
        try {accepted=sheet.ShowDialog()==true && picked!=null;}
        finally {
            strip.RemoveHandler(ButtonBase.ClickEvent,select);sheet.Detach();
            strip.ItemsPanel=oldPanel;strip.ItemTemplate=oldTemplate;strip.ItemContainerStyle=oldStyle;strip.Visibility=visibility;
            var next=accepted?(object)picked:original;
            if(strip.SelectedItem!=next)strip.SelectedItem=next;
        }
        if(accepted && original!=picked && updated!=null)updated();
    }

    static Style MoveContainer()
    {
        var style=new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(UIElement.FocusableProperty,false));
        style.Setters.Add(new Setter(Control.IsTabStopProperty,false));
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        var line=new FrameworkElementFactory(typeof(Border));
        line.SetValue(Border.BorderBrushProperty,BattleHud.Line);line.SetValue(Border.BorderThicknessProperty,new Thickness(0,0,0,1));
        line.AppendChild(presenter);style.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(ListBoxItem)){VisualTree=line}));
        return style;
    }

    static DataTemplate MoveRow()
    {
        return (DataTemplate)XamlReader.Parse(@"<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
        <Button Background='Transparent' BorderThickness='0' Padding='3,6' MinHeight='54' HorizontalContentAlignment='Stretch' AutomationProperties.Name='{Binding Label}'>
          <DockPanel>
            <Image DockPanel.Dock='Left' Source='{Binding ElementIcon}' Width='26' Height='26' Margin='1,0,11,0' ToolTip='{Binding ElementName}'/>
            <TextBlock Name='Tick' DockPanel.Dock='Right' Text='✓' Foreground='{DynamicResource HudAccent}' FontSize='18' Margin='9,0,4,0' VerticalAlignment='Center' Visibility='Hidden'/>
            <StackPanel VerticalAlignment='Center'>
              <TextBlock Text='{Binding Label}' FontSize='15' FontWeight='SemiBold' Foreground='{DynamicResource HudInk}' TextWrapping='Wrap'/>
              <TextBlock Text='{Binding Info}' FontSize='12' Foreground='{DynamicResource HudMuted}' Margin='0,2,0,0'/>
            </StackPanel>
          </DockPanel>
        </Button>
        <DataTemplate.Triggers><DataTrigger Binding='{Binding Path=IsSelected, RelativeSource={RelativeSource AncestorType={x:Type ListBoxItem}}}' Value='True'>
           <Setter TargetName='Tick' Property='Visibility' Value='Visible'/>
        </DataTrigger></DataTemplate.Triggers></DataTemplate>");
    }
}
