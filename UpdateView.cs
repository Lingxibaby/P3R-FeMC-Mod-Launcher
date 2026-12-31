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
            UI<ItemsControl>("UpdateList").AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((s,e)=>{
                var btn=e.OriginalSource as Button;
                if(btn==null)return;
                try{
                    var c=items.First(x=>x.Id==(string)btn.Tag);
                    Finding f;
                    if(c.Id==Catalog.Mod&&findings.TryGetValue(c.Id,out f)&&f.Mod!=null&&f.Compare>0)Offer(f.Mod);
                    else Open(c.Page);
                }catch(Exception ex){Fail(ex);}
            }));
#if !PREVIEW
            Win.Loaded+=(s,e)=>{if(auto.IsChecked==true&&checking==null)StartScan(true);};
#endif
        }
        void SyncVersions(){
            foreach(var c in items)c.ReadLocal(app);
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
            var row=new ViewRow{
                Id=c.Id,Name=c.Name,Local=c.Local==null?I18n.T("未知"):c.Local+(c.IsBundled?"  *":""),
                Latest=f==null||f.Latest==null?"—":f.Latest,
                Status=f==null?(pending?I18n.T("检查中"):I18n.T("未确认")):f.Status,
                Hint=c.Id+"    /    "+(c.Repo==Component.Banana?"GameBanana":"GitHub · "+c.Repo),
                Rank=c.Id==Catalog.Mod?0:c.Id==Component.Loader?1:newer?2:failed?3:4,
                Action=newer&&c.Id==Catalog.Mod&&f.Mod!=null?I18n.T("查看更新"):I18n.T("发布页 ↗"),
                Ink=pending?"#8A5A6C":failed?"#A35A10":newer?"#B81650":"#13775E",
                Tint=pending?"#FFF4F7":failed?"#FFF3DF":newer?"#FFE3EC":"#E4F6EF",
                Link=newer?"#C81F5B":"#8A5A6C"
            };
            if(f!=null){
                if(f.PageOnly)row.Hint+="\n"+I18n.T("已从项目发布页确认版本。")+(c.Id==Catalog.Mod&&f.Mod==null?I18n.T("下载校验信息暂不可用，请稍后重新检查。"):"");
                if(f.Error!=null)row.Hint+="\n"+I18n.Retranslate(f.Error);
                else row.Hint+="\n"+(f.Cached?I18n.T("上次核对"):I18n.T("联网核对"))+"  "+new DateTime(f.Utc,DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm");
            }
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
            if(findings.Values.Any(f=>f.PageOnly&&f.Item.Id==Catalog.Mod&&f.Mod==null&&f.Compare>0))note=I18n.T("FeMC 校验信息暂不可用，请稍后重新检查");
            if(items.Any(c=>c.IsBundled))note+="    ·    "+I18n.T("* 表示内置版本");
            Txt("UpdateTip").Text=note+"    ·    "+I18n.T("依赖和加载核心仅提示新版，保留内置兼容版本。");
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
                            if(f.Mod!=null)update=f.Mod;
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
                            if(f.Mod!=null)update=f.Mod;
                        }
                        foreach(var c in items.Where(c=>!findings.ContainsKey(c.Id)))
                            findings[c.Id]=new Finding{Item=c,Error=checkProblem??I18n.T("未收到发布信息。")};
                        CheckBadge();DrawCenter();
                    }
                    source.Dispose();
                }
            }
        }
    }
}
