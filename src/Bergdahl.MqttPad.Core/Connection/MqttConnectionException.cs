namespace Bergdahl.MqttPad.Core.Connection;

/// <summary>Connecting failed. The message is written to be shown to the user.</summary>
public sealed class MqttConnectionException(string message, Exception? innerException = null)
    : Exception(message, innerException);
