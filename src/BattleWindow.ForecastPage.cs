using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

public sealed partial class BattleWindow
{
    FrameworkElement ForecastPage()
    {
        var content=new StackPanel();
        var lead=new StackPanel {MaxWidth=980,Margin=new Thickness(18,0,18,0)};
        lead.Children.Add(matchup);
        damageColumns.Margin=new Thickness(0,5,0,10);
        BattleUI.Place(damageColumns,leftResult,0);BattleUI.Place(damageColumns,rightResult,2);
        lead.Children.Add(damageColumns);
        content.Children.Add(new Border {Background=BattleHud.Ocean,Child=lead});
        var body=new StackPanel {MaxWidth=980,Margin=new Thickness(20,9,20,9)};
        moveButton=ActionRow("出招技能",out moveSummary,out currentMoveIcon,()=>{
            BattleForecastSheet.PickMove(this,forecastOpponent?rightSkill:leftSkill,forecastOpponent?"对方":"我方",Refresh);
        });
        Image unused;
        conditionButton=ActionRow("试算条件",out conditionSummary,out unused,()=>{
            BattleForecastSheet.ShowConditions(this,forecastOpponent?rightForecast:leftForecast,Refresh);
        });
        body.Children.Add(moveButton);body.Children.Add(conditionButton);
        detailColumns.Margin=new Thickness(0,12,0,3);
        BattleUI.Place(detailColumns,leftDetails,0);BattleUI.Place(detailColumns,rightDetails,2);
        body.Children.Add(detailColumns);content.Children.Add(body);
        content.SizeChanged+=(s,e)=>ArrangeResults();
        return content;
    }
    static Button ActionRow(string label,out TextBlock value,out Image icon,Action click)
    {
        var button=BattleHud.Button("",click,false);
        button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        button.Background=Brushes.Transparent;button.BorderThickness=new Thickness(0);button.Padding=new Thickness(0);
        var row=new DockPanel {LastChildFill=true,Margin=new Thickness(0,3,0,3)};
        var caption=BattleHud.Text(label,15,BattleHud.Ink);caption.FontWeight=FontWeights.Normal;caption.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(caption,Dock.Left);row.Children.Add(caption);
        var arrow=BattleHud.Text("›",20,BattleHud.Muted);arrow.Margin=new Thickness(9,-2,2,0);
        arrow.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(arrow,Dock.Right);row.Children.Add(arrow);
        var choice=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};
        icon=new Image {Width=20,Height=20,Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,5,0)};
        value=BattleHud.Text("",14,BattleHud.Accent);value.TextTrimming=TextTrimming.CharacterEllipsis;value.TextWrapping=TextWrapping.NoWrap;
        value.MaxWidth=350;choice.Children.Add(icon);choice.Children.Add(value);row.Children.Add(choice);
        button.Content=new Border {Child=row,MinHeight=48,BorderThickness=new Thickness(0,0,0,.7),BorderBrush=BattleHud.Line};
        AutomationProperties.SetName(button,label);return button;
    }
    void UpdateForecastActions()
    {
        if(moveButton==null)return;
        var item=(forecastOpponent?rightSkill:leftSkill).Choice;
        moveSummary.Text=item==null?"选择技能":item.Label;
        currentMoveIcon.Source=item==null?null:item.ElementIcon;
        currentMoveIcon.Visibility=currentMoveIcon.Source==null?Visibility.Collapsed:Visibility.Visible;
        conditionSummary.Text=(forecastOpponent?rightForecast:leftForecast).Summary;
        AutomationProperties.SetName(moveButton,"出招技能，"+moveSummary.Text);
        AutomationProperties.SetName(conditionButton,"试算条件，"+conditionSummary.Text);
    }
    void SelectAttack(bool opponent)
    {
        forecastOpponent=opponent;ArrangeResults();UpdateForecastActions();RenderStage();
    }
    void ArrangeResults()
    {
        bool single=damageColumns.ActualWidth<=0 || damageColumns.ActualWidth<690;
        foreach(var g in new[]{damageColumns,detailColumns}){
            g.ColumnDefinitions[1].Width=new GridLength(single?0:28);
            g.ColumnDefinitions[2].Width=single?new GridLength(0):new GridLength(1,GridUnitType.Star);
        }
        Grid.SetColumn(rightResult,single?0:2);Grid.SetColumn(rightDetails,single?0:2);
        leftResult.Visibility=leftDetails.Visibility=single && forecastOpponent?Visibility.Collapsed:Visibility.Visible;
        rightResult.Visibility=rightDetails.Visibility=single && !forecastOpponent?Visibility.Collapsed:Visibility.Visible;
        foreach(var pane in new[]{leftResult,rightResult}){
            var direction=LogicalTreeHelper.FindLogicalNode(pane,"DamageDirection") as FrameworkElement;
            if(direction!=null)direction.Visibility=single?Visibility.Collapsed:Visibility.Visible;
        }
        if(conditionSummary!=null)conditionSummary.MaxWidth=single?189:350;
    }

    static readonly string[] navigationLabels={"对阵配置","伤害试算","回合对战"};
    static readonly string[] symbols={
        "M2,19 C2,14 5,12 9,12 C13,12 16,14 16,19 M13,3 C16,2 18,4 18,7 C18,9 17,10 16,11 M18,13 C20,14 22,16 22,19 M12.5,7 A3.5,3.5 0 1 1 5.5,7 A3.5,3.5 0 1 1 12.5,7",
        "M4,3 L4,20 L21,20 M8,15 L12,10 L15,12 L20,5",
        "M5,3 L19,12 L5,21 Z"
    };
    void BuildPhoneNavigation()
    {
        phoneNav.Background=Brushes.Transparent;phoneNav.MaxWidth=690;
        for(int i=0;i<navigationLabels.Length;i++){
            int index=i;
            var b=BattleHud.Button("",()=>pages.SelectedIndex=index,false);
            b.MinHeight=53;b.Background=Brushes.Transparent;b.BorderThickness=new Thickness(0);b.Padding=new Thickness(0,3,0,3);
            var group=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            var glyph=new Path {Data=Geometry.Parse(symbols[i]),Width=19,Height=19,Stretch=Stretch.Uniform,
                StrokeThickness=1.7,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
            group.Children.Add(glyph);
            var label=BattleHud.Text(navigationLabels[i],11,BattleHud.Muted);label.Margin=new Thickness(0,3,0,0);label.TextAlignment=TextAlignment.Center;group.Children.Add(label);
            b.Content=group;AutomationProperties.SetName(b,navigationLabels[i]);phoneNav.Children.Add(b);navButtons[i]=b;
        }
    }
    void LayoutNavigation(double width)
    {
        bool narrow=width<690;
        var template=(ControlTemplate)BattleHud.Resource("HudPageContent");
        if(pages.Template!=template)pages.Template=template;
        int active=Math.Max(0,pages.SelectedIndex);headerTitle.Text=navigationLabels[active];
        for(int i=0;i<navButtons.Length;i++){
            var group=(StackPanel)navButtons[i].Content;
            group.Orientation=narrow?Orientation.Vertical:Orientation.Horizontal;
            var ink=i==active?BattleHud.OnLake:BattleHud.OnLakeMuted;
            var icon=(Path)group.Children[0];
            icon.Stroke=ink;icon.StrokeThickness=i==active?2.2:1.6;
            icon.Fill=i==2 && i==active?ink:Brushes.Transparent;
            ((TextBlock)group.Children[1]).Foreground=ink;
            group.Opacity=i==active?1:.83;
            ((TextBlock)group.Children[1]).Margin=narrow?new Thickness(0,3,0,0):new Thickness(7,0,0,0);
            ((TextBlock)group.Children[1]).FontWeight=i==active?FontWeights.SemiBold:FontWeights.Normal;
        }
        PageControls();
    }
}
