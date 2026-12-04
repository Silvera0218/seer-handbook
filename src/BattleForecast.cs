using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

internal sealed class BattleForecast : StackPanel
{
    readonly string side;
    readonly TextBox vitality;
    readonly ComboBox boost=new ComboBox {MinHeight=29,VerticalContentAlignment=VerticalAlignment.Center};
    readonly FrameworkElement boostField;
    readonly TextBlock state=BattleUI.Text("",12,BattleUI.Muted);
    int petId, suitId;
    int[] steps=new int[0];
    internal event Action Changed;

    internal BattleForecast(string side)
    {
        this.side=side;
        Margin=new Thickness(0,9,0,0);
        var row=BattleUI.Columns(-1,-1.3);
        vitality=BattleUI.NumberBox(side+"试算起始体力百分比");
        vitality.Text="100";
        vitality.MaxLength=3;
        BattleUI.Place(row,BattleUI.Field("回合开始体力（%）",vitality),0);
        AutomationProperties.SetName(boost,side+"套装增伤档位");
        boostField=BattleUI.Field("套装增伤档位（试算）",boost);
        boostField.Visibility=Visibility.Collapsed;
        BattleUI.Place(row,boostField,1);
        Children.Add(row);
        state.Margin=new Thickness(0,5,0,0);
        Children.Add(state);
        vitality.TextChanged+=(s,e)=>{if(Changed!=null)Changed();};
        boost.SelectionChanged+=(s,e)=>{if(Changed!=null)Changed();};
    }

    internal void Reset()
    {
        petId=0;
        vitality.Text="100";
        boost.SelectedIndex=0;
    }

    internal void Prepare(BattleFighter fighter, BattleCatalog db)
    {
        bool newPet=petId!=fighter.Pet.Id;
        var available=BattleEngine.SuitBoostSteps(fighter);
        if(newPet) vitality.Text="100";
        if(newPet || suitId!=fighter.Build.SuitId || !available.SequenceEqual(steps))
        {
            petId=fighter.Pet.Id;
            suitId=fighter.Build.SuitId;
            steps=available;
            boost.ItemsSource=new[]{"按实际状态"}.Concat(steps.Select(n=>n+"%")).ToArray();
            boost.SelectedIndex=0;
            boostField.Visibility=steps.Length>0?Visibility.Visible:Visibility.Collapsed;
            boost.ToolTip=steps.Length>0?db.Suits[suitId].Description:null;
        }
        int percentage;
        if(!int.TryParse(vitality.Text,out percentage) || percentage<1 || percentage>100)
            throw new FormatException(side+"试算起始体力须为 1–100 的整数。");
        BattleEngine.SetPreviewVitality(fighter,percentage);
    }

    internal void ApplyBoost(BattleFighter fighter)
    {
        int index=boost.SelectedIndex-1;
        BattleEngine.SetSuitPreview(fighter,index>=0 && index<steps.Length?(int?)steps[index]:null);
        state.Text=(fighter.Gear.IsFirst?"先出手":"后出手")+"　体力 "+fighter.Hp+" / "+fighter.Stats[5];
    }

    static string SuitName(BattleCatalog db, BattleFighter fighter)
    {
        BattleBonusChoice item;
        return db.Suits.TryGetValue(fighter.Build.SuitId,out item)?item.Name:"未装备套装";
    }

    static void Note(StackPanel lines,string value)
    {
        if(string.IsNullOrWhiteSpace(value))return;
        var line=BattleUI.Text(value,12,BattleUI.Muted);
        line.LineHeight=18;
        lines.Children.Add(line);
    }

    static void Condition(StackPanel lines,string text,string suitName)
    {
        if(string.IsNullOrEmpty(text) || text==suitName || text=="未穿套装")return;
        string prefix=suitName+" · ";
        Note(lines,text.StartsWith(prefix,StringComparison.Ordinal)?text.Substring(prefix.Length):text);
    }

    internal static FrameworkElement Modifiers(BattleCatalog db,BattleFighter source,BattleFighter target)
    {
        var normal=BattleEngine.DamageModifiers(source,target,false);
        var critical=BattleEngine.DamageModifiers(source,target,true);
        if(source.Build.SuitId==0 && target.Build.SuitId==0 && normal.OtherAttackPercent==0 && critical.CriticalDamagePercent==0)return null;
        string attacker=SuitName(db,source), defender=SuitName(db,target);
        var lines=new StackPanel();
        string boost=normal.SuitAttackPercent==critical.SuitAttackPercent?"增伤 "+normal.SuitAttackPercent+"%":
            "普通增伤 "+normal.SuitAttackPercent+"% · 致命增伤 "+critical.SuitAttackPercent+"%";
        var attack=BattleUI.Text("攻击方 · "+attacker+"　"+boost,13,BattleUI.Ink);
        attack.FontWeight=FontWeights.SemiBold;
        lines.Children.Add(attack);
        Condition(lines,normal.AttackCondition,attacker);
        if(normal.OtherAttackPercent!=0) Note(lines,"其他攻击增伤 "+normal.OtherAttackPercent+"%");
        if(critical.CriticalDamagePercent!=0) Note(lines,"致命伤害加成 "+critical.CriticalDamagePercent+"%");
        string reduction=normal.SuitDefensePercent==critical.SuitDefensePercent?"减伤 "+normal.SuitDefensePercent+"%":
            "普通减伤 "+normal.SuitDefensePercent+"% · 致命减伤 "+critical.SuitDefensePercent+"%";
        var defense=BattleUI.Text("防守方 · "+defender+"　"+reduction,13,BattleUI.Ink);
        defense.FontWeight=FontWeights.SemiBold;
        defense.Margin=new Thickness(0,6,0,0);
        lines.Children.Add(defense);
        Condition(lines,normal.DefenseCondition,defender);
        if(normal.FixedReductionPercent!=0) Note(lines,"固定 / 百分比伤害减免 "+normal.FixedReductionPercent+"%");
        var detail=BattleUI.Card(lines);
        detail.Background=BattleUI.Paper;detail.Padding=new Thickness(9,7,9,7);detail.Margin=new Thickness(0,8,0,6);
        return detail;
    }
}
