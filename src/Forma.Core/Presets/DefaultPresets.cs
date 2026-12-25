using Forma.Core.Models;

namespace Forma.Core.Presets;

/// <summary>Kumpulan preset konversi bawaan Forma.</summary>
public static class DefaultPresets
{
    private static readonly string[] ImageInputs =
        ["png", "jpg", "jpeg", "webp", "avif", "bmp", "tiff", "gif", "ico"];

    private static readonly string[] AudioInputs =
        ["mp3", "opus", "ogg", "wav", "flac", "m4a", "aac", "wma", "mp4", "mkv", "webm", "mov"];

    private static readonly string[] VideoInputs =
        ["mp4", "mkv", "webm", "mov", "avi", "wmv"];

    private static readonly string[] PdfInputs =
        ["pdf"];

    public static IReadOnlyList<ConversionPreset> CreateDefault() =>
    [
        new()
        {
            Id = "image-to-png",
            Name = "To PNG",
            SubMenu = "Image",
            InputExtensions = [.. ImageInputs],
            OutputExtension = "png",
            Engine = EngineType.ImageMagick
        },
        new()
        {
            Id = "image-to-jpg",
            Name = "To JPG",
            SubMenu = "Image",
            InputExtensions = [.. ImageInputs],
            OutputExtension = "jpg",
            Engine = EngineType.ImageMagick,
            Quality = 90
        },
        new()
        {
            Id = "image-to-webp",
            Name = "To WebP",
            SubMenu = "Image",
            InputExtensions = [.. ImageInputs],
            OutputExtension = "webp",
            Engine = EngineType.ImageMagick,
            Quality = 85
        },
        new()
        {
            Id = "image-to-avif",
            Name = "To AVIF",
            SubMenu = "Image",
            InputExtensions = [.. ImageInputs],
            OutputExtension = "avif",
            Engine = EngineType.ImageMagick,
            Quality = 65
        },
        new()
        {
            Id = "image-to-ico",
            Name = "To ICO",
            SubMenu = "Image",
            InputExtensions = [.. ImageInputs],
            OutputExtension = "ico",
            Engine = EngineType.ImageMagick
        },
        new()
        {
            Id = "img-pdf",
            Name = "To PDF",
            SubMenu = "Image",
            InputExtensions = [.. ImageInputs],
            OutputExtension = "pdf",
            Engine = EngineType.ImageMagick
        },
        new()
        {
            Id = "img-merge-pdf",
            Name = "Merge to PDF",
            SubMenu = "Image",
            InputExtensions = [.. ImageInputs],
            OutputExtension = "pdf",
            Engine = EngineType.ImageMagick,
            MergeInputs = true
        },
        new()
        {
            Id = "pdf-png",
            Name = "To PNG",
            SubMenu = "PDF",
            InputExtensions = [.. PdfInputs],
            OutputExtension = "png",
            Engine = EngineType.WindowsPdf
        },
        new()
        {
            Id = "pdf-jpg",
            Name = "To JPG",
            SubMenu = "PDF",
            InputExtensions = [.. PdfInputs],
            OutputExtension = "jpg",
            Engine = EngineType.WindowsPdf,
            Quality = 90
        },
        new()
        {
            Id = "audio-to-mp3",
            Name = "To MP3",
            SubMenu = "Audio",
            InputExtensions = [.. AudioInputs],
            OutputExtension = "mp3",
            Engine = EngineType.Ffmpeg,
            ExtraArgs = "-vn -c:a libmp3lame -q:a 2"
        },
        new()
        {
            Id = "audio-to-opus",
            Name = "To Opus",
            SubMenu = "Audio",
            InputExtensions = [.. AudioInputs],
            OutputExtension = "opus",
            Engine = EngineType.Ffmpeg,
            ExtraArgs = "-vn -c:a libopus -b:a 128k"
        },
        new()
        {
            Id = "audio-to-flac",
            Name = "To FLAC",
            SubMenu = "Audio",
            InputExtensions = [.. AudioInputs],
            OutputExtension = "flac",
            Engine = EngineType.Ffmpeg,
            ExtraArgs = "-vn -c:a flac"
        },
        new()
        {
            Id = "audio-to-wav",
            Name = "To WAV",
            SubMenu = "Audio",
            InputExtensions = [.. AudioInputs],
            OutputExtension = "wav",
            Engine = EngineType.Ffmpeg,
            ExtraArgs = "-vn -c:a pcm_s16le"
        },
        new()
        {
            Id = "audio-to-m4a",
            Name = "To M4A",
            SubMenu = "Audio",
            InputExtensions = [.. AudioInputs],
            OutputExtension = "m4a",
            Engine = EngineType.Ffmpeg,
            ExtraArgs = "-vn -c:a aac -b:a 192k"
        },
        new()
        {
            Id = "video-to-mp4",
            Name = "To MP4",
            SubMenu = "Video",
            InputExtensions = [.. VideoInputs],
            OutputExtension = "mp4",
            Engine = EngineType.Ffmpeg,
            ExtraArgs = "-c:v libx264 -crf 23 -preset medium -c:a aac -b:a 192k -movflags +faststart"
        },
        new()
        {
            Id = "video-to-webm",
            Name = "To WebM",
            SubMenu = "Video",
            InputExtensions = [.. VideoInputs],
            OutputExtension = "webm",
            Engine = EngineType.Ffmpeg,
            ExtraArgs = "-c:v libvpx-vp9 -crf 30 -b:v 0 -c:a libopus -b:a 128k"
        },
        new()
        {
            Id = "video-to-gif",
            Name = "To GIF",
            SubMenu = "Video",
            InputExtensions = [.. VideoInputs],
            OutputExtension = "gif",
            Engine = EngineType.Ffmpeg,
            ExtraArgs = "-vf \"fps=15,scale=min(720\\,iw):-1:flags=lanczos,split[s0][s1];[s0]palettegen[p];[s1][p]paletteuse\""
        }
    ];
}
