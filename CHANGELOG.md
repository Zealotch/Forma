# Changelog

All notable changes to **Forma** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.9.0-beta] - 2026-12-28

### Added
- **ImageMagick Conversion Engine (`Forma.Core`):** Built-in conversion for `PNG`, `JPG`, `WebP`, `AVIF`, `ICO`, and `PDF` with EXIF auto-orientation, transparency-to-white flattening, atomic temp-file writes, and optional `ScalePercent` / `RotateDegrees` transforms.
- **FFmpeg Engine & 1-Click Downloader:** Audio (`MP3`, `Opus`, `FLAC`, `WAV`, `M4A`) and Video (`MP4`, `WebM`, `GIF`) conversion with live progress parsing and an in-app 1-click FFmpeg downloader (GitHub Releases CDN with fallback, real-time speed readout, and cancellation).
- **Native PDF Suite (`Windows.Data.Pdf`):** Zero-Ghostscript PDF to `PNG`/`JPG` export at 2× scale with Smart Threshold output (1 page direct, 2–5 pages flat `<name>_1.<ext>`, >5 pages wrapped in `<name>_pages`), plus `Image → PDF` and `Merge to PDF` with 350ms IPC batch debouncing and natural filename sorting.
- **Smart Context Menu Flattening (HKCU):** Per-user Explorer context menu installer under `HKCU` (no admin privileges, no Shell Extension DLLs), automatic flat layout for single-category extensions, nested menus for multi-category extensions, configurable menu position (`Default`, `Bottom`, `Top`), and auto-merge of newly added built-in presets into `presets.json`.
- **Dual-Mode Modern WPF-UI:** Full Mode (Drag & Drop staging, category badges, size before/after deltas, Settings tab) and Compact Queue Mode with configurable auto-close after context menu conversions, powered by Mutex + NamedPipe single-instance IPC.
- **Performance & Opt-In QoL Controls:** Configurable simultaneous conversion concurrency slider, optional H.264 GPU acceleration (`NVIDIA NVENC` and `Intel QSV`) with automatic CPU (`libx264`) fallback, plus opt-in **Copy converted files to clipboard** and **Move original files to Recycle Bin** toggles.
- **Deployment & Release Tooling:** Local deploy script (`deploy.ps1`) with automatic Windows Start Menu shortcut creation, dual-variant release packaging script (`package-release.ps1` producing `standalone`, `net10`, and `SHA256SUMS.txt`), and GitHub Actions CI & automated Release workflows.
