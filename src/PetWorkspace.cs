using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

public sealed partial class Handbook {
    StackPanel overview;
    int presentationRequest;

    void RefreshElementButton() {
        Find<Image>("FilterElementIcon").Source=art.TypeIcon(selectedElement);
        Find<TextBlock>("FilterElementName").Text=selectedElement==0?"全部属性":elements[selectedElement].Caption;
    }
    void RefreshMarkOptions() {
        var group=Find<WrapPanel>("MarkShapes");group.Children.Clear();
        foreach(var pair in new[]{new{Id=0,Name="全部"},new{Id=5,Name="五角"},new{Id=4,Name="四角"},
                new{Id=3,Name="三角"},new{Id=2,Name="二角"},new{Id=1,Name="一角"},new{Id=6,Name="六角"}}) {
            int id=pair.Id;bool active=markOptions.Corners==id;
            var b=BattleUI.Button(pair.Name,()=>{markOptions.Corners=id;RefreshMarkOptions();Filter(null);},false);
            b.Padding=new Thickness(6,3,6,3);b.Margin=new Thickness(0,0,3,4);b.MinHeight=24;b.FontSize=12;
            if(active){b.Background=BattleUI.Selected;b.BorderBrush=Accent;b.Foreground=Accent;}
            group.Children.Add(b);
        }
        Find<Button>("MarkFilters").Content=markOptions.Owner==0 && markOptions.Sort==0?"刻印筛选":
            MarkFilterState.Owners[markOptions.Owner]+" · "+MarkFilterState.Sorts[markOptions.Sort];
    }
    void LayoutPetPage() {
        bool wide=section==Pets && Current!=null && window.ActualWidth>=1110;
        bool phone=PhoneLayout, compact=section==Pets && tabs.SelectedIndex>=2;
        bool artFirst=phone && !compact;
        var info=Find<StackPanel>("DetailPane");var identity=Find<Grid>("HeroIdentity");
        var stage=Find<Grid>("ArtStage");var portrait=Find<Image>("Portrait");
        Find<ColumnDefinition>("HeroWidth").Width=new GridLength(wide?0.92:1,GridUnitType.Star);
        Find<ColumnDefinition>("BookGap").Width=new GridLength(wide?13:0);
        Find<ColumnDefinition>("InfoWidth").Width=wide?new GridLength(1.38,GridUnitType.Star):new GridLength(0);
        Grid.SetColumn(info,wide?2:0);Grid.SetRow(info,wide?0:1);
        Grid.SetRow(identity,artFirst?1:0);Grid.SetColumnSpan(identity,wide || artFirst?2:1);
        Grid.SetRow(stage,wide?1:0);Grid.SetColumn(stage,wide || artFirst?0:1);Grid.SetColumnSpan(stage,wide || artFirst?2:1);
        stage.Margin=wide?new Thickness(0,14,0,0):new Thickness(0);
        stage.Background=artFirst?(Brush)window.FindResource("PhoneArtBackground"):Brushes.Transparent;
        identity.Margin=artFirst?new Thickness(17,12,17,4):new Thickness(0);
        tabs.Margin=new Thickness(0,wide || phone?0:13,0,0);
        var feature=Find<Border>("Feature");
        feature.MinHeight=wide?398:phone?(compact?113:0):compact?130:230;
        feature.Padding=artFirst?new Thickness(0):phone?new Thickness(16,7,16,7):new Thickness(19,16,19,16);
        feature.CornerRadius=new CornerRadius(phone?0:18);
        portrait.Margin=artFirst?new Thickness(18,8,18,19):new Thickness(6,0,6,0);
        portrait.Height=wide?Math.Max(200,Math.Min(320,window.ActualHeight*0.37)):artFirst?Math.Max(134,Math.Min(218,window.ActualHeight*.28)):phone?98:compact?115:213;
        var name=Find<TextBlock>("TitleText");name.FontSize=phone?(compact?22:26):wide?29:compact?26:32;
        name.Margin=new Thickness(0,artFirst?1:5,6,artFirst?3:8);
        var primary=Find<Button>("PrimaryAction");Grid.SetColumn(primary,artFirst?1:0);Grid.SetRow(primary,artFirst?0:1);
        primary.MinHeight=phone?40:0;primary.Margin=artFirst?new Thickness(8,0,0,0):new Thickness(0,phone?7:18,0,0);
        primary.VerticalAlignment=VerticalAlignment.Center;primary.Foreground=phone?Brushes.White:Accent;
        primary.Background=phone?BattleUI.Ink:BattleUI.Selected;
        var zoom=Find<Button>("Zoom");zoom.Background=artFirst?Brushes.White:Canvas;
        zoom.Margin=artFirst?new Thickness(0,0,9,6):new Thickness(0);
        Find<TextBlock>("ArtKind").Margin=artFirst?new Thickness(12,0,6,9):new Thickness(7,0,7,0);
        var worn=Find<UniformGrid>("WornMarks");
        worn.Visibility=section==Pets && (wide || tabs.SelectedIndex<=1) && worn.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
    }

    async void RefreshPetOverview() {
        int sequence=++presentationRequest;
        if(section!=Pets || activeProfile==null)return;
        var token=page.Token;
        try {
            await LoadBattleData();
            if(token.IsCancellationRequested || sequence!=presentationRequest || section!=Pets)return;
            int id=BattlePetId();
            if(!battles.Pets.ContainsKey(id))return;
            var build=editor!=null?editor.Export():StoredBuild(id)??battles.Default(id);
            PaintWornMarks(build);
            if(overview!=null) PaintOverview(build);
        } catch(FormatException) {}
    }
    async void EditWornMark(int slot) {
        var token=page.Token;
        await LoadBattleData();
        if(token.IsCancellationRequested || section!=Pets)return;
        tabs.SelectedIndex=3;
        if(editor!=null)editor.EditMark(slot);
    }
    void PaintWornMarks(BattleBuild build) {
        var panel=Find<UniformGrid>("WornMarks");
        string key=build.PetId+"/"+string.Join(",",build.MarkIds);
        if(!object.Equals(panel.Tag,key)) {
            panel.Tag=key;panel.Children.Clear();
            for(int i=0;i<3;i++) {
                int slot=i,id=build.MarkIds[i];
                var b=BattleUI.Button("",()=>EditWornMark(slot),false);
                b.Margin=new Thickness(2);b.Padding=new Thickness(2,7,2,6);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var stack=new StackPanel();
                var icon=new Image{Height=37,Width=37,Stretch=Stretch.Uniform};
                if(id==0){
                    var plus=Label("+",24);plus.Height=37;plus.Foreground=Accent;plus.TextAlignment=TextAlignment.Center;stack.Children.Add(plus);
                } else {stack.Children.Add(icon);DisplayImage("mark",id,icon,null,page.Token,true);}
                string caption=id==0?"刻印 "+(slot+1):battles.Marks[id].Name;
                var label=Label(caption,11);label.Margin=new Thickness(0,3,0,0);label.TextWrapping=TextWrapping.NoWrap;
                label.TextTrimming=TextTrimming.CharacterEllipsis;label.TextAlignment=TextAlignment.Center;
                stack.Children.Add(label);b.Content=stack;b.ToolTip=caption;AutomationProperties.SetName(b,"更换刻印 "+(slot+1)+" "+caption);
                panel.Children.Add(b);
            }
        }
        panel.Visibility=window.ActualWidth>=1110 || tabs.SelectedIndex<=1?Visibility.Visible:Visibility.Collapsed;
    }
    void PaintOverview(BattleBuild build) {
        overview.Children.Clear();
        var title=new DockPanel();
        var meta=Label("Lv. "+build.Level+"   ·   "+BattleCatalog.Natures[build.NatureId]+"   ·   个体 "+build.Iv,12);
        meta.Foreground=Muted;meta.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(meta,Dock.Right);title.Children.Add(meta);
        title.Children.Add(Heading("能力面板"));overview.Children.Add(title);
        var scores=battles.Stats(build);var stats=new UniformGrid{Columns=2};
        for(int i=0;i<scores.Length;i++) {
            var row=new DockPanel{Margin=new Thickness(0,0,10,6)};
            var stat=Label(BattleCatalog.Names[i],13);stat.Width=40;stat.Foreground=Muted;DockPanel.SetDock(stat,Dock.Left);row.Children.Add(stat);
            var amount=Label(scores[i].ToString(),15,true);amount.Foreground=Ink;row.Children.Add(amount);
            stats.Children.Add(row);
        }
        overview.Children.Add(stats);
        var heading=new DockPanel();var configure=Link("配招",()=>{openSkillsInEditor=true;tabs.SelectedIndex=3;});
        configure.Margin=new Thickness(1);configure.Padding=new Thickness(9,3,9,3);DockPanel.SetDock(configure,Dock.Right);
        heading.Children.Add(configure);heading.Children.Add(Heading("已配技能"));overview.Children.Add(heading);
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition());
        for(int row=0;row<3;row++)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        for(int i=0;i<build.MoveIds.Length;i++) {
            int mid=build.MoveIds[i];BattleSkill move;
            if(mid<=0 || !battles.Moves.TryGetValue(mid,out move))continue;
            var line=new DockPanel();
            var image=new Image{Source=art.TypeIcon(move.Category==4?-1:move.Type),Width=21,Height=21,Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Top};
            DockPanel.SetDock(image,Dock.Left);line.Children.Add(image);
            var words=new StackPanel();words.Children.Add(Label(move.Name,13,true));
            var small=Label((i==4?"第五技能   ":"")+"威力 "+move.Power+"   PP "+move.Pp,11);small.Foreground=Muted;
            words.Children.Add(small);line.Children.Add(words);
            var card=new Border{Background=Canvas,CornerRadius=new CornerRadius(8),Padding=new Thickness(8,6,8,6),Margin=new Thickness(1,2,3,2),Child=line};
            Grid.SetColumn(card,i%2);Grid.SetRow(card,i/2);if(i==4)Grid.SetColumnSpan(card,2);grid.Children.Add(card);
        }
        overview.Children.Add(grid);
        overview.Children.Add(new Border{Height=1,Background=Divider,Margin=new Thickness(0,12,0,8)});
    }
}
