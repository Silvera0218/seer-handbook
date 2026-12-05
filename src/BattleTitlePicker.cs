using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

internal sealed class BattleSetupTitleList : ListBox
{
    readonly ArtImages art;
    readonly int equipped;
    internal BattleSetupTitleList(ArtImages art,int equipped) { this.art=art;this.equipped=equipped; }

    protected override void PrepareContainerForItemOverride(DependencyObject element,object item)
    {
        base.PrepareContainerForItemOverride(element,item);
        var title=(BattleBonusChoice)item;
        var row=new DockPanel {Margin=new Thickness(3,2,3,2),LastChildFill=true};
        var icon=new BattleIcon(art,"title",32) {Margin=new Thickness(0,0,8,0)};
        if(title.TitleArtId>0)icon.SetItem("title",title.TitleArtId,"achieve",title.AchievementIconId);
        else icon.SetItem("achieve",title.AchievementIconId,null,0);
        DockPanel.SetDock(icon,Dock.Left);row.Children.Add(icon);
        var active=BattleHud.Text("",11,BattleHud.Accent);active.ClearValue(TextBlock.TextProperty);
        var badgeStyle=new Style(typeof(TextBlock));
        badgeStyle.Setters.Add(new Setter(TextBlock.TextProperty,title.Id==equipped?"已装备":""));
        var selecting=new DataTrigger {Binding=new Binding("IsSelected"){RelativeSource=
            new RelativeSource(RelativeSourceMode.FindAncestor,typeof(ListBoxItem),1)},Value=true};
        selecting.Setters.Add(new Setter(TextBlock.TextProperty,title.Id==equipped?"✓ 已装备":"✓ 试戴中"));
        badgeStyle.Triggers.Add(selecting);active.Style=badgeStyle;
        DockPanel.SetDock(active,Dock.Right);row.Children.Add(active);
        var label=BattleHud.Text(title.Name,13,BattleHud.Ink);
        label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;
        row.Children.Add(label);
        var container=(ListBoxItem)element;
        AutomationProperties.SetName(container,title.Name+(title.IsAbility?"，属性称号":"，纪念称号"));
        container.Content=row;
    }

    protected override void ClearContainerForItemOverride(DependencyObject element,object item)
    {
        ((ListBoxItem)element).Content=null;
        base.ClearContainerForItemOverride(element,item);
    }
}

internal sealed class BattleTitlePicker : Window
{
    readonly BattleSetupSkin skin;
    readonly bool staged;
    readonly int equipped;
    readonly BattleBonusChoice[] all;
    readonly Func<BattleBonusChoice,string> effectInBattle;
    readonly TextBox search;
    readonly ListBox list;
    readonly Button[] categories=new Button[3];
    readonly TextBlock name=BattleUI.Text("",22,BattleUI.Ink), achievement=BattleUI.Text("",15,BattleUI.Ink);
    readonly TextBlock effect=BattleUI.Text("",15,BattleUI.Ink), extra=BattleUI.Text("",12,BattleUI.Muted);
    readonly TextBlock achievementLabel=BattleUI.Text("对应成就",13,BattleUI.Muted);
    readonly TextBlock effectLabel=BattleUI.Text("属性称号效果",13,BattleUI.Accent), empty=BattleUI.Text("没有匹配的称号",14,BattleUI.Muted);
    readonly BattleIcon icon;
    readonly Button accept,remove;
    int section;
    bool pendingRemoval;
    internal int? Result {get;private set;}

    internal BattleTitlePicker(Window owner,IEnumerable<BattleBonusChoice> titles,int equipped,ArtImages art,
        Func<BattleBonusChoice,string> effectInBattle)
    {
        Owner=owner;this.equipped=equipped;this.effectInBattle=effectInBattle;
        all=titles.OrderByDescending(t=>t.Id==equipped).ThenBy(t=>t.Id).ToArray();
        Title="称号";WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Width=Math.Min(770,SystemParameters.WorkArea.Width);Height=Math.Min(552,SystemParameters.WorkArea.Height);
        MinWidth=Math.Min(365,Width);MinHeight=Math.Min(410,Height);
        skin=BattleSetupSkin.From(owner);
        staged=skin.UseCompactActions(owner);
        skin.Apply(this);
        skin.FitOwner(this);
        FontFamily=owner.FontFamily;Background=skin.Canvas;Foreground=skin.Ink;
        search=skin.Box("搜索称号名称或编号");
        name.Foreground=achievement.Foreground=effect.Foreground=skin.Ink;
        extra.Foreground=achievementLabel.Foreground=empty.Foreground=skin.Muted;
        effectLabel.Foreground=skin.Accent;
        list=skin.Hud?(ListBox)new BattleSetupTitleList(art,equipped):new ListBox();
        list.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        if(skin.Hud) {
            list.Style=TryFindResource(typeof(ListBox)) as Style;
            list.ItemContainerStyle=TryFindResource(typeof(ListBoxItem)) as Style;
            list.Background=skin.Surface;list.Foreground=skin.Ink;
        }
        var root=new DockPanel {Margin=new Thickness(14)};
        var footer=new DockPanel {Margin=new Thickness(0,10,0,0)};
        remove=skin.Button("卸下称号",ToggleRemoval,false);remove.IsEnabled=equipped>0;
        var cancel=skin.Button("取消",Close,false);
        accept=skin.Button("装备",Confirm,true);accept.IsDefault=true;
        if(staged) {
            remove.Visibility=equipped>0?Visibility.Visible:Visibility.Collapsed;
            footer.Children.Add(BattleSetupLayout.PickerActions(remove,cancel,accept,skin));
        }else{
            DockPanel.SetDock(remove,Dock.Left);footer.Children.Add(remove);
            var actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            actions.Children.Add(cancel);accept.Margin=new Thickness(6,0,0,0);actions.Children.Add(accept);
            footer.Children.Add(actions);
        }
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);

        var left=new DockPanel();
        var tabs=new UniformGrid {Rows=1,Margin=new Thickness(0,0,0,8)};
        string[] labels={"全部称号","纪念称号","属性称号"};
        for(int i=0;i<labels.Length;i++) {
            int choice=i;
            var b=skin.Button(labels[i],()=>{section=choice;Filter();},false);
            b.Margin=new Thickness(1);b.Padding=new Thickness(4,6,4,6);tabs.Children.Add(b);categories[i]=b;
        }
        DockPanel.SetDock(tabs,Dock.Top);left.Children.Add(tabs);
        var searchField=skin.Field("搜索称号",search);searchField.Margin=new Thickness(1,0,1,7);
        DockPanel.SetDock(searchField,Dock.Top);left.Children.Add(searchField);
        if(!skin.Hud)list.ItemTemplate=TitleRow(equipped,staged);
        VirtualizingPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
        AutomationProperties.SetName(list,"称号列表");
        var results=new Grid();results.Children.Add(list);empty.HorizontalAlignment=HorizontalAlignment.Center;
        empty.VerticalAlignment=VerticalAlignment.Center;results.Children.Add(empty);left.Children.Add(results);
        var details=new StackPanel();
        var header=new DockPanel {Margin=new Thickness(0,0,0,13)};
        icon=new BattleIcon(art,"achieve",65);icon.Margin=new Thickness(0,0,12,0);
        DockPanel.SetDock(icon,Dock.Left);header.Children.Add(icon);
        name.FontWeight=FontWeights.SemiBold;name.VerticalAlignment=VerticalAlignment.Center;header.Children.Add(name);
        details.Children.Add(header);
        details.Children.Add(achievementLabel);achievement.Margin=new Thickness(0,4,0,13);
        details.Children.Add(achievement);
        effectLabel.Margin=new Thickness(0,4,0,4);details.Children.Add(effectLabel);details.Children.Add(effect);
        extra.Margin=new Thickness(0,9,0,0);details.Children.Add(extra);
        var right=skin.Card(new ScrollViewer {Content=details,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var layout=BattleUI.Columns(-0.86,10,-1.16);
        layout.RowDefinitions.Add(new RowDefinition());layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(0)});
        BattleUI.Place(layout,left,0);BattleUI.Place(layout,right,2);
        layout.SizeChanged+=(s,e)=>{
            bool compact=layout.ActualWidth<590;
            layout.RowDefinitions[1].Height=new GridLength(compact?0.88:0,GridUnitType.Star);
            Grid.SetColumnSpan(left,compact?3:1);Grid.SetColumnSpan(right,compact?3:1);
            Grid.SetColumn(right,compact?0:2);Grid.SetRow(right,compact?1:0);
            right.Margin=compact?new Thickness(0,7,0,0):new Thickness(0);
        };
        root.Children.Add(layout);Content=root;
        search.TextChanged+=(s,e)=>Filter();list.SelectionChanged+=(s,e)=>{
            if(list.SelectedItem!=null)pendingRemoval=false;
            ShowDetails();
        };
        list.MouseDoubleClick+=(s,e)=>{if((e.OriginalSource as DependencyObject)!=null && ItemsControl.ContainerFromElement(list,(DependencyObject)e.OriginalSource)!=null)Confirm();};
        PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){Close();e.Handled=true;}};
        Loaded+=(s,e)=>search.Focus();Filter();
    }

    static DataTemplate TitleRow(int equipped,bool showPreview)
    {
        var row=new FrameworkElementFactory(typeof(DockPanel));
        row.SetValue(FrameworkElement.MarginProperty,new Thickness(4,5,4,5));
        var badge=new FrameworkElementFactory(typeof(TextBlock),"Equipped");
        badge.SetValue(DockPanel.DockProperty,Dock.Right);badge.SetValue(TextBlock.TextProperty,"✓");
        badge.SetValue(TextBlock.ForegroundProperty,BattleUI.Accent);badge.SetValue(UIElement.VisibilityProperty,Visibility.Collapsed);
        badge.SetValue(AutomationProperties.NameProperty,"已装备");row.AppendChild(badge);
        if(showPreview) {
            var preview=new FrameworkElementFactory(typeof(TextBlock),"Preview");
            preview.SetValue(DockPanel.DockProperty,Dock.Right);preview.SetValue(TextBlock.TextProperty,"✓ 试戴中");
            preview.SetValue(TextBlock.ForegroundProperty,BattleUI.Accent);preview.SetValue(UIElement.VisibilityProperty,Visibility.Collapsed);
            row.AppendChild(preview);
        }
        var arrow=new FrameworkElementFactory(typeof(TextBlock),"Ability");arrow.SetValue(DockPanel.DockProperty,Dock.Left);
        arrow.SetValue(TextBlock.TextProperty,"↑");arrow.SetValue(TextBlock.ForegroundProperty,BattleUI.Accent);
        arrow.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,5,0));arrow.SetValue(UIElement.VisibilityProperty,Visibility.Collapsed);row.AppendChild(arrow);
        var title=new FrameworkElementFactory(typeof(TextBlock));title.SetBinding(TextBlock.TextProperty,new Binding("Name"));title.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);row.AppendChild(title);
        var template=new DataTemplate{VisualTree=row};
        if(showPreview) {
            var choosing=new DataTrigger {Binding=new Binding("IsSelected"){RelativeSource=new RelativeSource(RelativeSourceMode.FindAncestor,typeof(ListBoxItem),1)},Value=true};
            choosing.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Visible,"Preview"));template.Triggers.Add(choosing);
        }
        var worn=new DataTrigger{Binding=new Binding("Id"),Value=equipped};
        worn.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Visible,"Equipped"));
        if(showPreview)worn.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Collapsed,"Preview"));
        template.Triggers.Add(worn);
        var active=new DataTrigger{Binding=new Binding("IsAbility"),Value=true};active.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Visible,"Ability"));template.Triggers.Add(active);
        return template;
    }

    void Filter()
    {
        var previous=list.SelectedItem as BattleBonusChoice;
        for(int i=0;i<categories.Length;i++) skin.Select(categories[i],i==section);
        string query=search.Text.Trim();
        var matches=all.Where(t=>(section==0 || t.IsAbility==(section==2)) &&
            (t.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 || t.Id.ToString().Contains(query))).ToList();
        list.ItemsSource=matches;
        list.SelectedItem=previous!=null && matches.Contains(previous)?previous:matches.FirstOrDefault();
        if(list.SelectedItem!=null)list.ScrollIntoView(list.SelectedItem);
        empty.Visibility=matches.Count==0?Visibility.Visible:Visibility.Collapsed;
        ShowDetails();
    }

    void ShowDetails()
    {
        var item=list.SelectedItem as BattleBonusChoice;
        accept.IsEnabled=pendingRemoval || item!=null;
        if(staged) {
            accept.Content=pendingRemoval?"确认卸下":item!=null && item.Id==equipped?"完成":"佩戴称号";
            accept.IsDefault=!pendingRemoval;
            remove.Content=pendingRemoval?"撤销卸下":"卸下";
        }
        if(pendingRemoval)item=all.FirstOrDefault(t=>t.Id==equipped);
        if(item!=null && item.TitleArtId>0)icon.SetItem("title",item.TitleArtId,"achieve",item.AchievementIconId);
        else icon.SetItem("achieve",item==null?0:item.AchievementIconId,null,0);
        name.Text=item==null?"":(pendingRemoval?"待卸下　":"")+item.Name;
        achievementLabel.Visibility=item==null?Visibility.Collapsed:Visibility.Visible;
        achievement.Text=item==null?"":string.IsNullOrWhiteSpace(item.Achievement)?"暂无成就说明":item.Achievement;
        effectLabel.Visibility=item!=null && item.IsAbility?Visibility.Visible:Visibility.Collapsed;
        effect.Text=item!=null && item.IsAbility?item.Description:"";
        extra.Text=item!=null && item.IsAbility?effectInBattle(item):"";
    }

    void ToggleRemoval()
    {
        if(!staged){Result=0;DialogResult=true;return;}
        pendingRemoval=!pendingRemoval;
        list.SelectedItem=pendingRemoval?null:all.FirstOrDefault(t=>t.Id==equipped && list.Items.Contains(t));
        ShowDetails();
    }

    void Confirm()
    {
        if(pendingRemoval){Result=0;DialogResult=true;return;}
        var selected=list.SelectedItem as BattleBonusChoice;
        if(selected!=null){
            if(!staged || selected.Id!=equipped)Result=selected.Id;
            DialogResult=true;
        }
    }
}
