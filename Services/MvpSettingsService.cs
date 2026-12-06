using System.Text.Json;
using ClassIsland.Shared.Helpers;
using CSMVP.Models;

namespace CSMVP.Services;

/// <summary>
/// 负责设置的加载、保存与变更通知。配置文件存放在插件配置目录，不写进安装目录。
/// </summary>
public class MvpSettingsService
{
    private readonly string _configPath;
    private bool _suspended;

    public MvpSettingsService(string configFolder)
    {
        Directory.CreateDirectory(configFolder);
        _configPath = Path.Combine(configFolder, "settings.json");
        Settings = Load();
        Settings.PropertyChanged += (_, _) =>
        {
            if (!_suspended)
            {
                Save();
            }
        };
    }

    /// <summary>当前设置实例，设置页直接绑定它。</summary>
    public MvpSettings Settings { get; }

    /// <summary>批量修改时暂停自动保存，改完调用 <see cref="Save"/>。</summary>
    public IDisposable SuspendAutoSave()
    {
        _suspended = true;
        return new Suspender(this);
    }

    public void Save()
    {
        try
        {
            ConfigureFileHelper.SaveConfig(_configPath, Settings);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CSMVP] 保存设置失败：{ex.Message}");
        }
    }

    private MvpSettings Load()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var loaded = ConfigureFileHelper.LoadConfig<MvpSettings>(_configPath);
                if (loaded != null)
                {
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CSMVP] 读取设置失败，使用默认值：{ex.Message}");
        }

        return new MvpSettings();
    }

    private sealed class Suspender(MvpSettingsService owner) : IDisposable
    {
        public void Dispose()
        {
            owner._suspended = false;
            owner.Save();
        }
    }
}
