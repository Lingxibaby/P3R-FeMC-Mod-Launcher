# P3R-FeMC Mod Launcher

[Download for Windows x64 · 下载启动器](https://github.com/Lingxibaby/P3R-FeMC-Mod-Launcher/releases/latest/download/P3R-FeMC-Mod-Launcher.exe)   ·   [Releases · 版本记录](https://github.com/Lingxibaby/P3R-FeMC-Mod-Launcher/releases)   ·   [简体中文](#简体中文)   ·   [English](#english)

A free, unofficial launcher for the [FeMC Reloaded Project](https://github.com/MadMax1960/Femc-Reloaded-Project) on the Steam edition of *Persona 3 Reload*. Choose a portrait, adjust your mods, and launch the game from one window.

《女神异闻录 3 Reload》Steam 版的免费非官方女主角 MOD 启动器。在同一个窗口预览哈姆子的立绘、调整 MOD 选项，选好后就能启动游戏。

![P3R-FeMC Mod Launcher in English](docs/en-US.png)

## English

**New in v2.6.2** · Install or roll back the Reloaded-II loader from the Update center. The 1.32.1 loader update works offline. Fresh installations download FeMC 2.8.1 and 22 dependencies, including Hooks 1.16.4 and EventFramework 1.3.1.

### First launch

1. Install *Persona 3 Reload* on Steam and sign in. Close the game and any previous launcher before switching versions.
2. Download **[P3R-FeMC-Mod-Launcher.exe](https://github.com/Lingxibaby/P3R-FeMC-Mod-Launcher/releases/latest/download/P3R-FeMC-Mod-Launcher.exe)**. Run the EXE directly on 64-bit Windows. The source archives are for developers.
3. Select **English**, **日本語** or **简体中文** in the top bar. The launcher remembers the choice. This changes the launcher interface only.
4. Check the detected game path. If needed, click **Browse** and select `P3R\Binaries\Win64\P3R.exe`.
5. Click **Launch FeMC**. The first run needs internet access to download the mod and missing dependencies. Windows may prompt you to install Microsoft runtimes. Leave the launcher running until the game closes.

### Make it yours

- In **Mod settings → Appearance**, click a thumbnail to browse art and compare alternatives. Select **Use style**, then **Save**. Your choices apply on the next FeMC launch.
- **Updates** checks FeMC, 22 dependencies and the loader. Choose **View update** to install one component or use the batch button to update the loader and dependencies. The launcher verifies each package and keeps the previous installed version for rollback. If verification data is missing, try checking again later.
- **Settings & tools** offers repair, rollback when a backup exists, and access to the logs and data folder. **Base game** starts through Steam without FeMC. Other mods installed separately may still load.

![Appearance options and artwork](docs/en-US-gallery.png)

### Requirements and data

Windows x64 with .NET Framework 4.8 and a licensed Steam copy of the game. The launcher includes Reloaded-II 1.32.0 and the optional 1.32.1 loader update. You do not need to install or open its manager. The game and the full FeMC archive are not in the release EXE.

Settings, downloads and logs live in `%LOCALAPPDATA%\FeMCLauncher`. While playing with FeMC, the launcher temporarily switches the shared Reloaded-II configuration and restores it when the game exits. Avoid running another Reloaded-II session at the same time. Automatic update checks can be turned off in **Updates**.

<details>
<summary>日本語の画面を見る</summary>

![日本語のホーム画面](docs/ja-JP.png)
![日本語の MOD 設定](docs/ja-JP-mods.png)

</details>

## 简体中文

**v2.6.2 更新** · 可在更新中心安装和回退 Reloaded-II 加载核心。1.32.1 核心更新可离线安装。首次安装会下载 FeMC 2.8.1 和 22 个依赖，其中包括 Hooks 1.16.4 和 EventFramework 1.3.1。

### 开始使用

1. 请先安装并登录正版 Steam 版《女神异闻录 3 Reload》。更新启动器前，先退出游戏和旧版启动器。
2. 下载 **[P3R-FeMC-Mod-Launcher.exe](https://github.com/Lingxibaby/P3R-FeMC-Mod-Launcher/releases/latest/download/P3R-FeMC-Mod-Launcher.exe)**，在 64 位 Windows 上双击运行。普通玩家只需这一个文件。
3. 在首页顶栏选择 **简体中文、English 或 日本語**。切换立即生效，下次打开会记住选择。游戏本身的语言保持不变。
4. 核对自动检测到的游戏位置。如有需要，点「手动选择」，选中游戏目录里的 `P3R\Binaries\Win64\P3R.exe`。
5. 点「启动 FeMC」。首次使用需要联网下载主 MOD 和缺少的依赖。系统可能提示安装微软运行库。游戏期间请保持启动器运行。

![简体中文首页](docs/zh-CN.png)

### 常用功能

- 打开「MOD 选项」中的「人物外观」，点击缩略图即可比较立绘。点「选用这款」后再点「保存设置」，下次启动 FeMC 时生效。
- 「检查更新」会核对 FeMC、22 个依赖和加载核心。点「查看更新」可单独安装，底部按钮可批量更新依赖和核心。更新前会校验文件并保留原有版本，安装完成后可点「回退版本」。如果缺少校验信息，请稍后重新检查。
- 「设置与工具」可以重新安装、在有备份时回退版本、查看日志或打开数据目录。「启动原版」会跳过 FeMC，另行安装的其他 MOD 仍可能生效。

![人物外观与选项](docs/zh-CN-mods.png)

### 环境与数据

需要 Windows x64、.NET Framework 4.8 和已购买的 Steam 版游戏。启动器提供 Reloaded-II 1.32.0 加载核心和 1.32.1 离线更新，无需另装或打开管理器。GitHub 发行版为联网版，不含游戏本体和完整的 FeMC 压缩包。

设置、下载和日志保存在 `%LOCALAPPDATA%\FeMCLauncher`。使用 FeMC 启动时会临时切换 Reloaded-II 的共享配置，游戏结束后还原。请避免同时运行另一个 Reloaded-II 实例。可在「更新中心」关闭启动时自动检查更新。

## Feedback · 问题反馈

[Report an issue · 提交问题](https://github.com/Lingxibaby/P3R-FeMC-Mod-Launcher/issues) · **yz225568@qq.com**

Please include the launcher and FeMC versions and steps to reproduce. Remove personal paths from logs before sharing.

请附上启动器版本、FeMC 版本和复现步骤。分享日志前请隐去个人路径。

## Build · 构建

On 64-bit Windows, run `.\Build.ps1 -Online` from the repository root with PowerShell. The output is `out\哈姆子mod启动器.exe`. The release uses the same build with an English filename. [Build and testing notes · 中文编译与测试说明](BUILD.zh-CN.md)

## Credits · 致谢

- [Femc Reloaded Team](https://github.com/MadMax1960/Femc-Reloaded-Project) — FeMC mod, banner and artwork. The banner is cropped and the preview gallery uses resized artwork and stills. [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/)
- [Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II/tree/1.32.0) · [7-Zip](https://github.com/ip7z/7zip/tree/26.06) · [Dependencies](deps.json)
- [Launcher code — GPL-3.0](License.txt) · [Third-party notices](Credits.txt) · [7-Zip license](7-Zip-License.txt)

*Persona 3 Reload* © ATLUS. © SEGA. This fan project is independent of ATLUS, SEGA and the FeMC team.

本启动器由爱好者独立制作，与 ATLUS、SEGA 和 FeMC 团队均无隶属关系。
