# CSMVP

CS2 风格的 MVP 特效插件：当 ClassIsland 播报**上课 / 下课 / 放学**等课表事件时，屏幕上方弹出一条 MVP 特效横幅，伴随你选中的音乐盒 BGM。

## 功能

- **课表触发**：可在设置中分别开关「下课 / 放学 / 上课」三种广播的触发。
- **MVP 横幅**（参照 CS 原版排版，1280 宽画布）：
  - 金属方阵网格从画面中央对称线向两侧扫出，**格子颜色渐变过渡**（平滑插值，不硬切），渐变速度可在设置页调节（0.2 ~ 10 档/秒，默认 1.5）；
  - 若干金色小方块从中线向两边飞散；
  - **左右两端长距离淡出到透明**，没有硬边框，横幅像原版一样向两边渐渐消失；
  - **双阵营配色**：匪方金色（默认）/ 警方蓝色，可在设置页切换；
  - 左侧头像（右下角叠一枚迷你音乐盒封面），右侧：描边小方框内的细体 `MVP` 标签、放大的玩家 ID、`曲名 - 作者` 加小音符 ♪；
  - 斜向玻璃反光 + 磨损划痕 + 淡入上浮 / 淡出动画，鼠标穿透不挡操作。
- **名字（名单）**：
  - 导入 txt 名单（每行一个名字，`#` 开头为注释），横幅上的名字可选**固定玩家 ID / 从名单随机 / 指定名单里的名字**；
  - 支持**名字与音乐盒绑定**：触发时若该名字有绑定，优先播放绑定的曲目。
- **Web 指定名字**：
  - 内置 HTTP 服务（设置页可开关、改端口），浏览器打开 `http://127.0.0.1:8090/` 即可从网页**指定下课要显示的名字**（可多个，显示最后一个）；
  - 网页上还可设置**备选名字**（只有一个）：下课前没有指定名字时显示备选；
  - 下课特效显示完成后**自动清除指派名额**（备选保留）；
  - 名单里的名字在网页上一键指定。
- **玩家 ID**：设置页可自定义。
- **音乐盒**：
  - 指定文件夹（默认 `D:\dsh工作区喵\MVP MUSIC`），文件名规范 `[曲名-作者-编号].m4a`，同一首歌两个编号即双 MVP 变体；
  - 随机模式下读取 MP4 元数据（标题 / 艺术家 / 封面）显示并展示封面；
  - 支持 `.m4a / .mp4 / .aac / .wav / .mp3 / .flac / .ogg`，播放走 NAudio（Windows Media Foundation）解码 + ClassIsland 音频服务。
- **头像**：随机扫描文件夹，或指定单张图片。
- **显示设置**：阵营配色（匪方金 / 警方蓝）、网格渐变速、横幅缩放（0.5x ~ 2x）、水平 / 垂直位置百分比、显示时长、是否使用副屏、音量。
- **桌面快捷方式**：注册了 `csvmv://` 协议，桌面「触发 MVP 特效」快捷方式可随时手动弹出特效（无需等待课表事件）。

## 安装

1. 构建：`dotnet build CSMVP.csproj -c Debug`
2. 停止 ClassIsland，把 `bin/Debug/net8.0/` 全部内容复制到
   `D:\ClassIsland_app_windows_x64_full_folder\data\Plugins\CSMVP\`
3. 启动 ClassIsland，日志出现 `此次会话已加载插件:CSMVP(CSMVP,1.0.0.0)` 即成功。
4. （可选）注册 URL 协议与桌面快捷方式：

   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/register-url.ps1
   ```

## 设置

ClassIsland 设置 → 外部 → **MVP 特效**。配置保存在
`data/Config/Plugins/CSMVP/settings.json`，日志在同目录 `csvmv.log`。

## 开发与调试（VS Code）

用 VS Code 打开本目录（推荐安装 C# Dev Kit，打开时会自动提示）：

```bash
code D:\dsh工作区喵\CSMVP
```

- **F5** 或运行任务「调试 CSMVP (启动 ClassIsland)」：先构建，再启动本体 Debug 版并以 `-epp` 加载本插件（依赖环境变量 `ClassIsland_DebugBinaryFile` / `ClassIsland_DebugBinaryDirectory`）。
- 任务「package CSMVP (.cipx)」：打包出 `cipx/CSMVP.cipx`，可直接拖进 ClassIsland 安装。

### 自检环境变量

| 变量 | 作用 |
| --- | --- |
| `CSMVP_AUTOTEST=1` | 启动若干秒后自动弹一次特效 |
| `CSMVP_AUTOTEST_DELAY=n` | 自检延迟秒数（默认 6） |
| `CSMVP_AUTOTEST_SETTINGS=1` | 把设置页实例化到独立窗口，验证 XAML 加载 |

### URL 触发原理

`csvmv://trigger` → 注册表 `HKCU\Software\Classes\csvmv` → `wscript //B trigger.vbs`
写入 `data/Config/Plugins/CSMVP/trigger.flag` → 插件内 500ms 轮询发现后删除并触发特效。
启动时会清理上次会话遗留的 flag，避免开机即弹。

## 项目结构

```
CSMVP/
├── Plugin.cs                    # 入口：注册服务、设置页、HostedService
├── manifest.yml                 # 插件清单
├── Controls/MvpBannerControl.cs # 横幅自绘控件（网格动画 / 头像 / 文字排版）
├── Views/
│   ├── MvpBannerWindow.cs       # 无边框置顶穿透窗口 + 淡入淡出动画
│   └── MvpSettingsPage.axaml    # 设置页
├── Services/
│   ├── MvpService.cs            # 订阅课表事件 → 解析名字/音乐盒 → 弹窗
│   ├── MvpHostedService.cs      # 随主机启停 + csvmv:// 轮询 + web 服务启停
│   ├── MvpSettingsService.cs    # 设置读写
│   ├── MusicBoxLibrary.cs       # 音乐盒扫描 / 随机 / 变体分组
│   ├── MusicBoxPlayer.cs        # NAudio 解码 + IAudioService 播放
│   ├── Mp4MetadataReader.cs     # 手写 MP4 atom 解析（标题/作者/封面）
│   ├── AvatarLibrary.cs         # 头像随机 / 加载
│   ├── RosterService.cs         # 名单 txt 加载（每行一名，跟踪文件变化）
│   ├── WebAssignService.cs      # web 指定名字 HTTP 服务 + 指派/备选状态
│   └── Log.cs                   # 文件日志 csvmv.log
├── Models/                      # MvpSettings、MusicBoxItem
├── ViewModels/                  # 设置页视图模型
└── scripts/register-url.ps1     # 注册 csvmv:// + 桌面快捷方式
```

## 常见问题

- **加载报 TypeLoadException**：插件输出目录不能带本体已有的依赖（`Microsoft.Extensions.*`、`CommunityToolkit.Mvvm` 等需 `ExcludeAssets runtime;native`），否则独立 AssemblyLoadContext 下版本对不上。
- **横幅不弹**：先看 `csvmv.log` 是否有「课表事件触发」；启动后 15 秒内有宽限期，会忽略本体补发的事件，属正常。
- **没有声音**：确认设置里「播放音乐」开启、音量不为 0；SoundFlow 不支持 m4a，必须走插件内置的 NAudio 解码链路。
