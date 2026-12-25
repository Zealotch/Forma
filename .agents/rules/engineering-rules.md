---
trigger: always_on
---

# Engineering Rules (Forma)

## 1. Clean Architecture
- Seluruh logika konversi, model domain, preset, dan manajemen antrean **WAJIB** berada di `src/Forma.Core` tanpa dependensi WPF/UI apa pun.
- `src/Forma.App` hanya bertanggung jawab atas UI (WPF / WPF-UI), ViewModel, IPC, dan integrasi OS.

## 2. Dependensi Ketat
- **DILARANG** menambah paket NuGet baru tanpa persetujuan eksplisit dari user.

## 3. Zero-Binary Policy
- **DILARANG** memasukkan binary eksternal (`ffmpeg.exe`, `ffprobe.exe`, DLL pihak ketiga, installer) ke dalam commit Git.

## 4. Alur Kerja Sebelum Implementasi
- **WAJIB** menampilkan rencana perubahan (daftar file + ringkasan arsitektur) kepada user sebelum menulis fitur baru.

## 5. Verifikasi Build & Git Guardrails
- Setiap tahap **WAJIB** lolos `dotnet build Forma.sln -c Release` dengan **0 Error** dan **0 Warning baru**.
- **DILARANG** menjalankan `git commit` atau `git push` tanpa izin eksplisit dari user.
