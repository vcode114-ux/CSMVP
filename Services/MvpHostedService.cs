using Microsoft.Extensions.Hosting;
using CSMVP.Services;

namespace CSMVP;

/// <summary>
/// 让 <see cref="MvpService"/> 跟随 ClassIsland 主机启动/停止。
/// 插件在 <c>ConfigureServices</c> 阶段注册，此时 DI 容器还没构建，
/// 所以用 <see cref="IHostedService"/> 而不是在 Initialize 里直接 Start。
/// </summary>
public class MvpHostedService : IHostedService
{
    private readonly MvpService _mvpService;
    private readonly WebAssignService _webAssignService;
    private readonly string _configFolder;
    private readonly System.Threading.Timer _triggerTimer;

    public MvpHostedService(MvpService mvpService, WebAssignService webAssignService, string configFolder)
    {
        _mvpService = mvpService;
        _webAssignService = webAssignService;
        _configFolder = configFolder;
        // 轮询 csvmv:// 协议落下的触发文件（桌面快捷方式走这条路）。
        _triggerTimer = new System.Threading.Timer(PollTriggerFile, null,
            TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(500));
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // 清掉上次会话遗留的触发文件，避免一开机就弹特效。
        try
        {
            var stale = Path.Combine(_configFolder, "trigger.flag");
            if (File.Exists(stale))
            {
                File.Delete(stale);
                Log.Info("已忽略上次会话遗留的 csvmv:// 触发文件。");
            }
        }
        catch (Exception ex)
        {
            Log.Error("清理遗留触发文件失败", ex);
        }

        Log.Info("主机启动，开始订阅课表事件。");
        _mvpService.Start();
        _webAssignService.ApplySettings();
        RunSelfTestIfRequested();
        RunSettingsPageSelfTestIfRequested();
        return Task.CompletedTask;
    }

    /// <summary>
    /// 检查配置目录下的 trigger.flag：桌面快捷方式通过 csvmv:// 协议
    /// （wscript 写入该文件）请求特效，这里发现后立即删除并触发一次 MVP。
    /// </summary>
    private void PollTriggerFile(object? state)
    {
        try
        {
            var path = Path.Combine(_configFolder, "trigger.flag");
            if (!File.Exists(path))
            {
                return;
            }

            File.Delete(path);
            Log.Info("收到 csvmv:// 触发请求，立即弹出 MVP 特效。");
            _mvpService.Trigger();
        }
        catch (Exception ex)
        {
            Log.Error("处理 csvmv:// 触发文件失败", ex);
        }
    }

    /// <summary>
    /// 开发用自检：设置环境变量 <c>CSMVP_AUTOTEST_SETTINGS</c> 后，
    /// 直接把设置页实例化到独立窗口里，验证 XAML 与绑定能否正常加载。
    /// </summary>
    private void RunSettingsPageSelfTestIfRequested()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CSMVP_AUTOTEST_SETTINGS")))
        {
            return;
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            try
            {
                var page = new CSMVP.Views.MvpSettingsPage();
                var window = new Avalonia.Controls.Window
                {
                    Title = "CSMVP 设置页自检",
                    Width = 900,
                    Height = 700,
                    Content = page
                };
                window.Show();
                Log.Info("设置页自检：XAML 加载成功。");
            }
            catch (Exception ex)
            {
                Log.Error("设置页自检失败", ex);
            }
        });
    }

    /// <summary>
    /// 开发用自检：设置环境变量 <c>CSMVP_AUTOTEST</c> 后，启动若干秒自动弹一次特效，
    /// 方便在没有真实课表事件时验证整条链路。
    /// </summary>
    private void RunSelfTestIfRequested()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CSMVP_AUTOTEST")))
        {
            return;
        }

        var delay = int.TryParse(Environment.GetEnvironmentVariable("CSMVP_AUTOTEST_DELAY"), out var d) ? d : 6;
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(delay));
            try
            {
                _mvpService.Trigger();
            }
            catch (Exception ex)
            {
                Log.Error("自检触发失败", ex);
            }
        });
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _triggerTimer.Dispose();
        _mvpService.Stop();
        _webAssignService.Dispose();
        return Task.CompletedTask;
    }
}
