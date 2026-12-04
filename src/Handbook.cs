using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Web.Script.Serialization;

public sealed class Entry {
    public string Id { get; set; }
    public string Title { get; set; }
    public string Info, Detail;
}

public class Handbook {
    static readonly Assembly Assembly = typeof(Handbook).Assembly;
    readonly ZipArchive archive = new ZipArchive(Assembly.GetManifestResourceStream("catalog.zip"));
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    readonly Window window;
    readonly ListBox categories, results;
    readonly TextBox search;
    List<Entry> records = new List<Entry>();
    string section;
    int selection;
    static readonly HttpClient images = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
    static readonly HashSet<string> headings = new HashSet<string> { "种族值","等级技能","额外技能","特殊技能","展示技能" };

    T Find<T>(string id) where T : FrameworkElement { return (T)window.FindName(id); }
    string Read(string file) {
        using (var stream = archive.GetEntry(file).Open())
        using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
    }
    public Handbook() {
        using (var stream = Assembly.GetManifestResourceStream("Main.xaml"))
            window = (Window)XamlReader.Load(stream);
        categories = Find<ListBox>("Categories");
        results = Find<ListBox>("Results");
        search = Find<TextBox>("Search");
        categories.ItemsSource = json.Deserialize<string[][]>(Read("index.json")).Select(r=>new Entry { Id=r[0], Title=r[1] }).ToList();
        categories.SelectionChanged += (s,e)=>LoadSection();
        results.SelectionChanged += (s,e)=>ShowEntry();
        search.TextChanged += (s,e)=>Filter();
        Find<Button>("Credits").Click += (s,e)=>MessageBox.Show(window, "Windows 图鉴数据来自《火火手册》APK。精灵头像使用赛尔号信息聚合页所引用的淘米资源。\n\n" + Read("credits.txt"), "数据来源与鸣谢");
        window.PreviewKeyDown += (s,e)=>{ if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control) { search.Focus(); search.SelectAll(); e.Handled=true; } };
        categories.SelectedIndex = 0;
    }
    void LoadSection() {
        var category = (Entry)categories.SelectedItem;
        if (category == null) return;
        section = category.Id;
        records = json.Deserialize<string[][]>(Read(section+".json")).Select(r=>new Entry {Id=r[0], Title=r[1], Info=r[2], Detail=r[3]}).ToList();
        Find<TextBlock>("Section").Text=category.Title;
        if (search.Text.Length==0) Filter(); else search.Clear();
    }
    void Filter() {
        string term=search.Text.Trim();
        var matches=records.Where(r=>r.Title.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0 || r.Id.Contains(term)).ToList();
        if(term.Length>0) matches=matches.OrderByDescending(r=>r.Id==term || r.Title==term).ToList();
        results.ItemsSource=matches;
        Find<TextBlock>("Count").Text=string.Format("{0:N0} 条记录",matches.Count);
        if(matches.Count>0) { results.SelectedIndex=0; results.ScrollIntoView(matches[0]); }
        else ShowEntry();
    }
    void ShowEntry() {
        int version=++selection;
        var item=results.SelectedItem as Entry;
        var panel=Find<StackPanel>("Body");
        var portrait=Find<Image>("Portrait");
        portrait.Source=null;
        portrait.Visibility=Visibility.Collapsed;
        panel.Children.Clear();
        Find<ScrollViewer>("Scroll").ScrollToTop();
        Find<TextBlock>("TitleText").Text=item==null?"没有匹配记录":item.Title;
        Find<TextBlock>("Number").Text=item==null?"":((Entry)categories.SelectedItem).Title+"   /   "+item.Id;
        Find<TextBlock>("Subtitle").Text=item==null?"换个名称或编号试试":item.Info;
        if(item==null) return;
        foreach(var line in item.Detail.Split('\n')) {
            bool heading=section=="pets" && headings.Contains(line);
            panel.Children.Add(new TextBlock { Text=line, TextWrapping=TextWrapping.Wrap, FontSize=heading?19:14, FontWeight=heading?FontWeights.Bold:FontWeights.Normal, Foreground=Brushes.DarkSlateGray, Margin=new Thickness(0,heading?16:4,0,3) });
        }
        if(section=="pets") LoadPortrait(item.Id,version,portrait);
    }
    static BitmapImage Decode(Stream stream) {
        var bitmap=new BitmapImage();
        bitmap.BeginInit(); bitmap.CacheOption=BitmapCacheOption.OnLoad; bitmap.StreamSource=stream; bitmap.EndInit();
        return bitmap;
    }
    async void LoadPortrait(string id,int version,Image portrait) {
        int number;
        if(!int.TryParse(id,out number) || number<0) return;
        try {
            BitmapImage bitmap;
            string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SeerHandbook","Portraits");
            string file=Path.Combine(dir,id+".png");
            if(id=="1") using(var stream=archive.GetEntry("1.png").Open()) using(var buffer=new MemoryStream()) { stream.CopyTo(buffer); buffer.Position=0; bitmap=Decode(buffer); }
            else if(File.Exists(file)) using(var stream=File.OpenRead(file)) bitmap=Decode(stream);
            else {
                await System.Threading.Tasks.Task.Delay(200);
                if(selection!=version) return;
                var bytes=await images.GetByteArrayAsync("https://newseer.61.com/web/monster/head/"+number+".png");
                using(var stream=new MemoryStream(bytes)) bitmap=Decode(stream);
                try { Directory.CreateDirectory(dir); File.WriteAllBytes(file,bytes); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
            if(selection==version) { portrait.Source=bitmap; portrait.Visibility=Visibility.Visible; }
        } catch(HttpRequestException) {} catch(System.Threading.Tasks.TaskCanceledException) {} catch(IOException) {} catch(NotSupportedException) {} catch(FileFormatException) {} catch(UnauthorizedAccessException) {}
    }
    [STAThread] public static void Main() {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var app=new Application();
        var handbook=new Handbook();
        app.Run(handbook.window);
    }
}

