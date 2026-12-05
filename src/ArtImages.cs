using System;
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
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

public sealed class ArtIndex {
    public int version { get; set; }
    public Dictionary<string, Dictionary<string, string>> images { get; set; }
}

public sealed class ArtImages {
    readonly Func<string,byte[]> embedded;
    readonly Dictionary<string,Dictionary<string,string>> paths;
    readonly Dictionary<string,BitmapSource> memory = new Dictionary<string,BitmapSource>();
    readonly Dictionary<int,BitmapSource> typeIcons = new Dictionary<int,BitmapSource>();
    readonly ArtworkCache disk;
    long memoryBytes;
    long typeIconBytes;
    readonly Queue<string> recent = new Queue<string>();
    readonly SemaphoreSlim connections = new SemaphoreSlim(6);
    static readonly HttpClient http = new HttpClient();
    static readonly string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SeerHandbook", "Art");
    internal static string DefaultCacheDirectory { get { return cache; } }
    const int MaxBytes = 16 * 1024 * 1024;

    public ArtImages(Func<string,byte[]> embedded, string indexJson) : this(embedded, indexJson, cache) {}

    internal ArtImages(Func<string,byte[]> embedded, string indexJson, string directory) {
        this.embedded = embedded;
        disk = new ArtworkCache(directory, false);
        var index = new JavaScriptSerializer {MaxJsonLength=int.MaxValue}.Deserialize<ArtIndex>(indexJson);
        if(index == null || index.version != 1 || index.images == null) throw new InvalidDataException("美术索引格式不兼容");
        paths = index.images;
    }

    public BitmapSource TypeIcon(int typeId) {
        if (typeId < -1) return null;
        lock (memory) {
            BitmapSource result;
            if (typeIcons.TryGetValue(typeId, out result)) return result;
            string name=typeId==-1?"prop":typeId.ToString(CultureInfo.InvariantCulture);
            byte[] bytes = embedded("type/" + name + ".png");
            if (bytes == null) return null;
            result = Decode(bytes, 0);
            typeIcons.Add(typeId, result);
            typeIconBytes += PixelBytes(result);
            return result;
        }
    }

    static long PixelBytes(BitmapSource bitmap) { return (long)bitmap.PixelWidth * bitmap.PixelHeight * 4; }

    internal ArtworkCacheUsage Usage() {
        var usage = disk.Measure();
        lock (memory) {
            usage.MemoryImages = memory.Count + typeIcons.Count;
            usage.MemoryBytes = memoryBytes + typeIconBytes;
        }
        return usage;
    }

    internal ArtworkCacheUsage ClearCache() {
        return disk.Clear(delegate {
            lock (memory) {
                memory.Clear(); recent.Clear(); typeIcons.Clear();
                memoryBytes = typeIconBytes = 0;
            }
        });
    }

    void Remember(int generation, string key, BitmapSource bitmap) {
        lock (memory) {
            if (generation != disk.Generation || memory.ContainsKey(key)) return;
            memory.Add(key, bitmap);
            recent.Enqueue(key);
            memoryBytes += PixelBytes(bitmap);
            while (recent.Count > 96 || memoryBytes > 72L * 1024 * 1024) {
                string old = recent.Dequeue();
                memoryBytes -= PixelBytes(memory[old]);
                memory.Remove(old);
            }
        }
    }

    public string PreferredBody(int id) {
        foreach (string kind in new[]{"body","half","head"}) {
            Dictionary<string,string> entries;
            if (paths.TryGetValue(kind,out entries) && entries.ContainsKey(id.ToString(CultureInfo.InvariantCulture))) return kind;
        }
        return "body";
    }

    internal static IEnumerable<string> Mirrors(string stored) {
        if (!string.IsNullOrEmpty(stored)) {
            yield return stored;
            var uri = new Uri(stored);
            if (uri.Host == "raw.githubusercontent.com") {
                var parts = uri.AbsolutePath.TrimStart('/').Split(new[]{'/'},4);
                if (parts.Length == 4) yield return "https://cdn.jsdelivr.net/gh/"+parts[0]+"/"+parts[1]+"@"+parts[2]+"/"+parts[3];
            }
        }
    }

    internal BitmapSource PetPortrait(OriginalArtStore originals,int id) {
        string blob=originals==null ? null : originals.AvatarBlob(id);
        byte[] data=blob==null ? null : embedded("pet-icon/"+blob+".png");
        if(data==null) data=embedded("preview/head/"+id.ToString(CultureInfo.InvariantCulture)+".png");
        return data==null ? null : Decode(data,80);
    }

    static IEnumerable<string> Sources(string kind, int id, string stored) {
        foreach (var url in Mirrors(stored)) yield return url;
        switch (kind) {
            case "body": case "head":
                yield return "https://newseer.61.com/web/monster/"+kind+"/"+id+".png";
                break;
            case "suit": yield return "https://img.yuyuqaq.cn/seer-cloth-icon/"+id+".png"; break;
            case "cloth": yield return "https://img.yuyuqaq.cn/seer-cloth/"+id+".png"; break;
            case "mark": yield return "https://newseer.61.com/web/countermark/icon/"+id+".png"; break;
        }
    }

    static string Fingerprint(string value) {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value)),0,8).Replace("-","");
    }

    public static BitmapImage Decode(byte[] bytes, int width) {
        using (var stream = new MemoryStream(bytes,false)) {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (width > 0) {
                // Catalogue images are PNGs. Keep small icons at native size.
                bool png = bytes.Length >= 24 && bytes[0]==137 && bytes[1]==80 && bytes[2]==78 && bytes[3]==71;
                int nativeWidth=png ? (bytes[16]<<24 | bytes[17]<<16 | bytes[18]<<8 | bytes[19]) : width+1;
                if(nativeWidth>width) image.DecodePixelWidth=width;
            }
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
    }

    internal static void WriteAtomically(string path, byte[] bytes) {
        path = Path.GetFullPath(path);
        var temp = path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(temp,bytes);
            if (File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
        }
        finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) {} catch (UnauthorizedAccessException) {} }
    }

    internal static async Task<byte[]> Download(string url, CancellationToken token, int timeoutSeconds=7, int expectedSize=0) {
        int maxBytes=expectedSize>0?expectedSize:MaxBytes;
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token)) {
            deadline.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
            using (var response = await http.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false)) {
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > maxBytes) throw new InvalidDataException("图片过大");
                using (var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var bytes = new MemoryStream()) {
                    var buffer = new byte[32768];
                    int read;
                    while ((read = await source.ReadAsync(buffer,0,buffer.Length,deadline.Token).ConfigureAwait(false)) > 0) {
                        if (bytes.Length+read > maxBytes) throw new InvalidDataException("图片过大");
                        bytes.Write(buffer,0,read);
                    }
                    return bytes.ToArray();
                }
            }
        }
    }

    public async Task Show(string kind, int id, Image target, TextBlock status, CancellationToken token, bool thumbnail = false, bool enlarged = false) {
        target.Source = null;
        if (status != null) { status.Text="正在加载图片…"; status.Visibility=Visibility.Visible; }
        if (id <= 0 || string.IsNullOrEmpty(kind)) {
            if (status != null) status.Text="暂无配图";
            return;
        }
        var key = kind+"/"+id;
        var memoryKey = key+(thumbnail?"-small":enlarged?"-enlarged":"-full");
        int width = thumbnail ? 92 : enlarged ? 2048 : 820;
        int generation = disk.BeginRequest();
        try {
            BitmapSource bitmap;
            lock (memory) memory.TryGetValue(memoryKey,out bitmap);
            if (bitmap == null) {
                byte[] local = thumbnail ? embedded("icons/"+key+".png") : null;
                if(local==null) local=embedded("preview/"+key+".png");
                if (local != null && !enlarged) bitmap = Decode(local,width);
                else {
                    string stored = null;
                    Dictionary<string,string> group;
                    if (paths.TryGetValue(kind,out group)) group.TryGetValue(id.ToString(CultureInfo.InvariantCulture),out stored);
                    string filename = id.ToString(CultureInfo.InvariantCulture)+"-"+Fingerprint(stored??key)+".img";
                    try {
                        bitmap = await Task.Run(delegate {
                            var bytes = disk.Read(kind, filename);
                            return bytes == null ? null : Decode(bytes, width);
                        }, token);
                    } catch (Exception) { token.ThrowIfCancellationRequested(); }
                    if (bitmap == null) {
                        await Task.Delay(thumbnail?140:35, token);
                        await connections.WaitAsync(token);
                        try {
                            foreach (var url in Sources(kind,id,stored)) {
                                token.ThrowIfCancellationRequested();
                                try {
                                    var bytes = await Download(url,token);
                                    bitmap = await Task.Run(()=>Decode(bytes,width),token);
                                    await Task.Run(()=>disk.Store(generation,kind,filename,bytes),token);
                                    break;
                                } catch (Exception) { token.ThrowIfCancellationRequested(); }
                            }
                        } finally { connections.Release(); }
                    }
                }
                if (bitmap == null && local != null) bitmap = Decode(local,width);
                token.ThrowIfCancellationRequested();
                if (bitmap != null) Remember(generation, memoryKey, bitmap);
            }
            token.ThrowIfCancellationRequested();
            target.Source=bitmap;
            if (status != null) {
                status.Text=bitmap==null?"图片暂不可用":"";
                status.Visibility=bitmap==null?Visibility.Visible:Visibility.Collapsed;
            }
        } catch (OperationCanceledException) {}
        catch (Exception) {
            if (status!=null && !token.IsCancellationRequested) status.Text="图片暂不可用";
        } finally { disk.EndRequest(); }
    }
}
