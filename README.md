# ✦ Gemini Desktop Pet for Antigravity

[简体中文](./README.zh-CN.md) | **English**

An open-source, lightweight, zero-dependency floating **Gemini-chan** desktop companion plugin for **Google Antigravity** (Windows 10/11), inspired by ChatGPT's Dot / Pet desktop companion experience.

---

## ✨ Features

- **3 Switchable Forms (Morph Animation Included)**
  - **Chibi Gemini (小Gemini / Q版)** — Cute compact cat-ear chibi companion
  - **Full Gemini (大Gemini / 正常版)** — Graceful zero-gravity anime form
  - **Mini Star Orb (迷你星标 / Mini)** — Ultra-clean glowing 4-pointed star badge for distraction-free focus
- **Gravity Mode ↔ Antigravity Float Toggle**
  - **Gravity Mode (`⬇ 重力`, default)**: Real downward gravity lets Gemini-chan land and stand cleanly on top of **any visible desktop window** or the **bottom taskbar**, ride moving windows, and step off edges to drop onto surfaces below!
  - **Antigravity Float Mode (`🪐 悬浮`)**: Hover over Gemini-chan (or open the quick-chat header / right-click menu) and click the toggle button to switch to weightless Zero-G floating anywhere on screen.
- **High-FPS Multi-Frame Animation Engine (24-Frame Run Cycle — 3× Dot's 8-Frame Cap)**
  - **Directional Drag-to-Run**: Drag left to trigger a smooth **24-frame left-running animation**; drag right to smoothly mirror into a **24-frame right-running sprint** with flowing hair & tail, foot-dust sparkles, velocity-scaled playback (18–42 FPS), and a soft inertia coast on release!
  - **Midair Dangling Kick**: Hold/lift vertically to switch into a seamless **16-frame midair leg-kicking animation** with flustered expression.
  - **Living Idle & Autonomous Patrol**: 16-frame breathing/hair-sway idle loop plus optional Dot-style autonomous desktop strolling, with selectable FPS presets (`12` / `24` / `36 FPS`) in the right-click menu.
- **Compact Quick-Chat Popover (`Click` or `Alt + G`)**
  - Click Gemini-chan (or press `Alt + G` from any app) to pop open a sleek cosmic glassmorphic short dialog box right next to her.
  - Talks directly to your running local **Antigravity** instance via the official `ConversationService` (`CreateConversation` / `GetConversation` / `ListConversations`) and `agentapi`, supporting multi-turn follow-ups and model switching (`Flash` / `Pro` / `Lite`).
- **Live Antigravity Status & Offline Detection**
  - Automatically monitors Antigravity: when Antigravity is busy running a task, Gemini-chan enters her **Thinking** animation and shows a compact live activity pill above her head.
  - When Antigravity is **not running**, she switches to her **Sleeping / Standby** pose and displays a clear offline notice inside the chat popover with a one-click **Launch Antigravity** button.
  - Single-instance Named Pipe handoff: if you launch the pet standalone while Antigravity is closed and later start Antigravity, the plugin sidecar automatically wakes up and connects your running pet without creating duplicates!
- **Built-in English & Chinese Bilingual UI (`Auto` / `EN` / `中文`)**
  - Automatically detects your Windows display language on launch (English on non-Chinese Windows, Simplified Chinese on Chinese Windows).
  - Switch live at any time without restarting via the **`EN` / `中`** button in the quick-chat header, or via **Right Click / System Tray → Language / 语言**.
- **Zero External Dependencies**
  - Built in pure C# WPF (.NET Framework 4.8) — compiles with Windows' built-in `csc.exe` in ~1 second. No Node.js, Electron, or Python runtime required!

---

## 🎮 Controls

| Action | Behavior |
| :--- | :--- |
| **Single Click** | Open / close the quick chat popover |
| **Double Click** | Switch between **Chibi (小Gemini)** ↔ **Full (大Gemini)** |
| **Click & Drag** | Pick up and move Gemini-chan with live dangling animation |
| **Mouse Wheel** | Smoothly resize (`60%` – `160%`) |
| **Right Click / Tray Icon** | Switch form, scale presets, Always-on-Top, sparkle FX, reset position, launch/reconnect Antigravity, exit |
| **`Alt + G`** | Global hotkey to toggle quick chat from anywhere |

---

## 🚀 Installation

### Option 1: One-Click Plugin Install (Recommended)

```powershell
git clone https://github.com/MaximilianSiegel/gemini-desktop-pet.git
cd gemini-desktop-pet
.\install-plugin.ps1
```

Then open **Antigravity → Plugins → Installed**, find **Gemini Desktop Pet**, and enable it. Antigravity will automatically start Gemini-chan as a managed sidecar!

### Option 2: Build From Source

```powershell
.\build.ps1
```

This compiles `src/*.cs` into `sidecars\gemini-pet\GeminiPet.exe`. You can also double-click `sidecars\gemini-pet\GeminiPet.exe` standalone to preview the pet (it will show the offline notice until Antigravity connects).

---

## 🎨 Customizing Sprites

All character sprites are standard transparent PNGs in `sidecars/gemini-pet/sprites/`:

- `chibi_idle.png` / `chibi_drag.png` / `chibi_think.png` / `chibi_sleep.png`
- `normal_idle.png` / `normal_drag.png` / `normal_think.png` / `normal_sleep.png`

Swap any PNG with your own artwork (or run `tools/SpriteProcessor.cs` on chroma-key green `#00FF00` art) and restart the pet!

---

## 📁 Project Structure

```text
gemini-desktop-pet/
├── plugin.json                     # Antigravity plugin manifest
├── build.ps1                       # Zero-dependency C# WPF build script
├── install-plugin.ps1              # Installs into ~/.gemini/config/plugins/
├── assets/logo.png                 # Plugin icon for Antigravity UI
├── skills/gemini-pet/SKILL.md      # Agent skill for managing the pet
├── sidecars/gemini-pet/
│   ├── sidecar.json                # Antigravity sidecar definition
│   ├── GeminiPet.exe               # Compiled lightweight desktop pet
│   └── sprites/                    # Transparent PNG animation sprites
├── src/                            # Clean C# WPF source code
│   ├── Program.cs                  # Single-instance mutex & Named Pipe IPC
│   ├── PetI18n.cs                  # Zero-dependency English / Chinese i18n
│   ├── PetConfig.cs                # Persistent user preferences
│   ├── WindowSurfaceTracker.cs     # Win32 window-top & taskbar surface tracker
│   ├── AntigravityClient.cs        # ConversationService + agentapi bridge
│   ├── PetWindow.cs                # 60fps physics, drag animation, tray, hotkey
│   └── ChatBubbleWindow.cs         # Floating glassmorphic quick-chat popover
└── tools/SpriteProcessor.cs        # Chroma-key transparent sprite processor
```

## 📄 License

MIT License — see [LICENSE](./LICENSE).
