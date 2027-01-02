using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Threading;

namespace Femc {
    internal static class UpdateTests {
        static void Assert(bool ok,string msg){if(!ok)throw new Exception(msg);Console.WriteLine("OK  "+msg);}
        static string Fixture(string repo){return File.ReadAllText("evidence/v21/fixtures/"+repo.Replace('/','_')+".json");}
        static void Invalid(Action fn,string what){
            try{fn();}catch(InvalidDataException){Assert(true,what);return;}
            throw new Exception("Not rejected: "+what);
        }
        internal static int Run(Installer temp,bool live){
            if(!File.Exists(Path.Combine(temp.Root,"fixtures-only")))throw new Exception("Use a separate test directory");
            var rows=Component.All(live?new Installer(Installer.DefaultDir,CancellationToken.None,(a,b)=>{}):temp);
            Assert(rows.Length==24&&rows.Select(c=>c.Repo).Distinct().Count()==22,"24 components, 22 sources");
            int calls=0;
            Func<string,string> fixture=url=>{
                Interlocked.Increment(ref calls);
                return Fixture(url.Contains("gamebanana")?Component.Banana:url.Split(new[]{"/repos/","/releases"},StringSplitOptions.None)[1]);
            };
            var data=new List<Finding>();
            var scan=new Scanner(temp,CancellationToken.None,live?null:fixture);
            scan.Check(rows,false,f=>{
                Console.WriteLine(f.Item.Id+"   "+f.Item.Local+" -> "+(f.Latest??"?")+"   "+f.Status+" "+f.Error+(f.PageOnly?"[release page]":""));
                data.Add(f);
            });
            Assert(data.Count==24,"all 24 returned");
            Assert(data.All(f=>f.Error==null),"no errors");
            if(live)return 0;
            Assert(calls==22,"deduplicated fetches");
            foreach(var c in rows.Where(c=>c.Repo!=Component.Banana)){
                var release=Catalog.Json<Release>(Fixture(c.Repo));
                var html=String.Join("\n",release.assets.Select(a=>"<a href=\""+new Uri(a.browser_download_url).AbsolutePath+"\">file</a>"));
                var info=new Scanner.PageInfo(c.Repo,new Uri(c.Page+"/tag/"+release.tag_name),html).Check(c);
                if(info.Latest!=data.Single(f=>f.Item==c).Latest||!info.PageOnly||info.Mod!=null)
                    throw new Exception("read-only release page "+c.Id);
            }
            Assert(true,"public file names alone cannot authorize a download");
            var known=Catalog.Parse(Catalog.Json<Release>(Fixture(Catalog.Repo)));
            var knownLink=new Uri(known.url).AbsolutePath;
            Func<string,Finding> page=sha=>new Scanner.PageInfo(Catalog.Repo,new Uri(Catalog.Page+"/tag/"+known.version),
                "<a href=\""+knownLink+"\">File</a> sha256:"+sha).Check(rows[0]);
            var offer=page(known.sha256).Mod;
            Assert(offer!=null&&offer.url==known.url&&offer.size==known.size&&offer.sha256==known.sha256,"embedded metadata matches GitHub release");
            Assert(page(new string('e',64)).Mod==null,"different public digest cannot authorize a download");
            Invalid(()=>Scanner.PageInfo.Tag(Catalog.Repo,new Uri("https://example.org/other/releases/tag/2.9.1")),"unexpected final page");
            Invalid(()=>new Scanner.PageInfo(Catalog.Repo,new Uri(Catalog.Page+"/tag/2.8.1"),"<a href=\"/other/repo/releases/download/2.8.1/Femc_Project2.8.1.7z\">").Check(rows[0]),"wrong release page asset");
            Assert(data.All(f=>f.Item.IsBundled&&f.Item.Local==f.Item.Bundled),"clean install uses bundled versions");
            var main=data.Single(f=>f.Item.Id==Catalog.Mod);
            Assert(main.Item.Local=="2.8.1"&&main.Compare==0&&data.All(f=>f.Compare<=0),"no false update for a fresh 2.8.1 install");
            main.Item.Local="2.7.0";
            Assert(data.Count(f=>f.Compare>0)==1&&main.Compare>0&&main.Mod.version=="2.8.1","FeMC upgrade from 2.7.0");
            main.Item.Local=main.Item.Bundled;
            var hooks=data.Single(f=>f.Item.Id=="reloaded.sharedlib.hooks");
            var ef=data.Single(f=>f.Item.Id=="p3rpc.eventframework");
            Assert(hooks.Item.Local=="1.16.4"&&hooks.Latest=="1.16.3"&&hooks.Compare<0&&
                   ef.Item.Local=="1.3.1"&&ef.Latest=="1.3.0"&&ef.Compare<0,"older dependency snapshots cannot trigger downgrades");
            Assert(data.Where(f=>f!=hooks&&f!=ef).All(f=>f.Latest==f.Item.Bundled),"all other versions match packages, including untagged/digestless assets");
            Assert(data.Single(f=>f.Item.Id==Component.Loader).Mod.sha256.Length==64,"verified loader archive");
            Assert(ef.Mod!=null&&ef.Mod.sha256!=null&&ef.Mod.sha256.Length==64&&ef.Mod.url.EndsWith("/p3rpc.eventframework1.3.0.7z"),"GitHub dependency resolves verified package");
            Assert(data.Count(f=>f.Item.IsDependency&&f.Mod!=null)==19,"18 GitHub SHA-256 deps + 1 GameBanana MD5 dep resolved");
            Assert(hooks.Mod==null,"digestless GitHub asset stays version-only");
            var fixFinding=data.Single(f=>f.Item.Id==Component.Fix);
            Assert(fixFinding.Mod!=null&&fixFinding.Mod.md5=="b16bd14eda47c31b38123e02dc6ebaf3"&&fixFinding.Mod.ext==".7z"&&fixFinding.Mod.size==4606410,"GameBanana dependency resolves MD5 package");
            calls=0;data.Clear();scan.Check(rows,true,data.Add);
            Assert(calls==1&&data.Count(f=>f.Cached)==23&&data.Single(f=>!f.Cached).Mod!=null,"cache read, fresh FeMC metadata");
            var efComp=rows.Single(c=>c.Id=="p3rpc.eventframework");
            var savedLocal=efComp.Local;
            efComp.Local="1.2.0";
            calls=0;data.Clear();scan.Check(rows,true,data.Add);
            var efRefreshed=data.Single(f=>f.Item==efComp);
            Assert(calls==2&&!efRefreshed.Cached&&efRefreshed.Mod!=null&&efRefreshed.Mod.sha256.Length==64,"outdated cached dependency fetches fresh metadata");
            efComp.Local=savedLocal;
            var loader=rows[1];var rel=Catalog.Json<Release>(Fixture(loader.Repo));
            rel.tag_name="v1.33.0";
            var core=rel.assets.Single(a=>a.name=="Release.zip");
            core.browser_download_url=loader.Page+"/download/v1.33.0/Release.zip";
            var coreFinding=Scanner.Resolve(loader,rel,null);
            Assert(coreFinding.Compare>0&&coreFinding.Mod!=null&&coreFinding.Mod.id==Component.Loader&&coreFinding.Mod.Extension==".zip","new core has a verified installer");
            core.digest=null;
            Assert(Scanner.Resolve(loader,rel,null).Mod==null,"unknown core without digest is not installable");
            var markup="<li><a href=\"/Reloaded-Project/Reloaded-II/releases/download/v1.33.0/Release.zip\">Release.zip</a></li>";
            Func<string,Finding> parseCore=html=>new Scanner.PageInfo(Component.EngineRepo,
                new Uri(loader.Page+"/tag/v1.33.0"),html).Check(loader,u=>20384779);
            Assert(parseCore(markup+"<li>sha256:"+new string('b',64)+"</li>").Mod==null,"no digest from adjacent assets");
            Assert(parseCore(markup.Replace("</li>"," sha256:"+new string('b',64)+"</li>")).Mod!=null,"bound SHA-256 and exact size from official release page");
            rel.prerelease=true;Invalid(()=>Scanner.Resolve(loader,rel,null),"skip pre-release");
            rel.prerelease=false;core.name="Release1.32.0_to_1.33.0.zip";
            Invalid(()=>Scanner.Resolve(loader,rel,null),"skip core delta");
            var bgme=rows.First(c=>c.Id=="BGME.Framework.P3R");
            var other=rows.First(c=>c.Id=="BGME.Framework.API");
            rel=Catalog.Json<Release>(Fixture(bgme.Repo));
            var asset=rel.assets.Single(a=>a.name=="BGME.Framework.P3R4.1.1.7z");
            asset.name="BGME.Framework.P3R4.10.0.7z";asset.browser_download_url=bgme.Page+"/download/"+rel.tag_name+"/"+asset.name;
            var bgmeFinding=Scanner.Resolve(bgme,rel,null);
            var apiFinding=Scanner.Resolve(other,rel,null);
            Assert(bgmeFinding.Compare>0&&bgmeFinding.Mod!=null&&bgmeFinding.Mod.version=="4.10.0"&&apiFinding.Compare==0&&apiFinding.Mod!=null&&apiFinding.Mod.id==other.Id,"same repository, distinct modules, numeric versions and packages");
            asset.digest=null;
            var noDigestDep=Scanner.Resolve(bgme,rel,null);
            Assert(noDigestDep.Compare>0&&noDigestDep.Mod==null,"dependency without SHA-256 reports version without download");
            bgme.Local="4.12.0";Assert(Scanner.Resolve(bgme,rel,null).Compare<0,"local newer");
            asset.name="BGME.Framework.P3R4.1.1_to_4.10.0.7z";asset.browser_download_url=bgme.Page+"/download/"+rel.tag_name+"/"+asset.name;
            Invalid(()=>Scanner.Resolve(bgme,rel,null),"reject delta and other modules");
            var banana=rows.Single(c=>c.Id==Component.Fix);
            var files=Catalog.Json<Scanner.Listing>(Fixture(banana.Repo));
            foreach(var a in files._aFiles.Where(a=>a._bIsArchived==true))a._sFile="universal_skeleton_fix9_0_0.7z";
            var bananaFinding=Scanner.Resolve(banana,null,files);
            Assert(bananaFinding.Latest=="3.0.1"&&bananaFinding.Mod!=null&&bananaFinding.Mod.md5!=null,"ignore archived files and resolve MD5");
            files._aFiles.Single(a=>a._sDownloadUrl=="https://gamebanana.com/dl/1727123")._sMd5Checksum="";
            var bananaNoMd5=Scanner.Resolve(banana,null,files);
            Assert(bananaNoMd5.Latest=="3.0.1"&&bananaNoMd5.Mod==null,"GameBanana without MD5 stays version-only");
            data.Clear();
            new Scanner(temp,CancellationToken.None,u=>u.Contains("BGME/releases/")?"{}":fixture(u)).Check(rows,false,data.Add);
            Assert(data.Count==24&&data.Count(f=>f.Error!=null&&f.Status=="检查失败")==2,"failed source isolated, no false positives");
            var cancelled=new CancellationTokenSource();cancelled.Cancel();
            try{new Scanner(temp,cancelled.Token,fixture).Check(rows,false,f=>{});throw new Exception("Ignored cancellation");}
            catch(OperationCanceledException){Assert(true,"cancellation");}
            // Use the actual x64 core in a fresh, disposable test profile.
            temp.EnsureCore(false);
            var patch=Scanner.LocalUpdate(loader);
            Assert(Installer.HasLocalCore(patch)&&temp.CoreVersionNow==Catalog.CoreVersion,"bundled core and verified patch");
            var wrong=Catalog.Json<Package>(Catalog.Encode(patch));wrong.sha256=new string('f',64);
            Invalid(()=>temp.UpdateCore(wrong),"refuse a changed loader digest");
            Assert(temp.CoreVersionNow==Catalog.CoreVersion,"invalid upgrade preserved loader");
            temp.UpdateDependencies(null,new[]{patch});
            Assert(temp.CoreVersionNow==Installer.PatchVersion&&temp.CoreBackupVersion==Catalog.CoreVersion,"core update with rollback");
            temp.EnsureCore(false);
            Assert(temp.CoreVersionNow==Installer.PatchVersion,"keep upgraded core during launch preparation");
            var dll=Path.Combine(temp.Home,"Loader","X64","Reloaded.Mod.Loader.dll");
            File.WriteAllText(dll,"damaged test fixture");
            temp.EnsureCore(false);
            Assert(temp.CoreVersionNow==Installer.PatchVersion,"repair with current engine");
            temp.RestoreDependency(null,Component.Loader);
            Assert(temp.CoreVersionNow==Catalog.CoreVersion&&temp.CoreBackupVersion==Installer.PatchVersion,"restore previous core");
            temp.RestoreCore();
            Assert(temp.CoreVersionNow==Installer.PatchVersion,"reversible core rollback");
            // Verify topological ordering, cycle rejection, preservation of updated dependencies, and rollback.
            var defaultOrder=Game.ResolveOrder(temp);
            Assert(defaultOrder.Count==23&&defaultOrder.Last()==Catalog.Mod&&defaultOrder.IndexOf("p3rpc.essentials")==defaultOrder.IndexOf("UnrealEssentials")+1,"default load order preserved");
            var reordered=Game.ResolveOrder(temp,"p3rpc.essentials",new[]{"Reloaded.Memory.SigScan.ReloadedII","reloaded.sharedlib.hooks","UnrealEssentials","SharedScans.Reloaded"});
            Assert(reordered.IndexOf("p3rpc.essentials")>reordered.IndexOf("SharedScans.Reloaded"),"updated dependency reorders cleanly");
            Invalid(()=>Game.ResolveOrder(temp,"reloaded.sharedlib.hooks",new[]{"P3R.CostumeFramework"}),"cycle rejected");
            Invalid(()=>Game.ResolveOrder(temp,"p3rpc.eventframework",new[]{"unknown.mod"}),"unknown dependency rejected");
            string modDir=Path.Combine(temp.Mods,"p3rpc.eventframework");
            string backDir=temp.DependencyBackup("p3rpc.eventframework");
            Action<string,string> seed=(dir,ver)=>{
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir,"p3rpc.eventframework.dll"),"dll-"+ver);
                File.WriteAllText(Path.Combine(dir,"ModConfig.json"),"{\"ModId\":\"p3rpc.eventframework\",\"ModVersion\":\""+ver+"\",\"ModDll\":\"p3rpc.eventframework.dll\",\"ModDependencies\":[\"reloaded.sharedlib.hooks\"]}");
                dir=Path.GetFullPath(dir);
                var entries=Directory.GetFiles(dir,"*",SearchOption.AllDirectories).Select(p=>new FileInfo(p).Length+"|"+p.Substring(dir.Length+1)).ToArray();
                File.WriteAllLines(Path.Combine(dir,".femc-files"),entries,Installer.Utf8);
            };
            seed(modDir,"1.3.1");seed(backDir,"1.3.0");
            temp.EnsureDependency(ef.Mod,11,false);
            temp.EnsureDependency(Catalog.Dependency("p3rpc.eventframework"),11,false);
            Assert(Installer.VersionAt(modDir,"p3rpc.eventframework")=="1.3.1"&&temp.DependencyBackupVersion("p3rpc.eventframework")=="1.3.0","EnsureDependency preserves newer intact dependency");
            temp.RestoreDependency(null,"p3rpc.eventframework");
            Assert(Installer.VersionAt(modDir,"p3rpc.eventframework")=="1.3.0"&&temp.DependencyBackupVersion("p3rpc.eventframework")=="1.3.1","dependency rollback swaps cleanly");
            temp.RestoreDependency(null,"p3rpc.eventframework");
            Assert(Installer.VersionAt(modDir,"p3rpc.eventframework")=="1.3.1"&&temp.DependencyBackupVersion("p3rpc.eventframework")=="1.3.0","dependency rollback is reversible");
            Directory.CreateDirectory(temp.DepSwap);
            Directory.Move(modDir,Path.Combine(temp.DepSwap,"p3rpc.eventframework"));
            temp.Recover();
            Assert(Installer.VersionAt(modDir,"p3rpc.eventframework")=="1.3.0"&&temp.DependencyBackupVersion("p3rpc.eventframework")=="1.3.1","interrupted dependency swap recovered");
            return 0;
        }
    }
}
