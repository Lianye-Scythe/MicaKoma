using CommunityToolkit.Mvvm.ComponentModel;

namespace MicaKoma.Models;

public sealed partial class Book : ObservableObject
{
    public required string Root { get; init; }
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string[] Sources { get; init; }
    public string? Thumbnail { get; init; }
    public bool LocalImages { get; init; }
    public string ProgressKey => LocalImages ? Key + "|images" : Key;
    // The scanner emits loose images first, then all child folders and PDFs.
    public bool HasParts => Sources.Length > 0 && !StringComparer.OrdinalIgnoreCase.Equals(Sources[^1], Key) &&
        (ComicPage.IsPdf(Sources[^1]) || !StringComparer.OrdinalIgnoreCase.Equals(System.IO.Path.GetDirectoryName(Sources[^1]), Key));
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Status))] private int progress;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Status))] private int total;
    public string Status => Progress > 0 ? Total > 0 ? $"{Progress} / {Total}" : $"第 {Progress} 頁" :
        Total > 0 ? $"{Total} 頁" : Sources.Length == 1 && ComicPage.IsPdf(Sources[0]) ? "PDF" : "未讀";
}

public sealed record ComicPage(string Path, int Index, double Width, double Height, string Chapter)
{
    public static bool IsPdf(string path) => System.IO.Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
}
