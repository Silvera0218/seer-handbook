using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

internal sealed class BattleForecast : StackPanel
{
    readonly string side;
    readonly TextBox vitality;
    readonly ComboBox boost=new ComboBox {MinHeight=29,VerticalContentAlignment=VerticalAlignment.Center};
    readonly FrameworkElement boostField;
    readonly TextBlock state=BattleHud.Text("",12,BattleHud.Muted);
    int petId, suitId;
    int[] steps=new int[0];
    int lastMaximum;
    bool lastFirst, editing;
    string originalVitality;
    int originalBoost;
    internal event Action Changed;
    internal event Action DraftChanged;

    internal bool Valid {get {int value;return ReadVitality(out value);}}
    internal string Summary {
        get {
            int percent;
            string hp=!ReadVitality(out percent)?"体力待填写":percent==100?"满体力":percent+"% 体力";
            int i=boost.SelectedIndex-1;
            return steps.Length==0?hp:hp+" · "+(i>=0 && i<steps.Length?"增伤 "+steps[i]+"%":"自动档");
        }
    }

    bool ReadVitality(out int value)
    {
        return int.TryParse(vitality.Text,System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out value) && value>=1 && value<=100;
    }

    internal BattleForecast(string side)
    {
        this.side=side;
        vitality=new TextBox {MinHeight=42,Width=82,HorizontalContentAlignment=HorizontalAlignment.Center,
            VerticalContentAlignment=VerticalAlignment.Center,FontSize=16};
        AutomationProperties.SetName(vitality,side+"试算起始体力百分比");
        vitality.Text="100";
        vitality.MaxLength=3;
        Children.Add(Row("回合开始体力（%）",vitality));
        AutomationProperties.SetName(boost,side+"套装增伤档位");
        boost.MinHeight=42;boost.MinWidth=120;
        boostField=Row("套装增伤档位",boost);
        boostField.Visibility=Visibility.Collapsed;
        Children.Add(boostField);
        state.Margin=new Thickness(0,8,0,0);
        Children.Add(state);
        vitality.GotKeyboardFocus+=(s,e)=>vitality.SelectAll();
        vitality.TextChanged+=(s,e)=>InputChanged();
        boost.SelectionChanged+=(s,e)=>InputChanged();
    }

    static FrameworkElement Row(string label,FrameworkElement input)
    {
        var row=BattleUI.Columns(-1,0);
        BattleUI.Place(row,BattleHud.Text(label,15,BattleHud.Ink),0);
        BattleUI.Place(row,input,1);
        return new Border {Child=row,BorderBrush=BattleHud.Line,BorderThickness=new Thickness(0,0,0,1),
            Padding=new Thickness(0,8,0,8)};
    }

    void InputChanged()
    {
        if(editing){DraftState();if(DraftChanged!=null)DraftChanged();}
        else if(Changed!=null)Changed();
    }

    internal void BeginEdit()
    {
        originalVitality=vitality.Text;originalBoost=boost.SelectedIndex;
        editing=true;DraftState();
    }

    internal void FinishEdit(bool accepted,Action updated)
    {
        bool changed=vitality.Text!=originalVitality || boost.SelectedIndex!=originalBoost;
        boost.IsDropDownOpen=false;
        if(!accepted){vitality.Text=originalVitality;boost.SelectedIndex=originalBoost;}
        editing=false;DraftState();
        if(accepted && changed){
            if(updated!=null)updated();else if(Changed!=null)Changed();
        }
    }

    void DraftState()
    {
        int percent;
        bool valid=ReadVitality(out percent);
        state.Foreground=valid?BattleHud.Muted:Brushes.Firebrick;
        state.Text=!valid?"请输入 1 到 100 之间的整数。":lastMaximum<=0?"":
            (lastFirst?"先出手":"后出手")+"　体力 "+Math.Max(1,(long)lastMaximum*percent/100)+" / "+lastMaximum;
        AutomationProperties.SetHelpText(vitality,valid?"":state.Text);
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
        if(!ReadVitality(out percentage))
            throw new FormatException(side+"试算起始体力须为 1–100 的整数。");
        BattleEngine.SetPreviewVitality(fighter,percentage);
    }

    internal void ApplyBoost(BattleFighter fighter)
    {
        int index=boost.SelectedIndex-1;
        BattleEngine.SetSuitPreview(fighter,index>=0 && index<steps.Length?(int?)steps[index]:null);
        lastMaximum=fighter.Stats[5];lastFirst=fighter.Gear.IsFirst;state.Foreground=BattleHud.Muted;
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
        var line=BattleHud.Text(value,12,BattleHud.Muted);
        line.LineHeight=18;
        lines.Children.Add(line);
    }

    static void Condition(StackPanel lines,string text,string suitName)
    {
        if(string.IsNullOrEmpty(text) || text==suitName || text=="未穿套装")return;
        string prefix=suitName+" · ";
        Note(lines,text.StartsWith(prefix,StringComparison.Ordinal)?text.Substring(prefix.Length):text);
    }

    static void ModifierRow(StackPanel pane,string name,string effect)
    {
        var row=BattleUI.Columns(-1,0);
        row.Margin=new Thickness(0,5,0,5);
        BattleUI.Place(row,BattleHud.Text(name,14,BattleHud.Muted),0);
        var value=BattleHud.Text(effect,14,BattleHud.Ink);
        value.Margin=new Thickness(9,0,0,0);value.FontWeight=FontWeights.SemiBold;
        BattleUI.Place(row,value,1);pane.Children.Add(row);
    }

    internal static FrameworkElement Modifiers(BattleCatalog db,BattleFighter source,BattleFighter target,StackPanel details)
    {
        var normal=BattleEngine.DamageModifiers(source,target,false);
        var critical=BattleEngine.DamageModifiers(source,target,true);
        if(source.Build.SuitId==0 && target.Build.SuitId==0 && normal.OtherAttackPercent==0 && critical.CriticalDamagePercent==0)return null;
        string attacker=SuitName(db,source), defender=SuitName(db,target);
        var lines=new StackPanel();
        string boost=normal.SuitAttackPercent==critical.SuitAttackPercent?"增伤 "+normal.SuitAttackPercent+"%":
            "普通增伤 "+normal.SuitAttackPercent+"% · 致命增伤 "+critical.SuitAttackPercent+"%";
        if(source.Build.SuitId!=0)ModifierRow(lines,attacker,boost);
        Condition(details,normal.AttackCondition,attacker);
        if(normal.OtherAttackPercent!=0)ModifierRow(lines,"其他攻击增伤","增伤 "+normal.OtherAttackPercent+"%");
        if(critical.CriticalDamagePercent!=0)ModifierRow(lines,"致命伤害加成","增伤 "+critical.CriticalDamagePercent+"%");
        string reduction=normal.SuitDefensePercent==critical.SuitDefensePercent?"减伤 "+normal.SuitDefensePercent+"%":
            "普通减伤 "+normal.SuitDefensePercent+"% · 致命减伤 "+critical.SuitDefensePercent+"%";
        if(target.Build.SuitId!=0)ModifierRow(lines,defender,reduction);
        Condition(details,normal.DefenseCondition,defender);
        if(normal.FixedReductionPercent!=0)Note(details,"固定 / 百分比伤害减免 "+normal.FixedReductionPercent+"%");
        return lines;
    }
}
