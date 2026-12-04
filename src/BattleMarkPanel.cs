using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

internal sealed class BattleMarkPanel : StackPanel
{
    readonly BattleCatalog catalog;
    readonly BattleBuild build;
    readonly BattleMode mode;
    readonly bool playerControlled;
    readonly int[] equipped;
    readonly Button[] slots=new Button[3];
    readonly BattleIcon[] icons=new BattleIcon[3];
    readonly TextBlock[] numbers=new TextBlock[3], pluses=new TextBlock[3], names=new TextBlock[3];
    readonly TextBlock[] panelStats=new TextBlock[6], markStats=new TextBlock[6];
    readonly TextBlock caption=BattleUI.Text("",13,BattleUI.Ink);
    readonly UniformGrid stats=new UniformGrid { Columns=3 };
    internal event Action SlotChanged;
    internal int Slot { get; private set; }
    internal int Equipped { get {return equipped[Slot];} }

    internal bool CanEquip(BattleMark mark)
    {
        return mark.Copies<=0 || equipped.Where((id,i)=>i!=Slot && id==mark.Id).Count()<mark.Copies;
    }

    internal BattleMarkPanel(BattleCatalog catalog,BattleBuild build,int[] ids,int slot,
        BattleMode mode,bool playerControlled,ArtImages art)
    {
        this.catalog=catalog;this.build=build;this.mode=mode;this.playerControlled=playerControlled;
        equipped=(int[])ids.Clone();
        Slot=slot;
        var heading=BattleUI.Text("装备孔位",14,BattleUI.Ink);
        heading.FontWeight=FontWeights.SemiBold;
        Children.Add(heading);
        var sockets=new UniformGrid {Columns=3,Margin=new Thickness(0,5,0,12)};
        for(int i=0;i<slots.Length;i++)
        {
            int index=i;
            var content=new StackPanel();
            var number=numbers[i]=BattleUI.Text("",10,BattleUI.Muted);
            number.TextAlignment=TextAlignment.Center;
            content.Children.Add(number);
            var imageBox=new Grid { Height=32 };
            var icon=icons[i]=new BattleIcon(art,"mark",32);
            var plus=pluses[i]=BattleUI.Text("+",21,BattleUI.Accent);
            plus.TextAlignment=TextAlignment.Center;
            imageBox.Children.Add(plus);
            imageBox.Children.Add(icon);
            content.Children.Add(imageBox);
            var text=names[i]=BattleUI.Text("",11,BattleUI.Ink);
            text.TextWrapping=TextWrapping.NoWrap;
            text.TextTrimming=TextTrimming.CharacterEllipsis;
            text.TextAlignment=TextAlignment.Center;
            content.Children.Add(text);
            var button=BattleUI.Button("",()=>Select(index),false);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Content=content;button.Margin=new Thickness(1);button.Padding=new Thickness(2,3,2,3);
            slots[i]=button;
            sockets.Children.Add(button);
        }
        Children.Add(sockets);
        caption.FontWeight=FontWeights.SemiBold;
        Children.Add(caption);
        for(int i=0;i<6;i++)
        {
            var cell=new StackPanel {Margin=new Thickness(2,4,2,3)};
            cell.Children.Add(BattleUI.Text(BattleCatalog.Names[i],11,BattleUI.Muted));
            panelStats[i]=BattleUI.Text("",16,BattleUI.Ink);
            panelStats[i].FontWeight=FontWeights.SemiBold;
            cell.Children.Add(panelStats[i]);
            markStats[i]=BattleUI.Text("",11,BattleUI.Accent);
            cell.Children.Add(markStats[i]);
            stats.Children.Add(cell);
        }
        Children.Add(stats);
        SizeChanged+=(s,e)=>{int count=ActualWidth>=352?6:3;if(stats.Columns!=count)stats.Columns=count;};
    }

    void Select(int index)
    {
        if(index==Slot)return;
        Slot=index;
        if(SlotChanged!=null)SlotChanged();
    }

    internal void Preview(int? candidate)
    {
        var ids=(int[])equipped.Clone();
        if(candidate.HasValue)ids[Slot]=candidate.Value;
        for(int i=0;i<3;i++)
        {
            BattleMark mark;
            catalog.Marks.TryGetValue(ids[i],out mark);
            MarkFilterWindow.Select(slots[i],i==Slot);
            icons[i].SetItem(ids[i]);
            pluses[i].Visibility=mark==null?Visibility.Visible:Visibility.Collapsed;
            names[i].Text=mark==null?"空槽":mark.Name;
            numbers[i].Text="孔 "+(i+1)+(ids[i]==equipped[i]?"":" · 试装");
            slots[i].ToolTip=numbers[i].Text+"　"+names[i].Text+
                (mark==null?"":"\n"+BattleEditor.MarkEntries(mark));
            AutomationProperties.SetName(slots[i],numbers[i].Text+" "+names[i].Text);
        }
        int[] panel=null;
        if(build!=null)
        {
            build.MarkIds=ids;
            try {panel=catalog.Stats(build,mode,playerControlled);} catch(FormatException) {}
        }
        bool change=candidate.HasValue && candidate.Value!=Equipped;
        caption.Text=(change?"试装后面板":"当前面板")+" · 满级刻印";
        for(int i=0;i<6;i++)
        {
            int points=ids.Where(id=>catalog.Marks.ContainsKey(id)).Sum(id=>catalog.Marks[id].Stats[i]);
            panelStats[i].Text=panel==null?"—":panel[i].ToString();
            markStats[i].Text="刻印 "+points.ToString("+0;-0;0");
        }
        ToolTip=panel==null?"请填写有效的等级、个体值和学习力，以计算面板。":null;
    }
}
