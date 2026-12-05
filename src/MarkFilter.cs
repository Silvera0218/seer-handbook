using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

public sealed class MarkFilterState
{
    public int Corners { get; set; }
    public int Owner { get; set; }
    public int Sort { get; set; }
    internal static readonly string[] Owners={"全部刻印","专属刻印","非专属刻印"};
    internal static readonly string[] Sorts={"默认","攻击","特攻","双防","速度","体力"};

    public MarkFilterState Copy() { return new MarkFilterState{ Corners=Corners,Owner=Owner,Sort=Sort }; }

    public bool Matches(int horns,bool exclusive)
    {
        return (Corners==0 || horns==Corners) &&
            (Owner==0 || Owner==1 && exclusive || Owner==2 && !exclusive);
    }

    public int Score(int[] six)
    {
        if (six==null || six.Length!=6) return 0;
        switch (Sort)
        {
            case 1: return six[0];
            case 2: return six[2];
            case 3: return six[1]+six[3]; // MarkStorageView sorts by DEF + SpD, with unlocked extras.
            case 4: return six[4];
            case 5: return six[5];
            default: return 0;
        }
    }
}

public sealed class MarkFilterWindow : Window
{
    readonly BattleSetupSkin skin;
    readonly MarkFilterState draft;
    readonly Button[] owners=new Button[3], sorts=new Button[6];

    public static MarkFilterState Pick(Window owner,MarkFilterState value)
    {
        var dialog=new MarkFilterWindow(owner,value);
        return dialog.ShowDialog()==true?dialog.draft:null;
    }

    MarkFilterWindow(Window owner,MarkFilterState value)
    {
        Owner=owner;
        skin=BattleSetupSkin.From(owner);
        skin.Apply(this);
        draft=(value??new MarkFilterState()).Copy();
        Title="刻印筛选";
        FontFamily=new FontFamily("Microsoft YaHei UI");
        Background=skin.Canvas;
        Width=Math.Min(425,SystemParameters.WorkArea.Width);
        SizeToContent=SizeToContent.Height;
        skin.FitOwner(this);
        ResizeMode=ResizeMode.NoResize;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new StackPanel { Margin=new Thickness(17) };
        var group=new StackPanel();
        AddGroup(group,"刻印类型",owners,MarkFilterState.Owners,selected=>draft.Owner=selected);
        AddGroup(group,"刻印属性",sorts,MarkFilterState.Sorts,selected=>draft.Sort=selected);
        root.Children.Add(skin.Card(group));
        var footer=new DockPanel { Margin=new Thickness(0,12,0,0) };
        var reset=skin.Button("默认",()=>{draft.Owner=draft.Sort=0; Paint();},false);
        DockPanel.SetDock(reset,Dock.Left);
        footer.Children.Add(reset);
        var actions=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right };
        var cancel=skin.Button("取消",Close,false);
        cancel.Margin=new Thickness(0,0,6,0);
        actions.Children.Add(cancel);
        var confirm=skin.Button("确定",()=>DialogResult=true,true);
        confirm.IsDefault=true;
        actions.Children.Add(confirm);
        footer.Children.Add(actions);
        root.Children.Add(footer);
        Content=root;
        PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){Close();e.Handled=true;}};
        Paint();
    }

    void AddGroup(Panel parent,string heading,Button[] controls,string[] labels,Action<int> set)
    {
        var title=skin.Text(heading,14,skin.Ink);
        title.FontWeight=FontWeights.SemiBold;
        title.Margin=new Thickness(2,3,0,4);
        parent.Children.Add(title);
        var grid=new UniformGrid {Columns=3,Margin=new Thickness(0,0,0,7)};
        for(int i=0;i<labels.Length;i++)
        {
            int choice=i;
            var button=skin.Button(labels[i],()=>{set(choice);Paint();},false);
            button.Margin=new Thickness(2);
            AutomationProperties.SetName(button,heading+" "+labels[i]);
            if(heading=="刻印属性" && i==3)button.ToolTip="按防御与特防加成之和排序";
            controls[i]=button;
            grid.Children.Add(button);
        }
        parent.Children.Add(grid);
    }

    void Paint()
    {
        foreach(var controls in new[]{owners,sorts})
        {
            int index=controls==owners?draft.Owner:draft.Sort;
            for(int i=0;i<controls.Length;i++) skin.Select(controls[i],i==index);
        }
    }

    internal static void Select(Button button,bool selected)
    {
        button.Background=selected?BattleUI.Selected:Brushes.White;
        button.Foreground=selected?BattleUI.Accent:BattleUI.Ink;
        button.BorderBrush=selected?BattleUI.Accent:BattleUI.Line;
        button.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
    }
}
