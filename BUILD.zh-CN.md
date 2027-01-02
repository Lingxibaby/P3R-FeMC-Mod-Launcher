# P3R-FeMC Mod Launcher 2.6.2 · 编译与测试

语言选择位于首页顶栏，偏好保存在 %LOCALAPPDATA%\FeMCLauncher\language.txt。首次启动时根据 Windows 显示语言选择简体中文、日文或英文。其余语言默认使用英文。只翻译显示名称、分类和帮助文字，配置键和枚举值保留原文。

首页右上角及「设置与工具」内均可打开「关于」，查看免费声明、制作署名和反馈邮箱。点击「复制邮箱」只复制地址，不发送邮件。

Windows x64，Steam 版 Persona 3 Reload（2161700）。启动器用 .NET Framework 4.8 和 WPF 编写，FeMC.Host 使用 .NET 9 x64。MOD 版本、组件与程序版本互相独立。

## 编译

在 Windows PowerShell 或 PowerShell 7 中进入源码目录，使用系统的 Framework64 csc.exe 构建。发布源码已包含 Core.zip 及其逐文件校验清单。程序无需另装 Reloaded-II。

- 执行 `.\Build.ps1 -Online` 生成小型联网版本。首次使用时按固定的 HTTPS 地址和 SHA-256 获取 FeMC 及依赖。
- 联网版首次安装下载官方 FeMC 2.8.1 完整包和 22 个依赖。源码包不包含这些资源。
- 可选的整合版构建需要另备本地重新打包的 FeMC 2.8.1 文件（902,975,778 字节，SHA-256 为 `40e3db52cbe284d105513b5e3918ab19f3e73bae3f3f33dc073c61da20fde24b`）和 deps.json 记录的 22 个依赖包。官方 2.8.1 下载包为 907,336,687 字节，两者校验值不同。依赖文件按 ModId + .7z 命名。

```powershell
.\Build.ps1 -Mod 'C:\Packages\Femc_Project2.8.1-local.7z' -Deps 'C:\Packages\deps'
```

默认输出为 out\哈姆子mod启动器.exe。传入 -OutputDir 可修改输出目录。7za.exe 取自 https://github.com/ip7z/7zip/releases/download/26.06/7z2606-extra.7z 的 x64 版。

## 单独重建加载模块

仅修改 Host.cs 或加载核心时需要此步骤。使用 PowerShell 7、.NET 9 x64 运行时，以及 https://github.com/Reloaded-Project/Reloaded-II/releases/download/1.32.0/Release.zip 并执行以下命令。

```powershell
.\Build-Core.ps1 -Release 'C:\Packages\Release.zip'
```

脚本校验官方发行包，然后仅取 x64 加载核心、所需程序集及原始许可文件。使用 PowerShell 7 自带的 Roslyn 编译 Host.cs，生成 Core.zip 和 CoreFiles.json。核心不含 Reloaded-II.exe、Reloaded-II32.exe 或 Reloaded-II.dll。

## 结构

- Host.cs 通过 Reloaded.Mod.Launcher.Lib 的 ApplicationLauncher.FromApplicationConfig 读取独立配置，仅接受指定的 P3R 游戏和 23 项组件。游戏路径、组件和依赖顺序检查通过后，--play 模式才会请求启动。--check 模式在创建启动对象后返回。
- Installer.cs 将加载模块放入 %LOCALAPPDATA%\FeMCLauncher\Core，逐个核对 SHA-256。全新安装使用 Profile，已有 1.0 安装时复用 R2\Mods 和 R2\User。游戏配置独立放在 Config\Apps。MOD 更新时先核验再切换，保留上一版。ModConfig.json 解析后按 ID、版本和依赖核验，允许加载库重写格式。对 UE4SS-settings.ini 的检查允许用户设置变化。
- Game.cs 验证游戏目录，并通过 SteamLocator.cs 查找安装。FeMC 模式临时切换加载库要求的共享配置，并在退出时恢复。原版模式直接使用 Steam 启动游戏。
- Packages.cs 通过官方 GitHub Releases 查询正式版，校验完整包、版本、大小与 SHA-256。新增未支持依赖时保留已有版本。
- Runtimes.cs 检测 .NET 9 桌面运行时及 Visual C++ v14 x64，下载安装前验证微软签名。
- UI.cs、UpdateView.cs 与 Main.xaml 实现主界面和更新流程。Tests.cs 为单独测试入口，构建时可传 -Test。完整版可用 --prepare 做预检，不启动游戏，也不安装系统运行库。
- 代码与项目素材的许可和来源见 Credits.txt、License.txt、7-Zip-License.txt、Core.zip 内的 LICENSE.txt 及 deps.json。

## 游戏位置

运行时仅支持本机磁盘上的 Steam 版 P3R。LocationView.cs 在窗口载入和点击「启动 FeMC」时异步核实已有位置。首次打开或上次路径失效时，SteamLocator.cs 从 Steam 注册表项、默认客户端目录以及 steamapps 和 config 中的新旧版 libraryfolders.vdf 枚举游戏库。优先解析 appmanifest_2161700.acf 中的安装目录，然后检查 Windows 卸载项、本机库的默认 P3R 目录以及有盘符的固定或移动磁盘上的常见 Steam 库。不会遍历用户目录或递归搜索磁盘，不读网络共享。检测超时 12 秒后恢复界面操作。没有有效安装时保留「手动选择」。

候选项必须指向 P3R\Binaries\Win64\P3R.exe，并且该文件、Content\Paks\global.utoc 和至少一个 .pak 均非空。这些检查用于判断目录结构，无法证明游戏文件完整性。检测成功后记入独立数据目录中的 game.txt。主动点击「自动检测」会跳过有效缓存重新查询。若当前选择也有效且新路径不同，需确认后再切换。位置变更不改动游戏目录或 MOD 选项。启动配置由原有 Prepare 步骤写入。

编译测试版后可用 `out\LauncherTest.exe location <独立测试目录>` 验证定位策略。请先在空目录内新建名为 fixtures-only 的空文件。测试使用模拟目录，不调用真实 Steam。实际界面测试通过 PowerShell 7 运行 `./tools/TestUi250.ps1 -Exe './out/哈姆子mod启动器.exe'`，需要本机已安装可检测的 Steam 游戏。该脚本在 evidence\v250 下创建隔离配置及截图，验证旧路径修复、手动重扫与确认切换、两版画廊和 MOD 选项，不启动游戏。发布版主程序文件名可自行修改，GitHub 发行版使用 `P3R-FeMC-Mod-Launcher.exe`。

## 更新中心

Updates.cs 枚举 FeMC、22 个依赖和 x64 加载核心。本地版本来自每个 ModConfig.json 和 Reloaded.Mod.Loader.dll 产品版本。全新安装时显示内置基线。依赖按内置清单映射到 19 个 GitHub 仓库及 GameBanana 593280。一个仓库只查一次，逐项匹配完整包文件名，排除差分包和其他组件，核心要求正式版 Release.zip。GitHub 依赖在正式接口提供 SHA-256 校验值时支持在更新中心单独或批量更新，GameBanana 依赖通过接口提供的文件大小和 MD5 校验后更新；更新前校验包内结构、依赖关系和加载顺序，并将原版本备份到 DepBackups 以供在更新中心回退，启动游戏时自动保留已验证的高版本依赖（重新安装会恢复内置基线）。GitHub 接口限流时可从同项目正式发布页核对完整包名称，仅凭文件名不能安装。内置了 FeMC 2.8.1 的官方包地址、长度和 SHA-256，若接口限流，仅在正式标签、文件名和发布页所载校验值均符合内置记录时才提供该版安装选项。加载核心和依赖均可单独或批量更新。用户确认后，先校验完整包，再分组件安装。个别组件失败时继续处理其他组件并报告失败清单。GitHub 接口受限时读取同一官方标签的附件区，只匹配同一行的完整包及校验值。未知文件无可靠校验值时不会安装。

### 核心升级与回退

CoreUpdate.cs 使用 CoreFiles.json 中的 43 项作为文件范围。FeMC.Host.dll 来自启动器，运行时配置必须兼容，不启动第三方安装器。1.32.1 的更新文件来自官方 Release.zip（SHA-256 为 2f285607c44b7e7b05bdaf4e6799ff95b26358ea8e5492b428b59e23e81546c4）。在根目录运行 `./tools/BuildCorePatch.ps1 -Release <1.32.1 的 Release.zip>` 可重新生成 Core-1.32.1.zip 和 CoreFiles-1.32.1.json。修改 Host.cs 后先重建基线，再重建补丁。其他版本需要经过发布源、完整包散列、运行时、文件和产品版本校验。

更新在 CorePending 中准备，通过后切换到 Core 并保留 CorePrevious。中断时通过 CoreSwap 恢复。启动时优先检查当前版本清单。旧版启动器不识别此清单，更新后请持续使用 2.6.2 或更高版本。

默认在打开启动器时异步查询，可从更新中心关闭。非主模组的成功查询以 ID、来源、版本和 UTC 时间缓存 1 小时，不从缓存解析下载链接；若缓存记录显示某依赖存在新版，则会跳过该依赖缓存实时拉取校验信息。手动重新检查会跳过缓存。请求失败按组件显示，最多并行访问 5 个来源，每轮后台检查限时 50 秒，游戏启动不等待它结束。

测试入口使用 `Build.ps1 -Test -Online`。执行 `out\LauncherTest.exe fixtures <测试目录>` 时应以含 evidence\v21\fixtures 的源码目录为当前目录。<测试目录> 须为新建的独立目录，内含空文件 fixtures-only。模式 scan 使用本机的 ModConfig 和加载库查询当前发行版，只将缓存和测试日志写入测试目录。测试源码和更新中心离线样本随源码提供。

## MOD 选项

主界面右上角的 MOD 选项打开内嵌的设置页面。ModOptions.cs 构造列表、分类、搜索、开关、枚举、颜色和文本控件。ModSettings.cs 根据本机 ModId 和 ModVersion 选择 mod-options.json 中的字段表。FeMC 2.8.1 支持 765 项，2.7.0 支持 764 项。22 个固定版本依赖包含 100 个字段，其中 3 个库没有独立配置。

当前安装与全新安装分别使用 R2 或 Profile 下的 User\Mods\<ModId>。UE.Toolkit.Reloaded 使用 Config_p3r.exe.json，其他可配置组件使用 Config.json。只提交更改字段，不把其他字段改成新默认值。枚举使用成员名，颜色使用独立 R、G、B、A 字节。已有文件先逐字节备份到 OptionsBackup，再通过同目录临时文件替换。若批量保存中途出现异常，程序会尝试恢复已提交的文件。检测到版本、配置变化或游戏占用时停止写入。

启动器按版本选择配置表，不执行 MOD 代码来生成控件。未知版本保留原配置，选项页只显示提示。更换版本前检测新版本是否认识已保存的枚举。加入新版需要按相应 DLL 的实际属性、枚举和默认值更新表并重新测试。公开字段有可能仅供开发调试、其他游戏或后续版本使用。

程序构建直接使用已生成的 mod-options.json。需要复现字段表时，在源码目录执行 `python tools/build-options22.py`。原始字段清单保留在 evidence/v22 供比对，来源为相应本地 MOD 的配置元数据与 FeMC 源码。运行 `out\LauncherTest.exe options <独立目录>` 测试两版配置、全部字段往返、无效输入、外部编辑保护、版本兼容与备份恢复。目录应为仅含 fixtures-only 标记文件的新测试目录，避免与 fixtures 测试共用目录。

## 人物外观画廊

Gallery.cs 在 FeMC 的十个人物外观字段旁显示当前缩略图。点击缩略图可预览候选项，预览选择和选项页的待保存值彼此独立。选用后仍需在选项页按「保存设置」。两套 FeMC 版本的选项表原样保留，2.7.0 的 Kaia 使用独立缩略图。作者名称沿用 MOD 的枚举显示名。没有随 MOD 提供原版对照图时，仅展示开启后的效果。

Portraits.zip 内嵌 117 组大小图，共 234 个 PNG 条目。它们按设置键和枚举值匹配。以 .alt 区分总攻击与京都旅行的第二张图，以 .270 区分旧版 Kaia。仅对可见的选项分类读取缩略图，放大时再读取对应大图。运行时无需另装解码器，无需联网、运行游戏或重新解压 FeMC。画廊使用本地 MOD 素材的静态视图，动画、着色器、实际服装与游戏内其他状态不在预览范围内。

日常编译直接使用附带的 Portraits.zip。只有需要重新制作预览包时才执行下列步骤。

1. 在 Windows 的 PowerShell 7.6 和 .NET 10 环境准备 FeMC 2.8.1 和 2.7.0 的已解压目录。工具仅读取用户提供的本地数据。目录映射见 evidence/v23/audit/map.json。
2. 从 [NuGet 的 AssetRipper.TextureDecoder 2.7.0](https://www.nuget.org/packages/AssetRipper.TextureDecoder/2.7.0) 取得 MIT 许可的构建工具，将包内 lib/net10.0/AssetRipper.TextureDecoder.dll 放在 evidence/v23/codec/lib/net10.0。原始 nupkg 的 SHA-256 为 E5EB46E178A4006B5A18942617EDD88E3A58085796D30C356DE8B0C46B860FED。该工具不打包进启动器。
3. 运行 evidence/v23/kyoto/Read-KyotoFrames.ps1，传入 -ModFolder 指定 2.8.1 目录并以 -Ffmpeg 指定支持 USM 的 FFmpeg 可执行文件。只读取视频静帧。
4. 在源码根目录运行 `./tools/BuildPreviews23.ps1 -Current '<2.8.1 的 2d 目录>' -Earlier '<2.7.0 的 2d 目录>' -Output ./Portraits.zip`。ReadTexture23.cs 负责读取图层、贴图和头像图集所需的原始像素。编译前检查包内 234 个条目完整。
