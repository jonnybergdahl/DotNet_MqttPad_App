using System.ComponentModel.DataAnnotations;
using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Profiles;
using Bergdahl.MqttPad.Core.Topics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bergdahl.MqttPad.App.ViewModels;

/// <summary>One profile being edited in the profiles dialog. Changes only reach the profile on <see cref="ToProfile"/>.</summary>
public partial class ProfileEditorViewModel : ObservableValidator
{
    private readonly Guid _id;

    public ProfileEditorViewModel(ServerProfile profile)
    {
        _id = profile.Id;
        Name = profile.Name;
        Host = profile.Host;
        // Before Port, so switching the port along with TLS doesn't change the saved port.
        UseTls = profile.UseTls;
        Port = profile.Port;
        AllowUntrustedCertificates = profile.AllowUntrustedCertificates;
        CaCertificatePath = profile.CaCertificatePath ?? "";
        Username = profile.Username ?? "";
        Password = profile.Password ?? "";
        SavePassword = profile.SavePassword;
        ClientId = profile.ClientId;
        Protocol = profile.Protocol;
        KeepAliveSeconds = profile.KeepAliveSeconds;
        SubscriptionsText = string.Join(Environment.NewLine, profile.Subscriptions);
        SubscriptionQos = profile.SubscriptionQos;

        // Setting the fields above validated them; don't show errors before the user has typed anything.
        ClearErrors();
    }

    public Guid Id => _id;

    [ObservableProperty]
    [NotifyDataErrorInfo]
    [Required(ErrorMessage = "Name is required.")]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial string Name { get; set; }

    [ObservableProperty]
    [NotifyDataErrorInfo]
    [Required(ErrorMessage = "Host is required.")]
    [RegularExpression(@"^\S+$", ErrorMessage = "Host can't contain spaces.")]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Subtitle))]
    public partial string Host { get; set; }

    [ObservableProperty]
    [NotifyDataErrorInfo]
    [Range(1, 65535, ErrorMessage = "Port must be between 1 and 65535.")]
    [NotifyPropertyChangedFor(nameof(Subtitle))]
    public partial int Port { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle))]
    public partial bool UseTls { get; set; }

    [ObservableProperty]
    public partial bool AllowUntrustedCertificates { get; set; }

    [ObservableProperty]
    [NotifyDataErrorInfo]
    [CustomValidation(typeof(ProfileEditorViewModel), nameof(ValidateCaCertificatePath))]
    public partial string CaCertificatePath { get; set; }

    [ObservableProperty]
    public partial string Username { get; set; }

    [ObservableProperty]
    public partial string Password { get; set; }

    [ObservableProperty]
    public partial bool SavePassword { get; set; }

    [ObservableProperty]
    [NotifyDataErrorInfo]
    [Required(ErrorMessage = "Client ID is required.")]
    public partial string ClientId { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProtocolIndex))]
    public partial MqttProtocol Protocol { get; set; }

    [ObservableProperty]
    [NotifyDataErrorInfo]
    [Range(0, 65535, ErrorMessage = "Keep alive must be between 0 and 65535 seconds.")]
    public partial int KeepAliveSeconds { get; set; }

    /// <summary>Topic filters to subscribe to, one per line.</summary>
    [ObservableProperty]
    [NotifyDataErrorInfo]
    [CustomValidation(typeof(ProfileEditorViewModel), nameof(ValidateSubscriptions))]
    public partial string SubscriptionsText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SubscriptionQosIndex))]
    public partial MqttQos SubscriptionQos { get; set; }

    public string Title => string.IsNullOrWhiteSpace(Name) ? string.IsNullOrWhiteSpace(Host) ? "New server" : Host : Name;

    public string Subtitle => string.IsNullOrWhiteSpace(Host) ? "" : $"{Host}:{Port}{(UseTls ? " (TLS)" : "")}";

    /// <summary>Index into <see cref="ProtocolNames"/>, for the protocol combo box.</summary>
    public int ProtocolIndex
    {
        get => (int)Protocol;
        set => Protocol = (MqttProtocol)value;
    }

    public static IReadOnlyList<string> ProtocolNames { get; } = ["MQTT 3.1.1", "MQTT 5"];

    public int SubscriptionQosIndex
    {
        get => (int)SubscriptionQos;
        set => SubscriptionQos = (MqttQos)value;
    }

    public static IReadOnlyList<string> QosNames { get; } = ["0 (at most once)", "1 (at least once)", "2 (exactly once)"];

    // Follow the TLS switch with the port, unless the port was changed from the default.
    partial void OnUseTlsChanged(bool value)
    {
        if (value && Port == ServerProfile.DefaultPort)
        {
            Port = ServerProfile.DefaultTlsPort;
        }
        else if (!value && Port == ServerProfile.DefaultTlsPort)
        {
            Port = ServerProfile.DefaultPort;
        }
    }

    [RelayCommand]
    private void NewClientId() => ClientId = ServerProfile.NewClientId();

    /// <summary>Checks every field, so errors also show on fields that weren't touched.</summary>
    public bool Validate()
    {
        ValidateAllProperties();
        return !HasErrors;
    }

    public ServerProfile ToProfile() => new()
    {
        Id = _id,
        Name = Name.Trim(),
        Host = Host.Trim(),
        Port = Port,
        UseTls = UseTls,
        AllowUntrustedCertificates = AllowUntrustedCertificates,
        CaCertificatePath = string.IsNullOrWhiteSpace(CaCertificatePath) ? null : CaCertificatePath.Trim(),
        Username = string.IsNullOrEmpty(Username) ? null : Username,
        Password = string.IsNullOrEmpty(Password) ? null : Password,
        SavePassword = SavePassword,
        ClientId = ClientId.Trim(),
        Protocol = Protocol,
        KeepAliveSeconds = KeepAliveSeconds,
        Subscriptions = ParseSubscriptions(SubscriptionsText),
        SubscriptionQos = SubscriptionQos
    };

    public static ValidationResult? ValidateSubscriptions(string? text, ValidationContext context)
    {
        var filters = ParseSubscriptions(text);
        if (filters.Count == 0)
        {
            return new ValidationResult("Add at least one topic to subscribe to, such as #.");
        }

        var error = filters.Select(TopicFilter.Validate).FirstOrDefault(e => e is not null);
        return error is null ? ValidationResult.Success : new ValidationResult(error);
    }

    public static ValidationResult? ValidateCaCertificatePath(string? path, ValidationContext context)
        => string.IsNullOrWhiteSpace(path) || File.Exists(path.Trim())
            ? ValidationResult.Success
            : new ValidationResult("The file doesn't exist.");

    private static List<string> ParseSubscriptions(string? text)
        => (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
}
