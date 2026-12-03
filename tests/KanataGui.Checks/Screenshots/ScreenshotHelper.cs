using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Xunit;

namespace KanataGui.Screenshots;

internal static class ScreenshotHelper
{
    internal static void Capture(Window window, string fileName)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var size = PixelSize.FromSize(window.ClientSize, 1);
        Assert.True(size.Width > 0 && size.Height > 0, "The window has no drawable area.");
        LayoutAuditor.AssertFits(window, fileName);

        string directory = FindOutputDirectory();
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, fileName);
        using var frame = new RenderTargetBitmap(size, new Vector(96, 96));
        frame.Render(window);
        using var png = File.Create(path);
        frame.Save(png);
        Assert.True(png.Length > 0, $"The screenshot at {path} is empty.");
        png.Position = 0;
        using var decoded = new Bitmap(png);
        Assert.Equal(size, decoded.PixelSize);
    }

    private static string FindOutputDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "KanataGui.slnx")))
                return Path.Combine(directory.FullName, "artifacts", "screenshots");
        }

        throw new DirectoryNotFoundException("Could not find KanataGui.slnx above the test output directory.");
    }
}
