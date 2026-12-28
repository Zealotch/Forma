# Forma

Lightweight, modern Windows file converter for images, audio, video, and PDF with native Explorer context menu integration.

[![CI](https://img.shields.io/github/actions/workflow/status/Zealotch/Forma/ci.yml?branch=main&label=CI)](https://github.com/Zealotch/Forma/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/Zealotch/Forma?include_prereleases&label=Release)](https://github.com/Zealotch/Forma/releases)
[![Downloads](https://img.shields.io/github/downloads/Zealotch/Forma/total?label=Downloads)](https://github.com/Zealotch/Forma/releases)
[![License: MIT](https://img.shields.io/github/license/Zealotch/Forma?color=22C55E)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?logo=windows&logoColor=white)](https://www.microsoft.com/windows)

![Forma Main UI](docs/screenshots/main-ui.png)

![Context Menu](docs/screenshots/context-menu.png)

---

## Key Features

- **Built-in ImageMagick Engine:** Fast, atomic conversion for PNG, JPG, WebP, AVIF, ICO, and PDF with EXIF auto-orientation, transparency flattening, and optional scale/rotate transforms.
- **1-Click FFmpeg Downloader:** Keeps the repository and release archives lightweight—download `ffmpeg.exe` on demand inside **Settings** with real-time progress and speed readout when you need audio/video conversion.
- **Native PDF Suite (No Ghostscript):** Export PDF pages to crisp 2× PNG/JPG via Windows' native `Windows.Data.Pdf` API with Smart Threshold output (1 page direct, 2–5 pages flat, >5 pages auto-wrapped in `<name>_pages`), convert images to PDF, or **Merge to PDF** directly from multi-select right-click with 350ms IPC batch debouncing.
- **Smart Context Menu Flattening (HKCU):** Registers per-user context menu entries under `HKCU`—**no Administrator privileges required** and **zero Shell Extension DLLs** that could crash `explorer.exe`. Single-category files appear flat in 1 hover; multi-category files (like `.mp4`) neatly group into `Video` and `Audio`.
- **Dual-Mode UI:** Clean WPF-UI **Full Mode** (Drag & Drop + Settings) when launched normally, and a sleek **Compact Queue Mode** with optional auto-close when triggered from the context menu.
- **Parallel Queue & GPU Acceleration:** Configurable simultaneous conversion limit plus optional H.264 hardware acceleration (**NVIDIA NVENC** / **Intel QSV**) with automatic **CPU (`libx264`) fallback**.
- **Opt-In QoL Tools:** Optional **Copy converted files to clipboard** and **Move original files to Recycle Bin** (both OFF by default for safety).

---

## Supported Formats

| Category | Engine | Supported Inputs | Built-in Outputs |
| :--- | :--- | :--- | :--- |
| **Image** | ImageMagick (Built-in) | `png`, `jpg`, `jpeg`, `webp`, `avif`, `bmp`, `tiff`, `gif`, `ico` | `PNG`, `JPG`, `WebP`, `AVIF`, `ICO`, `PDF`, `Merge to PDF` |
| **Audio** | FFmpeg (1-Click Download) | `mp3`, `opus`, `ogg`, `wav`, `flac`, `m4a`, `aac`, `wma`, `mp4`, `mkv`, `webm`, `mov` | `MP3`, `Opus`, `FLAC`, `WAV`, `M4A` |
| **Video** | FFmpeg (1-Click Download) | `mp4`, `mkv`, `webm`, `mov`, `avi`, `wmv` | `MP4 (H.264)`, `WebM (VP9)`, `GIF` |
| **PDF** | `Windows.Data.Pdf` (Native) | `pdf` | `PNG` (2×), `JPG` (2×) |

> All presets are stored in `%LOCALAPPDATA%\Forma\presets.json` and can be customized directly from **Settings → Open Presets File**.

---

## Download & Installation

Download the latest release from the [GitHub Releases](https://github.com/Zealotch/Forma/releases) page and pick the package that fits your setup:

| Package | Best For | Requirements |
| :--- | :--- | :--- |
| `Forma-v0.9.0-beta-win-x64-standalone.zip` | **Recommended for most users** — extract and run immediately | Windows 10 (19041+) / Windows 11 (x64) |
| `Forma-v0.9.0-beta-win-x64-net10.zip` | **Lightweight** download for machines with .NET 10 installed | [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) |

### Setup Steps
1. Extract the `.zip` archive to a permanent folder (for example `C:\Apps\Forma`).
2. *(Optional)* Verify integrity against `SHA256SUMS.txt` using PowerShell:
   ```powershell
   Get-FileHash .\Forma-v0.9.0-beta-win-x64-standalone.zip -Algorithm SHA256
   ```
3. Launch `Forma.exe`.
4. Open **Settings → Windows Context Menu** and click **Install Context Menu** (no admin prompt required).
5. *(Optional)* Open **Settings → Engine & Presets** and click **Download FFmpeg** to enable audio and video conversions.

### Windows SmartScreen Note
Because Forma is an independent open-source project without a paid Code Signing Certificate, Windows SmartScreen may show *"Windows protected your PC"* on the first launch. You can verify the downloaded archive against `SHA256SUMS.txt` and click **More info → Run anyway**, or build Forma directly from source below.

---

## Privacy & Network Usage

- **100% Local Processing:** All image, audio, video, and PDF conversions run strictly on your machine. Files are never uploaded anywhere.
- **Zero Telemetry:** Forma contains no analytics, crash reporters, or background update checks.
- **Explicit Network Access Only:** Forma only makes an outbound HTTPS request when you explicitly click **Download FFmpeg** in **Settings** (fetching the official FFmpeg build archive from GitHub Releases / gyan.dev).

---

## Build from Source

**Prerequisites:** [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows 10/11 (`win-x64`).

```powershell
# Build Release
dotnet build Forma.sln -c Release

# Publish, deploy locally to C:\Apps\Forma, and update Start Menu shortcut
.\deploy.ps1

# Package both standalone and lightweight release archives into dist\
.\package-release.ps1 -Version "0.9.0-beta"
```

---

## Roadmap

See [CHANGELOG.md](CHANGELOG.md) for release history.

- **`v1.0.0` — Office Dual-Backend Engine:** Local document conversion (DOCX, PPTX, XLSX) with clean backend detection.
- **`v1.0.0` — Visual Preset Editor UI:** Create, duplicate, and tune presets (quality, scale, rotation, custom FFmpeg flags) directly inside Settings.

---

## License

Released under the [MIT License](LICENSE).
