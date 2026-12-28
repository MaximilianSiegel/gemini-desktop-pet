# Sprite Customization & Animation Sheet Pipeline

Use this guide when replacing character art, removing green-screen backgrounds, or procedurally generating high-FPS sprite sheets for **Gemini Desktop Pet**.

All runtime sprites are loaded from `sidecars/gemini-pet/sprites/` relative to `GeminiPet.exe`.

## 1. Required Sprite Inventory

### Static State Sprites (8 Transparent PNGs)

| Filename | Role |
| :--- | :--- |
| `chibi_idle.png` | Chibi resting/standing base sprite |
| `chibi_drag.png` | Chibi picked-up / midair base sprite |
| `chibi_think.png` | Chibi busy / thinking state when Antigravity is working |
| `chibi_sleep.png` | Chibi sleeping / offline standby state |
| `normal_idle.png` | Full-proportion resting/standing base sprite |
| `normal_drag.png` | Full-proportion picked-up / midair base sprite |
| `normal_think.png` | Full-proportion busy / thinking state |
| `normal_sleep.png` | Full-proportion sleeping / offline standby state |

### Side-Profile Source Sprites (2 Transparent PNGs, Used for Run Sheet Generation)

| Filename | Role |
| :--- | :--- |
| `chibi_side.png` | Left-facing side profile for generating `chibi_run_sheet.png` |
| `normal_side.png` | Left-facing side profile for generating `normal_run_sheet.png` |

### Horizontal Animation Sprite Sheets (6 Transparent PNGs)

Each sheet is a single horizontal strip of equal-width frames:

| Filename | Frame Count | Default Frame Size (`W x H`) | Source Input |
| :--- | :---: | :---: | :--- |
| `chibi_run_sheet.png` | 24 | `340 x 360` | `chibi_side.png` |
| `normal_run_sheet.png` | 24 | `340 x 440` | `normal_side.png` |
| `chibi_kick_sheet.png` | 16 | `280 x 340` | `chibi_drag.png` |
| `normal_kick_sheet.png` | 16 | `300 x 420` | `normal_drag.png` |
| `chibi_idle_sheet.png` | 16 | `260 x 340` | `chibi_idle.png` |
| `normal_idle_sheet.png` | 16 | `300 x 420` | `normal_idle.png` |

*(Note: Right-running animation is mirrored automatically at runtime from the left-facing run sheet.)*

## 2. Zero-Dependency Asset Toolchain (`tools/`)

The repository includes three standalone C# tools in `tools/` that compile with Windows' built-in `csc.exe` (no Photoshop, ImageMagick, or Python required):

### A. Chroma-Key Green Background Removal (`tools/SpriteProcessor.cs`)

Converts chroma-key green (`#00FF00`) artwork into tightly cropped, edge-defringed transparent PNGs:

```powershell
$Csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $Csc /nologo /optimize+ /out:tools\SpriteProcessor.exe /r:System.Drawing.dll tools\SpriteProcessor.cs
.\tools\SpriteProcessor.exe <inputDir> <outputDir> [maxHeight]
```

### B. Turnaround Side-Profile Extraction (`tools/SideProfileExtractor.cs`)

Extracts clean transparent left-facing side-profile sprites from white-background character turnaround sheets:

```powershell
& $Csc /nologo /optimize+ /out:tools\SideProfileExtractor.exe /r:System.Drawing.dll tools\SideProfileExtractor.cs
.\tools\SideProfileExtractor.exe <chibiSheet> <normalSheet> sidecars\gemini-pet\sprites\chibi_side.png sidecars\gemini-pet\sprites\normal_side.png
```

### C. Procedural 24-Frame & 16-Frame Sheet Generator (`tools/AnimationSheetGenerator.cs`)

Synthesizes all six animation sheets directly from the base transparent PNGs using classical 8-keyframe run mechanics interpolated with periodic Catmull-Rom splines (counter-rotated upright head, athletic torso lean, articulated limbs, and trailing hair/tail motion):

```powershell
& $Csc /nologo /optimize+ /out:tools\AnimationSheetGenerator.exe /r:System.Drawing.dll tools\AnimationSheetGenerator.cs
.\tools\AnimationSheetGenerator.exe sidecars\gemini-pet\sprites [optionalPreviewDir]
```

## 3. Applying Custom Sprites

1. Replace the desired PNGs in `sidecars/gemini-pet/sprites/` (or regenerate the animation sheets with `AnimationSheetGenerator.exe`).
2. Re-run `.\install-plugin.ps1` to sync updated sprites into `%USERPROFILE%\.gemini\config\plugins\gemini-desktop-pet\sidecars\gemini-pet\sprites\`.
3. Restart `GeminiPet.exe` (or toggle the plugin off and on in Antigravity) to verify the updated animations.
