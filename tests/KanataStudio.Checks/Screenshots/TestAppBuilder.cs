using Avalonia;
using Avalonia.Headless;
using KanataStudio.Screenshots;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace KanataStudio.Screenshots;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
