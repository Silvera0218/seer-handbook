using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public sealed class Appearance {
    public int id {get;set;} public int owner {get;set;} public int art {get;set;}
    public string name {get;set;} public string ownerName {get;set;} public string rarity {get;set;}
    public string series {get;set;} public int year {get;set;}
}
public sealed class ProfileMove {
    public int id {get;set;} public int level {get;set;} public string name {get;set;}
    public string group {get;set;} public string element {get;set;} public string category {get;set;}
    public int? power {get;set;} public int? pp {get;set;} public int? accuracy {get;set;} public int? priority {get;set;}
    public string description {get;set;}
}
public sealed class Story {
    public string name {get;set;} public string text {get;set;}
}
public sealed class PetLink {
    public string section {get;set;} public string id {get;set;} public string title {get;set;}
    public string text {get;set;} public string group {get;set;}
}
public sealed class PetProfile {
    public string description {get;set;} public int typeId {get;set;}
    public string height {get;set;} public string weight {get;set;}
    public int gender {get;set;} public int alias {get;set;}
    public int?[] stats {get;set;} public int[] advanced {get;set;}
    public PetLink[] links {get;set;}
    public ProfileMove[] skills {get;set;} public string[] souls {get;set;} public Story[] stories {get;set;}
}

public sealed partial class Handbook {
    List<Appearance> skins;
    Dictionary<int,Appearance> skinById, skinByArt;
    ILookup<int,Appearance> ownedSkins;
    Appearance selectedSkin;
    OriginalArtwork selectedOriginal;
    PetProfile activeProfile;
    int ownerId, selectedArt;
    string selectedArtName, selectedArtKind;
    CancellationTokenSource heroRequest;
    BattleCatalog battles;
    Task<BattleCatalog> loadingBattle;
    BattleEditor editor;
    string lastSavedBuild;
    bool openSkillsInEditor;
    static readonly string[] StatNames={"体力","攻击","防御","特攻","特防","速度"};
    static readonly string buildFolder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SeerHandbook","Loadouts");

    void LoadAppearances() {
        skins=json.Deserialize<List<Appearance>>(Read("appearances.json"));
        skinById=skins.ToDictionary(s=>s.id); skinByArt=skins.GroupBy(s=>s.art).ToDictionary(g=>g.Key,g=>g.First());
        ownedSkins=skins.ToLookup(s=>s.owner);
    }
    void ShowFeature(Entry row) {
        int id=int.Parse(row.Id);
        if(section==Skins) selectedSkin=skinById[id]; else skinByArt.TryGetValue(id,out selectedSkin);
        ownerId=selectedSkin==null?id:selectedSkin.owner;
        activeProfile=json.Deserialize<PetProfile>(Read("p/"+ownerId+".json"));
        Find<TextBlock>("TitleText").Text=row.Title;
        Find<TextBlock>("Number").Text=(section==Pets?"精灵":"皮肤")+"   /   "+id.ToString("D4");
        Find<TextBlock>("Subtitle").Text=selectedSkin==null?row.Info:selectedSkin.rarity+"  ·  "+selectedSkin.ownerName;
        var icon=Find<Image>("TypeIcon");
        icon.Source=art.TypeIcon(activeProfile.typeId);
        icon.Visibility=section==Pets && icon.Source!=null?Visibility.Visible:Visibility.Collapsed;
        var action=Find<Button>("PrimaryAction");
        action.Content=section==Pets?"带入对战":"查看所属精灵";
        action.Visibility=Visibility.Visible;
        SetAppearance(selectedSkin);
        if(section==Pets) {
            configuring=true;
            try {
                int count=ownedSkins[ownerId].Count();
                tabs.ItemsSource=new[]{"档案",count==0?"外观":"皮肤 · "+count,"技能","配装"};
                tabs.SelectedIndex=0;
            } finally {configuring=false;}
            ShowPetTab();
        } else ShowSkinDetails();
    }

    void SetAppearance(Appearance skin) {
        selectedSkin=skin;
        var id=skin==null?ownerId:skin.art;
        selectedArt=id;
        selectedArtName=skin==null?Records(Pets).First(r=>r.Id==ownerId.ToString()).Title:skin.name;
        if(heroRequest!=null) {heroRequest.Cancel();heroRequest.Dispose();}
        heroRequest=CancellationTokenSource.CreateLinkedTokenSource(page.Token);
        var portrait=Find<Image>("Portrait");
        selectedOriginal=null;
        var variants=originals.Variants(selectedArt).ToArray();
        selectedArtKind=variants.FirstOrDefault(kind=>kind=="body" || kind=="alternateBody" || kind=="half");
        string kindLabel=selectedArtKind==null?"":originals.VariantLabel(selectedArtKind,id);
        if(kindLabel=="立绘")kindLabel="";
        Find<TextBlock>("ArtKind").Text=string.Join(" · ",new[]{section==Pets && skin!=null?skin.name:"",kindLabel}.Where(t=>t.Length>0));
        portrait.ToolTip=selectedArtName;
        var zoom=Find<Button>("Zoom");
        string caption="查看原图";
        zoom.Content=caption;zoom.ToolTip=caption;zoom.IsEnabled=variants.Length>0;
        System.Windows.Automation.AutomationProperties.SetName(zoom,caption);
        ShowOriginalPortrait(selectedArtKind,selectedArt,portrait,heroRequest.Token);
    }
    async void ShowOriginalPortrait(string kind,int id,Image image,CancellationToken token) {
        var notice=Find<StackPanel>("ArtNotice");var status=Find<TextBlock>("ArtStatus");var fallback=Find<Image>("ArtFallback");
        image.Source=null;notice.Visibility=Visibility.Visible;fallback.Source=BundledAvatar(id);
        fallback.Visibility=fallback.Source!=null?Visibility.Visible:Visibility.Collapsed;
        status.Text=fallback.Source==null?"正在读取原图…":"头像预览 · 正在读取原图";
        if(kind==null){status.Text=fallback.Source==null?"暂无立绘或卡面":"仅收录头像";return;}
        try {
            var item=await originals.LoadAsync(kind,id,token);
            token.ThrowIfCancellationRequested();
            selectedOriginal=item;image.Source=item.Bitmap;notice.Visibility=Visibility.Collapsed;
        } catch(OperationCanceledException) {}
        catch(Exception) {if(!token.IsCancellationRequested) status.Text=fallback.Source==null?"原图暂时无法读取":"头像预览 · 原图暂未载入";}
    }
    System.Windows.Media.Imaging.BitmapSource BundledAvatar(int id) {
        string path=skinByArt.ContainsKey(id)?"skin-icon/"+id:"pet-icon/"+originals.AvatarBlob(id);
        var bytes=Embedded(path+".png");return bytes==null?null:ArtImages.Decode(bytes,0);
    }
    async void ShowAvatar(int id,Image image,CancellationToken token) {
        if(token.IsCancellationRequested)return;
        image.Source=BundledAvatar(id);if(image.Source!=null)return;
        bool skin=skinByArt.ContainsKey(id);
        try {
            await Task.Delay(110,token);
            var item=await originals.LoadAsync(originals.AvatarKind(id,skin),id,token);
            token.ThrowIfCancellationRequested();
            image.Source=item.Bitmap;
        } catch(OperationCanceledException) {}
        catch(Exception) {if(!token.IsCancellationRequested) DisplayImage("head",id,image,null,token,true);}
    }
    void PrimaryAction() {
        if(section==Pets) {OpenBattle(true);return;}
        if(section==Skins && selectedSkin!=null) {
            var skin=selectedSkin;
            Go(Pets,skin.owner);
            tabs.SelectedIndex=1;
            SetAppearance(skin);
            ShowPetTab();
        }
    }
    void ZoomArt() {
        if(Current==null)return;
        string kind=selectedArtKind??originals.Variants(selectedArt).FirstOrDefault();
        if(kind==null)return;
        var row=Current;var scroll=Find<ScrollViewer>("Scroll");double offset=scroll.VerticalOffset;
        new OriginalArtWindow(window,originals,selectedArt,selectedArtName,kind,selectedOriginal).ShowDialog();
        if(row==Current && scroll.IsVisible)scroll.ScrollToVerticalOffset(offset);
    }
    void ShowSkinDetails() {
        var s=selectedSkin;
        LayoutPetPage();
        var values=new WrapPanel();
        if(!string.IsNullOrEmpty(s.series)) Fact(values,"系列",s.series);
        if(s.year!=0) Fact(values,"年份",s.year.ToString());
        if(values.Children.Count>0)body.Children.Add(values);
        var siblings=ownedSkins[s.owner].Where(x=>x.id!=s.id).ToList();
        if(siblings.Count>0) {
            body.Children.Add(Heading("同一精灵的皮肤"));
            var list=new StackPanel();body.Children.Add(list);
            foreach(var other in siblings)list.Children.Add(AppearanceRow(other.art,other.name,other.rarity,false,true,()=>Go(Skins,other.id)));
        }
    }

    static TextBlock Heading(string text) {
        var t=Label(text,18,true);t.Margin=new Thickness(0,11,0,9);return t;
    }
    static void Fact(Panel panel,string name,string value) {
        var box=new StackPanel{Margin=new Thickness(0,0,25,10)};
        var label=Label(name,12);label.Foreground=Muted;
        box.Children.Add(label);box.Children.Add(Label(value,16,true));panel.Children.Add(box);
    }
    static Button Link(string caption,Action click) {
        var button=new Button{Content=caption,Margin=new Thickness(0,0,8,4),Padding=new Thickness(2,4,2,4),
            Background=Brushes.Transparent,Foreground=Accent,HorizontalContentAlignment=HorizontalAlignment.Left};
        button.Click+=(s,e)=>click();return button;
    }
    void ShowPetTab() {
        if(activeProfile==null) return;
        SaveEditor(); editor=null;
        body.Children.Clear();overview=null;
        LayoutPetPage();
        switch(tabs.SelectedIndex) {
            case 1: ShowWardrobe();break;
            case 2: ShowSkills();break;
            case 3: ShowBuild();break;
            default: ShowDossier();break;
        }
        RefreshPetOverview();
    }
    void ShowWardrobe() {
        var box=new StackPanel();
        body.Children.Add(box);
        var owner=Records(Pets).First(p=>p.Id==ownerId.ToString());
        var forms=new List<Appearance>{null};forms.AddRange(ownedSkins[ownerId]);
        foreach(var skin in forms) {
            var form=skin;
            box.Children.Add(AppearanceRow(skin==null?ownerId:skin.art,skin==null?"本体":skin.name,
                skin==null?owner.Title:skin.rarity,skin==selectedSkin,false,()=>{SetAppearance(form);ShowPetTab();}));
        }
    }
    Button AppearanceRow(int artId,string name,string detail,bool selected,bool linksToPage,Action open) {
        var line=new DockPanel {MinHeight=49};
        var image=new Image {Width=43,Height=43,Margin=new Thickness(0,0,12,0)};
        DockPanel.SetDock(image,Dock.Left);line.Children.Add(image);
        if(selected || linksToPage) {
            var mark=Label(selected?"\uE73E":"\uE76C",selected?15:12);mark.FontFamily=new FontFamily("Segoe MDL2 Assets");
            mark.VerticalAlignment=VerticalAlignment.Center;mark.Foreground=selected?Accent:Muted;
            DockPanel.SetDock(mark,Dock.Right);line.Children.Add(mark);
        }
        var caption=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
        caption.Children.Add(Label(name,14,true));var context=Label(detail,12);context.Foreground=Muted;caption.Children.Add(context);line.Children.Add(caption);
        var button=new Button {Content=line,Style=(Style)window.FindResource("AppearanceListRow"),Padding=new Thickness(1,4,1,4)};
        System.Windows.Automation.AutomationProperties.SetName(button,name);
        if(selected)System.Windows.Automation.AutomationProperties.SetHelpText(button,"当前外观");
        button.Click+=(s,e)=>open();ShowAvatar(artId,image,page.Token);return button;
    }
    void ShowDossier() {
        var p=activeProfile;
        overview=new StackPanel();
        if(!string.IsNullOrWhiteSpace(p.description)) {
            var bio=Label(p.description,15);bio.LineHeight=25;bio.Margin=new Thickness(0,2,0,13);body.Children.Add(bio);
        }
        if(!PhoneLayout)body.Children.Add(overview);
        if(p.stats.Any(x=>x.GetValueOrDefault()>0)) {
            var title=new DockPanel();
            var total=Label("合计  "+p.stats.Sum(x=>x.GetValueOrDefault()),14,true);
            total.Foreground=Accent;total.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(total,Dock.Right);
            title.Children.Add(total);title.Children.Add(Heading("种族值"));body.Children.Add(title);
            var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=PhoneLayout?2:3};
            for(int i=0;i<6;i++) {
                var stack=new StackPanel{Margin=new Thickness(0,2,17,10)};
                var line=new DockPanel();
                var value=Label(p.stats[i].GetValueOrDefault().ToString(),19,true);
                value.HorizontalAlignment=HorizontalAlignment.Right;DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);
                var name=Label(StatNames[i],13);name.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(name);
                stack.Children.Add(line);
                var bar=new ProgressBar{Value=p.stats[i].GetValueOrDefault(),Maximum=Math.Max(200,p.stats.Max(x=>x.GetValueOrDefault())),Height=3,
                    Margin=new Thickness(0,4,0,0),Background=Pale,Foreground=Accent,BorderThickness=new Thickness(0)};
                stack.Children.Add(bar);grid.Children.Add(stack);
            }
            body.Children.Add(grid);
        }
        var facts=new WrapPanel{Margin=new Thickness(0,6,0,0)};
        if(!string.IsNullOrEmpty(p.height) && p.height!="0") Fact(facts,"身高",p.height+" cm");
        if(!string.IsNullOrEmpty(p.weight) && p.weight!="0") Fact(facts,"体重",p.weight+" kg");
        if(p.gender>=0 && p.gender<=2) Fact(facts,"性别",new[]{"无性别","雄性","雌性"}[p.gender]);
        body.Children.Add(facts);
        if(PhoneLayout)body.Children.Add(overview);
        if(p.advanced!=null && p.advanced.Any(v=>v>0)) {
            var info=string.Join("　　 ",StatNames.Select((n,i)=>n+"  "+p.advanced[i]));
            body.Children.Add(Fold("特训种族值",info));
        }
        foreach(string soul in p.souls) body.Children.Add(Fold("魂印",soul));
        foreach(var story in p.stories) body.Children.Add(Fold("精灵故事　"+story.name,story.text));
        foreach(var group in (p.links??new PetLink[0]).GroupBy(l=>l.group)) {
            var fold=new Expander{Header=group.Key+(group.Count()>1?" · "+group.Count():""),Padding=new Thickness(2,6,2,6)};
            fold.Expanded+=(s,e)=>{
                if(fold.Content!=null)return;
                var content=new StackPanel{Margin=new Thickness(17,8,3,3)};
                foreach(var link in group) {
                    int id;
                    if(int.TryParse(link.id,out id) && sections.Any(row=>row.Id==link.section)) {
                        int destination=id;
                        var button=Link(link.title,()=>Go(link.section,destination));
                        button.HorizontalAlignment=HorizontalAlignment.Left;
                        content.Children.Add(button);
                    } else content.Children.Add(Label(link.title,14,true));
                    if(!string.IsNullOrWhiteSpace(link.text)) {
                        var description=Label(link.text,14);description.LineHeight=22;
                        description.Margin=new Thickness(0,2,0,10);content.Children.Add(description);
                    }
                }
                fold.Content=content;
            };
            body.Children.Add(fold);
        }
    }
    static Expander Fold(string heading,string content) {
        var text=Label(content,14);text.LineHeight=23;text.Margin=new Thickness(18,9,4,12);
        return new Expander{Header=heading,Content=text,FontWeight=FontWeights.Medium,Padding=new Thickness(2,6,2,6)};
    }
    void ShowSkills() {
        var configure=Link("配置技能",()=>{openSkillsInEditor=true;tabs.SelectedIndex=3;});
        configure.HorizontalAlignment=HorizontalAlignment.Left;
        body.Children.Add(configure);
        if(activeProfile.skills.Length==0) {body.Children.Add(Label("暂无已收录技能",14));return;}
        foreach(var group in activeProfile.skills.GroupBy(m=>m.group)) {
            body.Children.Add(Heading(group.Key));
            foreach(var move in group) {
                var fields=new List<string>();
                if(move.power.HasValue)fields.Add("威力 "+move.power.Value);
                if(move.pp.HasValue)fields.Add("PP "+move.pp.Value);
                if(move.accuracy.HasValue)fields.Add("命中 "+move.accuracy.Value);
                if(move.priority.GetValueOrDefault()!=0)fields.Add("先制 "+move.priority);
                string description=string.Join("　　",fields);
                if(!string.IsNullOrWhiteSpace(move.description))description+="\n"+move.description;
                string name=(move.level>0?"Lv."+move.level+"    ":"")+move.name+
                    (string.IsNullOrEmpty(move.category)?"":"    ·    "+move.element+" "+move.category);
                body.Children.Add(Fold(name,description.Trim()));
            }
        }
    }
    async Task LoadBattleData() {
        if(battles!=null) return;
        if(loadingBattle==null) {
            string data=Read("battle.json");
            loadingBattle=Task.Run(()=>BattleCatalog.Load(data));
        }
        try { battles=await loadingBattle; }
        catch { loadingBattle=null; throw; }
    }
    BattleBuild StoredBuild(int id) {
        string path=Path.Combine(buildFolder,id+".json");
        if(!File.Exists(path)) return null;
        try {
            var b=json.Deserialize<BattleBuild>(File.ReadAllText(path,Encoding.UTF8));
            if(b!=null && b.PetId==id) {battles.Stats(b);return b;}
        } catch(Exception) { }
        return null;
    }
    async void ShowBuild() {
        var token=page.Token;
        if(battles==null) {
            var loading=Label("正在载入配装资料…",14);
            body.Children.Add(loading);
            await LoadBattleData();
            if(token.IsCancellationRequested || tabs.SelectedIndex!=3 || !body.Children.Contains(loading)) return;
            body.Children.Remove(loading);
        }
        int id=BattlePetId();
        if(!battles.Pets.ContainsKey(id)) {
            body.Children.Add(Label("此形态没有独立的能力数据。",14));return;
        }
        editor=new BattleEditor(battles,id,false,art);
        var build=StoredBuild(id);
        if(build!=null) {
            try{editor.Apply(build);}catch(FormatException){}
        }
        lastSavedBuild=json.Serialize(editor.Export());
        editor.BuildChanged+=(s,e)=>{SaveEditor();RefreshPetOverview();};
        body.Children.Add(editor);
        if(openSkillsInEditor) {editor.ShowSkills();openSkillsInEditor=false;}
    }
    int BattlePetId() {
        if(battles.Pets.ContainsKey(ownerId))return ownerId;
        return activeProfile!=null && activeProfile.alias>0?activeProfile.alias:ownerId;
    }
    void SaveEditor() {
        if(editor==null)return;
        string temp=null;
        try {
            var b=editor.Export();
            var data=json.Serialize(b);
            if(data==lastSavedBuild)return;
            Directory.CreateDirectory(buildFolder);
            string path=Path.Combine(buildFolder,b.PetId+".json");
            temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp,data,new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            lastSavedBuild=data;
        } catch(FormatException) {} catch(IOException) {} catch(UnauthorizedAccessException) {}
        finally {if(temp!=null)try{if(File.Exists(temp)) File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    bool openingBattle;
    async void OpenBattle(bool fromPetButton) {
        if(openingBattle) return;
        openingBattle=true;
        bool useCurrentPet=section==Pets && Current!=null && activeProfile!=null;
        var token=page.Token;
        var button=Find<Button>(fromPetButton?"PrimaryAction":"Battle");
        var label=button.Content;
        try {
            if(battles==null) {
                button.Content="载入对战…";
                await LoadBattleData();
            }
            if(!window.IsLoaded || (useCurrentPet && token.IsCancellationRequested)) return;
            BattleBuild build=null;
            if(useCurrentPet) {
                int id=BattlePetId();
                if(!battles.Pets.ContainsKey(id)) {MessageBox.Show(window,"此形态没有独立的能力数据。","对战模拟");return;}
                build=editor==null?(StoredBuild(id)??battles.Default(id)):editor.Export();
                SaveEditor();
            }
            BattleWindow.Open(window,battles,build,art,StoredBuild,originals);
        } catch(FormatException err){MessageBox.Show(window,err.Message,"检查精灵配置");}
        finally { openingBattle=false; if(!fromPetButton || !token.IsCancellationRequested) button.Content=label; }
    }
}
