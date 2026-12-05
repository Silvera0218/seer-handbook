using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

public sealed partial class BattleWindow
{
    void ShowSettings()
    {
        int oldPolicy=policy.SelectedIndex,oldRoom=room.SelectedIndex;string oldSeed=seed.Text;
        var dialog=new Window {Title="推演设置",Owner=this,Width=Math.Min(380,ActualWidth),SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,FontFamily=FontFamily,ShowInTaskbar=false};
        BattleHud.Apply(dialog);
        var body=new StackPanel {Margin=new Thickness(17)};
        var heading=BattleHud.Text("对战设置",19,BattleHud.Ink);heading.FontWeight=FontWeights.SemiBold;
        body.Children.Add(heading);
        var inputs=new[]{BattleHud.Field("对方与自动推演的出招策略",policy),BattleHud.Field("同先制同速时",room),BattleHud.Field("复盘随机种子",seed)};
        foreach(var field in inputs){field.Margin=new Thickness(0,10,0,3);body.Children.Add(field);}
        var error=BattleHud.Text("",13,BattleHud.Warm);body.Children.Add(error);
        var actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};
        var cancel=BattleHud.Button("取消",()=>dialog.DialogResult=false,false);cancel.IsCancel=true;actions.Children.Add(cancel);
        var apply=BattleHud.Button("应用",()=>{
            int n;if(!int.TryParse(seed.Text,out n)){error.Text="随机种子须为整数。";seed.Focus();return;}
            dialog.DialogResult=true;
        },true);apply.Margin=new Thickness(6,0,0,0);apply.IsDefault=true;actions.Children.Add(apply);
        body.Children.Add(actions);dialog.Content=body;
        Action label=()=>{
            bool restarts=play.Session!=null && play.Session.Current.Round>0 &&
                (policy.SelectedIndex!=oldPolicy || room.SelectedIndex!=oldRoom || seed.Text!=oldSeed);
            apply.Content=restarts?"应用并重新开局":"应用";
        };
        SelectionChangedEventHandler selectChanged=(s,e)=>label();
        TextChangedEventHandler valueChanged=(s,e)=>label();
        policy.SelectionChanged+=selectChanged;room.SelectionChanged+=selectChanged;seed.TextChanged+=valueChanged;
        bool changed=false;
        editingSettings=true;
        try {
            bool accepted=dialog.ShowDialog()==true;
            if(!accepted){policy.SelectedIndex=oldPolicy;room.SelectedIndex=oldRoom;seed.Text=oldSeed;}
            else changed=oldPolicy!=policy.SelectedIndex || oldRoom!=room.SelectedIndex || oldSeed!=seed.Text;
        } finally{
            policy.SelectionChanged-=selectChanged;room.SelectionChanged-=selectChanged;seed.TextChanged-=valueChanged;
            foreach(var field in inputs)((Panel)field).Children.Clear();
            editingSettings=false;
        }
        Refresh();
        if(changed && ally!=null && enemy!=null)
            play.Configure(ally.Build,enemy.Build,leftSkill.Slot,rightSkill.Slot,Policy,int.Parse(seed.Text),room.SelectedIndex==0,Mode);
    }
}
