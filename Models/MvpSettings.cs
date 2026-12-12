using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CSMVP.Models;

/// <summary>
/// 插件设置。直接序列化为 PluginConfigFolder 下的 JSON。
/// </summary>
public class MvpSettings : INotifyPropertyChanged
{
    private bool _triggerOnBreakingTime = true;
    private bool _triggerOnAfterSchool = true;
    private bool _triggerOnClass = true;
    private string _playerId = "Player";
    private bool _randomAvatar = true;
    private string _avatarFolder = "";
    private string _avatarPath = "";
    private bool _randomMusicBox = true;
    private string _musicFolder = @"D:\dsh工作区喵\MVP MUSIC";
    private string _musicBoxPath = "";
    private double _volume = 0.8;
    private int _durationSeconds = 8;
    private bool _playMusic = true;
    private bool _showOnSecondaryScreen;
    private double _bannerScale = 1.0;
    private double _bannerHorizontalPercent = 50.0;
    private double _bannerVerticalPercent = 30.0;
    private string _teamColor = "T";
    private double _gridSpeed = 1.5;
    private string _rosterPath = "";
    private string _nameMode = "fixed";
    private string _specifiedName = "";
    private bool _webAssignEnabled;
    private int _webPort = 8090;
    private Dictionary<string, string> _nameMusicBindings = new();

    /// <summary>下课（课间）时触发。</summary>
    public bool TriggerOnBreakingTime
    {
        get => _triggerOnBreakingTime;
        set => Set(ref _triggerOnBreakingTime, value);
    }

    /// <summary>放学时触发。</summary>
    public bool TriggerOnAfterSchool
    {
        get => _triggerOnAfterSchool;
        set => Set(ref _triggerOnAfterSchool, value);
    }

    /// <summary>上课时触发。</summary>
    public bool TriggerOnClass
    {
        get => _triggerOnClass;
        set => Set(ref _triggerOnClass, value);
    }

    /// <summary>横幅上显示的玩家 ID。</summary>
    public string PlayerId
    {
        get => _playerId;
        set => Set(ref _playerId, value);
    }

    /// <summary>头像是否随机抽取。</summary>
    public bool RandomAvatar
    {
        get => _randomAvatar;
        set => Set(ref _randomAvatar, value);
    }

    /// <summary>头像文件夹（随机抽取时使用）。</summary>
    public string AvatarFolder
    {
        get => _avatarFolder;
        set => Set(ref _avatarFolder, value);
    }

    /// <summary>指定头像文件路径（不随机时使用）。</summary>
    public string AvatarPath
    {
        get => _avatarPath;
        set => Set(ref _avatarPath, value);
    }

    /// <summary>音乐盒是否随机抽取。</summary>
    public bool RandomMusicBox
    {
        get => _randomMusicBox;
        set => Set(ref _randomMusicBox, value);
    }

    /// <summary>音乐盒文件夹。</summary>
    public string MusicFolder
    {
        get => _musicFolder;
        set => Set(ref _musicFolder, value);
    }

    /// <summary>指定的音乐盒文件（不随机时使用）。</summary>
    public string MusicBoxPath
    {
        get => _musicBoxPath;
        set => Set(ref _musicBoxPath, value);
    }

    /// <summary>播放音量（0-1）。</summary>
    public double Volume
    {
        get => _volume;
        set => Set(ref _volume, value);
    }

    /// <summary>横幅停留秒数。</summary>
    public int DurationSeconds
    {
        get => _durationSeconds;
        set => Set(ref _durationSeconds, value);
    }

    /// <summary>是否播放音乐盒音乐。</summary>
    public bool PlayMusic
    {
        get => _playMusic;
        set => Set(ref _playMusic, value);
    }

    /// <summary>是否显示在非主显示器上。</summary>
    public bool ShowOnSecondaryScreen
    {
        get => _showOnSecondaryScreen;
        set => Set(ref _showOnSecondaryScreen, value);
    }

    /// <summary>横幅缩放比例（0.5 ~ 2.0）。</summary>
    public double BannerScale
    {
        get => _bannerScale;
        set => Set(ref _bannerScale, Math.Clamp(value, 0.5, 2.0));
    }

    /// <summary>横幅水平位置（占屏幕宽度的百分比，0=最左，100=最右）。</summary>
    public double BannerHorizontalPercent
    {
        get => _bannerHorizontalPercent;
        set => Set(ref _bannerHorizontalPercent, Math.Clamp(value, 0, 100));
    }

    /// <summary>横幅垂直位置（占屏幕高度的百分比，0=最上，100=最下）。</summary>
    public double BannerVerticalPercent
    {
        get => _bannerVerticalPercent;
        set => Set(ref _bannerVerticalPercent, Math.Clamp(value, 0, 100));
    }

    /// <summary>阵营配色："T"=匪方金色，"CT"=警方蓝色。</summary>
    public string TeamColor
    {
        get => _teamColor;
        set => Set(ref _teamColor, value == "CT" ? "CT" : "T");
    }

    /// <summary>网格方块渐变速度（档/秒，0.2 ~ 10，越小越慢）。</summary>
    public double GridSpeed
    {
        get => _gridSpeed;
        set => Set(ref _gridSpeed, Math.Clamp(value, 0.2, 10));
    }

    /// <summary>名单 txt 文件路径（每行一个名字）。</summary>
    public string RosterPath
    {
        get => _rosterPath;
        set => Set(ref _rosterPath, value ?? "");
    }

    /// <summary>横幅名字来源："fixed"=固定玩家 ID，"random"=名单随机，"specified"=名单中指定。</summary>
    public string NameMode
    {
        get => _nameMode;
        set => Set(ref _nameMode, value is "random" or "specified" ? value : "fixed");
    }

    /// <summary>NameMode=specified 时显示的名字。</summary>
    public string SpecifiedName
    {
        get => _specifiedName;
        set => Set(ref _specifiedName, value ?? "");
    }

    /// <summary>是否启用 web 指定名字（下课时优先显示 web 指定的名字）。</summary>
    public bool WebAssignEnabled
    {
        get => _webAssignEnabled;
        set => Set(ref _webAssignEnabled, value);
    }

    /// <summary>web 指定页面端口。</summary>
    public int WebPort
    {
        get => _webPort;
        set => Set(ref _webPort, Math.Clamp(value, 1024, 65535));
    }

    /// <summary>名字 → 音乐盒文件路径 的绑定表。</summary>
    public Dictionary<string, string> NameMusicBindings
    {
        get => _nameMusicBindings;
        set => Set(ref _nameMusicBindings, value ?? new Dictionary<string, string>());
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
