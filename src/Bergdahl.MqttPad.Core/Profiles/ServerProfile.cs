using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Topics;

namespace Bergdahl.MqttPad.Core.Profiles;

/// <summary>A saved MQTT server and how to connect to it.</summary>
public sealed class ServerProfile
{
    public const int DefaultPort = 1883;
    public const int DefaultTlsPort = 8883;

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "";

    public string Host { get; set; } = "";

    public int Port { get; set; } = DefaultPort;

    public bool UseTls { get; set; }

    /// <summary>Accept any server certificate, such as a self-signed one. Only for testing.</summary>
    public bool AllowUntrustedCertificates { get; set; }

    /// <summary>A CA certificate (PEM or DER) to trust in addition to the system's, for brokers with a private CA.</summary>
    public string? CaCertificatePath { get; set; }

    public string? Username { get; set; }

    /// <summary>The password. Only written to the profiles file when <see cref="SavePassword"/> is true.</summary>
    public string? Password { get; set; }

    public bool SavePassword { get; set; } = true;

    public string ClientId { get; set; } = NewClientId();

    [JsonConverter(typeof(JsonStringEnumConverter<MqttProtocol>))]
    public MqttProtocol Protocol { get; set; } = MqttProtocol.V500;

    public int KeepAliveSeconds { get; set; } = 60;

    /// <summary>Topic filters to subscribe to after connecting.</summary>
    public List<string> Subscriptions { get; set; } = ["#"];

    [JsonConverter(typeof(JsonStringEnumConverter<MqttQos>))]
    public MqttQos SubscriptionQos { get; set; } = MqttQos.AtMostOnce;

    /// <summary>The name to show, falling back to the host when the profile has no name.</summary>
    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Host : Name;

    [JsonIgnore]
    public bool HasUsername => !string.IsNullOrEmpty(Username);

    /// <summary>A client ID that's unlikely to clash with another client on the same broker.</summary>
    public static string NewClientId() => "mqttpad-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));

    /// <summary>A copy that can be edited without changing this profile. Keeps the ID.</summary>
    public ServerProfile Clone()
    {
        var copy = (ServerProfile)MemberwiseClone();
        copy.Subscriptions = [.. Subscriptions];
        return copy;
    }

    /// <summary>Problems that stop the profile from being saved or used; empty when it's fine.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Name)) errors.Add("Name is required.");
        if (string.IsNullOrWhiteSpace(Host)) errors.Add("Host is required.");
        else if (Host.Any(char.IsWhiteSpace)) errors.Add("Host can't contain spaces.");
        if (Port is < 1 or > 65535) errors.Add("Port must be between 1 and 65535.");
        if (KeepAliveSeconds is < 0 or > 65535) errors.Add("Keep alive must be between 0 and 65535 seconds.");
        if (string.IsNullOrWhiteSpace(ClientId)) errors.Add("Client ID is required.");
        if (Subscriptions.Count == 0) errors.Add("Add at least one topic to subscribe to, such as #.");
        errors.AddRange(Subscriptions.Select(TopicFilter.Validate).OfType<string>());
        return errors;
    }
}
