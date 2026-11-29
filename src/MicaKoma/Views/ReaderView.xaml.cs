using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MicaKoma.Models;
using MicaKoma.Services;

namespace MicaKoma.Views;

public partial class ReaderView : UserControl
{
    private sealed record Chapter(string Name, int First);
    private sealed class Slot
    {
        public readonly Image Image = new() { Stretch = Stretch.Fill };
        public readonly CancellationTokenSource Cancel = new();
        public CancellationTokenSource? Decode;
        public int RequestedWidth = -1;
        public TextBlock? Error;
    }

    private readonly Dictionary<int, Slot> slots = [];
    private readonly List<ComicPage> pages = [];
    private readonly System.Collections.ObjectModel.ObservableCollection<Chapter> chapters = [];
    // Prefix sums at 100%. Zoom frames change a scalar, never all page positions.
    private readonly PageOffsets starts = new();
    private readonly Dictionary<int, ComicPage> measuredPages = [];
    private readonly DispatcherTimer hide = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool updating, complete, reflowQueued, animating, zoomMotion;
    private int current, mode, generation;
    private double scale = 1, targetScale, targetY, motionY, motionX;
    private int previousFirst = -1, previousLast = -1, previousCurrent = -1;
    private int direction = 1, previousDirection;
    private TimeSpan lastPresentation = TimeSpan.MinValue;
    private Point pivot;
    private long lastFrame;
    private const int PrecisionIdleMs = 180;
    private readonly DispatcherTimer precisionIdle = new() { Interval = TimeSpan.FromMilliseconds(PrecisionIdleMs) };
    private long precisionInputTime;
    private string title = "";
    public event Action? Back;
    public event Action? FullScreen;
    public event Action<int>? PageChanged;
    public event Action<int>? WheelSettingChanged;
    public int WheelSetting { get => WheelSteps.SelectedIndex; set => WheelSteps.SelectedIndex = Math.Clamp(value, 0, 12); }
    public int PageCount => pages.Count;
    public int PageNumberValue => current + 1;
    public int ProgressPage => mode == 2 && current + 2 == pages.Count && complete ? pages.Count : PageNumberValue;
    private double ViewWidth => Math.Max(1, Scroll.ActualWidth);
    private double ViewHeight => Math.Max(1, Scroll.ActualHeight);
    private bool FitHeight => Fit.SelectedIndex == 1;

    public ReaderView()
    {
        InitializeComponent();
        precisionIdle.Tick += (_, _) => EndPrecision();
        WheelSteps.Items.Add(new ComboBoxItem());
        for (int n = 1; n <= 12; n++) WheelSteps.Items.Add(Strings.Format("Steps", n));
        WheelSteps.SelectedIndex = 0;
        UpdateWheelLabel();
        Chapters.ItemsSource = chapters;
        hide.Tick += (_, _) =>
        {
            if (TopBar.IsMouseOver || BottomBar.IsMouseOver || Chapters.IsDropDownOpen || Mode.IsDropDownOpen || Fit.IsDropDownOpen || WheelSteps.IsDropDownOpen) return;
            hide.Stop();
            TopBar.Visibility = BottomBar.Visibility = Visibility.Collapsed;
        };
        Scroll.ManipulationStarting += (_, _) => { EndPrecision(); StopMotion(); };
        Unloaded += (_, _) => { EndPrecision(); StopMotion(); };
    }

    public void Open(Book book, List<ComicPage> metadata, int skipped, bool done)
    {
        Clear();
        title = book.Title;
        Append(metadata, skipped, done);
        Go(Math.Clamp(book.Progress - 1, 0, pages.Count - 1));
        ShowTools();
        Focus();
    }

    public void Append(List<ComicPage> batch, int skipped, bool done)
    {
        foreach (var page in batch)
        {
            if (pages.Count == 0 || pages[^1].Chapter != page.Chapter) chapters.Add(new(page.Chapter, pages.Count));
            pages.Add(page);
            starts.Append(BaseHeight(page) + 2);
        }
        complete = done;
        BookTitle.Text = title + (skipped > 0 ? Strings.Format("Skipped", skipped) : "") + (done ? "" : Strings.Get("Indexing"));
        updating = true;
        PageSlider.Maximum = Math.Max(1, pages.Count);
        updating = false;
        SetExtent();
        Refresh(animating ? motionY : Viewport.VerticalOffset, true);
    }

    public void Clear()
    {
        EndPrecision();
        StopMotion();
        hide.Stop();
        generation++;
        reflowQueued = false;
        foreach (var i in slots.Keys.ToArray()) Remove(i);
        pages.Clear(); chapters.Clear(); starts.Clear(); measuredPages.Clear();
        previousFirst = previousLast = previousCurrent = -1;
        direction = 1;
        current = 0;
        Paper.Height = 0;
        Scroll.ScrollToHorizontalOffset(0);
    }

    private static double Ratio(ComicPage p) => p.Width > 0 ? p.Height / p.Width : 1.45;
    private double BaseWidth(ComicPage p)
    {
        var available = ViewWidth / (mode == 2 ? 2 : 1);
        return FitHeight || mode != 0 ? Math.Min(available, ViewHeight / Ratio(p)) : available;
    }
    private double BaseHeight(ComicPage p) => BaseWidth(p) * Ratio(p);
    private void SetExtent()
    {
        if (pages.Count == 0) return;
        Paper.Width = Math.Max(ViewWidth, ViewWidth * scale);
        double h = mode == 0 ? starts[^1] - 2 : BaseHeight(pages[current]);
        if (mode == 2 && current + 1 < pages.Count) h = Math.Max(h, BaseHeight(pages[current + 1]));
        double lastPageExtent = mode == 0 ? starts[pages.Count - 1] * scale + ViewHeight : ViewHeight;
        Paper.Height = Math.Max(lastPageExtent, h * scale);
    }
    private int At(double y) => starts.PageAt(y / scale + 1e-8);
    private double PagePosition(double y)
    {
        int i = At(y);
        return i + Math.Clamp((y / scale - starts[i]) / (starts[i + 1] - starts[i]), 0, 1);
    }
    private double OffsetAt(double position)
    {
        position = Math.Clamp(position, 0, pages.Count);
        int i = Math.Min((int)position, pages.Count - 1);
        return (starts[i] + (position - i) * (starts[i + 1] - starts[i])) * scale;
    }
    private void Reflow(bool rebuild = true)
    {
        if (pages.Count == 0) return;
        double offset = animating ? motionY : Viewport.VerticalOffset;
        double focus = zoomMotion ? pivot.Y : 0;
        double position = PagePosition(offset + focus);
        double destination = PagePosition(targetY);
        foreach (var (index, measured) in measuredPages)
        {
            if (!rebuild) starts.Adjust(index, BaseHeight(measured) - BaseHeight(pages[index]));
            pages[index] = measured;
        }
        measuredPages.Clear();
        if (rebuild)
        {
            starts.Clear();
            foreach (var p in pages) starts.Append(BaseHeight(p) + 2);
        }
        SetExtent();
        double y = mode == 0 ? Math.Clamp(OffsetAt(position) - focus, 0, Paper.Height - ViewHeight) : offset;
        if (animating)
        {
            targetY = Math.Clamp(OffsetAt(destination), 0, Paper.Height - ViewHeight);
            motionY = y;
        }
        if (Math.Abs(y - offset) > .001) MoveAndPublish(y);
        Refresh(y, true);
    }
    private void QueueReflow()
    {
        if (reflowQueued) return;
        reflowQueued = true;
        int version = generation;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            if (version != generation) return;
            reflowQueued = false;
            Reflow(false);
        });
    }
    private void Go(int index)
    {
        if (pages.Count == 0) return;
        EndPrecision();
        StopMotion();
        if (index != current) direction = index > current ? 1 : -1;
        current = Math.Clamp(index, 0, pages.Count - 1);
        if (mode == 2) current -= current % 2;
        SetExtent();
        double y = mode == 0 ? starts[current] * scale : 0;
        MoveAndPublish(y);
        Refresh(y, true);
    }
    private void Refresh(double offset, bool force = false)
    {
        if (pages.Count == 0 || Scroll.ActualHeight <= 0) return;
        int first = mode == 0 ? At(offset) : current;
        int last = mode == 0 ? At(offset + ViewHeight - .01) : Math.Min(pages.Count - 1, first + (mode == 2 ? 1 : 0));
        if (mode == 0) current = offset > 0 && offset + ViewHeight >= Paper.Height - .5 ? last : first;
        if (!force && previousFirst == first && previousLast == last && previousCurrent == current && previousDirection == direction) return;
        bool updatePage = force || previousCurrent != current;
        previousDirection = direction;
        previousFirst = first; previousLast = last; previousCurrent = current;
        int before = mode == 0 ? direction < 0 ? 3 : 1 : 0;
        int after = mode == 0 ? direction > 0 ? 3 : 1 : 0;
        foreach (var i in slots.Keys.ToArray())
        {
            if (i >= first - before && i <= last + after) continue;
            if (mode == 0 && slots[i].Image.Source != null && i >= first - 3 && i <= last + 3)
            {
                if (force) Place(i, load: false);
            }
            else Remove(i);
        }
        // Existing slots already have their geometry and an active load request.
        void EnsurePage(int index)
        {
            if (force || !slots.ContainsKey(index)) Place(index);
        }
        for (int i = first; i <= last; i++) EnsurePage(i);
        if (mode == 0)
        {
            int leading = direction > 0 ? last : first;
            for (int d = 1; d <= 3; d++)
            {
                int index = leading + direction * d;
                if (index >= 0 && index < pages.Count) EnsurePage(index);
            }
            int trailing = direction > 0 ? first - 1 : last + 1;
            if (trailing >= 0 && trailing < pages.Count) EnsurePage(trailing);
        }
        if (!updatePage) return;
        updating = true;
        PageSlider.Value = current + 1;
        string range = mode == 2 && last > first ? $"{first + 1}–{last + 1}" : $"{current + 1}";
        PageNumber.Text = $"{range} / {pages.Count}{(complete ? "" : "+")}";
        var selected = Chapters.SelectedItem as Chapter;
        int next = Chapters.SelectedIndex + 1;
        if (selected == null || current < selected.First || next < chapters.Count && current >= chapters[next].First)
            Chapters.SelectedItem = chapters.Last(c => c.First <= current);
        updating = false;
        PageChanged?.Invoke(current + 1);
    }
    private void Place(int index, bool load = true)
    {
        var p = pages[index];
        double w = BaseWidth(p) * scale, h = w * Ratio(p);
        double x = mode == 2 ? Paper.Width / 2 - (index % 2 == 0 ? 0 : w) : (Paper.Width - w) / 2;
        double y = mode == 0 ? starts[index] * scale : (Paper.Height - h) / 2;
        if (!slots.TryGetValue(index, out var slot))
        {
            slots[index] = slot = new();
            Paper.Children.Add(slot.Image);
        }
        slot.Image.Width = w; slot.Image.Height = h;
        Canvas.SetLeft(slot.Image, x); Canvas.SetTop(slot.Image, y);
        if (slot.Error != null)
        {
            Canvas.SetLeft(slot.Error, x); Canvas.SetTop(slot.Error, y);
            return;
        }
        if (!load) return;
        if (p.Width <= 0)
        {
            if (slot.RequestedWidth < 0) { slot.RequestedWidth = 0; _ = Measure(index, p, slot); }
            return;
        }
        int pixels = PageLoader.DecodeWidth(p, w * VisualTreeHelper.GetDpi(this).DpiScaleX);
        if (slot.RequestedWidth == pixels || zoomMotion && slot.RequestedWidth > 0) return;
        slot.Decode?.Cancel();
        slot.RequestedWidth = pixels;
        _ = Fill(p, slot, pixels);
    }
    private async Task Measure(int index, ComicPage p, Slot slot)
    {
        var token = slot.Cancel.Token;
        try
        {
            var measured = await PageLoader.MeasureAsync(p, token);
            if (token.IsCancellationRequested) return;
            // A portrait image can change width without changing its fit-height page span.
            // Only the measured slot needs a new width and bitmap in that case.
            if (mode == 0 && Math.Abs(BaseHeight(p) - BaseHeight(measured)) < 1e-8)
            {
                pages[index] = measured;
                Place(index);
                return;
            }
            measuredPages[index] = measured;
            QueueReflow();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (PageLoader.IsMediaError(e)) { ShowError(p, slot, token); }
    }
    private async Task Fill(ComicPage p, Slot slot, int pixels)
    {
        using var request = new CancellationTokenSource();
        slot.Decode = request;
        var token = request.Token;
        try
        {
            var bitmap = await PageLoader.LoadAsync(p, pixels, token);
            if (!token.IsCancellationRequested && slot.RequestedWidth == pixels) slot.Image.Source = bitmap;
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (PageLoader.IsMediaError(e)) { if (slot.RequestedWidth == pixels) ShowError(p, slot, token); }
        finally { if (slot.Decode == request) slot.Decode = null; }
    }
    private void ShowError(ComicPage p, Slot slot, CancellationToken token)
    {
        if (token.IsCancellationRequested || slot.Error != null) return;
        slot.Error = new TextBlock { Text = Strings.Format("Unreadable", Path.GetFileName(p.Path)), Foreground = Brushes.White };
        Canvas.SetLeft(slot.Error, Canvas.GetLeft(slot.Image)); Canvas.SetTop(slot.Error, Canvas.GetTop(slot.Image));
        Paper.Children.Add(slot.Error);
    }
    private void Remove(int index)
    {
        var slot = slots[index];
        slot.Decode?.Cancel();
        slot.Cancel.Cancel(); slot.Cancel.Dispose();
        slot.Image.Source = null;
        Paper.Children.Remove(slot.Image);
        if (slot.Error != null) Paper.Children.Remove(slot.Error);
        slots.Remove(index);
    }

    private void MoveAndPublish(double y)
    {
        Viewport.MoveTo(y);
        Viewport.PublishOffset();
    }

    private void ReaderSize(object sender, SizeChangedEventArgs e)
    {
        UpdateWheelLabel();
        Reflow();
    }
    private void Scrolled(object sender, ScrollChangedEventArgs e)
    {
        if (animating) return;
        Refresh(Viewport.VerticalOffset);
    }
    private void ModeChanged(object sender, SelectionChangedEventArgs e)
    {
        int anchor = current;
        mode = Mode.SelectedIndex;
        if (WheelSteps != null) WheelSteps.Visibility = mode == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (pages.Count == 0) return;
        if (mode == 2) current -= current % 2;
        Reflow(); Go(anchor);
    }
    private void FitChanged(object sender, SelectionChangedEventArgs e)
    {
        if (pages.Count == 0) return;
        int anchor = current;
        StopMotion();
        scale = 1; ShowScale(); UpdateWheelLabel(); Reflow(); Go(anchor);
    }
    private void ShowScale()
    {
        updating = true; Zoom.Value = scale * 100; updating = false;
        WidthLabel.Text = Strings.Format("ZoomValue", scale);
    }
    private void ZoomChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (updating || pages.Count == 0) return;
        ZoomTo(e.NewValue / 100, new Point(ViewWidth / 2, ViewHeight / 2));
    }
    private void ChapterChanged(object sender, SelectionChangedEventArgs e) { if (!updating && Chapters.SelectedItem is Chapter c) Go(c.First); }
    private void Jump(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!updating) Go((int)e.NewValue - 1); }
    private void Next(object sender, RoutedEventArgs e) => Turn(1);
    private void Previous(object sender, RoutedEventArgs e) => Turn(-1);
    private void Turn(int direction) => Go(current + direction * (mode == 2 ? 2 : 1));
    private void BackClick(object sender, RoutedEventArgs e) => Back?.Invoke();
    private void FullClick(object sender, RoutedEventArgs e) => FullScreen?.Invoke();
    private void ShowTools()
    {
        TopBar.Visibility = BottomBar.Visibility = Visibility.Visible;
        hide.Stop(); hide.Start();
    }
    private void ReaderMouseMove(object sender, MouseEventArgs e)
    {
        double y = e.GetPosition(this).Y;
        if (y < 65 || y > ActualHeight - 65) ShowTools();
    }
    private void RevealTools(object sender, MouseButtonEventArgs e) => ShowTools();

    private void BeginMotion(bool zoom)
    {
        if (animating && zoomMotion == zoom) return;
        double y = animating ? motionY : Viewport.VerticalOffset;
        double x = animating && zoomMotion ? motionX : Scroll.HorizontalOffset;
        EndPrecision();
        StopMotion();
        animating = true; zoomMotion = zoom;
        motionY = targetY = y;
        motionX = x;
        targetScale = scale;
        lastFrame = Stopwatch.GetTimestamp();
        lastPresentation = TimeSpan.MinValue;
        CompositionTarget.Rendering += Frame;
    }
    private void StopMotion()
    {
        if (animating)
        {
            CompositionTarget.Rendering -= Frame;
            Viewport.PublishOffset();
        }
        animating = zoomMotion = false;
    }
    private void ZoomTo(double target, Point point)
    {
        BeginMotion(true);
        targetScale = Math.Clamp(target, .2, 4);
        pivot = point;
    }
    private void ScrollBy(double distance)
    {
        if (distance != 0) direction = Math.Sign(distance);
        BeginMotion(false);
        targetY = Math.Clamp(targetY + distance, 0, Math.Max(0, Paper.Height - ViewHeight));
    }
    private void Frame(object? sender, EventArgs e)
    {
        var time = ((RenderingEventArgs)e).RenderingTime;
        if (time == lastPresentation) return;
        lastPresentation = time;
        long now = Stopwatch.GetTimestamp();
        double elapsedMs = Stopwatch.GetElapsedTime(lastFrame, now).TotalMilliseconds;
        double t = 1 - Math.Exp(-.018 * elapsedMs);
        lastFrame = now;
        bool finished;
        if (zoomMotion)
        {
            double old = scale, oldWidth = Paper.Width, oldHeight = Paper.Height;
            scale += (targetScale - scale) * t;
            finished = Math.Abs(targetScale - scale) < .001;
            if (finished) scale = targetScale;
            SetExtent();
            double ratio = scale / old;
            motionX = (motionX + pivot.X - oldWidth / 2) * ratio + Paper.Width / 2 - pivot.X;
            motionY = mode == 0 ? (motionY + pivot.Y) * ratio - pivot.Y :
                (motionY + pivot.Y - oldHeight / 2) * ratio + Paper.Height / 2 - pivot.Y;
            motionX = Math.Clamp(motionX, 0, Paper.Width - ViewWidth);
            Scroll.ScrollToHorizontalOffset(motionX);
            ShowScale();
        }
        else
        {
            targetY = Math.Clamp(targetY, 0, Math.Max(0, Paper.Height - ViewHeight));
            motionY += (targetY - motionY) * t;
            finished = Math.Abs(targetY - motionY) < .4;
            if (finished) motionY = targetY;
        }
        motionY = Math.Clamp(motionY, 0, Math.Max(0, Paper.Height - ViewHeight));
        Viewport.MoveTo(motionY);
        bool scaled = zoomMotion;
        if (finished)
        {
            StopMotion();
            if (scaled) UpdateWheelLabel();
        }
        Refresh(motionY, scaled);
    }
    private int AutoSteps => SystemParameters.WheelScrollLines < 0 ? 1 :
        Math.Max(1, (int)Math.Round((ViewHeight + 2) * scale / (38 * Math.Max(1, SystemParameters.WheelScrollLines)), MidpointRounding.AwayFromZero));
    private void UpdateWheelLabel()
    {
        if (WheelSteps?.Items.Count > 0 && WheelSteps.Items[0] is ComboBoxItem auto)
            auto.Content = Strings.Format("AutoSteps", AutoSteps);
    }
    private void WheelStepsChanged(object sender, SelectionChangedEventArgs e)
    {
        EndPrecision();
        WheelSettingChanged?.Invoke(WheelSetting);
    }
    private void EndPrecision()
    {
        if (precisionIdle.IsEnabled)
        {
            precisionIdle.Stop();
            Viewport.PublishOffset();
        }
        precisionInputTime = 0;
    }

    private void WaterfallWheel(int delta)
    {
        if (delta == 0 || WheelSetting == 0 && SystemParameters.WheelScrollLines == 0) return;
        direction = -Math.Sign(delta);
        long now = Stopwatch.GetTimestamp();
        // A precision gesture can contain a mixture of partial and whole detents.
        bool continuing = precisionInputTime != 0 && Stopwatch.GetElapsedTime(precisionInputTime, now).TotalMilliseconds < PrecisionIdleMs;
        if (precisionInputTime != 0 && !continuing) EndPrecision();
        if (animating) StopMotion();
        int steps = WheelSetting > 0 ? WheelSetting : AutoSteps;
        double from = Viewport.VerticalOffset;
        double tick = PagePosition(from) * steps;
        if (!continuing && delta % 120 == 0)
        {
            // From a free pan, the first detent lands on the next stop in its direction.
            tick = Math.Round(tick, 8);
            tick = delta < 0 ? Math.Floor(tick) : Math.Ceiling(tick);
        }
        else precisionInputTime = now;
        double position = (tick - delta / 120d) / steps;
        double y = Math.Clamp(OffsetAt(position), 0, Paper.Height - ViewHeight);
        if (y == from) return;
        Viewport.MoveTo(y);
        precisionIdle.Stop();
        precisionIdle.Start();
        Refresh(y);
    }
    private void Wheel(object sender, MouseWheelEventArgs e)
    {
        if (pages.Count == 0 || TopBar.IsMouseOver || BottomBar.IsMouseOver) return;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            ZoomTo((zoomMotion ? targetScale : scale) * Math.Pow(1.18, e.Delta / 120.0), e.GetPosition(Scroll));
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            Scroll.ScrollToHorizontalOffset(Scroll.HorizontalOffset - e.Delta);
        else if (mode == 0) WaterfallWheel(e.Delta);
        else Turn(-Math.Sign(e.Delta));
        e.Handled = true;
    }
    public bool HandleKey(Key key)
    {
        if (Mode.IsDropDownOpen || Chapters.IsDropDownOpen || Fit.IsDropDownOpen || WheelSteps.IsDropDownOpen) return false;
        switch (key)
        {
            case Key.Home: Go(0); break;
            case Key.End: Go(pages.Count - 1); break;
            case Key.Left: Turn(mode == 2 ? 1 : -1); break;
            case Key.Right: Turn(mode == 2 ? -1 : 1); break;
            case Key.Space: case Key.PageDown: case Key.Down: case Key.PageUp: case Key.Up:
                int direction = key is Key.PageUp or Key.Up ? -1 : 1;
                if (mode == 0) ScrollBy(direction * (key is Key.Up or Key.Down ? 48 : ViewHeight * .9));
                else Turn(direction);
                break;
            default: return false;
        }
        return true;
    }
}
