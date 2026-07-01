# image-saver

A tiny Windows tray app for saving images fast.

- **Drag & drop** any file onto the window: images are converted and saved as PNG; other files are copied as-is.
- **Drag an image straight off a webpage** (no local file, just an `<img>` you drag out of a browser tab) — the same way you can drop an image into Claude's chat. This is handled via Windows' "virtual file" drag data, not a real file path.
- **Ctrl+V** while the window is focused pastes a screenshot (or copied files) from the clipboard and saves it as PNG.
- **Ctrl+Alt+V** works globally, even while the app is minimized to the system tray — take a screenshot (e.g. with `PrtScn` or the Snipping Tool), then hit the hotkey from anywhere.
- Files are saved to a folder you choose (default: `Pictures\ImageSaver`), with automatic timestamped names and collision-safe numbering.
- Closing the window minimizes to the tray instead of quitting; use the tray icon's right-click menu to change the save folder, toggle the global hotkey, or exit.

## Requirements

- Windows 10/11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) to build (not required to run the published exe)

## Build & run

```powershell
cd ImageSaver
dotnet run
```

## Publish a standalone .exe

This produces a single `ImageSaver.exe` that runs on Windows without installing .NET separately:

```powershell
cd ImageSaver
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

The exe will be in `ImageSaver/bin/Release/net8.0-windows/win-x64/publish/ImageSaver.exe`. Copy it anywhere and run it — no installer needed. Optionally add a shortcut to it in `shell:startup` to launch it automatically at login.
