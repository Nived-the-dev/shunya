# SHŪNYA for Windows (alpha)
Native .NET WinForms and Microsoft Edge WebView2. Windows 11 x64; Evergreen WebView2 Runtime required. No Electron or extra web UI engine.
Ctrl+Space opens the monochromatic nucleus, Esc resumes, Ctrl+T opens a new node, Ctrl+W closes, Ctrl+Tab switches, F11 restores the normal window, F1 displays help. Use the settings dialog to choose a preset and edit shortcuts. Right-click the constellation for workspace controls.
Only one live WebView2 control is retained; switching nodes discards live page state and in-page history. Session URLs are stored locally. Tracking prevention defaults to Strict with host-specific Balanced exceptions using separate profiles. Some sign-in and popup flows may fail. No guarantees of RAM consumption, site compatibility or production security. This is an unsigned experimental build; no runtime validation yet.
Build using .NET 10 SDK: dotnet publish Shunya.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
MIT license (see root LICENSE).
