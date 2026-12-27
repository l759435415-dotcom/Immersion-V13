<img src="assets/1226_DesktopIcon_v13.png" alt="沉浸" width="84" align="right">

# Immersion · 沉浸 V13

用 C# 和 WPF 开发的 Windows 桌面美化工具。支持静态和视频壁纸、实时星光、Dock 启动栏、灵动岛、桌面时钟和任务栏美化。可以独立运行。

## [下载 Immersion 13.0.1 · Windows x64（EXE）](https://github.com/l759435415-dotcom/Immersion-V13/releases/download/v13.0.1/Immersion-V13-Windows-x64.exe)

[查看发布说明和文件校验值](https://github.com/l759435415-dotcom/Immersion-V13/releases/tag/v13.0.1) · 适用于 Windows 10 1809 及以上版本和 Windows 11，需 .NET Framework 4.8。

> [!IMPORTANT]
> **还在用 13.0.0？** 旧版没有更新按钮，请按下方「从 13.0.0 升级」手动替换一次 EXE，保留 `ImmersionData`。升级后可在「偏好设置」里点「检查更新」。

> [!WARNING]
> **Windows 首次运行提示**　13.0.1 尚未进行数字签名。若 SmartScreen 显示「Windows 已保护你的电脑」，可点「更多信息」查看文件名和发布者。
>
> 仅当文件来自本仓库的正式发布页、SHA-256 与[发布页的文件校验值](https://github.com/l759435415-dotcom/Immersion-V13/releases/tag/v13.0.1)一致，且你信任该文件时，才可选择「仍要运行」。
> 若只有「不运行」、校验值不符或出现病毒警报，请停止运行，不要关闭 Windows 安全防护。

**首次使用**　将 EXE 保存到有写入权限的固定文件夹，双击运行。首次打开首页时会创建彩色的 Immersion 桌面快捷方式。请保留原位置的 EXE 和同目录下的 `ImmersionData` 文件夹。

### 从 13.0.0 升级

请先把新版下载到临时位置，再按下面的步骤操作。

1. 右键桌面上的 Immersion 快捷方式，点「打开文件所在的位置」，记下旧 EXE 的文件名。
2. 在任务栏右侧的小箭头里找到沉浸图标，右键选择「退出沉浸」。没有托盘图标时，关闭主窗口即可。
3. 备份旧 EXE 和 `ImmersionData`。把新版 EXE 放进原文件夹，**沿用旧文件名，只替换 EXE**。保留原来的 `ImmersionData` 和桌面快捷方式。
4. 双击原快捷方式，打开右上角「偏好设置」，确认版本为 **13.0.1**。

以后每次启动都会在后台检查正式版，也可以到「偏好设置」点「检查更新」。发现新版时，点「确认更新」才会下载、校验、备份并重启沉浸。登录自启时不会弹出主界面。

## 从源码开始

在 Windows 10 1809 及以上或 Windows 11 x64 上，准备好 .NET Framework 4.8。下载并解压仓库，或克隆到固定的可写目录。进入含有 `1226_build_v13.ps1` 的文件夹，打开 PowerShell 并运行

```powershell
.\1226_build_v13.ps1
.\dist\1226_Immersion_v13.exe
```

首次打开首页后，程序会在当前用户的桌面创建彩色的「Immersion」快捷方式。双击图标即可打开首页。已有同名文件会保留。后台登录或自测期间不会创建快捷方式。手动移除后不会反复创建。移动程序目录后，可为新位置的 EXE 手动创建快捷方式。

仓库提供源代码。下载源码本身不会运行任何程序。编译结果保存在 `dist`，请保留该目录，以便桌面图标能找到程序。

![首页](assets/1226_Home_v13.png)

### 发布与更新校验

程序从 GitHub 正式发布页检查更新，核对下载文件的 SHA-256、程序集名称和版本。程序备份在 `ImmersionData/Updates/` 下。文件校验不能替代数字签名。

发布时请同步修改 `src/1226_Program_v13.cs` 的 `AssemblyVersion`，例如 `13.0.2.0` 对应正式版标签 `v13.0.2`。按仓库脚本编译，再将生成的 EXE 重命名为 `Immersion-V13-Windows-x64.exe`，作为 Release 附件上传。保持程序集名称不变。

## 试用

程序内置八张原创壁纸和四张风景摄影作品，首次启动只显示预览。

- **首页** 每轮先显示你在沉浸中设好的当前壁纸，再依次播放内置精选，每 5 秒切换一张。当前壁纸属于内置精选时，本轮跳过重复项。没有当前壁纸时直接播放内置精选。预览时仅使用本地媒体或封面。点击右下角可以暂停，再用左右箭头选图。最小化、切到其他页面或查看单张详情时停止自动切换。点击「设为桌面壁纸」直接应用当前选择，成功后按钮变为「停止壁纸」。再次点击或退出程序即可撤下。
- **我的壁纸** 拖入 JPG、PNG、BMP、MP4、M4V 或 WMV，也可点导入按钮。视频静音循环，建议使用 H.264 MP4。右键移出不会删除原文件。
- **分级与收藏** 「我的壁纸」中的「Wallpaper Engine」和「收藏」均可点箭头展开竖排菜单，切换大众级、家长指导级和限制级。默认进入大众级，搜索遵循当前分级。「全部」一次列出所有符合默认分级和搜索条件的壁纸。「Wallpaper Engine」和「收藏」一次列出当前分级的所有匹配项。只有可见卡片会播放动态预览。程序内的列表和弹窗统一使用透明滚动轨道与半透明胶囊滑块，可以用滚轮浏览或拖动滑块。手动导入的图片、视频和内置收藏归大众级。点击预览顶部爱心可收藏或取消，预览保持打开。工坊收藏只记录编号，取消收藏不移除原文件。
- **分级来源** 优先使用本地 project.json 的 Everyone、Questionable、Mature 标签。仅当标签缺失或无法识别时，向 [Steam 公开接口](https://partner.steamgames.com/doc/webapi/ISteamRemoteStorage#GetPublishedFileDetails)发送工坊编号查询分级。进程内缓存有效结果 6 小时。离线或查不到时归入大众级，5 分钟后可重试。这是浏览筛选，不能保证内容适龄。
- **自动读取** 打开主界面时扫描 Steam 各库的 steamapps/workshop/content/431960。「我的壁纸」打开期间监听新增和移动并定期复查，关闭大图后显示积累的更新。只读取已就绪的本机文件，不重复下载、不复制素材、不改订阅。无需启动 Wallpaper Engine。未找到可用项目时，工坊页居中显示「无壁纸」。
- **设置壁纸** 点击大图顶部的「设为桌面壁纸」。本地图片和视频由沉浸直接播放，再次点击可停止。工坊场景、网页和预设交给 Wallpaper Engine 在主屏显示。仅在点设置且引擎未运行时尝试启动引擎，应用后由引擎管理壁纸。依赖项目和运行组件需在本机可用。
- **本地预览** 列表和磨砂大图只读取本地文件。可见卡片优先播放 GIF 动态封面，大图优先播放静音 MP4。场景、网页和预设可显示本地 GIF 或静态封面，没有封面时会提示暂无本地预览。浏览、滚动和开关大图均不会启动或调用 Wallpaper Engine，也不会创建独立预览窗口。
- **精选壁纸** 筛选风景、星空、抽象，点击卡片预览，按 Esc 返回。
- **桌面美化** 点击卡片开关 Dock、灵动岛和时钟。可以拖动 Dock 分隔线或时钟主体调整位置。灵动岛固定在主屏工作区顶部。右键灵动岛和时钟可以关闭。
- **图标隐藏** 在「桌面美化」第三排左侧开启。双击桌面空白处切换图标显示，第二次按下时触发。双击快捷方式、窗口和 Dock 不触发。关闭开关或正常退出时恢复由本程序隐藏的图标。功能依赖 Windows 资源管理器，用其他桌面整理工具接管图标时可能无法识别。
- **切换壁纸** Immersion 在桌面图标下方使用一个不透明窗口，换图和换视频时复用同一个窗口。原来的动态壁纸可以继续在背后播放。点击「停止壁纸」或退出 Immersion 后，原来的桌面会重新露出。程序不会退出其他壁纸软件，也不会修改 Windows 保存的壁纸设置。
- **星光特效** 在「桌面美化」里点击开关，当前内置壁纸立即显示或隐藏星光，无需重新应用壁纸。偏好设置里可以实时预览桌面效果，保存后保留，取消时还原。特效保留 88 颗星点和原来的流星轨迹，每秒最多更新约 60 次。暂停预览或离开首页时，桌面壁纸仍独立播放。本地图片和视频不叠加星光。
- 收藏、文件路径和偏好保存在程序旁的 `ImmersionData`，请勿上传这个目录。

![桌面美化](assets/1226_Tab3_v13.png)

## 偏好设置

点击右上角齿轮，可在居中的磨砂面板里检查更新，或调整「星光特效」和「登录时启动」。点「保存」应用设置。按 Esc、点面板外或右上角 × 都会放弃本次修改。

![偏好设置](assets/1226_Preferences_v13.png)

## 登录时启动与系统托盘

默认关闭。请先将程序解压到固定、可写的文件夹。点右上角齿轮，开启「登录时启动」并保存。沉浸优先为当前用户创建以 `Immersion V13` 开头的 Windows 登录任务，不设置延迟，不要求管理员权限。在系统不允许创建任务时，改用当前用户的普通启动项。关闭开关并保存即可移除。移动程序或换目录前，请先关闭该开关。

- 开启后会记住正在使用的壁纸、Dock、灵动岛、桌面时钟、图标隐藏功能和任务栏显示方式。退出后再次运行会恢复这些设置。只恢复双击图标的开关，桌面图标本身保持可见。TranslucentTB 的登录启动由它自己管理。
- 登录时并行核对自启设置、准备 Dock 和解码上次使用的静态壁纸。导入的壁纸也会在桌面就绪时尝试恢复，无需等到任务栏出现。时钟、灵动岛和任务栏等按保存的设置恢复。打开主窗口时才加载首页。实际耗时取决于系统负载和桌面就绪时间。旧版用户可关闭再开启此选项以切换到新的登录任务。
- 开启后，点主窗口右上角 × 收起到托盘。点任务栏右侧的沉浸图标打开窗口，图标可能在小箭头里。任务栏全部隐藏时，可以再次运行同一份程序打开主窗口。右键托盘图标选择「退出沉浸」可停止本次运行，保留下次登录的设置。
- 关闭「登录时启动」后，主窗口右上角 × 恢复为直接退出。

## 任务栏美化

![任务栏设置](assets/1226_Taskbar_v13.png)

进入「桌面美化」，点击第二排中间的「任务栏美化」。打开后默认不改变系统任务栏。透明开关和显示方式分别设置。点击 ×、面板外或按 Esc 可以收起面板，设置仍然生效。

- **任务栏透明** 由微软商店版 TranslucentTB 提供。打开开关会启动它，关闭开关会请求它正常退出并恢复 Windows 默认背景，即使你是从其他地方打开的。关闭透明不会改变任务栏的显示方式。图标和文字由 Windows 原生绘制。
- **始终显示** 结束 Immersion 的隐藏操作，恢复任务栏原有显示状态。Dock 默认停在任务栏上方，Windows 自带自动隐藏开启时也会预留任务栏高度。
- **自动隐藏** 鼠标触底时呼出任务栏。离开后约 150 毫秒尝试收回。移回任务栏会取消计时，操作菜单或拖动时可能停留更久。Dock 留在屏幕底边。
- **全部隐藏** Dock 固定在主屏底边，触碰屏幕底边也不会唤出任务栏。用 Alt + Tab 切回沉浸可重新选择显示方式。透明设置不随显示方式改变。

在两种隐藏模式中，拖动 Dock 后仍会贴着屏幕底边。自动隐藏的任务栏弹出时，Dock 保持显示和原有位置，重叠处优先点击任务栏。透明背景可透出后方的 Dock。收起任务栏后，原位置恢复点击 Dock。

未安装时点击「请到微软商店下载」，从 [Microsoft Store](https://apps.microsoft.com/detail/9PF4KZ2VN4W9) 安装独立应用 TranslucentTB。安装后会自动显示开关。首次启动时请按提示完成设置。想要全透明，在托盘菜单中选「在桌面时 → 透明」。最大化窗口等状态可单独设置。开关反映应用的实际运行状态。退出 Immersion 不会连带关闭 TranslucentTB。

「任务栏美化」打开时，每秒检查本机安装和运行状态。已安装时会向微软商店目录查询该产品在当前系统地区的版本，每 5 分钟复查，关闭面板后停止。请求包含产品编号、地区和语言，不上传本机版本或桌面内容。发现更高版本时点击「去更新」打开商店，能否更新以商店实际提供为准。查询失败不影响开关，也不会自动安装或修改第三方配置。

「自动隐藏」和「全部隐藏」会临时启用系统任务栏自动隐藏，让 Windows 将桌面延伸到底边。启用桌面自动排列时，空间足够就会按原间距补上下一排，保留图标名称。任务栏临时弹出时覆盖在图标前面，桌面图标和 Dock 保持原位。沉浸不会改写快捷方式、图标坐标、网格对齐或排列偏好。

切回「始终显示」或正常退出时，沉浸会恢复原有任务栏设置。任务栏由同一可执行文件的临时辅助进程管理，主程序意外退出时也会尝试恢复。不要同时强制结束两个进程，否则 Windows 可能保留自动隐藏。自测使用模拟输入，不改变实际任务栏。

实现参考 [Microsoft 桌面窗口合成接口](https://learn.microsoft.com/en-us/windows/win32/dwm/setwindowcompositionattribute) 和 [TranslucentTB 的任务栏兼容处理](https://github.com/TranslucentTB/TranslucentTB/blob/release/TranslucentTB/taskbar/taskbarattributeworker.cpp)。

## 灵动岛和桌面时钟

![模拟播放信息和时钟](assets/1226_Widgets_v13.png)

![灵动岛收起和展开，使用模拟信息](assets/1226_Island_v13.png)

打开「桌面美化 → 灵动岛」。主屏工作区顶部中央会留一小截磨砂圆边，高约 9 个逻辑像素。收起时仅露出圆弧形下沿。鼠标靠近顶部时灵动岛向下展开，停留期间保持展开，移开约 1 秒后向上收回。开始播放或切换播放来源时会短暂展开约 2.4 秒。右键可关闭。

优先显示 Windows 报告的播放中媒体，支持浏览器、音乐播放器和视频应用提供的封面、曲名、歌手和进度。多个来源同时播放时优先使用系统当前会话。没有播放中的媒体会话时，程序会检查 Windows 各输出设备上的音频会话和音量峰值，不录音。仅有音频活动时显示应用名，系统提示音和短促声音可能无法识别。若没有可用信息，靠近时显示「等待播放」。灵动岛不播放音乐，也不修改音量。

- 实时歌词需要网易云的桌面歌词窗口已显示，而且该版本能通过 Windows 辅助功能提供文本。自绘歌词窗口可能无法读取。
- 有播放进度时，可把自己的 UTF-8 格式 LRC 文件拖到灵动岛上，切歌后解除关联。也可以把文件放到程序旁的 ImmersionData/Lyrics 目录，按「歌手 - 歌名.lrc」或「歌名.lrc」命名，切到对应的歌时自动载入。文件大小上限为 1 MB。无需联网，程序不下载歌曲或歌词。
- 桌面时钟在普通应用窗口后方显示，可拖动位置，右键关闭。时钟使用 400 × 190 的圆角卡片，按系统本地时间显示日期、星期和时分秒。两个组件用内置壁纸的模糊层、细颗粒和渐变边缘模拟磨砂玻璃。

## 使用启动栏

在「桌面美化」点击「Dock 启动栏」打开或关闭。启动栏沿用原来的玻璃外框，左侧仅保留重新绘制的火箭和 Windows 标志。

![两个常驻入口](assets/1226_Bar2_v13.png)

- 点击火箭打开磨砂玻璃启动台。点击旁边的 Windows 标志，直接呼出与任务栏开始按钮相同的系统「开始」菜单。
- 分隔线右侧只显示有窗口的运行中应用，每半秒检查一次。最小化窗口保留，隐藏到托盘或退出后移除。点击图标可切换到对应的窗口。应用多时可以滚轮翻页。
- 同一程序的普通窗口按可执行文件路径合并，点击时选择最近处于前台的窗口。共享宿主或无法获取路径的应用可能显示多个图标。窗口清单仅在内存中使用。
- 鼠标悬停时，中心图标放大并上浮，左右图标和倒影一起让开。移开鼠标后平滑归位。下图使用模拟应用图标。

![悬停让位](assets/1226_Bar1_v13.png)

## 火箭启动台

![模拟桌面项目](assets/1226_Launchpad_v13.png)

- V13 从火箭图标的实际位置展开，约 0.36 秒到位，关闭时用约 0.29 秒缩回。连续点火箭时会从当前大小反向播放。
- 每次翻页用约 0.38 秒。图标横向滑动，到位时轻轻回弹。磨砂外框、搜索栏和页码位置保持不动。
- 每次打开时重新读取个人桌面和公共桌面顶层的快捷方式，包括 .lnk、.url 和 .appref-ms。原文件不会移动。图标在后台加载，无法获取图标时显示名称首字。
- 每页 7 列、3 行。滚轮、底部箭头和 Page Up / Page Down 都能翻页。输入名称搜索所有页面，按回车打开当前页第一项，或点击指定图标。
- 点加号可以手动添加其他本地程序和快捷方式。右键可移出手动添加的项目。按 Esc、点击面板外或再点一次火箭可以关闭启动台。
- 启动台的磨砂效果使用内置壁纸模糊层、静态颗粒和柔化边缘。图中使用模拟项目，不包含个人桌面数据。

![精选壁纸](assets/1226_Tab2_v13.png)

## 开源许可和摄影作品来源

本项目代码、原创桌面图标和原创壁纸采用 [MIT 许可证](LICENSE)。下列四张摄影作品单独遵循各自的许可。分发包含照片的程序时，请一并保留作者、原始页面和许可信息。

以下四张照片以原始 JPG 随程序分发。应用按窗口比例显示，不改写原图。每张照片的许可分别列在下方。

| 内置壁纸 | 摄影及原始页面 | 许可 |
| --- | --- | --- |
| 雪山落日 | [Jacob W. Frank，NPS](<https://commons.wikimedia.org/wiki/File:Sunset,_a_few_days_after_the_summer_solstice_(2d62661a-1dd8-b71c-0790-dd8232799f5c).jpg>) | 公有领域 |
| 挪威极光 | [Johannes Groll](<https://commons.wikimedia.org/wiki/File:Lofoten,_Norway_(Unsplash).jpg>) | [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| 纳米比亚沙丘 | [Diego Delso](<https://commons.wikimedia.org/wiki/File:Sossusvlei,_Namibia,_2018-08-06,_DD_040.jpg>) · [delso.photo](https://www.delso.photo/) | [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) |
| 老挝云海 | [Basile Morin](<https://commons.wikimedia.org/wiki/File:Karst_peaks_with_sea_of_clouds_at_sunrise,_South_view_from_the_top_of_Mount_Nam_Xay,_Vang_Vieng,_Laos.jpg>) | [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) |

## 开发和自测

构建脚本使用 Windows 自带的 .NET Framework C# 编译器，无需安装 Python 或下载素材。应用图标从 `assets/1226_DesktopIcon_v13.ico` 嵌入，绘图源码在 `tools/1226_DesktopIcon_v13.cs`。

在空目录运行离线自测，检查退出码与生成的截图。可追加本地短视频的绝对路径做循环测试。

```powershell
$test = Join-Path $PWD "dist\test-$([guid]::NewGuid())"
$p = Start-Process .\dist\1226_Immersion_v13.exe -ArgumentList ('--self-test "' + $test + '"') -Wait -PassThru
$p.ExitCode
```

`src` 包含界面、媒体播放、桌面组件及入口和自测代码。可选的 `tools/1226_scenes_v13.py` 使用 Python、NumPy 和 Pillow 从零生成八张壁纸，重新运行会覆盖同名 JPG。

## V13 视觉检查

首页已移除底部速览栏，保留全部壁纸。顶部导航和桌面美化卡片共用首页的模糊取样、半透明色层和静态细颗粒。外缘向内逐渐淡化。导航滑块用约 1 秒移动，文字独立绘制。

DeepSeek Harness 协助编写了快捷方式识别、悬停曲线和动画测试，并提供了翻页回弹和 LRC 解析的参考实现。自测使用程序创建的测试窗口、模拟图标和模拟任务栏，覆盖窗口识别、搜索、首页轮播和暂停、歌词时间匹配、图标让位、启动台开合、连续翻页和中途反向操作。另测顶部圆边、悬停、离开延迟、反向展开和模拟播放来源。自测目录中的 `1226_motion_v13.csv` 记录启动台的缩放比例和位移采样。

设计参考包括 [Microsoft Acrylic](https://learn.microsoft.com/en-us/windows/apps/design/style/acrylic) 和 [Pilkington Optifloat Opal](https://www.pilkington.com/en/gbl/architectural-and-technical-glass/product-categories/decoration/pilkington-optifloat-opal)。

可选的 `python tools/1226_frost_test_v13.py` 用 NumPy 和 Pillow 测量默认首页截图右侧无字区的亮度变化。检测函数由 DeepSeek Harness 协助编写，适用范围为 1280 × 720、首张壁纸的渲染图。检查阈值仅用于本项目视觉回归。

## 当前限制

玻璃效果使用当前内置壁纸的模糊图层。本地媒体预览使用默认背景。导航滑块用约 1 秒完成移动。V13 可单独运行，不自动读取其他版本的收藏。

内置动态效果是程序绘制的星光和流星。桌面挂载依赖 Explorer 的窗口结构。Immersion 会检查桌面图标下方的窗口顺序，在同一桌面容器内恢复壁纸位置。其他软件若使用独立置顶窗口或持续抢占层级，仍可能发生冲突。仅试界面时请留在预览模式。未接入在线壁纸商店和账号功能。

桌面窗口实现参考 [Microsoft 的分层窗口说明](https://learn.microsoft.com/en-us/windows/win32/winmsg/window-features) 和 [Windows 11 桌面层级变化讨论](https://github.com/lively-community/lively/issues/2074)。

音频设备接口可对照 [Microsoft Windows SDK 的 MMDevice 定义](https://github.com/microsoft/win32metadata/blob/main/generation/WinSDK/RecompiledIdlHeaders/um/mmdeviceapi.h)。

## English

Immersion is a Windows desktop customization app built with C# and WPF. Run `1226_build_v13.ps1` on x64 Windows with .NET Framework 4.8 and open the executable in `dist`. Opening the main window for the first time creates a desktop shortcut. Sign-in startup is opt-in. Keep the local `ImmersionData` folder private. The four credited photographs retain their own licenses.
