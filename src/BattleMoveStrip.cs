using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

internal sealed class BattleMoveStrip : ListBox
{
    int petId;
    int[] slots=new int[0];
    internal BattleMoveStrip(string side)
    {
        AutomationProperties.SetName(this,side+"试算技能");
        Padding=new Thickness(0);
        BorderThickness=new Thickness(0);
        Background=Brushes.Transparent;
        ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(typeof(StackPanel)));
        ScrollViewer.SetHorizontalScrollBarVisibility(this,ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(this,ScrollBarVisibility.Disabled);
    }
    internal BattleChoice Choice {get{return SelectedItem as BattleChoice;}}
    internal int Slot {get{return Choice==null?-1:Array.IndexOf(slots,Choice.Id);}}
    internal void Configure(BattleCatalog db,BattleBuild build,ArtImages art)
    {
        if(petId==build.PetId && slots.SequenceEqual(build.MoveIds))return;
        int old=petId==build.PetId && Choice!=null?Choice.Id:0;
        slots=(int[])build.MoveIds.Clone();petId=build.PetId;
        var choices=new[]{4,0,1,2,3}.Where(i=>i<slots.Length && slots[i]!=0).Select(i=>{
            var move=db.Moves[slots[i]];
            return new BattleChoice {Id=move.Id,Label=move.Name,Art=art,ElementId=BattleEditor.IconType(move),
                Original=i==4?"fifth":"",Info=(i==4?"第五技   ":"")+"威力 "+move.Power+"   PP "+move.Pp,
                ElementName=move.Category==4?"属性技能":db.TypeName(move.Type)};
        }).ToList();
        ItemsSource=choices;
        SelectedItem=choices.FirstOrDefault(x=>x.Id==old) ??
            choices.OrderByDescending(x=>db.Moves[x.Id].Power).FirstOrDefault();
    }
}
