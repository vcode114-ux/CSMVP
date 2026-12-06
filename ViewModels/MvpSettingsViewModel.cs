using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using CSMVP.Models;
using CSMVP.Services;

namespace CSMVP.ViewModels;

/// <summary>
/// 设置页的视图模型。包装 <see cref="MvpSettings"/>，并暴露音乐盒列表与预览命令。
/// </summary>
public class MvpSettingsViewModel : INotifyPropertyChanged
{
    private readonly MvpSettingsService _settingsService;
    private readonly MusicBoxLibrary _library;
    private readonly MvpService _mvpService;
    private readonly RosterService _roster;
    private readonly WebAssignService _webAssign;

    private MusicBoxItem? _selectedMusicBox;
    private string _statusText = "";

    public MvpSettingsViewModel(
        MvpSettingsService settingsService,
        MusicBoxLibrary library,
        MvpService mvpService,
        RosterService roster,
        WebAssignService webAssign)
    {
        _settingsService = settingsService;
        _library = library;
        _mvpService = mvpService;
        _roster = roster;
        _webAssign = webAssign;

        Settings = settingsService.Settings;
        Settings.PropertyChanged += OnSettingsChanged;

        MusicBoxes = new ObservableCollection<MusicBoxItem>();
        RefreshMusicBoxes();
        SelectCurrentMusicBox();
        RefreshRoster();
        RefreshBindings();
    }

    public MvpSettings Settings { get; }

    public ObservableCollection<MusicBoxItem> MusicBoxes { get; }

    public string StatusText
    {
        get => _statusText;
        set
        {
            if (_statusText == value)
            {
                return;
            }

            _statusText = value;
            OnPropertyChanged();
        }
    }

    public MusicBoxItem? SelectedMusicBox
    {
        get => _selectedMusicBox;
        set
        {
            if (ReferenceEquals(_selectedMusicBox, value))
            {
                return;
            }

            _selectedMusicBox = value;
            OnPropertyChanged();
            if (value != null)
            {
                Settings.MusicBoxPath = value.FilePath;
            }
        }
    }

    /// <summary>头像不是随机抽取时，才需要指定具体文件。</summary>
    public bool IsAvatarFileEnabled => !Settings.RandomAvatar;

    /// <summary>音乐盒不是随机抽取时，才需要指定具体曲目。</summary>
    public bool IsMusicBoxEnabled => !Settings.RandomMusicBox;

    /// <summary>阵营配色开关：true=警方蓝色（CT），false=匪方金色（T）。</summary>
    public bool UseCtColor
    {
        get => Settings.TeamColor == "CT";
        set => Settings.TeamColor = value ? "CT" : "T";
    }

    /// <summary>名字来源：固定玩家 ID。</summary>
    public bool NameModeFixed
    {
        get => Settings.NameMode == "fixed";
        set
        {
            if (value)
            {
                Settings.NameMode = "fixed";
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(NameModeRandom));
            OnPropertyChanged(nameof(NameModeSpecified));
            OnPropertyChanged(nameof(IsSpecifiedNameEnabled));
        }
    }

    /// <summary>名字来源：从名单随机。</summary>
    public bool NameModeRandom
    {
        get => Settings.NameMode == "random";
        set
        {
            if (value)
            {
                Settings.NameMode = "random";
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(NameModeFixed));
            OnPropertyChanged(nameof(NameModeSpecified));
            OnPropertyChanged(nameof(IsSpecifiedNameEnabled));
        }
    }

    /// <summary>名字来源：指定名单里的名字。</summary>
    public bool NameModeSpecified
    {
        get => Settings.NameMode == "specified";
        set
        {
            if (value)
            {
                Settings.NameMode = "specified";
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(NameModeFixed));
            OnPropertyChanged(nameof(NameModeRandom));
            OnPropertyChanged(nameof(IsSpecifiedNameEnabled));
        }
    }

    /// <summary>仅在“指定名字”模式下允许编辑指定名字。</summary>
    public bool IsSpecifiedNameEnabled => Settings.NameMode == "specified";

    /// <summary>绑定管理：当前选中的名字。</summary>
    public string? SelectedBindingName { get; set; }

    /// <summary>绑定管理：当前选中的音乐盒。</summary>
    public MusicBoxItem? SelectedBindingMusicBox { get; set; }

    /// <summary>绑定列表（显示用）。</summary>
    public ObservableCollection<NameBindingItem> BindingItems { get; } = new();

    /// <summary>把选中的名字与音乐盒绑定。</summary>
    public void AddBinding()
    {
        var name = SelectedBindingName;
        var music = SelectedBindingMusicBox;
        if (string.IsNullOrWhiteSpace(name) || music == null)
        {
            StatusText = "请先选择要绑定的名字和音乐盒。";
            return;
        }

        Settings.NameMusicBindings[name.Trim()] = music.FilePath;
        RefreshBindings();
        StatusText = $"已绑定：{name.Trim()} → {music.DisplayName}";
    }

    /// <summary>解除选中名字的绑定。</summary>
    public void RemoveBinding()
    {
        var name = SelectedBindingName;
        if (string.IsNullOrWhiteSpace(name))
        {
            StatusText = "请先选择要解除绑定的名字。";
            return;
        }

        if (Settings.NameMusicBindings.Remove(name.Trim()))
        {
            RefreshBindings();
            StatusText = $"已解除绑定：{name.Trim()}";
        }
        else
        {
            StatusText = $"{name.Trim()} 没有绑定。";
        }
    }

    /// <summary>刷新绑定列表显示。</summary>
    public void RefreshBindings()
    {
        BindingItems.Clear();
        foreach (var pair in Settings.NameMusicBindings)
        {
            var music = _library.GetByPath(pair.Value);
            BindingItems.Add(new NameBindingItem(pair.Key, music?.DisplayName ?? pair.Value));
        }
    }

    /// <summary>清空 web 指派名额（备选保留）。</summary>
    public void ClearWebAssigned()
    {
        _webAssign.ClearAssigned();
        OnPropertyChanged(nameof(AssignedText));
        StatusText = "已清空 web 指派名额。";
    }

    /// <summary>刷新 web 状态显示。</summary>
    public void RefreshWebState()
    {
        OnPropertyChanged(nameof(AssignedText));
        OnPropertyChanged(nameof(IsWebRunning));
        OnPropertyChanged(nameof(WebUrl));
        OnPropertyChanged(nameof(WebBackup));
        StatusText = "已刷新 web 状态。";
    }

    /// <summary>名单里的名字（供指定名字下拉与绑定管理使用）。</summary>
    public ObservableCollection<string> RosterNames { get; } = new();

    /// <summary>web 服务是否在运行（用于显示访问地址）。</summary>
    public bool IsWebRunning => _webAssign.IsRunning;

    /// <summary>web 服务访问地址。</summary>
    public string WebUrl => _webAssign.IsRunning
        ? $"http://127.0.0.1:{_webAssign.BoundPort}/"
        : "（未启用，可在下方打开）";

    /// <summary>web 指派的当前名额（显示用，逗号分隔）。</summary>
    public string AssignedText
    {
        get
        {
            var assigned = _webAssign.Assigned;
            return assigned.Count == 0 ? "（空）" : string.Join("、", assigned);
        }
    }

    /// <summary>web 备选名字（下课没有指定名字时使用）。</summary>
    public string WebBackup
    {
        get => _webAssign.Backup;
        set
        {
            if (_webAssign.Backup == value)
            {
                return;
            }

            _webAssign.Backup = value;
            OnPropertyChanged();
        }
    }

    /// <summary>重新加载名单 txt 并刷新名字列表。</summary>
    public void RefreshRoster()
    {
        _roster.EnsureLoaded(Settings.RosterPath, force: true);
        RosterNames.Clear();
        foreach (var name in _roster.Names)
        {
            RosterNames.Add(name);
        }

        StatusText = Settings.RosterPath.Length == 0
            ? "尚未导入名单文件。"
            : $"已加载 {_roster.Count} 个名字。";
    }

    /// <summary>把名单文件设为指定路径并重载。</summary>
    public void SetRosterPath(string path)
    {
        Settings.RosterPath = path;
        RefreshRoster();
    }

    /// <summary>重新扫描音乐盒目录。</summary>
    public void RefreshMusicBoxes()
    {
        _library.EnsureScanned(Settings.MusicFolder, force: true);
        MusicBoxes.Clear();
        foreach (var item in _library.All)
        {
            MusicBoxes.Add(item);
        }

        StatusText = $"已扫描到 {MusicBoxes.Count} 个音乐盒文件（{_library.GroupCount} 首曲目）。";
    }

    /// <summary>刷新后按当前设置重新选中。</summary>
    public void SelectCurrentMusicBox()
    {
        SelectedMusicBox = MusicBoxes.FirstOrDefault(m =>
            string.Equals(m.FilePath, Settings.MusicBoxPath, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>预览一次 MVP 特效。</summary>
    public void Preview()
    {
        _mvpService.Trigger();
        StatusText = "已触发预览。";
    }

    /// <summary>停止当前特效。</summary>
    public void StopPreview()
    {
        _mvpService.Dismiss();
        StatusText = "已停止。";
    }

    /// <summary>把音乐盒文件夹设为指定路径并重扫。</summary>
    public void SetMusicFolder(string folder)
    {
        Settings.MusicFolder = folder;
        RefreshMusicBoxes();
    }

    public void Save() => _settingsService.Save();

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 音乐盒目录变了就重新扫描。
        if (e.PropertyName == nameof(MvpSettings.MusicFolder))
        {
            RefreshMusicBoxes();
            return;
        }

        // 随机开关影响“指定项”是否可用。
        if (e.PropertyName == nameof(MvpSettings.RandomAvatar))
        {
            OnPropertyChanged(nameof(IsAvatarFileEnabled));
            return;
        }

        if (e.PropertyName == nameof(MvpSettings.RandomMusicBox))
        {
            OnPropertyChanged(nameof(IsMusicBoxEnabled));
            return;
        }

        if (e.PropertyName == nameof(MvpSettings.TeamColor))
        {
            OnPropertyChanged(nameof(UseCtColor));
            return;
        }

        // 名单路径变化时重新加载。
        if (e.PropertyName == nameof(MvpSettings.RosterPath))
        {
            RefreshRoster();
            return;
        }

        // web 开关/端口变化时立即生效。
        if (e.PropertyName is nameof(MvpSettings.WebAssignEnabled) or nameof(MvpSettings.WebPort))
        {
            _webAssign.ApplySettings();
            OnPropertyChanged(nameof(IsWebRunning));
            OnPropertyChanged(nameof(WebUrl));
            return;
        }

        // 名字模式变化时同步单选与指定名字可用性。
        if (e.PropertyName == nameof(MvpSettings.NameMode))
        {
            OnPropertyChanged(nameof(NameModeFixed));
            OnPropertyChanged(nameof(NameModeRandom));
            OnPropertyChanged(nameof(NameModeSpecified));
            OnPropertyChanged(nameof(IsSpecifiedNameEnabled));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>绑定列表的一行（显示用）。</summary>
public class NameBindingItem
{
    public NameBindingItem(string name, string music)
    {
        Name = name;
        Music = music;
    }

    public string Name { get; }

    public string Music { get; }
}
