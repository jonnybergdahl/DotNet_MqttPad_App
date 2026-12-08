using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Bergdahl.MqttPad.App.ViewModels;
using Bergdahl.MqttPad.App.Views;
using Bergdahl.MqttPad.Core.Profiles;
using Material.Styles.Controls;
using Material.Styles.Models;

namespace Bergdahl.MqttPad.App.Services;

public sealed class DialogService(Window owner) : IDialogService
{
    /// <summary>The <see cref="SnackbarHost.HostName"/> of the main window's snackbar host.</summary>
    public const string SnackbarHostName = "Main";

    public async Task<ProfilesDialogResult?> EditProfilesAsync(IReadOnlyList<ServerProfile> profiles, Guid? selectedProfileId, bool addNew)
    {
        var viewModel = new ProfilesDialogViewModel(profiles, selectedProfileId, addNew);
        var window = new ProfilesWindow { DataContext = viewModel };
        viewModel.CloseRequested += result => window.Close(result);
        return await window.ShowDialog<ProfilesDialogResult?>(owner);
    }

    public async Task<string?> AskPasswordAsync(ServerProfile profile)
    {
        var viewModel = new PasswordDialogViewModel(profile);
        var window = new PasswordWindow { DataContext = viewModel };
        viewModel.CloseRequested += result => window.Close(result);
        return await window.ShowDialog<string?>(owner);
    }

    public async Task CopyToClipboardAsync(string text)
    {
        if (owner.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    public async Task<bool> CopyImageToClipboardAsync(ReadOnlyMemory<byte> image)
    {
        if (owner.Clipboard is not { } clipboard || ImageDecoder.TryDecode(image) is not { } bitmap)
        {
            return false;
        }

        // Not disposed: the clipboard may only read the bitmap when something is pasted.
        await clipboard.SetBitmapAsync(bitmap);
        return true;
    }

    public void ShowMessage(string message)
        => SnackbarHost.Post(new SnackbarModel(message, TimeSpan.FromSeconds(8)), SnackbarHostName, DispatcherPriority.Normal);
}
