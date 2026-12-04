using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

// Both the equipped slots and the inventory use the application's thumbnail cache.
internal sealed class BattleIcon : Image
{
    readonly ArtImages art;
    string kind, fallbackKind;
    CancellationTokenSource request;
    int itemId, fallbackId;

    internal BattleIcon(ArtImages art, string kind, double size)
    {
        this.art = art;
        this.kind = kind;
        Width = Height = size;
        Stretch = Stretch.Uniform;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Loaded += (s,e) => Load();
        Unloaded += (s,e) => Cancel();
        Visibility = Visibility.Collapsed;
    }

    internal void SetItem(int id)
    {
        SetItem(kind,id,null,0);
    }

    internal void SetItem(string primaryKind,int id,string alternative,int alternativeId)
    {
        if (itemId==id && kind==primaryKind && fallbackKind==alternative && fallbackId==alternativeId) return;
        Cancel();
        kind=primaryKind;itemId=id;fallbackKind=alternative;fallbackId=alternativeId;
        Visibility = id == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (IsLoaded) Load();
    }

    void Cancel()
    {
        if (request != null) { request.Cancel(); request.Dispose(); request=null; }
        Source = null;
    }

    async void Load()
    {
        if (art == null || itemId == 0 || request != null) return;
        request = new CancellationTokenSource();
        var token=request.Token;
        await art.Show(kind,itemId,this,null,token,true);
        if(!token.IsCancellationRequested && Source==null && fallbackId>0)
            await art.Show(fallbackKind,fallbackId,this,null,token,true);
    }
}

internal sealed class BattleGearSlot
{
    internal readonly Button Button;
    readonly string label;
    readonly BattleIcon icon;
    readonly TextBlock name;
    readonly TextBlock add;

    internal BattleGearSlot(ArtImages art, string kind, string label, Action choose)
    {
        this.label = label;
        Button = BattleUI.Button("", choose, false);
        Button.Margin = new Thickness(2);
        Button.MinHeight = 112;
        Button.Padding = new Thickness(4,5,4,5);
        Button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var stack = new StackPanel();
        var caption = BattleUI.Text(label, 11, BattleUI.Muted);
        caption.TextAlignment = TextAlignment.Center;
        stack.Children.Add(caption);
        icon = new BattleIcon(art, kind, 57);
        add = BattleUI.Text("+",27,BattleUI.Accent);
        add.HorizontalAlignment = HorizontalAlignment.Center;
        add.TextAlignment = TextAlignment.Center;
        var center = new Grid();
        center.Children.Add(add);
        center.Children.Add(icon);
        var socket = new Border { Child=center, Width=63, Height=63, Margin=new Thickness(0,3,0,3),
            Background=Brushes.White, BorderBrush=BattleUI.Line, BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(13), HorizontalAlignment=HorizontalAlignment.Center };
        stack.Children.Add(socket);
        name = BattleUI.Text("选择", 13, BattleUI.Ink);
        name.TextAlignment = TextAlignment.Center;
        name.FontWeight = FontWeights.SemiBold;
        stack.Children.Add(name);
        Button.Content = stack;
        SetItem(0,null,null);
    }

    internal void SetItem(int id, string itemName, string info)
    {
        icon.SetItem(id);
        add.Visibility = id==0 ? Visibility.Visible : Visibility.Collapsed;
        name.Text = id == 0 ? "选择" : itemName;
        name.Foreground = id == 0 ? BattleUI.Accent : BattleUI.Ink;
        Button.Background = id == 0 ? BattleUI.Paper : Brushes.White;
        Button.ToolTip = id == 0 ? "选择" + label : itemName + (string.IsNullOrWhiteSpace(info) ? "" : "\n" + info);
        AutomationProperties.SetName(Button, label + "，" + (id == 0 ? "空槽" : itemName));
    }
}

// Only visible grid rows receive WPF controls or start image downloads.
internal sealed class BattleInventoryList : ListBox
{
    readonly BattleInventoryPicker picker;

    internal BattleInventoryList(BattleInventoryPicker picker)
    {
        this.picker = picker;
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ScrollViewer.SetCanContentScroll(this, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(this, true);
        VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(FocusableProperty,false));
        var template = new ControlTemplate(typeof(ListBoxItem));
        template.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        style.Setters.Add(new Setter(TemplateProperty,template));
        ItemContainerStyle = style;
    }

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element,item);
        var cells = new UniformGrid { Rows = 1, Columns = picker.Columns };
        foreach (BattleChoice choice in (List<BattleChoice>)item)
            cells.Children.Add(picker.MakeTile(choice));
        ((ListBoxItem)element).Content = cells;
    }

    protected override void ClearContainerForItemOverride(DependencyObject element, object item)
    {
        ((ListBoxItem)element).Content = null;
        base.ClearContainerForItemOverride(element,item);
    }
}

internal sealed class BattleInventoryPicker : Window
{
    readonly ArtImages art;
    readonly string kind;
    readonly BattleChoice[] all;
    int equipped;
    readonly BattleMarkPanel markPanel;
    internal MarkFilterState FilterState { get; private set; }
    readonly int[] corners={0,5,4,3,2};
    readonly Button[] cornerButtons=new Button[5];
    readonly Button[] gearFilters=new Button[3];
    int gearCategory;
    Button filterButton, moreCorners;
    readonly TextBox search;
    readonly BattleInventoryList grid;
    readonly TextBlock detail, empty;
    readonly Button accept, remove;
    BattleChoice candidate;
    List<BattleChoice> matches;
    event Action SelectionUpdated;
    internal int Columns { get; private set; }
    internal int? Result { get; private set; }

    internal BattleInventoryPicker(Window owner, string title, ArtImages art, string kind,
        IEnumerable<BattleChoice> choices, int selected, BattleMarkPanel marks=null, MarkFilterState filters=null)
    {
        this.art = art;
        this.kind = kind;
        markPanel=marks;
        FilterState=(filters??new MarkFilterState()).Copy();
        equipped = selected;
        all = choices.ToArray();
        candidate = all.FirstOrDefault(x => x.Id == selected);
        Owner = owner;
        HandbookTheme.Apply(this);
        Title = title;
        Width = Math.Min(marks==null?636:905, SystemParameters.WorkArea.Width);
        Height = Math.Min(marks==null?584:670, SystemParameters.WorkArea.Height);
        MinWidth = Math.Min(320, Width);
        MinHeight = Math.Min(marks==null?350:560, Height);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Background = BattleUI.Paper;
        UseLayoutRounding = true;
        var root = new DockPanel { Margin = new Thickness(16) };
        Content = root;
        search = BattleUI.NumberBox("搜索装备名称或编号");
        var field = BattleUI.Field("搜索名称或编号", search);
        field.Margin = new Thickness(0,0,0,10);
        DockPanel.SetDock(field,Dock.Top);
        root.Children.Add(field);
        if(marks==null && (kind=="suit" || kind=="cloth")) {
            string name=kind=="suit"?"套装":"目镜";
            var bar=new UniformGrid {Rows=1,Margin=new Thickness(0,0,0,8)};
            string[] labels={"全部"+name,"能力"+name,"外观"+name};
            for(int i=0;i<labels.Length;i++) {
                int choice=i;
                var button=BattleUI.Button(labels[i],()=>{gearCategory=choice;Filter();},false);
                gearFilters[i]=button;button.Margin=new Thickness(2,0,2,0);bar.Children.Add(button);
            }
            DockPanel.SetDock(bar,Dock.Top);root.Children.Add(bar);
        }
        if(marks!=null)
        {
            var bar=new DockPanel { Margin=new Thickness(0,0,0,8) };
            filterButton=BattleUI.Button("筛选",OpenMarkFilter,false);
            filterButton.Margin=new Thickness(5,0,0,0);
            DockPanel.SetDock(filterButton,Dock.Right);
            bar.Children.Add(filterButton);
            var categories=new UniformGrid{Rows=1};
            string[] captions={"全部","五角","四角","三角","二角"};
            for(int i=0;i<corners.Length;i++)
            {
                int index=i;
                var button=BattleUI.Button(captions[i],()=>{FilterState.Corners=corners[index];Filter();},false);
                button.Padding=new Thickness(3);
                button.Margin=new Thickness(1);
                cornerButtons[i]=button;
                categories.Children.Add(button);
            }
            moreCorners=BattleUI.Button("更多 ▾",OpenMoreCorners,false);
            moreCorners.Padding=new Thickness(1);
            moreCorners.Margin=new Thickness(1);
            moreCorners.ToolTip="一角、六角";
            var extra=new ContextMenu { PlacementTarget=moreCorners,Placement=PlacementMode.Bottom,
                FontFamily=FontFamily,MinWidth=88 };
            foreach(int horns in new[]{1,6})
            {
                var item=new MenuItem {Header=horns==1?"一角":"六角",Tag=horns,IsCheckable=true};
                item.Click+=(s,e)=>{FilterState.Corners=(int)item.Tag;Filter();};
                extra.Items.Add(item);
            }
            moreCorners.ContextMenu=extra;
            categories.Children.Add(moreCorners);
            bar.Children.Add(categories);
            DockPanel.SetDock(bar,Dock.Top);
            root.Children.Add(bar);
        }

        var footer = new StackPanel { Margin = new Thickness(0,8,0,0) };
        detail = BattleUI.Text("",12,BattleUI.Muted);
        var detailScroll = new ScrollViewer { Content=detail, MaxHeight=72,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
        footer.Children.Add(detailScroll);
        var actions = new DockPanel { Margin=new Thickness(0,8,0,0) };
        remove = BattleUI.Button("卸下", () => { Result=0; DialogResult=true; }, false);
        remove.IsEnabled = equipped != 0;
        remove.HorizontalAlignment = HorizontalAlignment.Left;
        DockPanel.SetDock(remove,Dock.Left);
        actions.Children.Add(remove);
        var right = new StackPanel { Orientation=Orientation.Horizontal, HorizontalAlignment=HorizontalAlignment.Right };
        var cancel = BattleUI.Button("取消", Close, false);
        cancel.Margin = new Thickness(0,0,6,0);
        right.Children.Add(cancel);
        accept = BattleUI.Button("装备", Confirm, true);
        accept.IsDefault = true;
        right.Children.Add(accept);
        actions.Children.Add(right);
        footer.Children.Add(actions);
        DockPanel.SetDock(footer,Dock.Bottom);
        root.Children.Add(footer);

        var center = new Grid();
        grid = new BattleInventoryList(this);
        AutomationProperties.SetName(grid, "装备背包");
        center.Children.Add(grid);
        empty = BattleUI.Text("没有匹配的装备",14,BattleUI.Muted);
        empty.HorizontalAlignment = HorizontalAlignment.Center;
        center.Children.Add(empty);
        if(marks==null)root.Children.Add(center);
        else
        {
            var columns=BattleUI.Columns(-1,9,243);
            columns.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            columns.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            var card=BattleUI.Card(marks);
            card.VerticalAlignment=VerticalAlignment.Top;
            card.Padding=new Thickness(10);
            BattleUI.Place(columns,center,0);
            BattleUI.Place(columns,card,2);
            Grid.SetRowSpan(center,2);
            root.Children.Add(columns);
            columns.SizeChanged+=(s,e)=>{
                bool narrow=columns.ActualWidth<621;
                Grid.SetColumnSpan(card,narrow?3:1);
                Grid.SetColumnSpan(center,narrow?3:1);
                Grid.SetRow(center,narrow?1:0);
                Grid.SetRowSpan(center,narrow?1:2);
                Grid.SetColumn(card,narrow?0:2);
                card.Margin=narrow?new Thickness(0,0,0,5):new Thickness(0);
            };
            marks.SlotChanged+=()=>{
                equipped=marks.Equipped;
                candidate=all.FirstOrDefault(x=>x.Id==equipped);
                remove.IsEnabled=equipped!=0;
                Filter();
            };
        }
        Columns = 4;
        Filter();
        grid.SizeChanged += (s,e) => {
            int count = Math.Max(1,(int)((grid.ActualWidth - SystemParameters.VerticalScrollBarWidth)/101));
            if (count != Columns) { Columns=count; BindRows(); }
        };
        search.TextChanged += (s,e) => Filter();
        PreviewKeyDown += (s,e) => { if (e.Key == Key.Escape) { Close(); e.Handled=true; } };
        Loaded += (s,e) => search.Focus();
    }

    void OpenMarkFilter()
    {
        var next=MarkFilterWindow.Pick(this,FilterState);
        if(next==null)return;
        FilterState=next;
        Filter();
    }

    void OpenMoreCorners()
    {
        moreCorners.ContextMenu.IsOpen=true;
    }

    void Filter()
    {
        string query = search.Text.Trim();
        var matching=all.Where(x=>x.Label.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 || x.Id.ToString().Contains(query));
        if(gearFilters[0]!=null) {
            if(gearCategory!=0)matching=matching.Where(x=>x.IsAbility==(gearCategory==1));
            for(int i=0;i<gearFilters.Length;i++)MarkFilterWindow.Select(gearFilters[i],i==gearCategory);
        }
        if(markPanel!=null)
        {
            matching=matching.Where(x=>markPanel.CanEquip(x.Mark) && FilterState.Matches(x.Mark.Horns,x.Mark.Owners.Length!=0));
            for(int i=0;i<corners.Length;i++)MarkFilterWindow.Select(cornerButtons[i],FilterState.Corners==corners[i]);
            bool more=FilterState.Corners==1 || FilterState.Corners==6;
            moreCorners.Content=more?(FilterState.Corners==1?"一角 ▾":"六角 ▾"):"更多 ▾";
            AutomationProperties.SetName(moreCorners,more?"其他角数，已选"+moreCorners.Content:"更多角数，一角或六角");
            MarkFilterWindow.Select(moreCorners,more);
            foreach(MenuItem item in moreCorners.ContextMenu.Items)item.IsChecked=(int)item.Tag==FilterState.Corners;
            filterButton.Content=FilterState.Owner!=0 || FilterState.Sort!=0?"已筛选":"筛选";
            filterButton.ToolTip=MarkFilterState.Owners[FilterState.Owner]+" · "+MarkFilterState.Sorts[FilterState.Sort];
        }
        matches=matching.OrderByDescending(x=>x.Id.ToString()==query || x.Label==query)
            .ThenByDescending(x=>markPanel==null?0:FilterState.Score(x.Mark.Stats)).ToList();
        if (candidate != null && !matches.Contains(candidate)) candidate=null;
        BindRows();
        RefreshSelection();
    }

    void BindRows()
    {
        var rows = new List<List<BattleChoice>>();
        for (int start = 0; start < matches.Count; start += Columns)
            rows.Add(matches.GetRange(start,Math.Min(Columns,matches.Count-start)));
        grid.ItemsSource = rows;
        empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (rows.Count > 0)
            grid.ScrollIntoView(candidate == null ? rows[0] : rows.FirstOrDefault(r=>r.Contains(candidate)) ?? rows[0]);
    }

    void RefreshSelection()
    {
        accept.IsEnabled = candidate != null;
        detail.Text = candidate == null ? "" : candidate.Label + "   #" + candidate.Id +
            (string.IsNullOrEmpty(candidate.Info) ? "" : "\n"+candidate.Info);
        detail.ToolTip = candidate == null ? null : candidate.Original ?? detail.Text;
        if(markPanel!=null)markPanel.Preview(candidate==null?(int?)null:candidate.Id);
        if (SelectionUpdated != null) SelectionUpdated();
    }

    void Confirm()
    {
        if (candidate == null) return;
        Result = candidate.Id;
        DialogResult = true;
    }

    internal Button MakeTile(BattleChoice choice)
    {
        var button = BattleUI.Button("", () => { candidate=choice; RefreshSelection(); }, false);
        button.Margin = new Thickness(3);
        button.Padding = new Thickness(3);
        button.Height = 124;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(button,choice.Label + " " + choice.Id);
        string full=string.IsNullOrWhiteSpace(choice.Original)?choice.Info:choice.Original;
        button.ToolTip = choice.Label + "　#" + choice.Id + (string.IsNullOrEmpty(full) ? "" : "\n"+full);
        var stack = new StackPanel();
        var icon = new BattleIcon(art,kind,60);
        icon.SetItem(choice.ArtId!=0?choice.ArtId:choice.Id);
        stack.Children.Add(icon);
        var name = BattleUI.Text(choice.Label,12,BattleUI.Ink);
        name.TextAlignment = TextAlignment.Center;
        name.MaxHeight = 34;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        stack.Children.Add(name);
        var state = BattleUI.Text("",10,BattleUI.Accent);
        state.TextAlignment=TextAlignment.Center;
        stack.Children.Add(state);
        button.Content = stack;
        Action update = () => {
            bool active = candidate == choice;
            button.Background = active ? BattleUI.Selected : Brushes.White;
            button.BorderBrush = active ? BattleUI.Accent : BattleUI.Line;
            button.BorderThickness = new Thickness(active ? 2 : 1);
            state.Text = choice.Id == equipped ? "已装备" : active ? "已选中" : "";
        };
        update();
        button.Loaded += (s,e) => { SelectionUpdated+=update; update(); };
        button.Unloaded += (s,e) => { SelectionUpdated-=update; };
        button.MouseDoubleClick += (s,e) => { candidate=choice; Confirm(); e.Handled=true; };
        return button;
    }
}
