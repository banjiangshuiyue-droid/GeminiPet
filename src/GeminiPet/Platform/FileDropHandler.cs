using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Media.Imaging;
using GeminiPet.UI;

namespace GeminiPet.Platform
{
    public enum DroppedFileKind
    {
        Unsupported,
        Image,
        Text
    }

    public sealed class DroppedFilePayload
    {
        public DroppedFileKind Kind { get; init; }
        public string FileName { get; init; } = "";
        public string FilePath { get; init; } = "";
        public long FileSizeBytes { get; init; }
        public string? TextContent { get; init; }
        public bool TextTruncated { get; init; }
        public byte[]? JpegBytes { get; init; }
        public BitmapSource? PreviewBitmap { get; init; }
        public string? ErrorMessage { get; init; }
    }

    /// <summary>
    /// Classifies and safely loads files dragged onto the desktop pet (images for vision, code/logs/docs for text AI).
    /// </summary>
    public static class FileDropHandler
    {
        private static readonly HashSet<string> ImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif"
        };

        private static readonly HashSet<string> TextExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".md", ".markdown", ".json", ".xml", ".yaml", ".yml", ".toml", ".ini", ".cfg",
            ".csv", ".log", ".cs", ".py", ".js", ".ts", ".tsx", ".jsx", ".java", ".go", ".rs",
            ".c", ".cpp", ".h", ".hpp", ".html", ".htm", ".css", ".scss", ".sql", ".ps1", ".sh", ".bat"
        };

        public const int MaxTextChars = 8000;

        public static DroppedFileKind ClassifyExtension(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return DroppedFileKind.Unsupported;
            string ext = Path.GetExtension(path);
            if (ImageExtensions.Contains(ext)) return DroppedFileKind.Image;
            if (TextExtensions.Contains(ext)) return DroppedFileKind.Text;
            return DroppedFileKind.Unsupported;
        }

        public static DroppedFilePayload LoadFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return new DroppedFilePayload { Kind = DroppedFileKind.Unsupported, ErrorMessage = "文件不存在或无法访问哦～" };
            }

            var info = new FileInfo(filePath);
            DroppedFileKind kind = ClassifyExtension(filePath);
            if (kind == DroppedFileKind.Unsupported)
            {
                return new DroppedFilePayload
                {
                    Kind = DroppedFileKind.Unsupported,
                    FileName = info.Name,
                    FilePath = filePath,
                    ErrorMessage = $"暂不支持直接投喂 {info.Extension} 文件，可以拖图片或代码/文本/日志给我哦～"
                };
            }

            try
            {
                if (kind == DroppedFileKind.Image)
                {
                    if (info.Length > 20 * 1024 * 1024)
                    {
                        return new DroppedFilePayload { Kind = DroppedFileKind.Unsupported, ErrorMessage = "这张图片超过 20 MB 啦，压缩一下再给我看吧～" };
                    }

                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(filePath, UriKind.Absolute);
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    bmp.Freeze();

                    byte[] jpeg = AiInputDrawer.EncodeBitmapSourceToJpeg(bmp, maxEdge: 1280);
                    return new DroppedFilePayload
                    {
                        Kind = DroppedFileKind.Image,
                        FileName = info.Name,
                        FilePath = filePath,
                        FileSizeBytes = info.Length,
                        JpegBytes = jpeg,
                        PreviewBitmap = bmp
                    };
                }
                else
                {
                    // Read up to MaxTextChars characters safely even for large log files
                    using var sr = new StreamReader(filePath, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                    char[] buf = new char[MaxTextChars + 1];
                    int read = sr.ReadBlock(buf, 0, buf.Length);
                    bool truncated = read > MaxTextChars;
                    string text = new string(buf, 0, Math.Min(read, MaxTextChars));

                    return new DroppedFilePayload
                    {
                        Kind = DroppedFileKind.Text,
                        FileName = info.Name,
                        FilePath = filePath,
                        FileSizeBytes = info.Length,
                        TextContent = text,
                        TextTruncated = truncated
                    };
                }
            }
            catch (Exception ex)
            {
                return new DroppedFilePayload
                {
                    Kind = DroppedFileKind.Unsupported,
                    FileName = info.Name,
                    ErrorMessage = "读取文件失败：" + ex.Message
                };
            }
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
            return $"{bytes / (1024.0 * 1024.0):F1} MB";
        }
    }
}
