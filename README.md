# Klozap

[![GitHub downloads](https://img.shields.io/github/downloads/versiogh/Klozap/total?label=downloads)](https://github.com/versiogh/Klozap/releases)

<p align="center">
  <img src="docs/images/klozap-icon.png" width="96" alt="Klozap icon">
</p>

<p align="center">
  <img src="docs/images/klozap-screenshot.png" width="634" alt="Klozap interface">
</p>

Klozap is a lightweight Windows utility for reviewing and closing application windows.

## Features

- Lists visible windows and groups them by process.
- Selects, deselects, or inverts the selection of windows.
- Requests that selected windows close normally; it does not forcibly terminate their processes.
- Provides context-menu actions to show a window, inspect its details, list a process's windows, or exclude a process/window title from the list.
- Saves window-title and process-name exclusions between runs.
- Offers White, Light, Dark, and Dracula themes, French and English interface languages, adjustable font size, and an always-on-top option.
- Can create a desktop shortcut for quick closing without opening the main interface.
- Saves application preferences and exclusions under `%LocalAppData%\CloseAllApps`.

## Limitations

When creating a snapshot, Klozap tries to identify the document associated with each application window. This depends on the information the application makes available, such as its command-line arguments or an application-specific interface. Some windows may therefore appear under **Applications without an identified document** even when a file is open. Support for retrieving document paths through application-specific interfaces may be added on a case-by-case basis.

If an application or document is not identified as expected, please [open an issue](https://github.com/versiogh/Klozap/issues/new) and include:

- The application's name and version, and your Windows version.
- What you expected to happen and what Klozap displayed instead.
- Whether the document was saved, and whether the application uses tabs or separate windows, if known.

Please do not include private document contents or other sensitive information. Reports help prioritize compatibility improvements for applications that users actually rely on.

## Download

Open the [Releases page](https://github.com/versiogh/Klozap/releases) and download one of the Windows executables attached to the latest release:

- **Self-contained** (`Klozap-1.0.0-win-x64-self-contained.exe`): includes the .NET runtime required by the application.
- **Framework-dependent** (`Klozap-1.0.0-win-x64-framework-dependent.exe`): smaller download; requires the .NET 8 Desktop Runtime for Windows x64.

Both builds target 64-bit Windows. The framework-dependent build is intended for systems where the required .NET Desktop Runtime is already installed.

## Build from source

Requirements:

- Windows
- .NET 8 SDK

Clone the repository and build the project in Release configuration:

```powershell
git clone https://github.com/versiogh/Klozap.git
cd Klozap
dotnet publish .\CloseAllApps.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The command above publishes a self-contained, single-file Windows x64 build. For a framework-dependent single-file build, use:

```powershell
dotnet publish .\CloseAllApps.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

## License

Klozap is distributed under the MIT License. See [LICENSE](LICENSE).
