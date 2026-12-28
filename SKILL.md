---
name: gemini-desktop-pet
description: >-
  Install, configure, customize, rebuild, and troubleshoot the zero-dependency
  Windows WPF Gemini Desktop Pet (Gemini-chan) plugin for Google Antigravity,
  or adapt its C# WPF desktop-companion engine (window-top gravity physics,
  24-FPS Catmull-Rom sprite sheet pipeline, global Alt+G quick-chat popover,
  and Named Pipe single-instance IPC). Use when the user asks to set up or fix
  Gemini Desktop Pet, switch or customize pet sprites/animations, edit
  GeminiDesktopPet config.json, compile GeminiPet.exe with built-in csc.exe,
  or build a lightweight Windows AI desktop companion without Electron/Node.js.
license: MIT
compatibility: >-
  Windows 10/11 with .NET Framework 4.8 (built-in csc.exe) and PowerShell 5.1+.
  Connects to local Google Antigravity or runs standalone in offline mode.
metadata:
  author: MaximilianSiegel
  version: "1.1.0"
  repository: "https://github.com/MaximilianSiegel/gemini-desktop-pet"
---

# Gemini Desktop Pet — Setup, Customization & Zero-Dependency WPF Companion Skill

Use this skill to build, install, operate, customize, or extend **Gemini Desktop Pet** — a self-contained, zero-dependency C# WPF (.NET Framework 4.8) floating desktop companion for **Google Antigravity** on Windows 10/11. All C# source files (`src/`), sprite processing tools (`tools/`), manifests (`plugin.json`, `sidecars/gemini-pet/sidecar.json`), and PowerShell build/install scripts (`build.ps1`, `install-plugin.ps1`) are bundled directly inside this skill package.

## When to Use This Skill

Activate this skill whenever the user asks to:

- Install, enable, launch, restart, or uninstall the **Gemini Desktop Pet** plugin for Antigravity.
- Inspect or modify user preferences (`Language`, `Form`, `Scale`, `EnableGravity`, `EnableAutoPatrol`, `AnimationFps`, `AlwaysOnTop`, `Model`) in `%APPDATA%\GeminiDesktopPet\config.json`.
- Diagnose offline status, missing hotkeys (`Alt + G`), duplicate instances, or runtime crashes via `%APPDATA%\GeminiDesktopPet\pet.log`.
- Replace character art, process chroma-key `#00FF00` sprites, extract side profiles, or generate smooth **24-frame run / 16-frame kick / 16-frame idle** sprite sheets.
- Compile `GeminiPet.exe` from source using Windows' built-in `csc.exe` (no Visual Studio, Node.js, Electron, or Python required), or extend/adapt the C# WPF desktop-pet architecture for a custom desktop companion.

## Quick Capabilities Overview

- **Three Switchable Forms (with morph transitions)**: `Chibi` (compact cat-ear Q-version), `Normal` (full-proportion anime form), and `Mini` (minimal glowing 4-pointed star orb).
- **Dual Physics Modes**:
  - **Gravity Mode (default)**: Tracks visible desktop window top edges and the taskbar via `WindowSurfaceTracker.cs`, letting the pet land on windows, ride moving windows, and drop off edges.
  - **Antigravity Float Mode**: Weightless Zero-G floating anywhere on screen.
- **High-FPS Procedural Animation Engine**: 24-frame directional run cycle (velocity-scaled 18–42 FPS with inertia coast), 16-frame midair dangling kick, and 16-frame breathing/hair-sway idle loop with selectable `12` / `24` / `36` FPS presets.
- **Quick-Chat Popover (`Click` or `Alt + G`)**: Glassmorphic floating chat dialog wired to local Antigravity (`ConversationService` + `agentapi`) with multi-turn follow-ups and `flash` / `pro` / `lite` model selection.
- **Live Status & Single-Instance Handoff**: Shows a thinking indicator when Antigravity is busy, switches to sleeping pose when offline (with one-click Antigravity launch), and uses a Windows Mutex + Named Pipe to hand off live session credentials to an already-running standalone pet without spawning duplicates.
- **Built-in English & Chinese UI (`Auto` / `EN` / `中文`)**: Auto-detects Windows UI culture on startup and supports instant live switching via the quick-chat header (`EN` / `中`) or **Right Click / Tray -> Language / 语言** (persisted as `"Language": "auto" | "en" | "zh"` in `config.json`).

## Workflow 1: Build, Install & Launch (Fully Self-Contained)

All required source files and scripts are bundled in this skill directory — no external downloads are required.

1. **Compile `GeminiPet.exe` from the bundled C# source** using Windows' built-in .NET Framework 4.8 compiler (`csc.exe`):

   ```powershell
   .\build.ps1
   ```

   This compiles `src/*.cs` directly into `sidecars\gemini-pet\GeminiPet.exe` in ~1 second.

2. **Install as an Antigravity plugin** (copies the compiled sidecar, `plugin.json`, and runtime files into `%USERPROFILE%\.gemini\config\plugins\gemini-desktop-pet`):

   ```powershell
   .\install-plugin.ps1
   ```

3. **Enable in Antigravity**: Direct the user to open **Antigravity -> Plugins -> Installed -> Gemini Desktop Pet** and toggle it on. Antigravity launches `sidecars/gemini-pet/GeminiPet.exe` automatically as a managed sidecar (defined in `sidecars/gemini-pet/sidecar.json` with `restart_policy: "on-failure"`).

4. **Standalone preview (optional)**: Launch `sidecars\gemini-pet\GeminiPet.exe` directly to preview physics, animations, and forms without Antigravity running (works immediately in Mini Star Orb vector mode even before adding custom PNG sprites). When Antigravity starts later, the sidecar forwards live session environment variables over Named Pipe IPC so the running pet wakes up seamlessly.

## Workflow 2: Configure & Manage Runtime Behavior

User preferences persist in `%APPDATA%\GeminiDesktopPet\config.json` (see [references/architecture-and-config.md](references/architecture-and-config.md) for the full schema and defaults).

### Common User Controls

| Input | Action |
| :--- | :--- |
| **Single Click** | Toggle the floating quick-chat popover |
| **Double Click** | Toggle between `Chibi` and `Normal` forms |
| **Click & Drag** | Pick up the pet (vertical lift triggers 16-frame kick; horizontal drag triggers 24-frame directional sprint) |
| **Mouse Wheel** | Smoothly resize scale (`0.6` to `1.6`) |
| **Right Click / System Tray** | Switch form, toggle Gravity / Antigravity Float, adjust scale/FPS (`12`/`24`/`36`), toggle Always-on-Top / sparkles / auto-patrol, reset position, reconnect or launch Antigravity, exit |
| **`Alt + G`** | Global hotkey to toggle quick chat from any application |

### Programmatic Config Updates

When the user asks to change defaults (for example: disable auto-patrol, switch default form to `Normal`, lock `AnimationFps` to `36`, or reset an off-screen window position):

1. Read `%APPDATA%\GeminiDesktopPet\config.json` if it exists.
2. Update only the requested fields (set `"Left": -1` and `"Top": -1` to reset off-screen coordinates).
3. Inform the user to restart the pet (via tray menu or plugin reload) so the updated JSON is loaded cleanly.

## Workflow 3: Customize Sprites & Generate Sprite Sheets

All active art assets live under `sidecars/gemini-pet/sprites/` (both in the repo and in the installed plugin folder `%USERPROFILE%\.gemini\config\plugins\gemini-desktop-pet\sidecars\gemini-pet\sprites\`).

- **Static states** (8 PNGs): `{chibi|normal}_{idle|drag|think|sleep}.png`
- **Side profiles** (2 PNGs): `chibi_side.png`, `normal_side.png`
- **Animation strips** (6 horizontal PNG sheets):
  - `{chibi|normal}_run_sheet.png` — 24 frames
  - `{chibi|normal}_kick_sheet.png` — 16 frames
  - `{chibi|normal}_idle_sheet.png` — 16 frames

For full sprite dimensions, chroma-key `#00FF00` defringing (`SpriteProcessor.cs`), turnaround sheet slicing (`SideProfileExtractor.cs`), and procedural Catmull-Rom spline animation generation (`AnimationSheetGenerator.cs`), load [references/sprite-customization-guide.md](references/sprite-customization-guide.md).

After updating sprites in the repository, re-run `.\install-plugin.ps1` (or copy the updated PNGs into `%USERPROFILE%\.gemini\config\plugins\gemini-desktop-pet\sidecars\gemini-pet\sprites\`) and restart the pet.

## Workflow 4: Build From Source & Extend the WPF Engine

No external SDK or IDE is needed. Verify Windows' built-in .NET Framework 4.8 compiler exists at `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, then run:

```powershell
.\build.ps1
```

This compiles all seven source files (`Program.cs`, `PetI18n.cs`, `PetConfig.cs`, `WindowSurfaceTracker.cs`, `AntigravityClient.cs`, `ChatBubbleWindow.cs`, `PetWindow.cs`) with `/target:winexe /optimize+ /utf8output` directly into `sidecars\gemini-pet\GeminiPet.exe` in roughly 1 second.

Before editing C# source code or adapting the architecture into a brand-new desktop companion, read [references/architecture-and-config.md](references/architecture-and-config.md) to review module boundaries, IPC protocol, and build flags.

## Workflow 5: Troubleshooting Checklist

When diagnosing user issues, check in this order:

1. **Compiler missing during build**: Confirm `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` and `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationFramework.dll` exist (standard on Windows 10/11 with .NET Framework 4.8).
2. **Pet stuck in Sleeping / Offline state**: Verify Antigravity is running and the plugin is enabled under **Plugins -> Installed**. Check that the sidecar passes `ANTIGRAVITY_LS_ADDRESS` and `ANTIGRAVITY_CSRF_TOKEN`.
3. **Pet lost off-screen (multi-monitor change)**: Reset `"Left": -1` and `"Top": -1` in `%APPDATA%\GeminiDesktopPet\config.json` or use **Reset Position** from the system tray icon.
4. **Hotkey `Alt + G` not responding**: Another Windows app may have already registered `Alt + G`; users can still single-click the pet or adjust `VK_G` / `MOD_ALT` in `src/PetWindow.cs` and rebuild.
5. **Runtime errors**: Inspect `%APPDATA%\GeminiDesktopPet\pet.log` for timestamped `UnhandledException`, `DispatcherUnhandledException`, or startup stack traces.

## Additional Resources

- Architecture, IPC protocol, manifest schemas, and `config.json` reference: [references/architecture-and-config.md](references/architecture-and-config.md)
- Sprite inventory and zero-dependency C# sprite/animation sheet toolchain: [references/sprite-customization-guide.md](references/sprite-customization-guide.md)
- License: MIT License (bundled with the repository and skill package)
