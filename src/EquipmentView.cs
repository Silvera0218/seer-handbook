using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public sealed class EquipmentView {
    public sealed class Suit {
        public bool IsAbility { get; set; }
        public string Description { get; set; }
        public int[] Parts { get; set; }
        public string[] Effects { get; set; }
    }
    public sealed class Part {
        public bool IsEyewear { get; set; }
        public bool IsAbility { get; set; }
        public string Name { get; set; }
        public string Slot { get; set; }
        public int Owner { get; set; }
        public string OwnerName { get; set; }
        public string[] Effects { get; set; }
    }
    public sealed class Reference {
        public string Section { get; set; }
        public int Id { get; set; }
        public string Name { get; set; }
        public string Role { get; set; }
    }
    public sealed class Mark {
        public int Horns { get; set; }
        public int? StatEntries { get; set; }
        public string Type { get; set; }
        public string Description { get; set; }
        public int Quality { get; set; }
        public int Limit { get; set; }
        public int[] Base { get; set; }
        public int[] Max { get; set; }
        public int[] Hidden { get; set; }
        public Reference[] References { get; set; }
    }
    public sealed class Directory {
        public Dictionary<string, Suit> Suits { get; set; }
        public Dictionary<string, Part> Parts { get; set; }
        public Dictionary<string, Mark> Marks { get; set; }
    }

    static readonly Brush TextInk = Handbook.TextColor;
    static readonly Brush SubtleInk = ColorBrush("#63636B");
    static readonly Brush Accent = Handbook.Accent;
    static readonly Brush Rule = Handbook.Divider;
    static readonly Brush Tinted = ColorBrush("#E8F2FF");
    static readonly Brush Paper = Handbook.Canvas;
    static readonly string[] StatNames = { "攻击", "防御", "特攻", "特防", "速度", "体力" };
    readonly Func<string, string> read;
    readonly Action<string, int, Image, TextBlock> showImage;
    readonly Action<string, int> navigate;
    Directory data;

    public EquipmentView(Func<string, string> read, Action<string, int, Image, TextBlock> showImage,
                         Action<string, int> navigate = null) {
        this.read = read;
        this.showImage = showImage;
        this.navigate = navigate;
    }

    public bool TryShow(string section, string id, StackPanel panel) {
        int number;
        if ((section != "cloth" && section != "MintMark") || !Int32.TryParse(id, out number))
            return false;
        Load();
        if (section == "MintMark") {
            Mark mark;
            if (!data.Marks.TryGetValue(id, out mark)) return false;
            RenderMark(number, mark, panel);
        } else {
            Suit suit;
            Part part;
            if (data.Suits.TryGetValue(id, out suit)) RenderSuit(number, suit, panel);
            else if (data.Parts.TryGetValue(id, out part)) RenderPart(number, part, panel);
            else return false;
        }
        return true;
    }
    void Load() {
        if(data==null)data=new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Deserialize<Directory>(read("equipment.json"));
    }
    public IEnumerable<Entry> FilterClothes(IEnumerable<Entry> entries,int group,int category) {
        if(group==1)return entries.Where(e=>e.Kind=="cloth");
        if(group!=0 && group!=3)return entries;
        Load();
        if(group==0)return entries.Where(e=>e.Kind=="suit" && (category==0 || data.Suits[e.Id].IsAbility==(category==1)));
        return entries.Where(e=>e.Kind=="cloth" && data.Parts[e.Id].IsEyewear &&
            (category==0 || data.Parts[e.Id].IsAbility==(category==1)));
    }
    public IEnumerable<Entry> FilterMarks(IEnumerable<Entry> entries,MarkFilterState options) {
        var newest=entries.OrderByDescending(e=>e.ArtId);
        if(options.Corners==0 && options.Owner==0 && options.Sort==0)return newest;
        Load();
        var matches=newest.Where(e=>{
            var m=data.Marks[e.Id];
            return options.Matches(m.Horns,m.References.Any(r=>r.Role=="适用精灵"));
        });
        if(options.Sort==0)return matches;
        return matches.OrderByDescending(e=>{
            var m=data.Marks[e.Id];
            return options.Score(m.Max)+options.Score(m.Hidden);
        });
    }

    static Brush ColorBrush(string hex) {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        brush.Freeze();
        return brush;
    }

    static TextBlock Text(string value, double size, Brush ink, bool bold = false) {
        return new TextBlock {
            Text = value, FontSize = size, Foreground = ink, TextWrapping = TextWrapping.Wrap,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
        };
    }

    static Border Card(UIElement child) {
        return new Border { Child = child, Background = Brushes.White, BorderBrush = Rule,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14) };
    }

    static void Section(StackPanel host, string title) {
        var text = Text(title, 17, Accent, true);
        text.Margin = new Thickness(0, 22, 0, 9);
        host.Children.Add(text);
    }

    FrameworkElement Picture(string kind, int id, string label, double width, double height) {
        var picture = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(5) };
        AutomationProperties.SetName(picture, label);
        var status = Text("", 11, SubtleInk);
        status.TextAlignment = TextAlignment.Center;
        status.VerticalAlignment = VerticalAlignment.Center;
        status.Margin = new Thickness(4);
        var layer = new Grid();
        layer.Children.Add(picture);
        layer.Children.Add(status);
        showImage(kind, id, picture, status);
        return new Border { Width = width, Height = height, CornerRadius = new CornerRadius(7),
                            Background = Paper, Child = layer };
    }

    UIElement Link(string section, int id, string name) {
        if (navigate == null) return Text(name, 14, Accent, true);
        var button = new Button {
            Content = name, Foreground = Accent, Background = Tinted, Cursor = Cursors.Hand,
            BorderThickness = new Thickness(0), Padding = new Thickness(9, 5, 9, 5),
            HorizontalAlignment = HorizontalAlignment.Left, HorizontalContentAlignment = HorizontalAlignment.Left
        };
        button.Click += (s, e) => navigate(section, id);
        return button;
    }

    static void Summary(StackPanel panel, FrameworkElement art, StackPanel copy) {
        art.VerticalAlignment = VerticalAlignment.Center;
        copy.Margin = new Thickness(16, 0, 0, 0);
        copy.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(art);
        Grid.SetColumn(copy, 1);
        grid.Children.Add(copy);
        panel.Children.Add(Card(grid));
    }

    static void Paragraph(Panel panel, string value) {
        var text = Text(value, 14, TextInk);
        text.LineHeight = 23;
        text.Margin = new Thickness(0, 5, 0, 0);
        panel.Children.Add(text);
    }

    void RenderSuit(int id, Suit suit, StackPanel panel) {
        var summary = new StackPanel();
        summary.Children.Add(Text("套装效果", 16, Accent, true));
        if (suit.Effects.Length == 0) Paragraph(summary, "暂无加成记录");
        foreach (var effect in suit.Effects) Paragraph(summary, effect);
        Summary(panel, Picture("suit", id, "套装外观", 102, 145), summary);
        if (suit.Parts.Length > 0) Section(panel, "套装部件");
        var parts = new WrapPanel();
        panel.Children.Add(parts);
        foreach (int pid in suit.Parts) {
            Part part;
            if (!data.Parts.TryGetValue(pid.ToString(), out part)) continue;
            var content = new StackPanel { Width = 100 };
            content.Children.Add(Picture("cloth", pid, part.Name, 92, 68));
            var name = Text(part.Name, 13, TextInk, true);
            name.Margin = new Thickness(0, 7, 0, 2);
            content.Children.Add(name);
            content.Children.Add(Text(part.Slot, 12, SubtleInk));
            FrameworkElement tile;
            if (navigate == null) tile = Card(content);
            else {
                var button = new Button {
                    Content = content, Background = Brushes.White, BorderBrush = Rule,
                    BorderThickness = new Thickness(1), Padding = new Thickness(9), Cursor = Cursors.Hand,
                    VerticalContentAlignment = VerticalAlignment.Top, HorizontalContentAlignment = HorizontalAlignment.Center,
                    ToolTip = "查看" + part.Name
                };
                int partId = pid;
                button.Click += (s, e) => navigate("cloth", partId);
                AutomationProperties.SetName(button, "查看" + part.Name);
                tile = button;
            }
            tile.Margin = new Thickness(0, 0, 8, 8);
            parts.Children.Add(tile);
        }
        if (!String.IsNullOrWhiteSpace(suit.Description)) {
            Section(panel, "套装介绍");
            Paragraph(panel, suit.Description);
        }
    }

    void RenderPart(int id, Part part, StackPanel panel) {
        var copy = new StackPanel();
        copy.Children.Add(Text(part.Slot + "装扮", 16, Accent, true));
        if (part.Owner > 0 && !String.IsNullOrWhiteSpace(part.OwnerName)) {
            var label = Text("所属套装", 12, SubtleInk);
            label.Margin = new Thickness(0, 9, 0, 3);
            copy.Children.Add(label);
            copy.Children.Add(Link("cloth", part.Owner, part.OwnerName));
        }
        Summary(panel, Picture("cloth", id, part.Name, 104, 104), copy);
        if (part.Effects.Length > 0) {
            Section(panel, "单件效果");
            foreach (var s in part.Effects) Paragraph(panel, s);
        }
        Suit owner;
        if (data.Suits.TryGetValue(part.Owner.ToString(), out owner) && owner.Effects.Length > 0) {
            Section(panel, "套装效果");
            foreach (var s in owner.Effects) Paragraph(panel, s);
        }
    }

    void RenderMark(int id, Mark mark, StackPanel panel) {
        var copy = new StackPanel();
        bool standard = mark.Max.Length == StatNames.Length;
        bool hidden = standard && mark.Hidden.Length == StatNames.Length && mark.Hidden.Any(n => n != 0);
        if (standard) {
            copy.Children.Add(Text(hidden ? "满级总加成（含隐藏）" : "总属性加成", 13, SubtleInk));
            copy.Children.Add(Text("+" + (mark.Max.Sum() + (hidden ? mark.Hidden.Sum() : 0)), 29, Accent, true));
        } else if (!String.IsNullOrEmpty(mark.Description)) {
            copy.Children.Add(Text("刻印效果", 15, Accent, true));
            Paragraph(copy, mark.Description);
        } else {
            copy.Children.Add(Text(mark.Type, 15, Accent, true));
        }
        var notes = new List<string>();
        if (mark.Horns>=1 && mark.Horns<=6) {
            string angle="一二三四五六"[mark.Horns-1]+"角";
            if (mark.StatEntries.HasValue)
                angle+="（"+mark.StatEntries.Value+" 条属性词条）";
            notes.Add(angle);
        }
        if (mark.Limit > 0) notes.Add("数量上限 " + mark.Limit);
        var metadata = Text(String.Join("  ·  ", notes), 12, SubtleInk);
        metadata.Margin = new Thickness(0, 6, 0, 0);
        copy.Children.Add(metadata);
        Summary(panel, Picture("mark", id, "刻印图标", 88, 88), copy);
        if (standard) {
            Section(panel, "属性明细");
            panel.Children.Add(Stats(mark, hidden));
        }
        foreach (var group in mark.References.GroupBy(r => r.Role)) {
            Section(panel, group.Key);
            var links = new WrapPanel();
            foreach (var reference in group) {
                var link = (FrameworkElement)Link(reference.Section, reference.Id, reference.Name);
                link.Margin = new Thickness(0, 0, 8, 6);
                links.Children.Add(link);
            }
            panel.Children.Add(links);
        }
    }

    static Grid Stats(Mark mark, bool hidden) {
        bool grows = mark.Base.Length == StatNames.Length;
        var titles = new List<string> { "属性" };
        if (grows) titles.Add("初始");
        titles.Add(grows ? "满级" : "加成");
        if (hidden) { titles.Add("隐藏"); titles.Add("合计"); }
        var grid = new Grid();
        foreach (var title in titles)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        StatRow(grid, titles, true);
        for (int i = 0; i < StatNames.Length; i++) {
            if (mark.Max[i]==0 && (!grows || mark.Base[i]==0) && (!hidden || mark.Hidden[i]==0)) continue;
            var values = new List<string> { StatNames[i] };
            if (grows) values.Add(mark.Base[i].ToString());
            values.Add(mark.Max[i].ToString());
            if (hidden) {
                values.Add(mark.Hidden[i].ToString());
                values.Add((mark.Max[i] + mark.Hidden[i]).ToString());
            }
            StatRow(grid, values, false);
        }
        return grid;
    }

    static void StatRow(Grid grid, IList<string> cells, bool header) {
        int row = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int col = 0; col < cells.Count; col++) {
            var cell = Text(cells[col], header ? 12 : 14, header ? SubtleInk : TextInk, !header && col == cells.Count - 1);
            cell.TextAlignment = col == 0 ? TextAlignment.Left : TextAlignment.Right;
            var border = new Border {
                Child = cell, Background = header ? Tinted : Brushes.White, BorderThickness = new Thickness(0, 0, 0, 1),
                BorderBrush = Rule, Padding = new Thickness(8, 5, 8, 5)
            };
            Grid.SetRow(border, row);
            Grid.SetColumn(border, col);
            grid.Children.Add(border);
        }
    }
}
