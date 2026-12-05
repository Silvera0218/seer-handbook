using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

internal static class BattleSetupLayout
{
    internal static Grid PickerActions(Button remove,Button cancel,Button accept,BattleSetupSkin skin)
    {
        var row=BattleUI.Columns(0,-1,0,0);
        foreach(var action in new[]{remove,cancel,accept})action.MinHeight=44;
        foreach(var secondary in new[]{remove,cancel}) {
            secondary.Background=Brushes.Transparent;secondary.BorderBrush=Brushes.Transparent;
            secondary.Foreground=skin.Muted;secondary.MinWidth=52;
        }
        cancel.IsCancel=true;cancel.Margin=new Thickness(2,0,8,0);
        accept.MinWidth=110;
        BattleUI.Place(row,remove,0);BattleUI.Place(row,cancel,2);BattleUI.Place(row,accept,3);
        row.SizeChanged+=(s,e)=>{
            if(!e.WidthChanged)return;
            bool compact=e.NewSize.Width<520;
            row.ColumnDefinitions[1].Width=compact?new GridLength(5):new GridLength(1,GridUnitType.Star);
            row.ColumnDefinitions[3].Width=compact?new GridLength(1,GridUnitType.Star):GridLength.Auto;
        };
        return row;
    }

    internal static Border EmptySocket(UIElement empty,double size,Brush stroke)
    {
        var ring=new Border {Width=size,Height=size,BorderBrush=stroke,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(size/2),IsHitTestVisible=false,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        ring.SetBinding(UIElement.VisibilityProperty,new Binding("Visibility"){Source=empty});
        return ring;
    }

    internal static void PetCandidates(ListBox list)
    {
        list.ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(typeof(PetRosterPanel)));
        ScrollViewer.SetCanContentScroll(list,true);
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        var tile=new FrameworkElementFactory(typeof(DockPanel));
        tile.SetValue(FrameworkElement.MarginProperty,new Thickness(3));
        tile.SetBinding(FrameworkElement.ToolTipProperty,new Binding("Display"));
        var name=new FrameworkElementFactory(typeof(TextBlock));
        name.SetBinding(TextBlock.TextProperty,new Binding("Label"));
        name.SetValue(TextBlock.TextAlignmentProperty,TextAlignment.Center);
        name.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
        name.SetValue(DockPanel.DockProperty,Dock.Bottom);tile.AppendChild(name);
        var art=new FrameworkElementFactory(typeof(Grid));
        var portrait=new FrameworkElementFactory(typeof(Image));
        portrait.SetValue(FrameworkElement.HeightProperty,38.0);
        portrait.SetValue(RenderOptions.BitmapScalingModeProperty,BitmapScalingMode.HighQuality);
        portrait.SetBinding(Image.SourceProperty,new Binding("PetIcon"));art.AppendChild(portrait);
        var type=new FrameworkElementFactory(typeof(Image));
        type.SetValue(FrameworkElement.WidthProperty,18.0);type.SetValue(FrameworkElement.HeightProperty,18.0);
        type.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left);
        type.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Top);
        type.SetBinding(Image.SourceProperty,new Binding("ElementIcon"));
        type.SetBinding(FrameworkElement.ToolTipProperty,new Binding("ElementName"));art.AppendChild(type);
        tile.AppendChild(art);list.ItemTemplate=new DataTemplate {VisualTree=tile};
        list.PreviewKeyDown+=(s,e)=>{
            var item=list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as ListBoxItem;
            var panel=item==null?null:VisualTreeHelper.GetParent(item) as PetRosterPanel;
            if(panel==null || Keyboard.Modifiers!=ModifierKeys.None)return;
            int step;
            switch(e.Key) {
                case Key.Left:step=-1;break;
                case Key.Right:step=1;break;
                case Key.Up:step=-panel.Columns;break;
                case Key.Down:step=panel.Columns;break;
                default:return;
            }
            e.Handled=true;
            int next=Math.Max(0,Math.Min(list.Items.Count-1,list.SelectedIndex+step));
            list.SelectedIndex=next;list.ScrollIntoView(list.SelectedItem);
            list.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>{
                var chosen=list.ItemContainerGenerator.ContainerFromIndex(next) as ListBoxItem;
                if(chosen!=null && list.IsKeyboardFocusWithin && list.SelectedIndex==next)chosen.Focus();
            }));
        };
    }

    internal static Grid Loadout(StackPanel basics,TabControl tabs,TextBlock[] values)
    {
        var form=new StackPanel();
        form.Children.Add(basics);
        var stats=new StackPanel {Margin=new Thickness(0,18,0,0)};
        var title=BattleHud.Text("当前能力",14,BattleHud.Ink);
        title.FontWeight=FontWeights.SemiBold;stats.Children.Add(title);
        var six=new UniformGrid {Columns=2,Margin=new Thickness(0,4,0,0)};
        for(int i=0;i<values.Length;i++) {
            var row=new DockPanel {Margin=new Thickness(0,0,12,0)};
            var number=BattleHud.Text("",17,BattleHud.Ink);
            number.FontWeight=FontWeights.SemiBold;number.HorizontalAlignment=HorizontalAlignment.Right;
            number.SetBinding(TextBlock.TextProperty,new Binding("Text"){Source=values[i]});
            DockPanel.SetDock(number,Dock.Right);row.Children.Add(number);
            row.Children.Add(BattleHud.Text(BattleCatalog.Names[i],11,BattleHud.Muted));
            var line=new Border {Child=row,Margin=new Thickness(0,0,8,0),Padding=new Thickness(0,4,0,4)};
            six.Children.Add(line);
        }
        stats.Children.Add(six);form.Children.Add(stats);
        var aside=new Border {Child=form,BorderBrush=BattleHud.Line,VerticalAlignment=VerticalAlignment.Top};
        tabs.VerticalAlignment=VerticalAlignment.Top;
        var grid=BattleUI.Columns(-1,0,235);
        grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
        BattleUI.Place(grid,tabs,0);BattleUI.Place(grid,aside,2);
        Action<bool> arrange=wide=>{
            grid.ColumnDefinitions[1].Width=new GridLength(wide?24:0);
            grid.ColumnDefinitions[2].Width=new GridLength(wide?235:0);
            Grid.SetColumn(aside,wide?2:0);Grid.SetRow(aside,wide?0:1);
            stats.Visibility=wide?Visibility.Visible:Visibility.Collapsed;
            aside.BorderThickness=wide?new Thickness(1,0,0,0):new Thickness(0);
            aside.Padding=wide?new Thickness(15,0,0,0):new Thickness(0);
            aside.Margin=new Thickness(0,wide?0:8,0,0);
        };
        arrange(false);
        grid.SizeChanged+=(s,e)=>{if(e.WidthChanged)arrange(e.NewSize.Width>=715);};
        return grid;
    }

    internal static Grid Skills(Button[] slots)
    {
        var layout=BattleUI.Columns(-1,-1);
        foreach(var slot in slots) {
            layout.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            slot.MinHeight=44;layout.Children.Add(slot);
        }
        Action<bool> arrange=wide=>{
            for(int i=0;i<slots.Length;i++) {
                bool pair=wide && i<4;
                Grid.SetRow(slots[i],wide?i/2:i);Grid.SetColumn(slots[i],pair?i%2:0);
                Grid.SetColumnSpan(slots[i],pair?1:2);
                slots[i].Margin=new Thickness(pair && i%2==1?14:0,0,pair && i%2==0?14:0,0);
            }
        };
        arrange(false);
        layout.SizeChanged+=(s,e)=>{if(e.WidthChanged)arrange(e.NewSize.Width>=590);};
        return layout;
    }
}
