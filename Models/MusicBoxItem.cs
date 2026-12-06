namespace CSMVP.Models;

/// <summary>
/// 一个音乐盒条目。文件名形如 <c>曲名-作者-编号.m4a</c>。
/// </summary>
public class MusicBoxItem
{
    /// <summary>文件完整路径。</summary>
    public string FilePath { get; set; } = "";

    /// <summary>曲名（优先取文件元数据）。</summary>
    public string Title { get; set; } = "";

    /// <summary>作者（优先取文件元数据）。</summary>
    public string Musician { get; set; } = "";

    /// <summary>编号（双 MVP 时同曲目会有 1、2 两个文件）。</summary>
    public int Number { get; set; }

    /// <summary>封面图原始字节（来自 m4a 的 covr 元数据）。</summary>
    public byte[]? Cover { get; set; }

    /// <summary>用于分组的键：同曲目的不同编号视为同一首。</summary>
    public string GroupKey => $"{Title}\u0001{Musician}";

    /// <summary>下拉框里显示的文本。双 MVP 的两份文件同名，靠编号区分。</summary>
    public string DisplayName => Number > 0
        ? $"{Title} - {Musician}  (#{Number})"
        : $"{Title} - {Musician}";

    public override string ToString() => DisplayName;
}
