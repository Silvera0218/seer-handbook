using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

public sealed partial class BattleWindow : Window
{
    static void Metric(StackPanel container,string name,string value)
    {
        var row=BattleUI.Columns(-1,-1.25);
        row.Margin=new Thickness(0,4,0,4);
        BattleUI.Place(row,BattleHud.Text(name,13,BattleHud.Muted),0);
        var number=BattleHud.Text(value,14,BattleHud.Ink);
        number.FontWeight=FontWeights.SemiBold;
        number.HorizontalAlignment=HorizontalAlignment.Right;
        BattleUI.Place(row,number,1);
        container.Children.Add(row);
    }

    void DrawDamage(StackPanel pane,BattleFighter from,BattleFighter to,BattleChoice choice)
    {
        var breakdown=pane==leftResult?leftDetails:rightDetails;
        bool expanded=breakdown.Children.OfType<Expander>().Any(x=>x.IsExpanded);
        pane.Children.Clear();breakdown.Children.Clear();
        if(choice==null){pane.Children.Add(BattleHud.Text("请选择出战技能",15,BattleHud.OnLake));return;}
        var skill=catalog.Moves[choice.Id];
        int[] hits=BattleEngine.HitRange(skill);
        double hitRate=BattleEngine.Accuracy(from,to,skill)/100.0;
        double critRate=skill.IsAttack?BattleEngine.CriticalChance(from,to,skill)/100.0:0;
        int low=BattleEngine.Damage(catalog,from,to,skill,217,false,hits[0]),high=BattleEngine.Damage(catalog,from,to,skill,255,false,hits[1]);
        int lowCrit=BattleEngine.Damage(catalog,from,to,skill,217,true,hits[0]),highCrit=BattleEngine.Damage(catalog,from,to,skill,255,true,hits[1]);
        var direction=BattleHud.Text(from.Pet.Name+" → "+to.Pet.Name,13,BattleHud.OnLakeMuted);
        direction.TextAlignment=TextAlignment.Center;
        direction.Name="DamageDirection";direction.Margin=new Thickness(0,1,0,3);
        direction.Visibility=damageColumns.ActualWidth>=690?Visibility.Visible:Visibility.Collapsed;pane.Children.Add(direction);
        BattleDamageReadout.Add(pane,skill.Name,skill.IsAttack,critRate==1,critRate==1?lowCrit:low,critRate==1?highCrit:high,to.Hp,to.Gear.Shield);
        var details=new StackPanel();
        var modifiers=skill.IsAttack?BattleForecast.Modifiers(catalog,from,to,details):null;
        if(modifiers!=null)breakdown.Children.Add(modifiers);
        Metric(details,"致命红伤",critRate>0 ? lowCrit+" – "+highCrit : "—");
        Metric(details,"目标体力",to.Hp.ToString());
        if(to.Gear.Shield>0)Metric(details,"目标护盾",to.Gear.Shield.ToString());
        Metric(details,"命中 / 致命",(skill.MustHit&&hitRate==1?"必中":hitRate.ToString("0.##%"))+" / "+critRate.ToString("0.##%"));
        if(skill.IsAttack)
        {
            Metric(details,"属性克制","×"+catalog.Factor(skill.Type,to.Pet.Type).ToString("0.####"));
            Metric(details,"本系加成","×"+catalog.SameType(from.Pet.Type,skill.Type).ToString("0.##"));
            Metric(details,"威力 / 先制",skill.Power+" / "+skill.Priority.ToString("+0;-0;0"));
            double mean=0, knockout=0;
            for (int r=217; r<=255; r++)
                for (int n=hits[0]; n<=hits[1]; n++)
                {
                    int regular=BattleEngine.Damage(catalog,from,to,skill,r,false,n);
                    int critical=BattleEngine.Damage(catalog,from,to,skill,r,true,n);
                    mean+=regular*(1-critRate)+critical*critRate;
                    if(regular>=to.Hp+to.Gear.Shield) knockout+=1-critRate;
                    if(critical>=to.Hp+to.Gear.Shield) knockout+=critRate;
                }
            double scale = hitRate/(39*(hits[1]-hits[0]+1));
            Metric(details,"平均红伤",(mean*scale).ToString("0.0"));
            Metric(details,to.Hp==to.Stats[5]?"满血红伤击倒率":"当前体力红伤击倒率",(knockout*scale).ToString("0.##%"));
        }
        breakdown.Children.Add(new Expander {Header="伤害明细",Content=details,IsExpanded=expanded,Margin=new Thickness(0,6,0,3)});
        string unknown=BattleEngine.UnknownEffects(skill);
        if(unknown.Length>0)
        {
            var note=BattleHud.Text("部分技能效果未计入",12,BattleHud.Muted);
            note.ToolTip="效果编号 "+unknown;
            note.Margin=new Thickness(0,8,0,0);
            breakdown.Children.Add(note);
        }
    }

    void ShowRules()
    {
        var model=new Window {Title="计算规则",Owner=this, Width=Math.Min(490,ActualWidth),
            Height=Math.Min(480,ActualHeight),WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=BattleHud.Canvas,FontFamily=FontFamily };
        BattleHud.Apply(model);
        var details=new StackPanel { Margin=new Thickness(18) };
        string[][] sections = {
            new[]{"面板与配招","等级 1–100，个体 0–31。每项学习力最多 255 点，六项共 510 点。四个普通技能槽与第五技能槽分开。刻印按满级六维结算。装备页逐件显示套装、目镜和称号的效果。"},
            new[]{"对战场景","玩家对战可配置双方的套装、目镜和称号。普通野怪与 BOSS 模式只结算我方这三栏。对手使用所选精灵的面板、刻印与技能，关卡专属血量、抗性和脚本尚未收录。"},
            new[]{"伤害试算","双方默认满体力、无强化，可各自设定回合开始体力。影翼裁决可按实际状态或选择护罩对应的增伤档位。物攻对应防御，特攻对应特防。本系修正通常为 1.5，克制按技能与目标的属性查表。普通红伤列出命中后的范围，均值和红伤击倒率计入未命中与致命概率。"},
            new[]{"红伤取整","按火火手册的顺序，先将基础伤害乘以本系、致命和属性克制后向下取整。再依次乘攻击特性、加算增伤、独立倍率、防御特性，每步向下取整。算入防守方红伤减免后向上取整，最后乘以 217–255 之间的浮动数除以 255，再向下取整。未收录的特性用默认倍率试算。"},
            new[]{"回合模拟","先制优先，再比速度。同先制同速按所选先手方。每次使用扣 1 PP，PP 耗尽时，循环策略跳过空槽。浮动等概率取 217–255。相同配置和种子可以重放。"},
            new[]{"已结算的效果","支持基础红伤、暴击破防、基础能力升降、消强解弱、部分吸血回复、反伤、固定附伤、留一血和指定连击。两击到多击的次数在配置区间内等概率抽取。"},
            new[]{"模型边界","装备页标注尚未计入的效果。魂印、控场、抗性、换宠和其余未收录的技能特效不参与结算。试算显示红伤，固定附伤与回复见回合记录。达到 100 回合或双方可用 PP 耗尽时停止。"}
        };
        foreach(var item in sections)
        {
            var head=BattleHud.Text(item[0],16,BattleHud.Ink);
            head.FontWeight=FontWeights.SemiBold;
            head.Margin=new Thickness(0,0,0,3);
            details.Children.Add(head);
            var text=BattleHud.Text(item[1],13,BattleHud.Ink);
            text.LineHeight=21;
            text.Margin=new Thickness(0,0,0,12);
            details.Children.Add(text);
        }
        var layout=new DockPanel();
        var done=BattleHud.Button("返回对战",()=>model.Close(),false);done.IsCancel=true;
        done.HorizontalAlignment=HorizontalAlignment.Right;done.Margin=new Thickness(12,3,12,8);
        DockPanel.SetDock(done,Dock.Bottom);layout.Children.Add(done);
        layout.Children.Add(new ScrollViewer {Content=details,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        model.Content=layout;
        model.ShowDialog();
    }
}
