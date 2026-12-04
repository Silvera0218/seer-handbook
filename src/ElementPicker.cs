using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

public sealed class PetElement {
    public int Id {get;set;}
    public string Name {get;set;}
    public int[] Parts {get;set;}
    public string Caption {get{return Name.Replace(" ","·");}}
}

internal sealed class ElementPicker : Window {
    readonly Dictionary<int,List<Border>> circles=new Dictionary<int,List<Border>>();
    readonly TabControl tabs=new TabControl();
    readonly ArtImages art;
    int pending;
    internal int Selected {get;private set;}

    internal ElementPicker(Window owner,IEnumerable<PetElement> elements,ArtImages art,int selected) {
        this.art=art;pending=Selected=selected;
        Owner=owner;Title="属性筛选";FontFamily=owner.FontFamily;UseLayoutRounding=true;
        Width=Math.Min(560,SystemParameters.WorkArea.Width);Height=Math.Min(490,SystemParameters.WorkArea.Height);
        MinWidth=Math.Min(360,Width);MinHeight=Math.Min(320,Height);
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Background=Handbook.Canvas;Resources.MergedDictionaries.Add(owner.Resources);
        var root=new DockPanel{Margin=new Thickness(16)};
        var footer=new UniformGrid{Columns=2,Margin=new Thickness(0,12,0,0)};
        var reset=BattleUI.Button("重置",()=>{Select(0);tabs.SelectedIndex=0;},false);
        var accept=BattleUI.Button("确认",()=>{Selected=pending;DialogResult=true;},true);
        reset.Margin=new Thickness(0,0,5,0);accept.Margin=new Thickness(5,0,0,0);accept.IsDefault=true;
        footer.Children.Add(reset);footer.Children.Add(accept);DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        var items=elements.OrderBy(e=>e.Id).ToList();
        BattleUI.StyleTabs(tabs,false);
        var all=new PetElement{Id=0,Name="所有",Parts=new int[0]};
        for(int n=1;n<=2;n++) {
            var grid=new UniformGrid{Columns=6,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(4,8,4,4)};
            foreach(var element in new[]{all}.Concat(items.Where(e=>e.Parts.Length==n)))
                grid.Children.Add(Tile(element));
            var scroll=new ScrollViewer{Content=grid,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            scroll.SizeChanged+=(s,e)=>grid.Columns=scroll.ActualWidth<420?4:6;
            tabs.Items.Add(new TabItem{Header=n==1?"单属性":"双属性",Content=scroll});
        }
        tabs.SelectedIndex=items.Any(e=>e.Id==selected && e.Parts.Length==2)?1:0;
        Select(selected);
        root.Children.Add(tabs);Content=root;
        PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){DialogResult=false;e.Handled=true;}};
    }
    Button Tile(PetElement element) {
        var button=BattleUI.Button("",()=>Select(element.Id),false);
        button.Background=Brushes.Transparent;button.BorderThickness=new Thickness(0);button.Padding=new Thickness(1,4,1,3);
        AutomationProperties.SetName(button,element.Caption);button.ToolTip=element.Caption;
        var stack=new StackPanel();
        var circle=new Border{Width=47,Height=47,CornerRadius=new CornerRadius(24),BorderThickness=new Thickness(1.5),
            HorizontalAlignment=HorizontalAlignment.Center,Child=new Image{Source=art.TypeIcon(element.Id),Width=30,Height=30,Stretch=Stretch.Uniform}};
        List<Border> list;
        if(!circles.TryGetValue(element.Id,out list)) circles[element.Id]=list=new List<Border>();
        list.Add(circle);stack.Children.Add(circle);
        stack.Children.Add(new TextBlock{Text=element.Caption,FontSize=12,Margin=new Thickness(0,3,0,0),
            Foreground=Handbook.TextColor,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
        button.Content=stack;return button;
    }
    void Select(int id) {
        pending=id;
        foreach(var pair in circles)
            foreach(var circle in pair.Value) {
                bool active=pair.Key==id;
                circle.BorderBrush=active?Handbook.Accent:Handbook.Divider;
                circle.Background=active?BattleUI.Selected:Brushes.White;
            }
    }
}
