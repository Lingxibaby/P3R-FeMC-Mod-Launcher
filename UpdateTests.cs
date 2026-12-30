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
            Assert(data.Count(f=>f.Compare>0)==1&&data.Single(f=>f.Compare>0).Mod.version=="2.8.1","only FeMC is newer in fixtures");
            Assert(data.Where(f=>f.Item.Id!=Catalog.Mod).All(f=>f.Latest==f.Item.Bundled),"all 23 versions match packages, including untagged/digestless assets");
            calls=0;data.Clear();scan.Check(rows,true,data.Add);
            Assert(calls==1&&data.Count(f=>f.Cached)==23&&data.Single(f=>!f.Cached).Mod!=null,"cache read, fresh FeMC metadata");
            var loader=rows[1];var rel=Catalog.Json<Release>(Fixture(loader.Repo));
            rel.tag_name="v1.33.0";
            var core=rel.assets.Single(a=>a.name=="Release.zip");
            core.browser_download_url=loader.Page+"/download/v1.33.0/Release.zip";
            Assert(Scanner.Resolve(loader,rel,null).Compare>0,"new core detected");
            rel.prerelease=true;Invalid(()=>Scanner.Resolve(loader,rel,null),"skip pre-release");
            rel.prerelease=false;core.name="Release1.32.0_to_1.33.0.zip";
            Invalid(()=>Scanner.Resolve(loader,rel,null),"skip core delta");
            var bgme=rows.First(c=>c.Id=="BGME.Framework.P3R");
            var other=rows.First(c=>c.Id=="BGME.Framework.API");
            rel=Catalog.Json<Release>(Fixture(bgme.Repo));
            var asset=rel.assets.Single(a=>a.name=="BGME.Framework.P3R4.1.1.7z");
            asset.name="BGME.Framework.P3R4.10.0.7z";asset.browser_download_url=bgme.Page+"/download/"+rel.tag_name+"/"+asset.name;
            Assert(Scanner.Resolve(bgme,rel,null).Compare>0&&Scanner.Resolve(other,rel,null).Compare==0,"same repository, distinct modules and numeric versions");
            bgme.Local="4.12.0";Assert(Scanner.Resolve(bgme,rel,null).Compare<0,"local newer");
            asset.name="BGME.Framework.P3R4.1.1_to_4.10.0.7z";asset.browser_download_url=bgme.Page+"/download/"+rel.tag_name+"/"+asset.name;
            Invalid(()=>Scanner.Resolve(bgme,rel,null),"reject delta and other modules");
            var banana=rows.Single(c=>c.Id==Component.Fix);
            var files=Catalog.Json<Scanner.Listing>(Fixture(banana.Repo));
            foreach(var a in files._aFiles.Where(a=>a._bIsArchived==true))a._sFile="universal_skeleton_fix9_0_0.7z";
            Assert(Scanner.Resolve(banana,null,files).Latest=="3.0.1","ignore archived files");
            data.Clear();
            new Scanner(temp,CancellationToken.None,u=>u.Contains("BGME/releases/")?"{}":fixture(u)).Check(rows,false,data.Add);
            Assert(data.Count==24&&data.Count(f=>f.Error!=null&&f.Status=="检查失败")==2,"failed source isolated, no false positives");
            var cancelled=new CancellationTokenSource();cancelled.Cancel();
            try{new Scanner(temp,cancelled.Token,fixture).Check(rows,false,f=>{});throw new Exception("Ignored cancellation");}
            catch(OperationCanceledException){Assert(true,"cancellation");}
            return 0;
        }
    }
}
