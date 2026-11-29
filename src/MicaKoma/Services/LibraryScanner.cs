using System.Runtime.InteropServices;
using MicaKoma.Models;

namespace MicaKoma.Services;

internal sealed class NaturalOrder : IComparer<string>
{
    public static readonly NaturalOrder Instance = new();
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int StrCmpLogicalW(string a, string b);
    public int Compare(string? a, string? b) => StrCmpLogicalW(a ?? "", b ?? "");
}

internal sealed class LibraryScanner
{
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".webp", ".bmp" };
    private static readonly HashSet<string> Covers = new(StringComparer.OrdinalIgnoreCase)
        { "cover", "front", "folder", "封面", "表紙" };
    private static readonly EnumerationOptions Options = new()
    {
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        IgnoreInaccessible = false
    };

    public static bool IsImage(string path) => Images.Contains(Path.GetExtension(path));
    public List<string> Warnings { get; } = [];

    private static (string[] images, string[] branches) List(string dir, CancellationToken token)
    {
        if (ComicArchives.Container(dir) is string container) return ComicArchives.List(container, dir, token);
        var entries = new DirectoryInfo(dir).GetFileSystemInfos("*", Options)
            .Where(e => !e.Name.Equals(".cache", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.Name, NaturalOrder.Instance).ToArray();
        return (entries.OfType<FileInfo>().Where(e => Images.Contains(e.Extension)).Select(e => e.FullName).ToArray(),
            entries.Where(e => e is DirectoryInfo || ComicPage.IsPdf(e.Name) || ComicArchives.Supported(e.Name)).Select(e => e.FullName).ToArray());
    }

    public List<Book> Scan(string root, CancellationToken token, bool parts = false, bool splitMixed = false)
    {
        try { return ScanCore(root, token, parts, splitMixed); }
        finally { ComicArchives.Release(); }
    }

    private List<Book> ScanCore(string root, CancellationToken token, bool parts, bool splitMixed)
    {
        var books = new List<Book>();
        var (loose, entries) = List(root, token);
        if (splitMixed && Jacket(loose, entries) is string coverFile)
            loose = loose.Where(file => file != coverFile).ToArray();
        if (loose.Length > 0)
        {
            // Browsing a directory exposes every loose image, even a presumed jacket.
            Add(root, parts ? Strings.Get("LocalImages") : new DirectoryInfo(root).Name, loose, PickCover(loose), parts);
        }
        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            if (ComicPage.IsPdf(entry) && ComicArchives.Exists(entry, directory: false)) { Add(entry, splitMixed ? Path.GetFileName(entry) : Path.GetFileNameWithoutExtension(entry), [entry], entry); continue; }
            var sources = new List<string>();
            string? cover = null;
            VisitBranch(entry);
            if (sources.Count > 0) Add(entry, ComicArchives.Supported(entry) && File.Exists(entry) ? Path.GetFileNameWithoutExtension(entry) : Path.GetFileName(entry), sources.ToArray(), cover ?? sources[0]);

            void VisitBranch(string dir)
            {
                if (!ComicArchives.Supported(dir) || !File.Exists(dir)) { Visit(dir); return; }
                try
                {
                    int before = sources.Count;
                    Visit(dir);
                    if (sources.Count == before) Warnings.Add(Strings.Format("ArchiveEmpty", dir));
                }
                catch (Exception ex) when (PageLoader.IsMediaError(ex))
                { Warnings.Add($"{dir}：{ex.Message}"); }
            }

            void Visit(string dir)
            {
                token.ThrowIfCancellationRequested();
                var (images, branches) = List(dir, token);
                var jacket = Jacket(images, branches);
                cover ??= jacket ?? images.FirstOrDefault();
                var before = sources.Count;
                sources.AddRange(images.Where(p => p != jacket));
                foreach (var branch in branches)
                {
                    if (ComicPage.IsPdf(branch) && ComicArchives.Exists(branch, directory: false)) { sources.Add(branch); cover ??= branch; }
                    else VisitBranch(branch);
                }
                if (sources.Count == before && jacket != null) sources.Add(jacket);
            }
        }
        return books;

        void Add(string key, string title, string[] sources, string? cover, bool localImages = false)
        {
            token.ThrowIfCancellationRequested();
            string? thumb = null;
            foreach (var candidate in sources.Prepend(cover).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
            {
                token.ThrowIfCancellationRequested();
                try { thumb = PageLoader.Thumbnail(candidate, token); break; }
                catch (Exception e) when (PageLoader.IsMediaError(e)) { }
            }
            books.Add(new Book { Root = root, Key = key, Title = title, Sources = sources, Thumbnail = thumb, LocalImages = localImages,
                Total = sources.Any(ComicPage.IsPdf) ? 0 : sources.Length });
        }
    }

    private static bool IsCover(string file) => Covers.Contains(Path.GetFileNameWithoutExtension(file));
    private static string? Jacket(string[] images, string[] branches) =>
        images.FirstOrDefault(IsCover) ?? (branches.Length > 0 && images.Length == 1 ? images[0] : null);
    private static string? PickCover(string[] files) => files.FirstOrDefault(IsCover) ?? files.FirstOrDefault();
}
