using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

internal static class BattleUI
{
    internal static readonly Brush Accent = ColorBrush(0x00, 0x64, 0xD2);
    internal static readonly Brush Ink = ColorBrush(0x1C, 0x1C, 0x1E);
    internal static readonly Brush Muted = ColorBrush(0x63, 0x63, 0x6B);
    internal static readonly Brush Line = ColorBrush(0xDA, 0xDA, 0xE2);
    internal static readonly Brush Selected = ColorBrush(0xE6, 0xF1, 0xFF);
    internal static readonly Brush Paper = ColorBrush(0xF2, 0xF2, 0xF7);
    static readonly ControlTemplate roundedButton = MakeButtonTemplate();

    static Brush ColorBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    internal static TextBlock Text(string value, double size, Brush color)
    {
        return new TextBlock { Text = value, FontSize = size, Foreground = color,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    }

    internal static TextBox NumberBox(string label)
    {
        var box = new TextBox { Height = 29, VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(6, 0, 4, 0), BorderBrush = Line };
        AutomationProperties.SetName(box, label);
        box.GotKeyboardFocus += (s, e) => box.SelectAll();
        return box;
    }

    internal static Button Button(string value, Action click, bool primary)
    {
        var button = new Button { Content = value, Padding = new Thickness(9, 5, 9, 5),
            Background = primary ? Accent : Brushes.White, Foreground = primary ? Brushes.White : Ink,
            BorderBrush = primary ? Accent : Line, BorderThickness = new Thickness(1),
            MinHeight = 30, Cursor = Cursors.Hand, Template = roundedButton };
        button.Click += (s,e) => click();
        return button;
    }

    static ControlTemplate MakeButtonTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty,new CornerRadius(12));
        border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(Control.BorderThicknessProperty));
        border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(ContentPresenter.HorizontalAlignmentProperty,new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        content.SetValue(ContentPresenter.VerticalAlignmentProperty,new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
        border.AppendChild(content);
        var template = new ControlTemplate(typeof(Button)) { VisualTree=border };
        var pressed = new Trigger { Property=ButtonBase.IsPressedProperty, Value=true };
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty,0.74));
        template.Triggers.Add(pressed);
        var disabled = new Trigger { Property=UIElement.IsEnabledProperty, Value=false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty,0.48));
        template.Triggers.Add(disabled);
        return template;
    }

    internal static void StyleTabs(TabControl tabs, bool main)
    {
        var rail = new FrameworkElementFactory(typeof(Border));
        rail.SetValue(DockPanel.DockProperty, Dock.Top);
        rail.SetValue(Border.CornerRadiusProperty,new CornerRadius(main?14:11));
        rail.SetValue(Border.BackgroundProperty,main?Brushes.White:Paper);
        rail.SetValue(Border.BorderBrushProperty,Line);
        rail.SetValue(Border.BorderThicknessProperty,new Thickness(main?1:0));
        rail.SetValue(Border.PaddingProperty,new Thickness(3));
        var headers = new FrameworkElementFactory(typeof(UniformGrid));
        headers.SetValue(UniformGrid.RowsProperty,1);
        headers.SetValue(Panel.IsItemsHostProperty,true);
        headers.SetValue(KeyboardNavigation.DirectionalNavigationProperty,KeyboardNavigationMode.Cycle);
        rail.AppendChild(headers);
        var page = new FrameworkElementFactory(typeof(ContentPresenter),"PART_SelectedContentHost");
        page.SetValue(ContentPresenter.ContentSourceProperty,"SelectedContent");
        page.SetValue(FrameworkElement.MarginProperty,new Thickness(0,main?4:2,0,0));
        var root = new FrameworkElementFactory(typeof(DockPanel));
        root.AppendChild(rail);
        root.AppendChild(page);
        tabs.Template=new ControlTemplate(typeof(TabControl)) { VisualTree=root };

        var pill = new FrameworkElementFactory(typeof(Border),"Pill");
        pill.SetValue(Border.CornerRadiusProperty,new CornerRadius(main?11:8));
        pill.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        pill.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));
        pill.SetValue(Border.BorderThicknessProperty,new Thickness(1));
        pill.SetValue(Border.PaddingProperty,new Thickness(main?7:3,main?6:4,main?7:3,main?6:4));
        var caption = new FrameworkElementFactory(typeof(ContentPresenter));
        caption.SetValue(ContentPresenter.ContentSourceProperty,"Header");
        caption.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
        caption.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        pill.AppendChild(caption);
        var itemTemplate = new ControlTemplate(typeof(TabItem)) { VisualTree=pill };
        var selected = new Trigger {Property=TabItem.IsSelectedProperty,Value=true};
        selected.Setters.Add(new Setter(Control.ForegroundProperty,main?Brushes.White:Accent));
        selected.Setters.Add(new Setter(Control.FontWeightProperty,FontWeights.SemiBold));
        selected.Setters.Add(new Setter(Control.BackgroundProperty,main?Accent:Brushes.White));
        if (!main) selected.Setters.Add(new Setter(Control.BorderBrushProperty,Line));
        itemTemplate.Triggers.Add(selected);
        var focused = new Trigger {Property=UIElement.IsKeyboardFocusedProperty,Value=true};
        focused.Setters.Add(new Setter(Border.BorderBrushProperty,main?Ink:Accent,"Pill"));
        itemTemplate.Triggers.Add(focused);
        var style = new Style(typeof(TabItem));
        style.Setters.Add(new Setter(Control.TemplateProperty,itemTemplate));
        style.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));
        style.Setters.Add(new Setter(Control.BorderBrushProperty,Brushes.Transparent));
        style.Setters.Add(new Setter(Control.ForegroundProperty,Muted));
        style.Setters.Add(new Setter(FrameworkElement.CursorProperty,Cursors.Hand));
        tabs.ItemContainerStyle=style;
    }

    internal static Grid Columns(params double[] widths)
    {
        var grid = new Grid();
        foreach (double width in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width == 0 ? GridLength.Auto :
                width < 0 ? new GridLength(-width, GridUnitType.Star) : new GridLength(width) });
        return grid;
    }

    internal static void Place(Grid grid, UIElement child, int column)
    {
        Grid.SetColumn(child, column);
        grid.Children.Add(child);
    }

    internal static FrameworkElement Field(string label, FrameworkElement child)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        var title = Text(label, 12, Muted);
        title.Margin = new Thickness(0, 0, 0, 4);
        panel.Children.Add(title);
        panel.Children.Add(child);
        return panel;
    }

    internal static Border Card(UIElement child)
    {
        return new Border { Child = child, Background = Brushes.White, BorderBrush = Line,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(14) };
    }

    internal static DataTemplate ElementTemplate(string textProperty)
    {
        var row=new FrameworkElementFactory(typeof(DockPanel));
        var icon=new FrameworkElementFactory(typeof(Image),"Element");
        icon.SetValue(FrameworkElement.WidthProperty,21.0);
        icon.SetValue(FrameworkElement.HeightProperty,21.0);
        icon.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,6,0));
        icon.SetValue(RenderOptions.BitmapScalingModeProperty,BitmapScalingMode.HighQuality);
        icon.SetBinding(Image.SourceProperty,new Binding("ElementIcon"));
        icon.SetBinding(FrameworkElement.ToolTipProperty,new Binding("ElementName"));
        row.AppendChild(icon);
        var label=new FrameworkElementFactory(typeof(TextBlock));
        label.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        label.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
        label.SetBinding(TextBlock.TextProperty,new Binding(textProperty));
        row.AppendChild(label);
        var template=new DataTemplate { VisualTree=row };
        var emptyIcon=new DataTrigger { Binding=new Binding("ElementIcon"),Value=null };
        emptyIcon.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Collapsed,"Element"));
        template.Triggers.Add(emptyIcon);
        return template;
    }
}

internal sealed class BattleElementLine : DockPanel
{
    readonly Image icon=new Image { Width=22,Height=22,Stretch=Stretch.Uniform,Margin=new Thickness(0,0,6,0) };
    readonly TextBlock title=BattleUI.Text("",13,BattleUI.Ink);

    internal BattleElementLine(bool hud=false)
    {
        if(hud)title.Foreground=BattleHud.Ink;
        RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
        Children.Add(icon);
        Children.Add(title);
    }

    internal void Set(string text, int type, BattleCatalog catalog, ArtImages art)
    {
        title.Text=text;
        icon.Source=type!=0 && art!=null?art.TypeIcon(type):null;
        icon.Visibility=icon.Source==null?Visibility.Collapsed:Visibility.Visible;
        icon.ToolTip=icon.Source==null?null:type==-1?"属性技能":catalog.TypeName(type);
    }

    internal FrameworkElement HudMove(int slot,TextBlock details)
    {
        Children.Clear();
        bool fifth=slot==4;
        var row=new DockPanel {VerticalAlignment=VerticalAlignment.Center};
        if(fifth) {
            var label=BattleHud.Text("第五技能",12,BattleHud.Warm);
            label.Margin=new Thickness(0,0,13,0);row.Children.Add(label);
        }
        icon.Margin=new Thickness(0,0,8,0);icon.Width=icon.Height=25;
        row.Children.Add(icon);
        var info=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
        title.FontSize=15;title.FontWeight=FontWeights.SemiBold;title.Margin=new Thickness(0,0,0,3);
        title.TextWrapping=TextWrapping.Wrap;info.Children.Add(title);
        details.Foreground=BattleHud.Muted;details.FontSize=12;info.Children.Add(details);
        row.Children.Add(info);return row;
    }
}

internal sealed class BattleChoice
{
    public int Id { get; set; }
    public int ArtId { get; set; }
    public string Label { get; set; }
    public string Info { get; set; }
    public string Original { get; set; }
    public bool IsAbility { get; set; }
    public BattleMark Mark { get; set; }
    internal ArtImages Art { get; set; }
    internal OriginalArtStore Portraits {get;set;}
    public int ElementId { get; set; }
    public string ElementName { get; set; }
    public ImageSource ElementIcon { get { return ElementId!=0 && Art!=null?Art.TypeIcon(ElementId):null; } }
    public ImageSource PetIcon {get {return Art==null?null:Art.PetPortrait(Portraits,Id);} }
    public string Display { get { return Label + (Id == 0 ? "" : "   #" + Id); } }
    public override string ToString() { return Label; }
}

internal sealed class BattlePicker : Window
{
    internal int? Result;

    internal BattlePicker(Window owner, string title, IEnumerable<BattleChoice> choices, int selected,bool pets=false)
    {
        Title = title;
        Owner = owner;
        var skin=BattleSetupSkin.From(owner);
        skin.Apply(this);
        Width = 425;
        Height = 480;
        MinWidth = 280;
        MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Background = skin.Canvas;
        Foreground = skin.Ink;
        var container = new DockPanel { Margin = new Thickness(16) };
        Content = container;
        var search = skin.Box("按名称或编号搜索");
        search.Text = "";
        var label = skin.Field("名称或编号", search);
        label.Margin = new Thickness(0,0,0,10);
        DockPanel.SetDock(label, Dock.Top);
        container.Children.Add(label);
        var all = choices.ToArray();
        var list = new ListBox { BorderBrush = skin.Line, HorizontalContentAlignment=HorizontalAlignment.Stretch };
        if(skin.Hud){list.Background=skin.Surface;list.Foreground=skin.Ink;}
        if(skin.Hud && pets) {
            Width=Math.Min(558,SystemParameters.WorkArea.Width);
            Height=Math.Min(547,SystemParameters.WorkArea.Height);
            BattleSetupLayout.PetCandidates(list);
        }
        else if (all.Any(x=>x.ElementId!=0)) list.ItemTemplate=BattleUI.ElementTemplate("Display");
        else list.DisplayMemberPath="Display";
        skin.FitOwner(this);
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        var detail = skin.Text("", 12, skin.Muted);
        detail.MinHeight = 24;
        var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 8, 0, 0) };
        Action choose = () => {
            var item = list.SelectedItem as BattleChoice;
            if (item == null) return;
            Result = item.Id;
            DialogResult = true;
        };
        var accept = skin.Button("确定", choose, true);
        accept.MinWidth = 64;
        accept.IsDefault = true;
        DockPanel.SetDock(accept, Dock.Right);
        footer.Children.Add(accept);
        footer.Children.Add(detail);
        DockPanel.SetDock(footer, Dock.Bottom);
        container.Children.Add(footer);
        container.Children.Add(list);
        list.ItemsSource = all;
        list.SelectedItem = all.FirstOrDefault(x => x.Id == selected);
        if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
        list.SelectionChanged += (s, e) => {
            var item = list.SelectedItem as BattleChoice;
            detail.Text = item == null ? "没有匹配项" : item.Info;
            detail.ToolTip = item==null?null:item.Original;
        };
        if (list.SelectedItem != null)
        {
            var item=(BattleChoice)list.SelectedItem;
            detail.Text=item.Info;
            detail.ToolTip=item.Original;
        }
        search.TextChanged += (s, e) => {
            string query = search.Text.Trim();
            var matches = all.Where(x => x.Label.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         x.Id.ToString().Contains(query))
                             .OrderByDescending(x => x.Id.ToString() == query || x.Label == query).ToList();
            list.ItemsSource = matches;
            list.SelectedIndex = matches.Count == 0 ? -1 : 0;
            if (matches.Count == 0) detail.Text = "没有匹配项";
        };
        search.PreviewKeyDown += (s, e) => {
            if (e.Key == Key.Down && list.Items.Count != 0) { list.Focus(); e.Handled = true; }
        };
        list.MouseDoubleClick += (s, e) => {
            var item = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
            if (item != null) choose();
        };
        PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        Loaded += (s, e) => search.Focus();
    }
}

internal sealed class BattleDraft
{
    internal readonly BattleBuild Build;
    readonly BattleBuild savedWhenLoaded;

    internal BattleDraft(BattleBuild build, BattleBuild saved)
    {
        Build=build;
        savedWhenLoaded=saved;
    }

    internal bool MatchesSaved(BattleBuild saved)
    {
        var old=savedWhenLoaded;
        if(ReferenceEquals(old,saved))return true;
        if(old==null || saved==null)return false;
        return old.PetId==saved.PetId && old.Level==saved.Level && old.Iv==saved.Iv && old.NatureId==saved.NatureId &&
            old.Awaken==saved.Awaken && old.SuitId==saved.SuitId && old.TitleId==saved.TitleId && old.EyewearId==saved.EyewearId &&
            old.Effort.SequenceEqual(saved.Effort) && old.MoveIds.SequenceEqual(saved.MoveIds) && old.MarkIds.SequenceEqual(saved.MarkIds);
    }
}

public sealed class BattleEditor : UserControl
{
    readonly BattleCatalog catalog;
    readonly bool allowPetChange;
    readonly ArtImages art;
    readonly BattleSetupSkin skin;
    readonly StackPanel layout = new StackPanel();
    readonly TextBox level, iv;
    readonly ComboBox nature = new ComboBox { MinHeight = 29, VerticalContentAlignment = VerticalAlignment.Center };
    readonly CheckBox awaken = new CheckBox { Content = "神谕觉醒", Foreground = BattleUI.Accent };
    readonly TextBox[] ev = new TextBox[6];
    readonly TextBlock[] final = new TextBlock[6], race = new TextBlock[6], bonus = new TextBlock[6];
    readonly TextBlock notice = BattleUI.Text("", 12, BattleUI.Muted);
    readonly TextBlock total = BattleUI.Text("", 12, BattleUI.Muted);
    readonly Button[] skillButtons = new Button[5];
    readonly BattleElementLine[] skillLines = new BattleElementLine[5];
    BattleElementLine petLine;
    readonly TextBlock[] skillNotes = new TextBlock[5], markNotes = new TextBlock[3];
    readonly BattleGearSlot[] markSlots = new BattleGearSlot[3];
    MarkFilterState markFilter=new MarkFilterState();
    BattleGearSlot suitSlot, eyewearSlot, titleSlot;
    Button titleButton;
    readonly TextBlock equipmentNotes = BattleUI.Text("",12,BattleUI.Muted);
    readonly TabControl tabs = new TabControl();
    Button petButton;
    readonly TextBlock trainingSummary;
    readonly Expander training;
    int petId, suitId, titleId, eyewearId;
    int[] moves = new int[5], marks = new int[3];
    bool setting;
    BattleMode mode = BattleMode.PvP;
    bool playerControlled = true;
    readonly Dictionary<int,BattleDraft> previousPets = new Dictionary<int,BattleDraft>();
    BattleBuild savedWhenLoaded;
    internal Func<int,BattleBuild> ReadPetBuild { get; set; }
    internal OriginalArtStore PetOriginals {get;set;}

    public event EventHandler BuildChanged;
    internal string PetName {get { BattlePet pet;return catalog.Pets.TryGetValue(petId,out pet)?pet.Name:"选择精灵"; }}

    internal Button TakePetButton()
    {
        var host=petButton.Parent as Panel;
        if(host!=null)host.Children.Remove(petButton);
        return petButton;
    }

    public void ShowSkills() { tabs.SelectedIndex = skin.Hud?0:1; }

    public void EditMark(int slot)
    {
        if(slot<0 || slot>=markSlots.Length)throw new ArgumentOutOfRangeException("slot");
        tabs.SelectedIndex=2;
        PickMark(slot);
    }

    public BattleEditor(BattleCatalog catalog, int petId, bool allowPetChange)
        : this(catalog,petId,allowPetChange,null) {}

    public BattleEditor(BattleCatalog catalog, int petId, bool allowPetChange, ArtImages art)
    {
        this.catalog = catalog;
        this.allowPetChange = allowPetChange;
        this.art = art;
        skin=new BattleSetupSkin(allowPetChange);
        Foreground=skin.Ink;
        level=skin.Box("等级");iv=skin.Box("个体值");
        total.Foreground=equipmentNotes.Foreground=skin.Muted;
        awaken.Foreground=skin.Accent;
        if(skin.Hud){nature.MinHeight=36;awaken.MinHeight=33;awaken.VerticalContentAlignment=VerticalAlignment.Center;}
        var basics=new StackPanel();
        if (allowPetChange)
        {
            petButton = skin.Button("", ChangePet, false);
            petLine = new BattleElementLine(true);
            petButton.Content=petLine;petButton.HorizontalAlignment=HorizontalAlignment.Right;
            petButton.Background=Brushes.Transparent;petButton.BorderBrush=Brushes.Transparent;
            petButton.BorderThickness=new Thickness(0,0,0,1);petButton.Padding=new Thickness(7,2,4,2);
            AutomationProperties.SetName(petButton, "选择精灵");
            basics.Children.Add(petButton);
        }
        var basic = BattleUI.Columns(-1, -1, -2.3);
        BattleUI.Place(basic, skin.Field("等级", level), 0);
        BattleUI.Place(basic, skin.Field("个体值", iv), 1);
        AutomationProperties.SetName(nature, "性格");
        var natures = Enumerable.Range(0, BattleCatalog.Natures.Length)
            .Select(i => new BattleChoice { Id = i, Label = catalog.NatureLabel(i) }).ToList();
        nature.DisplayMemberPath = "Label";
        nature.ItemsSource = natures;
        BattleUI.Place(basic, skin.Field("性格", nature), 2);
        awaken.Margin = new Thickness(0, 8, 0, 0);
        if(skin.Hud) {
            var fields=new StackPanel {Margin=new Thickness(0,6,0,5)};
            fields.Children.Add(basic);fields.Children.Add(awaken);
            trainingSummary=skin.Text("",13,skin.Ink);
            training=new Expander {Header=trainingSummary,Content=fields,IsExpanded=false};
            AutomationProperties.SetName(training,"培养设置");basics.Children.Add(training);
        } else {
            basics.Children.Add(basic);basics.Children.Add(awaken);
        }
        tabs.Margin = new Thickness(0, 12, 0, 0);
        tabs.BorderBrush = skin.Line;
        tabs.Background = skin.Surface;
        if(skin.Hud)BattleHud.StyleTabs(tabs);else BattleUI.StyleTabs(tabs,false);
        if(skin.Hud) {
            AddPage("技能",SkillsPage());AddPage("学习力",EffortPage());
        } else {
            AddPage("学习力",EffortPage());AddPage("技能",SkillsPage());
        }
        AddPage("刻印", MarksPage());
        AddPage("装备", EquipmentPage());
        if(skin.Hud) {
            tabs.Margin=new Thickness(0);tabs.SelectedIndex=0;
            layout.Children.Add(BattleSetupLayout.Loadout(basics,tabs,final));
        } else {
            layout.Children.Add(basics);
            layout.Children.Add(tabs);
        }
        notice.Margin = new Thickness(0, 6, 0, 0);
        layout.Children.Add(notice);
        Content=layout;
        level.TextChanged += (s,e) => Changed();
        iv.TextChanged += (s,e) => Changed();
        nature.SelectionChanged += (s,e) => Changed();
        awaken.Checked += (s,e) => Changed();
        awaken.Unchecked += (s,e) => Changed();
        SetControls(catalog.Default(petId));
    }

    public void SetMode(BattleMode value, bool player = true)
    {
        if (mode == value && playerControlled == player) return;
        mode = value;
        playerControlled = player;
        Changed();
    }

    void AddPage(string heading, UIElement content)
    {
        var host = new Border { Padding = skin.Hud?new Thickness(0,7,0,3):new Thickness(10), Child = content };
        tabs.Items.Add(new TabItem { Header = heading, Content = host, Padding = new Thickness(10,4,10,4) });
    }

    StackPanel EffortPage()
    {
        var panel = new StackPanel();
        var headings = BattleUI.Columns(-1, -0.9, -1.2, -0.8, -0.9);
        string[] columns = { "属性", "种族", "学习力", "配装", "面板" };
        for (int c = 0; c < columns.Length; c++)
            BattleUI.Place(headings, skin.Text(columns[c], 12, skin.Muted), c);
        panel.Children.Add(headings);
        for (int stat = 0; stat < 6; stat++)
        {
            var row = BattleUI.Columns(-1, -0.9, -1.2, -0.8, -0.9);
            row.Margin = new Thickness(0, 3, 0, 0);
            BattleUI.Place(row, skin.Text(BattleCatalog.Names[stat], 13, skin.Ink), 0);
            race[stat] = skin.Text("", 13, skin.Muted);
            BattleUI.Place(row, race[stat], 1);
            ev[stat] = skin.Box(BattleCatalog.Names[stat] + "学习力");
            ev[stat].Margin = new Thickness(0,0,7,0);
            ev[stat].TextChanged += (s,e) => Changed();
            BattleUI.Place(row, ev[stat], 2);
            bonus[stat] = skin.Text("", 12, skin.Muted);
            BattleUI.Place(row, bonus[stat], 3);
            final[stat] = skin.Text("", 16, skin.Accent);
            final[stat].FontWeight = FontWeights.SemiBold;
            BattleUI.Place(row, final[stat], 4);
            panel.Children.Add(row);
        }
        total.Margin = new Thickness(0, 8, 0, 6);
        panel.Children.Add(total);
        var presets = new WrapPanel();
        string[] options = { "攻速", "特攻速", "攻体", "特攻体", "清空" };
        int[][] values = { new[]{0,4,5}, new[]{2,4,5}, new[]{0,5,4}, new[]{2,5,4}, new int[0] };
        for (int i = 0; i < options.Length; i++)
        {
            int[] allocation = values[i];
            var b = skin.Button(options[i], () => {
                var points = new int[6];
                if (allocation.Length != 0) { points[allocation[0]]=254; points[allocation[1]]=252; points[allocation[2]]=4; }
                setting = true;
                for (int j=0; j<6; j++) ev[j].Text = points[j].ToString();
                setting = false;
                Changed();
            }, false);
            b.FontSize = 12;
            b.Padding = new Thickness(6,2,6,2);
            b.Margin = new Thickness(0,2,4,0);
            presets.Children.Add(b);
        }
        panel.Children.Add(presets);
        return panel;
    }

    FrameworkElement SkillsPage()
    {
        var panel = new StackPanel();
        for (int i = 0; i < 5; i++)
        {
            int slot = i;
            string label = i == 4 ? "第五技能" : "技能 " + (i + 1);
            var name = skin.Text(label, 12, skin.Muted);
            var button = skin.Button("", () => PickSkill(slot), false);
            skillLines[i]=new BattleElementLine(skin.Hud);
            AutomationProperties.SetName(button, label);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            skillButtons[i] = button;
            skillNotes[i] = skin.Text("", 11, skin.Muted);
            if(skin.Hud)
            {
                button.Margin=new Thickness(2,0,7,0);button.Padding=new Thickness(3,7,3,7);
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.VerticalContentAlignment=VerticalAlignment.Stretch;
                button.Content=skillLines[i].HudMove(i,skillNotes[i]);
                button.Background=Brushes.Transparent;
                button.BorderThickness=new Thickness(0,0,0,i==4?0:1);button.BorderBrush=BattleHud.Line;
                continue;
            }
            button.Content=skillLines[i];
            var row=BattleUI.Columns(62,-1);
            BattleUI.Place(row,name,0);BattleUI.Place(row,button,1);
            panel.Children.Add(row);
            skillNotes[i].Margin = new Thickness(62, 2, 0, 7);
            panel.Children.Add(skillNotes[i]);
        }
        return skin.Hud?(FrameworkElement)BattleSetupLayout.Skills(skillButtons):panel;
    }

    StackPanel MarksPage()
    {
        var panel = new StackPanel();
        var slots = AdaptiveSlots(3);
        for (int i = 0; i < 3; i++)
        {
            int slot = i;
            markSlots[i] = new BattleGearSlot(art,"mark","刻印 " + (i+1),() => PickMark(slot),skin);
            slots.Children.Add(markSlots[i].Button);
        }
        panel.Children.Add(slots);
        for (int i=0; i<3; i++)
        {
            markNotes[i] = skin.Text("",12,skin.Muted);
            markNotes[i].Margin = new Thickness(3,5,3,0);
            panel.Children.Add(markNotes[i]);
        }
        return panel;
    }

    static UniformGrid AdaptiveSlots(int maximum)
    {
        var grid = new UniformGrid { Columns=maximum };
        grid.SizeChanged += (s,e) => {
            int count=Math.Max(1,Math.Min(maximum,(int)(grid.ActualWidth/80)));
            if (count!=grid.Columns) grid.Columns=count;
        };
        return grid;
    }

    StackPanel EquipmentPage()
    {
        var panel = new StackPanel();
        var slots = AdaptiveSlots(skin.Hud?3:2);
        suitSlot = new BattleGearSlot(art,"suit","套装",() => PickEquipment("suit"),skin);
        eyewearSlot = new BattleGearSlot(art,"cloth","目镜",() => PickEquipment("cloth"),skin);
        slots.Children.Add(suitSlot.Button);
        slots.Children.Add(eyewearSlot.Button);
        panel.Children.Add(slots);
        if(skin.Hud) {
            titleSlot=new BattleGearSlot(art,"title","能力称号",()=>PickEquipment("title"),skin);
            titleButton=titleSlot.Button;slots.Children.Add(titleButton);
        } else {
            var titleRow = BattleUI.Columns(75,-1);
            titleRow.Margin = new Thickness(3,7,3,4);
            BattleUI.Place(titleRow,skin.Text("能力称号",13,skin.Ink),0);
            titleButton = skin.Button("选择称号",() => PickEquipment("title"),false);
            titleButton.HorizontalContentAlignment = HorizontalAlignment.Left;
            BattleUI.Place(titleRow,titleButton,1);panel.Children.Add(titleRow);
        }
        AutomationProperties.SetName(titleButton,"选择能力称号");
        equipmentNotes.LineHeight=19;
        equipmentNotes.Margin=new Thickness(3,5,3,0);
        panel.Children.Add(equipmentNotes);
        return panel;
    }

    static int Number(TextBox input, string name)
    {
        int value;
        if (!int.TryParse(input.Text, out value)) throw new FormatException(name + "需要填写整数。");
        return value;
    }

    BattleBuild ReadControls()
    {
        return new BattleBuild {
            PetId = petId, Level = Number(level, "等级"), Iv = Number(iv, "个体值"), NatureId = nature.SelectedIndex,
            Effort = ev.Select(e => Number(e, "学习力")).ToArray(), Awaken = awaken.IsChecked == true,
            MarkIds = (int[])marks.Clone(), MoveIds = (int[])moves.Clone(),
            SuitId=suitId, TitleId=titleId, EyewearId=eyewearId
        };
    }

    public BattleBuild Export()
    {
        var result=ReadControls();
        catalog.Validate(result);
        return result;
    }

    public void Apply(BattleBuild build)
    {
        catalog.Validate(build);
        if (!allowPetChange && build.PetId != petId) throw new FormatException("配置属于其他精灵。");
        SetControls(build);
    }

    internal BattleDraft CaptureDraft() { return new BattleDraft(Export(),savedWhenLoaded); }

    internal void RestoreSide(int id, BattleBuild fromHandbook, BattleDraft draft, bool carryEquipment)
    {
        BattleBuild saved=ReadPetBuild==null?null:ReadPetBuild(id);
        BattleBuild build=fromHandbook;
        if(build==null && draft!=null && draft.MatchesSaved(saved))build=draft.Build;
        if(build==null)build=saved;
        if(build==null)
        {
            build=catalog.Default(id);
            if(carryEquipment)
            {
                build.SuitId=suitId;
                build.TitleId=titleId;
                build.EyewearId=eyewearId;
            }
        }
        Apply(build);
        savedWhenLoaded=saved;
    }

    internal void ImportHandbook(BattleBuild build)
    {
        if(build.PetId!=petId)
        {
            try {previousPets[petId]=CaptureDraft();} catch(FormatException) { }
        }
        RestoreSide(build.PetId,build,null,false);
    }

    void SetControls(BattleBuild build)
    {
        setting = true;
        petId = build.PetId;
        BattlePet pet;
        bool found = catalog.Pets.TryGetValue(petId, out pet);
        level.Text = build.Level.ToString();
        iv.Text = build.Iv.ToString();
        nature.SelectedIndex = build.NatureId;
        for (int i=0; i<6; i++) ev[i].Text = build.Effort[i].ToString();
        moves = (int[])build.MoveIds.Clone();
        marks = (int[])build.MarkIds.Clone();
        suitId=build.SuitId;
        titleId=build.TitleId;
        eyewearId=build.EyewearId;
        awaken.Visibility = found && pet.Advanced.Length == 6 ? Visibility.Visible : Visibility.Collapsed;
        awaken.IsChecked = build.Awaken;
        if (petLine!=null)
            petLine.Set("更换精灵",found?pet.Type:0,catalog,art);
        if(petButton!=null)petButton.ToolTip=found?"更换"+pet.Name:"选择精灵";
        tabs.IsEnabled = found;
        setting = false;
        Changed();
    }

    public string SkillLine(BattleSkill skill)
    {
        string category = skill.Category == 1 ? "物攻" : skill.Category == 2 ? "特攻" : "属性技";
        return catalog.TypeName(skill.Type) + " · " + category + "　威力 " + skill.Power + "　PP " + skill.Pp;
    }

    internal static int IconType(BattleSkill skill) {return skill.Category==4?-1:skill.Type;}

    static string StatsLine(int[] stats)
    {
        return string.Join("　", Enumerable.Range(0,6).Where(i=>stats[i]!=0)
            .Select(i=>BattleCatalog.Names[i] + stats[i].ToString("+0;-0;0")));
    }

    internal static string MarkEntries(BattleMark mark)
    {
        string shape=mark.Horns>=1 && mark.Horns<=6?"一二三四五六"[mark.Horns-1]+"角　":"";
        if(!mark.StatEntries.HasValue)return shape.Trim();
        string text=shape+mark.StatEntries.Value+" 条属性词条";
        if(mark.HiddenEntries!=null && mark.HiddenEntries.Length>0)
            text+="　隐藏加成 "+string.Join("、",mark.HiddenEntries.Select(i=>BattleCatalog.Names[i]+mark.Stats[i].ToString("+0;-0;0")));
        return text;
    }

    void Changed()
    {
        if (setting || ev[5] == null) return;
        BattlePet pet;
        bool hasPet = catalog.Pets.TryGetValue(petId, out pet);
        if(trainingSummary!=null) {
            var form=nature.SelectedItem as BattleChoice;
            string personality=form==null?"未选性格":form.Label;
            int divider=personality.IndexOf('·');
            if(divider>0)personality=personality.Substring(0,divider).Trim();
            trainingSummary.Text="培养设置　Lv."+level.Text+" · "+personality;
            AutomationProperties.SetName(training,trainingSummary.Text);
        }
        for (int i=0; i<5; i++)
        {
            BattleSkill move;
            if (catalog.Moves.TryGetValue(moves[i], out move))
            {
                skillLines[i].Set(move.Name,IconType(move),catalog,art);
                skillNotes[i].Text=skin.Hud?"威力 "+move.Power+"  ·  PP "+move.Pp:SkillLine(move);
                skillButtons[i].ToolTip=move.Name+"\n"+SkillLine(move);
            }
            else
            {
                string label=i==4 && hasPet && pet.Fifth.Length==0?(skin.Hud?"未习得":"无第五技能"):"选择技能";
                skillLines[i].Set(label,0,catalog,art);
                skillNotes[i].Text = "";
                skillButtons[i].ToolTip=label;
            }
            skillButtons[i].IsEnabled = hasPet && (i<4 || pet.Fifth.Length>0);
        }
        for (int i=0; i<3; i++)
        {
            BattleMark mark;
            if (catalog.Marks.TryGetValue(marks[i], out mark))
            {
                string entries=MarkEntries(mark);
                string effects=StatsLine(mark.Stats);
                markSlots[i].SetItem(mark.Id,mark.Name,entries+"\n"+effects);
                markNotes[i].Text=mark.Name+"　"+entries+"\n"+effects;
                markNotes[i].Visibility=Visibility.Visible;
            }
            else { markSlots[i].SetItem(0,null,null); markNotes[i].Visibility=Visibility.Collapsed; }
        }
        ShowEquipment();
        try
        {
            var build = Export();
            int[] stats = catalog.Stats(build,mode,playerControlled);
            int[] species = build.Awaken ? pet.Advanced : pet.Base;
            build.MarkIds=new int[3];
            build.SuitId=build.EyewearId=build.TitleId=0;
            var baseStats=catalog.Stats(build,mode,playerControlled);
            for (int i=0; i<6; i++)
            {
                race[i].Text = species[i].ToString();
                final[i].Text = stats[i].ToString();
                bonus[i].Text = (stats[i]-baseStats[i]).ToString("+0;-0;—");
            }
            total.Text = "已分配 " + build.Effort.Sum() + " / 510　　剩余 " + (510-build.Effort.Sum());
            notice.Text="";
            notice.Visibility=Visibility.Collapsed;
        }
        catch (FormatException ex)
        {
            for (int i=0; i<6; i++) { final[i].Text="—"; bonus[i].Text="—"; race[i].Text=hasPet ? pet.Base[i].ToString() : "—"; }
            notice.Text=ex.Message;
            notice.Foreground=skin.Hud?BattleHud.Warm:Brushes.Firebrick;
            notice.Visibility=Visibility.Visible;
            total.Text="";
        }
        if (BuildChanged != null) BuildChanged(this, EventArgs.Empty);
    }

    int? Pick(string title, IEnumerable<BattleChoice> choices, int selected,bool pets=false)
    {
        var picker = new BattlePicker(Window.GetWindow(this), title, choices, selected,pets);
        picker.ShowDialog();
        return picker.Result;
    }

    internal void ChangePet()
    {
        var options = catalog.Pets.Values.OrderBy(p=>p.Id).Select(p=>new BattleChoice {
            Id=p.Id, Label=p.Name, Info=catalog.TypeName(p.Type)+"系",
            Art=art,Portraits=PetOriginals,ElementId=p.Type,ElementName=catalog.TypeName(p.Type)
        });
        int? choice = Pick("选择精灵",options,petId,true);
        if (choice.HasValue && choice.Value != petId) SwitchPet(choice.Value);
    }

    void SwitchPet(int nextPet)
    {
        try { previousPets[petId]=CaptureDraft(); }
        catch (FormatException error) {
            if(skin.Hud){notice.Text=error.Message;notice.Visibility=Visibility.Visible;notice.BringIntoView();}
            else MessageBox.Show(Window.GetWindow(this),error.Message,"检查配装");
            return;
        }
        BattleDraft draft;
        previousPets.TryGetValue(nextPet,out draft);
        RestoreSide(nextPet,null,draft,true);
    }

    void PickSkill(int slot)
    {
        BattlePet pet = catalog.Pets[petId];
        var learnable = slot == 4 ? pet.Fifth.AsEnumerable() :
            (awaken.IsChecked == true ? pet.Regular.Concat(pet.AdvancedMoves) : pet.Regular);
        var options = learnable.Distinct().Where(id => id==moves[slot] || !moves.Contains(id))
            .Select(id => catalog.Moves[id]).Select(s=>new BattleChoice {
                Id=s.Id, Label=s.Name, Info=SkillLine(s)+"　先制 "+s.Priority,
                Art=art,ElementId=IconType(s),ElementName=s.Category==4?"属性技能":catalog.TypeName(s.Type)
            }).ToList();
        options.Insert(0,new BattleChoice { Id=0,Label="留空",Info="" });
        var choice = Pick(slot == 4 ? "选择第五技能" : "选择技能 " + (slot+1),options,moves[slot]);
        if (choice.HasValue) { moves[slot]=choice.Value; Changed(); }
    }

    void PickMark(int slot)
    {
        int lv;
        int.TryParse(level.Text,out lv);
        var options = catalog.Marks.Values.Where(m=>m.Fits(petId,lv)).OrderByDescending(m=>m.Id)
            .Select(m => new BattleChoice { Id=m.Id,Label=m.Name,Info=MarkEntries(m)+"\n"+StatsLine(m.Stats),Mark=m }).ToList();
        BattleBuild draft=null;
        try {draft=ReadControls();} catch(FormatException) {}
        var owner=Window.GetWindow(this);
        var summary=new BattleMarkPanel(catalog,draft,marks,slot,mode,playerControlled,art,skin.Hud,skin.UseCompactActions(owner));
        var picker=new BattleInventoryPicker(owner,"刻印背包",art,"mark",options,marks[slot],summary,markFilter);
        picker.ShowDialog();
        markFilter=picker.FilterState;
        if(picker.Result.HasValue){marks[summary.Slot]=picker.Result.Value;Changed();}
    }

    int? PickInventory(string title,string kind,IEnumerable<BattleChoice> choices,int selected)
    {
        var picker=new BattleInventoryPicker(Window.GetWindow(this),title,art,kind,choices,selected);
        picker.ShowDialog();
        return picker.Result;
    }

    string EffectText(BattleBonusChoice item)
    {
        BattleBonusChoice required;
        if(item.RequiredSuitId>0 && catalog.Suits.TryGetValue(item.RequiredSuitId,out required)) {
            if(!playerControlled)return "非玩家对手的目镜效果不生效";
            return suitId==required.Id?"随「"+required.Name+"」计入套装效果":"需配齐「"+required.Name+"」才会触发套装效果";
        }
        if (string.IsNullOrWhiteSpace(item.Applied) && string.IsNullOrWhiteSpace(item.Pending))
            return "无已收录的战斗加成";
        var lines=new List<string>();
        bool active=playerControlled && item.IsActive(petId,mode);
        if (!active) lines.Add(playerControlled?"当前场景或精灵不满足生效条件":"非玩家对手的套装、目镜和称号不生效");
        if (!string.IsNullOrWhiteSpace(item.Applied)) lines.Add((active?"计入　":"装备效果　")+item.Applied);
        if (!string.IsNullOrWhiteSpace(item.Pending)) lines.Add("未计入　"+item.Pending);
        return string.Join("\n",lines);
    }

    void ShowEquipment()
    {
        BattleBonusChoice suit, eye, title;
        catalog.Suits.TryGetValue(suitId,out suit);
        catalog.Eyewear.TryGetValue(eyewearId,out eye);
        catalog.Titles.TryGetValue(titleId,out title);
        suitSlot.SetItem(suit==null?0:suit.ArtId,suit==null?null:suit.Name,suit==null?null:suit.Description);
        eyewearSlot.SetItem(eye==null?0:eye.ArtId,eye==null?null:eye.Name,eye==null?null:eye.Description);
        if(titleSlot!=null)titleSlot.SetTitle(title);
        else {
            titleButton.Content=title==null?"选择称号":title.Name;
            titleButton.ToolTip=title==null?null:title.Description;
        }
        var items=new[]{suit,eye,title}.Where(x=>x!=null).ToArray();
        equipmentNotes.Text=string.Join("\n\n",items.Select(x=>x.Name+"\n"+
            (x==eye && suit!=null && suit.EyePart==eye.Id?"套装自带同款目镜，加成已计入套装。":EffectText(x))));
        equipmentNotes.Visibility=items.Length==0?Visibility.Collapsed:Visibility.Visible;
    }

    void PickEquipment(string kind)
    {
        if(kind=="title") {
            var picker=new BattleTitlePicker(Window.GetWindow(this),catalog.Titles.Values,titleId,art,
                t=>!playerControlled || !t.IsActive(petId,mode) || !string.IsNullOrWhiteSpace(t.Pending)?EffectText(t):"");
            picker.ShowDialog();
            if(picker.Result.HasValue && picker.Result.Value!=titleId){titleId=picker.Result.Value;Changed();}
            return;
        }
        bool suit=kind=="suit", eye=kind=="cloth";
        var source=suit?catalog.Suits:catalog.Eyewear;
        int selected=suit?suitId:eyewearId;
        string name=suit?"套装":"目镜";
        var choices=source.Values.OrderByDescending(x=>!string.IsNullOrWhiteSpace(x.Applied)?2:
            !string.IsNullOrWhiteSpace(x.Pending)?1:0).ThenBy(x=>x.Id).Select(x=>new BattleChoice {
            Id=x.Id,ArtId=x.ArtId,Label=x.Name,Info=EffectText(x),Original=x.Description,IsAbility=x.IsAbility
        }).ToList();
        int? choice=PickInventory(name+"背包",kind,choices,selected);
        if (!choice.HasValue || choice.Value==selected) return;
        int id=choice.Value;
        if (!catalog.CanWearEyewear(suit?id:suitId,eye?id:eyewearId))
        {
            string other=suit?catalog.Eyewear[eyewearId].Name:catalog.Suits[suitId].Name;
            if(!skin.ConfirmSwap(Window.GetWindow(this),source[id].Name,other))return;
            if (suit) eyewearId=0; else suitId=0;
        }
        if (suit) suitId=id; else eyewearId=id;
        Changed();
    }
}
