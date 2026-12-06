using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using CSMVP.Services;
using CSMVP.ViewModels;
using CSMVP.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CSMVP;

[PluginEntrance]
public class Plugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        var configFolder = PluginConfigFolder;

        // 先初始化文件日志，后面所有环节出问题都能在 csvmv.log 里看到。
        Log.Init(configFolder);
        Log.Info($"插件初始化，配置目录={configFolder}");

        // 设置：读写插件配置目录下的 settings.json。
        services.AddSingleton(_ => new MvpSettingsService(configFolder));

        // 音乐盒索引（扫描 m4a 元数据，得到曲名/作者/封面）。
        services.AddSingleton<MusicBoxLibrary>();

        // 头像来源（随机或指定）。
        services.AddSingleton<AvatarLibrary>();

        // 播放器：NAudio 解码 m4a → PCM → ClassIsland IAudioService。
        services.AddSingleton<MusicBoxPlayer>();

        // 名单服务：读取名单 txt（每行一个名字），供随机/指定名字与绑定使用。
        services.AddSingleton(_ => new RosterService());

        // web 指定名字服务：内置 HTTP 服务，可从网页指定下课显示的名字。
        services.AddSingleton(_ => new WebAssignService(
            _.GetRequiredService<MvpSettingsService>(),
            _.GetRequiredService<RosterService>(),
            configFolder));

        // 总调度：订阅课表事件并弹出横幅。
        services.AddSingleton<MvpService>();

        // 随主机启动，自动订阅 OnClass / OnBreakingTime / OnAfterSchool。
        // 同时轮询 csvmv:// 触发文件（桌面快捷方式）。
        services.AddHostedService(_ => new MvpHostedService(
            _.GetRequiredService<MvpService>(),
            _.GetRequiredService<WebAssignService>(),
            configFolder));

        // 设置页与其视图模型。视图模型做成单例，避免每次打开设置页都重复订阅属性变更。
        services.AddSingleton<MvpSettingsViewModel>();
        services.AddSettingsPage<MvpSettingsPage>();
    }
}
