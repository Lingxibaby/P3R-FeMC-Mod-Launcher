// SPDX-License-Identifier: GPL-3.0-only
// FeMC's .NET 9 entry point. Only accepts the managed Persona 3 Reload profile.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using Reloaded.Mod.Loader.IO;
using Reloaded.Mod.Loader.IO.Config;
using Reloaded.Mod.Launcher.Lib.Utility;
using Services = Reloaded.Mod.Launcher.Lib.IoC;

internal static class FemcHost
{
    static void Require(bool ok, string message) {
        if (!ok) throw new InvalidDataException(message);
    }
    static bool Same(string a, string b) {
        return String.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
    }
    [STAThread]
    static int Main(string[] args) {
        Console.OutputEncoding = new UTF8Encoding(false);
        try {
            Require(Environment.Is64BitProcess && args.Length == 1 &&
                (args[0] == "--check" || args[0] == "--play"), "未知的运行模式。");
            var folder = AppContext.BaseDirectory;
            var root = Directory.GetParent(Path.TrimEndingDirectorySeparator(folder)).FullName;
            var data = File.Exists(Path.Combine(root, "Profile", "profile-v2.flag")) ? "Profile" : "R2";
            var apps = Path.Combine(root, "Config", "Apps");
            var mods = Path.Combine(root, data, "Mods");
            var cfg = Services.Get<LoaderConfig>();
            Require(Same(cfg.LauncherPath, Assembly.GetExecutingAssembly().Location)
                && Same(cfg.GetApplicationConfigDirectory(), apps)
                && Same(cfg.GetModConfigDirectory(), mods)
                && Same(cfg.GetModUserConfigDirectory(), Path.Combine(root,data,"User","Mods")),
                "独立配置未生效，请检查加载目录。");
            Require(Same(cfg.LoaderPath64, Paths.GetLoaderPath64(folder)) &&
                Same(cfg.Bootstrapper64Path, Paths.GetBootstrapperPath64(folder)) &&
                File.Exists(cfg.Bootstrapper64Path) && File.Exists(cfg.LoaderPath64), "缺少 64 位加载组件。");
            var profile = ApplicationConfig.GetAllApplications(apps, CancellationToken.None).Single(
                r => r.Config.AppId == "p3r.exe");
            var game = ApplicationConfig.GetAbsoluteAppLocation(profile);
            var dir = Path.GetDirectoryName(game);
            Require(File.Exists(game) && String.Equals(Path.GetFileName(game), "P3R.exe",StringComparison.OrdinalIgnoreCase)
                && Same(profile.Config.WorkingDirectory, dir) && string.IsNullOrEmpty(profile.Config.AppArguments)
                && File.Exists(Path.GetFullPath(Path.Combine(dir,@"..\..\Content\Paks\global.utoc"))),
                "没有找到有效的 Steam 版游戏目录。");
            var list = ModConfig.GetAllMods(mods, CancellationToken.None);
            var entries = ApplicationConfig.GetAllMods(profile.Config,list).Where(e => e.Enabled).ToArray();
            Require(entries.Length == profile.Config.EnabledMods.Length &&
                entries.Length == 23 && entries.Last().Generic.Config.ModId == "p3rpc.femc",
                "FeMC 或前置组件未启用。");
            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries) {
                var mod = entry.Generic.Config;
                Require((mod.ModDependencies ?? Array.Empty<string>()).All(seen.Contains) && seen.Add(mod.ModId),
                        "加载顺序异常 · " + mod.ModId);
            }
            var launch = ApplicationLauncher.FromApplicationConfig(profile);
            Console.WriteLine($"FeMC.Host / .NET {Environment.Version} / {entries.Length} enabled / {game}");
            if (args[0] == "--check") return 0;
            launch.Start();
            return 0;
        }
        catch (Exception e) {
            Console.Error.WriteLine(e.ToString());
            return 1;
        }
    }
}
