namespace Bergdahl.MqttPad.App.ViewModels;

/// <summary>The message view's tabs, in the order they're shown. The image tab only shows for image payloads.</summary>
public enum MessageTab
{
    Text,
    Json,
    Hex,
    Image
}
