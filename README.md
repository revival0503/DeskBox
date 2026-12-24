<div align="center">

<img src="assets/hero_banner.jpg" alt="DeskBox — Frosted-Glass Desktop Organizer, Sticky Notes & Live Hardware Monitor" width="100%" />

# DeskBox

**Ultra-lightweight Frosted-Glass Desktop Organizer, Sticky Notes & Live Hardware / Fan Monitor for Windows 10 / 11**

[![Release](https://img.shields.io/github/v/release/revival0503/DeskBox?style=flat-square&color=0ea5e9)](https://github.com/revival0503/DeskBox/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-10b981?style=flat-square)](LICENSE)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20(x64)-2563eb?style=flat-square)](https://github.com/revival0503/DeskBox/releases/latest)
[![Size](https://img.shields.io/badge/Core%20Binary-340%20KB%20Native-8b5cf6?style=flat-square)](https://github.com/revival0503/DeskBox/releases/latest)

**English** | [简体中文](README_CN.md)

</div>

---

## Why DeskBox?

Most Windows desktop organizers are bloated, subscription-locked, or sluggish during dragging. **DeskBox** is built from scratch in pure native **C# / WPF (.NET Framework 4.8)** — compiling down to a single **~340 KB** binary with **zero external runtime dependencies**, **zero ads**, **zero telemetry**, and **butter-smooth frosted-glass rendering** on Windows 10 & 11.

### 10-Second Live Demo & Desktop Screenshot

<div align="center">
<img src="assets/deskbox_demo.gif" alt="DeskBox 10-Second Live Feature Showcase — Frosted-Glass Boxes, Magnetic Snap & Animated Cooling Fans" width="96%" />
<br />
<sub>🎬 <a href="https://github.com/revival0503/DeskBox/releases/download/v1.0.0/DeskBox_10s_Promo_EN.mp4"><b>Watch / Download 10s HD Video with English Voiceover (MP4, 2.0 MB)</b></a></sub>
</div>

<br />

<div align="center">
<img src="assets/real_desktop_preview.jpg" alt="DeskBox Real Windows 10 Desktop Screenshot — Frosted-Glass Icon Boxes & Live Hardware/Fan Monitor" width="96%" />
<br />
<sub><i>Real capture on Windows 10 (125% DPI, Crystal Glass theme) — zero mockups, showing live Ryzen 5 5600 + RTX 4060 telemetry and adaptive spinning cooling fans. Full English & Chinese UI auto-switches with your OS locale.</i></sub>
</div>

### Key Highlights

| Module | What You Get |
| :--- | :--- |
| **Frosted-Glass Icon Boxes** | True anti-aliased rounded glass containers (`Crystal`, `LiquidGlass`, `Dark`, `MidnightBlue`, `Obsidian`, `Light`), magnetic snap-to-grid & alignment guides, instant roll-up headers, custom icon & folder portal sync, drag-and-drop overwrite confirmation & custom icon renaming. |
| **Frosted Sticky Notes** | Translucent glass desktop notes with resizable typography, instant auto-save, lock/unlock protection, and zero visual clutter. |
| **Bento Performance Monitor** | Luminous circular **CPU** & **NVIDIA GPU** gauges (`nvml.dll` direct P/Invoke), real-time area sparklines, **RAM** bar, **physical-NIC-only** network speed (auto-ignores Clash/TUN/VPN virtual adapters), **Storage** bars, and system uptime. |
| **Animated Cooling Fan Turbines** | Auto-detects [FanControl](https://github.com/Rem0o/FanControl.Releases) (optional) and displays adaptive animated **CPU / Case / GPU** turbine fans whose rotation speeds match live RPMs — smoothly stopping at `0 RPM` and auto-hiding missing channels. |
| **Universal AMD & Intel CPU Temp** | Optional 29.5 KB `DeskBoxSensor.exe` companion built on the open-source signed [PawnIO](https://github.com/namazso/PawnIO) driver (GPL-2.0) — works out of the box on both **AMD Ryzen** and **Intel Core** desktop CPUs. |
| **Auto Bilingual UI** | Automatically follows your Windows locale (**English** & **Simplified Chinese**), with 1-click live switching in Settings. |
| **Tactile Click Micro-Sounds** | 10 zero-dependency click sounds synthesized in memory at runtime (default: **Water Droplet** `WaterDrop`), with instant preview on selection and a one-click **Off** switch. |

### What's New in v1.2.0

- **New `LiquidGlass` (iOS-style) Theme** — adds a 6th glass preset powered by an offline rounded-rect SDF edge-refraction engine with subtle RGB chromatic dispersion, Apple-style vibrancy blur, and directional Fresnel rim highlights (smoothly falls back to fast blur while dragging, then re-renders on drop). `Crystal` remains the default theme.
- **Accidental `Alt+F4` Close Protection** — desktop boxes, sticky notes, and the monitor card now intercept unintended `SC_CLOSE` / `Alt+F4` close signals so boxes never vanish by mistake. Intentional deletion, tray exit, and Windows shutdown/sign-out (`SessionEnding`) still close cleanly and flush `layout.json`.

---

## Quick Start (Ready to Use — Zero Setup)

1. Download **`DeskBox_v1.2.0_Portable.zip`** from [**Releases**](https://github.com/revival0503/DeskBox/releases/latest).
2. Extract anywhere (e.g., `D:\Tools\DeskBox\`).
3. Double-click **`DeskBox.exe`** — ready immediately with **no installer, no extra runtimes, and no admin prompt**!

### Optional Add-ons (Zero Extra Downloads Needed)

- **Real-Time CPU Temperature (AMD Ryzen & Intel Core)**:
  - Right-click the **Performance Monitor** card → **Enable CPU Temp Sensor**.
  - DeskBox uses the unmodified, officially signed open-source `components\PawnIO_setup.exe` bundled inside the portable ZIP (one-time UAC prompt, works completely offline).
- **Animated Cooling Fans**:
  - Simply install [FanControl](https://github.com/Rem0o/FanControl.Releases) if you want automatic silent fan curves + live spinning fan turbines in DeskBox. If FanControl is not installed, DeskBox hides the fan section cleanly with zero errors.

---

## 100% Open Source & Security Transparency

Every single executable distributed in Releases is **100% open source** and verifiable:

| File | Source / License | Notes |
| :--- | :--- | :--- |
| `DeskBox.exe` (~340 KB) | [`src/`](src/) — **MIT** | Compiled directly from this repository using Windows built-in `.NET 4.8 csc.exe`. Zero network code. |
| `components/DeskBoxSensor.exe` (~29.5 KB) | [`src_sensor/`](src_sensor/) — **MIT** | Read-only CPU thermal reader embedding official signed `AMDFamily17.bin` & `IntelMSR.bin` ([PawnIO.Modules](https://github.com/namazso/PawnIO.Modules), **LGPL-2.1**). |
| `components/PawnIO_setup.exe` (3.25 MB) | [namazso/PawnIO](https://github.com/namazso/PawnIO) — **GPL-2.0** | Unmodified official v2.2.0 signed installer (`namazso.eu`). Never installed without user action. |

See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for full license attributions and official SHA-256 verification details.

---

## Build from Source

DeskBox requires **no Visual Studio** and **no NuGet packages** — just Windows 10/11 (which already includes `.NET Framework 4.8 csc.exe`):

```powershell
git clone https://github.com/revival0503/DeskBox.git
cd DeskBox
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

`dist\DeskBox.exe` compiles in ~2 seconds!  
*(To also compile `dist\DeskBoxSensor.exe`, place the official signed `AMDFamily17.bin` and `IntelMSR.bin` from [namazso/PawnIO.Modules](https://github.com/namazso/PawnIO.Modules) into `assets\` before running `build.ps1`.)*

---

## License

Released under the [MIT License](LICENSE). Copyright © 2026 [revival0503](https://github.com/revival0503).
