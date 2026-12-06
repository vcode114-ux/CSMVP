using Avalonia.Media.Imaging;

namespace CSMVP.Services;

/// <summary>
/// 头像库：从文件夹随机抽取，或使用指定的图片。
/// </summary>
public class AvatarLibrary
{
    private static readonly string[] SupportedExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif" };

    private readonly Random _random = new();

    /// <summary>从文件夹里随机挑一张图片；没有可用图片返回 null。</summary>
    public string? PickRandom(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return null;
        }

        try
        {
            var files = Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
                .Where(f => SupportedExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                .ToList();

            return files.Count == 0 ? null : files[_random.Next(files.Count)];
        }
        catch
        {
            return null;
        }
    }

    /// <summary>加载图片；失败返回 null。</summary>
    public static Bitmap? TryLoad(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return new Bitmap(fs);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>从原始字节加载图片；失败返回 null。</summary>
    public static Bitmap? TryLoad(byte[]? data)
    {
        if (data == null || data.Length == 0)
        {
            return null;
        }

        try
        {
            using var ms = new MemoryStream(data);
            return new Bitmap(ms);
        }
        catch
        {
            return null;
        }
    }
}
