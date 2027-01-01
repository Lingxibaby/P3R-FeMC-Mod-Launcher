using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
namespace Femc {
    internal static class Tests {
        static void Assert(bool ok,string msg){if(!ok)throw new Exception(msg); Console.WriteLine("OK  "+msg);}
        static void Say(string s,double p){Console.WriteLine(DateTime.Now.ToLongTimeString()+" "+s);}
        static int Main(string[] args){
            Console.OutputEncoding=Encoding.UTF8;
            try {
                var app=new Installer(args.Length>1?args[1]:Installer.DefaultDir,CancellationToken.None,Say);
                Console.WriteLine("Root="+app.Root);
                if(args[0]=="scan"||args[0]=="fixtures")return UpdateTests.Run(app,args[0]=="scan");
                if(args[0]=="location")return LocationTests.Run(app);
                if(args[0]=="options")return OptionTests.Run(app);
                if(args[0]=="inventory"){
                    foreach(var p in Catalog.Deps){
                        string dir=Path.Combine(app.Mods,p.id);
                        string ver=Installer.VersionAt(dir,p.id)??p.version;
                        Assert(Finding.Number(ver).CompareTo(Finding.Number(p.version))>=0&&app.Check(dir,p.id,ver),"valid "+p.id);
                    }
                    Assert(app.Check(app.Current,Catalog.Mod,app.VersionNow),"valid FeMC");
                    return 0;
                }
                if(args[0]=="mutable"){
                    if(args.Length!=2||!File.Exists(Path.Combine(app.Root,"fixtures-only")))throw new Exception("Test folder required");
                    var p=Catalog.Deps.First(x=>x.id=="Unreal.UE4SS.Reloaded");
                    string dir=Path.Combine(app.Mods,p.id);
                    var cfg=Path.Combine(dir,"ModConfig.json");var ini=Path.Combine(dir,"UE4SS-settings.ini");
                    var expected=File.ReadAllBytes(cfg);var settings=File.ReadAllBytes(ini);
                    Func<bool> valid=()=>app.Check(dir,p.id,p.version);
                    try{
                        Assert(valid(),"packaged configuration");
                        File.AppendAllText(cfg,"  \n");File.AppendAllText(ini,"\r\n; after game start");
                        Assert(valid(),"normalized metadata and user settings retained");
                        File.WriteAllText(cfg,"{}");Assert(!valid(),"bad metadata rejected");
                        File.WriteAllBytes(cfg,expected);File.WriteAllBytes(ini,new byte[0]);
                        Assert(!valid(),"empty settings rejected");
                        File.Delete(ini);Assert(!valid(),"missing settings rejected");
                    }finally{File.WriteAllBytes(cfg,expected);File.WriteAllBytes(ini,settings);}
                    return 0;
                }
                if(args[0]=="missing"){
                    if(args.Length!=3||!File.Exists(Path.Combine(app.Root,"fixtures-only")))throw new Exception("Test folder required");
                    app.Tools();Directory.CreateDirectory(app.Cache);Directory.CreateDirectory(app.Mods);
                    var p=Catalog.Deps.First(x=>x.id=="P3R.UEToolkit");
                    var folder=Path.Combine(app.Mods,p.id);
                    string cached=Path.Combine(app.Cache,p.sha256+".7z");
                    File.Copy(args[2],cached,true);app.EnsureDependency(p,8,false);
                    Assert(app.Check(folder,p.id,p.version),"dependency installed");
                    var dll=Path.Combine(folder,p.id+".dll");
                    File.Delete(dll);
                    Assert(!app.Check(folder,p.id,p.version),"missing module detected");
                    File.Copy(args[2],cached,true);app.EnsureDependency(p,8,false);
                    Assert(File.Exists(dll)&&app.Check(folder,p.id,p.version),"missing module repaired");
                    return 0;
                }
                if(args[0]=="swap"){
                    if(args.Length!=3||!File.Exists(Path.Combine(app.Root,"fixtures-only")))throw new Exception("Test folder required");
                    app.Tools();Directory.CreateDirectory(app.Cache);Directory.CreateDirectory(app.Mods);
                    Action<string,bool> deploy=(ver,old)=>{
                        var archive=Path.Combine(args[2],ver+".7z");
                        var p=new Package{id=Catalog.Mod,version=ver,size=new FileInfo(archive).Length,url="test.7z",sha256=Catalog.Hash(archive,CancellationToken.None)};
                        File.Copy(archive,Path.Combine(app.Cache,p.sha256+".7z"),true);
                        app.Install(p,app.Current,old,0);
                    };
                    deploy("2.7.0",false);Assert(app.VersionNow=="2.7.0","fixture installed");
                    deploy("2.8.1",true);Assert(app.VersionNow=="2.8.1"&&app.VersionPrior=="2.7.0","staged switch");
                    try{deploy("2.9.0",true);throw new Exception("accepted invalid fixture");}catch(InvalidDataException){}
                    Assert(app.VersionNow=="2.8.1"&&app.VersionPrior=="2.7.0","invalid update preserved current + backup");
                    app.Restore();Assert(app.VersionNow=="2.7.0"&&app.VersionPrior=="2.8.1","rollback");
                    app.Restore();Assert(app.VersionNow=="2.8.1","undo rollback");
                    Directory.Move(app.Current,Path.Combine(app.Root,"Swap"));app.Recover();
                    Assert(app.VersionNow=="2.7.0"&&app.VersionPrior=="2.8.1","interrupted swap recovery");
                    return 0;
                }
                if(args[0]=="online"){
                    var remote=app.Network.Remote(null);Console.WriteLine(Catalog.Encode(remote));return 0;
                }
                if(args[0]=="asset"){
                    var d=Catalog.Deps.First(x=>x.id=="P3R.UEToolkit");app.Network.Get(d,Path.Combine(app.Root,"sample.7z"));return 0;
                }
                if(args[0]=="test"){
                    bool blocked=false;
                    try{Installer.Inside(app.Root,@"..\evil");}catch(InvalidDataException){blocked=true;} Assert(blocked,"path guard");
                    Assert(Catalog.Parse(Catalog.Json<Release>(File.ReadAllText("evidence/release.json"))).version=="2.8.1","release");
                    bool noDigest=false;try{
                        var rel=Catalog.Json<Release>(File.ReadAllText("evidence/release.json"));rel.assets[0].digest=null;Catalog.Parse(rel);
                    }catch(InvalidDataException){noDigest=true;}Assert(noDigest,"reject missing digest");
                    Game.Shared=Path.Combine(app.Root,"shared.json");
                    File.WriteAllText(Game.Shared,"{ \"test\" : true }",Encoding.UTF8);
                    var original=File.ReadAllBytes(Game.Shared);
                    Game.BeginShared(app);Game.RestoreShared(app);
                    Assert(original.SequenceEqual(File.ReadAllBytes(Game.Shared)),"restore existing file exactly");
                    File.Delete(Game.Shared);Game.BeginShared(app);Game.RestoreShared(app);
                    Assert(!File.Exists(Game.Shared),"restore absent file");
                    return 0;
                }
                Console.WriteLine("Missing = "+String.Join(",",Runtimes.Missing()));
                if(args[0]!="reuse")Assert(Catalog.Packed,"complete payload");Assert(Runtimes.Missing().Length==0,"existing runtimes");
                var exe=Game.Find(app);Assert(Game.Valid(exe),exe);
                Assert(Path.GetFileName(Game.OriginalStart().FileName)=="steam.exe"&&Game.OriginalStart().Arguments=="-applaunch 2161700","original uses only Steam");
                var launch=Game.HostStart(app,false);
                Assert(Path.GetFileName(launch.FileName)=="dotnet.exe"&&launch.Arguments.EndsWith("FeMC.Host.dll\" --play"),"standalone host, no manager");
                app.Prepare(exe,null,false);
                Assert(!Directory.GetFiles(app.Home,"*.exe",SearchOption.AllDirectories).Any(),"no EXE in core");
                Assert(!File.Exists(Path.Combine(app.Home,"Reloaded-II.dll")),"no manager UI");
                var saved=File.Exists(Game.Shared)?File.ReadAllBytes(Game.Shared):null;
                Game.CheckHost(app,exe);
                Assert(saved==null?!File.Exists(Game.Shared):saved.SequenceEqual(File.ReadAllBytes(Game.Shared)),"shared profile restored");
                Assert(app.Installed,"install");Assert(File.Exists(app.AppConfig),"app config");
                Assert(Directory.GetDirectories(app.Mods).Length==23,"23 mods");
                Console.WriteLine(File.ReadAllText(app.AppConfig));
                return 0;
            }catch(Exception ex){Console.WriteLine(ex);return 1;}
        }
    }
}
