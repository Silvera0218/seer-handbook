using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public sealed class CacheWindow : Window {
    readonly ArtImages art;
    readonly OriginalArtStore originals;
    readonly TextBlock previewInfo = new TextBlock(), originalInfo = new TextBlock();
    readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap };
    readonly Button refresh = new Button { Content = "刷新" };
    readonly Button clearPreview = new Button { Content = "清理预览" }, clearOriginals = new Button { Content = "清理原图" };
    bool busy, closed;

    public static void Open(Window owner, ArtImages art, OriginalArtStore originals) {
        var open = owner.OwnedWindows.OfType<CacheWindow>().FirstOrDefault();
        if (open != null) { if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal; open.Activate(); return; }
        new CacheWindow(owner, art, originals).Show();
    }

    CacheWindow(Window owner, ArtImages art, OriginalArtStore originals) {
        this.art = art; this.originals = originals;
        Owner = owner; Title = "图片缓存"; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = Math.Min(490, SystemParameters.WorkArea.Width); MinWidth = Math.Min(385, Width);
        MaxHeight = SystemParameters.WorkArea.Height; SizeToContent = SizeToContent.Height;
        FontFamily = owner.FontFamily; FontSize = 14; UseLayoutRounding = true;
        Resources.MergedDictionaries.Add(owner.Resources);
        Background = Handbook.Canvas; Foreground = Handbook.TextColor;

        var panel = new StackPanel { Margin = new Thickness(22,18,22,20) };
        var header = new DockPanel { Margin = new Thickness(0,0,0,14) };
        refresh.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(refresh, Dock.Right); header.Children.Add(refresh);
        header.Children.Add(new TextBlock { Text = "图片缓存", FontSize = 23, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(header);
        panel.Children.Add(Card("图鉴预览", previewInfo, clearPreview));
        panel.Children.Add(Card("精灵与皮肤原图", originalInfo, clearOriginals));
        status.Margin = new Thickness(2,5,2,0); status.FontSize = 13;
        panel.Children.Add(status);
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel };

        refresh.Click += async (s,e) => await Update(false, false);
        clearPreview.Click += async (s,e) => await ConfirmClear(false);
        clearOriginals.Click += async (s,e) => await ConfirmClear(true);
        Loaded += async (s,e) => await Update(false, false);
        Closed += (s,e) => closed = true;
        PreviewKeyDown += (s,e) => { if (e.Key == Key.Escape) Close(); };
    }

    static Border Card(string name, TextBlock info, Button clear) {
        var content = new DockPanel();
        clear.VerticalAlignment = VerticalAlignment.Center; clear.Margin = new Thickness(8,0,0,0);
        clear.Foreground = Brushes.Firebrick;
        AutomationProperties.SetName(clear, "清理" + name + "缓存");
        DockPanel.SetDock(clear, Dock.Right); content.Children.Add(clear);
        var labels = new StackPanel();
        labels.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, FontSize = 16 });
        info.Margin = new Thickness(0,4,0,0); info.FontSize = 13; info.TextWrapping = TextWrapping.Wrap;
        info.Foreground = Brushes.DimGray; labels.Children.Add(info); content.Children.Add(labels);
        return new Border { Child = content, Background = Brushes.White, BorderBrush = Handbook.Divider,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            Margin = new Thickness(0,0,0,10), Padding = new Thickness(15,13,15,13) };
    }

    async Task ConfirmClear(bool original) {
        if (busy) return;
        string confirm = original
            ? "清理已下载的精灵和皮肤原图？下次打开时会重新下载。你另存的图片会保留。"
            : "清理已下载的图鉴预览和内存中的预览？再次打开图片时会重新加载。";
        if (MessageBox.Show(this, confirm, "清理图片缓存", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes) await Update(true, original);
    }

    static string DiskText(ArtworkCacheUsage usage) {
        string disk = string.Format("磁盘  {0:N0} 个文件 · {1}", usage.Files, ArtworkCacheUsage.Size(usage.Bytes));
        return usage.ActiveRequests > 0 ? disk + "\n正在读取 " + usage.ActiveRequests + " 张" : disk;
    }

    static string Problem(ArtworkCacheUsage usage) {
        return "有 " + usage.Errors + " 项未能处理。" + usage.FirstError;
    }

    async Task Update(bool clear, bool original) {
        if (busy) return;
        busy = true; refresh.IsEnabled = clearPreview.IsEnabled = clearOriginals.IsEnabled = false;
        status.Text = clear ? "正在清理…" : "正在统计…";
        try {
            var removed = clear ? await Task.Run(() => original ? originals.ClearCache() : art.ClearCache()) : null;
            var preview = await Task.Run(() => art.Usage());
            var full = await Task.Run(() => originals.Usage());
            if (closed) return;
            previewInfo.Text = DiskText(preview) + string.Format("\n内存  {0:N0} 张 · 约 {1}", preview.MemoryImages,
                ArtworkCacheUsage.Size(preview.MemoryBytes));
            originalInfo.Text = DiskText(full);
            string message = removed == null ? "" : string.Format("已清理{0}，移除 {1:N0} 个文件，释放 {2} 磁盘空间。",
                original ? "精灵与皮肤原图缓存" : "图鉴预览缓存", removed.Files, ArtworkCacheUsage.Size(removed.Bytes));
            if (removed != null && removed.Errors > 0) message += " " + Problem(removed);
            if (preview.Errors > 0) message += " 预览缓存" + Problem(preview);
            if (full.Errors > 0) message += " 原图缓存" + Problem(full);
            status.Text = message.Trim();
            clearPreview.IsEnabled = preview.Files > 0 || preview.MemoryImages > 0 || preview.ActiveRequests > 0 || preview.Errors > 0;
            clearOriginals.IsEnabled = full.Files > 0 || full.ActiveRequests > 0 || full.Errors > 0;
        } catch (Exception ex) {
            if (!closed) status.Text = "无法读取图片缓存。" + ex.Message;
        } finally {
            busy = false; if (!closed) refresh.IsEnabled = true;
        }
    }
}
