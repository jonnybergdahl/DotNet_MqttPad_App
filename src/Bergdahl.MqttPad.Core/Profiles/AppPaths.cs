namespace Bergdahl.MqttPad.Core.Profiles;

/// <summary>Where MqttPad keeps its files.</summary>
public static class AppPaths
{
    private const string AppFolderName = "MqttPad";

    /// <summary>
    /// <c>%APPDATA%\MqttPad</c> on Windows, <c>~/Library/Application Support/MqttPad</c> on macOS and
    /// <c>$XDG_CONFIG_HOME/MqttPad</c> (or <c>~/.config/MqttPad</c>) on Linux.
    /// </summary>
    public static string DataDirectory { get; } = GetDataDirectory();

    private static string GetDataDirectory()
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppFolderName);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
        {
            return Path.Combine(home, "Library", "Application Support", AppFolderName);
        }

        var configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return Path.Combine(string.IsNullOrEmpty(configHome) ? Path.Combine(home, ".config") : configHome, AppFolderName);
    }
}
