using Bergdahl.MqttPad.Core.Profiles;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bergdahl.MqttPad.App.ViewModels;

/// <summary>Asks for the password of a profile that doesn't save it.</summary>
public partial class PasswordDialogViewModel(ServerProfile profile) : ViewModelBase
{
    public string Message { get; } = $"Password for {profile.Username} on {profile.DisplayName}";

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    /// <summary>Raised with the password, or null when cancelled.</summary>
    public event Action<string?>? CloseRequested;

    [RelayCommand]
    private void Connect() => CloseRequested?.Invoke(Password);

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(null);
}
