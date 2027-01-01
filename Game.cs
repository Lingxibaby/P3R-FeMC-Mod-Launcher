using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using Microsoft.Win32;

namespace Femc {
    internal static class Game {
        const string SteamKey=@"HKEY_CURRENT_USER\Software\Valve\Steam";
        internal static string Shared=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Reloaded-Mod-Loader-II\ReloadedII.json");
        public static bool Alive(string name){
            var ps=Process.GetProcessesByName(name);
            foreach(var p in ps)p.Dispose();
            return ps.Length!=0;
        }
        static bool Populated(string path){
            try{var file=new FileInfo(path);return file.Exists&&file.Length>0;}catch{return false;}
        }
        public static bool Valid(string exe){
            try {
                if(String.IsNullOrWhiteSpace(exe)||!Path.IsPathRooted(exe))return false;
                exe=Path.GetFullPath(exe);
                if(!exe.EndsWith(@"\P3R\Binaries\Win64\P3R.exe",StringComparison.OrdinalIgnoreCase)||!Populated(exe))return false;
                string content=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(exe),@"..\..\Content\Paks"));
                return Populated(Path.Combine(content,"global.utoc"))&&Directory.EnumerateFiles(content,"*.pak")
                    .Any(p=>Path.GetExtension(p).Equals(".pak",StringComparison.OrdinalIgnoreCase)&&Populated(p));
            }catch{return false;}
        }
        public static string SteamRoot {get{return SteamLocator.ClientRoot();}}
        public static string Find(Installer app){
            var match=SteamLocator.Detect(SteamLocator.Saved(app),false);
            return match==null?null:match.Exe;
        }
        internal static List<string> ResolveOrder(Installer app,string overrideId=null,string[] overrideDeps=null){
            var baseOrder=Catalog.Deps.Select(d=>d.id).Where(id=>id!="p3rpc.essentials").ToList();
            baseOrder.Insert(baseOrder.IndexOf("UnrealEssentials")+1,"p3rpc.essentials");
            var canonical=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var id in baseOrder)canonical[id]=id;
            var depsMap=new Dictionary<string,List<string>>(StringComparer.Ordinal);
            foreach(var id in baseOrder){
                string[] raw=null;
                if(overrideId!=null&&String.Equals(id,overrideId,StringComparison.OrdinalIgnoreCase))raw=overrideDeps??new string[0];
                else{
                    try{
                        string cfg=Path.Combine(app.Mods,id,"ModConfig.json");
                        if(File.Exists(cfg)){
                            var m=Catalog.Json<Manifest>(File.ReadAllText(cfg));
                            if(String.Equals(m.ModId,id,StringComparison.OrdinalIgnoreCase))raw=m.ModDependencies??new string[0];
                        }
                    }catch{}
                    if(raw==null)raw=Catalog.Dependency(id).dependencies??new string[0];
                }
                var list=new List<string>();
                foreach(var d in raw){
                    string mapped;
                    if(String.IsNullOrEmpty(d)||!canonical.TryGetValue(d,out mapped)||mapped==id)
                        throw new InvalidDataException(I18n.F("新版需要尚未收录的组件 {0}，已保留现有版本。",d??""));
                    if(!list.Contains(mapped))list.Add(mapped);
                }
                depsMap[id]=list;
            }
            var pending=new List<string>(baseOrder);
            var order=new List<string>(baseOrder.Count+1);
            var placed=new HashSet<string>(StringComparer.Ordinal);
            while(pending.Count>0){
                int pick=-1;
                for(int i=0;i<pending.Count;i++){
                    if(depsMap[pending[i]].All(placed.Contains)){pick=i;break;}
                }
                if(pick<0)throw new InvalidDataException(I18n.T("组件依赖顺序冲突，已保留现有版本。"));
                string next=pending[pick];
                pending.RemoveAt(pick);
                order.Add(next);
                placed.Add(next);
            }
            order.Add(Catalog.Mod);
            return order;
        }
        public static void Configure(Installer app,string game){
            if(!Valid(game))throw new InvalidDataException(I18n.T("请选择 P3R 游戏目录下 Binaries\\Win64 中的 P3R.exe。"));
            var order=ResolveOrder(app);
            Installer.Write(app.AppConfig,Catalog.Encode(new{
                AppId="p3r.exe",AppName="Persona 3 Reload",AppLocation=game,AppArguments="",WorkingDirectory=Path.GetDirectoryName(game),
                EnabledMods=order,SortedMods=order,AutoInject=false,DontInject=false,IsMsStore=false
            }));
            SteamLocator.Remember(app,game);
        }
        static void Steam(CancellationToken token,Action<string,double> show){
            if(!Alive("steam")){
                string exe=Path.Combine(SteamRoot,"steam.exe");
                if(!File.Exists(exe))throw new IOException(I18n.T("需要先安装并登录 Steam。"));
                show(I18n.T("正在启动 Steam"),-1);
                using(Process.Start(new ProcessStartInfo(exe,"-silent"){UseShellExecute=false,WorkingDirectory=SteamRoot})){}
            }
            show(I18n.T("等待 Steam 登录 · 如有提示请完成登录"),-1);
            var timer=Stopwatch.StartNew();
            while(timer.Elapsed.TotalSeconds<100){
                token.ThrowIfCancellationRequested();
                if(Alive("steam")&&Convert.ToInt64(Registry.GetValue(SteamKey+@"\ActiveProcess","ActiveUser",0))!=0)return;
                token.WaitHandle.WaitOne(800);
            }
            throw new IOException(I18n.T("Steam 未完成登录，请登录后重新启动。"));
        }
        public static void BeginShared(Installer app) {
            var backup=Path.Combine(app.Root,"ReloadedII.before");
            if(File.Exists(backup))throw new IOException(I18n.T("上次的 Reloaded-II 配置尚未恢复。请关闭游戏和 Reloaded-II 再重试。"));
            string tmp=backup+".tmp";
            bool exists=File.Exists(Shared);
            if(exists)File.Copy(Shared,tmp,true);else File.WriteAllBytes(tmp,new byte[0]);
            File.Move(tmp,backup);
            string marker=backup+".empty";
            if(exists&&new FileInfo(backup).Length==0)Installer.Write(marker,"empty");else File.Delete(marker);
            Installer.Write(Shared,Catalog.Encode(new{
                LauncherPath=app.Host,FirstLaunch=false,ShowConsole=false,LoaderSetupTimeout=90000,
                LoaderPath64=Path.Combine(app.Home,@"Loader\X64\Reloaded.Mod.Loader.dll"),
                Bootstrapper64Path=Path.Combine(app.Home,@"Loader\X64\Bootstrapper\Reloaded.Mod.Loader.Bootstrapper.dll"),
                ApplicationConfigDirectory=Path.Combine(app.Config,"Apps"),ModConfigDirectory=app.Mods,
                ModUserConfigDirectory=Path.Combine(app.Data,@"User\Mods"),MiscConfigDirectory=Path.Combine(app.Data,@"User\Misc"),
                PluginConfigDirectory=Path.Combine(app.Config,"Plugins")}));
        }
        public static void RestoreShared(Installer app) {
            string backup=Path.Combine(app.Root,"ReloadedII.before");
            if(!File.Exists(backup)||Alive("P3R")||Alive("Reloaded-II"))return;
            if(File.Exists(Shared)){
                bool ours=false;
                try{
                    var cfg=Catalog.Json<Dictionary<string,object>>(File.ReadAllText(Shared));
                    var path=cfg["LauncherPath"] as string;
                    ours=String.Equals(path,app.Host,StringComparison.OrdinalIgnoreCase)
                        ||String.Equals(Path.GetFullPath(path),Path.GetFullPath(app.Host),StringComparison.OrdinalIgnoreCase)
                        ||String.Equals(Path.GetFullPath(path),Path.GetFullPath(Path.Combine(app.Root,@"R2\Reloaded-II.exe")),StringComparison.OrdinalIgnoreCase);
                }catch{}
                if(!ours){
                    if(File.ReadAllBytes(Shared).SequenceEqual(File.ReadAllBytes(backup)))File.Delete(backup);
                    else{
                        File.Move(backup,backup+"-"+DateTime.Now.Ticks);
                        app.Log("Shared profile edited externally. Original backup retained.");
                    }
                    return;
                }
            }
            if(new FileInfo(backup).Length==0&&!File.Exists(backup+".empty")){File.Delete(Shared);File.Delete(backup);return;}
            string temp=Shared+".femc-"+Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(Path.GetDirectoryName(Shared));File.Copy(backup,temp);
            if(File.Exists(Shared))File.Replace(temp,Shared,null);else File.Move(temp,Shared);
            File.Delete(backup);
            File.Delete(backup+".empty");
        }
        internal static ProcessStartInfo HostStart(Installer app,bool check) {
            return new ProcessStartInfo(Path.Combine(Runtimes.DotnetRoot(),"dotnet.exe"),
                "\""+app.Host+"\" "+(check?"--check":"--play")){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=app.Home,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
            };
        }
        static void RunHost(Installer app,bool check){
            var psi=HostStart(app,check);
            using(var proc=Process.Start(psi)){
                if(proc==null)throw new IOException(I18n.T("无法启动 FeMC 加载模块。"));
                var output=proc.StandardOutput.ReadToEndAsync();var errors=proc.StandardError.ReadToEndAsync();
                proc.WaitForExit();
                // A game may retain redirected output handles. Do not wait for it to close.
                if(output.Wait(500)&&output.Result.Length>0)app.Log(output.Result.Trim());
                if(errors.Wait(500)&&errors.Result.Length>0)app.Log(errors.Result.Trim());
                app.Log("FeMC.Host "+(check?"check":"play")+" exit "+proc.ExitCode);
                if(proc.ExitCode!=0)throw new IOException(I18n.T("FeMC 加载模块未能正常启动。请在设置中查看日志或重新安装当前版本。"));
            }
        }
        public static void CheckHost(Installer app,string exe) {
            if(!Valid(exe))throw new InvalidDataException(I18n.T("没有找到 P3R.exe。"));
            Installer.RequireIdle();
            try {BeginShared(app);RunHost(app,true);}
            finally {RestoreShared(app);}
        }
        static void Observe(Action<string,double> show,bool original){
            for(int t=0;t<(original?120:44)&&!Alive("P3R");t++)Thread.Sleep(250);
            if(!Alive("P3R"))throw new IOException(I18n.T("没有检测到游戏进程，请确认 Steam 已登录，游戏可正常运行。"));
            show(original?I18n.T("Steam 游戏运行中 · 未加载 FeMC"):I18n.T("游戏运行中 · 退出游戏后会自动恢复配置"),-3);
            var elapsed=Stopwatch.StartNew();
            while(Alive("P3R"))Thread.Sleep(1200);
            if(elapsed.Elapsed.TotalSeconds<5)throw new IOException(original?I18n.T("Steam 游戏提前退出，请先验证原版游戏能否正常运行。"):I18n.T("游戏启动后很快退出。请用「启动原版」测试游戏，并在设置中查看游戏日志。"));
        }
        internal static ProcessStartInfo OriginalStart() {
            return new ProcessStartInfo(Path.Combine(SteamRoot,"steam.exe"),"-applaunch 2161700"){UseShellExecute=false,WorkingDirectory=SteamRoot};
        }
        public static void PlayOriginal(Installer app,string exe,CancellationToken token,Action<string,double> show){
            if(Alive("P3R"))throw new InvalidOperationException(I18n.T("游戏已在运行，请先退出游戏。"));
            Steam(token,show);token.ThrowIfCancellationRequested();
            show(I18n.T("正在通过 Steam 启动原版"),-2);
            using(Process.Start(OriginalStart())){}
            app.Log("Steam 2161700 / no FeMC profile");
            Observe(show,true);
        }
        public static void Play(Installer app,string exe,CancellationToken token,Action<string,double> show){
            if(!Valid(exe))throw new InvalidDataException(I18n.T("未检测到 P3R.exe，请重新选择游戏。"));
            Steam(token,show);token.ThrowIfCancellationRequested();Installer.RequireIdle();
            show(I18n.T("正在启动 FeMC"),-2);
            try{
                BeginShared(app);
                RunHost(app,false);
                Observe(show,false);
            }finally{RestoreShared(app);}
        }
    }
}
