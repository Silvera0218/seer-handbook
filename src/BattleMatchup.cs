using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

internal sealed class BattleMatchup : Grid
{
    readonly ArtImages art;
    readonly OriginalArtStore originals;
    readonly Image[] portraits = new Image[2];
    readonly TextBlock[] names = new TextBlock[2], roles = new TextBlock[2];
    readonly int[] petIds = new int[2];
    readonly TextBlock arrow;
    internal readonly Button[] Sides = new Button[2];
    internal event Action<bool> Selected;

    internal BattleMatchup(ArtImages art, OriginalArtStore originals, BattleStage stage)
    {
        this.art = art;
        this.originals = originals;
        MaxWidth = 820;
        MinHeight = 52;
        VerticalAlignment = VerticalAlignment.Top;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        AddSide(0, stage.BodyArt(false));
        AddSide(1, stage.BodyArt(true));
        arrow = BattleHud.Text("→", 20, BattleHud.OnLakeMuted);
        arrow.TextAlignment = TextAlignment.Center;
        arrow.Margin = new Thickness(4, 0, 4, 0);
        arrow.IsHitTestVisible = false;
        SetColumn(arrow, 1);
        Children.Add(arrow);
        SizeChanged += (s, e) => {
            bool narrow = ActualWidth < 500;
            foreach (var text in names) text.FontSize = narrow ? 15 : 18;
            foreach (var image in portraits) image.Width = image.Height = narrow ? 62 : 80;
        };
    }

    void AddSide(int index, Image body)
    {
        bool right = index == 1;
        var button = BattleHud.Button("", () => {
            var handler = Selected;
            if (handler != null) handler(right);
        }, false);
        button.MinHeight = 48;
        button.Padding = new Thickness(3, 3, 3, 3);
        button.Background = Brushes.Transparent;
        button.BorderBrush = Brushes.Transparent;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.IsEnabled = false;
        var face = new DockPanel();
        var portrait = new Image { Width = 62, Height = 62, Stretch = Stretch.Uniform, RenderTransformOrigin = new Point(.5,.5),
            Margin = right ? new Thickness(6, 0, 0, 0) : new Thickness(0, 0, 6, 0) };
        // The stage owns the original download and cache. Both views use the same bitmap.
        var source = new Binding("Source") {Source = body};
        var style = new Style(typeof(Image));
        style.Setters.Add(new Setter(Image.SourceProperty, source));
        if (!right) style.Setters.Add(new Setter(RenderTransformProperty, new ScaleTransform(-1,1)));
        var fallback = new DataTrigger {Binding = source, Value = null};
        fallback.Setters.Add(new Setter(Image.SourceProperty, new Binding("Tag") {RelativeSource = RelativeSource.Self}));
        fallback.Setters.Add(new Setter(RenderTransformProperty, Transform.Identity));
        style.Triggers.Add(fallback);
        portrait.Style = style;
        RenderOptions.SetBitmapScalingMode(portrait, BitmapScalingMode.HighQuality);
        DockPanel.SetDock(portrait, right ? Dock.Right : Dock.Left);
        face.Children.Add(portrait);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = BattleHud.Text("", 17, BattleHud.OnLake);
        name.TextWrapping = TextWrapping.Wrap;
        name.FontWeight = FontWeights.SemiBold;
        var role = BattleHud.Text("", 12, BattleHud.OnLakeMuted);
        name.TextAlignment = role.TextAlignment = right ? TextAlignment.Right : TextAlignment.Left;
        labels.Children.Add(name);
        labels.Children.Add(role);
        face.Children.Add(labels);
        button.Content = face;
        Sides[index] = button;
        portraits[index] = portrait;
        names[index] = name;
        roles[index] = role;
        SetColumn(button, right ? 2 : 0);
        Children.Add(button);
    }

    // attackRight identifies the right-hand fighter as the attacker.
    internal void Render(BattleFighter left, BattleFighter right, bool attackRight)
    {
        ShowSide(0, left, !attackRight);
        ShowSide(1, right, attackRight);
        arrow.Text = attackRight ? "←" : "→";
        arrow.Visibility = left == null || right == null ? Visibility.Hidden : Visibility.Visible;
    }

    void ShowSide(int index, BattleFighter fighter, bool attacking)
    {
        int id = fighter == null ? 0 : fighter.Pet.Id;
        if (id != petIds[index])
        {
            petIds[index] = id;
            portraits[index].Tag = id == 0 || art == null ? null : art.PetPortrait(originals, id);
        }
        portraits[index].Visibility = fighter == null ? Visibility.Collapsed : Visibility.Visible;
        names[index].Text = fighter == null ? "" : fighter.Pet.Name;
        string side = index == 0 ? "我方" : "对方";
        roles[index].Text = fighter == null ? "" : side + (attacking ? "出招" : "受击");
        roles[index].Foreground = attacking ? BattleHud.Ice : BattleHud.OnLakeMuted;
        roles[index].FontWeight = attacking ? FontWeights.SemiBold : FontWeights.Normal;
        var button = Sides[index];
        button.IsEnabled = fighter != null;
        string tip = attacking ? "当前由" + side + "出招" : "切换为" + side + "出招";
        button.ToolTip = tip;
        AutomationProperties.SetName(button, roles[index].Text + "，" + names[index].Text);
        AutomationProperties.SetHelpText(button, tip);
    }
}
