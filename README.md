# ExacodePowerToys

A C# / .NET 10 WPF desktop app: global hotkey → capture selection → 3 AI versions in
a frameless popup, with Replace / Copy / regenerate, tray icon, Settings, Welcome,
theme, and startup toggle. Small binary, no runtime frameworks beyond .NET.

The same hotkey adapts to the input language: **English** text is rewritten (grammar /
technical / natural), while **non-English** text (e.g. Vietnamese) is translated into
English (translation / technical / natural). The AI decides rewrite-vs-translate from the
input itself — no separate mode or hotkey.

> Successor to an earlier Python/PySide6 build (now removed) — the WPF version drops the
> Qt runtime for a much smaller footprint.

---

## 1. Prerequisites

| Tool | Needed for | Notes |
|------|-----------|-------|
| **.NET 10 SDK** | dev + build | `dotnet --version` must report ≥ 10. Or install Visual Studio 2022 with the ".NET desktop development" workload. |
| **Inno Setup 6.3+** | building the installer | Provides `ISCC.exe`. 6.3+ is required for the PNG wizard art; 6.1+ for the runtime auto-download page. Download: https://jrsoftware.org/isdl.php |

All commands below are run from the `wpf` folder:

```bash
cd wpf
```

---

## 2. Run in development

```bash
dotnet run
```

The app starts into the tray (no main window). On first run — or whenever no API key
is saved — the **Welcome** window opens to enter and verify a key.

> **Tip — no API key?** Enter `demo` as the key. This runs fully offline with mock
> rewrites, so you can exercise the hotkey → popup → Replace/Copy flow without a live
> endpoint. (See `AiClient.IsDemoKey`.)

Default trigger hotkey is **Ctrl+Alt+C**: select text in any app, press it, and the
popup appears bottom-right with three rewrites.

---

## 3. Build a release (publish)

Two flavors — pick based on whether the target PC has the .NET runtime.

### a) Framework-dependent (smallest, ~250 KB)

Needs the **.NET 10 Desktop Runtime** already installed on the target PC.

```bash
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

### b) Self-contained (larger, no runtime needed on target)

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

Either way the output lands in:

```
bin\Release\net10.0-windows\win-x64\publish\
```

> ⚠️ **Do not add `-p:PublishTrimmed=true`.** This app uses WinForms (for the tray
> icon), and trimming is unsupported with WinForms — it fails with NETSDK1175.

---

## 4. Build the installer

The [installer.iss](installer.iss) script is already pointed at the framework-dependent
publish folder above, so the flow is:

```bash
# 1. Publish framework-dependent (step 3a)
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true

# 2. Compile the installer
ISCC installer.iss
```

This produces:

```
dist\ExacodePowerToys-Setup.exe
```

What the installer does:

- **Branded modern wizard** — blue Welcome/Finished banner and inner-page logo, matching
  the [UI mockup](docs/ui-mockups.html) (art in [Assets/installer/](Assets/installer)).
- **Optional tasks** — create a desktop shortcut, and launch at Windows startup (both
  offered on the "Select additional tasks" page).
- **Runtime bootstrap** — since it packages the *framework-dependent* build, at install
  time it checks for the .NET 10 Desktop Runtime and, if missing, downloads + installs it
  silently (needs internet during install). See the `[Code]` section of the script.

> If `aka.ms` ever 404s for the runtime, update `DotNetUrl` in the script from
> https://dotnet.microsoft.com/download/dotnet/10.0 (".NET Desktop Runtime" x64).

If you instead ship the **self-contained** build (step 3b), the runtime is already
bundled — you can drop the download logic from the script, or just leave it (the check
finds the runtime present and skips the download).

---

## 5. Project layout

```
ExacodePowerToys.csproj   WPF + WinForms (tray) project
App.xaml(.cs)               Entry point: tray, hotkey wiring, orchestration
AppInfo.cs                  Name / author / version constants
installer.iss               Inno Setup script → dist\...-Setup.exe
Services/
  AppConfig.cs              Settings model + %APPDATA% JSON load/save
  AiClient.cs               HttpClient call → 3 variants; TestConnection; demo mock
  TextCapture.cs            Selection read (UI Automation fast path → clipboard fallback)
                            + Ctrl+V paste-back; all runs on a background STA thread
  HotkeyService.cs          Global hotkey via RegisterHotKey on a hidden window
  StartupManager.cs         HKCU Run key
  ThemeManager.cs           System/Light/Dark color-dictionary swap
  WindowEffects.cs          Win11 DWM rounded corners for frameless windows
Windows/
  SuggestionPopup           Frameless, no-activate popup; click-outside to dismiss
  SettingsWindow            Frameless custom title bar; API / Behavior / About
  WelcomeWindow             First-run key entry + verify
Resources/
  Colors.Light.xaml / Colors.Dark.xaml   Theme brushes
  Styles.xaml               Buttons, textbox, toggle switch, nav
Assets/icons/               The blue/black .ico set (source masters in ico/)
Assets/installer/           Wizard banner + small logo PNGs
```

Settings are stored per-user at `%APPDATA%\ExacodePowerToys\config.json`. The API key
can also come from the `EXACODE_API_KEY` environment variable (which wins and is never
written back to disk).

---

## 6. Status: scaffold

This compiles-clean by design but was authored without a local .NET SDK, so treat it
as a starting point to open in Visual Studio. Known rough edges to verify first:

- **DPI**: popup positioning uses `GetCursorPos` (physical px) vs WPF work area
  (DIP). On non-100% displays add a per-monitor-v2 manifest and scale the point.
- **Digit hotkeys**: the recorder in `SettingsWindow` emits `d1`, `d2`… for number keys,
  which `HotkeyService.TryParse` doesn't map — pick a shared normalization before relying
  on digit combos.
- **Replace paste-back** relies on the popup never activating (WS_EX_NOACTIVATE);
  verify focus stays with the source app on your target apps.
