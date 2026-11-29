using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MicaKoma.Models;
using PDFtoImage;
using SkiaSharp;

namespace MicaKoma.Services;

internal static class PageLoader
{
    private static readonly SemaphoreSlim Slots = new(3);
    public static bool IsMediaError(Exception e) => e is IOException or InvalidDataException or UnauthorizedAccessException
        or NotSupportedException or ArgumentException or FormatException or InvalidOperationException
        or SharpCompress.Common.SharpCompressException or COMException or PDFtoImage.Exceptions.PdfException;

    public static void Index(Book book, CancellationToken token, Action<List<ComicPage>, int, bool> publish)
    {
        List<ComicPage> batch = [];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int skipped = 0, emitted = 0;
        string? previousDirectory = null;
        string chapter = "";
        using var counts = new PdfPageCounts();
        void Flush(bool done = false)
        {
            token.ThrowIfCancellationRequested();
            publish(batch, skipped, done);
            emitted += batch.Count;
            batch = [];
            clock.Restart();
        }
        foreach (var file in book.Sources)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (ComicPage.IsPdf(file))
                {
                    if (batch.Count > 0 && emitted == 0) Flush();
                    int count = counts.Get(file, token);
                    var pdfChapter = Path.GetRelativePath(book.Key, file);
                    if (pdfChapter == ".") pdfChapter = Path.GetFileName(file);
                    for (int i = 0; i < count; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        batch.Add(new(file, i, 0, 0, pdfChapter));
                        if (batch.Count >= 4096) Flush();
                    }
                    if (emitted == 0 && batch.Count > 0) Flush();
                }
                else
                {
                    var dir = Path.GetDirectoryName(file)!;
                    if (dir != previousDirectory)
                    {
                        chapter = Path.GetRelativePath(book.Key, dir);
                        if (chapter == ".") chapter = Strings.Get("LocalImages");
                        previousDirectory = dir;
                    }
                    batch.Add(new(file, 0, 0, 0, chapter));
                }
            }
            catch (Exception e) when (IsMediaError(e)) { skipped++; }
            if (batch.Count >= 8192 || clock.ElapsedMilliseconds >= 100) Flush();
        }
        Flush(true);
    }

    public static async Task<ComicPage> MeasureAsync(ComicPage page, CancellationToken token)
    {
        await Slots.WaitAsync(token).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                using var file = ComicArchives.Open(page.Path, token);
                if (ComicPage.IsPdf(page.Path))
                {
                    var size = Conversion.GetPageSize(file, page.Index);
                    if (size.Width <= 0 || size.Height <= 0) throw new InvalidDataException(Strings.Get("BadSize"));
                    return page with { Width = size.Width, Height = size.Height };
                }
                var sizePx = ImageSize(file, page.Path);
                return page with { Width = sizePx.Width, Height = sizePx.Height };
            }, token).ConfigureAwait(false);
        }
        finally { Slots.Release(); }
    }

    private static (int Width, int Height) ImageSize(Stream stream, string path)
    {
        if (Path.GetExtension(path).Equals(".webp", StringComparison.OrdinalIgnoreCase))
        {
            using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException(Strings.Get("BadWebP"));
            return (codec.Info.Width, codec.Info.Height);
        }
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
            BitmapCacheOption.None).Frames[0];
        return (frame.PixelWidth, frame.PixelHeight);
    }

    public static async Task<BitmapSource> LoadAsync(ComicPage page, int width, CancellationToken token)
    {
        await Slots.WaitAsync(token).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var image = Decode(page.Path, page.Index, width, token);
                token.ThrowIfCancellationRequested();
                return image;
            }, token).ConfigureAwait(false);
        }
        finally { Slots.Release(); }
    }

    // Bound the decoded surface as well as its width on high-DPI screens and long strips.
    public static int DecodeWidth(ComicPage page, double screenPixels)
    {
        double ratio = page.Height / page.Width;
        double limit = Math.Min(Math.Sqrt(3_000_000 / ratio), 32_000 / ratio);
        if (!ComicPage.IsPdf(page.Path)) limit = Math.Min(limit, page.Width);
        return Math.Max(1, (int)Math.Min(screenPixels, limit));
    }

    private static BitmapSource Decode(string path, int index, int width, CancellationToken token)
    {
        using var stream = ComicArchives.Open(path, token);
        if (ComicPage.IsPdf(path))
        {
            using var page = Conversion.ToImage(stream, index, options: new PDFtoImage.RenderOptions(Width: width, WithAspectRatio: true));
            return CopyPixels(page);
        }
        if (Path.GetExtension(path).Equals(".webp", StringComparison.OrdinalIgnoreCase))
        {
            using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException(Strings.Get("BadWebP"));
            var size = codec.GetScaledDimensions(Math.Min(1f, (float)width / codec.Info.Width));
            using var bitmap = new SKBitmap(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
                throw new InvalidDataException(Strings.Get("DecodeWebP"));
            return CopyPixels(bitmap);
        }
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = width;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static BitmapSource CopyPixels(SKBitmap bitmap)
    {
        using var converted = bitmap.ColorType == SKColorType.Bgra8888 ? null : bitmap.Copy(SKColorType.Bgra8888);
        var bgra = converted ?? bitmap;
        var result = BitmapSource.Create(bgra.Width, bgra.Height, 96, 96, PixelFormats.Pbgra32, null,
            bgra.GetPixels(), checked(bgra.RowBytes * bgra.Height), bgra.RowBytes);
        result.Freeze();
        return result;
    }

    public static string Thumbnail(string path, CancellationToken token = default)
    {
        var info = new FileInfo(ComicArchives.Container(path) ?? path);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{path}|{info.Length}|{info.LastWriteTimeUtc.Ticks}")));
        var dir = Path.Combine(LibraryStore.Home, "Cache", "Thumbnails");
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, hash + ".jpg");
        if (File.Exists(target)) return target;
        using var stream = ComicArchives.Open(path, token);
        double w, h;
        if (ComicPage.IsPdf(path))
        {
            var size = Conversion.GetPageSize(stream, 0);
            (w,h) = (size.Width, size.Height);
        }
        else
        {
            (w,h) = ImageSize(stream, path);
        }
        var bitmap = Decode(path, 0, DecodeWidth(new(path, 0, w, h, ""), 360), token);
        var encoder = new JpegBitmapEncoder { QualityLevel = 83 };
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var temp = target + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var output = File.Create(temp)) encoder.Save(output);
            File.Move(temp, target, true);
        }
        finally { File.Delete(temp); }
        return target;
    }
}
