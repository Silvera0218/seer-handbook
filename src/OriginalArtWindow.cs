using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
        VerticalContentAlignment=VerticalAlignment.Center,CanContentScroll=false,Focusable=true,FocusVisualStyle=null};
    readonly TextBlock info=new TextBlock{VerticalAlignment=VerticalAlignment.Center};
    readonly TextBlock status=new TextBlock{HorizontalAlignment=HorizontalAlignment.Center};
    readonly Button retry=new Button{Content="重试",Margin=new Thickness(0,10,0,0)};
    readonly Button fit=new Button{Content="适应窗口"}, native=new Button{Content="100%"}, save=new Button{Content="保存原图"};
    readonly Button back=new Button{Content="‹  返回",FontWeight=FontWeights.SemiBold,MinHeight=44,Padding=new Thickness(5,4,9,4),Background=Brushes.Transparent};
    readonly Grid header=new Grid(), footer=new Grid(), stage=new Grid();
    readonly Border topBar=new Border(), bottomBar=new Border();
    readonly StackPanel notice=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    readonly UniformGrid actions=new UniformGrid{Rows=1,Columns=3};
    readonly Brush matte=new SolidColorBrush(Color.FromRgb(237,241,244));
    OriginalArtwork current;
    CancellationTokenSource loading;
    bool nativeSize, toolsVisible=true, pointerActive, pointerMoved;
    Point pointerStart;
    double panStartX,panStartY;
    TouchDevice touch;

    public OriginalArtWindow(Window owner,OriginalArtStore store,int artId,string artName,string selected,OriginalArtwork initial) {
        this.store=store;this.artId=artId;this.artName=artName;
        Owner=owner;Title=artName+" · 原图";WindowStartupLocation=WindowStartupLocation.CenterOwner;
        bool narrow=owner.ActualWidth>0 && owner.ActualWidth<760;
        Width=Math.Min(narrow?owner.ActualWidth:980,SystemParameters.WorkArea.Width);
        Height=Math.Min(narrow?owner.ActualHeight:800,SystemParameters.WorkArea.Height);
        MinWidth=Math.Min(300,Width);MinHeight=Math.Min(320,Height);
        FontFamily=owner.FontFamily;FontSize=14;UseLayoutRounding=true;
        Resources.MergedDictionaries.Add(owner.Resources);
        Background=Handbook.Canvas; Foreground=Handbook.TextColor;
        var root=new DockPanel();
        header.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        AutomationProperties.SetName(back,"返回详情");back.Click+=(s,e)=>Close();header.Children.Add(back);
        var title=new TextBlock{Text=artName,FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(8,0,7,0),
            TextTrimming=TextTrimming.CharacterEllipsis,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        Grid.SetColumn(title,1);header.Children.Add(title);
        footer.ColumnDefinitions.Add(new ColumnDefinition());footer.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        footer.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});footer.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        topBar.Child=header;bottomBar.Child=footer;
        topBar.BorderThickness=new Thickness(0,0,0,1);bottomBar.BorderThickness=new Thickness(0,1,0,0);
        foreach(var bar in new[]{topBar,bottomBar}){bar.Background=Brushes.White;bar.BorderBrush=Handbook.Divider;}
        DockPanel.SetDock(topBar,Dock.Top);root.Children.Add(topBar);DockPanel.SetDock(bottomBar,Dock.Bottom);root.Children.Add(bottomBar);
        foreach(var b in new[]{fit,native,save}) {b.MinHeight=40;b.Padding=new Thickness(6,4,6,4);b.Margin=new Thickness(2,0,2,0);actions.Children.Add(b);}
        save.Foreground=Brushes.White;save.Background=Handbook.Accent;
        info.Foreground=new SolidColorBrush(Color.FromRgb(85,92,102));info.FontSize=13;
        footer.Children.Add(info);footer.Children.Add(actions);
        variant.MinHeight=36;variant.VerticalContentAlignment=VerticalAlignment.Center;
        AutomationProperties.SetName(native,"原始尺寸 100%");AutomationProperties.SetName(canvas,"原图，点按显示或隐藏工具");
        native.ToolTip="以屏幕像素显示原始尺寸";
        stage.Background=matte;canvas.Background=Brushes.Transparent;canvas.Content=picture;stage.Children.Add(canvas);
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
        SizeChanged+=(s,e)=>ArrangeTools();ArrangeTools();ConnectGestures();
        PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape && !variant.IsDropDownOpen || e.Key==Key.BrowserBack ||
                (e.Key==Key.System && e.SystemKey==Key.Left && Keyboard.Modifiers==ModifierKeys.Alt)){e.Handled=true;Close();}
            else if(e.Key==Key.Space && (canvas.IsKeyboardFocusWithin || !toolsVisible) && current!=null){e.Handled=true;SetToolsVisible(!toolsVisible);}
        };
        Closed+=(s,e)=>{if(loading!=null){loading.Cancel();loading.Dispose();}};
        Loaded+=(s,e)=>LoadVariant(initial);
    }

    void ArrangeTools() {
        bool narrow=(ActualWidth>0?ActualWidth:Width)<640;
        header.Margin=narrow?new Thickness(10,2,16,2):new Thickness(16,5,20,5);
        header.ColumnDefinitions[0].Width=header.ColumnDefinitions[2].Width=narrow?new GridLength(57):GridLength.Auto;
        footer.Margin=narrow?new Thickness(12,7,12,8):new Thickness(18,9,18,9);
        var host=narrow?footer:header;
        if(variant.Parent!=host){var old=variant.Parent as Panel;if(old!=null)old.Children.Remove(variant);host.Children.Add(variant);}
        Grid.SetColumn(variant,narrow?0:2);variant.HorizontalAlignment=HorizontalAlignment.Left;
        info.HorizontalAlignment=narrow?HorizontalAlignment.Right:HorizontalAlignment.Left;Grid.SetColumn(info,narrow?1:0);
        Grid.SetColumn(actions,narrow?0:1);Grid.SetColumnSpan(actions,narrow?2:1);Grid.SetRow(actions,narrow?1:0);
        actions.Margin=new Thickness(0,narrow?7:0,0,0);actions.MinWidth=narrow?0:263;
    }

    void SetToolsVisible(bool show) {
        if(toolsVisible==show)return;
        double x=canvas.HorizontalOffset+canvas.ViewportWidth/2, y=canvas.VerticalOffset+canvas.ViewportHeight/2;
        toolsVisible=show;topBar.Visibility=bottomBar.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        if(!show)canvas.Focus();
        if(nativeSize){UpdateLayout();canvas.ScrollToHorizontalOffset(x-canvas.ViewportWidth/2);canvas.ScrollToVerticalOffset(y-canvas.ViewportHeight/2);}
    }

    static bool IsScrollbar(DependencyObject element) {
        for(var visual=element as Visual;visual!=null;visual=VisualTreeHelper.GetParent(visual) as Visual)
            if(visual is ScrollBar)return true;
        return false;
    }
    void BeginPointer(Point point) {
        pointerStart=point;panStartX=canvas.HorizontalOffset;panStartY=canvas.VerticalOffset;
        pointerActive=true;pointerMoved=false;
    }
    void MovePointer(Point point) {
        if(!pointerActive)return;
        var delta=point-pointerStart;
        if(!pointerMoved && Math.Abs(delta.X)<Math.Max(6,SystemParameters.MinimumHorizontalDragDistance) &&
                Math.Abs(delta.Y)<Math.Max(6,SystemParameters.MinimumVerticalDragDistance))return;
        pointerMoved=true;
        if(nativeSize){canvas.ScrollToHorizontalOffset(panStartX-delta.X);canvas.ScrollToVerticalOffset(panStartY-delta.Y);}
    }
    void EndPointer(Point point) {
        if(!pointerActive)return;
        MovePointer(point);pointerActive=false;
        if(!pointerMoved && current!=null)SetToolsVisible(!toolsVisible);
    }
    void ConnectGestures() {
        canvas.PreviewMouseLeftButtonDown+=(s,e)=>{
            if(touch!=null || current==null || IsScrollbar(e.OriginalSource as DependencyObject))return;
            BeginPointer(e.GetPosition(canvas));canvas.Focus();
            if(e.LeftButton==MouseButtonState.Pressed)canvas.CaptureMouse();
            e.Handled=true;
        };
        canvas.PreviewMouseMove+=(s,e)=>{if(touch==null && pointerActive){MovePointer(e.GetPosition(canvas));e.Handled=true;}};
        canvas.PreviewMouseLeftButtonUp+=(s,e)=>{
            if(touch!=null || !pointerActive)return;
            EndPointer(e.GetPosition(canvas));if(canvas.IsMouseCaptured)canvas.ReleaseMouseCapture();e.Handled=true;
        };
        canvas.LostMouseCapture+=(s,e)=>{if(touch==null)pointerActive=false;};
        canvas.PreviewMouseWheel+=(s,e)=>{pointerActive=false;if(canvas.IsMouseCaptured)canvas.ReleaseMouseCapture();};
        canvas.PreviewTouchDown+=(s,e)=>{
            if(current==null || IsScrollbar(e.OriginalSource as DependencyObject))return;
            e.Handled=true;
            if(touch!=null){pointerMoved=true;return;}
            touch=e.TouchDevice;BeginPointer(e.GetTouchPoint(canvas).Position);touch.Capture(canvas);
        };
        canvas.PreviewTouchMove+=(s,e)=>{if(e.TouchDevice==touch){MovePointer(e.GetTouchPoint(canvas).Position);e.Handled=true;}};
        canvas.PreviewTouchUp+=(s,e)=>{
            if(e.TouchDevice!=touch)return;
            EndPointer(e.GetTouchPoint(canvas).Position);touch=null;e.TouchDevice.Capture(null);e.Handled=true;
        };
        canvas.LostTouchCapture+=(s,e)=>{if(e.TouchDevice==touch){touch=null;pointerActive=false;}};
    }

    async void LoadVariant(OriginalArtwork initial) {
        if(loading!=null){loading.Cancel();loading.Dispose();}
        loading=new CancellationTokenSource();var token=loading.Token;
        current=null;picture.Source=null;info.Text="";notice.Visibility=Visibility.Visible;
        fit.IsEnabled=native.IsEnabled=save.IsEnabled=false;
        retry.Visibility=Visibility.Collapsed;status.Text="正在读取原图…";
        if(variant.SelectedIndex<0){status.Text="暂无原图";return;}
        try {
            var item=initial??await store.LoadAsync(kinds[variant.SelectedIndex],artId,token);
            token.ThrowIfCancellationRequested();
            current=item;picture.Source=item.Bitmap;status.Text="";notice.Visibility=Visibility.Collapsed;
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
