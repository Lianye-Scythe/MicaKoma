using MicaKoma.Models;
using SharpCompress.Archives;
using SharpCompress.Readers;

namespace MicaKoma.Services;

// Paths below an archive are logical book keys. Member names are never used as disk output paths.
internal static class ComicArchives
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private static readonly HashSet<string> Extensions = new(Names) { ".zip", ".cbz", ".rar", ".cbr", ".7z" };
    private static readonly object Gate = new();
    private static Index? current;
    private static readonly Dictionary<string, FileStream> pages = new(Names);
    private static readonly Queue<string> order = new();
    private static IArchive? solidArchive;
    private static IReader? solidReader;
    private static int solidPosition = -1;

    public static bool Supported(string path) => Extensions.Contains(Path.GetExtension(path));

    public static string? Container(string path)
    {
        for (string? dir = path; dir != null; dir = Path.GetDirectoryName(dir))
            if (Supported(dir) && File.Exists(dir)) return dir;
        return null;
    }

    private sealed class Index
    {
        public FileInfo File { get; }
        public long Length { get; }
        public DateTime Modified { get; }
        public Dictionary<string, (string Key, int Position)> Entries { get; } = new(Names);
        public Dictionary<string, HashSet<string>> Children { get; } = new(Names);

        public Index(FileInfo file, CancellationToken token)
        {
            File = file;
            Length = file.Length;
            Modified = file.LastWriteTimeUtc;
            using var archive = ArchiveFactory.OpenArchive(file.FullName);
            var files = new List<(string Relative, string Key, int Position)>();
            int position = -1;
            foreach (var entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                position++;
                if (entry.IsDirectory || entry.IsEncrypted || entry.LinkTarget != null || entry.Key is not string key) continue;
                var relative = key.Replace('/', Path.DirectorySeparatorChar);
                while (relative.StartsWith(@".\", StringComparison.Ordinal)) relative = relative[2..];
                if (!LibraryScanner.IsImage(relative) && !ComicPage.IsPdf(relative)) continue;
                var segments = relative.Split(Path.DirectorySeparatorChar);
                if (segments.Length > 256 || segments.Any(s => s.Length == 0 || s.StartsWith('.') || s.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase)
                    || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) continue;
                files.Add((relative, key, position));
            }
            // A common wrapper directory is packaging, not a chapter.
            var first = files.FirstOrDefault().Relative;
            int cut = first?.IndexOf(Path.DirectorySeparatorChar) + 1 ?? 0;
            if (cut > 0 && !files.All(f => f.Relative.StartsWith(first![..cut], StringComparison.OrdinalIgnoreCase))) cut = 0;
            Children[file.FullName] = new(Names);
            foreach (var f in files)
            {
                var path = Path.Combine(file.FullName, f.Relative[cut..]);
                if (!Entries.TryAdd(path, (f.Key, f.Position))) continue;
                for (string child = path; !Names.Equals(child, file.FullName);)
                {
                    var parent = Path.GetDirectoryName(child)!;
                    if (!Children.TryGetValue(parent, out var children)) Children[parent] = children = new(Names);
                    if (!children.Add(child)) break;
                    child = parent;
                }
            }
        }
    }

    private static Index GetIndex(string container, CancellationToken token)
    {
        var file = new FileInfo(container);
        if (current != null && Names.Equals(container, current.File.FullName) && file.Length == current.Length
            && file.LastWriteTimeUtc == current.Modified) return current;
        Reset();
        return current = new Index(file, token);
    }

    public static void Release()
    {
        lock (Gate) Reset();
    }

    private static void Reset()
    {
        CloseReader();
        current = null;
        foreach (var page in pages.Values) page.Dispose();
        pages.Clear();
        order.Clear();
    }

    private static void CloseReader()
    {
        solidReader?.Dispose();
        solidArchive?.Dispose();
        solidReader = null;
        solidArchive = null;
        solidPosition = -1;
    }

    public static (string[] images, string[] branches) List(string container, string dir, CancellationToken token)
    {
        lock (Gate)
        {
            var index = GetIndex(container, token);
            if (!index.Children.TryGetValue(dir, out var children)) throw new DirectoryNotFoundException(dir);
            var sorted = children.OrderBy(p => Path.GetFileName(p), NaturalOrder.Instance).ToArray();
            return (sorted.Where(p => index.Entries.ContainsKey(p) && LibraryScanner.IsImage(p)).ToArray(),
                sorted.Where(p => index.Children.ContainsKey(p) || ComicPage.IsPdf(p)).ToArray());
        }
    }

    public static bool Exists(string path, bool directory)
    {
        if (Container(path) is not string container) return directory ? Directory.Exists(path) : File.Exists(path);
        lock (Gate)
        {
            var index = GetIndex(container, default);
            return directory ? index.Children.ContainsKey(path) : index.Entries.ContainsKey(path);
        }
    }

    public static FileStream Open(string path, CancellationToken token = default)
    {
        if (Container(path) is not string container) return File.OpenRead(path);
        lock (Gate)
        {
            token.ThrowIfCancellationRequested();
            var index = GetIndex(container, token);
            if (!index.Entries.TryGetValue(path, out var item)) throw new FileNotFoundException(Strings.Get("ArchiveMissing"), path);
            if (!pages.TryGetValue(path, out var page))
            {
                string temp = Path.Combine(Path.GetTempPath(), "micakoma-" + Guid.NewGuid().ToString("N"));
                page = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete,
                    81920, FileOptions.DeleteOnClose);
                try
                {
                    Extract(container, item, page, token);
                    page.Flush();
                    pages.Add(path, page);
                    order.Enqueue(path);
                }
                catch { page.Dispose(); CloseReader(); throw; }
                while (order.Count > 8)
                    if (pages.Remove(order.Dequeue(), out var old)) old.Dispose();
            }
            return new FileStream(page.Name, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }
    }

    private static void Extract(string container, (string Key, int Position) item, Stream target, CancellationToken token)
    {
        if (solidReader != null && solidPosition >= item.Position) CloseReader();
        if (solidReader == null)
        {
            var archive = ArchiveFactory.OpenArchive(container);
            if (!archive.IsSolid)
            {
                using (archive)
                using (var input = archive.Entries.First(e => e.Key == item.Key).OpenEntryStream())
                    Copy(input, target, token);
                return;
            }
            solidArchive = archive;
            solidReader = archive.ExtractAllEntries();
        }
        while (solidReader.MoveToNextEntry())
        {
            token.ThrowIfCancellationRequested();
            solidPosition++;
            if (solidReader.Entry.Key != item.Key) continue;
            using var input = solidReader.OpenEntryStream();
            Copy(input, target, token);
            return;
        }
        throw new InvalidDataException(Strings.Get("ArchiveEntryMissing"));
    }

    private static void Copy(Stream input, Stream output, CancellationToken token)
    {
        byte[] buffer = new byte[81920];
        int read;
        while ((read = input.Read(buffer)) != 0)
        {
            token.ThrowIfCancellationRequested();
            output.Write(buffer, 0, read);
        }
    }
}
