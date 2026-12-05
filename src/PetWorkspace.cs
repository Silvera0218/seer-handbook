using System;
using System.Globalization;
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
            var b=new Button {Content=pair.Name,Background=Brushes.Transparent,Foreground=active?Accent:Muted,
                BorderThickness=new Thickness(0,0,0,2),BorderBrush=active?Accent:Brushes.Transparent};
            b.Click+=(s,e)=>{markOptions.Corners=id;RefreshMarkOptions();Filter(null);};
            b.Padding=new Thickness(6,3,6,3);b.Margin=new Thickness(0,0,3,4);b.MinHeight=24;b.FontSize=12;
            if(active)b.FontWeight=FontWeights.SemiBold;
            group.Children.Add(b);
        }
        Find<Button>("MarkFilters").Content=markOptions.Owner==0 && markOptions.Sort==0?"刻印筛选":
            MarkFilterState.Owners[markOptions.Owner]+" · "+MarkFilterState.Sorts[markOptions.Sort];
    }
    void LayoutPetPage() {
        bool skinDetails=section==Skins && selectedSkin!=null && (selectedSkin.year!=0 || !string.IsNullOrWhiteSpace(selectedSkin.series)
            || ownedSkins[selectedSkin.owner].Any(s=>s.id!=selectedSkin.id));
        bool wide=(section==Pets || skinDetails) && Current!=null && window.ActualWidth>=1110;
        bool phone=PhoneLayout, compact=section==Pets && tabs.SelectedIndex>=2;
        bool artAbove=wide || (phone && !compact);
        var info=Find<StackPanel>("DetailPane");var identity=Find<Grid>("HeroIdentity");
        var stage=Find<Grid>("ArtStage");var portrait=Find<Image>("Portrait");
        Find<ColumnDefinition>("HeroWidth").Width=new GridLength(1,GridUnitType.Star);
        Find<ColumnDefinition>("BookGap").Width=new GridLength(wide?34:0);
        Find<ColumnDefinition>("InfoWidth").Width=wide?new GridLength(1.3,GridUnitType.Star):new GridLength(0);
        Grid.SetColumn(info,wide?2:0);Grid.SetRow(info,wide?0:1);
        Grid.SetRow(identity,artAbove?1:0);Grid.SetColumn(identity,artAbove?0:1);Grid.SetColumnSpan(identity,artAbove?2:1);
        Grid.SetRow(stage,0);Grid.SetColumn(stage,0);Grid.SetColumnSpan(stage,artAbove?2:1);
        identity.Margin=artAbove?(phone?new Thickness(18,11,18,9):new Thickness(0,18,0,4)):new Thickness(16,0,0,0);
        tabs.Margin=new Thickness(0,wide || phone?0:13,0,0);
        var feature=Find<Border>("Feature");
        feature.MinHeight=0;
        feature.Padding=phone && compact?new Thickness(16,8,16,8):new Thickness(0);
        feature.Background=phone && artAbove?(Brush)window.FindResource("PortraitWash"):Brushes.Transparent;
        portrait.Margin=phone && artAbove?new Thickness(18,13,18,1):new Thickness(6,0,6,2);
        portrait.Height=wide?Math.Max(204,Math.Min(348,window.ActualHeight*0.41)):phone && artAbove?Math.Max(134,Math.Min(240,window.ActualHeight*.3)):phone?102:compact?132:216;
        Find<DockPanel>("PictureCaption").Margin=phone && artAbove?new Thickness(18,0,16,0):new Thickness(0);
        var name=Find<TextBlock>("TitleText");name.FontSize=phone?(compact?23:29):wide?34:compact?26:32;
        name.Margin=new Thickness(0,2,5,5);
        var primary=Find<Button>("PrimaryAction");bool inlineAction=false;
        if(phone && artAbove && primary.Visibility==Visibility.Visible) {
            double dpi=VisualTreeHelper.GetDpi(name).PixelsPerDip;
            var titleWidth=new FormattedText(name.Text,CultureInfo.CurrentUICulture,name.FlowDirection,
                new Typeface(name.FontFamily,name.FontStyle,name.FontWeight,name.FontStretch),name.FontSize,Ink,dpi).WidthIncludingTrailingWhitespace;
            var actionWidth=new FormattedText(Convert.ToString(primary.Content),CultureInfo.CurrentUICulture,primary.FlowDirection,
                new Typeface(primary.FontFamily,primary.FontStyle,primary.FontWeight,primary.FontStretch),primary.FontSize,Accent,dpi).WidthIncludingTrailingWhitespace;
            double inner=Find<Grid>("Shell").ActualWidth-36-SystemParameters.VerticalScrollBarWidth;
            inlineAction=titleWidth+actionWidth+primary.Padding.Left+primary.Padding.Right+17<=inner;
        }
        Grid.SetColumn(primary,inlineAction?1:0);Grid.SetRow(primary,inlineAction?0:1);
        primary.MinHeight=phone?40:35;primary.Margin=inlineAction?new Thickness(8,0,0,0):new Thickness(0,10,0,0);
        primary.VerticalAlignment=VerticalAlignment.Center;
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
                var b=new Button {Background=Brushes.Transparent,BorderBrush=Brushes.Transparent,MinHeight=44,
                    Padding=new Thickness(2,5,2,5),HorizontalContentAlignment=HorizontalAlignment.Stretch};
                b.Click+=(s,e)=>EditWornMark(slot);
                var stack=new DockPanel{HorizontalAlignment=HorizontalAlignment.Center};
                var icon=new Image{Height=28,Width=28,Margin=new Thickness(0,0,5,0),Stretch=Stretch.Uniform};
                if(id==0){
                    var plus=Label("+",16);plus.Margin=new Thickness(0,0,5,0);plus.Foreground=Accent;plus.VerticalAlignment=VerticalAlignment.Center;
                    DockPanel.SetDock(plus,Dock.Left);stack.Children.Add(plus);
                } else {DockPanel.SetDock(icon,Dock.Left);stack.Children.Add(icon);DisplayImage("mark",id,icon,null,page.Token,true);}
                string caption=id==0?"刻印 "+(slot+1):battles.Marks[id].Name;
                var label=Label(caption,12);label.VerticalAlignment=VerticalAlignment.Center;label.TextWrapping=TextWrapping.NoWrap;
                label.TextTrimming=TextTrimming.CharacterEllipsis;label.Foreground=id==0?Accent:Ink;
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
            line.Margin=new Thickness(0,1,12,8);
            Grid.SetColumn(line,i%2);Grid.SetRow(line,i/2);if(i==4)Grid.SetColumnSpan(line,2);grid.Children.Add(line);
        }
        overview.Children.Add(grid);
        overview.Children.Add(new Border{Height=1,Background=Divider,Margin=new Thickness(0,12,0,8)});
    }
}
