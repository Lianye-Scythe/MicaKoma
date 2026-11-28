using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using MicaKoma.Models;
using MicaKoma.Services;

namespace MicaKoma.ViewModels;

internal sealed partial class LibraryViewModel : ObservableObject
{
    public sealed record RootFolder(string Path)
    {
        public string Name => new DirectoryInfo(Path).Name;
    }
    private readonly LibraryStore store;
    private List<Book> books = [];
    private int columns = 4;
    private string? rootFilter;
    private bool ongoing;
    private List<Book>? parts;
    private readonly Stack<(string Heading, List<Book>? Parts)> trail = new();
    private int navigationVersion;
    public bool InParts => trail.Count > 0;
    private readonly CancellationTokenSource lifetime = new();
    [ObservableProperty] private List<RootFolder> roots = [];
    [ObservableProperty] private List<Book[]> rows = [];
    [ObservableProperty] private string search = "";
    [ObservableProperty] private string heading = "全部漫畫";
    [ObservableProperty] private string countLabel = "";
    [ObservableProperty] private string emptyLabel = "";
    [ObservableProperty] private string activity = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(AddCommand)), NotifyCanExecuteChangedFor(nameof(RescanCommand)), NotifyCanExecuteChangedFor(nameof(BrowseCommand))]
    private bool busy;
    public LibraryViewModel(LibraryStore store) { this.store = store; Reload(); }
    private void Reload() { Roots = store.Roots().Select(path => new RootFolder(path)).ToList(); books = store.Books(); Refresh(); }
    partial void OnSearchChanged(string value) => Refresh();
    public void SetColumns(int value)
    {
        if (columns == value) return;
        columns = value;
        Refresh();
    }
    public void Refresh()
    {
        var result = (parts ?? books).Where(b => (parts != null || rootFilter == null || StringComparer.OrdinalIgnoreCase.Equals(rootFilter, b.Root))
            && (parts != null || !ongoing || b.Progress > 0 && (b.Total == 0 || b.Progress < b.Total))
            && b.Title.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
        Rows = result.Chunk(columns).ToList();
        CountLabel = $"{result.Count} 部作品";
        EmptyLabel = result.Count > 0 ? "" : books.Count == 0 ? "加入存放漫畫的資料夾，封面就會出現在這裡。" :
            ongoing && Search.Length == 0 ? "目前沒有讀到一半的漫畫。" : "找不到符合條件的作品。";
    }
    [RelayCommand] private void ShowAll() => Filter(null, false);
    [RelayCommand] private void ShowOngoing() => Filter(null, true);
    [RelayCommand] private void SelectRoot(string root) => Filter(root, false);
    private void Filter(string? root, bool reading)
    {
        navigationVersion++;
        trail.Clear();
        parts = null;
        OnPropertyChanged(nameof(InParts));
        rootFilter = root;
        ongoing = reading;
        Heading = root == null ? reading ? "閱讀中" : "全部漫畫" : new DirectoryInfo(root).Name;
        Refresh();
    }
    [RelayCommand]
    private void Up()
    {
        navigationVersion++;
        if (!trail.TryPop(out var parent)) return;
        Heading = parent.Heading;
        parts = parent.Parts;
        Search = "";
        OnPropertyChanged(nameof(InParts));
        Refresh();
    }
    [RelayCommand(CanExecute = nameof(Available))]
    private async Task BrowseAsync(Book book)
    {
        if (!book.HasParts) return;
        int version = ++navigationVersion;
        Busy = true;
        Activity = "正在讀取分冊…";
        try
        {
            var children = await Task.Run(() =>
            {
                var children = new LibraryScanner().Scan(book.Key, lifetime.Token, parts: true);
                store.RestoreProgress(children);
                return children;
            }, lifetime.Token);
            if (version != navigationVersion) return;
            trail.Push((Heading, parts));
            parts = children;
            Heading = book.Title;
            Search = "";
            OnPropertyChanged(nameof(InParts));
            Refresh();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        { Activity = e.Message; }
        catch (OperationCanceledException) { }
        finally { Busy = false; if (Activity == "正在讀取分冊…") Activity = ""; }
    }
    private bool Available() => !Busy;
    [RelayCommand(CanExecute = nameof(Available))]
    private async Task AddAsync()
    {
        var dialog = new OpenFolderDialog { Title = "選取存放多部漫畫的根資料夾", Multiselect = true };
        if (dialog.ShowDialog() == true) await ScanAsync(dialog.FolderNames);
    }
    [RelayCommand(CanExecute = nameof(Available))]
    private Task RescanAsync() => ScanAsync(Roots.Select(r => r.Path).ToArray());
    public async Task ScanAsync(string[] folders)
    {
        Busy = true;
        var errors = new List<string>();
        try
        {
            foreach (var root in folders)
            {
                Activity = $"正在掃描　{root}";
                try
                {
                    await Task.Run(() =>
                    {
                        var scanned = new LibraryScanner().Scan(root, lifetime.Token);
                        lifetime.Token.ThrowIfCancellationRequested();
                        store.Replace(root, scanned);
                    }, lifetime.Token);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
                { errors.Add($"{root}：{e.Message}"); }
            }
            if (InParts) Filter(rootFilter, ongoing);
            Reload();
            Activity = string.Join(Environment.NewLine, errors);
        }
        catch (OperationCanceledException) { }
        finally { Busy = false; }
    }
    public void Stop() => lifetime.Cancel();
    public void ReadingClosed(Book book)
    {
        // A background rescan may have replaced the row while its reader was open.
        var indexed = books.Find(b => b.ProgressKey.Equals(book.ProgressKey, StringComparison.OrdinalIgnoreCase));
        if (indexed != null && indexed != book) { indexed.Progress = book.Progress; indexed.Total = book.Total; }
        if (ongoing && parts == null) Refresh();
    }
}
