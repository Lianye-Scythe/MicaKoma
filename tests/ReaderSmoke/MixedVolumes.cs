using System.IO;
using MicaKoma.Services;
using MicaKoma.ViewModels;
using SkiaSharp;

internal static class MixedVolumes
{
    public static async Task Verify(string temp, string png)
    {
        var root = Directory.CreateDirectory(Path.Combine(temp, "library")).FullName;
        var work = Directory.CreateDirectory(Path.Combine(root, "作品")).FullName;
        var folder = Directory.CreateDirectory(Path.Combine(work, "圖片冊")).FullName;
        File.Copy(png, Path.Combine(work, "封面.png"));
        File.Copy(png, Path.Combine(folder, "01.png"));
        File.Copy(png, Path.Combine(folder, "02.png"));
        var pdf = Path.Combine(work, "另一版.pdf");
        using (var document = SKDocument.CreatePdf(pdf))
        {
            for (int i = 0; i < 3; i++)
            {
                document.BeginPage(40, 60).Clear(SKColors.White);
                document.EndPage();
            }
            document.Close();
        }

        var store = new LibraryStore();
        var library = new LibraryViewModel(store);
        await library.ScanAsync([root]);
        var parent = library.Rows.Single().Single();
        if (!parent.HasParts || !parent.ChooseVolume || parent.PartsLabel != MicaKoma.Localization.Strings.Get("SelectVolume"))
            throw new InvalidOperationException("Missing volume chooser");
        if (await library.ResolveCoverAsync(parent, default) != null || !library.InParts)
            throw new InvalidOperationException("First open should show volumes");
        var parts = library.Rows.SelectMany(row => row).ToList();
        var images = parts.Single(p => p.Key == folder);
        var file = parts.Single(p => p.Title == "另一版.pdf");
        if (parts.Count != 2 || images.Sources.Length != 2 || file.Sources.Single() != pdf)
            throw new InvalidOperationException("Incorrect mixed volume partition");
        var indexed = new List<MicaKoma.Models.ComicPage>();
        PageLoader.Index(file, default, (batch, _, _) => indexed.AddRange(batch));
        if (indexed.Count != 3 || indexed.Any(page => page.Path != pdf))
            throw new InvalidOperationException("Expected only the three PDF pages");
        library.RememberSelection(images, images);
        store.Save(images.ProgressKey, 2, 2);
        library.UpCommand.Execute(null);

        var restarted = new LibraryViewModel(new LibraryStore());
        parent = restarted.Rows.Single().Single();
        var resumed = await restarted.ResolveCoverAsync(parent, default);
        if (resumed?.Key != folder || resumed.Progress != 2 || resumed.Sources.Contains(pdf))
            throw new InvalidOperationException("Image volume resume");
        await restarted.BrowseCommand.ExecuteAsync(parent);
        file = restarted.Rows.SelectMany(row => row).Single(p => p.Key == pdf);
        restarted.RememberSelection(file, file);
        store.Save(file.ProgressKey, 3, 3);
        restarted.UpCommand.Execute(null);
        resumed = await restarted.ResolveCoverAsync(parent, default);
        if (resumed?.Key != pdf || resumed.Progress != 3 || resumed.Sources.Length != 1)
            throw new InvalidOperationException("PDF volume resume");
        await restarted.BrowseCommand.ExecuteAsync(parent);
        if (restarted.Rows.SelectMany(row => row).Single(p => p.Key == folder).Progress != 2)
            throw new InvalidOperationException("Switching volumes lost independent progress");

        await restarted.RemoveRootCommand.ExecuteAsync(restarted.Roots.Single());
        var removed = new LibraryViewModel(store);
        if (removed.Roots.Count != 0 || removed.Rows.Count != 0 || restarted.InParts || !File.Exists(pdf))
            throw new InvalidOperationException("Removing a root must clear its shelf entries and preserve files");
        await removed.ScanAsync([root]);
        var restored = await removed.ResolveCoverAsync(removed.Rows.Single().Single(), default);
        if (restored?.Key != pdf || restored.Progress != 3)
            throw new InvalidOperationException("Re-adding a root must restore volume selection and progress");

        File.Delete(pdf);
        await restarted.ScanAsync([root]);
        parent = restarted.Rows.Single().Single();
        if (parent.ChooseVolume || !parent.HasParts || await restarted.ResolveCoverAsync(parent, default) != parent)
            throw new InvalidOperationException("Image chapter reading changed");
        Directory.Delete(folder, true);
        File.WriteAllBytes(pdf, []);
        await restarted.ScanAsync([root]);
        parent = restarted.Rows.Single().Single();
        if (parent.ChooseVolume || parent.Sources.Single() != pdf)
            throw new InvalidOperationException("Cover with a single PDF changed");
        Console.WriteLine("Passed: mixed volume selection, per-volume resume, pure chapter and single PDF layouts.");
    }
}
