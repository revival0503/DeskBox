<div align="center">

<img src="assets/hero_banner.jpg" alt="DeskBox — Windows 极简毛玻璃桌面收纳、便签与性能监控工具" width="100%" />

# DeskBox

**专为 Windows 10 / 11 打造的极简毛玻璃桌面收纳格、悬浮便签与实时硬件 / 动态风扇监控工具**

[![Release](https://img.shields.io/github/v/release/revival0503/DeskBox?style=flat-square&color=0ea5e9)](https://github.com/revival0503/DeskBox/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-10b981?style=flat-square)](LICENSE)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20(x64)-2563eb?style=flat-square)](https://github.com/revival0503/DeskBox/releases/latest)
[![Size](https://img.shields.io/badge/核心主程序-340%20KB%20原生单文件-8b5cf6?style=flat-square)](https://github.com/revival0503/DeskBox/releases/latest)

[English](README.md) | **简体中文**

</div>

---

## 为什么做 DeskBox？

市面上的桌面整理软件往往体积臃肿、收费弹广告，或者在 Win10 下拖动掉帧卡顿。**DeskBox** 使用纯原生 **C# / WPF（.NET Framework 4.8）** 从零编写——核心主程序仅约 **340 KB**，**零第三方运行库依赖、零联网遥测、零广告**，在 Windows 10 / 11 上都能保持 144Hz 般丝滑的毛玻璃体验。

### 10 秒动态演示与真机实拍

<div align="center">
<img src="assets/deskbox_demo.gif" alt="DeskBox 10 秒动态演示 — 毛玻璃收纳格、磁吸对齐与动态旋转涡轮风扇" width="96%" />
<br />
<sub>🎬 <a href="https://github.com/revival0503/DeskBox/releases/download/v1.0.0/DeskBox_10s_Promo_EN.mp4"><b>观看 / 下载 10 秒高清英文配音宣传视频（MP4，2.0 MB）</b></a></sub>
</div>

<br />

<div align="center">
<img src="assets/real_desktop_preview.jpg" alt="DeskBox Windows 10 真机实拍截图 — 毛玻璃图标收纳格与实时硬件/动态风扇监控" width="96%" />
<br />
<sub><i>Windows 10 真机实拍（125% 缩放 · Crystal 晶透主题），展示真实桌面收纳格、Ryzen 5 5600 + RTX 4060 实时温控与三颗自适应旋转涡轮风扇。</i></sub>
</div>

### 核心特性一览

| 功能模块 | 亮点体验 |
| :--- | :--- |
| **毛玻璃图标收纳格** | 真正抗锯齿圆角毛玻璃（`Crystal 晶透` / `LiquidGlass 液态玻璃` / `深色` / `午夜蓝` / `曜石黑` / `浅色` 6 套主题），磁吸对齐辅助线、双击卷起折叠、文件夹实时映射同步、拖拽覆盖防误触确认、自定义重命名与高清图标替换。 |
| **磨砂桌面便签** | 同款晶透毛玻璃卡片，支持自由字号调节、实时自动保存、锁定防误碰，告别杂乱便利贴。 |
| **Bento 性能监控卡片** | 发光双圆环实时监测 **CPU** 与 **NVIDIA 显卡**（原生直连 `nvml.dll`）、动态折线面积图、**内存**进度条、**纯物理网卡实时网速**（自动排除 Clash / TUN / VPN 虚拟网卡干扰）、**磁盘余量**与系统运行时间。 |
| **三颗动态旋转涡轮风扇** | 自动识别 [FanControl](https://github.com/Rem0o/FanControl.Releases)（可选联动），展示 **CPU / 机箱 / 显卡** 三颗毛玻璃涡轮小风扇：转速越高转得越快，0 RPM 时真正静止，缺少的通道（如笔记本无机箱风扇）自动隐藏不留空位；拖动窗口时自动暂停让道，保持丝滑。 |
| **通用 AMD + Intel CPU 温度** | 内置可选的 29.5 KB `DeskBoxSensor.exe` 传感器伴侣，基于开源签名驱动 [PawnIO](https://github.com/namazso/PawnIO)（GPL-2.0），通吃 **AMD Ryzen** 与 **Intel 酷睿** 桌面处理器。 |
| **自动中英双语** | 默认自动跟随 Windows 系统语言（中文 / 英文），也可在「设置 → 语言」中一键实时切换。 |
| **点击微音效** | 10 种零依赖点击音效，全部在内存中实时合成（默认 **清泉水滴** `WaterDrop`），下拉选中即自动试听，并可一键 **关闭音效**。 |

### v1.2.0 更新亮点

- **新增第 6 套主题 `LiquidGlass`（液态玻璃 / iOS 风格）** —— 基于圆角矩形 SDF 物理凸透镜边缘折射、RGB 微色散、柔焦壁纸源与定向菲涅耳高光渲染；拖动期间自动回落快速模糊保持丝滑，松手后重算折射图。默认主题仍保持 `Crystal`。
- **修复收纳格被 `Alt+F4` 误关问题** —— 新增 `SC_CLOSE` 与关闭门禁，拦截非授权的误关信号，防止焦点在格子上按 `Alt+F4` 导致格子消失；主动删除、托盘退出及系统关机/注销（`SessionEnding`）仍正常放行并安全落盘配置。

---

## 快速上手（下载解压即用，零门槛）

1. 前往 [**Releases 发布页**](https://github.com/revival0503/DeskBox/releases/latest) 下载 **`DeskBox_v1.2.0_Portable.zip`**（约 3.2 MB）。
2. 解压到任意文件夹（例如 `D:\Tools\DeskBox\`）。
3. 直接双击 **`DeskBox.exe`** 即可使用——**无需安装任何运行库，无需管理员权限，无弹窗，纯离线开箱即用**！

### 可选增强功能

- **开启 AMD / Intel 真实 CPU 核心温度**：
  - 右键点击「性能监控」卡片 → 选择 **「开启 CPU 温度传感器（需授权一次）」**；
  - 将自动离线安装压缩包内置的官方原版数字签名开源驱动 `components\PawnIO_setup.exe`，无需手动联网下载任何依赖。
- **开启三颗动态涡轮风扇显示**：
  - 电脑装有开源软件 [FanControl](https://github.com/Rem0o/FanControl.Releases) 时自动点亮；未安装时会自动隐藏，绝不报错。

---

## 100% 开源与安全透明声明

发布包内的每一个可执行文件均 **100% 开源、可复现、来源透明**：

| 文件 | 源码归属与协议 | 说明 |
| :--- | :--- | :--- |
| `DeskBox.exe`（约 340 KB） | [`src/`](src/) — **MIT** | 纯本地由本仓库源码经 Windows 自带 `.NET 4.8 csc.exe` 编译生成，无任何联网代码。 |
| `components/DeskBoxSensor.exe`（约 29.5 KB） | [`src_sensor/`](src_sensor/) — **MIT** | 纯只读 CPU 温度读取伴侣，内嵌官方签名模块 `AMDFamily17.bin` / `IntelMSR.bin`（[PawnIO.Modules](https://github.com/namazso/PawnIO.Modules)，**LGPL-2.1**）。 |
| `components/PawnIO_setup.exe`（3.25 MB） | [namazso/PawnIO](https://github.com/namazso/PawnIO) — **GPL-2.0** | 一字节未改的原版 v2.2.0 官方签名安装包（`namazso.eu`），默认绝不安装，仅在用户主动开启 CPU 温度时触发。 |

完整开源致谢与 SHA-256 校验值请参阅 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

---

## 从源码一键编译

**无需安装 Visual Studio，无需 NuGet**，Windows 10 / 11 自带的 `.NET 4.8` 即可 2 秒编完：

```powershell
git clone https://github.com/revival0503/DeskBox.git
cd DeskBox
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

编译产物自动输出至 `dist\DeskBox.exe`。  
*(如需同时编译 `dist\DeskBoxSensor.exe`，请先从 [namazso/PawnIO.Modules](https://github.com/namazso/PawnIO.Modules) 下载官方签名的 `AMDFamily17.bin` 与 `IntelMSR.bin` 放入 `assets\` 目录后再运行 `build.ps1`。)*

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。Copyright © 2026 [revival0503](https://github.com/revival0503)。
