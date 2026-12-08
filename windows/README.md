# SHŪNYA 0.3 — Windows alpha

Borderless monochrome editorial window with custom minimize, maximize and close controls, draggable title bar, edge resizing, framed tabs, dark workspace picker and original static vector start-page artwork. Chrome-like address bar and navigation, Zen-inspired graphite vertical tabs, compact mode, optional horizontal tabs, session workspaces and split view.

## Controls
Ctrl+L address, Ctrl+T new tab, Ctrl+W close, Ctrl+Tab switch, Ctrl+B compact mode, Ctrl+D bookmark, Alt+Left/Right history, Ctrl+R reload, F11 fullscreen. Right-click a tab to move workspace, split, keep awake or manually unload.

## Privacy and memory
WebView2 InPrivate controllers; no app browsing-history database. Strict tracking prevention by default, with temporary exact-host Balanced exceptions. Permission prompts; password saving and autofill disabled. Preferences and explicitly saved bookmarks are retained, as are downloads. Cleanup on normal shutdown is best effort; crashes, operating system logs, older versions' saved data and external services can retain information. Not anonymity; does not bypass device safety controls.

Background tabs suspend after five minutes by default; active and split tabs, audible tabs, loading pages and downloads are excluded. Use Keep awake for important tabs, including silent calls and forms. Manual unload discards live page state with a warning. Suspension is not a fixed RAM limit. No telemetry added by SHŪNYA.

Windows 11 x64, Evergreen WebView2 Runtime required. Unsigned experimental alpha. Runtime compatibility, privacy behavior and resource consumption require testing. Existing 0.1 release stays available.

Build with .NET 10 SDK: dotnet publish Shunya.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true

MIT license; see root LICENSE.
