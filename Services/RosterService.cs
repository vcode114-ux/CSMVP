using System.IO;
using System.Text;
using CSMVP.Services;

namespace CSMVP.Services;

/// <summary>
/// 名单服务：从 txt 文件（每行一个名字）加载名字列表。
/// 跟踪文件修改时间，文件变化时自动重读。
/// </summary>
public class RosterService
{
    private readonly object _gate = new();
    private List<string> _names = new();
    private string _loadedPath = "";
    private DateTime _loadedWriteTime = DateTime.MinValue;
    private long _loadedLength = -1;

    /// <summary>当前名单（副本）。</summary>
    public IReadOnlyList<string> Names
    {
        get
        {
            lock (_gate)
            {
                return _names.ToList();
            }
        }
    }

    /// <summary>名字数量。</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _names.Count;
            }
        }
    }

    /// <summary>确保名单已按最新文件加载。path 为空时清空名单；force 为 true 时忽略文件指纹强制重读。</summary>
    public void EnsureLoaded(string path, bool force = false)
    {
        path = (path ?? "").Trim();
        lock (_gate)
        {
            if (string.IsNullOrEmpty(path))
            {
                _names = new List<string>();
                _loadedPath = "";
                _loadedWriteTime = DateTime.MinValue;
                _loadedLength = -1;
                return;
            }

            var needsReload = force || !string.Equals(_loadedPath, path, StringComparison.OrdinalIgnoreCase);
            if (!needsReload)
            {
                try
                {
                    var info = new FileInfo(path);
                    if (!info.Exists)
                    {
                        needsReload = true;
                    }
                    else if (info.LastWriteTimeUtc != _loadedWriteTime || info.Length != _loadedLength)
                    {
                        needsReload = true;
                    }
                }
                catch
                {
                    needsReload = true;
                }
            }

            if (!needsReload)
            {
                return;
            }

            _loadedPath = path;
            try
            {
                var info = new FileInfo(path);
                _loadedWriteTime = info.Exists ? info.LastWriteTimeUtc : DateTime.MinValue;
                _loadedLength = info.Exists ? info.Length : -1;
            }
            catch
            {
                _loadedWriteTime = DateTime.MinValue;
                _loadedLength = -1;
            }

            if (!File.Exists(path))
            {
                Log.Info($"名单文件不存在：{path}");
                _names = new List<string>();
                return;
            }

            try
            {
                var lines = File.ReadAllLines(path, Encoding.UTF8);
                var names = lines
                    .Select(l => l.Trim())
                    .Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                _names = names;
                Log.Info($"已加载名单：{path}，共 {names.Count} 个名字。");
            }
            catch (Exception ex)
            {
                Log.Error($"读取名单失败：{path}", ex);
                _names = new List<string>();
            }
        }
    }

    /// <summary>从名单随机取一个名字；名单为空返回 null。</summary>
    public string? PickRandom()
    {
        lock (_gate)
        {
            if (_names.Count == 0)
            {
                return null;
            }
            return _names[Random.Shared.Next(_names.Count)];
        }
    }

    /// <summary>名单中是否存在该名字（不区分大小写）。</summary>
    public bool Contains(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }
        lock (_gate)
        {
            return _names.Any(n => string.Equals(n, name.Trim(), StringComparison.OrdinalIgnoreCase));
        }
    }
}
