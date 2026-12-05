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
    readonly BattleSetupSkin skin;
    readonly BattleIcon icon;
    readonly TextBlock name;
    readonly TextBlock add;
    readonly TextBlock effect;

    internal BattleGearSlot(ArtImages art, string kind, string label, Action choose,BattleSetupSkin skin)
    {
        this.label = label;
        this.skin=skin;
        Button = skin.Button("", choose, false);
        BattleSetupSkin.Flat(Button);
        bool expanded=skin.Hud && kind!="mark";
        Button.Margin = new Thickness(1,0,1,1);
        Button.MinHeight = expanded?68:96;
        Button.Padding = new Thickness(3,5,3,5);
        Button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var caption = skin.Text(label, 11, skin.Muted);
        icon = new BattleIcon(art, kind, expanded?50:54);
        add = skin.Text("+",27,skin.Accent);
        add.HorizontalAlignment = HorizontalAlignment.Center;
        add.TextAlignment = TextAlignment.Center;
        var center = new Grid {Width=expanded?59:62,Height=expanded?56:62,VerticalAlignment=VerticalAlignment.Center};
        if(kind=="mark") {
            center.Children.Add(BattleSetupLayout.EmptySocket(add,48,skin.Line));
        }
        center.Children.Add(add);
        center.Children.Add(icon);
        name = skin.Text("",expanded?16:13,skin.Ink);
        name.FontWeight = FontWeights.SemiBold;
        if(expanded) {
            var row=BattleUI.Columns(65,-1,15);
            BattleUI.Place(row,center,0);
            var text=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            text.Children.Add(caption);text.Children.Add(name);
            effect=skin.Text("",12,skin.Muted);effect.LineHeight=18;
            effect.Margin=new Thickness(0,2,0,0);text.Children.Add(effect);
            BattleUI.Place(row,text,1);
            BattleUI.Place(row,skin.Text("›",19,skin.Muted),2);
            Button.Content=row;
        } else {
            var stack=new StackPanel();
            caption.TextAlignment=name.TextAlignment=TextAlignment.Center;
            stack.Children.Add(caption);stack.Children.Add(center);stack.Children.Add(name);
            Button.Content=stack;
        }
        SetItem(0,null,null);
    }

    internal void SetEffect(string value)
    {
        if(effect==null)return;
        effect.Text=value??"";
        effect.Visibility=effect.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
    }

    internal void SetItem(int id, string itemName, string info)
    {
        icon.SetItem(id);
        Update(id==0,itemName,info);
    }

    internal void SetTitle(BattleBonusChoice title)
    {
        if(title!=null && title.TitleArtId>0)icon.SetItem("title",title.TitleArtId,"achieve",title.AchievementIconId);
        else icon.SetItem("achieve",title==null?0:title.AchievementIconId,null,0);
        Update(title==null,title==null?null:title.Name,title==null?null:title.Description);
    }

    void Update(bool vacant,string itemName,string info)
    {
        add.Visibility=vacant?Visibility.Visible:Visibility.Collapsed;
        name.Text=vacant?"未装备":itemName;
        name.Foreground=vacant?skin.Accent:skin.Ink;
        Button.ToolTip=vacant?"选择"+label:itemName+(string.IsNullOrWhiteSpace(info)?"":"\n"+info);
        AutomationProperties.SetName(Button,label+"，"+(vacant?"空槽":itemName));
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
    readonly BattleSetupSkin skin;
    readonly bool staged;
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
    readonly Button[] ownerOptions=new Button[3],sortOptions=new Button[6];
    FrameworkElement inlineFilters,markCard;
    bool compactMarks,pendingRemoval;
    readonly TextBox search;
    readonly BattleInventoryList grid;
    readonly TextBlock detail, empty;
    BattleIcon inspectionIcon;
    TextBlock itemClass, sourceText, calculationText;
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
        skin=BattleSetupSkin.From(owner);
        staged=skin.UseCompactActions(owner);
        skin.Apply(this);
        Title = title;
        Width = Math.Min(marks==null?(skin.Hud?845:636):905, SystemParameters.WorkArea.Width);
        Height = Math.Min(marks==null?584:670, SystemParameters.WorkArea.Height);
        MinWidth = Math.Min(320, Width);
        MinHeight = Math.Min(marks==null?350:560, Height);
        skin.FitOwner(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Background = skin.Canvas;
        UseLayoutRounding = true;
        var root = new DockPanel { Margin = new Thickness(16) };
        Content = root;
        search = skin.Box("搜索装备名称或编号");
        var field = skin.Field("搜索名称或编号", search);
        field.Margin = new Thickness(0,0,0,10);
        DockPanel.SetDock(field,Dock.Top);
        root.Children.Add(field);
        if(marks==null && (kind=="suit" || kind=="cloth")) {
            string name=kind=="suit"?"套装":"目镜";
            var bar=new UniformGrid {Rows=1,Margin=new Thickness(0,0,0,8)};
            string[] labels={"全部"+name,"能力"+name,"外观"+name};
            for(int i=0;i<labels.Length;i++) {
                int choice=i;
                var button=skin.Button(labels[i],()=>{gearCategory=choice;Filter();},false);
                gearFilters[i]=button;button.Margin=new Thickness(2,0,2,0);bar.Children.Add(button);
            }
            DockPanel.SetDock(bar,Dock.Top);root.Children.Add(bar);
        }
        if(marks!=null)
        {
            var bar=new DockPanel { Margin=new Thickness(0,0,0,8) };
            filterButton=skin.Button("筛选",OpenMarkFilter,false);
            if(staged)BattleSetupSkin.Flat(filterButton);
            filterButton.Margin=new Thickness(5,0,0,0);
            DockPanel.SetDock(filterButton,Dock.Right);
            bar.Children.Add(filterButton);
            var categories=new UniformGrid{Rows=1};
            string[] captions={"全部","五角","四角","三角","二角"};
            for(int i=0;i<corners.Length;i++)
            {
                int index=i;
                var button=skin.Button(captions[i],()=>{FilterState.Corners=corners[index];Filter();},false);
                button.Padding=new Thickness(3);
                button.Margin=new Thickness(1);
                cornerButtons[i]=button;
                categories.Children.Add(button);
            }
            moreCorners=skin.Button("更多 ▾",OpenMoreCorners,false);
            moreCorners.Padding=new Thickness(1);
            moreCorners.Margin=new Thickness(1);
            moreCorners.ToolTip="一角、六角";
            var extra=new ContextMenu { PlacementTarget=moreCorners,Placement=PlacementMode.Bottom,
                FontFamily=FontFamily,MinWidth=88 };
            if(skin.Hud){extra.Background=skin.Surface;extra.Foreground=skin.Ink;extra.BorderBrush=skin.Line;}
            foreach(int horns in new[]{1,6})
            {
                var item=new MenuItem {Header=horns==1?"一角":"六角",Tag=horns,IsCheckable=true};
                if(skin.Hud){item.Background=skin.Surface;item.Foreground=skin.Ink;item.MinHeight=34;}
                item.Click+=(s,e)=>{FilterState.Corners=(int)item.Tag;Filter();};
                extra.Items.Add(item);
            }
            moreCorners.ContextMenu=extra;
            categories.Children.Add(moreCorners);
            bar.Children.Add(categories);
            DockPanel.SetDock(bar,Dock.Top);
            root.Children.Add(bar);
            if(staged) {
                inlineFilters=BuildFilters();inlineFilters.Visibility=Visibility.Collapsed;
                DockPanel.SetDock(inlineFilters,Dock.Top);root.Children.Add(inlineFilters);
            }
        }

        var footer = new StackPanel { Margin = new Thickness(0,8,0,0) };
        detail = skin.Text("",12,skin.Muted);
        var detailScroll = new ScrollViewer { Content=detail, MaxHeight=72,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
        bool inspectGear=skin.Hud && marks==null;
        if(!inspectGear)footer.Children.Add(detailScroll);
        var actions = new DockPanel { Margin=new Thickness(0,8,0,0) };
        remove = skin.Button("卸下", ToggleRemoval, false);
        remove.IsEnabled = equipped != 0;
        var cancel = skin.Button("取消", Close, false);
        accept = skin.Button("装备", Confirm, true);
        accept.IsDefault = true;
        if(staged)footer.Children.Add(BattleSetupLayout.PickerActions(remove,cancel,accept,skin));
        else {
            DockPanel.SetDock(remove,Dock.Left);remove.HorizontalAlignment=HorizontalAlignment.Left;actions.Children.Add(remove);
            var right=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            cancel.Margin=new Thickness(0,0,6,0);right.Children.Add(cancel);right.Children.Add(accept);
            actions.Children.Add(right);footer.Children.Add(actions);
        }
        DockPanel.SetDock(footer,Dock.Bottom);
        root.Children.Add(footer);

        var center = new Grid();
        grid = new BattleInventoryList(this);
        AutomationProperties.SetName(grid, "装备背包");
        center.Children.Add(grid);
        empty = skin.Text("没有匹配的装备",14,skin.Muted);
        empty.HorizontalAlignment = HorizontalAlignment.Center;
        center.Children.Add(empty);
        if(inspectGear) {
            // detail belongs to the inspection header when there is a dedicated gear pane.
            detailScroll.Content=null;
            root.Children.Add(WithInspection(center));
        } else if(marks==null)root.Children.Add(center);
        else
        {
            var columns=BattleUI.Columns(-1,9,243);
            columns.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            columns.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            var card=skin.Card(marks);
            markCard=card;
            card.VerticalAlignment=VerticalAlignment.Top;
            card.Padding=new Thickness(10);
            BattleUI.Place(columns,center,0);
            BattleUI.Place(columns,card,2);
            Grid.SetRowSpan(center,2);
            root.Children.Add(columns);
            columns.SizeChanged+=(s,e)=>{
                bool narrow=columns.ActualWidth<621;
                marks.SetCompact(narrow);
                compactMarks=narrow;ShowFilterLayout();
                Grid.SetColumnSpan(card,narrow?3:1);
                Grid.SetColumnSpan(center,narrow?3:1);
                Grid.SetRow(center,narrow?1:0);
                Grid.SetRowSpan(center,narrow?1:2);
                Grid.SetColumn(card,narrow?0:2);
                card.Margin=narrow?new Thickness(0,0,0,5):new Thickness(0);
            };
            marks.SlotChanged+=()=>{
                pendingRemoval=false;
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
        search.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Down && matches.Count>0){FocusChoice(0);e.Handled=true;}
        };
        PreviewKeyDown += (s,e) => { if (e.Key == Key.Escape) { Close(); e.Handled=true; } };
        Loaded += (s,e) => search.Focus();
    }

    Grid WithInspection(Grid inventory)
    {
        var contents=new StackPanel();
        var header=new DockPanel();
        inspectionIcon=new BattleIcon(art,kind,65);
        inspectionIcon.Margin=new Thickness(0,0,9,0);
        DockPanel.SetDock(inspectionIcon,Dock.Left);header.Children.Add(inspectionIcon);
        var headings=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
        itemClass=skin.Text("",11,skin.Accent);headings.Children.Add(itemClass);
        detail.FontSize=18;detail.FontWeight=FontWeights.SemiBold;detail.Foreground=skin.Ink;
        headings.Children.Add(detail);header.Children.Add(headings);contents.Children.Add(header);
        sourceText=skin.Text("",13,skin.Ink);sourceText.Margin=new Thickness(0,10,0,0);
        contents.Children.Add(sourceText);
        calculationText=skin.Text("",12,skin.Muted);calculationText.Margin=new Thickness(0,6,0,0);
        contents.Children.Add(calculationText);
        var pane=skin.Card(new ScrollViewer {Content=contents,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        var layout=BattleUI.Columns(-1,8,242);
        layout.RowDefinitions.Add(new RowDefinition());
        layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(0)});
        BattleUI.Place(layout,inventory,0);BattleUI.Place(layout,pane,2);
        layout.SizeChanged+=(s,e)=>{
            if(!e.WidthChanged)return;
            bool compact=e.NewSize.Width<640;
            Grid.SetColumnSpan(inventory,compact?3:1);
            Grid.SetColumn(pane,compact?0:2);Grid.SetColumnSpan(pane,compact?3:1);
            Grid.SetRow(pane,compact?1:0);
            layout.RowDefinitions[1].Height=compact?new GridLength(.52,GridUnitType.Star):new GridLength(0);
            pane.Margin=new Thickness(0,compact?6:0,0,0);
        };
        return layout;
    }

    void OpenMarkFilter()
    {
        if(inlineFilters!=null) {
            inlineFilters.Visibility=inlineFilters.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
            ShowFilterLayout();Filter();
            return;
        }
        var next=MarkFilterWindow.Pick(this,FilterState);
        if(next==null)return;
        FilterState=next;
        Filter();
    }

    StackPanel BuildFilters()
    {
        var groups=new StackPanel {Margin=new Thickness(0,0,0,8)};
        groups.Children.Add(FilterGroup("归属",MarkFilterState.Owners,ownerOptions,i=>FilterState.Owner=i));
        groups.Children.Add(FilterGroup("排序",MarkFilterState.Sorts,sortOptions,i=>FilterState.Sort=i));
        return groups;
    }

    Grid FilterGroup(string name,string[] options,Button[] controls,Action<int> choose)
    {
        var row=BattleUI.Columns(37,-1);
        BattleUI.Place(row,skin.Text(name,12,skin.Muted),0);
        var choices=new UniformGrid {Columns=options.Length};
        for(int i=0;i<options.Length;i++) {
            int index=i;
            var button=skin.Button(options[i],()=>{choose(index);Filter();},false);
            button.Padding=new Thickness(1);button.MinHeight=40;
            AutomationProperties.SetName(button,name+" "+options[i]);
            controls[i]=button;choices.Children.Add(button);
        }
        if(options.Length==6)choices.SizeChanged+=(s,e)=>{
            if(e.WidthChanged)choices.Columns=e.NewSize.Width<275?3:6;
        };
        BattleUI.Place(row,choices,1);return row;
    }

    void ShowFilterLayout()
    {
        if(inlineFilters==null || markCard==null)return;
        markCard.Visibility=compactMarks && inlineFilters.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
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
            for(int i=0;i<gearFilters.Length;i++)skin.Select(gearFilters[i],i==gearCategory);
        }
        if(markPanel!=null)
        {
            matching=matching.Where(x=>markPanel.CanEquip(x.Mark) && FilterState.Matches(x.Mark.Horns,x.Mark.Owners.Length!=0));
            for(int i=0;i<corners.Length;i++)skin.Select(cornerButtons[i],FilterState.Corners==corners[i]);
            bool more=FilterState.Corners==1 || FilterState.Corners==6;
            moreCorners.Content=more?(FilterState.Corners==1?"一角 ▾":"六角 ▾"):"更多 ▾";
            AutomationProperties.SetName(moreCorners,more?"其他角数，已选"+moreCorners.Content:"更多角数，一角或六角");
            skin.Select(moreCorners,more);
            foreach(MenuItem item in moreCorners.ContextMenu.Items)item.IsChecked=(int)item.Tag==FilterState.Corners;
            filterButton.Content=FilterState.Owner!=0 || FilterState.Sort!=0?"已筛选":"筛选";
            filterButton.ToolTip=MarkFilterState.Owners[FilterState.Owner]+" · "+MarkFilterState.Sorts[FilterState.Sort];
            if(inlineFilters!=null) {
                if(inlineFilters.Visibility==Visibility.Visible)filterButton.Content="收起";
                for(int i=0;i<ownerOptions.Length;i++)skin.Select(ownerOptions[i],i==FilterState.Owner);
                for(int i=0;i<sortOptions.Length;i++)skin.Select(sortOptions[i],i==FilterState.Sort);
            }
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
        accept.IsEnabled = pendingRemoval || candidate != null;
        if(staged) {
            bool unchanged=candidate!=null && candidate.Id==equipped;
            accept.Content=pendingRemoval?"确认卸下":unchanged?"完成":
                markPanel!=null?"装备到第 "+(markPanel.Slot+1)+" 孔":kind=="suit"?"穿上套装":"戴上目镜";
            accept.IsDefault=!pendingRemoval;
            remove.Content=pendingRemoval?"撤销卸下":"卸下";
            remove.Visibility=equipped==0?Visibility.Collapsed:Visibility.Visible;
        }
        detail.Text = candidate == null ? "" : candidate.Label + "   #" + candidate.Id +
            (string.IsNullOrEmpty(candidate.Info) ? "" : "\n"+candidate.Info);
        detail.ToolTip = candidate == null ? null : candidate.Original ?? detail.Text;
        if(inspectionIcon!=null) {
            string label=kind=="suit"?"套装":"目镜";
            detail.Text=candidate==null?"选择"+label:candidate.Label;
            itemClass.Text=candidate==null?"":(candidate.IsAbility?"能力":"外观")+label+"　#"+candidate.Id;
            sourceText.Text=candidate==null?"":candidate.Original;
            calculationText.Text=candidate==null || !candidate.IsAbility?"":candidate.Info;
            inspectionIcon.SetItem(candidate==null?0:candidate.ArtId!=0?candidate.ArtId:candidate.Id);
        }
        if(pendingRemoval) {
            var worn=all.FirstOrDefault(x=>x.Id==equipped);
            detail.Text="待卸下　"+(worn==null?"":worn.Label);
            if(inspectionIcon!=null && worn!=null)inspectionIcon.SetItem(worn.ArtId!=0?worn.ArtId:worn.Id);
        }
        if(markPanel!=null)markPanel.Preview(pendingRemoval?0:candidate==null?(int?)null:candidate.Id);
        if (SelectionUpdated != null) SelectionUpdated();
    }

    void Confirm()
    {
        if (!pendingRemoval && candidate == null) return;
        if(staged && !pendingRemoval && candidate.Id==equipped){DialogResult=true;return;}
        Result = pendingRemoval?0:candidate.Id;
        DialogResult = true;
    }

    void ToggleRemoval()
    {
        if(!staged){Result=0;DialogResult=true;return;}
        pendingRemoval=!pendingRemoval;
        candidate=pendingRemoval?null:all.FirstOrDefault(x=>x.Id==equipped);
        RefreshSelection();
    }

    void TryChoice(BattleChoice choice)
    {
        pendingRemoval=false;candidate=choice;RefreshSelection();
    }

    void FocusChoice(int index)
    {
        if(index<0 || index>=matches.Count)return;
        var choice=matches[index];
        TryChoice(choice);
        grid.ScrollIntoView(grid.Items[index/Columns]);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>{
            if(!IsVisible || index>=matches.Count || matches[index]!=choice)return;
            var row=grid.ItemContainerGenerator.ContainerFromIndex(index/Columns) as ListBoxItem;
            var cells=row==null?null:row.Content as UniformGrid;
            if(cells!=null && index%Columns<cells.Children.Count)cells.Children[index%Columns].Focus();
        }));
    }

    internal Button MakeTile(BattleChoice choice)
    {
        var button = skin.Button("", () => TryChoice(choice), false);
        BattleSetupSkin.Flat(button);
        button.Margin = new Thickness(3,2,3,5);
        button.Padding = new Thickness(2,3,2,4);
        button.MinHeight=112;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(button,choice.Label + " " + choice.Id);
        string full=string.IsNullOrWhiteSpace(choice.Original)?choice.Info:choice.Original;
        button.ToolTip = choice.Label + "　#" + choice.Id + (string.IsNullOrEmpty(full) ? "" : "\n"+full);
        var stack = new StackPanel();
        var icon = new BattleIcon(art,kind,62);
        icon.SetItem(choice.ArtId!=0?choice.ArtId:choice.Id);
        stack.Children.Add(icon);
        var name = skin.Text(choice.Label,13,skin.Ink);
        name.Margin=new Thickness(0,4,0,0);
        name.TextAlignment = TextAlignment.Center;
        name.MaxHeight = 34;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        stack.Children.Add(name);
        var state = skin.Text("",11,skin.Accent);
        state.MinHeight=16;
        state.TextAlignment=TextAlignment.Center;
        stack.Children.Add(state);
        button.Content = stack;
        Action update = () => {
            bool active = candidate == choice;
            state.Text=staged?(active?(choice.Id==equipped?"✓ 已装备":"✓ 试装中"):choice.Id==equipped?"已装备":""):
                choice.Id==equipped?"✓ 已装备":active?"✓ 已选中":"";
            name.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
            AutomationProperties.SetItemStatus(button,state.Text);
        };
        update();
        button.Loaded += (s,e) => { SelectionUpdated+=update; update(); };
        button.Unloaded += (s,e) => { SelectionUpdated-=update; };
        button.MouseDoubleClick += (s,e) => { TryChoice(choice);Confirm();e.Handled=true; };
        button.PreviewKeyDown+=(s,e)=>{
            if(Keyboard.Modifiers!=ModifierKeys.None)return;
            int offset;
            switch(e.Key) {
                case Key.Left:offset=-1;break;
                case Key.Right:offset=1;break;
                case Key.Up:offset=-Columns;break;
                case Key.Down:offset=Columns;break;
                case Key.Enter:TryChoice(choice);Confirm();e.Handled=true;return;
                default:return;
            }
            FocusChoice(matches.IndexOf(choice)+offset);e.Handled=true;
        };
        return button;
    }
}
