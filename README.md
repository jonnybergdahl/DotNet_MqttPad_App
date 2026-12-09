<img src="assets/app-icon.png" alt="MqttPad icon" width="96" align="right">

# MqttPad

A desktop MQTT explorer for macOS, Windows and Linux. MqttPad connects to an MQTT broker, shows every topic in a tree with its last message, and lets you publish messages back.

![MqttPad showing a topic tree, a JSON message and the publish pane](docs/images/mqttpad-main.png)

## Features

- **Server profiles:** keep a list of brokers, with MQTT 3.1.1 or 5, TLS (also with untrusted certificates or your own CA), user name and password, and a **TEST CONNECTION** button.
- **Topic tree:** every topic the broker sends, with its last value and how many topics and messages sit below each level. It stays fast with thousands of topics, and you can filter it by topic, or by the value of each topic's last message. A topic whose retained message is cleared leaves the tree.
- **Message view:** the selected topic's last message as text, formatted JSON or hex, with QoS, retain flag, size and MQTT 5 properties. PNG, JPEG, GIF, BMP and WebP payloads, such as camera snapshots, are also shown as images.
- **Publish pane:** publish text, JSON or hex with QoS, retain and MQTT 5 properties. Each server keeps a history of the last 50 messages, and **Copy to publish** fills in a message you received.
- Reconnects by itself and keeps the tree while it does.
- Follows the light or dark mode of the operating system.

## Installation

### macOS

1. Download `MqttPad-<version>-osx-arm64.dmg` for a Mac with Apple Silicon, or `MqttPad-<version>-osx-x64.dmg` for an Intel Mac.
2. Open it and drag **MqttPad** to **Applications**.
3. Start MqttPad from **Applications**.

> MqttPad isn't notarized by Apple yet, so macOS stops it the first time it starts. Go to **System Settings** > **Privacy & Security**, select **Open Anyway** next to the message about MqttPad, and confirm. After that it starts normally.

### Windows

1. Download `MqttPad-<version>-win-x64.msi`, or `MqttPad-<version>-win-arm64.msi` for Windows on ARM.
2. Open it and follow the steps. MqttPad is installed in `Program Files\MqttPad`, with a shortcut in the Start menu.
3. Start MqttPad from the Start menu.

> The installer isn't signed yet, so Windows SmartScreen may warn about it. Select **More info** and then **Run anyway**.

### Linux

There are packages for 64-bit PCs (`linux-x64`) and for ARM (`linux-arm64`), such as a Raspberry Pi with the 64-bit Raspberry Pi OS. Pick the one for your distribution:

- **Debian, Ubuntu, Linux Mint, Raspberry Pi OS:** download `MqttPad-<version>-linux-x64.deb` and install it with `sudo apt install ./MqttPad-<version>-linux-x64.deb`.
- **Fedora:** download `MqttPad-<version>-linux-x64.rpm` and install it with `sudo dnf install ./MqttPad-<version>-linux-x64.rpm`.
- **Other distributions:** download `MqttPad-<version>-linux-x64.AppImage`, make it executable with `chmod +x MqttPad-<version>-linux-x64.AppImage`, and run it. Nothing is installed.

The `.deb` and `.rpm` add MqttPad to the applications menu, and `mqttpad` starts it from a terminal.

> An AppImage needs FUSE to start. If yours doesn't start, install your distribution's `fuse3` package, or run it with `--appimage-extract-and-run`.

A new version installs over the old one, and keeps your server profiles and publish history. Uninstall MqttPad in **Settings** > **Apps** on Windows, by moving it from **Applications** to the Trash on a Mac, or on Linux with `sudo apt remove mqttpad` or `sudo dnf remove mqttpad` (or by deleting the AppImage).

## Building

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

### Installers

Publishing a release on GitHub runs the **Installers** workflow, which builds the installers for macOS, Windows and Linux and adds each one to the release as soon as it's built. The release's tag has to match `<Version>` in `src/Bergdahl.MqttPad.App/Bergdahl.MqttPad.App.csproj`, with or without a `v` (`v0.1.6` or `0.1.6`). The workflow can also be run by hand from the **Actions** tab: give it a release's tag to build that release's installers again, or leave the tag empty to build the branch and keep the installers on the run's page.

To build them yourself:

- On a Mac, `./installer-macos.sh` makes `publish/macos/MqttPad-<version>-osx-arm64.dmg`. Pass `osx-x64` for an Intel Mac.
- On Windows, in PowerShell, `.\installer-windows.ps1` makes `publish\windows\MqttPad-<version>-win-x64.msi`. Add `-Runtime win-arm64` for Windows on ARM. It uses [WiX](https://wixtoolset.org), which only runs on Windows and is downloaded from NuGet during the build. If Windows PowerShell refuses to run scripts, use `powershell -ExecutionPolicy Bypass -File .\installer-windows.ps1`.
- On Linux, `./installer-linux.sh` makes `MqttPad-<version>-linux-x64.AppImage`, `.deb` and `.rpm` in `publish/linux/`. Pass `linux-arm64` for ARM; either works on an x64 or an ARM PC. It downloads the packaging tools it uses ([nfpm](https://nfpm.goreleaser.com) and [appimagetool](https://github.com/AppImage/appimagetool)) into `publish/linux/tools`, and needs `curl` and `file`.

### Just the app

`./publish-macos.sh` makes `publish/macos/MqttPad.app`, and a zip of it. On a Mac, `./publish-windows.sh` makes one `publish/windows/win-x64/MqttPad.exe` with everything it needs, so .NET doesn't have to be installed; on Windows, `installer-windows.ps1` makes the same exe on its way to the MSI. `./publish-linux.sh` makes `publish/linux/linux-x64/` with `MqttPad` and everything it needs, and a tarball of it; it also works on a Mac. The scripts take the same runtimes as the installer scripts.

### Running from source

Open `Bergdahl.MqttPad.sln` in Rider or Visual Studio and run the `Bergdahl.MqttPad.App` project, or:

```bash
dotnet run --project src/Bergdahl.MqttPad.App
```

Run the tests with `dotnet test`. They start their own MQTT broker in the test process.

## Where MqttPad keeps its settings

The server profiles (`profiles.json`) and the publish history (`history.json`) are in:

- macOS: `~/Library/Application Support/MqttPad/`
- Windows: `%APPDATA%\MqttPad\`
- Linux: `~/.config/MqttPad/` (or `$XDG_CONFIG_HOME/MqttPad/`)

Passwords are saved in plain text in `profiles.json`. If you don't want that, turn off **Save password** in the profile, and MqttPad asks for the password when it connects.

## License

MIT, see [LICENSE](LICENSE).
