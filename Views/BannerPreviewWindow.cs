using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CSMVP.Controls;

namespace CSMVP.Views;

/// <summary>
/// 设计时预览窗口（不参与运行逻辑），方便在 VS Code 里快速看横幅效果。
/// </summary>
public class BannerPreviewWindow : Window
{
    public BannerPreviewWindow()
    {
        Title = "CSMVP 横幅预览";
        Width = MvpBannerControl.DesignWidth;
        Height = MvpBannerControl.DesignHeight;
        Background = new SolidColorBrush(Color.Parse("#101010"));
        CanResize = false;
        Content = new MvpBannerControl
        {
            PlayerId = "Player",
            MusicTitle = "Music",
            MusicMusician = "Musician"
        };
    }
}
