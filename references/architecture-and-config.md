# Architecture, Configuration & IPC Reference

This reference documents the internal structure of **Gemini Desktop Pet** (bundled in `src/`, `tools/`, `plugin.json`, and `sidecars/gemini-pet/sidecar.json`) so an AI agent can safely configure, debug, rebuild, or adapt the zero-dependency Windows WPF companion engine.

## 1. Source Code Module Map (`src/`)

All runtime logic lives in seven self-contained C# files targeting **.NET Framework 4.8 WPF**:

| File | Responsibility |
| :--- | :--- |
| `src/Program.cs` | Entry point (`[STAThread]`), global exception logging (`%APPDATA%\GeminiDesktopPet\pet.log`), single-instance `Mutex`, and Named Pipe IPC server/client handoff. |
| `src/PetI18n.cs` | Zero-dependency English / Simplified Chinese localization helper with Windows `CultureInfo.CurrentUICulture` auto-detection (`"auto"`, `"en"`, `"zh"`). |
| `src/PetConfig.cs` | `PetForm` enum (`Chibi`, `Normal`, `Mini`) and JSON persistence for `%APPDATA%\GeminiDesktopPet\config.json` via `System.Web.Script.Serialization.JavaScriptSerializer`. |
| `src/WindowSurfaceTracker.cs` | Enumerates visible Win32 top-level windows and desktop work area / taskbar bounds so gravity physics can land and walk on real window top edges. |
| `src/AntigravityClient.cs` | Local Antigravity bridge communicating via `ConversationService` (`CreateConversation`, `GetConversation`, `ListConversations`) and `agentapi`, plus online/busy/offline polling. |
| `src/PetWindow.cs` | Transparent topmost WPF pet window, 60fps gravity/float physics, directional drag-to-run and midair kick animation state machine, sprite/sheet loader, sparkle particles, system tray menu, and Win32 global hotkey (`Alt + G`). |
| `src/ChatBubbleWindow.cs` | Floating cosmic glassmorphic quick-chat popover anchored next to the pet, supporting multi-turn follow-ups, model switching (`flash` / `pro` / `lite`), and offline Antigravity launch CTA. |

## 2. Compilation Command (`build.ps1`)

The project requires **zero NuGet packages, Node.js, Electron, or Python**. It compiles directly with the built-in 64-bit .NET Framework 4.8 compiler:

```powershell
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' `
  /nologo /target:winexe /optimize+ /utf8output `
  /out:sidecars\gemini-pet\GeminiPet.exe `
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll `
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationFramework.dll `
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll `
  /r:System.Xaml.dll `
  /r:System.Drawing.dll `
  /r:System.Windows.Forms.dll `
  /r:System.Web.Extensions.dll `
  src\Program.cs src\PetI18n.cs src\PetConfig.cs src\WindowSurfaceTracker.cs `
  src\AntigravityClient.cs src\ChatBubbleWindow.cs src\PetWindow.cs
```

## 3. Configuration Schema (`%APPDATA%\GeminiDesktopPet\config.json`)

| Key | Type | Default | Valid Range / Notes |
| :--- | :--- | :--- | :--- |
| `Form` | string | `"Chibi"` | `"Chibi"`, `"Normal"`, or `"Mini"` |
| `Scale` | number | `1.0` | Clamped to `0.6` – `1.8` (mouse wheel uses `0.6` – `1.6`) |
| `Left` | number | `-1` | Window X coordinate (`-1` triggers automatic default placement) |
| `Top` | number | `-1` | Window Y coordinate (`-1` triggers automatic default placement) |
| `AlwaysOnTop` | boolean | `true` | Keeps pet above other desktop windows |
| `EnableParticles` | boolean | `true` | Toggles sparkle/dust particle trail effects |
| `MonitorActivity` | boolean | `true` | Polls Antigravity activity to display the Thinking pose & activity pill |
| `EnableAutoPatrol` | boolean | `true` | Enables autonomous desktop strolling along surfaces |
| `EnableGravity` | boolean | `true` | `true` = Gravity Mode (stands on windows/taskbar); `false` = Antigravity Float |
| `AnimationFps` | integer | `24` | Clamped to `8` – `60`; tray menu offers `12`, `24`, `36` |
| `Model` | string | `"flash"` | Quick-chat model preset (`"flash"`, `"pro"`, `"lite"`) |
| `LastConversationId` | string | `""` | Resumes the latest quick-chat conversation thread |
| `Language` | string | `"auto"` | UI language: `"auto"` (follows Windows UI culture), `"en"`, or `"zh"` |

Corrupt or unreadable JSON is safely ignored and falls back to defaults.

## 4. Single-Instance Mutex & Named Pipe IPC

- **Mutex**: `Local\Antigravity_GeminiDesktopPet_SingleInstance_v1`
- **Named Pipe**: `Antigravity_GeminiDesktopPet_IPC_v1`
- **Behavior**: If `GeminiPet.exe` is already running (e.g., launched standalone) and Antigravity subsequently starts the plugin sidecar, the second process detects the existing mutex, serializes the live session environment variables as JSON:

  ```json
  {
    "lsAddress": "<ANTIGRAVITY_LS_ADDRESS>",
    "csrfToken": "<ANTIGRAVITY_CSRF_TOKEN>",
    "appDataDir": "<ANTIGRAVITY_APP_DATA_DIR>",
    "agentApiExe": "<ANTIGRAVITY_AGENTAPI_EXE>"
  }
  ```

  writes them to the Named Pipe (1500 ms timeout), and exits cleanly. The running instance receives the payload in `PetWindow.OnExternalSessionHandoff(...)` and switches from offline/sleeping mode to live connected mode.

## 5. Antigravity Plugin & Sidecar Manifests

- **Installed path**: `%USERPROFILE%\.gemini\config\plugins\gemini-desktop-pet`
- **`plugin.json`**: Declares `name`, `displayName`, `version`, `logo` (`assets/logo.png`), `description`, `author`, `homepage`, `repository`, and `suggestedPrompts`.
- **`sidecars/gemini-pet/sidecar.json`**:
  ```json
  {
    "display_name": "Gemini Desktop Pet",
    "description": "Floating Gemini-chan desktop companion (Chibi / Normal / Mini forms) with zero-gravity drag animation and quick Antigravity chat popover.",
    "command": "./GeminiPet.exe",
    "args": [],
    "restart_policy": "on-failure"
  }
  ```

## 6. Adapting the Engine for Custom Desktop Companions

To fork or adapt this repository into a custom desktop companion:

1. Rename the Mutex and Named Pipe constants in `src/Program.cs` and the `%APPDATA%` folder name in `src/PetConfig.cs` so the custom pet does not collide with Gemini Desktop Pet.
2. Replace `AntigravityClient.cs` if connecting to a different local agent/API, or run purely standalone with custom actions in `ChatBubbleWindow.cs`.
3. Swap the PNG files in `sidecars/gemini-pet/sprites/` using the sprite pipeline in `references/sprite-customization-guide.md`.
4. Update `plugin.json` and `sidecar.json` display metadata, then recompile with `.\build.ps1`.
