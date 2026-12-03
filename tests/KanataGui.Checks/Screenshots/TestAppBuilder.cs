using Avalonia;
using Avalonia.Headless;
using KanataGui.Screenshots;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace KanataGui.Screenshots;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
