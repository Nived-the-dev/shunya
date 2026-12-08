# SHŪNYA 0.4 — Windows alpha

Zero-chrome browser layout: full-window page, hover-triggered independent tab and navigation overlays, configurable left/right or top/bottom tab edges, optional native translucency, pure black home with wordmark, underline search and settings button. No decorative artwork or animation engine. Instant reveal and delayed hide.

Inky Mono by Mabütype is supported when installed locally. The font is commercial and is not included or licensed under this project's MIT license. Falls back to Cascadia Mono or Consolas. Web content typography is unchanged.

Ctrl+L address, Ctrl+T new tab, Ctrl+W close, Ctrl+Tab / Ctrl+Shift+Tab cycle, Ctrl+B lock or unlock tab overlay, Ctrl+D bookmark, Ctrl+R reload, Alt+Left/Right navigation, Esc hide overlays, F11 fullscreen, F1 guide. First-launch guide included. Right-click tabs for pin, keep awake, unload, workspace and split controls. Drag tabs within their pin group to reorder.

Privacy: WebView2 InPrivate, strict tracking prevention, optional session-only site compatibility exceptions, optional denial of website permission requests, no app analytics or history database. Bookmarks, settings and downloaded files persist. Cleanup is best effort; network, websites, OS and device safety controls may still record activity. Not anonymity.

Memory: suspend idle background tabs, except active/split/pinned/keep-awake/audible/loading/downloading tabs. Manual unload can lose live state. No additional WebView for the UI. Actual RAM usage and overlay behavior not yet tested. Native opacity is not true frosted blur.

Windows 11 x64; Evergreen WebView2 required. Unsigned alpha. MIT license, except third-party components.
