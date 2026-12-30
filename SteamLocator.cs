using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Femc {
    internal sealed class GameLocation {
        public readonly string Exe, Source;
        public readonly bool FromSaved;
        public GameLocation(string exe,string source,bool fromSaved=false){Exe=exe;Source=source;FromSaved=fromSaved;}
    }

    internal static class SteamLocator {
        const string UserSteam=@"HKEY_CURRENT_USER\Software\Valve\Steam";
        const string Machine=@"HKEY_LOCAL_MACHINE\SOFTWARE\";
        const string Uninstall=@"Microsoft\Windows\CurrentVersion\Uninstall\Steam App 2161700";
        const string Binary=@"P3R\Binaries\Win64\P3R.exe";
        const string Manifest="appmanifest_2161700.acf";
        // Only parse the string pairs needed for discovery. Also accept legacy numeric library keys.
        static readonly Regex Libraries=new Regex(@"""(?:path|[0-9]+)""\s+""([^""\r\n]+)""",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex InstallDir=new Regex(@"""installdir""\s+""([^""\r\n]+)""",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex AppId=new Regex(@"""appid""\s+""([^""\r\n]*)""",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

        internal static string Local(string value){
            if(String.IsNullOrWhiteSpace(value))return null;
            try {
                value=value.Trim().Trim('"').Replace('/','\\');
                if(value.Length<3||value[1]!=':'||value[2]!='\\'||!Char.IsLetter(value[0]))return null;
                var path=Path.GetFullPath(value);
                var kind=new DriveInfo(path.Substring(0,1)).DriveType;
                return kind==DriveType.Fixed||kind==DriveType.Removable?path:null;
            }catch{return null;}
        }
        static string Registered(string key,string name){
            try{return Local(Registry.GetValue(key,name,null) as string);}catch{return null;}
        }
        static IEnumerable<string> Clients(){
            yield return Registered(UserSteam,"SteamPath");
            var exe=Registered(UserSteam,"SteamExe");
            if(exe!=null&&String.Equals(Path.GetFileName(exe),"steam.exe",StringComparison.OrdinalIgnoreCase))
                yield return Path.GetDirectoryName(exe);
            yield return Registered(Machine+@"WOW6432Node\Valve\Steam","InstallPath");
            yield return Registered(Machine+@"Valve\Steam","InstallPath");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Steam");
        }
        internal static string ClientRoot(){
            return Clients().FirstOrDefault(d=>d!=null&&File.Exists(Path.Combine(d,"steam.exe")))
                ??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
        }
        static IEnumerable<string> Installs(){
            yield return Registered(Machine+Uninstall,"InstallLocation");
            yield return Registered(Machine+@"WOW6432Node\"+Uninstall,"InstallLocation");
            yield return Registered(@"HKEY_CURRENT_USER\Software\"+Uninstall,"InstallLocation");
        }
        static IEnumerable<string> CommonLibraries(){
            DriveInfo[] disks;
            try{disks=DriveInfo.GetDrives();}catch{yield break;}
            foreach(var disk in disks){
                bool usable=false;
                try{usable=(disk.DriveType==DriveType.Fixed||disk.DriveType==DriveType.Removable)&&disk.IsReady;}catch{}
                if(!usable)continue;
                foreach(string name in new[]{"SteamLibrary","Steam",@"Games\SteamLibrary",@"Games\Steam",@"Program Files (x86)\Steam",@"Program Files\Steam",""})
                    yield return Path.Combine(disk.Name,name);
            }
        }
        static string Read(string path,int limit){
            try{
                var file=new FileInfo(path);
                if(file.Exists&&file.Length>0&&file.Length<=limit)return File.ReadAllText(path).Trim();
            }catch{}
            return "";
        }
        internal static string Saved(Installer app){
            return Local(Read(Path.Combine(app.Root,"game.txt"),4096));
        }
        internal static bool Remember(Installer app,string exe){
            try{
                var path=Path.Combine(app.Root,"game.txt");
                if(!String.Equals(exe,Read(path,4096),StringComparison.OrdinalIgnoreCase))Installer.Write(path,exe);
                return true;
            }catch(Exception ex){app.Log("Save game location: "+ex.Message);return false;}
        }
        static IEnumerable<string> Roots(IEnumerable<string> clients){
            foreach(var value in clients.Distinct(StringComparer.OrdinalIgnoreCase)){
                string client=Local(value);
                if(client==null)continue;
                yield return client;
                foreach(string list in new[]{@"steamapps\libraryfolders.vdf",@"config\libraryfolders.vdf"}){
                    var text=Read(Path.Combine(client,list),4*1024*1024);
                    foreach(Match match in Libraries.Matches(text)){
                        var dir=Local(match.Groups[1].Value.Replace(@"\\",@"\"));
                        if(dir!=null)yield return dir;
                    }
                }
            }
        }
        static GameLocation Probe(string folder,string source){
            if(folder==null)return null;
            try{
                string exe=Path.GetFullPath(Path.Combine(folder,Binary));
                if(Game.Valid(exe))return new GameLocation(exe,source);
            }catch{}
            return null;
        }
        static GameLocation FromManifest(string root){
            string apps=Path.Combine(root,"steamapps");
            string acf=Read(Path.Combine(apps,Manifest),1024*1024);
            if(acf.Length==0)return null;
            var id=AppId.Match(acf);
            if(id.Success&&id.Groups[1].Value!="2161700")return null;
            var name=InstallDir.Match(acf).Groups[1].Value;
            // An install name is one folder below steamapps\common, never an absolute or parent path.
            if(name.Length==0||name!=name.Trim()||name.EndsWith(".")||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return null;
            return Probe(Path.Combine(apps,"common",name),I18n.T("Steam 安装清单"));
        }
        internal static GameLocation Find(string saved,bool force,IEnumerable<string> clients,IEnumerable<string> installs,IEnumerable<string> fallback){
            saved=Local(saved);
            var previous=Game.Valid(saved)?new GameLocation(saved,I18n.T("已自动验证上次位置"),true):null;
            if(previous!=null&&!force)return previous;
            var roots=new List<string>();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var root in Roots(clients)){
                if(!seen.Add(root))continue;
                var match=FromManifest(root);
                if(match!=null)return match;
                roots.Add(root);
            }
            foreach(var folder in installs){
                var match=Probe(Local(folder),I18n.T("Windows 安装记录"));
                if(match!=null)return match;
            }
            foreach(var root in roots){
                var match=Probe(Path.Combine(root,@"steamapps\common\P3R"),I18n.T("Steam 游戏库"));
                if(match!=null)return match;
            }
            foreach(var value in fallback){
                var root=Local(value);
                if(root==null||!seen.Add(root))continue;
                var match=FromManifest(root)??Probe(Path.Combine(root,@"steamapps\common\P3R"),I18n.T("本机 Steam 库"));
                if(match!=null)return match;
            }
            return previous;
        }
        internal static GameLocation Detect(string saved,bool force){
            return Find(saved,force,Clients(),Installs(),CommonLibraries());
        }
    }
}
