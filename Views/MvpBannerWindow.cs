using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CSMVP.Controls;
using CSMVP.Services;

namespace CSMVP.Views;

/// <summary>
/// 全屏置顶、无边框、鼠标穿透的 MVP 横幅窗口。
/// 用定时器手写淡入 / 上浮 / 淡出动画，避免依赖 Avalonia 动画系统的版本差异。
/// </summary>
public class MvpBannerWindow : Window
{
    private readonly MvpBannerControl _banner;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();
    private readonly double _holdSeconds;
    private readonly double _fadeIn = 0.42;
    private readonly double _fadeOut = 0.55;

    private double _baseTop;
    private bool _closing;
    private readonly double _scale;
    private readonly double _horizontalPercent;
    private readonly double _verticalPercent;

    /// <summary>淡出完成、窗口即将关闭。</summary>
    public event EventHandler? Finished;

    public MvpBannerWindow(double holdSeconds, double scale = 1.0, double horizontalPercent = 50.0, double verticalPercent = 30.0,
        double gridSpeed = 1.5)
    {
        _holdSeconds = Math.Max(1.0, holdSeconds);
        _scale = Math.Clamp(scale, 0.5, 2.0);
        _horizontalPercent = Math.Clamp(horizontalPercent, 0, 100);
        _verticalPercent = Math.Clamp(verticalPercent, 0, 100);

        Title = "CSMVP";
        SystemDecorations = SystemDecorations.None;
        ShowActivated = false;
        ShowInTaskbar = false;
        CanResize = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        TransparencyBackgroundFallback = Brushes.Transparent;
        Width = MvpBannerControl.DesignWidth * _scale;
        Height = MvpBannerControl.DesignHeight * _scale;
        Opacity = 0;

        // 不给控件固定尺寸：让它拉伸填满窗口，
        // 控件 Render 里再按 Bounds.Width/DesignWidth 等比放大，缩放才真正生效。
        _banner = new MvpBannerControl
        {
            GridSpeed = Math.Clamp(gridSpeed, 0.2, 10)
        };

        Content = _banner;

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, OnTick);
    }

    /// <summary>填充横幅内容。</summary>
    public void SetContent(string playerId, string title, string musician, Bitmap? avatar, Bitmap? cover,
        string teamColor = "T")
    {
        _banner.PlayerId = playerId;
        _banner.MusicTitle = title;
        _banner.MusicMusician = musician;
        _banner.Avatar = avatar;
        _banner.Cover = cover;
        _banner.TeamSide = teamColor;
    }

    /// <summary>按屏幕尺寸摆好位置并开始播放动画。</summary>
    public void ShowOnScreen(Screen screen, bool preferSecondary)
    {
        var target = screen;
        try
        {
            var screens = Screens;
            if (preferSecondary && screens.All.Count > 1)
            {
                target = screens.All.FirstOrDefault(s => !s.IsPrimary) ?? screen;
            }
        }
        catch
        {
            target = screen;
        }

        var scaling = target.Scaling <= 0 ? 1.0 : target.Scaling;
        var bounds = target.WorkingArea;
        var pxWidth = (int)(Width * scaling);
        var pxHeight = (int)(Height * scaling);

        // 根据设置的百分比定位：水平居中偏移、垂直百分比偏移。
        var x = bounds.X + (int)((bounds.Width - pxWidth) * _horizontalPercent / 100.0);
        var y = bounds.Y + (int)(bounds.Height * _verticalPercent / 100.0);
        Position = new PixelPoint(x, y);

        _baseTop = y;
        _clock.Restart();
        _timer.Start();
        Show();

        MakeClickThrough();
    }

    /// <summary>
    /// 让窗口鼠标穿透，避免横幅挡住底下的操作。
    /// Avalonia 没有跨平台 API，这里直接改 Win32 扩展样式。
    /// </summary>
    private void MakeClickThrough()
    {
        try
        {
            var handle = TryGetPlatformHandle();
            if (handle == null || handle.Handle == IntPtr.Zero)
            {
                return;
            }

            var style = GetWindowLongPtr(handle.Handle, GwlExStyle).ToInt64();
            style |= WsExTransparent | WsExNoActivate | WsExToolWindow;
            SetWindowLongPtr(handle.Handle, GwlExStyle, new IntPtr(style));
        }
        catch (Exception ex)
        {
            Log.Error("设置鼠标穿透失败", ex);
        }
    }

    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020L;
    private const long WsExNoActivate = 0x08000000L;
    private const long WsExToolWindow = 0x00000080L;

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    private void OnTick(object? sender, EventArgs e)
    {
        var t = _clock.Elapsed.TotalSeconds;
        var total = _fadeIn + _holdSeconds + _fadeOut;

        if (t >= total)
        {
            Finish();
            return;
        }

        double opacity;
        double progress; // 0 → 1 的入场进度，用于上浮

        if (t < _fadeIn)
        {
            progress = t / _fadeIn;
            opacity = EaseOutCubic(progress);
        }
        else if (t < _fadeIn + _holdSeconds)
        {
            progress = 1;
            opacity = 1;
        }
        else
        {
            progress = 1;
            var outT = (t - _fadeIn - _holdSeconds) / _fadeOut;
            opacity = 1 - EaseInCubic(outT);
        }

        Opacity = Math.Clamp(opacity, 0, 1);

        // 从下方 26px 处上浮到位
        var offset = (1 - progress) * 26;
        _banner.RenderTransform = new TranslateTransform(0, offset);

        if (t >= _fadeIn + _holdSeconds)
        {
            _banner.RenderTransform = new TranslateTransform(0, 0);
        }
    }

    private void Finish()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        _timer.Stop();
        _clock.Stop();
        Log.Info("横幅窗口关闭");
        Finished?.Invoke(this, EventArgs.Empty);

        try
        {
            Close();
        }
        catch (Exception ex)
        {
            Log.Error("关闭窗口失败", ex);
        }
    }

    /// <summary>立即结束（用于新的 MVP 覆盖旧的）。</summary>
    public void FinishNow() => Finish();

    private static double EaseOutCubic(double t) => 1 - Math.Pow(1 - t, 3);

    private static double EaseInCubic(double t) => t * t * t;
}
