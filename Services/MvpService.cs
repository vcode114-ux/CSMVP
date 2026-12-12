using System.Reflection;
using Avalonia.Media.Imaging;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared.Enums;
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

    /// <summary>启动宽限期：ClassIsland 刚起来时课表状态还在加载/补发事件，这段时间内忽略触发，避免开程序就弹横幅。</summary>
    private static readonly TimeSpan StartupGracePeriod = TimeSpan.FromSeconds(15);

    /// <summary>同一原因的重复事件去重窗口（宿主事件与轮询可能同时命中同一次状态迁移）。</summary>
    private static readonly TimeSpan SameReasonDedupe = TimeSpan.FromSeconds(30);

    private DateTime _subscribedAt = DateTime.MinValue;

    // —— 状态轮询 + 放学判定 ——
    private readonly object _stateGate = new();
    private System.Timers.Timer? _pollTimer;
    private PropertyInfo? _propCurrentState;
    private PropertyInfo? _propNextClassItem;
    private PropertyInfo? _propEndTime;
    private TimeState? _lastState;
    private bool _stateReadable;
    private bool _sawSchoolToday;
    private bool _afterSchoolFiredToday;
    private bool _seededByStartup;
    private DateTime _day = DateTime.MinValue;
    private string? _lastFiredReason;
    private DateTime _lastFiredAt = DateTime.MinValue;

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

    /// <summary>启动时订阅课表事件，并启动 1 秒状态轮询兜底。</summary>
    public void Start()
    {
        _subscribedAt = DateTime.Now;
        InitReflection();
        lock (_stateGate)
        {
            ResetDayIfNeeded(DateTime.Now);
            _lastState = ReadState();
            if (_lastState is TimeState.OnClass or TimeState.Breaking or TimeState.PrepareOnClass)
            {
                _sawSchoolToday = true;
            }

            // 启动时今天已经没有后续课程了，说明「放学」时刻已过（或正处于最后一次课间/托管时段），
            // 后面状态机走到 AfterSchool/None 时先不补发放学横幅；
            // 如果之后出现真实状态迁移（课表其实还在上），会自动解除这个抑制。
            if (NoMoreClassesToday())
            {
                _afterSchoolFiredToday = true;
                _seededByStartup = true;
                Log.Info("启动时今天已无后续课程，暂时抑制放学横幅（出现新课表活动时自动解除）。");
            }
        }

        _lessonsService.OnClass += OnClass;
        _lessonsService.OnBreakingTime += OnBreakingTime;
        _lessonsService.OnAfterSchool += OnAfterSchool;

        _pollTimer = new System.Timers.Timer(1000) { AutoReset = true };
        _pollTimer.Elapsed += (_, _) =>
        {
            try
            {
                Evaluate(null, "轮询");
            }
            catch (Exception ex)
            {
                Log.Error("课表状态轮询失败", ex);
            }
        };
        _pollTimer.Start();
        Log.Info($"已订阅课表事件并启动 1 秒状态轮询（状态可读={_stateReadable}），{StartupGracePeriod.TotalSeconds:0} 秒内忽略启动补发的事件。");
    }

    /// <summary>卸载时退订，避免事件挂住插件。</summary>
    public void Stop()
    {
        try
        {
            _pollTimer?.Stop();
            _pollTimer?.Dispose();
            _pollTimer = null;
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

    // —— 触发决策 ——
    // 放学判定修正：宿主只在「所有时间点都结束」（TimeState.AfterSchool）才发放学事件；
    // 如果放学后面还有休息/托管类时间点，或时间点之间有空档落到 None，放学事件会迟到甚至不发。
    // 这里改成：只要「今天已无后续课程」，进入休息/空档/放学状态都按放学处理（每天只放一次）。

    private void OnClass(object? sender, EventArgs e) => Evaluate("上课", "事件");
    private void OnBreakingTime(object? sender, EventArgs e) => Evaluate("下课", "事件");
    private void OnAfterSchool(object? sender, EventArgs e) => Evaluate("放学", "事件");

    private void Evaluate(string? hint, string source)
    {
        string? reason;
        lock (_stateGate)
        {
            var now = DateTime.Now;
            ResetDayIfNeeded(now);

            var state = ReadState();
            var transition = state != null && _lastState != null && state != _lastState;
            if (state != null)
            {
                if (_lastState == null || transition)
                {
                    Log.Info($"课表状态迁移：{(_lastState == null ? "<初始>" : _lastState.ToString())} → {state}（来源：{source}）");
                }
                _lastState = state;
            }

            // 记录「今天上过课/有过课间」，用于放学兜底判定。
            if (hint is "上课" or "下课" || state is TimeState.OnClass or TimeState.Breaking or TimeState.PrepareOnClass)
            {
                _sawSchoolToday = true;
                if (transition && _seededByStartup && _afterSchoolFiredToday)
                {
                    _afterSchoolFiredToday = false;
                    _seededByStartup = false;
                    Log.Info("检测到新的课表活动，解除启动时的放学抑制。");
                }
            }

            if (hint != null)
            {
                reason = hint;
                // 最后一次课间（后面已无课）：按放学处理。
                if (hint == "下课" && NoMoreClassesToday() && !_afterSchoolFiredToday && Settings.TriggerOnAfterSchool)
                {
                    Log.Info("下课时间点后今天已无后续课程，本次按放学处理。");
                    reason = "放学";
                }
            }
            else if (transition)
            {
                reason = state switch
                {
                    TimeState.OnClass => "上课",
                    TimeState.Breaking => NoMoreClassesToday() ? "放学" : "下课",
                    TimeState.AfterSchool => _sawSchoolToday ? "放学" : null,
                    TimeState.None => _sawSchoolToday && NoMoreClassesToday() ? "放学" : null,
                    _ => null
                };
            }
            else
            {
                reason = null;
            }

            if (reason == null)
            {
                return;
            }

            // 去重：短窗口内任意原因去重（宿主事件与轮询可能命中同一次迁移），同原因 30 秒去重。
            if (now - _lastFiredAt < TimeSpan.FromSeconds(5) ||
                (reason == _lastFiredReason && now - _lastFiredAt < SameReasonDedupe))
            {
                Log.Info($"忽略重复触发：{reason}（{source}，距上次触发 {(now - _lastFiredAt).TotalSeconds:0.0} 秒）");
                return;
            }

            if (reason == "放学")
            {
                if (_afterSchoolFiredToday)
                {
                    Log.Info($"忽略重复触发：放学（{source}，今天已触发过）");
                    return;
                }
                _afterSchoolFiredToday = true;
            }

            _lastFiredReason = reason;
            _lastFiredAt = now;
        }

        DispatchIfEnabled(reason, source);
    }

    private void DispatchIfEnabled(string reason, string source)
    {
        var enabled = reason switch
        {
            "上课" => Settings.TriggerOnClass,
            "下课" => Settings.TriggerOnBreakingTime,
            "放学" => Settings.TriggerOnAfterSchool,
            _ => false
        };
        if (!enabled)
        {
            Log.Info($"课表事件触发被开关关闭：{reason}（{source}）");
            return;
        }

        var elapsed = DateTime.Now - _subscribedAt;
        if (elapsed < StartupGracePeriod)
        {
            Log.Info($"启动宽限期内忽略课表事件：{reason}（{source}，已过 {elapsed.TotalSeconds:0.0} 秒）");
            return;
        }

        Log.Info($"课表事件触发：{reason}（{source}）");
        Trigger(reason);
    }

    // —— 反射读取课表状态 ——
    // ILessonsService 接口本身没暴露 CurrentState/NextClassTimeLayoutItem，
    // 但运行时的 LessonsService 实例有这两个公开属性，用反射读取，读不到就退化为纯事件驱动。

    private void InitReflection()
    {
        try
        {
            var t = _lessonsService.GetType();
            _propCurrentState = t.GetProperty("CurrentState");
            _propNextClassItem = t.GetProperty("NextClassTimeLayoutItem");
            _propEndTime = _propNextClassItem?.PropertyType.GetProperty("EndTime");
            _stateReadable = _propCurrentState != null;
            Log.Info($"课表状态反射：CurrentState={_propCurrentState != null}，NextClassTimeLayoutItem={_propNextClassItem != null}");
        }
        catch (Exception ex)
        {
            Log.Error("初始化课表状态反射失败", ex);
        }
    }

    private TimeState? ReadState()
    {
        if (_propCurrentState == null)
        {
            return null;
        }
        try
        {
            var value = _propCurrentState.GetValue(_lessonsService);
            return value is TimeState ts ? ts : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>今天是否已经没有后续课程（含正在上的最后一节）。读不到时保守返回 false。</summary>
    private bool NoMoreClassesToday()
    {
        if (_propNextClassItem == null || _propEndTime == null)
        {
            return false;
        }
        try
        {
            var item = _propNextClassItem.GetValue(_lessonsService);
            if (item == null)
            {
                return true;
            }
            if (_propEndTime.GetValue(item) is TimeSpan end)
            {
                return end < DateTime.Now.TimeOfDay;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void ResetDayIfNeeded(DateTime now)
    {
        if (now.Date == _day)
        {
            return;
        }
        _day = now.Date;
        _sawSchoolToday = false;
        _afterSchoolFiredToday = false;
        _seededByStartup = false;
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
