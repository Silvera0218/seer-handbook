using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

internal sealed class BattlePlayCard
{
    internal readonly Button Button;
    readonly bool fifth;
    readonly ArtImages art;
    readonly Image element;
    readonly TextBlock name, pp, power;
    readonly Grid face = new Grid();

    internal BattlePlayCard(int slot, ArtImages art, Action choose)
    {
        fifth = slot == 4;
        this.art = art;
        Button = BattleHud.Button("", choose, false);
        Button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Button.VerticalContentAlignment = VerticalAlignment.Center;
        Button.Background = BattleHud.Surface;
        Button.Padding = new Thickness(9, 5, 9, 5);
        Button.Margin = new Thickness(2, 3, 2, 3);
        face.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        face.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        face.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (fifth)
        {
            var series = BattleHud.Text("第五技能", 11, BattleHud.Warm);
            series.FontWeight = FontWeights.SemiBold;
            series.Margin = new Thickness(0, 0, 0, 2);
            face.Children.Add(series);
        }
        var title = new DockPanel();
        element = new Image { Width = 24, Height = 24, Margin = new Thickness(0, 0, 5, 0), Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(element, BitmapScalingMode.HighQuality);
        DockPanel.SetDock(element, Dock.Left);
        title.Children.Add(element);
        name = BattleHud.Text("", 15, BattleHud.Ink);
        name.FontWeight = FontWeights.SemiBold;
        title.Children.Add(name);
        Grid.SetRow(title, 1);
        face.Children.Add(title);
        var metrics = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        pp = BattleHud.Text("", 12, BattleHud.Accent);
        pp.FontWeight = FontWeights.SemiBold;
        pp.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(pp, Dock.Right);
        metrics.Children.Add(pp);
        power = BattleHud.Text("", 12, BattleHud.Muted);
        metrics.Children.Add(power);
        Grid.SetRow(metrics, 2);
        face.Children.Add(metrics);
        Button.Content = face;
    }

    internal void Show(BattleCatalog db, BattleSkill move, int remaining, bool canAct, bool lastUsed)
    {
        bool equipped = move != null;
        Button.Visibility = equipped ? Visibility.Visible : Visibility.Collapsed;
        Button.IsEnabled = canAct && equipped && remaining > 0;
        Button.BorderBrush = lastUsed ? (fifth ? BattleHud.Warm : BattleHud.Accent) : Brushes.Transparent;
        Button.Background = lastUsed ? BattleHud.Selected : BattleHud.Surface;
        element.Source = !equipped || art == null ? null : art.TypeIcon(BattleEditor.IconType(move));
        element.Visibility = element.Source == null ? Visibility.Collapsed : Visibility.Visible;
        name.Text = equipped ? move.Name : "未配招";
        pp.Text = equipped ? "PP " + remaining + "/" + move.Pp : "";
        pp.Foreground = equipped && remaining == 0 ? BattleHud.Warm : BattleHud.Accent;
        power.Text = equipped ? "威力 " + move.Power : "";
        string slot = fifth ? "第五技能" : "普通技能";
        string detail = equipped ? slot + "　" + move.Name + "　" + pp.Text + "　" + power.Text : slot + "未配置";
        AutomationProperties.SetName(Button, detail);
        if (equipped)
        {
            detail += Environment.NewLine + (move.Category == 4 ? "属性技能" : db.TypeName(move.Type)) +
                "　先制 " + move.Priority.ToString("+0;-0;0");
            if (remaining == 0) detail += "　PP 已耗尽";
        }
        Button.ToolTip = detail;
        ToolTipService.SetShowOnDisabled(Button, true);
    }
}

public sealed class BattlePlayPanel : UserControl
{
    readonly BattleCatalog db;
    readonly BattlePlayCard[] cards = new BattlePlayCard[5];
    readonly Grid skills = new Grid();
    readonly StackPanel events = new StackPanel();
    readonly StackPanel commands = new StackPanel();
    readonly TextBlock command, opponent, delta, position, issue;
    readonly Button previous, next, latest, restart, pass;
    readonly FrameworkElement history;
    int leftSlot, rightSlot, cursor, layoutMode = -1, layoutMask = -1;
    BattlePolicy policy;
    public event Action Changed;
    public BattleSession Session { get; private set; }
    public BattleRoundFrame Frame { get { return Session == null ? null : Session.History[cursor]; } }

    public BattlePlayPanel(BattleCatalog db, ArtImages art)
    {
        this.db = db;
        var panel = new StackPanel();
        var heading = new DockPanel();
        restart = BattleHud.Button("重新开局", Restart, false);
        restart.MinHeight = 44;
        DockPanel.SetDock(restart, Dock.Right);
        heading.Children.Add(restart);
        latest = BattleHud.Button("继续对战", ReturnToCurrent, true);
        latest.MinHeight = 44;
        DockPanel.SetDock(latest, Dock.Right);
        heading.Children.Add(latest);
        var captions = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        var instruction = new WrapPanel();
        command = BattleHud.Text("选择技能", 17, BattleHud.Ink);
        command.FontWeight = FontWeights.SemiBold;
        command.Margin = new Thickness(0, 0, 8, 0);
        opponent = BattleHud.Text("", 12, BattleHud.Muted);
        instruction.Children.Add(command);
        instruction.Children.Add(opponent);
        captions.Children.Add(instruction);
        delta = BattleHud.Text("", 13, BattleHud.Ink);
        delta.Margin = new Thickness(0, 2, 0, 0);
        captions.Children.Add(delta);
        heading.Children.Add(captions);
        panel.Children.Add(heading);
        skills.Margin = new Thickness(0, 4, 0, 4);
        for (int i = 0; i < 5; i++) skills.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 3; i++) skills.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (int slot in new[] { 4, 0, 1, 2, 3 })
        {
            int selected = slot;
            cards[slot] = new BattlePlayCard(slot, art, () => Choose(selected));
            skills.Children.Add(cards[slot].Button);
        }
        SizeChanged += (s, e) => ArrangeCards(ActualWidth);
        commands.Children.Add(skills);
        pass = BattleHud.Button("我方 PP 已耗尽 · 结算对方行动", () => Choose(-1), false);
        pass.MinHeight = 44;
        pass.HorizontalAlignment = HorizontalAlignment.Left;
        commands.Children.Add(pass);
        issue = BattleHud.Text("", 13, BattleHud.Warm);
        commands.Children.Add(issue);

        var review = new StackPanel();
        var controls = new WrapPanel { Margin = new Thickness(0, 3, 0, 5), VerticalAlignment = VerticalAlignment.Center };
        position = BattleHud.Text("", 14, BattleHud.Ink);
        position.FontWeight = FontWeights.SemiBold;
        position.Margin = new Thickness(0, 2, 12, 2);
        previous = ReviewButton("上一回合", () => ViewRound(cursor - 1));
        next = ReviewButton("下一回合", () => ViewRound(cursor + 1));
        controls.Children.Add(position);
        controls.Children.Add(previous);
        controls.Children.Add(next);
        review.Children.Add(controls);
        review.Children.Add(events);
        history = new Border { BorderBrush = BattleHud.Line, BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 6, 0, 0), Margin = new Thickness(0, 3, 0, 0), Child = review };
        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.Children.Add(commands);
        body.Children.Add(history);
        panel.Children.Add(body);
        Content = panel;
        Render();
    }

    static Button ReviewButton(string label, Action act)
    {
        var button = BattleHud.Button(label, act, false);
        button.MinHeight = 44;
        button.Margin = new Thickness(0, 1, 5, 1);
        AutomationProperties.SetName(button, label);
        return button;
    }

    void ArrangeCards(double width)
    {
        int mode = width >= 760 ? 5 : width >= 500 ? 3 : 2;
        var ordinary = Enumerable.Range(0, 4).Where(i => cards[i].Button.Visibility == Visibility.Visible).ToArray();
        bool fifth = cards[4].Button.Visibility == Visibility.Visible;
        int mask = ordinary.Sum(i => 1 << i) + (fifth ? 16 : 0);
        if (mode == layoutMode && mask == layoutMask) return;
        layoutMode = mode;
        layoutMask = mask;
        int count = ordinary.Length + (fifth ? 1 : 0);
        skills.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
        bool shortRow = mode == 5 && count > 0 && count < 4;
        skills.HorizontalAlignment = shortRow ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        skills.Width = shortRow ? count * 230 : double.NaN;
        int columns = Math.Min(mode, count);
        if (mode == 3 && !fifth && count == 4) columns = 2;
        for (int col = 0; col < 5; col++)
            skills.ColumnDefinitions[col].Width = col < columns ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        if (count == 0) return;
        bool tallFifth = mode == 3 && fifth && ordinary.Length > 2;
        if (fifth)
            PlaceCard(cards[4].Button, 0, 0, mode == 2 ? columns : 1, tallFifth ? 2 : 1);
        for (int index = 0; index < ordinary.Length; index++)
        {
            int column, row, span = 1;
            if (tallFifth)
            {
                column = 1 + index % 2;
                row = index / 2;
                if (ordinary.Length == 3 && index == 2) span = 2;
            }
            else if (mode == 2)
            {
                column = index % columns;
                row = index / columns + (fifth ? 1 : 0);
                if (column == 0 && index == ordinary.Length - 1) span = columns;
            }
            else
            {
                int position = index + (fifth ? 1 : 0);
                column = position % columns;
                row = position / columns;
            }
            PlaceCard(cards[ordinary[index]].Button, column, row, span, 1);
        }
    }

    static void PlaceCard(Button button, int column, int row, int columns, int rows)
    {
        Grid.SetColumn(button, column);
        Grid.SetColumnSpan(button, columns);
        Grid.SetRow(button, row);
        Grid.SetRowSpan(button, rows);
        button.MinHeight = 54;
    }

    public void Configure(BattleBuild a, BattleBuild b, int selectedLeft, int selectedRight, BattlePolicy strategy,
                          int seed, bool leftOwnsRoom, BattleMode mode)
    {
        if (Session != null && leftSlot == selectedLeft && rightSlot == selectedRight && strategy == policy &&
            Session.Matches(a, b, seed, leftOwnsRoom, mode)) return;
        try { Session = new BattleSession(db, a, b, seed, leftOwnsRoom, mode); }
        catch (FormatException ex) { Clear(ex.Message); return; }
        leftSlot = selectedLeft;
        rightSlot = selectedRight;
        policy = strategy;
        cursor = 0;
        Present();
    }

    public void Clear() { Clear("请先完成双方配招。"); }

    void Clear(string message)
    {
        if (Session == null && issue.Text == message) return;
        Session = null;
        cursor = 0;
        Present(message);
    }

    public void Restart()
    {
        if (Session == null) return;
        Session = Session.Restart();
        cursor = 0;
        Present();
    }

    public void RunAuto()
    {
        if (Session == null) throw new FormatException(issue.Text.Length == 0 ? "请先完成双方配招。" : issue.Text);
        var fresh = Session.Restart();
        while (!fresh.Finished) fresh.StepAuto(policy, leftSlot, rightSlot);
        Session = fresh;
        cursor = fresh.Current.Round;
        Present();
    }

    public void ViewRound(int round)
    {
        if (Session == null || round < 0 || round >= Session.History.Count || cursor == round) return;
        cursor = round;
        Present();
    }

    void ReturnToCurrent()
    {
        if (Session == null) return;
        ViewRound(Session.Current.Round);
        if (Session.Finished) return;
        var available = cards.FirstOrDefault(card => card.Button.IsEnabled);
        if (available != null) available.Button.Focus();
        else if (pass.IsVisible) pass.Focus();
    }

    void Choose(int slot)
    {
        if (Session == null || Session.Finished || cursor != Session.Current.Round) return;
        try { cursor = Session.Play(slot, policy, rightSlot).Round; }
        catch (FormatException e) { Issue(e.Message); return; }
        Present();
    }

    void Present(string message = "")
    {
        Issue(message);
        Render();
        var changed = Changed;
        if (changed != null) changed();
    }

    void Issue(string message)
    {
        issue.Text = message;
        issue.Visibility = message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    void Render()
    {
        var frame = Frame;
        bool ready = Session != null, live = ready && cursor == Session.Current.Round;
        bool canAct = live && !Session.Finished;
        if (!ready || canAct) command.Text = cursor == 0 ? "选择技能" : "选择下一招";
        else if (live) command.Text = frame.Outcome;
        else command.Text = cursor == 0 ? "回看开局" : "回看第 " + cursor + " 回合";
        command.Foreground = ready && live && Session.Finished ? BattleHud.Warm : BattleHud.Ink;
        opponent.Text = ready ? OpponentPlan(frame) : "";
        opponent.Visibility = canAct ? Visibility.Visible : Visibility.Collapsed;
        restart.Visibility = live && cursor > 0 ? Visibility.Visible : Visibility.Collapsed;
        latest.Visibility = ready && !live ? Visibility.Visible : Visibility.Collapsed;
        latest.Content = ready && Session.Finished ? "回到终局" : "继续对战";
        AutomationProperties.SetName(latest, latest.Content.ToString());
        delta.Text = cursor > 0 ? RoundDelta(Session.History[cursor - 1], frame) : "";
        delta.Visibility = cursor > 0 ? Visibility.Visible : Visibility.Collapsed;
        var lastAction = frame == null ? null : frame.Actions.FirstOrDefault(action => action.IsLeft);
        for (int i = 0; i < cards.Length; i++)
        {
            int moveId = ready ? frame.Left.MoveIds[i] : 0;
            cards[i].Show(db, moveId == 0 ? null : db.Moves[moveId], ready ? frame.Left.Pp[i] : 0,
                canAct, lastAction != null && lastAction.Slot == i);
        }
        ArrangeCards(ActualWidth > 0 ? ActualWidth : 900);
        pass.Visibility = canAct && !frame.Left.Pp.Any(n => n > 0) ? Visibility.Visible : Visibility.Collapsed;
        history.Visibility = ready && Session.Current.Round > 0 ? Visibility.Visible : Visibility.Collapsed;
        bool reviewFirst = history.Visibility == Visibility.Visible && !canAct;
        Grid.SetRow(history, reviewFirst ? 0 : 1);
        Grid.SetRow(commands, reviewFirst ? 1 : 0);
        events.Children.Clear();
        if (history.Visibility != Visibility.Visible) return;
        position.Text = live ? "第 " + cursor + " 回合" : "共 " + Session.Current.Round + " 回合";
        previous.IsEnabled = cursor > 0;
        next.IsEnabled = !live;
        foreach (var action in frame.Actions) events.Children.Add(ActionRow(action));
        if (frame.EndNotes.Count > 0)
            events.Children.Add(Note("回合结束", string.Join(" · ", frame.EndNotes)));
        if (frame.EquipmentNotes.Count > 0)
        {
            var details = BattleHud.Text(string.Join(Environment.NewLine, frame.EquipmentNotes), 12, BattleHud.Muted);
            details.Margin = new Thickness(12, 4, 0, 4);
            events.Children.Add(new Expander { Header = "装备生效说明", Content = details, Foreground = BattleHud.Muted });
        }
    }

    static string RoundDelta(BattleRoundFrame before, BattleRoundFrame after)
    {
        var sides = new List<string>();
        AddSideDelta(sides, "我方", before.Left, after.Left);
        AddSideDelta(sides, "对方", before.Right, after.Right);
        return sides.Count == 0 ? "双方体力未变" : string.Join("　", sides);
    }

    static void AddSideDelta(List<string> sides, string side, BattleRoundSide before, BattleRoundSide after)
    {
        var changed = new List<string>();
        AddDelta(changed, "体力", after.Hp - before.Hp);
        AddDelta(changed, "护盾", after.Shield - before.Shield);
        AddDelta(changed, "护罩", after.Barrier - before.Barrier);
        if (changed.Count > 0) sides.Add(side + string.Join("、", changed));
    }

    static void AddDelta(List<string> values, string name, int difference)
    {
        if (difference != 0) values.Add(name + (difference > 0 ? " +" : " −") + Math.Abs(difference));
    }

    string OpponentPlan(BattleRoundFrame frame)
    {
        if (policy == BattlePolicy.Rotation) return "对方按配招顺序出招";
        if (rightSlot < 0 || rightSlot >= frame.Right.MoveIds.Count || frame.Right.MoveIds[rightSlot] == 0)
            return "请选择对方的出战技能";
        var move = db.Moves[frame.Right.MoveIds[rightSlot]];
        if (frame.Right.Pp[rightSlot] == 0) return "对方「" + move.Name + "」PP 已耗尽";
        return "对方出招　" + move.Name + "　PP " + frame.Right.Pp[rightSlot] + "/" + move.Pp;
    }

    static UIElement ActionRow(BattleRoundAction action)
    {
        Brush side = action.IsLeft ? BattleHud.Accent : BattleHud.Warm;
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var marker = BattleHud.Text(action.IsLeft ? "我方" : "对方", 12, side);
        marker.FontWeight = FontWeights.SemiBold;
        marker.VerticalAlignment = VerticalAlignment.Top;
        marker.Margin = new Thickness(0, 2, 12, 0);
        row.Children.Add(marker);
        var line = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = BattleHud.Ink, FontSize = 13, LineHeight = 20 };
        line.Inlines.Add(new System.Windows.Documents.Run(action.Slot < 0 ? action.PetName : action.MoveName) { FontWeight = FontWeights.SemiBold });
        line.Inlines.Add(new System.Windows.Documents.Run("　" + string.Join(" · ", action.Notes)) { Foreground = BattleHud.Muted });
        Grid.SetColumn(line, 1);
        row.Children.Add(line);
        return new Border { BorderBrush = side, BorderThickness = new Thickness(2, 0, 0, 0),
            Padding = new Thickness(8, 3, 6, 3), Margin = new Thickness(0, 2, 0, 1), Child = row };
    }

    static UIElement Note(string caption, string value)
    {
        var label = BattleHud.Text(caption + "　" + value, 12, BattleHud.Muted);
        label.Margin = new Thickness(10, 4, 0, 3);
        return label;
    }
}
