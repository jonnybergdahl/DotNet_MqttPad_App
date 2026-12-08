using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Bergdahl.MqttPad.App.ViewModels;

namespace Bergdahl.MqttPad.App.Views;

public partial class ProfilesWindow : Window
{
    private static readonly FilePickerFileType CertificateFiles = new("Certificates")
    {
        Patterns = ["*.pem", "*.crt", "*.cer", "*.der"]
    };

    public ProfilesWindow()
    {
        InitializeComponent();
    }

    private async void OnBrowseCaCertificate(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ProfileEditorViewModel profile)
        {
            return;
        }

        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "CA certificate",
                AllowMultiple = false,
                FileTypeFilter = [CertificateFiles, FilePickerFileTypes.All]
            });

            if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            {
                profile.CaCertificatePath = path;
            }
        }
        catch (Exception ex)
        {
            // An event handler can't pass the error on; show it where the path would have gone.
            profile.CaCertificatePath = $"(The file picker failed: {ex.Message})";
        }
    }
}
