using System.Collections.ObjectModel;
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
        public string RemoveLabel => Strings.Format("RemoveNamed", Name);
        public string Name => new DirectoryInfo(Path).Name;
    }
    private readonly LibraryStore store;
    private List<Book> books = [];
    private int columns = 4;
    private string? rootFilter;
    private bool ongoing;
    private List<Book>? parts;
    private readonly Stack<(string Heading, List<Book>? Parts, Book Parent)> trail = new();
    private int navigationVersion;
    private Book[] activeParents = [];
    public bool InParts => trail.Count > 0;
    private readonly CancellationTokenSource lifetime = new();
    [ObservableProperty] private ObservableCollection<RootFolder> roots = [];
    [ObservableProperty] private List<Book[]> rows = [];
    [ObservableProperty] private string search = "";
    [ObservableProperty] private string heading = Strings.Get("AllBooks");
    [ObservableProperty] private string countLabel = "";
    [ObservableProperty] private string emptyLabel = "";
    [ObservableProperty] private string activity = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(AddCommand)), NotifyCanExecuteChangedFor(nameof(RemoveRootCommand)), NotifyCanExecuteChangedFor(nameof(RescanCommand)), NotifyCanExecuteChangedFor(nameof(BrowseCommand))]
    private bool busy;
    public LibraryViewModel(LibraryStore store) { this.store = store; Reload(); }
    private void Reload() { Roots = new(store.Roots().Select(path => new RootFolder(path))); books = store.Books(); Refresh(); }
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
        CountLabel = Strings.Format("BookCount", result.Count);
        EmptyLabel = result.Count > 0 ? "" : books.Count == 0 ? Strings.Get("EmptyLibrary") :
            ongoing && Search.Length == 0 ? Strings.Get("EmptyReading") : Strings.Get("NoMatches");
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
        Heading = root == null ? reading ? Strings.Get("Reading") : Strings.Get("AllBooks") : new DirectoryInfo(root).Name;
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
    private Task BrowseAsync(Book book) => ShowPartsAsync(book, lifetime.Token);

    private async Task ShowPartsAsync(Book book, CancellationToken token)
    {
        if (!book.HasParts) return;
        int version = ++navigationVersion;
        Busy = true;
        Activity = Strings.Get("LoadingVolumes");
        try
        {
            var children = await Task.Run(() =>
            {
                var children = new LibraryScanner().Scan(book.Key, token, parts: true, splitMixed: book.ChooseVolume);
                store.RestoreProgress(children);
                return children;
            }, token);
            token.ThrowIfCancellationRequested();
            if (version != navigationVersion) return;
            trail.Push((Heading, parts, book));
            parts = children;
            Heading = book.Title;
            Search = "";
            OnPropertyChanged(nameof(InParts));
            Refresh();
        }
        catch (Exception e) when (PageLoader.IsMediaError(e) || e is Microsoft.Data.Sqlite.SqliteException)
        { Activity = e.Message; }
        catch (OperationCanceledException) { }
        finally { Busy = false; if (Activity == Strings.Get("LoadingVolumes")) Activity = ""; }
    }
    public async Task<Book?> ResolveCoverAsync(Book book, CancellationToken token)
    {
        if (!book.ChooseVolume) return book;
        var selected = await Task.Run(() =>
        {
            if (store.LastVolume(book.Key) is not string saved) return null;
            bool local = saved.EndsWith("|images", StringComparison.Ordinal);
            string path = local ? saved[..^7] : saved;
            bool pdf = !local && ComicPage.IsPdf(path) && ComicArchives.Exists(path, directory: false);
            if (!pdf && !ComicArchives.Exists(path, directory: true)) return null;
            string prefix = Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;
            var sources = book.Sources.Where(file => local
                ? !ComicPage.IsPdf(file) && StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(file), path)
                : pdf ? StringComparer.OrdinalIgnoreCase.Equals(file, path)
                : file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (sources.Length == 0) return null;
            var part = new Book { Root = book.Key, Key = path, Title = local ? Strings.Get("LocalImages") : Path.GetFileName(path),
                Sources = sources, LocalImages = local, Total = sources.Any(ComicPage.IsPdf) ? 0 : sources.Length };
            if (part.ChooseVolume) return null;
            store.RestoreProgress([part]);
            return part;
        }, token);
        token.ThrowIfCancellationRequested();
        if (selected == null) await ShowPartsAsync(book, token);
        return selected;
    }

    public void RememberSelection(Book clicked, Book selected)
    {
        activeParents = trail.Select(entry => entry.Parent).Append(clicked).Where(b => b.ChooseVolume).ToArray();
        foreach (var parent in activeParents)
            store.RememberVolume(parent.Key, selected.ProgressKey);
    }

    [RelayCommand(CanExecute = nameof(Available))]
    private async Task RemoveRootAsync(RootFolder folder)
    {
        Busy = true;
        try
        {
            await Task.Run(() => store.RemoveRoot(folder.Path), lifetime.Token);
            var paths = StringComparer.OrdinalIgnoreCase;
            Roots.Remove(folder);
            books.RemoveAll(book => paths.Equals(book.Root, folder.Path));
            if (paths.Equals(rootFilter, folder.Path) || trail.Any(entry => paths.Equals(entry.Parent.Root, folder.Path)))
                Filter(null, false);
            else Refresh();
            Activity = Strings.Format("Removed", folder.Name);
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex) { Activity = Strings.Format("RemoveFailed", ex.Message); }
        catch (OperationCanceledException) { }
        finally { Busy = false; }
    }

    private bool Available() => !Busy;
    [RelayCommand(CanExecute = nameof(Available))]
    private async Task AddAsync()
    {
        var dialog = new OpenFolderDialog { Title = Strings.Get("PickFolder"), Multiselect = true };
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
                Activity = Strings.Format("Scanning", root);
                try
                {
                    await Task.Run(() =>
                    {
                        var scanner = new LibraryScanner();
                        var scanned = scanner.Scan(root, lifetime.Token);
                        errors.AddRange(scanner.Warnings);
                        lifetime.Token.ThrowIfCancellationRequested();
                        store.Replace(root, scanned);
                    }, lifetime.Token);
                }
                catch (Exception e) when (PageLoader.IsMediaError(e) || e is Microsoft.Data.Sqlite.SqliteException)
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
        foreach (var parent in activeParents)
        {
            parent.Progress = book.Progress;
            parent.Total = book.Total;
        }
        activeParents = [];
        if (ongoing && parts == null) Refresh();
    }
}
