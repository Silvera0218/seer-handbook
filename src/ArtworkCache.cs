using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

internal sealed class ArtworkCacheUsage {
    internal long Files, Bytes, MemoryImages, MemoryBytes;
    internal int ActiveRequests;
    internal int Errors;
    internal string FirstError;

    internal void Error(Exception ex) {
        Errors++;
        if (FirstError == null) FirstError = ex.Message;
    }

    internal static string Size(long bytes) {
        if (bytes < 1024) return bytes.ToString("N0") + " B";
        if (bytes < 1024L * 1024) return (bytes / 1024d).ToString("0.#") + " KB";
        if (bytes < 1024L * 1024 * 1024) return (bytes / (1024d * 1024)).ToString("0.#") + " MB";
        return (bytes / (1024d * 1024 * 1024)).ToString("0.##") + " GB";
    }
}

// Only filenames produced by the two image stores are cache entries. The preview
// root also contains Originals, so a recursive walk of that root would be unsafe.
internal sealed class ArtworkCache {
    static readonly string[] previewGroups = { "body", "half", "head", "suit", "cloth", "mark" };
    static readonly Regex previewFile = new Regex(@"\A[1-9][0-9]{0,9}-[0-9a-fA-F]{16}\.img\z", RegexOptions.CultureInvariant);
    static readonly Regex originalFile = new Regex(@"\A[0-9a-f]{40}\.(?:png|webp)\z", RegexOptions.CultureInvariant);
    static readonly Regex unfinished = new Regex(@"\.[0-9a-f]{32}\.tmp\z", RegexOptions.CultureInvariant);
    readonly object gate = new object();
    readonly bool originals;
    readonly string directory;
    int generation;
    int activeRequests;

    internal ArtworkCache(string directory, bool originals) {
        string full = Path.GetFullPath(directory);
        if (string.Equals(full.TrimEnd(Path.DirectorySeparatorChar), Path.GetPathRoot(full).TrimEnd(Path.DirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("图片缓存目录不能是驱动器根目录");
        this.directory = full.TrimEnd(Path.DirectorySeparatorChar);
        this.originals = originals;
    }

    internal int Generation { get { return Volatile.Read(ref generation); } }
    internal int BeginRequest() {
        int epoch = Generation;
        Interlocked.Increment(ref activeRequests);
        return epoch;
    }
    internal void EndRequest() { Interlocked.Decrement(ref activeRequests); }

    bool Managed(string name) { return (originals ? originalFile : previewFile).IsMatch(name); }

    bool ManagedOrInterrupted(string name) {
        if (Managed(name)) return true;
        var suffix = unfinished.Match(name);
        return suffix.Success && Managed(name.Substring(0, suffix.Index));
    }

    string FilePath(string group, string name) {
        if (!Managed(name)) return null;
        if (originals) return group == null ? Path.Combine(directory, name) : null;
        return Array.IndexOf(previewGroups, group) >= 0 ? Path.Combine(directory, group, name) : null;
    }

    // Check every existing component, including ancestors of a redirected app-data
    // directory. Stop before touching any reparse point or files reached through it.
    static void CheckPath(string path) {
        var parts = new Stack<string>();
        for (string part = path; part != null; part = Path.GetDirectoryName(part)) parts.Push(part);
        while (parts.Count > 0) {
            string part = parts.Pop();
            FileAttributes attributes;
            try { attributes = File.GetAttributes(part); }
            catch (FileNotFoundException) { return; }
            catch (DirectoryNotFoundException) { return; }
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("已跳过链接路径 " + part);
        }
    }

    internal byte[] Read(string group, string name) {
        string path = FilePath(group, name);
        if (path == null) return null;
        try {
            CheckPath(path);
            return File.ReadAllBytes(path);
        } catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    internal void Store(int requestGeneration, string group, string name, byte[] bytes) {
        string path = FilePath(group, name);
        if (path == null) return;
        lock (gate) {
            if (requestGeneration != Generation) return;
            try {
                CheckPath(path);
                ArtImages.WriteAtomically(path, bytes);
            } catch (IOException) {}
            catch (UnauthorizedAccessException) {}
        }
    }

    internal ArtworkCacheUsage Measure() {
        lock (gate) {
            var usage = Visit(false);
            usage.ActiveRequests = Volatile.Read(ref activeRequests);
            return usage;
        }
    }

    internal ArtworkCacheUsage Clear(Action clearMemory) {
        lock (gate) {
            Interlocked.Increment(ref generation);
            if (clearMemory != null) clearMemory();
            return Visit(true);
        }
    }

    ArtworkCacheUsage Visit(bool clear) {
        var usage = new ArtworkCacheUsage();
        foreach (string group in originals ? new string[] { null } : previewGroups) {
            string folder = group == null ? directory : Path.Combine(directory, group);
            try {
                CheckPath(folder);
                foreach (string path in Directory.GetFiles(folder)) {
                    if (!ManagedOrInterrupted(Path.GetFileName(path))) continue;
                    try {
                        CheckPath(path);
                        long bytes = new FileInfo(path).Length;
                        if (clear) File.Delete(path);
                        usage.Files++;
                        usage.Bytes += bytes;
                    } catch (FileNotFoundException) {}
                    catch (IOException ex) { usage.Error(ex); }
                    catch (UnauthorizedAccessException ex) { usage.Error(ex); }
                }
            } catch (DirectoryNotFoundException) {}
            catch (IOException ex) { usage.Error(ex); }
            catch (UnauthorizedAccessException ex) { usage.Error(ex); }
        }
        return usage;
    }
}
