using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;

public sealed class OriginalArtFile {
    public string path {get;set;}
    public string blob {get;set;}
    public string source {get;set;}
    public string github {get;set;}
    public string[] sources {get;set;}
    public int sourceId {get;set;}
    public int size {get;set;}
    public bool? shared {get;set;}
    public string variantSource {get;set;}
    public string evidence {get;set;}
    internal string revision;
}

public sealed class OriginalArtIndex {
    public int version {get;set;}
    public string commit {get;set;}
    public Dictionary<string,Dictionary<string,OriginalArtFile>> files {get;set;}
}

public sealed class OriginalArtwork {
    readonly byte[] bytes;
    public BitmapSource Bitmap {get;private set;}
    public string Extension {get;private set;}
    internal OriginalArtwork(byte[] bytes,BitmapSource bitmap,string extension) {
        this.bytes=bytes; Bitmap=bitmap; Extension=extension;
    }
    public void SaveCopy(string path) { ArtImages.WriteAtomically(path,bytes); }
}

public sealed class OriginalArtStore {
    readonly OriginalArtIndex index;
    readonly ArtworkCache disk;
    readonly Dictionary<string,byte[]> bundled=new Dictionary<string,byte[]>();
    readonly ConcurrentDictionary<string,SemaphoreSlim> pending=new ConcurrentDictionary<string,SemaphoreSlim>();
    readonly SemaphoreSlim connections=new SemaphoreSlim(8);
    static readonly string[] kinds={"body","alternateBody","half","webHead","head"};

    public OriginalArtStore(string manifestJson) : this(manifestJson,Path.Combine(ArtImages.DefaultCacheDirectory,"Originals")) {}

    public OriginalArtStore(string manifestJson,string cacheDirectory) {
        index=new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Deserialize<OriginalArtIndex>(manifestJson);
        CheckIndex(index);
        disk=new ArtworkCache(cacheDirectory,true);
    }
    static void CheckIndex(OriginalArtIndex manifest) {
        if(manifest==null || manifest.version!=1 || !IsHash(manifest.commit) || manifest.files==null)
            throw new InvalidDataException("图鉴原图索引格式不兼容");
    }
    internal void AddManifest(string manifestJson) {
        var other=new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Deserialize<OriginalArtIndex>(manifestJson);
        CheckIndex(other);
        foreach(var group in other.files) {
            Dictionary<string,OriginalArtFile> combined;
            if(!index.files.TryGetValue(group.Key,out combined))
                index.files[group.Key]=combined=new Dictionary<string,OriginalArtFile>();
            foreach(var pair in group.Value) {
                if(combined.ContainsKey(pair.Key))continue;
                pair.Value.revision=other.commit;
                combined.Add(pair.Key,pair.Value);
            }
        }
    }

    internal ArtworkCacheUsage Usage() { return disk.Measure(); }
    internal ArtworkCacheUsage ClearCache() { return disk.Clear(null); }

    static bool IsHash(string value) {
        return value!=null && value.Length==40 && value.All(c=>c>='a' && c<='f' || c>='0' && c<='9');
    }
    OriginalArtFile Find(string kind,int id) {
        Dictionary<string,OriginalArtFile> group;
        OriginalArtFile file;
        if(kind!=null && index.files.TryGetValue(kind,out group) &&
            group.TryGetValue(id.ToString(CultureInfo.InvariantCulture),out file) && IsHash(file.blob)) return file;
        return null;
    }
    public IEnumerable<string> Variants(int id) {
        foreach(string kind in kinds) if(Find(kind,id)!=null) yield return kind;
    }
    public string AvatarKind(int id,bool skin) {
        string preferred=skin?"webHead":"head";
        return Find(preferred,id)!=null?preferred:(skin?"head":"webHead");
    }
    public string AvatarBlob(int id) {
        var file=Find("head",id)??Find("webHead",id);
        return file==null?null:file.blob;
    }
    internal void AddBundled(string blob,byte[] bytes) {
        if(!Matches(bytes,blob))throw new InvalidDataException("随附原图校验失败");
        bundled.Add(blob,bytes);
    }
    public static string Label(string kind) {
        return kind=="body"?"立绘":kind=="alternateBody"?"立绘 · 图源1":kind=="half"?"图鉴卡面":kind=="webHead"?"网页头像":"游戏头像";
    }
    public string VariantLabel(string kind,int id) {
        var file=Find(kind,id);
        bool shared=file!=null && (file.shared ?? (file.sourceId>0 && file.sourceId!=id));
        string label=Label(kind);
        if(file!=null && file.evidence=="pinned-game-original" && (kind=="body" || kind=="alternateBody")) label="游戏立绘";
        else if(kind=="body" && file!=null) {
            if(file.variantSource=="alternateBody")label="立绘 · 图源1";
            else if(Find("alternateBody",id)!=null)label="立绘 · 图源2";
        }
        return (shared?"共用":"")+label;
    }

    static bool Matches(byte[] bytes,string blob) {
        byte[] header=Encoding.ASCII.GetBytes("blob "+bytes.Length.ToString(CultureInfo.InvariantCulture)+"\0");
        using(var sha=SHA1.Create()) {
            using(var stream=new CryptoStream(Stream.Null,sha,CryptoStreamMode.Write)) {
                stream.Write(header,0,header.Length);
                stream.Write(bytes,0,bytes.Length);
                stream.FlushFinalBlock();
                return BitConverter.ToString(sha.Hash).Replace("-","").Equals(blob,StringComparison.OrdinalIgnoreCase);
            }
        }
    }
    IEnumerable<string> Sources(OriginalArtFile file) {
        string primary=string.IsNullOrWhiteSpace(file.github)?
            "https://raw.githubusercontent.com/Silvera0218/seer-handbook/"+(file.revision??index.commit)+"/"+file.path:file.github;
        return ArtImages.Mirrors(primary).Concat(new[]{file.source}).Concat(file.sources??new string[0])
            .Where(url=>!string.IsNullOrWhiteSpace(url) && url.StartsWith("https://",StringComparison.OrdinalIgnoreCase)).Distinct();
    }
    async Task<byte[]> ReadBytes(OriginalArtFile file,int generation,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        byte[] seed;
        if(bundled.TryGetValue(file.blob,out seed))return seed;
        string name=file.blob+Path.GetExtension(file.path);
        var gate=pending.GetOrAdd(file.blob,key=>new SemaphoreSlim(1));
        await gate.WaitAsync(token).ConfigureAwait(false);
        try {
            var cached=await Task.Run(delegate {
                byte[] bytes=disk.Read(null,name);
                return bytes!=null && Matches(bytes,file.blob)?bytes:null;
            },token).ConfigureAwait(false);
            if(cached!=null) return cached;
            await connections.WaitAsync(token).ConfigureAwait(false);
            try {
                foreach(string url in Sources(file)) {
                    token.ThrowIfCancellationRequested();
                    byte[] bytes;
                    try { bytes=await ArtImages.Download(url,token,15,file.size).ConfigureAwait(false); }
                    catch(OperationCanceledException) {token.ThrowIfCancellationRequested();continue;}
                    catch(HttpRequestException) {continue;}
                    catch(IOException) {continue;}
                    catch(InvalidDataException) {continue;}
                    if(!Matches(bytes,file.blob)) continue;
                    token.ThrowIfCancellationRequested();
                    disk.Store(generation,null,name,bytes);
                    return bytes;
                }
            } finally {connections.Release();}
        } finally {gate.Release();}
        throw new IOException("暂时无法取得这张原图");
    }
    public async Task<OriginalArtwork> LoadAsync(string kind,int id,CancellationToken token) {
        var file=Find(kind,id);
        if(file==null) throw new FileNotFoundException("未收录此原图");
        int generation=disk.BeginRequest();
        try {
            var bytes=await ReadBytes(file,generation,token).ConfigureAwait(false);
            BitmapSource bitmap=null;
            OriginalArtFile compatible=null;
            try {bitmap=await Task.Run(()=>ArtImages.Decode(bytes,0),token).ConfigureAwait(false);}
            catch(Exception) {
                token.ThrowIfCancellationRequested();
                // WPF uses the codecs installed in Windows. This PNG has the exact decoded WebP pixels.
                compatible=kind=="webHead"?Find("webHeadDisplay",id):null;
                if(compatible==null) throw;
            }
            if(compatible!=null) {
                var display=await ReadBytes(compatible,generation,token).ConfigureAwait(false);
                bitmap=await Task.Run(()=>ArtImages.Decode(display,0),token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            return new OriginalArtwork(bytes,bitmap,Path.GetExtension(file.path));
        } finally { disk.EndRequest(); }
    }
}
