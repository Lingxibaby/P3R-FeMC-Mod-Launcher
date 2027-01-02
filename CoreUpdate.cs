using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Femc {
    internal sealed partial class Installer {
        internal const string PatchVersion="1.32.1";
        const string PatchDigest="2f285607c44b7e7b05bdaf4e6799ff95b26358ea8e5492b428b59e23e81546c4";
        const string MarkerFile=".femc-core.json";
        const string LoaderDll="Loader/X64/Reloaded.Mod.Loader.dll";
        string CoreOld {get{return Path.Combine(Root,"CorePrevious");}}
        string CoreMove {get{return Path.Combine(Root,"CoreSwap");}}
        string CoreStage {get{return Path.Combine(Root,"CorePending");}}
        internal string CoreVersionNow {get{return ReadCoreVersion(Home)??Catalog.CoreVersion;}}
        internal string CoreBackupVersion {
            get{
                string v=ReadCoreVersion(CoreOld);
                return v!=null&&v!=CoreVersionNow?v:null;
            }
        }
        public sealed class CoreStamp {
            public string version,release;
            public CoreFile[] files;
        }
        static CoreFile[] InventoryFor(string name){return Catalog.Json<CoreFile[]>(Catalog.Resource(name));}
        internal static bool HasLocalCore(Package p){
            return p!=null&&p.id==Component.Loader&&p.version==PatchVersion&&Same(p.sha256,PatchDigest)&&p.size==20384779;
        }
        static string ReadCoreVersion(string dir){
            try{
                var path=Path.Combine(dir,LoaderDll);
                if(!File.Exists(path))return null;
                var version=FileVersionInfo.GetVersionInfo(path).ProductVersion.Split('+')[0];
                return Catalog.ValidVersion(version)?version:null;
            }catch{return null;}
        }
        static void NoLink(string dir){
            if(Directory.Exists(dir)&&(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)
                throw new IOException(I18n.T("不能安装含链接的文件包。"));
        }
        static InvalidDataException BadCore(){
            return new InvalidDataException(I18n.T("加载核心校验失败或不兼容，未启用该版本。"));
        }
        static void CheckHome(string dir){
            NoLink(dir);
            if(File.Exists(Path.Combine(dir,"portable.txt")))throw new IOException(I18n.T("请移走 Core 目录中的 portable.txt，以使用独立的 MOD 配置。"));
        }
        static CoreStamp Stamp(string dir){
            var file=Path.Combine(dir,MarkerFile);
            if(!File.Exists(file))return null;
            if(new FileInfo(file).Length>65536)throw BadCore();
            var x=Catalog.Json<CoreStamp>(File.ReadAllText(file));
            if(x==null||!Catalog.ValidVersion(x.version)||!Regex.IsMatch(x.release??"",@"\A[a-fA-F0-9]{64}\z"))throw BadCore();
            if(x.version==PatchVersion){
                if(!Same(x.release,PatchDigest))throw BadCore();
                x.files=InventoryFor("patch-list");
            }else{
                if(Finding.Number(x.version)<=Finding.Number(PatchVersion))throw BadCore();
                var baseline=InventoryFor("engine-list");
                if(x.files==null||baseline.Length!=x.files.Length)throw BadCore();
                for(int i=0;i<baseline.Length;i++){
                    var spec=x.files[i];var original=baseline[i];
                    if(spec==null||spec.path!=original.path||!Regex.IsMatch(spec.sha256??"",@"\A[a-fA-F0-9]{64}\z")||
                       (spec.path=="FeMC.Host.dll"&&!Same(spec.sha256,original.sha256)))throw BadCore();
                }
            }
            return x;
        }
        bool CompleteCore(string dir,string version,CoreFile[] files){
            if(!Same(ReadCoreVersion(dir),version))return false;
            foreach(var f in files){
                ct.ThrowIfCancellationRequested();
                string path=Inside(dir,f.path);
                if(!File.Exists(path)||!Same(Catalog.Hash(path,ct),f.sha256))return false;
            }
            return true;
        }
        // Keep the last installation until a complete, verified replacement is ready.
        // CoreSwap exists only between renames. If the process stops in that interval,
        // recover either the old installation or the new one plus its rollback copy.
        void RecoverCore(){
            if(!Directory.Exists(CoreMove))return;
            NoLink(CoreMove);NoLink(Home);NoLink(CoreOld);
            if(!Directory.Exists(Home))Directory.Move(CoreMove,Home);
            else if(!Directory.Exists(CoreOld))Directory.Move(CoreMove,CoreOld);
            else throw BadCore();
        }
        void ActivateCore(string from){
            ct.ThrowIfCancellationRequested();
            RequireIdle();CheckHome(Home);CheckHome(from);
            NoLink(CoreOld);NoLink(CoreMove);
            if(Directory.Exists(CoreMove))throw BadCore();
            if(from!=CoreOld&&Directory.Exists(CoreOld))RemovePrivate(CoreOld);
            if(!Directory.Exists(Home)){Directory.Move(from,Home);return;}
            Directory.Move(Home,CoreMove);
            try{
                Directory.Move(from,Home);
                try{Directory.Move(CoreMove,CoreOld);}
                catch{Directory.Move(Home,from);throw;}
            }catch{
                if(!Directory.Exists(Home))Directory.Move(CoreMove,Home);
                throw;
            }
        }
        internal void RestoreCore(){
            RequireIdle();RecoverCore();
            string version=CoreBackupVersion;
            if(version==null)throw new IOException(I18n.T("没有可用的完整备份。"));
            var old=Stamp(CoreOld);
            if((old==null&&version!=Catalog.CoreVersion)||(old!=null&&old.version!=version)||
               !CompleteCore(CoreOld,version,old==null?InventoryFor("engine-list"):old.files))throw BadCore();
            ActivateCore(CoreOld);
            Log("Restored Reloaded-II "+version);
        }
        // A release must provide the complete x64 subset. The launcher host always
        // comes from this application, never from a downloaded manager or installer.
        static string EntryName(string path){
            if(path=="dll_syringe.dll")return "runtimes/win-x64/native/dll_syringe.dll";
            if(path=="FeMC.Host.runtimeconfig.json")return "Reloaded-II.runtimeconfig.json";
            return path;
        }
        void ExtractCore(string target,CoreStamp stamp,Stream source,bool embedded){
            var specs=embedded?InventoryFor("patch-list"):InventoryFor("engine-list");
            using(var builtin=Catalog.Open("engine"))
            using(var host=new ZipArchive(builtin,ZipArchiveMode.Read))
            using(var zip=new ZipArchive(source,ZipArchiveMode.Read,true)){
                var entries=zip.Entries.ToDictionary(e=>e.FullName.Replace('\\','/'),StringComparer.OrdinalIgnoreCase);
                long budget=128L*1024*1024;
                foreach(var spec in specs){
                    ct.ThrowIfCancellationRequested();
                    ZipArchiveEntry entry;
                    if(spec.path=="FeMC.Host.dll")entry=host.GetEntry(spec.path);
                    else if(!entries.TryGetValue(embedded?spec.path:EntryName(spec.path),out entry))throw BadCore();
                    if(entry==null||entry.Length<=0||entry.Length>budget)throw BadCore();
                    budget-=entry.Length;
                    string path=Inside(target,spec.path);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using(var input=entry.Open())using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){
                        byte[] buffer=new byte[65536];int count;
                        while((count=input.Read(buffer,0,buffer.Length))>0){
                            ct.ThrowIfCancellationRequested();
                            if(output.Length+count>entry.Length)throw BadCore();
                            output.Write(buffer,0,count);
                        }
                        if(output.Length!=entry.Length)throw BadCore();
                    }
                    string hash=Catalog.Hash(path,ct);
                    if(embedded||spec.path=="FeMC.Host.dll"||spec.path.EndsWith(".runtimeconfig.json",StringComparison.Ordinal)){
                        if(!Same(hash,spec.sha256))throw BadCore();
                    }else spec.sha256=hash;
                }
            }
            if(ReadCoreVersion(target)!=stamp.version)throw BadCore();
            foreach(var name in new[]{"Reloaded.Mod.Launcher.Lib.dll","Reloaded.Mod.Loader.IO.dll","Reloaded.Mod.Interfaces.dll","IoC.dll",LoaderDll}){
                var asm=AssemblyName.GetAssemblyName(Inside(target,name));
                if(!Same(asm.Name,Path.GetFileNameWithoutExtension(name)))throw BadCore();
            }
            stamp.files=specs;
            Write(Path.Combine(target,MarkerFile),Catalog.Encode(stamp));
            if(!CompleteCore(target,stamp.version,specs))throw BadCore();
        }
        void StageCore(Package p){
            NoLink(CoreStage);
            if(Directory.Exists(CoreStage))RemovePrivate(CoreStage);
            Directory.CreateDirectory(CoreStage);
            var stamp=new CoreStamp{version=p.version,release=p.sha256};
            if(HasLocalCore(p)){
                show(I18n.T("正在校验内置加载组件"),-1);
                using(var data=Catalog.Open("core-patch"))ExtractCore(CoreStage,stamp,data,true);
            }else{
                Directory.CreateDirectory(Cache);
                var path=Path.Combine(Cache,p.CacheKey+".zip");
                Space(Cache,p.size+134217728L);
                Network.Get(p,path);
                using(var data=File.OpenRead(path)){
                    if(data.Length!=p.size||!Catalog.Verified(p,path,ct))throw BadCore();
                    ExtractCore(CoreStage,stamp,data,false);
                }
                File.Delete(path);
            }
        }
        internal void UpdateCore(Package p){
            RequireIdle();RecoverCore();CheckHome(Home);ct.ThrowIfCancellationRequested();
            if(p==null||p.id!=Component.Loader||!Catalog.ValidVersion(p.version)||
               !Regex.IsMatch(p.sha256??"",@"\A[0-9a-fA-F]{64}\z")||p.size<1||p.size>536870912L||
               p.pos>=0||p.Extension!=".zip"||p.version==PatchVersion&&!HasLocalCore(p))throw BadCore();
            var prefix="https://github.com/"+Component.EngineRepo+"/releases/download/";
            if(!new[]{"","v","V"}.Any(v=>p.url==prefix+v+p.version+"/Release.zip"))throw BadCore();
            if(Finding.Number(p.version)<=Finding.Number(CoreVersionNow))throw new InvalidOperationException(I18n.T("已安装相同或更高版本。"));
            EnsureCore(false);
            try{
                StageCore(p);
                ActivateCore(CoreStage);
                Log("Updated Reloaded-II "+p.version);
            }finally{if(Directory.Exists(CoreStage))RemovePrivate(CoreStage);}
        }
        bool UseUpdatedCore(bool repair){
            RecoverCore();CheckHome(Home);
            var stamp=Stamp(Home);
            if(stamp==null)return false;
            if(!repair&&CompleteCore(Home,stamp.version,stamp.files))return true;
            if(stamp.version!=PatchVersion){
                if(CompleteCore(Home,stamp.version,stamp.files))return true;
                throw BadCore();
            }
            // Restore the verified patch even if an older launcher overwrote
            // individual files. Keep the good rollback directory intact.
            using(var data=Catalog.Open("core-patch"))using(var zip=new ZipArchive(data,ZipArchiveMode.Read)){
                foreach(var f in stamp.files){
                    var file=Inside(Home,f.path);
                    if(File.Exists(file)&&Same(Catalog.Hash(file,ct),f.sha256))continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try{
                        using(var src=zip.GetEntry(f.path).Open())using(var dest=File.Create(tmp))src.CopyTo(dest);
                        if(!Same(Catalog.Hash(tmp,ct),f.sha256))throw BadCore();
                        if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
                    }finally{if(File.Exists(tmp))File.Delete(tmp);}
                }
            }
            if(!CompleteCore(Home,stamp.version,stamp.files))throw BadCore();
            return true;
        }
    }
}
