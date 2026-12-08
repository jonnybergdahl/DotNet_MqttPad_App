using Bergdahl.MqttPad.App.ViewModels;
using Bergdahl.MqttPad.Core.Profiles;

namespace Bergdahl.MqttPad.App.Services;

/// <summary>Opens dialogs and shows messages, so view models don't need to know about windows.</summary>
public interface IDialogService
{
    /// <summary>Opens the profiles dialog. Returns null when cancelled.</summary>
    /// <param name="profiles">The profiles to edit. They aren't changed; the result holds the edited copies.</param>
    /// <param name="selectedProfileId">The profile to select first.</param>
    /// <param name="addNew">Start with a new, empty profile selected.</param>
    Task<ProfilesDialogResult?> EditProfilesAsync(IReadOnlyList<ServerProfile> profiles, Guid? selectedProfileId, bool addNew);

    /// <summary>Asks for a profile's password. Returns null when cancelled.</summary>
    Task<string?> AskPasswordAsync(ServerProfile profile);

    /// <summary>Shows a short message at the bottom of the main window.</summary>
    void ShowMessage(string message);

    Task CopyToClipboardAsync(string text);

    /// <summary>Puts an image on the clipboard. Returns false when it can't be decoded.</summary>
    Task<bool> CopyImageToClipboardAsync(ReadOnlyMemory<byte> image);
}
