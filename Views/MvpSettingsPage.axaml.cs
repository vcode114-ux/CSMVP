using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Enums.SettingsWindow;
using CSMVP.ViewModels;

namespace CSMVP.Views;

[SettingsPageInfo("csvmv.settings", "MVP 特效", "\uE7C1", "\uE7C1", SettingsPageCategory.External)]
public partial class MvpSettingsPage : SettingsPageBase
{
    public MvpSettingsPage()
    {
        // 设置页由 ClassIsland 的设置窗口通过无参构造创建，
        // 所以视图模型从已构建的宿主容器里取。
        ViewModel = ClassIsland.Shared.IAppHost.TryGetService<MvpSettingsViewModel>()
                    ?? throw new InvalidOperationException("无法获取 MvpSettingsViewModel。");
        DataContext = ViewModel;
        InitializeComponent();
    }

    public MvpSettingsViewModel ViewModel { get; }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private IStorageProvider? StorageProvider => TopLevel.GetTopLevel(this)?.StorageProvider;

    private async void OnBrowseAvatarFolder(object? sender, RoutedEventArgs e)
    {
        if (StorageProvider is not { } storage)
        {
            return;
        }

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择头像文件夹",
            AllowMultiple = false
        });

        if (folders.Count > 0)
        {
            ViewModel.Settings.AvatarFolder = folders[0].Path.LocalPath;
        }
    }

    private async void OnBrowseAvatarFile(object? sender, RoutedEventArgs e)
    {
        if (StorageProvider is not { } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择头像图片",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("图片")
                {
                    Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp", "*.gif" }
                }
            }
        });

        if (files.Count > 0)
        {
            ViewModel.Settings.AvatarPath = files[0].Path.LocalPath;
        }
    }

    private async void OnBrowseMusicFolder(object? sender, RoutedEventArgs e)
    {
        if (StorageProvider is not { } storage)
        {
            return;
        }

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择音乐盒文件夹",
            AllowMultiple = false
        });

        if (folders.Count > 0)
        {
            ViewModel.SetMusicFolder(folders[0].Path.LocalPath);
        }
    }

    private void OnRescanMusic(object? sender, RoutedEventArgs e) => ViewModel.RefreshMusicBoxes();

    private async void OnBrowseRosterFile(object? sender, RoutedEventArgs e)
    {
        if (StorageProvider is not { } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择名单文件",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("文本文件")
                {
                    Patterns = new[] { "*.txt" }
                }
            }
        });

        if (files.Count > 0)
        {
            ViewModel.SetRosterPath(files[0].Path.LocalPath);
        }
    }

    private void OnReloadRoster(object? sender, RoutedEventArgs e) => ViewModel.RefreshRoster();

    private void OnBindName(object? sender, RoutedEventArgs e) => ViewModel.AddBinding();

    private void OnUnbindName(object? sender, RoutedEventArgs e) => ViewModel.RemoveBinding();

    private void OnClearWebAssigned(object? sender, RoutedEventArgs e) => ViewModel.ClearWebAssigned();

    private void OnRefreshWebState(object? sender, RoutedEventArgs e) => ViewModel.RefreshWebState();

    private void OnPreview(object? sender, RoutedEventArgs e) => ViewModel.Preview();

    private void OnStopPreview(object? sender, RoutedEventArgs e) => ViewModel.StopPreview();

    private void OnSave(object? sender, RoutedEventArgs e) => ViewModel.Save();
}
