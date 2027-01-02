using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Femc {
    public sealed class Package {
        public string id, version, sha256, md5, url, ext;
        public long size;
        public string[] dependencies;
        public string notes,api;
        public long pos = -1;
        public string Name { get { return id == Catalog.Mod ? "FeMC " + version : id; } }
        public bool HasChecksum { get { return !String.IsNullOrEmpty(sha256) || !String.IsNullOrEmpty(md5); } }
        public string CacheKey { get { return !String.IsNullOrEmpty(sha256) ? sha256 : "md5-" + md5; } }
        public string Extension { get { return !String.IsNullOrEmpty(ext) ? ext : (url != null && url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? ".zip" : ".7z"); } }
    }
    public sealed class Release {
        public string tag_name, body;
        public bool draft, prerelease;
        public Asset[] assets;
        public sealed class Asset { public string name,digest,browser_download_url,url; public long size; }
    }
    internal static class Catalog {
        internal const string Mod="p3rpc.femc", Repo="MadMax1960/Femc-Reloaded-Project";
        internal const string Page="https://github.com/"+Repo+"/releases";
        internal const string BaseVersion="2.8.1", Marker="FEMCPK02";
        internal static readonly Assembly Assembly=Assembly.GetExecutingAssembly();
        internal const string CoreVersion="1.32.0";
        // The two editions share their installer. Local repacking changes the SHA-256
        // and length, so keep the official download separate from the EXE payload.
        internal static readonly Package KnownUpdate=new Package {
            id=Mod,version=BaseVersion,size=907336687,sha256="c90f1d941e22782978feee3f5e6e3e6c9fa9760c2c500f21df413b6481a39e20",
            url=Page+"/download/2.8.1/Femc_Project2.8.1.7z",api="https://api.github.com/repos/"+Repo+"/releases/assets/912659581",notes=""
        };
        internal static readonly Package Base=KnownUpdate;
        internal static readonly Package[] Deps=Json<Package[]>(Resource("dependencies"));
        public static Package Dependency(string id){return Deps.FirstOrDefault(p=>String.Equals(p.id,id,StringComparison.OrdinalIgnoreCase));}
        public static bool Packed {get;private set;}
        static Catalog(){
            using(var s=File.OpenRead(Assembly.Location)){
                var tail=new byte[8]; s.Position=s.Length-8; s.Read(tail,0,8);
                if(Encoding.ASCII.GetString(tail)!=Marker)return;
                var local=new Package { id=Mod,version=BaseVersion, size=902975778, sha256="40e3db52cbe284d105513b5e3918ab19f3e73bae3f3f33dc073c61da20fde24b",
                    url=KnownUpdate.url, api=KnownUpdate.api };
                var all=Deps.Concat(new[]{local}).ToList();
                long at=s.Length-8-all.Sum(p=>p.size);
                if(at<0)return;
                Base=local;
                Packed=true;
                foreach(var p in all){p.pos=at;at+=p.size;}
            }
        }
        public static Stream Open(string key){return Assembly.GetManifestResourceStream(key);}
        public static string Resource(string key){using(var r=new StreamReader(Open(key),Encoding.UTF8))return r.ReadToEnd();}
        public static T Json<T>(string data){return new JavaScriptSerializer{MaxJsonLength=8*1024*1024}.Deserialize<T>(data);}
        public static string Encode(object obj){return new JavaScriptSerializer{MaxJsonLength=8*1024*1024}.Serialize(obj);}
        public static string Hex(byte[] hash){return BitConverter.ToString(hash).Replace("-","").ToLowerInvariant();}
        static string Digest(string path,HashAlgorithm h,CancellationToken token) {
            using(var s=File.OpenRead(path))using(h){
                byte[] b=new byte[1024*256]; int n;
                while((n=s.Read(b,0,b.Length))>0){token.ThrowIfCancellationRequested();h.TransformBlock(b,0,n,b,0);}
                h.TransformFinalBlock(new byte[0],0,0);
                return Hex(h.Hash);
            }
        }
        public static string Hash(string path,CancellationToken token) {return Digest(path,SHA256.Create(),token);}
        public static string HashMd5(string path,CancellationToken token) {return Digest(path,MD5.Create(),token);}
        public static bool Verified(Package p,string path,CancellationToken token) {
            if(p==null)return false;
            if(!String.IsNullOrEmpty(p.sha256))return String.Equals(Hash(path,token),p.sha256,StringComparison.OrdinalIgnoreCase);
            if(!String.IsNullOrEmpty(p.md5))return String.Equals(HashMd5(path,token),p.md5,StringComparison.OrdinalIgnoreCase);
            return false;
        }
        public static bool ValidVersion(string v){return v!=null && Regex.IsMatch(v,@"^\d{1,5}\.\d{1,5}\.\d{1,5}(\.\d{1,5})?$");}
        public static Package Parse(Release data) {
            if(data==null||data.draft||data.prerelease||data.assets==null)throw new InvalidDataException(I18n.T("没有找到正式发布包。"));
            string v=(data.tag_name??"").TrimStart('v','V');
            if(!ValidVersion(v))throw new InvalidDataException(I18n.T("无法识别发布版本。"));
            var a=data.assets.FirstOrDefault(x=>x.name!=null && Regex.IsMatch(x.name,@"^Femc[_.-]?Project[_.-]?v?"+Regex.Escape(v)+@"\.(7z|zip)$",RegexOptions.IgnoreCase));
            if(a==null||a.browser_download_url!=Page+"/download/"+data.tag_name+"/"+a.name||a.size<=0||a.size>4500000000L||
                !Regex.IsMatch(a.digest??"","^sha256:[0-9a-fA-F]{64}$"))throw new InvalidDataException(I18n.T("未找到带 SHA-256 的 FeMC 完整安装包，请查看发布页。"));
            string alt=Regex.IsMatch(a.url??"","^https://api[.]github[.]com/repos/"+Repo+"/releases/assets/[0-9]+$")?a.url:null;
            return new Package{id=Mod,version=v,size=a.size,url=a.browser_download_url,api=alt,sha256=a.digest.Substring(7).ToLowerInvariant(),notes=data.body??""};
        }
    }

    internal sealed class Throttled : IOException {
        internal Throttled(Exception reason):base(I18n.T("发布平台暂时限制请求，请稍后再检查。"),reason){}
    }
    internal sealed class Fetch {
        readonly CancellationToken token;
        readonly Action<string,double> show;
        public Fetch(CancellationToken ct,Action<string,double> report){
            token=ct; show=report;
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        }
        static HttpWebRequest Request(string url,bool small) {
            Uri uri=new Uri(url);
            if(uri.Scheme!=Uri.UriSchemeHttps)throw new InvalidDataException(I18n.T("下载地址必须使用 HTTPS。"));
            var req=(HttpWebRequest)WebRequest.Create(uri);
            req.AllowAutoRedirect=false; req.UserAgent="P3R-FeMC-Mod-Launcher/2.6.2";
            req.Timeout=small?10500:24000; req.ReadWriteTimeout=small?12000:38000;
            req.KeepAlive=false;
            if(small)req.ServicePoint.ConnectionLimit=6;
            if(!small&&uri.Host=="api.github.com")req.Accept="application/octet-stream";
            if(small) {req.Accept=uri.Host=="api.github.com"?"application/vnd.github+json":uri.Host=="github.com"?"text/html":"application/json";req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;}
            string proxy=Environment.GetEnvironmentVariable("HTTPS_PROXY")??Environment.GetEnvironmentVariable("ALL_PROXY");
            Uri p;
            if(Uri.TryCreate(proxy,UriKind.Absolute,out p)&&p.Scheme=="http") req.Proxy=new WebProxy(p);
            return req;
        }
        static bool AssetHost(Uri uri){
            return uri.IsDefaultPort&&uri.Scheme==Uri.UriSchemeHttps&&String.IsNullOrEmpty(uri.UserInfo)&&
                (uri.Host=="github.com"||uri.Host=="release-assets.githubusercontent.com"||uri.Host=="objects.githubusercontent.com");
        }
        void StreamUrl(string url,bool small,long offset,Action<HttpWebResponse> read,bool assetHead=false) {
            for(int redirect=0;redirect<9;redirect++){
                token.ThrowIfCancellationRequested();
                if(assetHead&&!AssetHost(new Uri(url)))throw new InvalidDataException(I18n.T("无法确认正式版附件页。"));
                var req=Request(url,small);
                if(assetHead){req.Method="HEAD";req.AutomaticDecompression=DecompressionMethods.None;req.Accept="application/octet-stream";}
                if(offset>0)req.AddRange(offset);
                using(token.Register(req.Abort))
                using(var resp=(HttpWebResponse)req.GetResponse()){
                    int code=(int)resp.StatusCode;
                    if(code>=300&&code<400){
                        url=new Uri(req.RequestUri,resp.Headers["Location"]).AbsoluteUri;
                        continue;
                    }
                    if(code!=200&&code!=206)throw new IOException("HTTP "+code);
                    read(resp);return;
                }
            }
            throw new IOException(I18n.T("服务器重定向次数过多。"));
        }
        // GitHub's expanded-assets view rounds sizes. Ask only about a selected,
        // newer full archive; never infer a byte count from the displayed KB/MB.
        internal long AssetSize(string url){
            long size=0;
            try{
                StreamUrl(url,true,0,resp=>{
                    if(resp.StatusCode==HttpStatusCode.OK&&resp.ContentLength>0&&resp.ContentLength<=4500000000L)
                        size=resp.ContentLength;
                },true);
            }catch(WebException ex){
                if(ex.Response!=null)ex.Response.Close();
                token.ThrowIfCancellationRequested();
            }
            return size;
        }
        public string ReadJson(string url){return ReadText(url,null);}
        public string ReadText(string url,Action<Uri> final) {
            string data="";
            try{
                StreamUrl(url,true,0,resp=>{
                    if(final!=null)final(resp.ResponseUri);
                    using(var input=resp.GetResponseStream())using(var buf=new MemoryStream()){
                        byte[] b=new byte[16384];int n;
                        while((n=input.Read(b,0,b.Length))>0){
                            token.ThrowIfCancellationRequested();
                            if(buf.Length+n>4000000)throw new InvalidDataException(I18n.T("发布信息过大。"));
                            buf.Write(b,0,n);
                        }
                        data=Encoding.UTF8.GetString(buf.ToArray());
                    }
                });
            }catch(WebException ex){
                token.ThrowIfCancellationRequested();
                using(var resp=ex.Response as HttpWebResponse){
                    if(resp!=null&&((int)resp.StatusCode==429 || (int)resp.StatusCode==403))
                        throw new Throttled(ex);
                }
                throw;
            }
            return data;
        }
        public Package Remote(string version) {
            if(version!=null && !Catalog.ValidVersion(version))throw new InvalidDataException(I18n.T("版本格式有误。"));
            Exception last=null;
            for(int i=0;i<5;i++){
                bool list=i%2==1 && version==null;
                string url="https://api.github.com/repos/"+Catalog.Repo+"/releases"+(version!=null?"/tags/"+version:list?"?per_page=5":"/latest");
                try {
                    show(i==0?I18n.T("正在检查 FeMC 更新"):I18n.F("重新连接 GitHub · {0}/5",i+1),-1);
                    string data=ReadJson(url);
                    var pkg=Catalog.Parse(list?Catalog.Json<Release[]>(data).FirstOrDefault(x=>!x.draft&&!x.prerelease):Catalog.Json<Release>(data));
                    if(version!=null&&pkg.version!=version)throw new InvalidDataException(I18n.T("版本不符。"));
                    return pkg;
                } catch(Throttled){throw;}
                  catch(InvalidDataException){throw;}
                  catch(Exception ex){token.ThrowIfCancellationRequested();last=ex; if(i<4)token.WaitHandle.WaitOne(420*(i+1));}
            }
            throw new IOException(I18n.T("无法连接 GitHub，请检查网络或稍后重试。已安装的版本仍可离线使用。"),last);
        }
        public void Download(string url,string dest,string label,long total,string api=null) {
            Exception last=null;
            for(int i=0;i<6;i++){
                token.ThrowIfCancellationRequested();
                long done=total>0&&File.Exists(dest)?new FileInfo(dest).Length:0;
                if(total>0&&done==total)return;
                if(done>total)done=0;
                show(i==0?I18n.F("正在下载 {0}",label):I18n.F("重试下载 {0}/6 · {1}",i+1,label),total>0?(double)done/total:-1);
                try {
                    StreamUrl(api!=null&&i%2==1?api:url,false,done,resp=>{
                        if(resp.StatusCode==HttpStatusCode.OK)done=0;
                        else if(!(resp.Headers["Content-Range"]??"").StartsWith("bytes "+done+"-"))throw new IOException(I18n.T("分段下载位置错误。"));
                        long end=total>0?total:resp.ContentLength;
                        long cap=total>0?total:300000000;
                        using(var input=resp.GetResponseStream())using(var fs=new FileStream(dest,done>0?FileMode.Append:FileMode.Create,FileAccess.Write,FileShare.None)){
                            var watch=Stopwatch.StartNew(); byte[] b=new byte[131072];int n;
                            while((n=input.Read(b,0,b.Length))>0){
                                token.ThrowIfCancellationRequested(); done+=n;
                                if(done>cap)throw new InvalidDataException(I18n.T("下载内容超过预期大小。"));
                                fs.Write(b,0,n);
                                if(watch.ElapsedMilliseconds>=180){
                                    show(label+"  ·  "+(done/1048576.0).ToString("0.0")+" MB"+(end>0?" / "+(end/1048576.0).ToString("0.0")+" MB":""),end>0?(double)done/end:-1); watch.Restart();
                                }
                            }
                            if(end>0&&done!=end)throw new IOException(I18n.T("下载中断。"));
                        }
                    });
                    return;
                } catch(Exception ex){
                    token.ThrowIfCancellationRequested();last=ex;
                    if(i<5)token.WaitHandle.WaitOne(600*(i+1));
                }
            }
            throw new IOException(I18n.F("{0} 下载失败。请检查网络后重试。",label),last);
        }
        public void Get(Package p,string dest) {
            if(!p.HasChecksum)throw new InvalidDataException(I18n.F("{0} 缺少校验信息，已停止下载。",p.Name));
            var part=dest+".part";
            if(File.Exists(dest)){
                if(new FileInfo(dest).Length==p.size && Catalog.Verified(p,dest,token))return;
                File.Delete(dest);
            }
            if(p.pos>=0){
                show(I18n.F("正在读取内置包 · {0}",p.Name),0);
                using(var src=File.OpenRead(Catalog.Assembly.Location))using(var output=File.Create(dest)){
                    src.Position=p.pos;
                    byte[] b=new byte[1024*256];long left=p.size;var watch=Stopwatch.StartNew();
                    while(left>0){
                        token.ThrowIfCancellationRequested();
                        int n=src.Read(b,0,(int)Math.Min(b.Length,left));if(n==0)break;
                        output.Write(b,0,n);left-=n;
                        if(watch.ElapsedMilliseconds>130){show(I18n.F("正在读取内置包 · {0}",p.Name),1.0-(double)left/p.size);watch.Restart();}
                    }
                }
                show(I18n.F("正在校验 {0}",p.Name),-1);
                if(Catalog.Verified(p,dest,token))return;
                File.Delete(dest);
            }
            if(Catalog.Packed && Object.ReferenceEquals(p,Catalog.Base))p=Catalog.KnownUpdate;
            Download(p.url,part,p.Name,p.size,p.api);
            show(I18n.F("正在校验 {0}",p.Name),-1);
            if(!Catalog.Verified(p,part,token)){
                File.Delete(part);
                throw new InvalidDataException(!String.IsNullOrEmpty(p.sha256)?
                    I18n.F("{0} 的 SHA-256 不匹配，已丢弃下载文件。",p.Name):
                    I18n.F("{0} 的 MD5 不匹配，已丢弃下载文件。",p.Name));
            }
            File.Move(part,dest);
        }
    }
}
