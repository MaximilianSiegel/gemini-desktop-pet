---
name: gemini-pet
description: >-
  Manage, launch, rebuild, or customize the Gemini Desktop Pet plugin for
  Antigravity (switch Chibi/Normal/Mini sprites, rebuild GeminiPet.exe, or
  check plugin status).
---

# Gemini Desktop Pet Skill

This plugin ships an interactive Windows desktop companion (**Gemini-chan**)
that connects to your running local Antigravity instance.

## Features

- **Switchable Forms**:
  - **小Gemini (Chibi)** — adorable Q-version cat-ear Gemini-chan
  - **大Gemini (Normal)** — full-proportion starry zero-gravity Gemini-chan
  - **迷你星标 (Mini)** — compact glowing 4-pointed star orb
- **Drag & Zero-Gravity Physics**: Hold and drag Gemini-chan with velocity-based
  pendulum swing, midair dangling pose, sparkle trails, and soft landing bounce.
- **Quick Chat Popover**: Single-click Gemini-chan (or press `Alt + G`) to open
  a compact glassmorphic dialog box connected directly to Antigravity via
  `ConversationService` and `agentapi`.
- **Offline Detection**: Automatically switches to sleepy/resting pose and
  prompts you when Antigravity is not running, with a one-click launch button.

## User Controls

- **Single Click** — Open / close the quick chat popover
- **Double Click** — Toggle between 小Gemini (Chibi) and 大Gemini (Normal)
- **Click & Drag** — Pick up and move Gemini-chan with live dangling animation
- **Mouse Wheel** — Smoothly resize (`60%` – `160%`)
- **Right Click / Tray Icon** — Switch forms, toggle Always-on-Top / sparkles,
  reset position, reconnect Antigravity, or exit
- **`Alt + G`** — Global hotkey to summon the quick chat box from any window

## Customizing Sprites

Replace any PNG file inside `sidecars/gemini-pet/sprites/`:

- `chibi_idle.png`, `chibi_drag.png`, `chibi_think.png`, `chibi_sleep.png`
- `normal_idle.png`, `normal_drag.png`, `normal_think.png`, `normal_sleep.png`

Restart the pet to load new sprites immediately.
