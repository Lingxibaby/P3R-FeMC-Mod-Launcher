using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Femc {
    public sealed class Manifest {
        public string ModId,ModVersion,ModDll,ModR2RManagedDll64;
        public string[] ModDependencies,SupportedAppId;
    }

    internal sealed partial class Installer {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern int GetShortPathName(string path,StringBuilder buf,int max);
        public readonly string Root,Tool,Home,Data,Config,Mods,Current,Previous,Cache,DepBackups,DepSwap;
        public string Host {get{return Path.Combine(Home,"FeMC.Host.dll");}}
        public string AppConfig {get{return Path.Combine(Config,@"Apps\p3r.exe\AppConfig.json");}}
        public string VersionNow {get{return VersionAt(Current)??Catalog.BaseVersion;}}
        public string VersionPrior {get{return VersionAt(Previous);}}
        public bool Installed {get{return VersionAt(Current)!=null&&File.Exists(Host);}}
        public static string DefaultDir {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FeMCLauncher");}}
        public static readonly Encoding Utf8=new UTF8Encoding(false);
        readonly CancellationToken ct;
        readonly Action<string,double> show;
        public readonly Fetch Network;
        public Installer(string dir,CancellationToken token,Action<string,double> report) {
            dir=Directory.CreateDirectory(dir).FullName;
            var shortDir=new StringBuilder(512);
            int n=GetShortPathName(dir,shortDir,512);
            Root=n>0&&n<512&&shortDir.ToString().All(c=>c<128)?shortDir.ToString():dir;
            Home=Path.Combine(Root,"Core");
            Config=Path.Combine(Root,"Config");
            bool prior=Directory.Exists(Path.Combine(Root,@"R2\Mods"))&&!File.Exists(Path.Combine(Root,@"Profile\profile-v2.flag"));
            Data=Path.Combine(Root,prior?"R2":"Profile");
            Mods=Path.Combine(Data,"Mods");
            Current=Path.Combine(Mods,Catalog.Mod);
            Previous=Path.Combine(Root,"Previous");
            DepBackups=Path.Combine(Root,"DepBackups");
            DepSwap=Path.Combine(Root,"DepSwap");
            Cache=Path.Combine(Root,"Packages");
            Tool=Path.Combine(Root,"7za.exe");
            show=report;ct=token;
            Network=new Fetch(ct,show);
        }
        public static void Write(string path,string s){
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N").Substring(0,8);
            File.WriteAllText(temp,s,Utf8);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }
        public void Log(string message){
            try {File.AppendAllText(Path.Combine(Root,"launcher.log"),DateTime.Now.ToString("s")+" "+message+Environment.NewLine,Utf8);} catch{}
        }
        public static string VersionAt(string dir,string id) {
            try {
                var m=Catalog.Json<Manifest>(File.ReadAllText(Path.Combine(dir,"ModConfig.json")));
                if(Same(m.ModId,id)&&Catalog.ValidVersion(m.ModVersion))return m.ModVersion;
            } catch{}return null;
        }
        public static string VersionAt(string dir) {return VersionAt(dir,Catalog.Mod);}
        public string DependencyBackup(string id){
            var dep=Catalog.Dependency(id);
            if(dep==null)throw new InvalidDataException(I18n.F("未知的依赖组件 · {0}",id??""));
            return Path.Combine(DepBackups,dep.id);
        }
        public string DependencyBackupVersion(string id){
            if(id==Component.Loader)return CoreBackupVersion;
            var dep=Catalog.Dependency(id);
            if(dep==null)return null;
            string bver=VersionAt(Path.Combine(DepBackups,dep.id),dep.id);
            string cur=VersionAt(Path.Combine(Mods,dep.id),dep.id);
            if(bver==null||cur==null||bver==cur)return null;
            return bver;
        }
        internal void Tools(){
            using(var input=Catalog.Open("7za"))using(var output=File.Create(Tool))input.CopyTo(output);
            Write(Path.Combine(Root,"7-Zip-License.txt"),Catalog.Resource("license"));
            Write(Path.Combine(Root,"Credits.txt"),Catalog.Resource("credits")+"\r\n"+Catalog.Resource("dependencies"));
        }
        static string Quote(string s){return "\""+s+"\"";}
        string Run(string args,string label){
            ct.ThrowIfCancellationRequested();
            var psi=new ProcessStartInfo(Tool,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Root,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
            using(var p=Process.Start(psi)){
                var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
                while(!p.WaitForExit(150)){
                    if(ct.IsCancellationRequested){
                        try{p.Kill();p.WaitForExit();}catch{} ct.ThrowIfCancellationRequested();
                    }
                }
                if(p.ExitCode!=0){Log(error.Result);throw new IOException(I18n.F("{0} 解压失败，请检查磁盘空间或查看日志。",label));}
                return output.Result;
            }
        }
        internal static string Inside(string dir,string name) {
            if(String.IsNullOrWhiteSpace(name)||Path.IsPathRooted(name)||name.Contains(":")||
                name.Split('\\','/').Any(p=>String.IsNullOrEmpty(p)||p==".."||p=="."||p.EndsWith(" ")||p.EndsWith(".")))
                throw new InvalidDataException(I18n.T("包内路径不合法。"));
            var full=Path.GetFullPath(Path.Combine(dir,name));
            if(!full.StartsWith(Path.GetFullPath(dir)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(I18n.T("包内路径超出目录。"));
            return full;
        }
        static void Space(string path,long needed){
            var disk=new DriveInfo(Path.GetPathRoot(path));
            if(disk.AvailableFreeSpace<needed+250000000)throw new IOException(I18n.F("请在 {0} 盘留出至少 {1} GB 可用空间。",disk.Name,((needed+250000000)/1000000000.0).ToString("0.0")));
        }
        void Unpack(string archive,string dest,Package pkg){
            string listing=Run("l -slt -ba -sccUTF-8 -- "+Quote(archive),pkg.Name);
            long bytes=0;int count=0;
            foreach(string row in listing.Split('\n')){
                var line=row.TrimEnd('\r');
                if(line.StartsWith("Path = ")){Inside(dest,line.Substring(7));count++;}
                if(line.StartsWith("Size = "))bytes=checked(bytes+long.Parse(line.Substring(7)));
                if(line.StartsWith("Symbolic Link = ")||line.StartsWith("Hard Link = ")||line=="Encrypted = +")
                    throw new InvalidDataException(I18n.T("不支持加密文件或链接。"));
            }
            if(count==0||count>200000||bytes<1||bytes>27000000000L)throw new InvalidDataException(I18n.T("安装包清单异常。"));
            Space(dest,bytes); Directory.CreateDirectory(dest);
            Run("x -aoa -y -bd -bso0 -sccUTF-8 -o"+Quote(dest)+" -- "+Quote(archive),pkg.Name);
            foreach(var path in Directory.EnumerateFileSystemEntries(dest,"*",SearchOption.AllDirectories))
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(I18n.T("不能安装含链接的文件包。"));
        }
        void RemovePrivate(string path){
            var full=Path.GetFullPath(path);
            if(!full.StartsWith(Path.GetFullPath(Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException(I18n.T("拒绝清理工作目录之外的文件。"));
            if(Directory.Exists(full))Directory.Delete(full,true);
        }
        public sealed class CoreFile {public string path{get;set;} public string sha256{get;set;} }
        internal void EnsureCore(bool repair) {
            if(UseUpdatedCore(repair)){EnsureFolders();return;}
            var files=Catalog.Json<CoreFile[]>(Catalog.Resource("engine-list"));
            Directory.CreateDirectory(Home);
            if(File.Exists(Path.Combine(Home,"portable.txt")))throw new IOException(I18n.T("请移走 Core 目录中的 portable.txt，以使用独立的 MOD 配置。"));
            if(Path.GetFileName(Data)=="Profile")Write(Path.Combine(Data,"profile-v2.flag"),"2");
            using(var data=Catalog.Open("engine"))using(var zip=new ZipArchive(data,ZipArchiveMode.Read)){
                foreach(var spec in files){
                    ct.ThrowIfCancellationRequested();
                    var path=Inside(Home,spec.path);
                    if(!repair&&File.Exists(path)&&Catalog.Hash(path,ct)==spec.sha256)continue;
                    var entry=zip.GetEntry(spec.path);
                    if(entry==null||path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(I18n.T("加载组件清单错误。"));
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try{
                        using(var stream=entry.Open())using(var dest=File.Create(tmp))stream.CopyTo(dest);
                        if(Catalog.Hash(tmp,ct)!=spec.sha256)throw new InvalidDataException(I18n.F("加载组件校验失败 · {0}",spec.path));
                        if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
                    }finally{if(File.Exists(tmp))File.Delete(tmp);}
                }
            }
            EnsureFolders();
        }
        void EnsureFolders(){
            if(Path.GetFileName(Data)=="Profile")Write(Path.Combine(Data,"profile-v2.flag"),"2");
            foreach(var dir in new[]{Path.Combine(Config,"Apps"),Path.Combine(Config,"Plugins"),Path.Combine(Data,@"User\Mods"),
                Path.Combine(Data,@"User\Misc"),Mods})Directory.CreateDirectory(dir);
        }
        static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        static Manifest VerifyMod(string dir,string id,string v){
            var m=Catalog.Json<Manifest>(File.ReadAllText(Path.Combine(dir,"ModConfig.json")));
            if(!Same(m.ModId,id)||m.ModVersion!=v ||
              !new[]{m.ModDll,m.ModR2RManagedDll64}.Any(d=>!String.IsNullOrWhiteSpace(d)&&File.Exists(Inside(dir,d))))
                throw new InvalidDataException(I18n.F("组件 ID、版本或主文件不匹配 · {0}",id));
            if(id==Catalog.Mod&&(m.SupportedAppId==null||!m.SupportedAppId.Any(a=>Same(a,"p3r.exe"))||!File.Exists(Path.Combine(dir,"p3rpc.femc.dll"))))
                throw new InvalidDataException(I18n.T("此 MOD 不支持当前的 P3R.exe。"));
            foreach(var d in m.ModDependencies??new string[0])
                if(Catalog.Dependency(d)==null||Same(d,id))throw new InvalidDataException(I18n.F("新版需要尚未收录的组件 {0}，已保留现有版本。",d));
            return m;
        }
        // Keep the inventory with the package, so rolling back also restores its integrity checks.
        static void Inventory(string dir){
            dir=Path.GetFullPath(dir);var lines=Directory.GetFiles(dir,"*",SearchOption.AllDirectories)
                .Select(f=>new FileInfo(f).Length+"|"+f.Substring(dir.Length+1)).ToArray();
            File.WriteAllLines(Path.Combine(dir,".femc-files"),lines,Utf8);
        }
        static bool Complete(string dir){
            try {
                int count=0;
                foreach(var row in File.ReadLines(Path.Combine(dir,".femc-files"))){
                    count++;
                    int n=row.IndexOf('|');
                    string rel=row.Substring(n+1);
                    var fi=new FileInfo(Path.Combine(dir,rel));
                    if(!fi.Exists)return false;
                    // Reloaded normalizes ModConfig.json. Its ID, version, DLLs and dependencies
                    // are checked by VerifyMod. UE4SS also rewrites its own settings at startup.
                    bool mutable=Same(rel,"ModConfig.json") ||
                        (Same(Path.GetFileName(dir),"Unreal.UE4SS.Reloaded")&&Same(rel,"UE4SS-settings.ini"));
                    if(mutable ? fi.Length==0 : fi.Length!=long.Parse(row.Substring(0,n)))return false;
                }return count>0;
            }catch{return false;}
        }
        internal bool Check(string dir,string id,string version){
            try{
                VerifyMod(dir,id,version);
                return Complete(dir);
            }catch{return false;}
        }
        public static void RequireIdle(){
            if(Game.Alive("P3R"))throw new InvalidOperationException(I18n.T("请先退出正在运行的游戏。"));
            if(Game.Alive("Reloaded-II")||Game.Alive("Reloaded-II32"))throw new InvalidOperationException(I18n.T("请先关闭 Reloaded-II，避免同时改写配置。"));
        }
        internal void Install(Package pkg,string target,bool retain,int index) {
            Install(pkg,target,retain,index,Catalog.Deps.Length);
        }
        internal void Install(Package pkg,string target,bool retain,int index,int total) {
            ct.ThrowIfCancellationRequested();
            if(pkg.id==Catalog.Mod)ModBook.CheckSwitch(this,pkg.version);
            string stage=Path.Combine(Root,"Unpack");
            Directory.CreateDirectory(Cache);
            string path=Path.Combine(Cache,pkg.CacheKey+pkg.Extension);
            if(!File.Exists(path)&&!File.Exists(path+".part"))Space(Cache,pkg.size);
            Network.Get(pkg,path);
            show(pkg.id==Catalog.Mod?I18n.F("正在解压 FeMC {0} · 约需一两分钟",pkg.version):
                total<=1?I18n.F("正在解压 {0} {1}",pkg.id,pkg.version):
                I18n.F("安装依赖 {0} / {1} · {2}",index,total,pkg.id), index<=0||total<=1?-1:(double)index/total);
            try{
                RemovePrivate(stage);
                Unpack(path,stage,pkg);
                var m=VerifyMod(stage,pkg.id,pkg.version);
                if(pkg.id!=Catalog.Mod)Game.ResolveOrder(this,pkg.id,m.ModDependencies);
                Inventory(stage);ct.ThrowIfCancellationRequested();
                RequireIdle();
                {
                    var old=!retain?Path.Combine(Root,"Retired"):(pkg.id==Catalog.Mod?Previous:DependencyBackup(pkg.id));
                    if(Directory.Exists(target)){
                        RemovePrivate(old);
                        Directory.CreateDirectory(Path.GetDirectoryName(old));
                        Directory.Move(target,old);
                        try{Directory.Move(stage,target);}catch{Directory.Move(old,target);throw;}
                        if(!retain)RemovePrivate(old);
                    } else Directory.Move(stage,target);
                }
                Log("Installed "+pkg.id+" "+pkg.version);
                File.Delete(path);
            }finally{RemovePrivate(stage);}
        }
        public void Restore(){
            RequireIdle();
            if(VersionPrior==null||!Check(Previous,Catalog.Mod,VersionPrior))throw new InvalidDataException(I18n.T("没有可用的完整备份。"));
            ModBook.CheckSwitch(this,VersionPrior);
            string temp=Path.Combine(Root,"Swap");
            Directory.Move(Current,temp);
            try {Directory.Move(Previous,Current);} catch {Directory.Move(temp,Current);throw;}
            Directory.Move(temp,Previous);
            Log("Switched to "+VersionNow);
        }
        public void RestoreDependency(string game,string id){
            if(id==Component.Loader){RestoreCore();return;}
            RequireIdle();Recover();
            var dep=Catalog.Dependency(id);
            if(dep==null)throw new InvalidDataException(I18n.F("未知的依赖组件 · {0}",id??""));
            string target=Path.Combine(Mods,dep.id);
            string backup=DependencyBackup(dep.id);
            string ver=VersionAt(backup,dep.id);
            if(ver==null||!Check(backup,dep.id,ver))throw new InvalidDataException(I18n.T("没有可用的完整备份。"));
            var m=VerifyMod(backup,dep.id,ver);
            Game.ResolveOrder(this,dep.id,m.ModDependencies);
            if(!Directory.Exists(target)){
                Directory.CreateDirectory(Mods);
                Directory.Move(backup,target);
            }else{
                string swap=Path.Combine(DepSwap,dep.id);
                RemovePrivate(swap);
                Directory.CreateDirectory(DepSwap);
                Directory.Move(target,swap);
                try{Directory.Move(backup,target);}catch{Directory.Move(swap,target);throw;}
                Directory.Move(swap,backup);
            }
            if(Game.Valid(game)&&File.Exists(AppConfig))Game.Configure(this,game);
            Log("Switched "+dep.id+" to "+ver);
        }
        public void Recover() {
            RecoverCore();
            string swap=Path.Combine(Root,"Swap");
            if(!Directory.Exists(Current)&&Directory.Exists(Previous)){Directory.CreateDirectory(Mods);Directory.Move(Previous,Current);}
            if(!Directory.Exists(Previous)&&Directory.Exists(swap))Directory.Move(swap,Previous);
            foreach(var p in Catalog.Deps){
                string target=Path.Combine(Mods,p.id),backup=Path.Combine(DepBackups,p.id),depSwap=Path.Combine(DepSwap,p.id);
                if(!Directory.Exists(target)&&Directory.Exists(backup)){Directory.CreateDirectory(Mods);Directory.Move(backup,target);}
                if(!Directory.Exists(backup)&&Directory.Exists(depSwap)){Directory.CreateDirectory(DepBackups);Directory.Move(depSwap,backup);}
            }
            Game.RestoreShared(this);
        }
        public void EnsureDependency(Package p,int index,bool repair){
            string dir=Path.Combine(Mods,p.id);
            if(!repair){
                string installed=VersionAt(dir,p.id);
                if(installed!=null&&Finding.Number(installed).CompareTo(Finding.Number(p.version))>=0&&Check(dir,p.id,installed))return;
            }else RemovePrivate(DependencyBackup(p.id));
            Install(p,dir,false,index);
        }
        public void UpdateDependencies(string game,Package[] updates){
            if(updates==null||updates.Length==0)return;
            RequireIdle();Recover();ct.ThrowIfCancellationRequested();
            show(I18n.T("正在准备更新依赖"),-1);
            if(updates.Any(p=>p!=null&&p.id!=Component.Loader)){
                Tools();Directory.CreateDirectory(Cache);Directory.CreateDirectory(Mods);
                if(Path.GetFileName(Data)=="Profile")Write(Path.Combine(Data,"profile-v2.flag"),"2");
            }
            int index=0,applied=0;
            var failures=new List<string>();
            foreach(var pkg in updates.OrderBy(x=>x!=null&&x.id==Component.Loader?1:0)){
                ct.ThrowIfCancellationRequested();
                index++;
                try{
                    if(pkg!=null&&pkg.id==Component.Loader){UpdateCore(pkg);applied++;continue;}
                    var dep=Catalog.Dependency(pkg==null?null:pkg.id);
                    if(dep==null||!Catalog.ValidVersion(pkg.version))throw new InvalidDataException(I18n.F("未知的依赖组件 · {0}",pkg==null?"":pkg.id??""));
                    string dir=Path.Combine(Mods,dep.id);
                    string current=VersionAt(dir,dep.id);
                    if(current!=null&&Finding.Number(pkg.version).CompareTo(Finding.Number(current))<=0){
                        if(updates.Length==1)throw new InvalidOperationException(I18n.T("已安装相同或更高版本。"));
                        continue;
                    }
                    bool intact=current!=null&&Check(dir,dep.id,current);
                    Install(pkg,dir,intact,index,updates.Length);
                    applied++;
                }catch(OperationCanceledException){throw;}
                catch(Exception ex){
                    if(updates.Length==1)throw;
                    failures.Add((pkg==null?"?":pkg.id)+" · "+ex.Message);
                    Log("Update failed "+ex.ToString());
                }
            }
            if(updates.Any(p=>p!=null&&p.id!=Component.Loader)&&Game.Valid(game)&&File.Exists(AppConfig))Game.Configure(this,game);
            Log("Updated "+applied+" components");
            if(failures.Count!=0)throw new IOException(I18n.F("已更新 {0} 项，以下组件未完成",applied)+"\n"+String.Join("\n",failures));
        }
        public void Prepare(string game,Package update,bool repair){
            RequireIdle();Recover();ct.ThrowIfCancellationRequested();
            show(I18n.T("正在检查游戏环境"),-1);
            Tools();Directory.CreateDirectory(Cache);
            Runtimes.Ensure(Cache,(u,f)=>Network.Download(u,f,I18n.T("微软运行库"),0),s=>show(s,-1),ct);
            show(I18n.T("正在校验内置加载组件"),-1);
            EnsureCore(repair);
            Directory.CreateDirectory(Mods);
            int index=0;
            foreach(var p in Catalog.Deps){
                ct.ThrowIfCancellationRequested();
                EnsureDependency(p,++index,repair);
            }
            var v=VersionNow;
            bool intact=Check(Current,Catalog.Mod,v);
            if(update!=null&&new Version(update.version)<=new Version(v))throw new InvalidOperationException(I18n.T("已安装相同或更高版本。"));
            if(update!=null||repair||!intact){
                if(update==null)update=v==Catalog.BaseVersion?Catalog.Base:Network.Remote(v);
                Install(update,Current,intact&&v!=update.version,0);
            }
            if(Game.Valid(game))Game.Configure(this,game);
            Log("Prepared "+VersionNow+", "+Catalog.Deps.Length+" dependencies");
        }
    }
}


