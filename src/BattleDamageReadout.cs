using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

internal static class BattleDamageReadout
{
    static readonly Brush Ink=BattleHud.OnLake, Secondary=BattleHud.OnLakeMuted;
    static readonly Brush Minimum=BattleHud.Ice, Track=BattleHud.LakeRule;
    static readonly Brush Variation=new SolidColorBrush(Color.FromRgb(109,166,192));

    // For a guaranteed critical hit, the caller supplies the critical red-damage range.
    internal static void Add(StackPanel pane, string moveName, bool isAttack, bool guaranteedCrit,
            int low, int high, int currentHp, int shield)
    {
        int lower = isAttack ? Math.Max(0, Math.Min(low, high)) : 0;
        int upper = isAttack ? Math.Max(0, Math.Max(low, high)) : 0;
        int hp = Math.Max(0, currentHp);
        string caption = !isAttack ? "属性技能 · 直接红伤" : guaranteedCrit ? "必定致命伤害" : "普通命中伤害";
        if (isAttack && shield > 0) caption += " · 原始红伤";
        var result = new StackPanel {Margin = new Thickness(0, 5, 0, 4)};
        pane.Children.Add(result);
        var label = Text(string.IsNullOrWhiteSpace(moveName) ? caption : moveName + " · " + caption, 13, Secondary);
        label.FontWeight = FontWeights.Normal;
        result.Children.Add(label);

        var value = Text(Range(lower, upper, " – "), 54, Ink);
        value.Name = "DamageRange";
        value.FontWeight = FontWeights.Medium;
        value.TextWrapping = TextWrapping.NoWrap;
        var units = Text("点", 17, Secondary);
        units.VerticalAlignment = VerticalAlignment.Bottom;
        units.Margin = new Thickness(6, 0, 0, 8);
        var numberLine = new StackPanel {Orientation = Orientation.Horizontal};
        numberLine.Children.Add(value);
        numberLine.Children.Add(units);
        result.Children.Add(new Viewbox {Child = numberLine, HorizontalAlignment = HorizontalAlignment.Center,
            Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly});
        AutomationProperties.SetName(value, (string.IsNullOrWhiteSpace(moveName) ? "" : moveName + "，") + caption + "，" + value.Text + " 点");

        if (hp > 0)
        {
            double lowShare = (double)lower / hp, highShare = (double)upper / hp;
            string lowText = lowShare.ToString("0.#%", CultureInfo.InvariantCulture);
            string highText = highShare.ToString("0.#%", CultureInfo.InvariantCulture);
            var share = Text("占目标当前体力 " + (lowText == highText ? lowText : lowText + " – " + highText), 13, Secondary);
            result.Children.Add(share);
            if (isAttack) result.Children.Add(ShareLine(lowShare, highShare));
        }
        else result.Children.Add(Text("目标当前体力为 0", 13, Secondary));

        if (shield > 0)
            result.Children.Add(Text("当前护盾 " + shield + " 点", 15, Ink));
        else if (isAttack && hp > 0)
        {
            var remaining = Text("命中后剩余 " + Range(Math.Max(0, hp - upper), Math.Max(0, hp - lower), "–") + " 体力", 15, Ink);
            remaining.ToolTip = "按本次直接红伤计算。追加伤害与回复另行结算。";
            result.Children.Add(remaining);
        }
    }

    static string Range(int minimum, int maximum, string separator)
    {
        return minimum == maximum ? minimum.ToString(CultureInfo.InvariantCulture) : minimum + separator + maximum;
    }

    static TextBlock Text(string value, double size, Brush color)
    {
        return new TextBlock {Text=value, FontSize=size, Foreground=color, TextAlignment=TextAlignment.Center, TextWrapping=TextWrapping.Wrap};
    }

    static Grid ShareLine(double minimum, double maximum)
    {
        double start = Math.Min(1, minimum), end = Math.Min(1, maximum);
        var line = new Grid {Height=3,MaxWidth=232,Margin=new Thickness(8,8,8,8),Background=Track,
            ToolTip = "整条横线表示目标当前体力，亮色段为最低伤害，紧接的一段为浮动范围。"};
        line.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(start, GridUnitType.Star)});
        line.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(end - start, GridUnitType.Star)});
        line.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(1 - end, GridUnitType.Star)});
        line.Children.Add(new Border {Background = Minimum});
        var band = new Border {Background = Variation};
        Grid.SetColumn(band, 1);
        line.Children.Add(band);
        return line;
    }
}
