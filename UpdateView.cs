using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Femc {
    internal sealed partial class Shell {
        Component[] items;
        readonly Dictionary<string,Finding> findings=new Dictionary<string,Finding>();
        CancellationTokenSource checking;
        bool centerOpen;
        DateTime lastScan=DateTime.MinValue;
        string checkProblem;
        internal sealed class ViewRow {
            public string Id {get;set;}
            public string Name {get;set;}
            public string Local {get;set;}
            public string Latest {get;set;}
            public string Status {get;set;}
            public string Hint {get;set;}
            public string Action {get;set;}
            public string Tint {get;set;}
            public string Ink {get;set;}
            public string Link {get;set;}
            public int Rank {get;set;}
        }
        void SetupChecks(){
            items=Component.All(app);
            AddBundledPatch();CheckBadge();
            var auto=UI<CheckBox>("AutoCheck");
            string manual=Path.Combine(app.Root,"manual-check.flag");
            auto.IsChecked=!File.Exists(manual);
            auto.Click+=(s,e)=>{
                try{
                    if(auto.IsChecked==true){if(File.Exists(manual))File.Delete(manual);}
                    else Installer.Write(manual,"1");
                }catch(Exception ex){
                    auto.IsChecked=!File.Exists(manual);Fail(ex);
                }
            };
            Bind("UpdateDeps",()=>{
                var list=UpdatableDependencies();
                if(list.Length==1)OfferDependency(list[0].Item,list[0].Mod);
                else if(list.Length>1)OfferDependencies(list);
            });
            UI<ItemsControl>("UpdateList").AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((s,e)=>{
                var btn=e.OriginalSource as Button;
                if(btn==null)return;
                try{
                    var c=items.First(x=>x.Id==(string)btn.Tag);
                    Finding f;findings.TryGetValue(c.Id,out f);
                    bool pending=f==null&&checking!=null;
                    bool newer=f!=null&&f.Compare>0;
                    if(newer&&f.Mod!=null){
                        if(c.Id==Catalog.Mod)Offer(f.Mod);
                        else OfferDependency(c,f.Mod);
                    }else if(!pending&&!newer&&c.Id!=Catalog.Mod&&app.DependencyBackupVersion(c.Id)!=null){
                        OfferDependencyRollback(c);
                    }else if(newer||f!=null&&f.Error!=null){
                        if(checking==null)StartScan(false);
                    }else if(!pending)Open(c.Page);
                }catch(Exception ex){Fail(ex);}
            }));
#if !PREVIEW
            Win.Loaded+=(s,e)=>{if(auto.IsChecked==true&&checking==null)StartScan(true);};
#endif
        }
        static string FormatSize(long bytes){
            return bytes<1048576?Math.Max(1,(long)Math.Round(bytes/1024.0))+" KB":(bytes/1048576.0).ToString("0.0")+" MB";
        }
        Finding[] UpdatableDependencies(){
            var list=new List<Finding>();
            foreach(var c in items){
                Finding f;
                if(c.Id!=Catalog.Mod&&findings.TryGetValue(c.Id,out f)&&f.Compare>0&&f.Mod!=null)list.Add(f);
            }
            return list.ToArray();
        }
        void OfferDependency(Component c,Package remote){
            if(c.Local!=null&&Finding.Number(remote.version).CompareTo(Finding.Number(c.Local))<=0){
                Info(I18n.T("已是最新版本"),c.Name+" "+remote.version,"#1CAD83");return;
            }
            if(c.Id==Component.Loader){
                bool local=Installer.HasLocalCore(remote);
                Dialog(I18n.T("更新加载核心"),"Reloaded-II   "+c.Local+"   →   "+remote.version,
                    I18n.T(local?"已内置此更新，无需下载。":"将从 Reloaded-II 官方发布页下载并校验完整包。")+"\n"+
                    I18n.T("仅替换启动器使用的 64 位加载组件。请先关闭游戏和 Reloaded-II。当前核心将保留为回退备份。"),
                    I18n.T(local?"安装更新":"下载并安装"),()=>RunDependencies(new[]{remote}));
                sourceUrl=c.Page;Btn("Source").Content=I18n.T("发布页 ↗");
                return;
            }
            string notes=(remote.notes??"").Replace("## ","").Replace("# ","").Trim();
            if(notes.Length>1200)notes=notes.Substring(0,1200)+"…";
            string footer=(!String.IsNullOrEmpty(remote.sha256)?I18n.T("下载后自动校验 SHA-256。"):I18n.T("下载后自动校验 MD5。"))+
                (!c.IsBundled?I18n.T("更新前会备份当前版本，可在更新中心回退。"):I18n.T("将直接安装新版本，启动时自动保留此版本。"));
            if(ModBook.HasFields(c.Id)&&!ModBook.HasSchema(c.Id,remote.version))
                footer+="\n"+I18n.T("提示：新版暂未收录独立选项表，你在「MOD 选项」中的已有配置会原样保留。");
            string body=String.IsNullOrWhiteSpace(notes)?footer:notes+"\n\n"+footer;
            Dialog(I18n.T("发现新版本"),c.Name+" "+(c.Local??"")+"   →   "+remote.version+"      /      "+FormatSize(remote.size),
                body,I18n.T("下载并安装"),()=>RunDependencies(new[]{remote}));
            sourceUrl=c.Page;
            Btn("Source").Content=I18n.T("发布页 ↗");
        }
        void OfferDependencies(Finding[] list){
            long total=list.Where(f=>!Installer.HasLocalCore(f.Mod)).Sum(f=>f.Mod.size);
            var lines=list.Select(f=>"• "+f.Item.Name+"   "+(f.Item.Local??"")+"  →  "+f.Mod.version+"   ("+(Installer.HasLocalCore(f.Mod)?I18n.T("内置版"):FormatSize(f.Mod.size))+")").ToList();
            string footer=I18n.T("安装前校验文件，保留各组件的上一版备份。");
            if(list.Any(f=>ModBook.HasFields(f.Item.Id)&&!ModBook.HasSchema(f.Item.Id,f.Mod.version)))
                footer+="\n"+I18n.T("提示：新版暂未收录独立选项表，你在「MOD 选项」中的已有配置会原样保留。");
            Dialog(I18n.T("更新组件"),I18n.F("共 {0} 项更新   /   需下载 {1}",list.Length,FormatSize(total)),
                String.Join("\n",lines)+"\n\n"+footer,I18n.T("下载并安装"),()=>RunDependencies(list.Select(f=>f.Mod).ToArray()));
            Visible("Source",false);
        }
        void OfferDependencyRollback(Component c){
            string backup=app.DependencyBackupVersion(c.Id);
            if(backup==null){Open(c.Page);return;}
            Dialog(I18n.T("切换版本"),c.Name+"   "+(c.Local??"")+"   →   "+backup,
                I18n.T("将从本地备份切换此依赖版本。当前版本会成为新的备份，之后可以再切换回来。"),
                I18n.T("切换版本"),()=>RunDependencyRollback(c));
            sourceUrl=c.Page;
            Btn("Source").Content=I18n.T("发布页 ↗");
        }
        void AddBundledPatch(){
            var core=items.Single(c=>c.Id==Component.Loader);
            Finding existing;
            if(core.Local==null||Finding.Number(core.Local)>=Finding.Number(Installer.PatchVersion))return;
            if(findings.TryGetValue(core.Id,out existing)&&existing.Latest!=null&&
               Finding.Number(existing.Latest)>=Finding.Number(Installer.PatchVersion)&&existing.Mod!=null)return;
            var patch=Scanner.LocalUpdate(core);
            findings[core.Id]=new Finding{Item=core,Mod=patch,Latest=patch.version,Utc=DateTime.UtcNow.Ticks};
        }
        void SyncVersions(){
            foreach(var c in items)c.ReadLocal(app);
            AddBundledPatch();
            CheckBadge();
        }
        void ShowCenter(){
            Dialog(I18n.T("更新中心"),"","",I18n.T("重新检查"),null);
            centerOpen=true;
            UI<Border>("Card").Width=706;
            Visible("Source",false);Visible("AutoCheck",true);Visible("UpdatePanel",true);
            UI<ScrollViewer>("UpdateScroll").ScrollToTop();
            SyncVersions();
            if(checking==null&&(DateTime.UtcNow-lastScan).TotalMinutes>60)StartScan(false);
            else DrawCenter();
        }
        void CheckBadge(){
            int count=findings.Values.Count(f=>f.Compare>0);
            int errors=findings.Values.Count(f=>f.Error!=null);
            string label=checking!=null?I18n.T("检查中"):count>0?I18n.F("{0} 项更新",count):errors>0||checkProblem!=null||items.Any(c=>c.Local==null)?I18n.T("检查详情"):I18n.T("检查更新");
            Txt("CheckLabel").Text=label;
            Btn("Check").ToolTip=I18n.F("检查 FeMC、{0} 个依赖和加载核心的版本",Catalog.Deps.Length)+
                (errors==0?"":I18n.F("。{0} 项未能检查",errors));
            Finding main;
            Txt("Tag").Text=findings.TryGetValue(Catalog.Mod,out main)&&main.Compare>0?
                I18n.F("可更新至 {0}",main.Latest):app.Installed?I18n.T("已安装"):Catalog.Packed?I18n.T("内置版"):I18n.T("待下载");
        }
        ViewRow Present(Component c){
            Finding f;findings.TryGetValue(c.Id,out f);
            bool pending=f==null&&checking!=null;
            bool failed=!pending&&(f==null||f.Error!=null||c.Local==null);
            bool newer=f!=null&&f.Compare>0;
            bool canUpdate=newer&&f.Mod!=null;
            string backup=c.Id!=Catalog.Mod?app.DependencyBackupVersion(c.Id):null;
            bool canRollback=!pending&&!newer&&backup!=null;
            var row=new ViewRow{
                Id=c.Id,Name=c.Name,Local=c.Local==null?I18n.T("未知"):c.Local+(c.IsBundled?"  *":""),
                Latest=f==null||f.Latest==null?"—":f.Latest,
                Status=f==null?(pending?I18n.T("检查中"):I18n.T("未确认")):f.Status,
                Hint=c.Id+"    /    "+(c.Repo==Component.Banana?"GameBanana":"GitHub · "+c.Repo),
                Rank=c.Id==Catalog.Mod?0:c.Id==Component.Loader?1:newer?2:failed?3:backup!=null?4:5,
                Action=canUpdate?I18n.T("查看更新"):canRollback?I18n.T("回退版本"):pending?I18n.T("检查中"):newer||failed?I18n.T("重新检查"):I18n.T("发布页 ↗"),
                Ink=pending?"#8A5A6C":failed?"#A35A10":newer?"#B81650":"#13775E",
                Tint=pending?"#FFF4F7":failed?"#FFF3DF":newer?"#FFE3EC":"#E4F6EF",
                Link=newer?"#C81F5B":"#8A5A6C"
            };
            if(f!=null){
                if(Installer.HasLocalCore(f.Mod)&&newer)row.Hint+="\n"+I18n.T("已内置此更新，无需下载。");
                else if(f.PageOnly)row.Hint+="\n"+I18n.T("已从项目发布页确认版本。")+(newer&&f.Mod==null?I18n.T("下载校验信息暂不可用，请稍后重新检查。"):"");
                else if(newer&&f.Mod==null)row.Hint+="\n"+I18n.T("该版本未提供下载校验信息，请查看发布页。");
                if(f.Error!=null)row.Hint+="\n"+I18n.Retranslate(f.Error);
                else row.Hint+="\n"+(f.Cached?I18n.T("上次核对"):I18n.T("联网核对"))+"  "+new DateTime(f.Utc,DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm");
            }
            if(backup!=null)row.Hint+="\n"+I18n.F("本地保留上一版备份 {0}，可随时回退。",backup);
            if(c.IsBundled)row.Hint+="\n"+I18n.T("尚未安装，按内置版本比较。");
            if(c.Local==null)row.Hint+="\n"+I18n.T("无法识别本地安装，请从设置中修复。");
            return row;
        }
        void DrawCenter(){
            if(!centerOpen)return;
            var rows=items.Select(Present);
            if(checking==null)rows=rows.OrderBy(r=>r.Rank);
            UI<ItemsControl>("UpdateList").ItemsSource=rows.ToArray();
            int n=findings.Values.Count(f=>f.Compare>0);
            int err=findings.Values.Count(f=>f.Error!=null);
            int broken=findings.Values.Count(f=>f.Item.Local==null&&f.Error==null);
            string title=checking!=null?I18n.F("正在检查 {0} / {1}",findings.Count,items.Length):
                err==items.Length?I18n.T("未能获取发布信息"):checkProblem!=null?I18n.T("检查未完成"):n>0?I18n.F("发现 {0} 项更新",n):err+broken>0?I18n.T("部分版本未确认"):I18n.T("未发现新版本");
            Txt("Summary").Text=title+"    ·    "+I18n.F("FeMC  +  {0} 个依赖  +  加载核心",Catalog.Deps.Length)+
                (err>0?"    ·    "+I18n.F("{0} 项检查失败",err):"")+(broken>0?"    ·    "+I18n.F("{0} 项待修复",broken):"");
            var old=findings.Values.Where(f=>f.Cached).OrderBy(f=>f.Utc).FirstOrDefault();
            string note=checkProblem!=null?I18n.Retranslate(checkProblem):(old!=null?I18n.F("部分结果缓存于 {0}",new DateTime(old.Utc,DateTimeKind.Utc).ToLocalTime().ToString("HH:mm")):
                        checking!=null?I18n.T("关闭面板后继续检查"):err==items.Length?I18n.T("请检查网络或稍后重试"):I18n.F("{0} 已检查",lastScan.ToLocalTime().ToString("HH:mm")));
            var pageNoDigest=findings.Values.Where(f=>f.Mod==null&&f.Compare>0).ToArray();
            if(pageNoDigest.Length>0)note=pageNoDigest.All(f=>f.Item.Id==Catalog.Mod)?I18n.T("FeMC 校验信息暂不可用，请稍后重新检查"):I18n.T("部分更新的校验信息暂不可用，请稍后重新检查");
            if(items.Any(c=>c.IsBundled))note+="    ·    "+I18n.T("* 表示内置版本");
            Txt("UpdateTip").Text=note+"    ·    "+I18n.T("可在此更新加载核心和依赖，更新后可回退。");
            var depUpdates=UpdatableDependencies();
            Visible("UpdateDeps",depUpdates.Length>0&&(checking==null||depUpdates.Length==1&&Installer.HasLocalCore(depUpdates[0].Mod)));
            if(depUpdates.Length>0){
                Btn("UpdateDeps").IsEnabled=checking==null||depUpdates.Length==1&&Installer.HasLocalCore(depUpdates[0].Mod);
                bool onlyCore=depUpdates.Length==1&&depUpdates[0].Item.Id==Component.Loader;
                Btn("UpdateDeps").Content=onlyCore?I18n.T("更新加载核心"):I18n.F(depUpdates.Any(f=>f.Item.Id==Component.Loader)?"更新组件 ({0})":"更新依赖 ({0})",depUpdates.Length);
                Btn("UpdateDeps").ToolTip=I18n.F("安装 {0} 项已验证的更新",depUpdates.Length);
            }
            Btn("Confirm").IsEnabled=checking==null;
            Btn("Confirm").Content=checking==null?I18n.T("重新检查"):I18n.T("检查中…");
        }
        async void StartScan(bool allowCache){
            if(checking!=null)return;
            var source=new CancellationTokenSource();
            checking=source;
            checkProblem=null;findings.Clear();update=null;
            SyncVersions();DrawCenter();
            var received=new List<Finding>();
            using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(source.Token)){
                deadline.CancelAfter(TimeSpan.FromSeconds(50));
                try{
                    await Task.Run(()=>new Scanner(app,deadline.Token).Check(items,allowCache,f=>{
                        received.Add(f);
                        Win.Dispatcher.InvokeAsync(()=>{
                            if(checking!=source||source.IsCancellationRequested)return;
                            findings[f.Item.Id]=f;
                            if(f.Item.Id==Component.Loader)AddBundledPatch();
                            if(f.Item.Id==Catalog.Mod&&f.Mod!=null)update=f.Mod;
                            CheckBadge();DrawCenter();
                        });
                    }));
                }catch(OperationCanceledException){checkProblem=I18n.T("部分请求超时，请稍后重试");}
                 catch(Exception ex){app.Log(ex.ToString());checkProblem=I18n.T("联网检查未完成，请稍后重试");}
                finally{
                    checking=null;
                    if(!source.IsCancellationRequested){
                        lastScan=DateTime.UtcNow;
                        foreach(var f in received){
                            findings[f.Item.Id]=f;
                            if(f.Item.Id==Component.Loader)AddBundledPatch();
                            if(f.Item.Id==Catalog.Mod&&f.Mod!=null)update=f.Mod;
                        }
                        foreach(var c in items.Where(c=>!findings.ContainsKey(c.Id)))
                            findings[c.Id]=new Finding{Item=c,Error=checkProblem??I18n.T("未收到发布信息。")};
                        AddBundledPatch();CheckBadge();DrawCenter();
                    }
                    source.Dispose();
                }
            }
        }
    }
}
