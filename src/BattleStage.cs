using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

internal sealed class BattleStage : Grid, IDisposable
{
    readonly StageFighter ally, enemy;
    readonly TextBlock phase, number;
    readonly Grid heads, actors;
    readonly Border emblem;
    internal event Action<bool> Pick;

    internal BattleStage(ArtImages art,OriginalArtStore originals)
    {
        ClipToBounds=true;
        Background=BattleHud.Ocean;
        ally=new StageFighter(false,art,originals,()=>RaisePick(false));
        enemy=new StageFighter(true,art,originals,()=>RaisePick(true));
        actors=BattleUI.Columns(-1,-1);
        BattleUI.Place(actors,ally.Actor,0);BattleUI.Place(actors,enemy.Actor,1);
        Children.Add(actors);
        heads=BattleUI.Columns(-1,0,-1);heads.VerticalAlignment=VerticalAlignment.Top;
        BattleUI.Place(heads,ally.Hud,0);BattleUI.Place(heads,enemy.Hud,2);
        var center=new Grid();
        var label=new StackPanel {VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,5,0,0)};
        phase=BattleHud.Text("",11,BattleHud.OnLakeMuted);
        number=BattleHud.Text("",21,BattleHud.OnLake);
        number.FontWeight=FontWeights.Bold;
        foreach(var t in new[]{phase,number}) {t.TextAlignment=TextAlignment.Center;label.Children.Add(t);}
        center.Children.Add(label);
        emblem=new Border {Child=center,Width=105,Height=70,VerticalAlignment=VerticalAlignment.Top};
        BattleUI.Place(heads,emblem,1);Children.Add(heads);
        SizeChanged+=(s,e)=>ArrangeStage(ActualWidth);
        ArrangeStage(1000);
    }
    void RaisePick(bool opponent) { if(Pick!=null)Pick(opponent); }
    internal Image BodyArt(bool opponent) {return (opponent?enemy:ally).Figure;}
    void ArrangeStage(double width)
    {
        bool narrow=width<630;
        heads.Margin=new Thickness(narrow?10:24,5,narrow?10:24,0);
        emblem.Width=narrow?52:105;emblem.Height=narrow?52:70;
        number.FontSize=narrow?16:21;
        actors.Margin=new Thickness(narrow?8:Math.Min(110,width*.07),narrow?51:65,narrow?8:Math.Min(110,width*.07),narrow?5:8);
        ally.Compact(narrow);enemy.Compact(narrow);
    }
    internal void Render(BattlePet a,BattleBuild aBuild,int aHp,int aMax,int aShield,int aBarrier,
        BattlePet b,BattleBuild bBuild,int bHp,int bMax,int bShield,int bBarrier,
        string label,string value,int page,bool opponentSelected)
    {
        phase.Text=label;number.Text=value;
        actors.Visibility=page==1?Visibility.Collapsed:Visibility.Visible;
        ally.Render(a,aBuild.Level,aHp,aMax,aShield,aBarrier,page,!opponentSelected);
        enemy.Render(b,bBuild.Level,bHp,bMax,bShield,bBarrier,page,opponentSelected);
    }
    internal void HpChange(int allied,int opposing)
    { ally.ShowChange(allied);enemy.ShowChange(opposing); }
    public void Dispose() { ally.Dispose();enemy.Dispose(); }

    sealed class StageFighter : IDisposable
    {
        internal readonly Button Actor, Hud;
        readonly bool opponent;
        readonly ArtImages art;
        readonly OriginalArtStore originals;
        readonly Image figure=new Image{Stretch=Stretch.Uniform},portrait=new Image{Stretch=Stretch.UniformToFill},
            standby=new Image{Width=60,Height=60,Stretch=Stretch.Uniform},
            element=new Image{Width=20,Height=20,Margin=new Thickness(3,0,3,0)};
        readonly Border portraitFrame, statusPlate;
        readonly TextBlock name,level,side,hpText,guard;
        readonly TextBlock delta=BattleHud.Text("",20,BattleHud.Ink);
        readonly Grid bar;
        readonly ScaleTransform fraction=new ScaleTransform(1,1);
        readonly Brush sideColor;
        CancellationTokenSource load;
        int petId, previousHp=-1;
        internal Image Figure {get{return figure;}}
        bool compact,summary;
        double previousFraction=1;

        internal StageFighter(bool opponent,ArtImages art,OriginalArtStore originals,Action pick)
        {
            this.opponent=opponent;this.art=art;this.originals=originals;
            sideColor=opponent?BattleHud.Sand:BattleHud.Ice;
            Actor=HitTarget(pick);Actor.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            Actor.VerticalContentAlignment=VerticalAlignment.Stretch;
            RenderOptions.SetBitmapScalingMode(figure,BitmapScalingMode.HighQuality);
            figure.RenderTransformOrigin=new Point(.5,.5);
            if(!opponent)figure.RenderTransform=new ScaleTransform(-1,1);
            var artLayers=new Grid();
            artLayers.Children.Add(standby);artLayers.Children.Add(figure);
            delta.Opacity=0;delta.FontWeight=FontWeights.Bold;
            delta.HorizontalAlignment=opponent?HorizontalAlignment.Left:HorizontalAlignment.Right;
            delta.VerticalAlignment=VerticalAlignment.Center;delta.Margin=new Thickness(12,0,12,0);
            delta.Effect=new System.Windows.Media.Effects.DropShadowEffect {BlurRadius=4,ShadowDepth=1,Opacity=.9};
            artLayers.Children.Add(delta);Actor.Content=artLayers;
            Hud=HitTarget(pick);Hud.MaxWidth=435;
            Hud.HorizontalAlignment=opponent?HorizontalAlignment.Right:HorizontalAlignment.Left;
            Hud.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            Hud.VerticalAlignment=VerticalAlignment.Top;
            var layout=BattleUI.Columns(opponent?-1:0,opponent?0:-1);
            portraitFrame=new Border {Width=49,Height=49,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,4,0,0),
                BorderBrush=BattleHud.LakeRule,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Child=portrait};
            BattleUI.Place(layout,portraitFrame,opponent?1:0);
            var lines=new StackPanel {Margin=new Thickness(6,2,6,0)};
            var top=new StackPanel {Orientation=Orientation.Horizontal};
            side=BattleHud.Text(opponent?"对方":"我方",11,sideColor);
            side.FontWeight=FontWeights.SemiBold;
            level=BattleHud.Text("",11,BattleHud.OnLakeMuted);level.Margin=new Thickness(7,0,0,0);
            top.Children.Add(side);top.Children.Add(level);
            var nameRow=new DockPanel();
            DockPanel.SetDock(element,opponent?Dock.Right:Dock.Left);nameRow.Children.Add(element);
            name=BattleHud.Text("",17,BattleHud.OnLake);name.FontWeight=FontWeights.Bold;
            name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;
            name.TextAlignment=opponent?TextAlignment.Right:TextAlignment.Left;
            nameRow.Children.Add(name);
            top.HorizontalAlignment=opponent?HorizontalAlignment.Right:HorizontalAlignment.Left;
            lines.Children.Add(top);lines.Children.Add(nameRow);
            bar=new Grid {Height=9,Margin=new Thickness(0,3,0,1),ClipToBounds=true,
                Background=BattleHud.LakeRule};
            var meter=new Border {Background=sideColor,RenderTransformOrigin=new Point(opponent?1:0,.5),RenderTransform=fraction};
            bar.Children.Add(meter);lines.Children.Add(bar);
            var values=new DockPanel();
            hpText=BattleHud.Text("",11,BattleHud.OnLake);hpText.FontWeight=FontWeights.SemiBold;
            guard=BattleHud.Text("",11,sideColor);guard.TextAlignment=opponent?TextAlignment.Left:TextAlignment.Right;
            DockPanel.SetDock(hpText,opponent?Dock.Right:Dock.Left);values.Children.Add(hpText);values.Children.Add(guard);
            lines.Children.Add(values);BattleUI.Place(layout,lines,opponent?0:1);
            statusPlate=new Border {Background=Brushes.Transparent,Padding=new Thickness(5,2,5,3),Child=layout,
                BorderThickness=new Thickness(0)};
            Hud.Content=statusPlate;
        }
        static Button HitTarget(Action pick)
        {
            var b=new Button {Padding=new Thickness(0),Background=Brushes.Transparent,BorderThickness=new Thickness(0),
                Cursor=Cursors.Hand,Style=null};
            var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
            var surface=new FrameworkElementFactory(typeof(Border));
            surface.SetValue(Border.BackgroundProperty,Brushes.Transparent);surface.AppendChild(presenter);
            b.Template=new ControlTemplate(typeof(Button)){VisualTree=surface};
            b.Click+=(s,e)=>pick();
            return b;
        }
        internal void Compact(bool narrow)
        {
            compact=narrow;
            portraitFrame.Visibility=narrow && !summary?Visibility.Collapsed:Visibility.Visible;
            portraitFrame.Width=portraitFrame.Height=narrow?31:49;
            element.Width=element.Height=narrow?15:20;name.FontSize=narrow?13:17;
            Hud.MinWidth=0;
            Hud.Width=double.NaN;Hud.HorizontalAlignment=HorizontalAlignment.Stretch;
            bar.Height=narrow?6:9;
        }
        internal void ShowChange(int amount)
        {
            if(amount==0 || !SystemParameters.ClientAreaAnimation)return;
            delta.Text=amount>0?"+"+amount:"−"+Math.Abs(amount);
            delta.Foreground=amount>0?BattleHud.Ice:BattleHud.Sand;
            var fade=new DoubleAnimationUsingKeyFrames {FillBehavior=FillBehavior.Stop};
            fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(420))));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(750))));
            delta.BeginAnimation(UIElement.OpacityProperty,fade);
        }
        internal void Render(BattlePet pet,int lv,int hp,int max,int shield,int barrier,int page,bool selected)
        {
            summary=page==1;
            portraitFrame.Visibility=compact && !summary?Visibility.Collapsed:Visibility.Visible;
            bool newPet=petId!=pet.Id;
            if(newPet)
            {
                petId=pet.Id;name.Text=pet.Name;
                element.Source=art==null?null:art.TypeIcon(pet.Type);
                portrait.Source=art==null?null:art.PetPortrait(originals,petId);
                standby.Source=portrait.Source;
                LoadFigure(petId);
            }
            level.Text="Lv."+lv;
            hpText.Text=hp+" / "+max;
            AutomationProperties.SetName(bar,pet.Name+"体力 "+hp+" / "+max);
            guard.Text=(shield>0?"护盾 "+shield+" ":"")+(barrier>0?"护罩 "+barrier:"");
            double f=max<=0?0:Math.Max(0,Math.Min(1,(double)hp/max));
            if(newPet || hp!=previousHp || f!=previousFraction)
            {
                double old=fraction.ScaleX;
                fraction.BeginAnimation(ScaleTransform.ScaleXProperty,null);
                fraction.ScaleX=f;
                if(!newPet && SystemParameters.ClientAreaAnimation && Math.Abs(old-f)>.001)
                    fraction.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(old,f,TimeSpan.FromMilliseconds(160)) {FillBehavior=FillBehavior.Stop});
                previousHp=hp;previousFraction=f;
            }
            side.Foreground=page<2 && !selected?BattleHud.OnLakeMuted:sideColor;
            string action=page==0?"更换精灵":page==1?"选择出招":"";
            foreach(var b in new[]{Actor,Hud})
            {
                b.IsHitTestVisible=b.Focusable=page<2;
                AutomationProperties.SetName(b,(opponent?"对方":"我方")+pet.Name+(action.Length>0?" · "+action:""));
                b.ToolTip=action.Length>0?action:null;
            }
            figure.Opacity=hp>0?1:.38;
        }
        async void LoadFigure(int id)
        {
            if(load!=null)load.Cancel();
            var operation=new CancellationTokenSource();
            load=operation;
            var token=operation.Token;
            figure.Source=null;
            standby.Visibility=Visibility.Visible;
            try
            {
                if(originals!=null && originals.Variants(id).Contains("body"))
                {
                    var item=await originals.LoadAsync("body",id,token);
                    if(!token.IsCancellationRequested)figure.Source=item.Bitmap;
                }
                else if(art!=null && originals==null) await art.Show("body",id,figure,null,token);
            }
            catch(OperationCanceledException) {}
            catch(System.IO.IOException) {}
            catch(FormatException) {}
            catch(NotSupportedException) {}
            finally
            {
                if(load==operation){
                    load=null;
                    standby.Visibility=figure.Source==null?Visibility.Visible:Visibility.Collapsed;
                }
                operation.Dispose();
            }
        }
        public void Dispose() {if(load!=null)load.Cancel();}
    }
}
