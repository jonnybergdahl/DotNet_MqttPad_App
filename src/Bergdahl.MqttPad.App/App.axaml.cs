using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Bergdahl.MqttPad.App.Services;
using Bergdahl.MqttPad.App.ViewModels;
using Bergdahl.MqttPad.App.Views;
using Bergdahl.MqttPad.Core.Profiles;
using Bergdahl.MqttPad.Core.Publishing;
using Material.Styles.Themes;
using Material.Styles.Themes.Base;

namespace Bergdahl.MqttPad.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        FollowThemeVariant();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var viewModel = new MainViewModel(ProfileStore.Default, PublishHistoryStore.Default, new DialogService(window));
            window.DataContext = viewModel;
            window.Opened += (_, _) => viewModel.LoadProfiles();
            desktop.MainWindow = window;

            // Say goodbye to the broker, but don't hold up quitting for long.
            // On the thread pool, as the UI thread is blocked waiting.
            desktop.Exit += (_, _) => Task.Run(() => viewModel.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(2));
        }

        base.OnFrameworkInitializationCompleted();
    }

    // The Material theme with BaseTheme="Inherit" only reads the light or dark variant at startup.
    // Pass later changes on, such as switching the OS between light and dark mode while the app runs.
    private void FollowThemeVariant()
    {
        var materialTheme = Styles.OfType<MaterialThemeBase>().FirstOrDefault();
        if (materialTheme is null)
        {
            return;
        }

        ActualThemeVariantChanged += (_, _) =>
            materialTheme.BaseTheme = ActualThemeVariant == ThemeVariant.Dark ? BaseThemeMode.Dark : BaseThemeMode.Light;
    }
}
