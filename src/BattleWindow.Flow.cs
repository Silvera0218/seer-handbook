using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

public sealed partial class BattleWindow
{
    static BattleWindow current;
    static BattleDraft lastLeft,lastRight;
    static int lastSeed=1;
    static BattleMode lastMode=BattleMode.PvP;
    readonly BattleCatalog catalog;
    readonly ArtImages art;
    readonly BattleEditor left,right;
    readonly BattleStage stage;
    readonly BattleSetupView setup;
    readonly BattlePlayPanel play;
    readonly TabControl pages=new TabControl();
    readonly BattleMoveStrip leftSkill=new BattleMoveStrip("我方"),rightSkill=new BattleMoveStrip("对方");
    readonly ComboBox policy=new ComboBox(),room=new ComboBox(),mode=new ComboBox();
    readonly BattleForecast leftForecast=new BattleForecast("我方"),rightForecast=new BattleForecast("对方");
    readonly TextBox seed=new TextBox();
    readonly StackPanel leftResult=new StackPanel(),rightResult=new StackPanel();
    readonly TextBlock problem=BattleHud.Text("",13,BattleHud.Warm);
    readonly RowDefinition arenaHeight=new RowDefinition();
    readonly BattleMatchup matchup;
    readonly Button[] attackSides;
    readonly StackPanel leftDetails=new StackPanel(),rightDetails=new StackPanel();
    readonly Grid damageColumns=BattleUI.Columns(-1,28,-1), detailColumns=BattleUI.Columns(-1,28,-1);
    Button moveButton,conditionButton;
    TextBlock moveSummary,conditionSummary;
    Image currentMoveIcon;
    readonly System.Windows.Controls.Primitives.UniformGrid phoneNav=new System.Windows.Controls.Primitives.UniformGrid {Rows=1,Columns=3};
    readonly Button[] navButtons=new Button[3];
    TextBlock headerTitle;
    Border footLine;
    readonly Button settings,calculate,enter,auto;
    BattleFighter ally,enemy;
    BattleSession displayedSession;
    int displayedRound;
    bool updating,editingSettings,forecastOpponent;

    public static void Open(Window owner,BattleCatalog catalog,BattleBuild build)
    { Open(owner,catalog,build,null,null,null); }
    public static void Open(Window owner,BattleCatalog catalog,BattleBuild build,ArtImages art)
    { Open(owner,catalog,build,art,null,null); }
    public static void Open(Window owner,BattleCatalog catalog,BattleBuild build,ArtImages art,Func<int,BattleBuild> readPetBuild)
    { Open(owner,catalog,build,art,readPetBuild,null); }
    public static void Open(Window owner,BattleCatalog catalog,BattleBuild build,ArtImages art,Func<int,BattleBuild> readPetBuild,OriginalArtStore originals)
    {
        if(current==null)current=new BattleWindow(owner,catalog,build,art,readPetBuild,originals);
        else if(build!=null)current.ImportAlly(build);
        if(current.WindowState==WindowState.Minimized)current.WindowState=WindowState.Normal;
        current.Show();current.Activate();
    }

    BattleMode Mode {get{return mode.SelectedIndex==1?BattleMode.PvE:mode.SelectedIndex==2?BattleMode.Boss:BattleMode.PvP;}}
    BattlePolicy Policy {get{return policy.SelectedIndex==1?BattlePolicy.Rotation:BattlePolicy.Selected;}}

    BattleWindow(Window owner,BattleCatalog db,BattleBuild build,ArtImages images,Func<int,BattleBuild> readPetBuild,OriginalArtStore originals)
    {
        catalog=db;art=images;Owner=owner;
        Title="对战模拟 · 赛尔号手册";
        double preferred=owner!=null && owner.ActualWidth>0 && owner.ActualWidth<660?owner.ActualWidth:1170;
        Width=Math.Min(preferred,SystemParameters.WorkArea.Width);
        Height=Math.Min(owner!=null && preferred<660 && owner.ActualHeight>0?owner.ActualHeight:840,SystemParameters.WorkArea.Height);
        MinWidth=Math.Min(360,SystemParameters.WorkArea.Width);MinHeight=Math.Min(490,SystemParameters.WorkArea.Height);
        WindowStartupLocation=WindowStartupLocation.CenterOwner;FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");
        FontSize=14;UseLayoutRounding=true;
        BattleHud.Apply(this);BattleHud.StyleTabs(pages);
        mode.ItemsSource=new[]{"玩家对战","普通野怪","BOSS"};
        mode.SelectedIndex=lastMode==BattleMode.PvE?1:lastMode==BattleMode.Boss?2:0;
        policy.ItemsSource=new[]{"重复试算技能","按配招顺序循环"};policy.SelectedIndex=0;
        room.ItemsSource=new[]{"我方先手","对方先手"};room.SelectedIndex=1;seed.Text=lastSeed.ToString();
        AutomationProperties.SetName(mode,"战斗模式");
        int a=build!=null?build.PetId:lastLeft==null?1:lastLeft.Build.PetId;
        int b=lastRight==null?7:lastRight.Build.PetId;
        left=new BattleEditor(db,a,true,art){ReadPetBuild=readPetBuild,PetOriginals=originals};
        right=new BattleEditor(db,b,true,art){ReadPetBuild=readPetBuild,PetOriginals=originals};
        left.RestoreSide(a,build,lastLeft,false);right.RestoreSide(b,null,lastRight,false);
        left.SetMode(Mode);right.SetMode(Mode,Mode==BattleMode.PvP);
        stage=new BattleStage(art,originals);
        matchup=new BattleMatchup(art,originals,stage);attackSides=matchup.Sides;matchup.Selected+=SelectAttack;
        setup=new BattleSetupView(left,right);play=new BattlePlayPanel(db,art);
        var root=new Grid();
        root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
        root.RowDefinitions.Add(arenaHeight);
        root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
        root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
        root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
        Content=root;
        var header=new DockPanel();
        var back=BattleHud.Button("‹",Close,false);back.MinWidth=36;back.Padding=new Thickness(5,0,5,2);back.FontSize=22;
        back.Foreground=BattleHud.OnLake;back.Background=Brushes.Transparent;back.BorderThickness=new Thickness(0);back.ToolTip="返回图鉴";
        AutomationProperties.SetName(back,"返回图鉴");DockPanel.SetDock(back,Dock.Left);header.Children.Add(back);
        var rules=BattleHud.Button("规则",ShowRules,false);rules.Foreground=BattleHud.OnLake;rules.Background=Brushes.Transparent;rules.BorderThickness=new Thickness(0);
        DockPanel.SetDock(rules,Dock.Right);header.Children.Add(rules);
        mode.Foreground=BattleHud.OnLake;mode.Background=Brushes.Transparent;mode.BorderThickness=new Thickness(0);mode.MinWidth=98;mode.VerticalContentAlignment=VerticalAlignment.Center;DockPanel.SetDock(mode,Dock.Right);header.Children.Add(mode);
        var title=headerTitle=BattleHud.Text("对战模拟",19,BattleHud.OnLake);title.FontWeight=FontWeights.Medium;
        title.VerticalAlignment=VerticalAlignment.Center;title.Margin=new Thickness(4,0,0,0);header.Children.Add(title);
        root.Children.Add(new Border {Background=BattleHud.Lake,Padding=new Thickness(12,6,12,6),Child=header});Grid.SetRow(stage,1);root.Children.Add(stage);
        AddPage("对阵配置",setup,false);AddPage("伤害试算",ForecastPage(),true);AddPage("回合对战",play,true);
        pages.SelectedIndex=0;Grid.SetRow(pages,2);root.Children.Add(pages);

        var footer=new DockPanel {Margin=new Thickness(12,5,12,6)};
        var actions=new StackPanel {Orientation=Orientation.Horizontal};
        settings=BattleHud.Button("推演设置",ShowSettings,false);
        calculate=BattleHud.Button("试算伤害",()=>{pages.SelectedIndex=1;},false);
        enter=BattleHud.Button("开始对战",()=>{pages.SelectedIndex=2;},true);
        auto=BattleHud.Button("自动推演",Run,false);
        foreach(var secondary in new[]{settings,calculate,auto}){
            secondary.Background=Brushes.Transparent;secondary.Foreground=BattleHud.Accent;
        }
        foreach(var item in new[]{settings,calculate,enter,auto}){
            item.Margin=new Thickness(3,0,0,0);item.MinHeight=37;actions.Children.Add(item);
        }
        DockPanel.SetDock(actions,Dock.Right);footer.Children.Add(actions);
        problem.VerticalAlignment=VerticalAlignment.Center;footer.Children.Add(problem);
        footLine=new Border {Child=footer,BorderBrush=BattleHud.Line,BorderThickness=new Thickness(0,1,0,0)};
        Grid.SetRow(footLine,3);root.Children.Add(footLine);
        BuildPhoneNavigation();
        var bottom=new Border {Background=BattleHud.Indigo,Child=phoneNav};Grid.SetRow(bottom,4);root.Children.Add(bottom);

        left.BuildChanged+=(s,e)=>Refresh();right.BuildChanged+=(s,e)=>Refresh();
        leftSkill.SelectionChanged+=(s,e)=>Refresh();rightSkill.SelectionChanged+=(s,e)=>Refresh();
        leftForecast.Changed+=Refresh;rightForecast.Changed+=Refresh;
        room.SelectionChanged+=(s,e)=>Refresh();policy.SelectionChanged+=(s,e)=>Refresh();seed.TextChanged+=(s,e)=>Refresh();
        mode.SelectionChanged+=(s,e)=>{
            updating=true;try {left.SetMode(Mode);right.SetMode(Mode,Mode==BattleMode.PvP);} finally{updating=false;}Refresh();
        };
        setup.SelectionChanged+=RenderStage;
        play.Changed+=()=>{if(!updating){RenderStage();PageControls();}};
        stage.Pick+=opponent=>{if(pages.SelectedIndex==0)setup.PickPet(opponent);else if(pages.SelectedIndex==1)SelectAttack(opponent);};
        pages.SelectionChanged+=(s,e)=>{
            if(e.OriginalSource!=pages)return;
            PageControls();ResizeScene();RenderStage();
            var tab=pages.SelectedItem as TabItem;
            if(tab!=null)Reveal(tab.Content as FrameworkElement);
        };
        SizeChanged+=(s,e)=>ResizeScene();
        Closed+=(s,e)=>{
            try{lastLeft=left.CaptureDraft();}catch(FormatException){}
            try{lastRight=right.CaptureDraft();}catch(FormatException){}
            int n;if(int.TryParse(seed.Text,out n))lastSeed=n;
            lastMode=Mode;stage.Dispose();current=null;
        };
        PageControls();ResizeScene();SelectAttack(false);Refresh();
    }

    void ImportAlly(BattleBuild build)
    {
        updating=true;
        try {left.ImportHandbook(build);leftForecast.Reset();setup.SelectSide(false);pages.SelectedIndex=0;}
        finally{updating=false;}
        Refresh();
    }
    void AddPage(string label,FrameworkElement content,bool scroll)
    {
        FrameworkElement body=content;
        if(scroll){
            var viewer=new ScrollViewer {Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
            ScrollViewer.SetPanningMode(viewer,PanningMode.VerticalOnly);body=viewer;
        }
        body.Margin=label=="伤害试算"?new Thickness(0):new Thickness(12,8,12,0);
        pages.Items.Add(new TabItem {Header=label,Content=body});
    }
    void PageControls()
    {
        int p=pages.SelectedIndex;
        calculate.Visibility=p==0?Visibility.Visible:Visibility.Collapsed;
        enter.Visibility=p!=2?Visibility.Visible:Visibility.Collapsed;
        settings.Visibility=auto.Visibility=p==2?Visibility.Visible:Visibility.Collapsed;
        bool underway=play.Session!=null && play.Session.Current.Round>0;
        enter.Content=underway?"返回对战":"开始对战";
        auto.Content=underway?"从头自动推演":"自动推演";
        footLine.Visibility=p==1 && string.IsNullOrEmpty(problem.Text)?Visibility.Collapsed:Visibility.Visible;
        if(p==1)enter.Visibility=Visibility.Collapsed;
    }
    void ResizeScene()
    {
        double w=ActualWidth>0?ActualWidth:Width,h=ActualHeight>0?ActualHeight:Height;
        LayoutNavigation(w);
        if(pages.SelectedIndex==1){arenaHeight.Height=new GridLength(0);return;}
        arenaHeight.Height=new GridLength(w<640?Math.Max(106,Math.Min(165,(h-70)*.25)):Math.Max(142,Math.Min(235,(h-90)*.33)));
    }
    static void Reveal(FrameworkElement element)
    {
        if(element==null || !SystemParameters.ClientAreaAnimation)return;
        var fade=new DoubleAnimation(.72,1,TimeSpan.FromMilliseconds(140)){FillBehavior=FillBehavior.Stop};
        element.BeginAnimation(OpacityProperty,fade,HandoffBehavior.SnapshotAndReplace);
    }
    void Refresh()
    {
        if(updating || editingSettings)return;
        updating=true;
        try {
            BattleBuild a=left.Export(),b=right.Export();
            leftSkill.Configure(catalog,a,art);rightSkill.Configure(catalog,b,art);
            int n;if(!int.TryParse(seed.Text,out n))throw new FormatException("请输入整数随机种子。");
            ally=new BattleFighter(catalog,a,Mode);enemy=new BattleFighter(catalog,b,Mode,Mode==BattleMode.PvP);
            if(play.Session==null || play.Session.Current.Round==0 || !play.Session.Matches(a,b,n,room.SelectedIndex==0,Mode))
                play.Configure(a,b,leftSkill.Slot,rightSkill.Slot,Policy,n,room.SelectedIndex==0,Mode);
            try {
                leftForecast.Prepare(ally,catalog);rightForecast.Prepare(enemy,catalog);
                BattleEngine.PreparePreview(ally,enemy,leftSkill.Choice==null?null:catalog.Moves[leftSkill.Choice.Id],
                    rightSkill.Choice==null?null:catalog.Moves[rightSkill.Choice.Id],room.SelectedIndex==0);
                leftForecast.ApplyBoost(ally);rightForecast.ApplyBoost(enemy);
                DrawDamage(leftResult,ally,enemy,leftSkill.Choice);DrawDamage(rightResult,enemy,ally,rightSkill.Choice);
                problem.Text="";
            } catch(FormatException ex){leftResult.Children.Clear();rightResult.Children.Clear();leftDetails.Children.Clear();rightDetails.Children.Clear();problem.Text=ex.Message;}
        } catch(FormatException ex){
            ally=enemy=null;play.Clear();leftResult.Children.Clear();rightResult.Children.Clear();leftDetails.Children.Clear();rightDetails.Children.Clear();problem.Text=ex.Message;
        } finally {updating=false;}
        RenderStage();PageControls();UpdateForecastActions();
    }
    void RenderStage()
    {
        if(ally==null || enemy==null){stage.Visibility=Visibility.Hidden;matchup.Render(null,null,false);return;}
        int p=pages.SelectedIndex,ahp=ally.Stats[5],bhp=enemy.Stats[5],ashield=ally.Gear.Shield,bshield=enemy.Gear.Shield,abar=0,bbar=0;
        stage.Visibility=p==1?Visibility.Collapsed:Visibility.Visible;
        if(p==1)matchup.Render(ally,enemy,forecastOpponent);
        string label="对阵",value="VS";bool opponent=setup.OpponentSelected;
        if(p==2 && play.Frame!=null) {
            var f=play.Frame;label=f.Round==0?"开局":"回合";value=f.Round.ToString("00");
            ahp=f.Left.Hp;bhp=f.Right.Hp;ashield=f.Left.Shield;bshield=f.Right.Shield;abar=f.Left.Barrier;bbar=f.Right.Barrier;
            if(play.Session!=displayedSession){displayedSession=play.Session;displayedRound=play.Session.Current.Round;}
            else if(f.Round==play.Session.Current.Round && f.Round>displayedRound){
                if(f.Round==displayedRound+1){
                    var previous=play.Session.History[displayedRound];
                    stage.HpChange(ahp-previous.Left.Hp,bhp-previous.Right.Hp);
                }
                displayedRound=f.Round;
            }
        }
        stage.Render(ally.Pet,ally.Build,ahp,ally.Stats[5],ashield,abar,enemy.Pet,enemy.Build,bhp,enemy.Stats[5],bshield,bbar,label,value,p,opponent);
    }
    void Run()
    {
        try {
            Refresh();
            int n;if(!int.TryParse(seed.Text,out n))throw new FormatException("请输入整数随机种子。");
            play.Configure(left.Export(),right.Export(),leftSkill.Slot,rightSkill.Slot,Policy,n,room.SelectedIndex==0,Mode);
            play.RunAuto();pages.SelectedIndex=2;RenderStage();problem.Text="";
        } catch(FormatException ex){problem.Text=ex.Message;}
    }
}
