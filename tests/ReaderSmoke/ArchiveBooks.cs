using System.IO;
using System.IO.Compression;
using MicaKoma.Models;
using MicaKoma.Services;
using MicaKoma.ViewModels;
using SkiaSharp;

internal static class ArchiveBooks
{
    public static async Task Verify(string temp, string image)
    {
        var root = Directory.CreateDirectory(Path.Combine(temp, "archives")).FullName;
        foreach (var ext in new[] { "zip", "cbz", "rar", "cbr", "7z" })
        {
            string path = Path.Combine(root, $"作品.{ext}");
            if (ext is "zip" or "cbz")
            {
                using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
                foreach (var name in new[] { "10.png", "cover.png", "2.png" })
                    zip.CreateEntryFromFile(image, "外層/" + name);
            }
            else File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", ext == "7z" ? "pages.7z" : "pages.rar"), path);
        }
        var scanner = new LibraryScanner();
        var books = scanner.Scan(root, default);
        if (books.Count != 5) throw new InvalidOperationException(string.Join("\n", scanner.Warnings));
        foreach (var book in books)
        {
            if (book.Thumbnail == null || !book.Sources.Select(Path.GetFileName).SequenceEqual(new[] { "2.png", "10.png" }))
                throw new InvalidOperationException("Archive cover or page order: " + book.Key);
            var pages = new List<ComicPage>();
            PageLoader.Index(book, default, (batch, _, _) => pages.AddRange(batch));
            foreach (var page in pages.AsEnumerable().Reverse())
            {
                var measured = await PageLoader.MeasureAsync(page, default);
                var bitmap = await PageLoader.LoadAsync(measured, 4, default);
                if (bitmap.PixelWidth != 4) throw new InvalidOperationException("Archive page render: " + page.Path);
            }
        }
        var mixed = Directory.CreateDirectory(Path.Combine(temp, "mixed-archive")).FullName;
        var pdf = Path.Combine(temp, "sample.pdf");
        using (var doc = SKDocument.CreatePdf(pdf))
        {
            doc.BeginPage(40, 50).Clear(SKColors.White);
            doc.EndPage();
            doc.Close();
        }
        using (var zip = ZipFile.Open(Path.Combine(mixed, "合集.cbz"), ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(image, "合集/封面.png");
            zip.CreateEntryFromFile(image, "合集/圖片版/2.png");
            zip.CreateEntryFromFile(pdf, "合集/單行本.pdf");
        }
        File.WriteAllText(Path.Combine(mixed, "損壞.7z"), "invalid");
        var store = new LibraryStore();
        var library = new LibraryViewModel(store);
        await library.ScanAsync([mixed]);
        var parent = library.Rows.Single().Single();
        if (!parent.ChooseVolume || await library.ResolveCoverAsync(parent, default) != null)
            throw new InvalidOperationException("Missing archive volume selector");
        var children = library.Rows.SelectMany(row => row).ToArray();
        if (children.Length != 2) throw new InvalidOperationException("Unexpected archive volumes");
        var selected = children.Single(b => b.Title == "單行本.pdf");
        var pdfPages = new List<ComicPage>();
        PageLoader.Index(selected, default, (batch, _, _) => pdfPages.AddRange(batch));
        var size = await PageLoader.MeasureAsync(pdfPages.Single(), default);
        if ((await PageLoader.LoadAsync(size, 40, default)).PixelWidth != 40)
            throw new InvalidOperationException("Archived PDF did not render");
        library.RememberSelection(selected, selected);
        store.Save(selected.Key, 1, 1);
        var restarted = new LibraryViewModel(store);
        var resumed = await restarted.ResolveCoverAsync(restarted.Rows.Single().Single(), default);
        if (resumed?.Key != selected.Key || resumed.Progress != 1) throw new InvalidOperationException("Archive volume resume");
        await restarted.RemoveRootCommand.ExecuteAsync(restarted.Roots.Single());
        ComicArchives.Release();
        Console.WriteLine("Passed: ZIP, CBZ, RAR, CBR and solid 7z covers, wrapper, natural order and rendering.");
    }
}
