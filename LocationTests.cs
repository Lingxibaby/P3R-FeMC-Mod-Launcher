using System;
using System.IO;

namespace Femc {
    internal static class LocationTests {
        static readonly string[] None=new string[0];
        const string Binary=@"P3R\Binaries\Win64\P3R.exe";
        const string Paks=@"P3R\Content\Paks";
        const string ManifestPath=@"steamapps\appmanifest_2161700.acf";

        static void Write(string file,string data){
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file,data,Installer.Utf8);
        }
        static string GameAt(string dir){
            string exe=Path.Combine(dir,Binary);
            Write(exe,"fixture");
            Write(Path.Combine(dir,Paks,"global.utoc"),"fixture");
            Write(Path.Combine(dir,Paks,"chunk.pak"),"fixture");
            return exe;
        }
        static string LibraryGame(string library,string folder){
            return GameAt(Path.Combine(library,@"steamapps\common",folder));
        }
        static string Escape(string value){return value.Replace(@"\",@"\\");}
        static void Manifest(string library,string id,string folder){
            Write(Path.Combine(library,ManifestPath),
                "\"AppState\"\n{\n\t\"appid\"\t\t\""+id+"\"\n\t\"installdir\"\t\t\""+Escape(folder)+"\"\n}\n");
        }
        static void Check(string name,string expected,GameLocation result){
            string found=result==null?null:Path.GetFullPath(result.Exe);
            if(expected!=null)expected=Path.GetFullPath(expected); // Expand Windows 8.3 aliases on the fixture directory.
            if(!String.Equals(expected,found,StringComparison.OrdinalIgnoreCase)
                ||(result!=null&&(expected==null||String.IsNullOrWhiteSpace(result.Source))))
                throw new Exception(name+" expected "+(expected??"<none>")+" got "+(found??"<none>")+" / "+(result==null?"":result.Source));
            Console.WriteLine("PASS "+name);
        }
        public static int Run(Installer app){
            if(!File.Exists(Path.Combine(app.Root,"fixtures-only"))||Directory.Exists(app.Data)||Directory.Exists(app.Previous))
                throw new Exception("Requires an isolated fixtures-only directory");
            string root=Path.Combine(app.Root,"loc-"+Guid.NewGuid().ToString("N").Substring(0,10));
            string client=Path.Combine(root,"Steam"),library=Path.Combine(root,"游戏库 二");
            string registered=Path.Combine(root,"注册位置"),fallback=Path.Combine(root,"备用");
            string custom="女神异闻录 3 Reload";
            string manualDir=Path.Combine(root,"手动选择");
            string exe=LibraryGame(library,custom),manual=GameAt(manualDir);
            string regExe=GameAt(registered),fallbackExe=LibraryGame(fallback,"P3R");
            string defaultExe=LibraryGame(client,"P3R");
            var clients=new[]{client};var installs=new[]{registered};var backups=new[]{fallback};
            Func<string,bool,GameLocation> scan=(saved,force)=>SteamLocator.Find(saved,force,clients,installs,backups);

            Check("no sources",null,SteamLocator.Find(null,false,None,None,None));
            Check("fallback Steam library",fallbackExe,SteamLocator.Find(null,false,None,None,backups));
            Check("default folder before fallback",defaultExe,SteamLocator.Find(null,false,clients,None,backups));
            Check("registered game before default folder",regExe,scan(null,false));
            Manifest(library,"2161700",custom);
            Write(Path.Combine(client,@"steamapps\libraryfolders.vdf"),
                "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\""+Escape(client)+"\"\n\t}\n"
                +"\t\"1\"\n\t{\n\t\t\"path\"\t\t\""+Escape(library)+"\"\n\t\t\"apps\"\n\t\t{\n"
                +"\t\t\t\"2161700\"\t\t\"2000000\"\n\t\t}\n\t}\n}\n");
            Check("modern secondary library with spaces and Chinese name",exe,scan(null,false));
            Check("keep valid saved path",manual,scan(manual,false));
            Check("manual refresh bypasses saved path",exe,scan(manual,true));
            Check("refresh retains saved path if no match",manual,SteamLocator.Find(manual,true,None,None,None));
            Check("rediscover moved installation",exe,scan(Path.Combine(root,"moved",Binary),false));
            Check("unreadable saved path",exe,scan("bad\0path",false));

            string old=Path.Combine(root,"old");
            Write(Path.Combine(old,@"config\libraryfolders.vdf"),
                "\"LibraryFolders\"\n{\n\t\"1\"\t\t\""+Escape(library)+"\"\n}\n");
            Check("legacy numbered key in config",exe,SteamLocator.Find(null,false,new[]{old},None,None));
            string broken=Path.Combine(root,"broken");
            Write(Path.Combine(broken,@"steamapps\libraryfolders.vdf"),"\"path\" \"bad\0path\"\n\"1\" {");
            Check("bad client config does not hide other libraries",exe,SteamLocator.Find(null,false,new[]{broken,client},None,None));

            Manifest(library,"123456",custom);
            Check("ignore wrong app id",regExe,scan(null,false));
            Write(Path.Combine(library,ManifestPath),"\"AppState\"\n{\n\"installdir\" \"unterminated");
            Check("corrupt manifest allows registered fallback",regExe,scan(null,false));
            GameAt(Path.Combine(library,@"steamapps\outside"));
            Manifest(library,"2161700",@"..\outside");
            Check("reject manifest escaping common directory",regExe,scan(null,false));
            Manifest(library,"2161700",manualDir);
            Check("reject absolute manifest install folder",regExe,scan(null,false));

            string bad=Path.Combine(root,"incomplete"),badExe=Path.Combine(bad,Binary);
            var invalid=new[]{bad};
            Func<GameLocation> probe=()=>SteamLocator.Find(badExe,false,None,invalid,None);
            Write(badExe,"fixture");
            Check("executable alone is insufficient",null,probe());
            Write(Path.Combine(bad,Paks,"chunk.pak"),"fixture");
            Check("missing global index",null,probe());
            Write(Path.Combine(bad,Paks,"global.utoc"),"");
            Check("empty global index",null,probe());
            Write(Path.Combine(bad,Paks,"global.utoc"),"fixture");
            Write(Path.Combine(bad,Paks,"chunk.pak"),"");
            Check("empty PAK",null,probe());
            Write(Path.Combine(bad,Paks,"another.pak"),"fixture");
            Check("one nonempty PAK is enough",badExe,probe());
            Write(badExe,"");
            Check("empty executable",null,probe());
            Write(Path.Combine(bad,"P3R.exe"),"fixture");
            Check("reject executable at wrong level",null,SteamLocator.Find(Path.Combine(bad,"P3R.exe"),false,None,None,None));
            return 0;
        }
    }
}
