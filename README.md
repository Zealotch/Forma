<div align="center">

<img src="docs/assets/forma-icon.png" alt="Forma" width="84" />

<h1>Forma</h1>

<p><strong>Lightweight, modern Windows file converter for images, audio, video, and PDF — with native Explorer right-click integration.</strong></p>

<p>
  <a href="https://github.com/Zealotch/Forma/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/Zealotch/Forma/ci.yml?branch=main&style=flat-square&label=CI" alt="CI" /></a>
  <a href="https://github.com/Zealotch/Forma/releases"><img src="https://img.shields.io/github/v/release/Zealotch/Forma?include_prereleases&style=flat-square&label=Release&color=0EA5E9" alt="Release" /></a>
  <a href="https://github.com/Zealotch/Forma/releases"><img src="https://img.shields.io/github/downloads/Zealotch/Forma/total?style=flat-square&label=Downloads&color=3B82F6" alt="Downloads" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/Zealotch/Forma?style=flat-square&color=22C55E" alt="License: MIT" /></a>
  <a href="https://dotnet.microsoft.com/download/dotnet/10.0"><img src="https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square&logo=dotnet&logoColor=white" alt=".NET 10" /></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?style=flat-square&logo=windows&logoColor=white" alt="Windows 10 | 11" />
</p>

<p>
  <a href="#features">Features</a> &middot;
  <a href="#supported-formats">Supported Formats</a> &middot;
  <a href="#download--installation">Download</a> &middot;
  <a href="#build-from-source">Build from Source</a> &middot;
  <a href="CHANGELOG.md">Changelog</a>
</p>

</div>

---

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/screenshots/main-ui.png" alt="Forma Main UI" width="100%" /><br />
      <strong>Modern Fluent Workspace</strong>
    </td>
    <td align="center" width="50%">
      <img src="docs/screenshots/context-menu.png" alt="Forma Context Menu" width="100%" /><br />
      <strong>Smart Explorer Context Menu</strong>
    </td>
  </tr>
</table>

---

## Features

| Feature | Highlight |
| :--- | :--- |
| **Built-in ImageMagick Engine** | Atomic conversion for PNG, JPG, WebP, AVIF, ICO, and PDF with EXIF auto-orientation, transparency flattening, and optional scale/rotate transforms. |
| **1-Click FFmpeg Downloader** | Zero binary bloat in the repo — download `ffmpeg.exe` on demand inside **Settings** with live progress and speed readout for audio & video. |
| **Native PDF Suite** | Export PDF pages to crisp 2× PNG/JPG via `Windows.Data.Pdf` (no Ghostscript, smart folder wrapping for >5 pages), `Image → PDF`, and multi-select **Merge to PDF** with 350ms IPC debounce. |
| **Smart Context Menu (HKCU)** | Per-user Registry integration with **no Admin rights** and **zero Shell Extension DLLs** (`explorer.exe` crash-proof). Single-category files appear flat in 1 hover; multi-category files auto-group. |
| **Dual-Mode Fluent UI** | **Full Mode** (Drag & Drop + Settings) when launched normally, and a sleek **Compact Queue Mode** with auto-close when launched from right-click. |
| **Parallel Queue & GPU Fallback** | Configurable simultaneous worker limit plus optional H.264 GPU encoding (**NVIDIA NVENC** / **Intel QSV**) with automatic **CPU (`libx264`) fallback**. |
| **Opt-In Safety Controls** | Optional **Copy converted files to clipboard** and **Move original files to Recycle Bin** — both OFF by default. |

---

## Supported Formats

| Category | Input Extensions | Output Presets | Engine |
| :--- | :--- | :--- | :--- |
| **Image** | `png`, `jpg`, `jpeg`, `webp`, `avif`, `bmp`, `tiff`, `gif`, `ico` | `PNG`, `JPG`, `WebP`, `AVIF`, `ICO`, `PDF`, `Merge to PDF` | ImageMagick *(Built-in)* |
| **Audio** | `mp3`, `opus`, `ogg`, `wav`, `flac`, `m4a`, `aac`, `wma`, `mp4`, `mkv`, `webm`, `mov` | `MP3`, `Opus`, `FLAC`, `WAV`, `M4A` | FFmpeg *(1-Click Download)* |
| **Video** | `mp4`, `mkv`, `webm`, `mov`, `avi`, `wmv` | `MP4 (H.264)`, `WebM (VP9)`, `GIF` | FFmpeg *(1-Click Download)* |
| **PDF** | `pdf` | `PNG` (2×), `JPG` (2×) | `Windows.Data.Pdf` *(Native)* |

> Presets are stored locally in `%LOCALAPPDATA%\Forma\presets.json` and can be opened directly from **Settings → Open Presets File**.

---

## Download & Installation

Grab the latest archive from [GitHub Releases](https://github.com/Zealotch/Forma/releases):

| Variant | Archive | Best For | Requirements |
| :--- | :--- | :--- | :--- |
| **Standalone** ⭐ *Recommended* | `Forma-v0.9.0-beta-win-x64-standalone.zip` | Extract and run immediately — zero runtime setup | Windows 10 (19041+) / 11 (`x64`) |
| **Lightweight (.NET 10)** | `Forma-v0.9.0-beta-win-x64-net10.zip` | Smaller download (~20 MB) if .NET 10 is already installed | [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) |

1. Extract the `.zip` archive to a permanent folder (e.g. `C:\Apps\Forma`) and run `Forma.exe`.
2. Open **Settings → Windows Context Menu** and click **Install Context Menu** *(no UAC prompt required)*.
3. *(Optional)* Open **Settings → Engine & Presets** and click **Download FFmpeg** to enable audio & video conversion.

---

<details>
<summary><strong>Windows SmartScreen &amp; SHA256 Verification</strong></summary>

<br />

Because Forma is an independent open-source project without a paid Code Signing Certificate, Windows SmartScreen may show *"Windows protected your PC"* on the first launch. You can verify the downloaded archive against `SHA256SUMS.txt` and click **More info → Run anyway**:

```powershell
Get-FileHash .\Forma-v0.9.0-beta-win-x64-standalone.zip -Algorithm SHA256
```

</details>

<details>
<summary><strong>Privacy &amp; Network Usage</strong></summary>

<br />

- **100% Local Processing:** All image, audio, video, and PDF conversions run exclusively on your device. No files ever leave your machine.
- **Zero Telemetry:** No analytics, crash reporting, or background update checks.
- **Explicit Network Access Only:** Forma only connects to the internet when you click **Download FFmpeg** in **Settings** (downloading official FFmpeg binaries from GitHub Releases / gyan.dev).

</details>

<a id="build-from-source"></a>
<details>
<summary><strong>Build from Source &amp; Local Deployment</strong></summary>

<br />

**Prerequisites:** [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows 10/11 (`win-x64`).

```powershell
# Build Release
dotnet build Forma.sln -c Release

# Publish, deploy locally to C:\Apps\Forma, and update Start Menu shortcut
.\deploy.ps1

# Generate both standalone and lightweight release archives into dist\
.\package-release.ps1 -Version "0.9.0-beta"

# Regenerate framed 1280x800 README showcase screenshots from docs/screenshots/raw/
powershell -ExecutionPolicy Bypass -File .\scripts\generate-showcase.ps1
```

</details>

---

## Roadmap

See [CHANGELOG.md](CHANGELOG.md) for full release history.

- **`v1.0.0` — Office Dual-Backend Engine:** Local DOCX / PPTX / XLSX conversion with clean backend detection.
- **`v1.0.0` — Visual Preset Editor UI:** Create, duplicate, and tune presets (quality, scale, rotation, custom FFmpeg flags) directly in Settings.

---

## License

Released under the [MIT License](LICENSE).
