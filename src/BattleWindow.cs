using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

public sealed class BattleWindow : Window
{
    static BattleWindow current;
    static BattleBuild lastLeft, lastRight;
    static int lastSeed = 1;
    readonly BattleCatalog catalog;
    readonly BattleEditor left, right;
    readonly TabControl pages = new TabControl { Background=BattleUI.Paper, BorderBrush=BattleUI.Line };
    readonly ComboBox leftSkill = new ComboBox(), rightSkill = new ComboBox();
    readonly ComboBox policy = new ComboBox(), room = new ComboBox();
    readonly TextBox seed = BattleUI.NumberBox("随机种子");
    readonly StackPanel leftResult = new StackPanel(), rightResult = new StackPanel(), log = new StackPanel();
    readonly TextBlock outcome = BattleUI.Text("", 19, BattleUI.Green);
    readonly TextBlock problem = BattleUI.Text("", 13, Brushes.Firebrick);
    bool updating;

    public static void Open(Window owner, BattleCatalog catalog, BattleBuild ally)
    {
        if (current == null) current = new BattleWindow(owner, catalog, ally);
        else if (ally != null) { current.left.Apply(ally); current.pages.SelectedIndex=0; }
        if (current.WindowState == WindowState.Minimized) current.WindowState=WindowState.Normal;
        current.Show();
        current.Activate();
    }

    BattleWindow(Window owner, BattleCatalog catalog, BattleBuild ally)
    {
        this.catalog = catalog;
        Owner = owner;
        Title = "对战模拟 · 赛尔号手册";
        Width = Math.Min(980, SystemParameters.WorkArea.Width);
        Height = Math.Min(785, SystemParameters.WorkArea.Height);
        MinWidth = Math.Min(700, SystemParameters.WorkArea.Width);
        MinHeight = Math.Min(500, SystemParameters.WorkArea.Height);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background=BattleUI.Paper;
        Foreground=BattleUI.Ink;
        FontFamily=new FontFamily("Microsoft YaHei UI");
        UseLayoutRounding=true;
        var root = new DockPanel { Margin=new Thickness(18,14,18,14) };
        Content = root;
        var header = new DockPanel { Margin=new Thickness(0,0,0,12) };
        var rules = BattleUI.Button("计算规则", ShowRules, false);
        DockPanel.SetDock(rules,Dock.Right);
        header.Children.Add(rules);
        var heading=BattleUI.Text("对战模拟",25,BattleUI.Green);
        heading.FontWeight=FontWeights.Bold;
        header.Children.Add(heading);
        DockPanel.SetDock(header,Dock.Top);
        root.Children.Add(header);
        var footer = new DockPanel { Margin=new Thickness(0,10,0,0) };
        var actions = new WrapPanel();
        var calculate=BattleUI.Button("计算伤害",()=> { pages.SelectedIndex=1; Refresh(); },false);
        calculate.Margin=new Thickness(0,0,8,0);
        actions.Children.Add(calculate);
        actions.Children.Add(BattleUI.Button("模拟一场",Run,true));
        DockPanel.SetDock(actions,Dock.Right);
        footer.Children.Add(actions);
        footer.Children.Add(problem);
        DockPanel.SetDock(footer,Dock.Bottom);
        root.Children.Add(footer);

        var leftBuild = ally ?? lastLeft ?? catalog.Default(1);
        var rightBuild = lastRight ?? catalog.Default(7);
        left=new BattleEditor(catalog,leftBuild.PetId,true);
        right=new BattleEditor(catalog,rightBuild.PetId,true);
        left.Apply(leftBuild);
        right.Apply(rightBuild);
        AddPage("对阵配置", Pair(Side("我方",left),Side("对方",right)));
        AddPage("伤害试算", Pair(DamageSide("我方出招",leftSkill,leftResult),DamageSide("对方出招",rightSkill,rightResult)));
        AddPage("回合记录", SimulationPage());
        root.Children.Add(pages);
        pages.SelectionChanged += (s,e) => {
            if (e.OriginalSource == pages && pages.SelectedIndex == 1) Refresh();
        };
        left.BuildChanged += (s,e)=>Invalidate();
        right.BuildChanged += (s,e)=>Invalidate();
        leftSkill.SelectionChanged += (s,e)=>Invalidate();
        rightSkill.SelectionChanged += (s,e)=>Invalidate();
        policy.SelectionChanged += (s,e)=>Invalidate();
        room.SelectionChanged += (s,e)=>Invalidate();
        seed.TextChanged += (s,e)=>Invalidate();
        Closed += (s,e)=> {
            try {lastLeft=left.Export();} catch(FormatException) {}
            try {lastRight=right.Export();} catch(FormatException) {}
            int value;
            if(int.TryParse(seed.Text,out value)) lastSeed=value;
            current=null;
        };
        Refresh();
    }

    static Border Side(string name, UIElement child)
    {
        var panel=new StackPanel();
        var title=BattleUI.Text(name,16,BattleUI.Green);
        title.FontWeight=FontWeights.SemiBold;
        title.Margin=new Thickness(0,0,0,9);
        panel.Children.Add(title);
        panel.Children.Add(child);
        var card=BattleUI.Card(panel);
        card.VerticalAlignment=VerticalAlignment.Top;
        return card;
    }

    static Grid Pair(UIElement a,UIElement b)
    {
        var grid=BattleUI.Columns(-1,10,-1);
        BattleUI.Place(grid,a,0);
        BattleUI.Place(grid,b,2);
        return grid;
    }

    static Border DamageSide(string name,ComboBox pick,StackPanel result)
    {
        var pane=new StackPanel();
        pick.MinHeight=33;
        pick.VerticalContentAlignment=VerticalAlignment.Center;
        pick.DisplayMemberPath="Label";
        AutomationProperties.SetName(pick,name+"技能");
        pane.Children.Add(pick);
        result.Margin=new Thickness(0,12,0,0);
        pane.Children.Add(result);
        return Side(name,pane);
    }

    UIElement SimulationPage()
    {
        var panel=new StackPanel();
        var controls=BattleUI.Columns(-2,-1.4,-1);
        policy.ItemsSource=new[]{"重复试算技能","按配招顺序循环"};
        policy.SelectedIndex=0;
        room.ItemsSource=new[]{"我方先手","对方先手"};
        room.SelectedIndex=1;
        seed.Text=lastSeed.ToString();
        foreach (var c in new[]{policy,room}) { c.MinHeight=29; c.VerticalContentAlignment=VerticalAlignment.Center; }
        BattleUI.Place(controls,BattleUI.Field("出招策略",policy),0);
        BattleUI.Place(controls,BattleUI.Field("同先制同速",room),1);
        BattleUI.Place(controls,BattleUI.Field("随机种子",seed),2);
        panel.Children.Add(controls);
        outcome.FontWeight=FontWeights.SemiBold;
        outcome.Margin=new Thickness(0,16,0,4);
        panel.Children.Add(outcome);
        panel.Children.Add(log);
        return panel;
    }

    void AddPage(string title,UIElement content)
    {
        var scroller=new ScrollViewer { VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Padding=new Thickness(10),Content=content,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
        pages.Items.Add(new TabItem {Header=title,Content=scroller,Padding=new Thickness(14,6,14,6)});
    }

    void Invalidate()
    {
        if (updating) return;
        outcome.Text="";
        log.Children.Clear();
        problem.Text="";
        if(pages.SelectedIndex==1) Refresh();
    }

    void FillSkills(ComboBox box, BattleBuild build)
    {
        int? old = box.SelectedItem == null ? (int?)null : ((BattleChoice)box.SelectedItem).Id;
        var choices=build.MoveIds.Where(id=>id!=0).Select(id => new BattleChoice {
            Id=id,Label=catalog.Moves[id].Name
        }).ToList();
        box.ItemsSource=choices;
        var top=choices.FirstOrDefault(x=>x.Id==old) ??
            choices.Where(x=>catalog.Moves[x.Id].Power>0).OrderByDescending(x=>catalog.Moves[x.Id].Power).FirstOrDefault() ??
            choices.FirstOrDefault();
        box.SelectedItem=top;
    }

    void Refresh()
    {
        if(updating) return;
        updating=true;
        try
        {
            var a=left.Export();
            var b=right.Export();
            FillSkills(leftSkill,a);
            FillSkills(rightSkill,b);
            var one=new BattleFighter(catalog,a);
            var two=new BattleFighter(catalog,b);
            DrawDamage(leftResult,one,two,leftSkill.SelectedItem as BattleChoice);
            DrawDamage(rightResult,two,one,rightSkill.SelectedItem as BattleChoice);
            problem.Text="";
        }
        catch(FormatException ex)
        {
            leftResult.Children.Clear();
            rightResult.Children.Clear();
            problem.Text=ex.Message;
        }
        finally { updating=false; }
    }

    static void Metric(StackPanel container,string name,string value)
    {
        var row=BattleUI.Columns(-1,-1.25);
        row.Margin=new Thickness(0,4,0,4);
        BattleUI.Place(row,BattleUI.Text(name,13,BattleUI.Muted),0);
        var number=BattleUI.Text(value,14,BattleUI.Ink);
        number.FontWeight=FontWeights.SemiBold;
        number.HorizontalAlignment=HorizontalAlignment.Right;
        BattleUI.Place(row,number,1);
        container.Children.Add(row);
    }

    void DrawDamage(StackPanel pane,BattleFighter from,BattleFighter to,BattleChoice choice)
    {
        pane.Children.Clear();
        if(choice==null) {pane.Children.Add(BattleUI.Text("请选择出战技能",14,BattleUI.Muted));return;}
        var skill=catalog.Moves[choice.Id];
        pane.Children.Add(BattleUI.Text(from.Pet.Name+"　→　"+to.Pet.Name,14,BattleUI.Muted));
        int[] hits=BattleEngine.HitRange(skill);
        int low=BattleEngine.Damage(catalog,from,to,skill,217,false,hits[0]);
        int high=BattleEngine.Damage(catalog,from,to,skill,255,false,hits[1]);
        var range=BattleUI.Text(low==high ? high.ToString() : low+" – "+high,32,BattleUI.Green);
        range.FontWeight=FontWeights.Bold;
        range.Margin=new Thickness(0,8,0,0);
        pane.Children.Add(range);
        pane.Children.Add(BattleUI.Text("命中时普通红伤",12,BattleUI.Muted));
        double hitRate=BattleEngine.Accuracy(from,skill)/100;
        double critRate=skill.IsAttack ? Math.Min(16,Math.Max(0,skill.Crit))/16.0 : 0;
        int lowCrit=BattleEngine.Damage(catalog,from,to,skill,217,true,hits[0]);
        int highCrit=BattleEngine.Damage(catalog,from,to,skill,255,true,hits[1]);
        Metric(pane,"致命红伤",critRate>0 ? lowCrit+" – "+highCrit : "—");
        Metric(pane,"目标体力",to.Hp.ToString());
        Metric(pane,"命中 / 致命",(skill.MustHit?"必中":hitRate.ToString("0.##%"))+" / "+critRate.ToString("0.##%"));
        if(skill.IsAttack)
        {
            Metric(pane,"属性克制","×"+catalog.Factor(skill.Type,to.Pet.Type).ToString("0.####"));
            Metric(pane,"本系加成","×"+catalog.SameType(from.Pet.Type,skill.Type).ToString("0.##"));
            Metric(pane,"威力 / 先制",skill.Power+" / "+skill.Priority.ToString("+0;-0;0"));
            double mean=0, knockout=0;
            for (int r=217; r<=255; r++)
                for (int n=hits[0]; n<=hits[1]; n++)
                {
                    int regular=BattleEngine.Damage(catalog,from,to,skill,r,false,n);
                    int critical=BattleEngine.Damage(catalog,from,to,skill,r,true,n);
                    mean+=regular*(1-critRate)+critical*critRate;
                    if(regular>=to.Hp) knockout+=1-critRate;
                    if(critical>=to.Hp) knockout+=critRate;
                }
            double scale = hitRate/(39*(hits[1]-hits[0]+1));
            Metric(pane,"平均红伤",(mean*scale).ToString("0.0"));
            Metric(pane,"满血红伤击倒率",(knockout*scale).ToString("0.##%"));
        }
        string unknown=BattleEngine.UnknownEffects(skill);
        if(unknown.Length>0)
        {
            var note=BattleUI.Text("部分技能效果未计入",12,BattleUI.Muted);
            note.ToolTip="效果编号 "+unknown;
            note.Margin=new Thickness(0,8,0,0);
            pane.Children.Add(note);
        }
    }

    int Slot(BattleBuild build,ComboBox box)
    {
        var item=box.SelectedItem as BattleChoice;
        return item==null ? -1 : Array.IndexOf(build.MoveIds,item.Id);
    }

    void Run()
    {
        try
        {
            Refresh();
            var a=left.Export();
            var b=right.Export();
            int number;
            if(!int.TryParse(seed.Text,out number)) throw new FormatException("请输入整数随机种子。");
            var result=BattleEngine.Simulate(catalog,a,b,Slot(a,leftSkill),Slot(b,rightSkill),
                policy.SelectedIndex==1?BattlePolicy.Rotation:BattlePolicy.Selected,number,room.SelectedIndex==0);
            pages.SelectedIndex=2;
            log.Children.Clear();
            outcome.Text=result.Outcome+"　·　第 "+result.Rounds+" 回合";
            foreach(string turn in result.Log)
            {
                var line=BattleUI.Text(turn,13,BattleUI.Ink);
                line.LineHeight=21;
                var card=BattleUI.Card(line);
                card.Margin=new Thickness(0,5,0,2);
                log.Children.Add(card);
            }
            problem.Text="";
        }
        catch(FormatException ex)
        {
            problem.Text=ex.Message;
            log.Children.Clear();
            outcome.Text="";
        }
    }

    void ShowRules()
    {
        var model=new Window {Title="计算规则",Owner=this, Width=Math.Min(490,ActualWidth),
            Height=Math.Min(480,ActualHeight),WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=BattleUI.Paper,FontFamily=FontFamily };
        var details=new StackPanel { Margin=new Thickness(18) };
        string[][] sections = {
            new[]{"面板与配招","等级 1–100，个体 0–31。每项学习力最多 255 点，六项共 510 点。四个普通技能槽与第五技能槽分开。可配已学技能，满级刻印按六维实际加成结算。"},
            new[]{"伤害试算","双方从满体力、无强化开始。物攻对应防御，特攻对应特防。本系修正通常为 1.5，克制按技能与目标的属性查表。普通红伤列出命中后的范围。平均红伤和红伤击倒率计入未命中与致命概率。"},
            new[]{"回合模拟","先制优先，再比速度。同先制同速按所选先手方。每次使用扣 1 PP，PP 耗尽时，循环策略跳过空槽。浮动等概率取 217–255。相同配置和种子可以重放。"},
            new[]{"已结算的效果","支持基础红伤、暴击破防、基础能力升降、消强解弱、部分吸血回复、反伤、固定附伤、留一血和指定连击。两击到多击的次数在配置区间内等概率抽取。"},
            new[]{"模型边界","未收录的技能特效、魂印、控场、套装触发、抗性与换宠不参与回合结算。试算只显示红伤，固定附伤与回复在回合记录中显示。100 回合或双方可用 PP 耗尽时停止。"}
        };
        foreach(var item in sections)
        {
            var head=BattleUI.Text(item[0],16,BattleUI.Green);
            head.FontWeight=FontWeights.SemiBold;
            head.Margin=new Thickness(0,0,0,3);
            details.Children.Add(head);
            var text=BattleUI.Text(item[1],13,BattleUI.Ink);
            text.LineHeight=21;
            text.Margin=new Thickness(0,0,0,12);
            details.Children.Add(text);
        }
        model.Content=new ScrollViewer {Content=details,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        model.ShowDialog();
    }
}
