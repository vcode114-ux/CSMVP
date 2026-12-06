using System.Text;

namespace CSMVP.Services;

/// <summary>
/// 极简文件日志。插件没有控制台输出，出问题时靠它定位。
/// 日志写在插件配置目录下的 csvmv.log，不会污染安装目录。
/// </summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string? _path;

    public static void Init(string configFolder)
    {
        try
        {
            Directory.CreateDirectory(configFolder);
            _path = Path.Combine(configFolder, "csvmv.log");
        }
        catch
        {
            _path = null;
        }
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex == null ? message : $"{message} :: {ex}");

    private static void Write(string level, string message)
    {
        if (_path == null)
        {
            return;
        }

        try
        {
            lock (Gate)
            {
                File.AppendAllText(_path,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}|{level}|{message}{Environment.NewLine}",
                    Encoding.UTF8);
            }
        }
        catch
        {
            // 日志失败不影响主流程。
        }
    }
}
