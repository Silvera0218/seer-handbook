using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

internal static class BattleHud
{
    static readonly ResourceDictionary theme = ReadTheme();
    internal static readonly Brush Canvas = Brush("HudCanvas"), Panel = Brush("HudPanel"),
        Surface = Brush("HudSurface"), Line = Brush("HudLine"), Ink = Brush("HudInk"),
        Muted = Brush("HudMuted"), Accent = Brush("HudAccent"), Warm = Brush("HudWarm"),
        Selected = Brush("HudSelected"), Lake=Brush("Lake"), Indigo=Brush("DeepIndigo"), Ocean=Brush("LakeToIndigo"),
        OnLake=Brush("OnLake"), OnLakeMuted=Brush("OnLakeMuted"), Ice=Brush("OnLakeCool"), Sand=Brush("OnLakeWarm"), LakeRule=Brush("LakeRule");

    static ResourceDictionary ReadTheme()
    {
        using(var stream = typeof(BattleHud).Assembly.GetManifestResourceStream("BattleHud.xaml"))
            return (ResourceDictionary)XamlReader.Load(stream);
    }
    static Brush Brush(string key) { return (Brush)theme[key]; }
    internal static object Resource(string key) {return theme[key];}
    internal static bool IsActive(FrameworkElement element)
    {
        return element != null && element.TryFindResource("HudCanvas") != null;
    }
    internal static void Apply(Window window)
    {
        if(!window.Resources.MergedDictionaries.Contains(theme)) window.Resources.MergedDictionaries.Add(theme);
        window.Language=XmlLanguage.GetLanguage("zh-CN");
        window.Background=Canvas;
        window.Foreground=Ink;
    }
    internal static TextBlock Text(string value,double size,Brush color)
    {
        return BattleUI.Text(value,size,color);
    }
    internal static Button Button(string value,Action click,bool primary)
    {
        var b=new Button {Content=value,Style=(Style)theme[primary?"HudPrimary":"HudButton"]};
        if(click!=null)b.Click+=(s,e)=>click();
        return b;
    }
    internal static FrameworkElement Field(string label,FrameworkElement control)
    {
        var p=new StackPanel();
        var name=Text(label,12,Muted);
        name.Margin=new Thickness(0,0,0,4);
        p.Children.Add(name);p.Children.Add(control);
        if(string.IsNullOrEmpty(AutomationProperties.GetName(control))) AutomationProperties.SetName(control,label);
        return p;
    }
    internal static void StyleTabs(TabControl tabs)
    {
        tabs.Template=(ControlTemplate)theme["HudTabs"];
        tabs.ItemContainerStyle=(Style)theme["HudTabItem"];
        tabs.BorderThickness=new Thickness(0);
        tabs.Background=Brushes.Transparent;
        tabs.Foreground=Ink;
    }
}
