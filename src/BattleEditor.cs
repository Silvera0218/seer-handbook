using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

internal static class BattleUI
{
    internal static readonly Brush Green = ColorBrush(0x15, 0x3F, 0x36);
    internal static readonly Brush Ink = ColorBrush(0x20, 0x2A, 0x25);
    internal static readonly Brush Muted = ColorBrush(0x58, 0x6B, 0x60);
    internal static readonly Brush Line = ColorBrush(0xD9, 0xDF, 0xD7);
    internal static readonly Brush Sage = ColorBrush(0xEA, 0xF1, 0xE5);
    internal static readonly Brush Paper = ColorBrush(0xFA, 0xF9, 0xF5);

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
            Background = primary ? Green : Brushes.White, Foreground = primary ? Brushes.White : Ink,
            BorderBrush = primary ? Green : Line, BorderThickness = new Thickness(1),
            MinHeight = 29, Cursor = Cursors.Hand };
        button.Click += (s,e) => click();
        return button;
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
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14) };
    }
}

internal sealed class BattleChoice
{
    public int Id { get; set; }
    public string Label { get; set; }
    public string Info { get; set; }
    public string Display { get { return Label + (Id == 0 ? "" : "   #" + Id); } }
}

internal sealed class BattlePicker : Window
{
    internal int? Result;

    internal BattlePicker(Window owner, string title, IEnumerable<BattleChoice> choices, int selected)
    {
        Title = title;
        Owner = owner;
        Width = 425;
        Height = 480;
        MinWidth = 280;
        MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Background = BattleUI.Paper;
        var container = new DockPanel { Margin = new Thickness(16) };
        Content = container;
        var search = BattleUI.NumberBox("按名称或编号搜索");
        search.Text = "";
        var label = BattleUI.Field("名称或编号", search);
        label.Margin = new Thickness(0,0,0,10);
        DockPanel.SetDock(label, Dock.Top);
        container.Children.Add(label);
        var list = new ListBox { DisplayMemberPath = "Display", BorderBrush = BattleUI.Line };
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        var detail = BattleUI.Text("", 12, BattleUI.Muted);
        detail.MinHeight = 24;
        var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 8, 0, 0) };
        Action choose = () => {
            var item = list.SelectedItem as BattleChoice;
            if (item == null) return;
            Result = item.Id;
            DialogResult = true;
        };
        var accept = BattleUI.Button("确定", choose, true);
        accept.MinWidth = 64;
        accept.IsDefault = true;
        DockPanel.SetDock(accept, Dock.Right);
        footer.Children.Add(accept);
        footer.Children.Add(detail);
        DockPanel.SetDock(footer, Dock.Bottom);
        container.Children.Add(footer);
        container.Children.Add(list);
        var all = choices.ToArray();
        list.ItemsSource = all;
        list.SelectedItem = all.FirstOrDefault(x => x.Id == selected);
        if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
        list.SelectionChanged += (s, e) => {
            var item = list.SelectedItem as BattleChoice;
            detail.Text = item == null ? "没有匹配项" : item.Info;
        };
        if (list.SelectedItem != null) detail.Text = ((BattleChoice)list.SelectedItem).Info;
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

public sealed class BattleEditor : UserControl
{
    readonly BattleCatalog catalog;
    readonly bool allowPetChange;
    readonly StackPanel layout = new StackPanel();
    readonly TextBox level = BattleUI.NumberBox("等级"), iv = BattleUI.NumberBox("个体值");
    readonly ComboBox nature = new ComboBox { MinHeight = 29, VerticalContentAlignment = VerticalAlignment.Center };
    readonly CheckBox awaken = new CheckBox { Content = "神谕觉醒", Foreground = BattleUI.Green };
    readonly TextBox[] ev = new TextBox[6];
    readonly TextBlock[] final = new TextBlock[6], race = new TextBlock[6], bonus = new TextBlock[6];
    readonly TextBlock notice = BattleUI.Text("", 12, BattleUI.Muted);
    readonly TextBlock total = BattleUI.Text("", 12, BattleUI.Muted);
    readonly Button[] skillButtons = new Button[5], markButtons = new Button[3];
    readonly TextBlock[] skillNotes = new TextBlock[5], markNotes = new TextBlock[3];
    readonly TabControl tabs = new TabControl();
    Button petButton;
    int petId;
    int[] moves = new int[5], marks = new int[3];
    bool setting;

    public event EventHandler BuildChanged;

    public void ShowSkills() { tabs.SelectedIndex = 1; }

    public BattleEditor(BattleCatalog catalog, int petId, bool allowPetChange)
    {
        this.catalog = catalog;
        this.allowPetChange = allowPetChange;
        Content = layout;
        Foreground = BattleUI.Ink;
        if (allowPetChange)
        {
            petButton = BattleUI.Button("", ChangePet, false);
            petButton.HorizontalContentAlignment = HorizontalAlignment.Left;
            petButton.Margin = new Thickness(0,0,0,10);
            AutomationProperties.SetName(petButton, "选择精灵");
            layout.Children.Add(petButton);
        }
        var basic = BattleUI.Columns(-1, -1, -2.3);
        BattleUI.Place(basic, BattleUI.Field("等级", level), 0);
        BattleUI.Place(basic, BattleUI.Field("个体值", iv), 1);
        AutomationProperties.SetName(nature, "性格");
        var natures = Enumerable.Range(0, BattleCatalog.Natures.Length)
            .Select(i => new BattleChoice { Id = i, Label = catalog.NatureLabel(i) }).ToList();
        nature.DisplayMemberPath = "Label";
        nature.ItemsSource = natures;
        BattleUI.Place(basic, BattleUI.Field("性格", nature), 2);
        layout.Children.Add(basic);
        awaken.Margin = new Thickness(0, 8, 0, 0);
        layout.Children.Add(awaken);
        tabs.Margin = new Thickness(0, 12, 0, 0);
        tabs.BorderBrush = BattleUI.Line;
        tabs.Background = Brushes.White;
        AddPage("学习力", EffortPage());
        AddPage("技能", SkillsPage());
        AddPage("刻印", MarksPage());
        layout.Children.Add(tabs);
        notice.Margin = new Thickness(0, 6, 0, 0);
        layout.Children.Add(notice);
        level.TextChanged += (s,e) => Changed();
        iv.TextChanged += (s,e) => Changed();
        nature.SelectionChanged += (s,e) => Changed();
        awaken.Checked += (s,e) => Changed();
        awaken.Unchecked += (s,e) => Changed();
        SetControls(catalog.Default(petId));
    }

    void AddPage(string heading, UIElement content)
    {
        var host = new Border { Padding = new Thickness(10), Child = content };
        tabs.Items.Add(new TabItem { Header = heading, Content = host, Padding = new Thickness(10,4,10,4) });
    }

    StackPanel EffortPage()
    {
        var panel = new StackPanel();
        var headings = BattleUI.Columns(-1, -0.9, -1.2, -0.8, -0.9);
        string[] columns = { "属性", "种族", "学习力", "刻印", "面板" };
        for (int c = 0; c < columns.Length; c++)
            BattleUI.Place(headings, BattleUI.Text(columns[c], 12, BattleUI.Muted), c);
        panel.Children.Add(headings);
        for (int stat = 0; stat < 6; stat++)
        {
            var row = BattleUI.Columns(-1, -0.9, -1.2, -0.8, -0.9);
            row.Margin = new Thickness(0, 3, 0, 0);
            BattleUI.Place(row, BattleUI.Text(BattleCatalog.Names[stat], 13, BattleUI.Ink), 0);
            race[stat] = BattleUI.Text("", 13, BattleUI.Muted);
            BattleUI.Place(row, race[stat], 1);
            ev[stat] = BattleUI.NumberBox(BattleCatalog.Names[stat] + "学习力");
            ev[stat].Margin = new Thickness(0,0,7,0);
            ev[stat].TextChanged += (s,e) => Changed();
            BattleUI.Place(row, ev[stat], 2);
            bonus[stat] = BattleUI.Text("", 12, BattleUI.Muted);
            BattleUI.Place(row, bonus[stat], 3);
            final[stat] = BattleUI.Text("", 16, BattleUI.Green);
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
            var b = BattleUI.Button(options[i], () => {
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

    StackPanel SkillsPage()
    {
        var panel = new StackPanel();
        for (int i = 0; i < 5; i++)
        {
            int slot = i;
            string label = i == 4 ? "第五技能" : "技能 " + (i + 1);
            var name = BattleUI.Text(label, 12, BattleUI.Muted);
            var button = BattleUI.Button("", () => PickSkill(slot), false);
            AutomationProperties.SetName(button, label);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            var row = BattleUI.Columns(62, -1);
            BattleUI.Place(row, name, 0);
            BattleUI.Place(row, button, 1);
            skillButtons[i] = button;
            panel.Children.Add(row);
            skillNotes[i] = BattleUI.Text("", 11, BattleUI.Muted);
            skillNotes[i].Margin = new Thickness(62, 2, 0, 7);
            panel.Children.Add(skillNotes[i]);
        }
        return panel;
    }

    StackPanel MarksPage()
    {
        var panel = new StackPanel();
        for (int i = 0; i < 3; i++)
        {
            int slot = i;
            var tag = BattleUI.Text("刻印 " + (i+1),12,BattleUI.Muted);
            var btn = BattleUI.Button("", () => PickMark(slot), false);
            AutomationProperties.SetName(btn, "刻印 " + (i+1));
            btn.HorizontalContentAlignment = HorizontalAlignment.Left;
            var row = BattleUI.Columns(60,-1);
            BattleUI.Place(row,tag,0);
            BattleUI.Place(row,btn,1);
            panel.Children.Add(row);
            markButtons[i] = btn;
            markNotes[i] = BattleUI.Text("", 12, BattleUI.Muted);
            markNotes[i].Margin = new Thickness(60,3,0,9);
            panel.Children.Add(markNotes[i]);
        }
        return panel;
    }

    static int Number(TextBox input, string name)
    {
        int value;
        if (!int.TryParse(input.Text, out value)) throw new FormatException(name + "需要填写整数。");
        return value;
    }

    public BattleBuild Export()
    {
        var result = new BattleBuild {
            PetId = petId, Level = Number(level, "等级"), Iv = Number(iv, "个体值"), NatureId = nature.SelectedIndex,
            Effort = ev.Select(e => Number(e, "学习力")).ToArray(), Awaken = awaken.IsChecked == true,
            MarkIds = (int[])marks.Clone(), MoveIds = (int[])moves.Clone()
        };
        catalog.Validate(result);
        return result;
    }

    public void Apply(BattleBuild build)
    {
        catalog.Validate(build);
        if (!allowPetChange && build.PetId != petId) throw new FormatException("配置属于其他精灵。");
        SetControls(build);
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
        awaken.Visibility = found && pet.Advanced.Length == 6 ? Visibility.Visible : Visibility.Collapsed;
        awaken.IsChecked = build.Awaken;
        if (petButton != null) petButton.Content = found ? pet.Name + "　#" + pet.Id + "　▾" : "选择精灵";
        tabs.IsEnabled = found;
        setting = false;
        Changed();
    }

    public string SkillLine(BattleSkill skill)
    {
        string category = skill.Category == 1 ? "物攻" : skill.Category == 2 ? "特攻" : "属性技";
        return catalog.TypeName(skill.Type) + " · " + category + "　威力 " + skill.Power + "　PP " + skill.Pp;
    }

    static string StatsLine(int[] stats)
    {
        return string.Join("　", Enumerable.Range(0,6).Where(i=>stats[i]!=0)
            .Select(i=>BattleCatalog.Names[i] + stats[i].ToString("+0;-0;0")));
    }

    void Changed()
    {
        if (setting || ev[5] == null) return;
        BattlePet pet;
        bool hasPet = catalog.Pets.TryGetValue(petId, out pet);
        for (int i=0; i<5; i++)
        {
            BattleSkill move;
            if (catalog.Moves.TryGetValue(moves[i], out move))
            {
                skillButtons[i].Content = move.Name;
                skillNotes[i].Text = SkillLine(move);
            }
            else
            {
                skillButtons[i].Content = i==4 && hasPet && pet.Fifth.Length==0 ? "无第五技能" : "选择技能";
                skillNotes[i].Text = "";
            }
            skillButtons[i].IsEnabled = hasPet && (i<4 || pet.Fifth.Length>0);
        }
        for (int i=0; i<3; i++)
        {
            BattleMark mark;
            if (catalog.Marks.TryGetValue(marks[i], out mark))
            {
                markButtons[i].Content=mark.Name;
                markNotes[i].Text=StatsLine(mark.Stats);
            }
            else { markButtons[i].Content="选择刻印"; markNotes[i].Text=""; }
        }
        try
        {
            var build = Export();
            int[] stats = catalog.Stats(build);
            int[] species = build.Awaken ? pet.Advanced : pet.Base;
            for (int i=0; i<6; i++)
            {
                race[i].Text = species[i].ToString();
                final[i].Text = stats[i].ToString();
                bonus[i].Text = marks.Where(id=>id!=0).Sum(id=>catalog.Marks[id].Stats[i]).ToString("+0;-0;—");
            }
            total.Text = "已分配 " + build.Effort.Sum() + " / 510　　剩余 " + (510-build.Effort.Sum());
            notice.Text="";
            notice.Visibility=Visibility.Collapsed;
        }
        catch (FormatException ex)
        {
            for (int i=0; i<6; i++) { final[i].Text="—"; bonus[i].Text="—"; race[i].Text=hasPet ? pet.Base[i].ToString() : "—"; }
            notice.Text=ex.Message;
            notice.Foreground=Brushes.Firebrick;
            notice.Visibility=Visibility.Visible;
            total.Text="";
        }
        if (BuildChanged != null) BuildChanged(this, EventArgs.Empty);
    }

    int? Pick(string title, IEnumerable<BattleChoice> choices, int selected)
    {
        var picker = new BattlePicker(Window.GetWindow(this), title, choices, selected);
        picker.ShowDialog();
        return picker.Result;
    }

    void ChangePet()
    {
        var options = catalog.Pets.Values.OrderBy(p=>p.Id).Select(p=>new BattleChoice {
            Id=p.Id, Label=p.Name, Info=catalog.TypeName(p.Type)+"系"
        });
        int? choice = Pick("选择精灵",options,petId);
        if (choice.HasValue && choice.Value != petId) SetControls(catalog.Default(choice.Value));
    }

    void PickSkill(int slot)
    {
        BattlePet pet = catalog.Pets[petId];
        var learnable = slot == 4 ? pet.Fifth.AsEnumerable() :
            (awaken.IsChecked == true ? pet.Regular.Concat(pet.AdvancedMoves) : pet.Regular);
        var options = learnable.Distinct().Where(id => id==moves[slot] || !moves.Contains(id))
            .Select(id => catalog.Moves[id]).Select(s=>new BattleChoice {
                Id=s.Id, Label=s.Name, Info=SkillLine(s)+"　先制 "+s.Priority
            }).ToList();
        options.Insert(0,new BattleChoice { Id=0,Label="留空",Info="" });
        var choice = Pick(slot == 4 ? "选择第五技能" : "选择技能 " + (slot+1),options,moves[slot]);
        if (choice.HasValue) { moves[slot]=choice.Value; Changed(); }
    }

    void PickMark(int slot)
    {
        int lv;
        int.TryParse(level.Text,out lv);
        var options = catalog.Marks.Values.Where(m=>m.Fits(petId,lv))
            .Where(m => m.Copies<=0 || marks.Where((v,i)=>i!=slot && v==m.Id).Count()<m.Copies)
            .OrderByDescending(m=>m.Owners.Length!=0).ThenBy(m=>m.Id)
            .Select(m => new BattleChoice { Id=m.Id,Label=m.Name,Info=StatsLine(m.Stats) }).ToList();
        options.Insert(0,new BattleChoice { Id=0,Label="留空",Info="" });
        var choice=Pick("选择刻印 " + (slot+1),options,marks[slot]);
        if (choice.HasValue) { marks[slot]=choice.Value; Changed(); }
    }
}
