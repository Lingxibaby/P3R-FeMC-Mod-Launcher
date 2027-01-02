using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Femc {
    internal sealed class Component {
        internal const string Loader="Reloaded-II", EngineRepo="Reloaded-Project/Reloaded-II";
        internal const string Banana="593280", Fix="p3rpc.skins.universalskeletonfix";
        internal string Id, Repo, Prefix, Local, Bundled;
        internal bool IsBundled;
        internal bool IsDependency {get{return Id!=Catalog.Mod&&Id!=Loader;}}
        internal string Name {
            get {
                if(Id==Catalog.Mod)return I18n.T("FeMC 主模组");
                if(Id==Loader)return I18n.T("加载核心  ·  Reloaded-II");
                if(Id==Fix)return "Universal Skeleton Fix";
                if(Id=="reloaded.universal.fileemulationframework")return "File Emulation Framework";
                return Id;
            }
        }
        internal string Page {get{return Repo==Banana?"https://gamebanana.com/mods/"+Banana:"https://github.com/"+Repo+"/releases";}}
        internal void ReadLocal(Installer app){
            Local=null; IsBundled=false;
            try{
                if(Id==Loader){
                    string dll=Path.Combine(app.Home,@"Loader\X64\Reloaded.Mod.Loader.dll");
                    if(File.Exists(dll))Local=FileVersionInfo.GetVersionInfo(dll).ProductVersion.Split('+')[0];
                    else IsBundled=true;
                }else{
                    string dir=Path.Combine(app.Mods,Id);
                    if(!Directory.Exists(dir))IsBundled=true;
                    else{
                        var m=Catalog.Json<Manifest>(File.ReadAllText(Path.Combine(dir,"ModConfig.json")));
                        if(String.Equals(m.ModId,Id,StringComparison.OrdinalIgnoreCase))Local=m.ModVersion;
                    }
                }
            }catch{}
            if(IsBundled)Local=Bundled;
            if(!Catalog.ValidVersion(Local))Local=null;
        }
        internal static Component[] All(Installer app){
            var rows=new List<Component>{
                new Component{Id=Catalog.Mod,Repo=Catalog.Repo,Bundled=Catalog.BaseVersion},
                new Component{Id=Loader,Repo=EngineRepo,Bundled=Catalog.CoreVersion}
            };
            foreach(var pkg in Catalog.Deps){
                var c=new Component{Id=pkg.id,Bundled=pkg.version};
                if(pkg.id==Fix)c.Repo=Banana;
                else{
                    // A repository may ship several mods under a single, unrelated tag.
                    var uri=new Uri(pkg.url);
                    string file=Path.GetFileNameWithoutExtension(uri.AbsolutePath);
                    if(uri.Host!="github.com"||!file.EndsWith(pkg.version,StringComparison.Ordinal))throw new InvalidDataException(pkg.id);
                    c.Repo=uri.Segments[1]+uri.Segments[2].TrimEnd('/');
                    c.Prefix=file.Substring(0,file.Length-pkg.version.Length);
                }
                rows.Add(c);
            }
            foreach(var c in rows)c.ReadLocal(app);
            return rows.ToArray();
        }
    }
    internal sealed class Finding {
        public Component Item;
        public string Latest,Error;
        public Package Mod;
        public long Utc;
        public bool Cached,PageOnly;
        internal static Version Number(string text){
            var v=new Version(text);
            return new Version(v.Major,v.Minor,v.Build,Math.Max(0,v.Revision));
        }
        public int Compare {get{return Latest==null||Item.Local==null?0:Number(Latest).CompareTo(Number(Item.Local));}}
        public string Status {get{return Error!=null?I18n.T("检查失败"):Item.Local==null?I18n.T("待修复"):Compare>0?I18n.T("有新版"):Compare<0?I18n.T("本地较新"):I18n.T("已是最新");}}
    }
    internal sealed class Scanner {
        readonly CancellationToken ct;
        readonly Func<string,string> read;
        readonly Fetch network;
        readonly bool live;
        volatile bool apiLimited;
        readonly Installer app;
        readonly string cache;
        // Cache is for version display only. Package URLs and hashes never come from disk.
        public sealed class Stamp {public string id,repo,version;public long utc;}
        public sealed class Listing {
            public Entry[] _aFiles {get;set;}
            public sealed class Entry {
                public string _sFile {get;set;}
                public string _sDownloadUrl {get;set;}
                public bool? _bIsArchived {get;set;}
                public long? _nFilesize {get;set;}
                public string _sMd5Checksum {get;set;}
            }
        }
        public Scanner(Installer app,CancellationToken ct,Func<string,string> read=null){
            this.ct=ct;this.app=app;
            network=new Fetch(ct,(a,b)=>{});
            live=read==null;
            this.read=read??network.ReadJson;
            cache=Path.Combine(app.Root,"version-check-v1.json");
        }
        // Exact official asset records. Some older GitHub releases predate SHA-256
        // metadata. Only these exact version/URL pairs may use local integrity data.
        static readonly Package[] known={
            Catalog.KnownUpdate,
            new Package{id=Component.Loader,version="1.32.0",size=25181273,
                url="https://github.com/Reloaded-Project/Reloaded-II/releases/download/1.32.0/Release.zip",
                sha256="68a7018c142443a0ccbd925315742c09ea6f1ede709b333e96f5bffb3aab2da3"},
            new Package{id=Component.Loader,version="1.32.1",size=20384779,
                url="https://github.com/Reloaded-Project/Reloaded-II/releases/download/1.32.1/Release.zip",
                sha256="2f285607c44b7e7b05bdaf4e6799ff95b26358ea8e5492b428b59e23e81546c4"},
            new Package{id="reloaded.sharedlib.hooks",version="1.16.4",size=747590,
                url="https://github.com/Sewer56/Reloaded.SharedLib.Hooks.ReloadedII/releases/download/1.16.4/Reloaded.Hooks.ReloadedII1.16.4.7z",
                sha256="3ddf6e76e9bbc263661c305c3b66702ddd4925c840a5103b173b8548d52f0fb0"},
            new Package{id="p3rpc.eventframework",version="1.3.1",size=2346140,
                url="https://github.com/rirurin/riri.eventframework/releases/download/1.3.1/p3rpc.eventframework1.3.1.7z",
                sha256="04d28dece0c7007d430f156e3cdef41b360ae7503fad8f7aab6eaeca2ae08fc9"}
        };
        static Package Pinned(Component c,string version,string url){
            return known.Concat(Catalog.Deps).FirstOrDefault(p=>p.id==c.Id&&p.version==version&&p.url==url);
        }
        static bool HasDigest(string value){
            return Regex.IsMatch(value??"",@"\Asha256:[0-9a-fA-F]{64}\z");
        }
        static bool ValidTag(string value){
            return Regex.IsMatch(value??"",@"\A[vV]?[0-9]{1,5}(?:\.[0-9]{1,5}){1,3}\z");
        }
        static string AssetVersion(Component c,string tag,string name){
            if(!ValidTag(tag)||String.IsNullOrEmpty(name))return null;
            string version=tag.TrimStart('v','V');
            if(c.Id==Component.Loader)return c.Repo==Component.EngineRepo&&Catalog.ValidVersion(version)&&name=="Release.zip"?version:null;
            if(c.Id==Catalog.Mod)return c.Repo==Catalog.Repo&&Catalog.ValidVersion(version)&&
                Regex.IsMatch(name,@"\AFemc[_.-]?Project[_.-]?v?"+Regex.Escape(version)+@"\.(?:7z|zip)\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)?version:null;
            if(String.IsNullOrEmpty(c.Prefix))return null;
            var m=Regex.Match(name,@"\A"+Regex.Escape(c.Prefix)+@"[._-]?v?(?<ver>[0-9]{1,5}(?:\.[0-9]{1,5}){2,3})\.(?:7z|zip)\z",
                RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            return m.Success?m.Groups["ver"].Value:null;
        }
        // Match on the full asset name, not on the release tag of a multi-mod repository.
        static Release.Asset Choose(Component c,string tag,IEnumerable<Release.Asset> assets,Finding f){
            string path=c.Page+"/download/"+tag+"/";
            var best=assets.Where(a=>a!=null&&a.browser_download_url==path+a.name)
                .Select(a=>new{Asset=a,Version=AssetVersion(c,tag,a.name)})
                .Where(x=>x.Version!=null).OrderByDescending(x=>Finding.Number(x.Version))
                .ThenByDescending(x=>HasDigest(x.Asset.digest)).FirstOrDefault();
            if(best==null)throw new InvalidDataException(I18n.T("没找到对应的完整发布包，请查看发布页。"));
            f.Latest=best.Version;
            return best.Asset;
        }
        static Package VerifiedAsset(Finding f,Release.Asset a,string notes,Func<string,long> sizeFor){
            var c=f.Item;
            var pin=Pinned(c,f.Latest,a.browser_download_url);
            long size=a.size;
            string digest=a.digest;
            if(pin!=null){
                if(size!=0&&size!=pin.size)return null;
                if(!String.IsNullOrEmpty(digest)&&!String.Equals(digest,"sha256:"+pin.sha256,StringComparison.OrdinalIgnoreCase))return null;
                if(String.IsNullOrEmpty(digest)&&c.Id!=Catalog.Mod&&f.Compare>0)digest="sha256:"+pin.sha256;
                size=pin.size;
            }
            if(!HasDigest(digest))return null;
            if(size==0&&sizeFor!=null&&f.Compare>0)size=sizeFor(a.browser_download_url);
            if(size<=0||size>4500000000L)return null;
            string alt=Regex.IsMatch(a.url??"",@"\Ahttps://api[.]github[.]com/repos/"+Regex.Escape(c.Repo)+@"/releases/assets/[0-9]+\z")?a.url:null;
            return new Package{id=c.Id,version=f.Latest,size=size,url=a.browser_download_url,api=alt,notes=notes??"",
                sha256=digest.Substring(7).ToLowerInvariant(),ext=Path.GetExtension(a.name).ToLowerInvariant()};
        }
        internal static Finding Resolve(Component c,Release r,Listing files){
            var f=new Finding{Item=c,Utc=DateTime.UtcNow.Ticks};
            if(c.Repo==Component.Banana){
                if(files==null||files._aFiles==null)throw new InvalidDataException(I18n.T("未找到可用的发布清单。"));
                var regex=new Regex(@"^universal_skeleton_fix(?:__modders_little_helpers)?_?v?(?<ver>\d{1,5}(?:[._]\d{1,5}){2})(?:_[0-9a-f]{5})?\.(?<ext>7z|zip)$",
                    RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
                var best=files._aFiles
                    .Where(a=>a!=null&&a._bIsArchived==false&&
                        Regex.IsMatch(a._sDownloadUrl??"",@"^https://gamebanana\.com/dl/[0-9]+$"))
                    .Select(a=>new{Entry=a,Match=regex.Match(a._sFile??"")})
                    .Where(x=>x.Match.Success)
                    .Select(x=>new{x.Entry,Version=x.Match.Groups["ver"].Value.Replace('_','.'),Ext="."+x.Match.Groups["ext"].Value.ToLowerInvariant()})
                    .Where(x=>Catalog.ValidVersion(x.Version))
                    .OrderByDescending(x=>Finding.Number(x.Version))
                    .FirstOrDefault();
                if(best==null)throw new InvalidDataException(I18n.T("没找到对应的完整发布包，请查看发布页。"));
                f.Latest=best.Version;
                long size=best.Entry._nFilesize??0;
                if(size>0&&size<=4500000000L&&Regex.IsMatch(best.Entry._sMd5Checksum??"","^[0-9a-fA-F]{32}$")){
                    f.Mod=new Package{
                        id=c.Id,version=best.Version,size=size,url=best.Entry._sDownloadUrl,
                        md5=best.Entry._sMd5Checksum.ToLowerInvariant(),ext=best.Ext,notes=""
                    };
                }
                return f;
            }
            if(r==null||r.draft||r.prerelease||r.assets==null)throw new InvalidDataException(I18n.T("没有找到正式发布包。"));
            var asset=Choose(c,r.tag_name,r.assets.Where(a=>a!=null&&a.size>0),f);
            f.Mod=VerifiedAsset(f,asset,r.body,null);
            return f;
        }
        internal static Package LocalUpdate(Component c){
            return known.FirstOrDefault(p=>p.id==c.Id && p.version==Installer.PatchVersion && p.id==Component.Loader);
        }
        internal sealed class PageInfo {
            readonly string tag;
            readonly Release.Asset[] assets;
            internal PageInfo(string repo,Uri final,string html){
                tag=Tag(repo,final);
                string prefix="/"+repo+"/releases/download/"+tag+"/";
                var files=new List<Release.Asset>();
                // Bind a checksum only to the link in its own asset row. Never borrow
                // a checksum from an adjacent delta, source archive or different mod.
                foreach(string row in Regex.Split(html,@"</li\s*>",RegexOptions.IgnoreCase)){
                    var links=Regex.Matches(row,@"\bhref\s*=\s*[""']"+Regex.Escape(prefix)+@"(?<file>[\w.-]{1,180})[""']",RegexOptions.IgnoreCase);
                    foreach(Match link in links){
                        string name=link.Groups["file"].Value;
                        string digest=null;
                        if(links.Count==1){
                            var digests=Regex.Matches(row,@"\bsha256:[a-f0-9]{64}(?![a-z0-9])",RegexOptions.IgnoreCase)
                                .Cast<Match>().Select(m=>m.Value.ToLowerInvariant()).Distinct().ToArray();
                            if(digests.Length>1)continue;
                            if(digests.Length==1)digest=digests[0];
                        }
                        files.Add(new Release.Asset{name=name,digest=digest,browser_download_url="https://github.com"+prefix+name});
                    }
                }
                assets=files.ToArray();
            }
            internal static string Tag(string repo,Uri final){
                string start="https://github.com/"+repo+"/releases/tag/";
                if(final==null||!final.AbsoluteUri.StartsWith(start,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(I18n.T("无法确认最新正式版页面。"));
                string tag=final.AbsoluteUri.Substring(start.Length);
                if(!ValidTag(tag))throw new InvalidDataException(I18n.T("无法确认正式版标签。"));
                return tag;
            }
            internal Finding Check(Component c,Func<string,long> sizeFor=null){
                var f=new Finding{Item=c,Utc=DateTime.UtcNow.Ticks,PageOnly=true};
                var asset=Choose(c,tag,assets,f);
                f.Mod=VerifiedAsset(f,asset,"",sizeFor);
                return f;
            }
        }
        PageInfo Published(string repo){
            string page="https://github.com/"+repo+"/releases/";
            Uri final=null;
            network.ReadText(page+"latest",uri=>final=uri);
            string target=page+"expanded_assets/"+PageInfo.Tag(repo,final);
            string html=network.ReadText(target,uri=>{
                if(!String.Equals(uri.AbsoluteUri,target,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(I18n.T("无法确认正式版附件页。"));
            });
            return new PageInfo(repo,final,html);
        }
        void Request(string repo,out Release release,out Listing files){
            release=null;files=null;
            for(int i=0;;i++){
                ct.ThrowIfCancellationRequested();
                try{
                    if(repo==Component.Banana){
                        files=Catalog.Json<Listing>(read("https://gamebanana.com/apiv11/Mod/"+repo+"?_csvProperties=_aFiles,_sVersion,_sName"));
                    }else{
                        string url="https://api.github.com/repos/"+repo+"/releases";
                        release=i==1?Catalog.Json<Release[]>(read(url+"?per_page=5")).FirstOrDefault(r=>r!=null&&!r.draft&&!r.prerelease):
                            Catalog.Json<Release>(read(url+"/latest"));
                    }
                    return;
                }catch(Throttled){throw;}
                 catch(InvalidDataException){throw;}
                 catch(Exception ex){
                    ct.ThrowIfCancellationRequested();
                    var web=ex as WebException;
                    if(i==2||web!=null&&(web.Status==WebExceptionStatus.ConnectFailure||
                        web.Status==WebExceptionStatus.NameResolutionFailure||
                        web.Status==WebExceptionStatus.ProxyNameResolutionFailure))throw;
                    ct.WaitHandle.WaitOne(400*(i+1));
                }
            }
        }
        Dictionary<string,Stamp> Recent(){
            var result=new Dictionary<string,Stamp>();
            try{
                if(File.Exists(cache)&&new FileInfo(cache).Length<65536){
                    long now=DateTime.UtcNow.Ticks;
                    foreach(var s in Catalog.Json<Stamp[]>(File.ReadAllText(cache))){
                        if(s!=null&&s.id!=null&&s.id!=Catalog.Mod&&Catalog.ValidVersion(s.version)&&
                           s.utc<=now&&s.utc>now-TimeSpan.TicksPerHour)result[s.id]=s;
                    }
                }
            }catch{}
            return result;
        }
        // One lookup per source. Each asset is resolved independently, including shared repositories.
        public void Check(Component[] list,bool useRecent,Action<Finding> completed){
            ct.ThrowIfCancellationRequested();
            var saved=useRecent?Recent():new Dictionary<string,Stamp>();
            var results=new List<Stamp>();
            Action<Finding> done=f=>{
                ct.ThrowIfCancellationRequested();
                if(live&&f.Item.Id==Component.Loader&&f.Item.Local!=null&&
                   Finding.Number(f.Item.Local)<Finding.Number(Installer.PatchVersion)&&
                   (f.Error!=null||f.Latest==null||Finding.Number(f.Latest)<Finding.Number(Installer.PatchVersion))){
                    f.Latest=Installer.PatchVersion; f.Mod=LocalUpdate(f.Item); f.Error=null; f.Utc=DateTime.UtcNow.Ticks;
                }
                lock(results){
                    if(f.Error==null&&f.Item.Id!=Catalog.Mod)results.Add(new Stamp{id=f.Item.Id,repo=f.Item.Repo,version=f.Latest,utc=f.Utc});
                    completed(f);
                }
            };
            var needed=new List<Component>();
            foreach(var c in list){
                Stamp s;
                if(saved.TryGetValue(c.Id,out s)&&c.Repo==s.repo){
                    bool newerCached=c.Local!=null&&Finding.Number(s.version).CompareTo(Finding.Number(c.Local))>0;
                    if(!newerCached){
                        done(new Finding{Item=c,Latest=s.version,Utc=s.utc,Cached=true});
                        continue;
                    }
                }
                needed.Add(c);
            }
            Parallel.ForEach(needed.GroupBy(c=>c.Repo),new ParallelOptions{MaxDegreeOfParallelism=5,CancellationToken=ct},group=>{
                Release r=null;Listing files=null;Exception error=null;
                PageInfo page=null;
                try{
                    bool github=group.Key!=Component.Banana;
                    if(!github||!apiLimited){
                        try{Request(group.Key,out r,out files);}
                        catch(Throttled){if(!github)throw;apiLimited=true;}
                        catch(WebException){if(!github||!live)throw;ct.ThrowIfCancellationRequested();page=Published(group.Key);}
                    }
                    if(github&&page==null&&r==null&&apiLimited)page=Published(group.Key);
                }catch(Exception e){ct.ThrowIfCancellationRequested();error=e;}
                foreach(var c in group){
                    Finding f;
                    try{
                        if(error!=null)throw error;
                        f=page==null?Resolve(c,r,files):page.Check(c,network.AssetSize);
                        if(live&&page==null&&r!=null&&f.Compare>0&&f.Mod==null){
                            try{
                                if(r.assets.Any(a=>a!=null&&String.IsNullOrEmpty(a.digest)&&AssetVersion(c,r.tag_name,a.name)==f.Latest)){
                                    var alternate=Published(c.Repo).Check(c,network.AssetSize);
                                    if(alternate.Latest==f.Latest&&alternate.Mod!=null)f=alternate;
                                }
                            }catch(Exception){ct.ThrowIfCancellationRequested();}
                        }
                    }catch(Exception ex){
                        ct.ThrowIfCancellationRequested();
                        f=new Finding{Item=c,Error=ex is InvalidDataException||ex is Throttled?ex.Message:I18n.T("未能获取发布信息，请检查网络后重试。")};
                        lock(results)app.Log("Update check "+c.Id+" · "+ex.Message);
                    }
                    done(f);
                }
            });
            ct.ThrowIfCancellationRequested();
            try{Installer.Write(cache,Catalog.Encode(results));}catch(Exception ex){app.Log("Check cache: "+ex.Message);}
        }
    }
}
