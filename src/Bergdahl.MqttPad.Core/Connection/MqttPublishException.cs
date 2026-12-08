namespace Bergdahl.MqttPad.Core.Connection;

/// <summary>Publishing failed. The message is written to be shown to the user.</summary>
public sealed class MqttPublishException(string message, Exception? innerException = null)
    : Exception(message, innerException);
