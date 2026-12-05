using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

public sealed partial class Handbook {
    bool phoneDetail, detailRendered, previousPhone;
    double? directoryOffset;
    bool PhoneLayout { get { return (window.ActualWidth>0?window.ActualWidth:window.Width)<760; } }

    void InitializeDirectoryNavigation() {
        var sectionsBar=Find<ListBox>("PhoneSections");
        sectionsBar.ItemsSource=new[]{
            new {Title="精灵",Glyph="\uE77B"},new {Title="皮肤",Glyph="\uE790"},
            new {Title="套装",Glyph="\uE7B8"},new {Title="刻印",Glyph="\uE734"},new {Title="资料",Glyph="\uE8F1"}};
        sectionsBar.SelectionChanged+=(s,e)=>{if(!configuring) OpenDirectory(sectionsBar.SelectedIndex,null,null);};
        Find<Button>("DirectoryBack").Click+=(s,e)=>ReturnToDirectory();
        var more=Find<Button>("DirectoryMore");
        var menu=new ContextMenu {PlacementTarget=more,Placement=PlacementMode.Bottom};
        var cache=new MenuItem {Header="图片缓存"};cache.Click+=(s,e)=>CacheWindow.Open(window,art,originals);
        var credits=new MenuItem {Header="来源与鸣谢"};credits.Click+=(s,e)=>ShowCredits();
        menu.Items.Add(cache);menu.Items.Add(credits);more.ContextMenu=menu;
        more.Click+=(s,e)=>{menu.IsOpen=true;};

        var portrait=Find<Image>("Portrait");portrait.Cursor=Cursors.Hand;
        Point? press=null;
        portrait.PreviewMouseLeftButtonDown+=(s,e)=>{press=e.GetPosition(portrait);};
        portrait.MouseLeave+=(s,e)=>{press=null;};
        portrait.PreviewMouseWheel+=(s,e)=>{press=null;};
        portrait.MouseMove+=(s,e)=>{if(press.HasValue && (e.GetPosition(portrait)-press.Value).Length>6)press=null;};
        portrait.PreviewMouseLeftButtonUp+=(s,e)=>{
            bool tapped=press.HasValue && (e.GetPosition(portrait)-press.Value).Length<=6;press=null;
            if(tapped && portrait.Source!=null && Find<Button>("Zoom").IsEnabled){e.Handled=true;ZoomArt();}
        };

        Entry pressedRow=null;Point listPress=new Point();double pressOffset=0;
        results.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler((s,e)=>{
            if(e.ChangedButton!=MouseButton.Left)return;
            var tile=ItemsControl.ContainerFromElement(results,e.OriginalSource as DependencyObject) as ListBoxItem;
            pressedRow=tile==null?null:tile.Content as Entry;listPress=e.GetPosition(results);
            var viewport=pressedRow==null?null:ListViewport(pressedRow);pressOffset=viewport==null?0:viewport.VerticalOffset;
        }),true);
        results.AddHandler(Mouse.MouseMoveEvent,new MouseEventHandler((s,e)=>{
            if(pressedRow!=null && (e.GetPosition(results)-listPress).Length>6)pressedRow=null;
        }),true);
        results.AddHandler(Mouse.MouseWheelEvent,new MouseWheelEventHandler((s,e)=>{pressedRow=null;}),true);
        results.AddHandler(Mouse.MouseUpEvent,new MouseButtonEventHandler((s,e)=>{
            if(e.ChangedButton!=MouseButton.Left)return;
            var row=ItemsControl.ContainerFromElement(results,e.OriginalSource as DependencyObject) as ListBoxItem;
            var hit=pressedRow;pressedRow=null;
            if(row==null || hit==null || row.Content!=hit || (e.GetPosition(results)-listPress).Length>6)return;
            var viewport=ListViewport(hit);if(viewport!=null && Math.Abs(viewport.VerticalOffset-pressOffset)>.5)return;
            if(PhoneLayout) {OpenDirectoryEntry(row.Content as Entry);e.Handled=true;}
            else phoneDetail=true;
        }),true);
        results.PreviewKeyDown+=(s,e)=>{
            if(PhoneLayout && e.Key==Key.Enter && Current!=null){OpenDirectoryEntry(Current,true);e.Handled=true;}
        };
        search.KeyDown+=(s,e)=>{
            if(!PhoneLayout || e.Key!=Key.Enter)return;
            if(searchTimer.IsEnabled){searchTimer.Stop();Filter(null);}
            if(Current!=null){OpenDirectoryEntry(Current,true);e.Handled=true;}
        };
        window.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){
                if(PhoneLayout && phoneDetail)ReturnToDirectory(false);
                search.Focus();search.SelectAll();e.Handled=true;
            } else if(PhoneLayout && phoneDetail && (e.Key==Key.Escape || e.Key==Key.BrowserBack ||
                      (Keyboard.Modifiers==ModifierKeys.Alt && (e.Key==Key.Left || e.SystemKey==Key.Left)))){
                ReturnToDirectory();e.Handled=true;
            }
        };
        window.SizeChanged+=(s,e)=>{
            bool changed=previousPhone!=PhoneLayout;previousPhone=PhoneLayout;
            UpdateDirectoryShell();
            if(section==null)return;
            if(PhoneLayout && !phoneDetail) ReleaseHiddenEntry();
            else if(!detailRendered) ShowEntry();
            else if(changed && section==Pets && tabs.SelectedIndex<=1 && activeProfile!=null)ShowPetTab();
            LayoutPetPage();
        };
    }

    void OpenDirectoryEntry(Entry entry,bool fromKeyboard=false) {
        if(entry==null)return;
        results.SelectedItem=entry;
        var viewport=ListViewport(entry);directoryOffset=viewport==null?(double?)null:viewport.VerticalOffset;
        phoneDetail=true;
        UpdateDirectoryShell();
        ShowEntry();
        if(fromKeyboard)Find<Button>("DirectoryBack").Focus();
    }

    void ReturnToDirectory(bool focusSelection=true) {
        var selected=Current;
        var offset=directoryOffset;directoryOffset=null;
        phoneDetail=false;
        UpdateDirectoryShell();
        ReleaseHiddenEntry();
        if(!focusSelection || selected==null)return;
        window.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
            if(phoneDetail || !PhoneLayout || Current!=selected)return;
            var viewport=ListViewport(selected);
            if(offset.HasValue && viewport!=null)viewport.ScrollToVerticalOffset(offset.Value);else results.ScrollIntoView(selected);
            var tile=results.ItemContainerGenerator.ContainerFromItem(selected) as ListBoxItem;
            if(tile!=null)tile.Focus();else results.Focus();
        }));
    }

    ScrollViewer ListViewport(Entry selected) {
        var row=results.ItemContainerGenerator.ContainerFromItem(selected) as Visual;
        var panel=row==null?null:VisualTreeHelper.GetParent(row) as IScrollInfo;
        return panel==null?null:panel.ScrollOwner;
    }

    void ReleaseHiddenEntry() {
        if(!detailRendered)return;
        ResetPage();detailRendered=false;
    }

    static Visibility VisibleWhen(bool visible) {return visible?Visibility.Visible:Visibility.Collapsed;}

    void UpdateDirectoryShell() {
        bool phone=PhoneLayout, detail=phone && phoneDetail;
        Find<Border>("DirectoryPane").Visibility=VisibleWhen(!detail);
        Find<ScrollViewer>("Scroll").Visibility=VisibleWhen(!phone || detail);
        Find<ColumnDefinition>("ListWidth").Width=phone?(detail?new GridLength(0):new GridLength(1,GridUnitType.Star)):
            new GridLength(window.ActualWidth<1000?212:268);
        Grid.SetColumnSpan(Find<Border>("DirectoryPane"),phone && !detail?2:1);
        Find<Border>("DesktopNavigation").Visibility=VisibleWhen(!phone);
        Find<Border>("PhoneNavigation").Visibility=VisibleWhen(phone && !detail);
        Find<WrapPanel>("DirectoryFoot").Visibility=VisibleWhen(!phone);
        Find<Button>("DirectoryMore").Visibility=VisibleWhen(phone && !detail);
        Find<StackPanel>("Brand").Visibility=VisibleWhen(!detail);
        Find<Button>("Battle").Visibility=VisibleWhen(!detail);
        Find<Button>("DirectoryBack").Visibility=VisibleWhen(detail);
        var sectionLabel=Find<TextBlock>("Section");sectionLabel.Visibility=VisibleWhen(!phone);
        Find<TextBlock>("BackCaption").Text=sectionLabel.Text;
        Find<Border>("BrandGlyph").Visibility=VisibleWhen(!phone);
        var brand=Find<TextBlock>("BrandTitle");brand.Text=phone?sectionLabel.Text:"赛尔号手册";
        brand.Margin=new Thickness(phone?4:9,0,0,0);
        Find<RowDefinition>("HeaderHeight").Height=new GridLength(phone?52:62);
        Find<Border>("TopBar").Padding=new Thickness(phone?12:20,0,phone?12:20,0);
        Find<StackPanel>("DirectoryTools").Margin=phone?new Thickness(16,13,16,4):new Thickness(18,21,18,7);
        Find<TextBlock>("DirectoryEmpty").Visibility=VisibleWhen(phone && !detail && results.Items.Count==0);
        if(showingRoster) {
            bool searchRows=phone && !string.IsNullOrWhiteSpace(search.Text);
            results.ItemsPanel=searchRows?directoryPanel:rosterPanel;
            results.ItemTemplate=searchRows?directoryTemplate:phone?(DataTemplate)window.FindResource("PhonePetTile"):rosterTemplate;
            results.ItemContainerStyle=searchRows?directoryItemStyle:phone?(Style)window.FindResource("PhonePetItem"):rosterItemStyle;
        }

        bool shortFilters=phone && section==Pets;
        var element=Find<Button>("Elements");
        Grid.SetColumn(element,shortFilters?1:0);Grid.SetRow(element,shortFilters?0:1);
        Find<ColumnDefinition>("ElementColumn").Width=shortFilters?new GridLength(1,GridUnitType.Star):new GridLength(0);
        element.Margin=shortFilters?new Thickness(6,9,0,0):new Thickness(0,6,0,0);
        filter.MinHeight=phone?36:29;
        search.MinHeight=phone?32:25;
        double side=phone?0:window.ActualWidth<1000?15:26;
        Find<StackPanel>("Detail").Margin=new Thickness(side,phone?0:20,side,phone?16:20);
        Find<Grid>("Shell").Background=phone?Brushes.White:Canvas;
        Find<StackPanel>("DetailPane").Margin=phone?new Thickness(16,0,16,0):new Thickness(0);
        var surface=Find<Border>("BodySurface");
        surface.Margin=new Thickness(0,phone?5:12,0,0);surface.Padding=phone?new Thickness(0,6,0,0):new Thickness(17,12,17,12);
        Find<Border>("WornSection").Visibility=VisibleWhen(!phone);
        tabs.ItemsPanel=(ItemsPanelTemplate)window.FindResource(phone?"EqualTabs":"Across");
        tabs.ItemContainerStyle=(Style)window.FindResource(phone?"PhoneDetailTab":"DetailTab");
    }
}
