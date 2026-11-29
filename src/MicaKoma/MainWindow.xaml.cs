using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using MicaKoma.Models;
using MicaKoma.Services;
using MicaKoma.ViewModels;
using Wpf.Ui.Appearance;

namespace MicaKoma;

public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly LibraryStore store = new();
    private readonly LibraryViewModel library;
    private readonly ViewModels.UpdateViewModel updates;
    private readonly DispatcherTimer save = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private Task pendingSave = Task.CompletedTask;
    private CancellationTokenSource? opening;
    private Book? active;
    private int total;
    private bool full;
    private WindowState previousState;
    private ResizeMode previousResize;
    private Rect previousBounds;

    public MainWindow()
    {
        InitializeComponent();
        SystemThemeWatcher.Watch(this);
        updates = new(store);
        AboutButton.SetBinding(ContentControl.ContentProperty, new System.Windows.Data.Binding(nameof(updates.SidebarLabel)) { Source = updates });
        ContentRendered += async (_, _) => await updates.CheckAsync(automatic: true);
        DataContext = library = new LibraryViewModel(store);
        Reader.WheelSetting = store.LoadWheelSteps();
        Reader.WheelSettingChanged += value =>
        {
            try { store.SaveWheelSteps(value); }
            catch (Microsoft.Data.Sqlite.SqliteException ex) { library.Activity = Strings.Format("WheelSaveFailed", ex.Message); }
        };
        Reader.Back += Back;
        Reader.FullScreen += ToggleFull;
        Reader.PageChanged += page =>
        {
            if (active == null || active.Progress == page) return;
            save.Stop(); save.Start();
        };
        save.Tick += async (_, _) => await AutosaveAsync();
    }
    private void ShowAbout(object sender, RoutedEventArgs e) =>
        new Views.AboutWindow(updates) { Owner = this }.ShowDialog();

    private void WallSize(object sender, SizeChangedEventArgs e) =>
        library?.SetColumns(Math.Max(1, (int)((e.NewSize.Width - 20) / 154)));

    private async void BookClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not Book book || opening != null || library.Busy) return;
        using var cts = new CancellationTokenSource();
        opening = cts;
        Opening.Visibility = Visibility.Visible;
        OpeningText.Text = book.Progress > 1 ? Strings.Format("Locating", book.Progress) : Strings.Get("Opening");
        List<ComicPage> initial = [];
        bool shown = false;
        try
        {
            var clicked = book;
            var selected = await library.ResolveCoverAsync(clicked, cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if (selected == null) return;
            book = selected;
            await Task.Run(() => PageLoader.Index(book, cts.Token, (batch, skipped, done) =>
                Dispatcher.Invoke(() =>
                {
                    cts.Token.ThrowIfCancellationRequested();
                    if (!shown)
                    {
                        initial.AddRange(batch);
                        if (!done && initial.Count < Math.Max(1, book.Progress))
                        {
                            OpeningText.Text = Strings.Format("LocatingCount", book.Progress, initial.Count);
                            return;
                        }
                        if (initial.Count == 0) return;
                        active = book;
                        total = done ? initial.Count : book.Total;
                        Opening.Visibility = Visibility.Collapsed;
                        Shelf.Visibility = Visibility.Collapsed;
                        Reader.Visibility = Visibility.Visible;
                        Reader.UpdateLayout();
                        Reader.Open(book, initial, skipped, done);
                        shown = true;
                        library.RememberSelection(clicked, book);
                    }
                    else
                    {
                        Reader.Append(batch, skipped, done);
                        if (done) total = Reader.PageCount;
                    }
                }, DispatcherPriority.Background, cts.Token)), cts.Token);
            if (!shown && !cts.IsCancellationRequested) throw new InvalidDataException(Strings.Get("NoPages"));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (PageLoader.IsMediaError(ex) || ex is Microsoft.Data.Sqlite.SqliteException)
        {
            if (cts.IsCancellationRequested) return;
            MessageBox.Show(this, ex.Message, Strings.Get("OpenFailed"), MessageBoxButton.OK, MessageBoxImage.Information);
            Back();
        }
        finally
        {
            if (opening == cts) { opening = null; Opening.Visibility = Visibility.Collapsed; }
        }
    }
    private async Task AutosaveAsync()
    {
        save.Stop();
        if (active is not Book book || Reader.PageCount == 0 || !pendingSave.IsCompleted) return;
        int page = Reader.ProgressPage, count = total;
        if (book.Progress == page && book.Total == count) return;
        string key = book.ProgressKey;
        var write = Task.Run(() => store.Save(key, page, count));
        pendingSave = write;
        try
        {
            await write;
            if (pendingSave != write || active != book) return;
            book.Total = count;
            book.Progress = page;
            if (Reader.ProgressPage != page || total != count) save.Start();
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            if (pendingSave == write) library.Activity = Strings.Format("ProgressFailed", ex.Message);
        }
    }

    private void Persist()
    {
        save.Stop();
        if (active == null || Reader.PageCount == 0) return;
        // Finish any older write before committing the final page on exit.
        try { pendingSave.GetAwaiter().GetResult(); }
        catch (Microsoft.Data.Sqlite.SqliteException) { /* Retry the latest position below. */ }
        pendingSave = Task.CompletedTask;
        try
        {
            store.Save(active.ProgressKey, Reader.ProgressPage, total);
            active.Total = total;
            active.Progress = Reader.ProgressPage;
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex) { library.Activity = Strings.Format("ProgressFailed", ex.Message); }
    }
    private void Back()
    {
        opening?.Cancel(); opening = null;
        Opening.Visibility = Visibility.Collapsed;
        Persist();
        if (active != null) library.ReadingClosed(active);
        active = null;
        if (full) ToggleFull();
        Reader.Clear();
        _ = Task.Run(ComicArchives.Release);
        Reader.Visibility = Visibility.Collapsed;
        Shelf.Visibility = Visibility.Visible;
    }
    private void CancelOpening(object sender, RoutedEventArgs e) => Back();
    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        opening?.Cancel();
        library.Stop();
        Persist();
        Reader.Clear();
    }
    private void WindowKey(object sender, KeyEventArgs e)
    {
        if (active == null && opening == null) return;
        if (e.Key == Key.Escape) { Back(); e.Handled = true; }
        else if (active != null && e.Key == Key.F11) { ToggleFull(); e.Handled = true; }
        else if (active != null) e.Handled = Reader.HandleKey(e.Key);
    }
    private void ToggleFull()
    {
        if (!full)
        {
            previousState = WindowState;
            previousResize = ResizeMode;
            previousBounds = RestoreBounds;
            WindowState = WindowState.Normal;
            ResizeMode = ResizeMode.NoResize;
            Titlebar.Visibility = Visibility.Collapsed;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            ResizeMode = previousResize;
            WindowStyle = WindowStyle.SingleBorderWindow;
            if (!previousBounds.IsEmpty)
            {
                Left = previousBounds.Left; Top = previousBounds.Top;
                Width = previousBounds.Width; Height = previousBounds.Height;
            }
            Titlebar.Visibility = Visibility.Visible;
            WindowState = previousState;
        }
        full = !full;
    }
}
