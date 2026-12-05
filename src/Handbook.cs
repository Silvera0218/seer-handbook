using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public sealed class Entry {
    public string Id { get; set; }
    public string Title { get; set; }
    public string Info, Detail, Kind;
    public int ArtId;
    public int ElementId;
    public bool InBook;
    public bool HasArt { get { return !string.IsNullOrEmpty(Kind); } }
    public string Caption { get { return "#" + Id + (string.IsNullOrWhiteSpace(Info) ? "" : "   ·   " + Info); } }
}

public sealed partial class Handbook {
    readonly ZipArchive archive = new ZipArchive(typeof(Handbook).Assembly.GetManifestResourceStream("catalog.zip"));
    readonly JavaScriptSerializer json = new JavaScriptSerializer {MaxJsonLength=int.MaxValue};
    readonly Window window;
    readonly ListBox results, navigation, tabs;
    readonly TextBox search;
    readonly ComboBox filter;
    readonly StackPanel body;
    readonly ArtImages art;
    readonly OriginalArtStore originals;
    readonly Dictionary<int,PetElement> elements;
    int selectedElement;
    int clothCategory;
    MarkFilterState markOptions=new MarkFilterState();
    readonly EquipmentView equipment;
    readonly List<Entry> sections;
    readonly Dictionary<string,List<Entry>> catalogues = new Dictionary<string,List<Entry>>();
    readonly DispatcherTimer searchTimer = new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(140)};
    readonly Dictionary<string,string> lastIds = new Dictionary<string,string>();
    readonly Dictionary<string,string> lastQueries = new Dictionary<string,string>();
    CancellationTokenSource page = new CancellationTokenSource();
    List<Entry> records = new List<Entry>();
    string section;
    bool configuring;
    const string Pets="pets", Skins="pet_skin", Suits="cloth", Marks="MintMark";
    static readonly string[] primary = {Pets, Skins, Suits, Marks};
    static readonly string[] pageNames = {"精灵图鉴","皮肤图鉴","套装","刻印","资料库"};
    T Find<T>(string name) where T:class { return (T)window.FindName(name); }

    public Handbook() {
        // Construction can bind artwork before Application.Run starts its first message loop.
        if (!(SynchronizationContext.Current is DispatcherSynchronizationContext))
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        using (var stream=typeof(Handbook).Assembly.GetManifestResourceStream("Main.xaml")) window=(Window)XamlReader.Load(stream);
        window.Width=Math.Min(window.Width,SystemParameters.WorkArea.Width);
        window.Height=Math.Min(window.Height,SystemParameters.WorkArea.Height);
        HandbookTheme.Apply(window);
        results=Find<ListBox>("Results"); navigation=Find<ListBox>("Navigation"); tabs=Find<ListBox>("PageTabs");
        search=Find<TextBox>("Search"); filter=Find<ComboBox>("FilterChoice"); body=Find<StackPanel>("Body");
        sections=json.Deserialize<string[][]>(Read("index.json")).Select(r=>new Entry{Id=r[0],Title=r[1]}).ToList();
        LoadAppearances();
        art=new ArtImages(Embedded,Read("art-index.json"));
        elements=json.Deserialize<List<PetElement>>(Read("elements.json")).ToDictionary(e=>e.Id);
        originals=new OriginalArtStore(Read("skin-originals.json"));
        originals.AddManifest(Read("pet-originals.json"));
        foreach(var entry in archive.Entries.Where(e=>e.FullName.StartsWith("original/",StringComparison.Ordinal)))
            originals.AddBundled(entry.Name,Embedded(entry.FullName));
        equipment=new EquipmentView(Read,ShowImage,Go);
        results.Resources.Add("ThumbnailStyle",ThumbnailStyle());
        navigation.ItemsSource=pageNames;
        navigation.SelectionChanged+=(s,e)=>{if(!configuring) OpenDirectory(navigation.SelectedIndex,null,null);};
        results.SelectionChanged+=(s,e)=>{if(!configuring && (!PhoneLayout || phoneDetail)) ShowEntry();};
        tabs.SelectionChanged+=(s,e)=>{if(!configuring && section==Pets && Current!=null) ShowPetTab();};
        filter.SelectionChanged+=(s,e)=>{if(!configuring) ChangeFilter();};
        search.TextChanged+=(s,e)=>{
            Find<TextBlock>("Hint").Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Hidden;
            Find<Button>("Clear").Visibility=search.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
            if(!configuring) { searchTimer.Stop(); searchTimer.Start(); }
        };
        searchTimer.Tick+=(s,e)=>{searchTimer.Stop(); Filter(null);};
        Find<Button>("Clear").Click+=(s,e)=>{search.Clear(); search.Focus();};
        Find<Button>("Credits").Click+=(s,e)=>ShowCredits();
        Find<Button>("ArtCache").Click+=(s,e)=>CacheWindow.Open(window,art,originals);
        Find<Button>("Elements").Click+=(s,e)=>{
            var picker=new ElementPicker(window,elements.Values,art,selectedElement);
            if(picker.ShowDialog()==true){selectedElement=picker.Selected;RefreshElementButton();Filter(null);}
        };
        Find<Button>("MarkFilters").Click+=(s,e)=>{
            var selection=MarkFilterWindow.Pick(window,markOptions);
            if(selection!=null){markOptions=selection;RefreshMarkOptions();Filter(null);}
        };
        string[] clothButtons={"ClothAll","ClothAbility","ClothCosmetic"};
        for(int i=0;i<clothButtons.Length;i++) {
            int choice=i;
            Find<Button>(clothButtons[i]).Click+=(s,e)=>{clothCategory=choice;Filter(null);};
        }
        Find<Button>("PrimaryAction").Click+=(s,e)=>PrimaryAction();
        Find<Button>("Battle").Click+=(s,e)=>OpenBattle(false);
        Find<Button>("Zoom").Click+=(s,e)=>ZoomArt();
        InitializeDirectoryNavigation();
        window.Closing+=(s,e)=>{SaveEditor();page.Cancel();};
        navigation.SelectedIndex=0;
    }

    string Read(string name) {
        using (var stream=archive.GetEntry(name).Open()) using(var reader=new StreamReader(stream,Encoding.UTF8)) return reader.ReadToEnd();
    }
    byte[] Embedded(string name) {
        var file=archive.GetEntry(name);
        if (file==null) return null;
        using (var stream=file.Open()) using (var buffer=new MemoryStream()) {stream.CopyTo(buffer);return buffer.ToArray();}
    }
    Entry Current {get {return results.SelectedItem as Entry;}}
    void ShowCredits() {
        var panel=new StackPanel{Margin=new Thickness(20)};
        panel.Children.Add(Label("来源与鸣谢",23,true));
        var intro=Label("精灵资料取自《火火手册》和 SeerAPI 游戏配置。立绘、皮肤与装备美术来自赛尔号游戏资源。",14);
        intro.Foreground=Muted;intro.LineHeight=22;intro.Margin=new Thickness(0,7,0,16);panel.Children.Add(intro);
        var credits=Label(Read("credits.txt"),14);credits.LineHeight=23;
        panel.Children.Add(new Border{Background=Brushes.White,CornerRadius=new CornerRadius(14),Padding=new Thickness(16),Child=credits});
        var modal=new Window{Owner=window,Title="来源与鸣谢",Width=Math.Min(490,SystemParameters.WorkArea.Width),
            Height=Math.Min(600,SystemParameters.WorkArea.Height),WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Foreground=Ink,FontFamily=window.FontFamily,Background=Canvas};
        HandbookTheme.Apply(modal);
        modal.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        modal.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)modal.Close();};
        modal.ShowDialog();
    }
    List<Entry> Records(string name) {
        List<Entry> entries;
        if(catalogues.TryGetValue(name,out entries)) return entries;
        entries=json.Deserialize<string[][]>(Read(name+".json")).Select(r=>{
            int artId; int.TryParse(r.Length>5?r[5]:r[0],out artId);
            int element=0;if(r.Length>7)int.TryParse(r[7],out element);
            return new Entry{Id=r[0],Title=r[1],Info=r[2],Detail=r[3],Kind=r.Length>4?r[4]:(name==Marks?"mark":null),ArtId=artId,InBook=r.Length>6 && r[6]=="1",ElementId=element};
        }).ToList();
        // Keep the frequently revisited main directories. Auxiliary tables are
        // loaded on demand and can be released when their section closes.
        if(primary.Contains(name)) catalogues[name]=entries;
        return entries;
    }
    void OpenDirectory(int index,string target,string wantedId,List<Entry> prefetched=null) {
        if(index<0) return;
        SaveEditor();
        if(section!=null) {
            if(Current!=null) lastIds[section]=Current.Id;
            lastQueries[section]=search.Text;
        }
        configuring=true;
        searchTimer.Stop();
        try {
            navigation.SelectedIndex=index;
            Find<ListBox>("PhoneSections").SelectedIndex=index;
            phoneDetail=wantedId!=null;directoryOffset=null;
            section=target??(index<primary.Length?primary[index]:"moves");
            SetRosterLayout(section==Pets);
            records=prefetched??Records(section);
            Find<TextBlock>("Section").Text=index==4?"资料库":pageNames[index];
            filter.DisplayMemberPath="";
            if(index==4) {
                var rest=sections.Where(s=>!primary.Contains(s.Id)).ToList();
                filter.DisplayMemberPath="Title";
                filter.ItemsSource=rest; filter.SelectedItem=rest.First(s=>s.Id==section);
            } else {
                IEnumerable<string> values;
                switch(section) {
                    case Pets: values=new[]{"图鉴精灵","全部形态"};break;
                    case Skins: values=new[]{"全部品质"}.Concat(skins.Select(s=>s.rarity).Distinct());break;
                    case Suits: values=new[]{"套装","单件","全部服装","目镜"};break;
                    default:
                        values=new[]{"全部刻印"}.Concat(records.SelectMany(r=>r.Info.Split(new[]{'·'},StringSplitOptions.RemoveEmptyEntries))
                            .Select(x=>x.Trim()).Where(x=>x.Length>0).Distinct());
                        break;
                }
                filter.ItemsSource=values.ToList(); filter.SelectedIndex=0;
            }
            filter.Visibility=index!=4 && filter.Items.Count==1?Visibility.Collapsed:Visibility.Visible;
            Find<Button>("Elements").Visibility=section==Pets?Visibility.Visible:Visibility.Collapsed;
            Find<StackPanel>("MarkControls").Visibility=section==Marks?Visibility.Visible:Visibility.Collapsed;
            if(section==Pets) {
                if(wantedId!=null && !records.Any(r=>r.Id==wantedId && r.ElementId==selectedElement))selectedElement=0;
                RefreshElementButton();
            }
            if(section==Marks){if(wantedId!=null)markOptions=new MarkFilterState();RefreshMarkOptions();}
            string oldSearch;
            search.Text=wantedId!=null?"":lastQueries.TryGetValue(section,out oldSearch)?oldSearch:"";
            if(section==Pets && wantedId!=null && records.Any(r=>r.Id==wantedId && !r.InBook)) filter.SelectedIndex=1;
            if(section==Suits && wantedId!=null) {
                clothCategory=0;
                var chosen=records.FirstOrDefault(r=>r.Id==wantedId);
                if(chosen!=null) filter.SelectedIndex=chosen.Kind=="cloth"?1:0;
            }
        } finally {configuring=false;}
        string oldId;
        Filter(wantedId??(lastIds.TryGetValue(section,out oldId)?oldId:null));
    }
    void ChangeFilter() {
        if(navigation.SelectedIndex==4) {
            var chosen=filter.SelectedItem as Entry;
            if(chosen!=null && chosen.Id!=section) OpenDirectory(4,chosen.Id,null);
        } else Filter(null);
    }
    void Filter(string wantedId) {
        bool clothTabs=section==Suits && (filter.SelectedIndex==0 || filter.SelectedIndex==3);
        Find<System.Windows.Controls.Primitives.UniformGrid>("ClothFilters").Visibility=clothTabs?Visibility.Visible:Visibility.Collapsed;
        if(clothTabs) {
            string[] buttons={"ClothAll","ClothAbility","ClothCosmetic"};
            for(int i=0;i<buttons.Length;i++)MarkFilterWindow.Select(Find<Button>(buttons[i]),clothCategory==i);
        }
        if(section==null) return;
        var term=search.Text.Trim();
        IEnumerable<Entry> query=records;
        if (navigation.SelectedIndex!=4) {
            string value=filter.SelectedItem as string;
            if(section==Pets) {
                if(filter.SelectedIndex==0) query=query.Where(r=>r.InBook);
                if(selectedElement!=0)query=query.Where(r=>r.ElementId==selectedElement);
            }
            else if(section==Suits)query=equipment.FilterClothes(query,filter.SelectedIndex,clothCategory);
            else if(filter.SelectedIndex>0)
                query=query.Where(r=>section==Skins?r.Detail==value:section==Marks?
                        r.Info.Split('·').Any(x=>x.Trim()==value):r.Info==value);
        }
        if(section==Marks)query=equipment.FilterMarks(query,markOptions);
        if(term.Length>0) {
            query=query.Where(r=>r.Title.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0 ||
                r.Id.IndexOf(term,StringComparison.Ordinal)>=0 ||
                ((section==Skins || section==Marks || section==Suits) && r.Info.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0));
            query=query.OrderByDescending(r=>r.Id==term||r.Title==term);
        }
        var matches=query.ToList();
        configuring=true;
        try {
            results.ItemsSource=matches;
            if(matches.Count>0) {
                var choice=wantedId==null?matches[0]:matches.FirstOrDefault(r=>r.Id==wantedId)??matches[0];
                results.SelectedItem=choice; results.ScrollIntoView(choice);
            }
            Find<TextBlock>("Count").Text=matches.Count.ToString("N0")+(section==Pets?" 只精灵":section==Skins?" 款皮肤":section==Marks?" 枚刻印":" 条");
        } finally {configuring=false;}
        UpdateDirectoryShell();
        if(PhoneLayout && !phoneDetail) ReleaseHiddenEntry();
        else ShowEntry();
    }
    void Go(string table,int id) {
        var entries=section==table?records:Records(table);
        if(!entries.Any(r=>r.Id==id.ToString())) {
            MessageBox.Show(window,"当前资料包尚未收录这条记录。","关联资料");return;
        }
        int i=Array.IndexOf(primary,table);
        OpenDirectory(i>=0?i:4,table,id.ToString(),entries);
    }

    void ResetPage() {
        SaveEditor(); editor=null;
        page.Cancel(); page.Dispose(); page=new CancellationTokenSource();
        if (heroRequest!=null) {heroRequest.Cancel();heroRequest.Dispose();heroRequest=null;}
        body.Children.Clear(); activeProfile=null; selectedSkin=null; selectedOriginal=null;overview=null;
        var worn=Find<System.Windows.Controls.Primitives.UniformGrid>("WornMarks");worn.Children.Clear();worn.Tag=null;worn.Visibility=Visibility.Collapsed;
        Find<Image>("Portrait").Source=null;
        Find<ScrollViewer>("Scroll").ScrollToTop();
    }
    void ShowEntry() {
        ResetPage();
        detailRendered=true;
        var item=Current;
        bool feature=item!=null && (section==Pets||section==Skins);
        LayoutPetPage();
        Find<Border>("Feature").Visibility=feature?Visibility.Visible:Visibility.Collapsed;
        Find<StackPanel>("PlainHeading").Visibility=feature?Visibility.Collapsed:Visibility.Visible;
        tabs.Visibility=item!=null && section==Pets?Visibility.Visible:Visibility.Collapsed;
        if(item==null) {
            Find<TextBlock>("PlainNumber").Text="";
            Find<TextBlock>("PlainTitle").Text="没有匹配结果";
            body.Children.Add(Label("试试其他名称或编号。",14));
            return;
        }
        if(feature) {ShowFeature(item);return;}
        Find<TextBlock>("PlainNumber").Text=sections.First(s=>s.Id==section).Title+"   /   "+item.Id;
        Find<TextBlock>("PlainTitle").Text=item.Title;
        if(equipment.TryShow(section,item.Id,body)) return;
        foreach(var line in item.Detail.Split('\n').Where(s=>!string.IsNullOrWhiteSpace(s))) {
            var text=Label(line,14);text.Margin=new Thickness(0,3,0,7);body.Children.Add(text);
        }
    }

    void ShowImage(string kind,int id,Image image,TextBlock status) { DisplayImage(kind,id,image,status,page.Token,false); }
    async void DisplayImage(string kind,int id,Image image,TextBlock status,CancellationToken token,bool thumb,bool enlarged=false) {
        await art.Show(kind,id,image,status,token,thumb,enlarged);
    }
    Style ThumbnailStyle() {
        var style=new Style(typeof(Image));
        style.Setters.Add(new EventSetter(FrameworkElement.LoadedEvent, new RoutedEventHandler((s,e)=>{
            var image=(Image)s;
            image.DataContextChanged-=ThumbnailChanged; image.DataContextChanged+=ThumbnailChanged;
            BindThumbnail(image);
        })));
        style.Setters.Add(new EventSetter(FrameworkElement.UnloadedEvent, new RoutedEventHandler((s,e)=>{
            var image=(Image)s; image.DataContextChanged-=ThumbnailChanged; CancelThumbnail(image);
        })));
        return style;
    }
    void ThumbnailChanged(object sender,DependencyPropertyChangedEventArgs e) { BindThumbnail((Image)sender); }
    static void CancelThumbnail(Image image) {
        var previous=image.Tag as CancellationTokenSource;
        if(previous!=null) {previous.Cancel();previous.Dispose();image.Tag=null;}
        image.Source=null;
    }
    void BindThumbnail(Image image) {
        CancelThumbnail(image);
        var row=image.DataContext as Entry;
        if(row==null || !row.HasArt || !image.IsLoaded) return;
        var request=new CancellationTokenSource();image.Tag=request;
        if(row.Kind=="body" || row.Kind=="head") ShowAvatar(row.ArtId,image,request.Token);
        else DisplayImage(row.Kind,row.ArtId,image,null,request.Token,true);
    }

    static TextBlock Label(string value,double size,bool bold=false) {
        return new TextBlock{Text=value,TextWrapping=TextWrapping.Wrap,FontSize=size,
            FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=Ink};
    }
    internal static readonly Brush TextColor=BrushOf("#1C1C1E"), Accent=BrushOf("#0064D2"),
        Divider=BrushOf("#DADAE2"), Canvas=BrushOf("#F2F2F7");
    static readonly Brush Ink=TextColor, Muted=BrushOf("#63636B"), Pale=BrushOf("#E8E8EF");
    static Brush BrushOf(string value) {var b=(SolidColorBrush)new BrushConverter().ConvertFromString(value);b.Freeze();return b;}
    [STAThread] public static void Main() {
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        ServicePointManager.DefaultConnectionLimit=12;
        var app=new Application();
        var handbook=new Handbook();app.Run(handbook.window);
    }
}
