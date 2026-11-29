using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MicaKoma.Models;
using MicaKoma.Views;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        var fixture = Directory.CreateTempSubdirectory("micakoma-test-");
        Environment.SetEnvironmentVariable("MICAKOMA_DATA_DIR", Path.Combine(fixture.FullName, "state"));
        var app = new Application();
        var reader = new ReaderView { Width = 400, Height = 560 };
        var window = new Window
        {
            Content = reader, SizeToContent = SizeToContent.WidthAndHeight,
            Left = -32000, WindowStartupLocation = WindowStartupLocation.Manual,
            ShowInTaskbar = false, ShowActivated = false
        };
        int result = 0;
        window.Loaded += async (_, _) =>
        {
            try
            {
                string path = Path.Combine(fixture.FullName, "page.png");
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(4, 8, 96, 96,
                    PixelFormats.Bgra32, null, new byte[128], 16)));
                using (var file = File.Create(path)) png.Save(file);
                Languages.Verify();
                await ArchiveBooks.Verify(fixture.FullName, path);
                await Updates.Verify();
                await MixedVolumes.Verify(fixture.FullName, path);
                var book = new Book { Root = fixture.FullName, Key = path, Title = "Fixture", Sources = [path], Progress = 49 };
                var pages = Enumerable.Range(0, 100).Select(_ => new ComicPage(path, 0, 4, 8, "Chapter")).ToList();
                reader.Open(book, pages, 0, true);
                reader.WheelSetting = 6;
                await Task.Delay(250);

                var viewport = (ReaderViewport)reader.FindName("Viewport");
                double origin = viewport.VerticalOffset;
                if (reader.PageNumberValue != 49) throw new InvalidOperationException("Initial page");
                for (int i = 1; i <= 6; i++)
                {
                    Wheel(-120);
                    ExpectOffset(origin + i * 562d / 6);
                }
                if (reader.PageNumberValue != 50) throw new InvalidOperationException("Page boundary");
                await Task.Delay(300);
                ExpectOffset(origin + 562);
                Wheel(720);
                ExpectOffset(origin);
                for (int i = 0; i < 24; i++) Wheel(-30);
                ExpectOffset(origin + 562);
                Console.WriteLine("Passed: resume, detents, idle, reversal and fractional input.");

                void Wheel(int delta) => reader.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,
                    Environment.TickCount, delta) { RoutedEvent = Mouse.PreviewMouseWheelEvent });
                void ExpectOffset(double expected)
                {
                    if (Math.Abs(viewport.VerticalOffset - expected) > .001)
                        throw new InvalidOperationException($"Expected {expected}, observed {viewport.VerticalOffset}");
                }
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                result = 1;
            }
            finally
            {
                reader.Clear();
                window.Close();
            }
        };
        app.Run(window);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        fixture.Delete(recursive: true);
        return result;
    }
}
