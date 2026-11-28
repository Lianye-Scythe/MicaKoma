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
    internal enum PartLayout { Single, Browsable, Mixed }
    private PartLayout? layout;
    internal PartLayout? StoredLayout { init => layout = value; }
    internal PartLayout Layout => layout ??= InspectSources();
    public bool HasParts => Layout != PartLayout.Single;
    public bool ChooseVolume => Layout == PartLayout.Mixed;

    public string? PartsLabel => ChooseVolume ? "選冊" : null;

    private PartLayout InspectSources()
    {
        if (LocalImages) return PartLayout.Single;
        bool nested = false, directPdf = false, nestedImages = false;
        foreach (var file in Sources)
        {
            if (StringComparer.OrdinalIgnoreCase.Equals(file, Key)) continue;
            bool pdf = ComicPage.IsPdf(file);
            if (StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(file), Key))
                directPdf |= pdf;
            else
            {
                nested = true;
                nestedImages |= !pdf;
            }
            if (directPdf && nestedImages) return PartLayout.Mixed;
        }
        return nested || directPdf ? PartLayout.Browsable : PartLayout.Single;
    }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Status))] private int progress;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Status))] private int total;
    public string Status => Progress > 0 ? Total > 0 ? $"{Progress} / {Total}" : $"第 {Progress} 頁" :
        Total > 0 ? $"{Total} 頁" : Sources.Length == 1 && ComicPage.IsPdf(Sources[0]) ? "PDF" : "未讀";
}

public sealed record ComicPage(string Path, int Index, double Width, double Height, string Chapter)
{
    public static bool IsPdf(string path) => System.IO.Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
}
