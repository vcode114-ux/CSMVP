using Avalonia.Media.Imaging;
using ClassIsland.Core.Abstractions.Services;
using CSMVP.Models;
using CSMVP.Views;

namespace CSMVP.Services;

/// <summary>
/// MVP 特效总调度：决定什么时候弹、弹谁、放什么歌。
/// </summary>
public class MvpService
{
    private readonly MvpSettingsService _settingsService;
    private readonly MusicBoxLibrary _library;
    private readonly AvatarLibrary _avatars;
    private readonly MusicBoxPlayer _player;
    private readonly ILessonsService _lessonsService;
    private readonly RosterService _roster;
    private readonly WebAssignService _webAssign;

    private readonly object _gate = new();
    private MvpBannerWindow? _currentWindow;

    /// <summary>启动宽限期：ClassIsland 刚起来时 ILessonsService 会补发一次状态事件，这段时间内忽略，避免开程序就弹横幅。</summary>
    private static readonly TimeSpan StartupGracePeriod = TimeSpan.FromSeconds(15);

    private DateTime _subscribedAt = DateTime.MinValue;

    public MvpService(
        MvpSettingsService settingsService,
        MusicBoxLibrary library,
        AvatarLibrary avatars,
        MusicBoxPlayer player,
        ILessonsService lessonsService,
        RosterService roster,
        WebAssignService webAssign)
    {
        _settingsService = settingsService;
        _library = library;
        _avatars = avatars;
        _player = player;
        _lessonsService = lessonsService;
        _roster = roster;
        _webAssign = webAssign;
    }

    private MvpSettings Settings => _settingsService.Settings;

    /// <summary>启动时订阅课表事件。</summary>
    public void Start()
    {
        _subscribedAt = DateTime.Now;
        _lessonsService.OnClass += OnClass;
        _lessonsService.OnBreakingTime += OnBreakingTime;
        _lessonsService.OnAfterSchool += OnAfterSchool;
        Log.Info($"已订阅课表事件，{StartupGracePeriod.TotalSeconds:0} 秒内忽略启动补发的事件。");
    }

    /// <summary>卸载时退订，避免事件挂住插件。</summary>
    public void Stop()
    {
        try
        {
            _lessonsService.OnClass -= OnClass;
            _lessonsService.OnBreakingTime -= OnBreakingTime;
            _lessonsService.OnAfterSchool -= OnAfterSchool;
        }
        catch
        {
            // 应用退出阶段服务可能已不可用。
        }

        Dismiss();
    }

    private void OnClass(object? sender, EventArgs e) => DispatchIfEnabled(Settings.TriggerOnClass, "上课");

    private void OnBreakingTime(object? sender, EventArgs e) =>
        DispatchIfEnabled(Settings.TriggerOnBreakingTime, "下课");

    private void OnAfterSchool(object? sender, EventArgs e) =>
        DispatchIfEnabled(Settings.TriggerOnAfterSchool, "放学");

    private void DispatchIfEnabled(bool enabled, string reason)
    {
        if (!enabled)
        {
            return;
        }

        var elapsed = DateTime.Now - _subscribedAt;
        if (elapsed < StartupGracePeriod)
        {
            Log.Info($"启动宽限期内忽略课表事件：{reason}（已过 {elapsed.TotalSeconds:0.0} 秒）");
            return;
        }

        Log.Info($"课表事件触发：{reason}");
        Trigger(reason);
    }

    /// <summary>触发一次 MVP 特效（设置页的预览按钮也走这里）。</summary>
    /// <param name="reason">课表事件原因（上课/下课/放学）；null 表示手动触发。</param>
    public void Trigger(string? reason = null)
    {
        var settings = Settings;
        Log.Info($"开始触发（{reason ?? "手动"}）：音乐目录={settings.MusicFolder}，随机音乐盒={settings.RandomMusicBox}，随机头像={settings.RandomAvatar}");

        _library.EnsureScanned(settings.MusicFolder);
        _roster.EnsureLoaded(settings.RosterPath);

        var displayName = ResolveDisplayName(settings, reason);
        if (displayName != null)
        {
            Log.Info($"显示名字：{displayName}");
        }

        var music = ResolveMusic(settings, displayName);
        var avatarPath = settings.RandomAvatar
            ? _avatars.PickRandom(settings.AvatarFolder)
            : settings.AvatarPath;

        Log.Info($"选定音乐盒：{(music == null ? "<无>" : $"{music.Title} - {music.Musician} [{music.FilePath}]")}");
        Log.Info($"选定头像：{(string.IsNullOrEmpty(avatarPath) ? "<无>" : avatarPath)}");

        var avatar = AvatarLibrary.TryLoad(avatarPath);
        var cover = AvatarLibrary.TryLoad(music?.Cover);
        Log.Info($"头像加载={(avatar != null)}，封面加载={(cover != null)}");

        var title = music?.Title ?? "Music";
        var musician = music?.Musician ?? "Musician";

        if (settings.PlayMusic && music != null)
        {
            _player.Play(music.FilePath, settings.Volume);
        }

        ShowBanner(settings, avatar, cover, title, musician, displayName, reason);
    }

    /// <summary>
    /// 解析横幅上显示的名字：
    /// 下课 + 开启 web 指定 → web 指派（没有则备选名字）；
    /// 否则按 NameMode：fixed → PlayerId；random → 名单随机；specified → 指定名字。
    /// 名单模式下名单为空时回退 PlayerId。
    /// </summary>
    private string? ResolveDisplayName(MvpSettings settings, string? reason)
    {
        if (reason == "下课" && settings.WebAssignEnabled)
        {
            var webName = _webAssign.ResolveBreakingName();
            if (!string.IsNullOrWhiteSpace(webName))
            {
                return webName;
            }
        }

        return settings.NameMode switch
        {
            "random" => _roster.PickRandom() ?? settings.PlayerId,
            "specified" => string.IsNullOrWhiteSpace(settings.SpecifiedName)
                ? settings.PlayerId
                : settings.SpecifiedName,
            _ => settings.PlayerId
        };
    }

    private void ShowBanner(MvpSettings settings, Bitmap? avatar, Bitmap? cover, string title, string musician,
        string? displayName, string? reason)
    {
        void Create()
        {
            try
            {
                var old = _currentWindow;
                _currentWindow = null;
                old?.FinishNow();

                var window = new MvpBannerWindow(settings.DurationSeconds, settings.BannerScale, settings.BannerHorizontalPercent, settings.BannerVerticalPercent, settings.GridSpeed);
                window.SetContent(displayName ?? settings.PlayerId, title, musician, avatar, cover, settings.TeamColor);
                window.Finished += (_, _) =>
                {
                    if (ReferenceEquals(_currentWindow, window))
                    {
                        _currentWindow = null;
                    }

                    // 下课显示完成后清除 web 指派名额（备选名字保留）。
                    if (reason == "下课" && settings.WebAssignEnabled)
                    {
                        _webAssign.ClearAssigned();
                    }
                };

                _currentWindow = window;
                Log.Info($"横幅窗口已创建，准备显示（副屏={settings.ShowOnSecondaryScreen}，缩放={settings.BannerScale}x，水平={settings.BannerHorizontalPercent}%，垂直={settings.BannerVerticalPercent}%）");

                var screen = window.Screens.Primary ?? window.Screens.All.FirstOrDefault();
                if (screen != null)
                {
                    window.ShowOnScreen(screen, settings.ShowOnSecondaryScreen);
                }
                else
                {
                    window.Show();
                }

                Log.Info($"横幅窗口已显示，位置={window.Position}，尺寸={window.Width}x{window.Height}");
            }
            catch (Exception ex)
            {
                Log.Error("显示 MVP 窗口失败", ex);
            }
        }

        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(Create);
        }
        else
        {
            Create();
        }
    }

    private MusicBoxItem? ResolveMusic(MvpSettings settings, string? displayName)
    {
        // 名字绑定了音乐盒时优先使用绑定。
        if (!string.IsNullOrWhiteSpace(displayName) &&
            settings.NameMusicBindings.TryGetValue(displayName, out var boundPath) &&
            !string.IsNullOrWhiteSpace(boundPath))
        {
            var bound = _library.GetByPath(boundPath);
            if (bound != null)
            {
                Log.Info($"名字绑定音乐盒：{displayName} → {bound.Title} - {bound.Musician}");
                return bound;
            }
        }

        if (settings.RandomMusicBox)
        {
            return _library.PickRandom();
        }

        return _library.GetByPath(settings.MusicBoxPath);
    }

    /// <summary>关闭当前横幅并停止播放。</summary>
    public void Dismiss()
    {
        MvpBannerWindow? window;
        lock (_gate)
        {
            window = _currentWindow;
            _currentWindow = null;
        }

        if (window != null)
        {
            try
            {
                if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => window.FinishNow());
                }
                else
                {
                    window.FinishNow();
                }
            }
            catch
            {
                // 忽略关闭异常。
            }
        }

        _player.Stop();
    }
}
