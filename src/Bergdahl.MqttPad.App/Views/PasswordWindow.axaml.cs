using Avalonia.Controls;

namespace Bergdahl.MqttPad.App.Views;

public partial class PasswordWindow : Window
{
    public PasswordWindow()
    {
        InitializeComponent();
        Opened += (_, _) => PasswordBox.Focus();
    }
}
