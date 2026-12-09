# Changelog

All notable changes to Klozap are documented here.

## [1.0.1] - Unreleased

### Fixed
- Fixed exclusion confirmation dialogs opening behind the main window when excluding a process or window title from the context menu.
- Preserved the application's always-on-top behavior for these confirmation dialogs, so they remain visible above the main window when that option is enabled.

## [1.0.0]

- Initial public release.
- Review and close visible application windows without forcibly terminating their processes.
- Group windows by process and provide context-menu actions for window inspection and exclusions.
- Save process and window-title exclusions between runs.
- Support White, Light, Dark, and Dracula themes, French and English interface languages, adjustable font size, and an always-on-top option.
- Provide self-contained and framework-dependent Windows x64 builds.
