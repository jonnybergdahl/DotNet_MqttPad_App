namespace Bergdahl.MqttPad.App.ViewModels;

/// <summary>One MQTT 5 property of a message, such as its content type or a user property.</summary>
public sealed record MessageProperty(string Name, string Value);
