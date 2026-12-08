namespace Bergdahl.MqttPad.Core.Connection;

public enum ConnectionState
{
    Disconnected,
    Connecting,
    Connected,

    /// <summary>The connection was lost and the session is trying to connect again.</summary>
    Reconnecting
}
