# SHŪNYA 0.6 — Windows alpha

Zero-chrome browser layout: full-window page, hover-triggered independent tab and navigation overlays, configurable left/right or top/bottom tab edges, optional native translucency, pure black home with wordmark, underline search and settings button. No decorative artwork or animation engine. Instant reveal and delayed hide.

Inky Mono by Mabütype is supported when installed locally. The font is commercial and is not included or licensed under this project's MIT license. Falls back to Cascadia Mono or Consolas. Web content typography is unchanged.

Ctrl+L address, Ctrl+T new tab, Ctrl+W close, Ctrl+Tab / Ctrl+Shift+Tab cycle, Ctrl+B lock or unlock tab overlay, Ctrl+D bookmark, Ctrl+R reload, Alt+Left/Right navigation, Esc hide overlays, F11 fullscreen, F1 guide. First-launch guide included. Right-click tabs for pin, keep awake, unload, workspace and split controls. Drag tabs within their pin group to reorder.

Privacy: WebView2 InPrivate, strict tracking prevention, optional session-only site compatibility exceptions, optional denial of website permission requests, no app analytics or history database. Bookmarks, settings and downloaded files persist. Cleanup is best effort; network, websites, OS and device safety controls may still record activity. Not anonymity.

Memory: suspend idle background tabs, except active/split/pinned/keep-awake/audible/loading/downloading tabs. Manual unload can lose live state. No additional WebView for the UI. Actual RAM usage and overlay behavior not yet tested. Native opacity is not true frosted blur.

Windows 11 x64; Evergreen WebView2 required. Unsigned alpha. MIT license, except third-party components.

## 0.5 changes
Optional new-tab isolation: independent WebView2 InPrivate profiles for new isolated tabs. Existing tabs retain their current profiles. Ctrl+Shift+T creates an isolated tab (not reopen closed tab); isolated popups open independently, which may affect sign-in flows. A targeted starter ad/tracker filter intercepts subresources on 17 ad-server domains; no cosmetic filtering or guaranteed YouTube ad blocking. Session site exceptions and a local privacy report are available in the browser menu. Settings use native custom monochrome controls. No changes to OS or device safety controls. Runtime isolation, rendering, blocking, resource usage and UI require testing.

## 0.6 password tools (first security milestone)
Open Settings > Password tools or press Ctrl+Shift+P. Generate 16–64 character passwords using the OS-backed cryptographic RNG; optional punctuation, masked output, explicit copy. A local heuristic flags short, repetitive and common patterns. It does not check breaches or measure actual entropy of user-entered passwords. No password files, network service, browser lock, credential storage or autofill are added. Clipboard and process memory are not secure storage; OS clipboard history may retain copied text. Use unique passwords and MFA. Build workflow requires a password-generation and checker self-test to pass before publishing. The vault and remaining roadmap milestones are not implemented by this release.
