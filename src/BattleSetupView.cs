using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

// The handbook and the battle scene share the same loadout editor and pickers.
// Resolve their presentation at the entry point so each keeps its own window theme.
internal sealed class BattleSetupSkin
{
    internal readonly bool Hud;
    internal BattleSetupSkin(bool hud) { Hud=hud; }

    internal static BattleSetupSkin From(Window owner)
    { return new BattleSetupSkin(owner!=null && BattleHud.IsActive(owner)); }

    internal Brush Ink { get {return Hud?BattleHud.Ink:BattleUI.Ink;} }
    internal Brush Muted { get {return Hud?BattleHud.Muted:BattleUI.Muted;} }
    internal Brush Accent { get {return Hud?BattleHud.Accent:BattleUI.Accent;} }
    internal Brush Line { get {return Hud?BattleHud.Line:BattleUI.Line;} }
    internal Brush Selected { get {return Hud?BattleHud.Selected:BattleUI.Selected;} }
    internal Brush Surface { get {return Hud?BattleHud.Surface:Brushes.White;} }
    internal Brush Canvas { get {return Hud?BattleHud.Canvas:BattleUI.Paper;} }

    internal void Apply(Window window)
    {
        if(Hud)BattleHud.Apply(window);
        else HandbookTheme.Apply(window);
    }

    internal void FitOwner(Window window)
    {
        var owner=window.Owner;
        if(!UseCompactActions(owner) || owner==null || owner.ActualWidth<=0 || owner.ActualHeight<=0)return;
        double width=Math.Min(owner.ActualWidth,SystemParameters.WorkArea.Width);
        double height=Math.Min(owner.ActualHeight,SystemParameters.WorkArea.Height);
        window.MinWidth=Math.Min(window.MinWidth,width);window.MinHeight=Math.Min(window.MinHeight,height);
        if(!double.IsNaN(window.Width))window.Width=Math.Min(window.Width,width);
        if(!double.IsNaN(window.Height))window.Height=Math.Min(window.Height,height);
    }

    internal bool UseCompactActions(Window owner)
    { return Hud || (owner!=null && owner.ActualWidth>0 && owner.ActualWidth<620) || SystemParameters.WorkArea.Width<620; }

    internal TextBlock Text(string value,double size,Brush brush)
    { return Hud?BattleHud.Text(value,size,brush):BattleUI.Text(value,size,brush); }

    internal Button Button(string value,Action click,bool primary)
    {
        if(!Hud)return BattleUI.Button(value,click,primary);
        var button=BattleHud.Button(value,click,primary);
        button.MinHeight=36;
        return button;
    }

    internal FrameworkElement Field(string value,FrameworkElement control)
    {
        if(!Hud)return BattleUI.Field(value,control);
        var field=BattleHud.Field(value,control);
        field.Margin=new Thickness(0,0,4,0);
        return field;
    }

    internal TextBox Box(string name)
    {
        var box=BattleUI.NumberBox(name);
        if(Hud) {
            box.Foreground=Ink;box.Background=Surface;box.BorderBrush=Line;
            box.CaretBrush=Accent;box.SelectionBrush=Selected;
            box.MinHeight=36;box.Height=double.NaN;
        }
        return box;
    }

    internal Border Card(UIElement content)
    {
        if(!Hud)return BattleUI.Card(content);
        return new Border {Child=content,Background=Brushes.Transparent,BorderBrush=Line,
            BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(3,11,3,6)};
    }

    internal void Select(Button button,bool selected)
    {
        if(!Hud) {MarkFilterWindow.Select(button,selected);return;}
        button.Background=Brushes.Transparent;
        button.Foreground=selected?Accent:Ink;
        button.BorderBrush=selected?Accent:Line;
        button.BorderThickness=new Thickness(0,0,0,selected?2:1);
        button.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
    }

    internal bool ConfirmSwap(Window owner,string next,string previous)
    {
        string message="装备「"+next+"」会卸下「"+previous+"」。";
        if(!Hud)return MessageBox.Show(owner,message,"装备部位冲突",MessageBoxButton.OKCancel,
            MessageBoxImage.Question)==MessageBoxResult.OK;
        var window=new Window {Owner=owner,Title="装备部位冲突",Width=352,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
        Apply(window);FitOwner(window);
        var panel=new StackPanel {Margin=new Thickness(16)};
        panel.Children.Add(Text(message,15,Ink));
        var actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            Margin=new Thickness(0,14,0,0)};
        var cancel=Button("取消",()=>window.DialogResult=false,false);cancel.IsCancel=true;
        var accept=Button("更换装备",()=>window.DialogResult=true,true);accept.IsDefault=true;accept.Margin=new Thickness(6,0,0,0);
        actions.Children.Add(cancel);actions.Children.Add(accept);panel.Children.Add(actions);
        window.Content=panel;
        return window.ShowDialog()==true;
    }
}

// Both editors stay attached to the window. Changing side retains unfinished
// inputs, the selected page and each side's in-memory builds for other pets.
internal sealed class BattleSetupView : DockPanel
{
    readonly BattleEditor[] editors;
    readonly Button[] sides=new Button[2];
    readonly Button[] petActions=new Button[2];
    readonly ScrollViewer[] scrolls=new ScrollViewer[2];
    internal bool OpponentSelected {get; private set;}
    internal event Action SelectionChanged;

    internal BattleSetupView(BattleEditor left,BattleEditor right)
    {
        editors=new[]{left,right};
        LastChildFill=true;
        var rail=new DockPanel {Margin=new Thickness(0,0,0,8)};
        var picker=new Grid {HorizontalAlignment=HorizontalAlignment.Right};
        DockPanel.SetDock(picker,Dock.Right);rail.Children.Add(picker);
        var switcher=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Left};
        for(int i=0;i<editors.Length;i++) {
            bool opponent=i==1;
            string side=opponent?"对方":"我方";
            var button=BattleHud.Button(side,()=>SelectSide(opponent),false);
            button.MinWidth=61;button.MinHeight=38;button.Padding=new Thickness(8,3,8,4);
            button.Margin=new Thickness(0,0,8,0);button.ToolTip="编辑"+side+"配装";
            sides[i]=button;switcher.Children.Add(button);
            petActions[i]=editors[i].TakePetButton();picker.Children.Add(petActions[i]);
            editors[i].BuildChanged+=(s,e)=>Refresh();
        }
        rail.Children.Add(switcher);DockPanel.SetDock(rail,Dock.Top);Children.Add(rail);
        var body=new Grid();
        for(int i=0;i<editors.Length;i++){
            scrolls[i]=new ScrollViewer {Content=editors[i],VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
            ScrollViewer.SetPanningMode(scrolls[i],PanningMode.VerticalOnly);
            body.Children.Add(scrolls[i]);
        }
        Children.Add(body);
        SelectSide(false);
    }

    internal void SelectSide(bool opponent)
    {
        bool changed=opponent!=OpponentSelected;
        OpponentSelected=opponent;
        scrolls[0].Visibility=opponent?Visibility.Collapsed:Visibility.Visible;
        scrolls[1].Visibility=opponent?Visibility.Visible:Visibility.Collapsed;
        Refresh();
        if(changed && SelectionChanged!=null)SelectionChanged();
    }

    internal void PickPet(bool opponent)
    {
        SelectSide(opponent);
        editors[opponent?1:0].ChangePet();
    }

    void Refresh()
    {
        for(int i=0;i<editors.Length;i++) {
            bool selected=(i==1)==OpponentSelected;
            string name=editors[i].PetName;
            var accent=i==0?BattleHud.Accent:BattleHud.Warm;
            sides[i].Background=Brushes.Transparent;
            sides[i].BorderThickness=new Thickness(0,0,0,2);
            sides[i].BorderBrush=selected?accent:Brushes.Transparent;
            sides[i].Foreground=selected?accent:BattleHud.Muted;
            sides[i].FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
            petActions[i].Visibility=selected?Visibility.Visible:Visibility.Collapsed;
            AutomationProperties.SetName(sides[i],(i==0?"我方":"对方")+"配装 "+name+(selected?"，当前编辑":""));
        }
    }
}
