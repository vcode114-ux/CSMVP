using System.Text.RegularExpressions;
using CSMVP.Models;

namespace CSMVP.Services;

/// <summary>
/// 音乐盒库：扫描文件夹、解析元数据、按曲目分组并随机抽取。
/// </summary>
public class MusicBoxLibrary
{
    private static readonly string[] SupportedExtensions = { ".m4a", ".mp4", ".aac", ".wav", ".mp3", ".flac", ".ogg" };

    private readonly object _gate = new();
    private readonly Dictionary<string, List<MusicBoxItem>> _groups = new();
    private readonly Dictionary<string, MusicBoxItem> _byPath = new();
    private readonly List<MusicBoxItem> _all = new();
    private string _scannedFolder = "";
    private DateTime _scannedAt = DateTime.MinValue;

    /// <summary>当前库中所有曲目条目。</summary>
    public IReadOnlyList<MusicBoxItem> All
    {
        get
        {
            lock (_gate)
            {
                return _all.ToList();
            }
        }
    }

    /// <summary>曲目分组（同曲目不同编号归为一组）。</summary>
    public int GroupCount
    {
        get
        {
            lock (_gate)
            {
                return _groups.Count;
            }
        }
    }

    /// <summary>
    /// 扫描文件夹。已扫描过且文件未变化时直接复用缓存。
    /// </summary>
    public void EnsureScanned(string folder, bool force = false)
    {
        lock (_gate)
        {
            if (!force && string.Equals(_scannedFolder, folder, StringComparison.OrdinalIgnoreCase))
            {
                var stamp = GetFolderStamp(folder);
                if (stamp == _scannedAt)
                {
                    return;
                }
            }

            _scannedFolder = folder;
            _scannedAt = GetFolderStamp(folder);
            _groups.Clear();
            _byPath.Clear();
            _all.Clear();

            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            {
                return;
            }

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
                    .Where(f => SupportedExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                    .OrderBy(f => f, StringComparer.CurrentCulture);
            }
            catch
            {
                return;
            }

            foreach (var file in files)
            {
                var item = BuildItem(file);
                _all.Add(item);
                _byPath[item.FilePath] = item;

                var key = item.GroupKey;
                if (!_groups.TryGetValue(key, out var list))
                {
                    list = new List<MusicBoxItem>();
                    _groups[key] = list;
                }

                list.Add(item);
            }
        }
    }

    /// <summary>随机抽取一首（先抽曲目，再在双 MVP 变体里抽一个编号）。</summary>
    public MusicBoxItem? PickRandom()
    {
        lock (_gate)
        {
            if (_groups.Count == 0)
            {
                return null;
            }

            var groups = _groups.Values.ToList();
            var group = groups[Random.Shared.Next(groups.Count)];
            return group[Random.Shared.Next(group.Count)];
        }
    }

    /// <summary>按文件路径取条目；库中没有就现场解析。</summary>
    public MusicBoxItem? GetByPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        lock (_gate)
        {
            if (_byPath.TryGetValue(path, out var cached))
            {
                return cached;
            }
        }

        return File.Exists(path) ? BuildItem(path) : null;
    }

    /// <summary>按曲名/作者查找同曲目的所有变体。</summary>
    public IReadOnlyList<MusicBoxItem> GetVariants(MusicBoxItem item)
    {
        lock (_gate)
        {
            return _groups.TryGetValue(item.GroupKey, out var list) ? list.ToList() : new List<MusicBoxItem> { item };
        }
    }

    private static MusicBoxItem BuildItem(string file)
    {
        var fallbackTitle = "";
        var fallbackMusician = "";
        var number = 0;

        // 文件名约定：曲名-作者-编号.m4a
        var name = Path.GetFileNameWithoutExtension(file);
        var parts = name.Split('-');
        if (parts.Length >= 3)
        {
            var last = parts[^1].Trim();
            if (int.TryParse(last, out var n))
            {
                number = n;
                fallbackMusician = parts[^2].Trim();
                fallbackTitle = string.Join("-", parts[..^2]).Trim();
            }
            else
            {
                fallbackMusician = parts[^1].Trim();
                fallbackTitle = string.Join("-", parts[..^1]).Trim();
            }
        }
        else if (parts.Length == 2)
        {
            fallbackTitle = parts[0].Trim();
            fallbackMusician = parts[1].Trim();
        }
        else
        {
            fallbackTitle = name;
        }

        var tags = Mp4MetadataReader.TryRead(file);
        var title = string.IsNullOrWhiteSpace(tags?.Title) ? fallbackTitle : tags!.Title!;
        var musician = string.IsNullOrWhiteSpace(tags?.Artist) ? fallbackMusician : tags!.Artist!;

        return new MusicBoxItem
        {
            FilePath = file,
            Title = string.IsNullOrWhiteSpace(title) ? name : title,
            Musician = string.IsNullOrWhiteSpace(musician) ? "未知作者" : musician,
            Number = number,
            Cover = tags?.Cover
        };
    }

    private static DateTime GetFolderStamp(string folder)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                return DateTime.MinValue;
            }

            var stamp = Directory.GetLastWriteTimeUtc(folder);
            foreach (var f in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
            {
                var t = File.GetLastWriteTimeUtc(f);
                if (t > stamp)
                {
                    stamp = t;
                }
            }

            return stamp;
        }
        catch
        {
            return DateTime.MinValue;
        }
    }
}
