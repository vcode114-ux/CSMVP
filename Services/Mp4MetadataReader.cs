using System.Buffers.Binary;
using System.Text;

namespace CSMVP.Services;

/// <summary>
/// 直接解析 MP4/M4A 容器，读取 iTunes 风格元数据（©nam / ©ART / covr 等）。
/// 之所以不用现成库：插件里不想再引入额外的重依赖，而 m4a 的 atom 结构足够简单。
/// </summary>
public static class Mp4MetadataReader
{
    public class Mp4Tags
    {
        public string? Title { get; set; }
        public string? Artist { get; set; }
        public string? Album { get; set; }
        public byte[]? Cover { get; set; }
    }

    private static readonly HashSet<string> ContainerAtoms = new()
    {
        "moov", "udta", "trak", "mdia", "minf", "stbl", "ilst", "edts", "mvex", "dinf"
    };

    private static readonly HashSet<string> MetaAtoms = new() { "meta" };

    private static readonly HashSet<string> TagAtoms = new()
    {
        "\u00A9nam", "\u00A9ART", "\u00A9alb", "\u00A9wrt", "\u00A9day", "aART", "covr", "desc"
    };

    /// <summary>读取指定文件的元数据；解析失败时返回 null（调用方回退到文件名）。</summary>
    public static Mp4Tags? TryRead(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var tags = new Mp4Tags();
            var found = false;
            Walk(fs, 0, fs.Length, tags, ref found, 0);
            return found ? tags : null;
        }
        catch
        {
            return null;
        }
    }

    private static void Walk(Stream stream, long start, long end, Mp4Tags tags, ref bool found, int depth)
    {
        if (depth > 8)
        {
            return;
        }

        var pos = start;
        var header = new byte[8];

        while (pos + 8 <= end)
        {
            stream.Position = pos;
            if (!ReadExactly(stream, header, 8))
            {
                return;
            }

            var size = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(0, 4));
            var type = Encoding.Latin1.GetString(header, 4, 4);
            var headerSize = 8L;

            if (size == 1)
            {
                var ext = new byte[8];
                if (!ReadExactly(stream, ext, 8))
                {
                    return;
                }

                size = (uint)BinaryPrimitives.ReadUInt64BigEndian(ext);
                headerSize = 16;
            }
            else if (size == 0)
            {
                size = (uint)(end - pos);
            }

            if (size < headerSize)
            {
                return;
            }

            var contentStart = pos + headerSize;
            var contentEnd = Math.Min(pos + size, end);

            if (ContainerAtoms.Contains(type))
            {
                Walk(stream, contentStart, contentEnd, tags, ref found, depth + 1);
            }
            else if (MetaAtoms.Contains(type))
            {
                // meta 是一个 full box，前 4 字节是 version + flags。
                Walk(stream, contentStart + 4, contentEnd, tags, ref found, depth + 1);
            }
            else if (TagAtoms.Contains(type))
            {
                ReadTag(stream, contentStart, contentEnd, type, tags, ref found);
            }

            pos += size;
        }
    }

    private static void ReadTag(Stream stream, long start, long end, string type, Mp4Tags tags, ref bool found)
    {
        var pos = start;
        var header = new byte[8];

        while (pos + 8 <= end)
        {
            stream.Position = pos;
            if (!ReadExactly(stream, header, 8))
            {
                return;
            }

            var size = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(0, 4));
            var name = Encoding.Latin1.GetString(header, 4, 4);
            if (size < 8)
            {
                return;
            }

            var contentEnd = Math.Min(pos + size, end);
            if (name == "data" && contentEnd - (pos + 8) >= 8)
            {
                // data 的前 8 字节：4 字节 type/flags（含数据类型），4 字节 locale。
                var head = new byte[8];
                if (!ReadExactly(stream, head, 8))
                {
                    return;
                }

                var dataType = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(0, 4)) & 0xFFFFFF;
                var payloadStart = pos + 16;
                var payloadLength = (int)(contentEnd - payloadStart);
                if (payloadLength <= 0)
                {
                    return;
                }

                var buffer = new byte[payloadLength];
                if (!ReadExactly(stream, buffer, payloadLength))
                {
                    return;
                }

                found = true;
                switch (type)
                {
                    case "\u00A9nam":
                        tags.Title = DecodeText(buffer);
                        break;
                    case "\u00A9ART":
                        tags.Artist = DecodeText(buffer);
                        break;
                    case "\u00A9alb":
                        tags.Album = DecodeText(buffer);
                        break;
                    case "covr":
                        // dataType 13 = JPEG，14 = PNG，其它按二进制处理。
                        _ = dataType;
                        tags.Cover = buffer;
                        break;
                }

                return;
            }

            pos += size;
        }
    }

    private static string? DecodeText(byte[] buffer)
    {
        var text = Encoding.UTF8.GetString(buffer).TrimEnd('\0').Trim();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static bool ReadExactly(Stream stream, byte[] buffer, int count)
    {
        var read = 0;
        while (read < count)
        {
            var n = stream.Read(buffer, read, count - read);
            if (n <= 0)
            {
                return false;
            }

            read += n;
        }

        return true;
    }
}
