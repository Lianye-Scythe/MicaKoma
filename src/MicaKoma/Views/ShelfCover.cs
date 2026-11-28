using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using MicaKoma.Services;

namespace MicaKoma.Views;

public sealed class ShelfCover : Image
{
    public static readonly DependencyProperty FilePathProperty = DependencyProperty.Register(
        nameof(FilePath), typeof(string), typeof(ShelfCover), new PropertyMetadata(null, (d, _) => ((ShelfCover)d).Reload()));
    public string? FilePath { get => (string?)GetValue(FilePathProperty); set => SetValue(FilePathProperty, value); }

    // Cache access only occurs on the dispatcher. Bound both memory and pending disk reads.
    private static readonly Dictionary<string, LinkedListNode<(string Path, BitmapSource Image)>> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<(string Path, BitmapSource Image)> Recent = new();
    private static readonly SemaphoreSlim Reads = new(2);
    private static long bytes;
    private CancellationTokenSource? pending;

    public ShelfCover()
    {
        Loaded += (_, _) => Reload();
        Unloaded += (_, _) => Reset();
    }
    private void Reset()
    {
        pending?.Cancel();
        pending = null;
        Source = null;
    }
    private async void Reload()
    {
        Reset();
        if (!IsLoaded || FilePath is not string path) return;
        if (Cache.TryGetValue(path, out var hit))
        {
            Recent.Remove(hit); Recent.AddFirst(hit);
            Source = hit.Value.Image;
            return;
        }
        using var request = new CancellationTokenSource();
        pending = request;
        try
        {
            await Reads.WaitAsync(request.Token);
            BitmapSource image;
            try { image = await Task.Run(() => Read(path), request.Token); }
            finally { Reads.Release(); }
            if (request.IsCancellationRequested) return;
            Source = image;
            if (Cache.ContainsKey(path)) return;
            Cache[path] = Recent.AddFirst((path, image));
            bytes += Size(image);
            while (bytes > 16 * 1024 * 1024 || Cache.Count > 128)
            {
                var oldest = Recent.Last!.Value;
                Recent.RemoveLast(); Cache.Remove(oldest.Path); bytes -= Size(oldest.Image);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (PageLoader.IsMediaError(e)) { }
        finally { if (pending == request) pending = null; }
    }
    private static long Size(BitmapSource image) => (long)image.PixelWidth * image.PixelHeight * 4;
    private static BitmapSource Read(string path)
    {
        using var file = File.OpenRead(path);
        var frame = BitmapDecoder.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        int width = Math.Max(1, (int)Math.Min(Math.Min(frame.PixelWidth, 192), 768.0 * frame.PixelWidth / frame.PixelHeight));
        file.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = width;
        image.StreamSource = file;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
