using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public sealed class OriginalArtWindow : Window {
    readonly OriginalArtStore store;
    readonly int artId;
    readonly string artName;
    readonly string[] kinds;
    readonly ComboBox variant=new ComboBox{MinWidth=108,Padding=new Thickness(8,4,8,4)};
    readonly Image picture=new Image{SnapsToDevicePixels=true};
    readonly ScrollViewer canvas=new ScrollViewer{HorizontalContentAlignment=HorizontalAlignment.Center,
        VerticalContentAlignment=VerticalAlignment.Center,CanContentScroll=false};
    readonly TextBlock info=new TextBlock{VerticalAlignment=VerticalAlignment.Center};
    readonly TextBlock status=new TextBlock{HorizontalAlignment=HorizontalAlignment.Center};
    readonly Button retry=new Button{Content="重试",Margin=new Thickness(0,10,0,0)};
    readonly Button fit=new Button{Content="适应窗口"}, native=new Button{Content="100%"}, save=new Button{Content="保存原图"};
    OriginalArtwork current;
    CancellationTokenSource loading;
    bool nativeSize;

    public OriginalArtWindow(Window owner,OriginalArtStore store,int artId,string artName,string selected,OriginalArtwork initial) {
        this.store=store;this.artId=artId;this.artName=artName;
        Owner=owner;Title=artName+" · 原图";WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Width=Math.Min(980,SystemParameters.WorkArea.Width);Height=Math.Min(800,SystemParameters.WorkArea.Height);
        MinWidth=Math.Min(520,Width);MinHeight=Math.Min(340,Height);
        FontFamily=owner.FontFamily;FontSize=14;UseLayoutRounding=true;
        Resources.MergedDictionaries.Add(owner.Resources);
        Background=Handbook.Canvas; Foreground=Handbook.TextColor;
        var root=new DockPanel();
        var top=new DockPanel{Margin=new Thickness(20,13,20,13)};
        DockPanel.SetDock(variant,Dock.Right);top.Children.Add(variant);
        top.Children.Add(new TextBlock{Text=artName,FontSize=19,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
        var topBar=new Border{Background=Brushes.White,BorderBrush=Handbook.Divider,BorderThickness=new Thickness(0,0,0,1),Child=top};
        DockPanel.SetDock(topBar,Dock.Top);root.Children.Add(topBar);
        var bottom=new DockPanel{Margin=new Thickness(15,10,15,10)};
        var controls=new StackPanel{Orientation=Orientation.Horizontal};
        foreach(var b in new[]{fit,native,save}) {b.Margin=new Thickness(6,0,0,0);controls.Children.Add(b);}
        save.Foreground=Brushes.White;save.Background=Handbook.Accent;
        AutomationProperties.SetName(native,"原始尺寸 100%");
        native.ToolTip="以屏幕像素显示原始尺寸";
        DockPanel.SetDock(controls,Dock.Right);bottom.Children.Add(controls);bottom.Children.Add(info);
        var bar=new Border{Background=Brushes.White,BorderBrush=Handbook.Divider,BorderThickness=new Thickness(0,1,0,0),Child=bottom};
        DockPanel.SetDock(bar,Dock.Bottom);root.Children.Add(bar);
        var stage=new Grid{Background=Handbook.Canvas};canvas.Content=picture;stage.Children.Add(canvas);
        var notice=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        notice.Children.Add(status);notice.Children.Add(retry);stage.Children.Add(notice);
        root.Children.Add(stage);Content=root;
        kinds=store.Variants(artId).ToArray();
        variant.ItemsSource=kinds.Select(kind=>store.VariantLabel(kind,artId)).ToArray();
        variant.SelectedIndex=Array.IndexOf(kinds,selected);
        if(variant.SelectedIndex<0 && kinds.Length>0) variant.SelectedIndex=0;
        AutomationProperties.SetName(variant,"原图类型");
        variant.SelectionChanged+=(s,e)=>LoadVariant(null);
        retry.Click+=(s,e)=>LoadVariant(null);
        fit.Click+=(s,e)=>SetScale(false);native.Click+=(s,e)=>SetScale(true);
        save.Click+=(s,e)=>SaveOriginal();
        PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape) Close();};
        Closed+=(s,e)=>{if(loading!=null){loading.Cancel();loading.Dispose();}};
        Loaded+=(s,e)=>LoadVariant(initial);
    }

    async void LoadVariant(OriginalArtwork initial) {
        if(loading!=null){loading.Cancel();loading.Dispose();}
        loading=new CancellationTokenSource();var token=loading.Token;
        current=null;picture.Source=null;info.Text="";
        fit.IsEnabled=native.IsEnabled=save.IsEnabled=false;
        retry.Visibility=Visibility.Collapsed;status.Text="正在读取原图…";
        if(variant.SelectedIndex<0){status.Text="暂无原图";return;}
        try {
            var item=initial??await store.LoadAsync(kinds[variant.SelectedIndex],artId,token);
            token.ThrowIfCancellationRequested();
            current=item;picture.Source=item.Bitmap;status.Text="";
            info.Text=string.Format("{0} × {1}  ·  {2}",item.Bitmap.PixelWidth,item.Bitmap.PixelHeight,
                item.Extension.TrimStart('.').ToUpperInvariant());
            save.IsEnabled=true;SetScale(false);
        } catch(OperationCanceledException) {}
        catch(Exception) {if(!token.IsCancellationRequested) {status.Text="原图暂时无法读取";retry.Visibility=Visibility.Visible;}}
    }

    void SetScale(bool nativePixels) {
        if(current==null)return;
        nativeSize=nativePixels;
        fit.IsEnabled=nativeSize;native.IsEnabled=!nativeSize;
        var bars=nativeSize?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
        canvas.HorizontalScrollBarVisibility=bars;canvas.VerticalScrollBarVisibility=bars;
        var source=PresentationSource.FromVisual(this);
        Matrix transform=source!=null && source.CompositionTarget!=null?source.CompositionTarget.TransformToDevice:Matrix.Identity;
        picture.Width=nativeSize?current.Bitmap.PixelWidth/transform.M11:double.NaN;
        picture.Height=nativeSize?current.Bitmap.PixelHeight/transform.M22:double.NaN;
        picture.Stretch=nativeSize?Stretch.Fill:Stretch.Uniform;
        picture.StretchDirection=nativeSize?System.Windows.Controls.StretchDirection.Both:System.Windows.Controls.StretchDirection.DownOnly;
        RenderOptions.SetBitmapScalingMode(picture,nativeSize?BitmapScalingMode.NearestNeighbor:BitmapScalingMode.HighQuality);
        canvas.ScrollToHome();
    }

    void SaveOriginal() {
        if(current==null || variant.SelectedIndex<0)return;
        string ext=current.Extension.TrimStart('.');
        var name=string.Concat(artName.Select(c=>Array.IndexOf(Path.GetInvalidFileNameChars(),c)>=0?'_':c));
        var dialog=new SaveFileDialog{Title="保存原图",FileName=name+"-"+store.VariantLabel(kinds[variant.SelectedIndex],artId),
            Filter=ext.ToUpperInvariant()+" 图片|*."+ext,DefaultExt=current.Extension,AddExtension=true};
        if(dialog.ShowDialog(this)!=true)return;
        try {current.SaveCopy(dialog.FileName);}
        catch(IOException err) {MessageBox.Show(this,err.Message,"无法保存原图");}
        catch(UnauthorizedAccessException err) {MessageBox.Show(this,err.Message,"无法保存原图");}
    }
}
