using Avalonia;

namespace Bergdahl.MqttPad.App;

internal sealed class Program
{
    // Don't use Avalonia, third-party APIs or anything that relies on a SynchronizationContext
    // before AppMain is called: nothing is initialized yet.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    // Also used by the visual designer in Rider.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // On Linux, the window's class must match StartupWMClass in it.bergdahl.mqttpad.desktop,
            // so the dock and app switcher show it as MqttPad, with its icon.
            .With(new X11PlatformOptions { WmClass = "MqttPad" })
#if DEBUG
            .WithDeveloperTools()
#endif
            .LogToTrace();
}
