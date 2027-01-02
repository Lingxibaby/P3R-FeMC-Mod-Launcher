using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using Path=System.IO.Path;
using Button=System.Windows.Controls.Button;

[assembly:AssemblyTitle("哈姆子mod启动器")]
[assembly:AssemblyVersion("2.6.2.0")]
[assembly:AssemblyFileVersion("2.6.2.0")]
[assembly:AssemblyInformationalVersion("2.6.2")]
[assembly:AssemblyProduct("哈姆子mod启动器")]
[assembly:AssemblyDescription("哈姆子mod启动器 · 女神异闻录 3 Reload")]
namespace Femc {
    internal class Program {
        [STAThread]
        public static int Main(string[] args){
            try{
                I18n.Read(Installer.DefaultDir);
                bool main;
                using(var mutex=new Mutex(true,@"Local\FeMC_Launcher_P3R_1",out main)){
                    if(!main&&args.Length>0)return 1;
                    if(!main){MessageBox.Show(I18n.T("哈姆子mod启动器已在运行，请从任务栏打开。"),I18n.T("哈姆子mod启动器"));return 1;}
                    if(args.Length==1&&args[0]=="--prepare"){
                        var engine=new Installer(Installer.DefaultDir,CancellationToken.None,(a,b)=>{});
                        if(!Catalog.Packed||Runtimes.Missing().Length!=0)return 2;
                        var game=Game.Find(engine);if(!Game.Valid(game))return 3;
                        try{engine.Prepare(game,null,false);Game.CheckHost(engine,game);return 0;}catch(Exception e){engine.Log(e.ToString());return 4;}
                    }
                    var app=new Application();
                    var ui=new Shell();
#if PREVIEW
                    if(args.Length==2&&args[0]=="--preview"){ui.Render(args[1]);return 0;}
#endif
                    return app.Run(ui.Win);
                }
            }catch(Exception e){
                try{File.AppendAllText(Path.Combine(Directory.CreateDirectory(Installer.DefaultDir).FullName,"launcher.log"),e.ToString()+Environment.NewLine);}catch{}
#if PREVIEW
                File.WriteAllText("preview-error.txt",e.ToString());return 1;
#else
                MessageBox.Show(e.Message,I18n.T("哈姆子mod启动器"),MessageBoxButton.OK,MessageBoxImage.Error);return 1;
#endif
        }
        }
    }
    internal sealed partial class Shell {
        const string FeedbackAddress="yz225568@qq.com";
        internal readonly Window Win;
        Installer app;
        string game;
        Action confirm;
        CancellationTokenSource cancel;
        bool active,closing;
        Package update;
        string sourceUrl=Catalog.Page;
        Package[] pendingDeps;
        string pendingRollbackId,pendingRollbackName;
        T UI<T>(string name) where T:class{return (T)Win.FindName(name);}
        Button Btn(string name){return UI<Button>(name);}
        TextBlock Txt(string name){return UI<TextBlock>(name);}
        void Bind(string name,Action handler){Btn(name).Click+=(s,e)=>{try{handler();}catch(Exception ex){Fail(ex);}};}
        void Visible(string key,bool yes){UI<UIElement>(key).Visibility=yes?Visibility.Visible:Visibility.Collapsed;}
        void Lamp(string hex){UI<Ellipse>("Lamp").Fill=(Brush)new BrushConverter().ConvertFromString(hex);}
        void Info(string title,string extra,string color){
            Txt("Status").Text=title;Txt("Status").ToolTip=title;
            Txt("Sub").Text=extra;Txt("Sub").ToolTip=extra;Lamp(color);
        }
        static BitmapImage Picture(string key){
            var bmp=new BitmapImage();
            using(var stream=Catalog.Open(key)){
                bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.StreamSource=stream;bmp.EndInit();bmp.Freeze();
            }return bmp;
        }
        public Shell():this(Installer.DefaultDir){}
        internal Shell(string root){
            I18n.Read(root);
            app=new Installer(root,CancellationToken.None,(a,b)=>{});
            using(var xml=Catalog.Open("layout"))Win=(Window)XamlReader.Load(xml);
            SetupLanguage();
            if(SystemParameters.WorkArea.Height<590||SystemParameters.WorkArea.Width<870){
                double ratio=Math.Min((SystemParameters.WorkArea.Height-8)/576,(SystemParameters.WorkArea.Width-8)/860);
                if(ratio>0&&ratio<1){Win.Width*=ratio;Win.Height*=ratio;UI<Grid>("Shell").LayoutTransform=new ScaleTransform(ratio,ratio);}
            }
            using(var stream=Catalog.Open("icon")){
                var icon=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                Win.Icon=icon.Frames.Last();UI<Image>("Mark").Source=icon.Frames.FirstOrDefault(f=>f.PixelWidth==48)??Win.Icon;
            }UI<Image>("Hero").Source=Picture("hero");
            UI<Grid>("Bar").MouseLeftButtonDown+=(s,e)=>{if(e.ButtonState==MouseButtonState.Pressed)Win.DragMove();};
            UI<Canvas>("Banner").MouseLeftButtonDown+=(s,e)=>{if(e.ButtonState==MouseButtonState.Pressed)Win.DragMove();};
            Bind("Exit",()=>Win.Close());
            Bind("Min",()=>Win.WindowState=WindowState.Minimized);
            Bind("Options",Options);
            Bind("About",()=>ShowAbout(false));
            Bind("ToolsAbout",()=>ShowAbout(true));
            Bind("CopyMail",CopyMail);
            SetupModOptions();
            Bind("Dismiss",Hide);
            Bind("Confirm",()=>{if(centerOpen){StartScan(false);return;}var then=confirm;Hide();if(then!=null)then();});
            Bind("OpenDir",()=>Open(app.Root));
            Bind("Logs",()=>{var log=Path.Combine(app.Root,"launcher.log");if(!File.Exists(log))app.Log("哈姆子mod启动器 2.6.2");Open(log);});
            Bind("GameLogs",()=>{
                string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Reloaded-Mod-Loader-II\Logs");
                string latest=Directory.Exists(folder)?Directory.GetFiles(folder,"*~ P3R.txt").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault():null;
                if(latest==null)Dialog(I18n.T("游戏日志"),I18n.T("暂无 P3R 加载日志。"),I18n.T("首次通过 FeMC 加载游戏后，日志会保存在系统的应用数据目录。"),I18n.T("返回设置"),Options);
                else Open(latest);
            });
            Bind("Source",()=>Open(sourceUrl??Catalog.Page));
            Bind("Components",ShowCenter);
            Bind("Repair",()=>Dialog(I18n.T("重新安装"),I18n.F("FeMC {0}   /   加载核心和 {1} 个依赖",app.VersionNow,Catalog.Deps.Length),
                I18n.T("将重新解压启动器管理的文件，保留独立的用户设置。手动放入这些组件目录的文件会被覆盖。请先退出游戏。"),I18n.T("确认重装"),()=>Run("repair")));
            Bind("Rollback",()=>Dialog(I18n.T("切换版本"),app.VersionNow+"   →   "+app.VersionPrior,
                I18n.T("将从本地备份切换版本。当前版本会成为新的备份，之后可以再切换回来。"),I18n.T("切换版本"),()=>Run("restore")));
            Bind("Browse",SelectFile);
            Bind("Detect",()=>Locate(true,false));
            Bind("Check",ShowCenter);
            Bind("Original",()=>{
                Run("original");
            });
            Bind("Play",()=>{
                if(cancel!=null){if(!active){cancel.Cancel();Btn("Play").IsEnabled=false;Txt("PlayLabel").Text=I18n.T("正在取消");}return;}
                if(game==null){SelectFile();return;}
                Locate(false,true);
            });
            Win.KeyDown+=(s,e)=>{if(e.Key==Key.Escape&&UI<Border>("Shade").IsVisible)Hide();};
            Win.Closed+=(s,e)=>{if(checking!=null)checking.Cancel();};
            Win.Closing+=(s,e)=>{
                if(modBook!=null&&!AllowDiscard()){e.Cancel=true;return;}
                if(cancel==null)return;
                e.Cancel=true;closing=true;
                if(active)Win.WindowState=WindowState.Minimized;
                else {cancel.Cancel();Btn("Play").IsEnabled=false;Txt("PlayLabel").Text=I18n.T("正在取消");}
            };
            app.Recover();
            Refresh();
            Win.Loaded+=(s,e)=>Locate(false,false);
            Win.Closed+=(s,e)=>locationClosed=true;
            SetupChecks();
        }
        void Refresh(){
            bool present=game!=null;
            DrawLocation();
            Txt("Version").Text="FeMC  "+app.VersionNow;
            Txt("Tag").Text=update!=null&&new Version(update.version)>new Version(app.VersionNow)?I18n.F("可更新至 {0}",update.version):
                 app.Installed?I18n.T("已安装"):Catalog.Packed?I18n.T("内置版"):I18n.T("待下载");
            Visible("Progress",false); Visible("Arrow",true);
            Btn("Play").IsEnabled=true;
            Txt("PlayLabel").Text=present?I18n.T("启动 FeMC"):I18n.T("选择游戏");
            if(!present)Info(I18n.T("暂未找到游戏"),I18n.T("确认已安装 Steam 版游戏后重试，或手动选择 P3R.exe。"),"#DE9047");
            else if(Game.Alive("P3R"))Info(I18n.T("检测到游戏正在运行"),I18n.T("请先退出游戏，再选择启动方式。"),"#DE9047");
            else if(app.Installed&&Runtimes.Missing().Length==0)Info(I18n.T("准备就绪"),I18n.T("Steam 版   ·   启动游戏时自动补齐缺失组件"),"#1CAD83");
            else Info(I18n.T("已找到 Steam 版游戏"),I18n.T("启动 FeMC 时会自动准备 MOD 和缺少的组件。"),"#1CAD83");
        }
        void Open(string path){Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
        void Hide(){centerOpen=false;UI<Grid>("ContentPanel").IsEnabled=true;Visible("Shade",false);confirm=null;Btn("Play").Focus();}
        void Dialog(string heading,string summary,string msg,string label,Action onConfirm){
            centerOpen=false;
            sourceUrl=Catalog.Page;
            Btn("Source").Content=I18n.T("项目发布页 ↗");
            Visible("AboutPanel",false);Visible("Summary",true);
            UI<Border>("Card").Width=486;
            Visible("Source",true);Visible("AutoCheck",false);Visible("UpdatePanel",false);Visible("UpdateDeps",false);Btn("Confirm").IsEnabled=true;
            Txt("Heading").Text=heading;Txt("Summary").Text=summary;Txt("Note").Text=msg;
            Visible("NoteBox",!String.IsNullOrWhiteSpace(msg));Visible("Tools",false);
            Btn("Confirm").Content=label;confirm=onConfirm;
            UI<Grid>("ContentPanel").IsEnabled=false;Visible("Shade",true);UI<ScrollViewer>("Scroller").ScrollToTop();Btn("Dismiss").Focus();
        }
        void ShowAbout(bool fromTools){
            Dialog(I18n.T("关于"),"","",fromTools?I18n.T("返回设置"):I18n.T("完成"),fromTools?(Action)Options:null);
            Txt("AboutVersion").Text="v"+typeof(Shell).Assembly.GetName().Version.ToString(3);
            Txt("Contact").Text=I18n.T("bug反馈：")+FeedbackAddress;
            Btn("CopyMail").Content=I18n.T("复制邮箱");
            Visible("Summary",false);Visible("AboutPanel",true);
        }
        void CopyMail(){
            try{
                Clipboard.SetText(FeedbackAddress);
                Btn("CopyMail").Content=I18n.T("已复制");
            }catch(System.Runtime.InteropServices.ExternalException){
                Btn("CopyMail").Content=I18n.T("复制失败，重试");
            }
        }
        void Options(){
            var missing=Runtimes.Missing();
            Dialog(I18n.T("设置与工具"),I18n.F("FeMC {0}   /   {1} 个依赖   /   {2}",app.VersionNow,Catalog.Deps.Length,
                (missing.Length==0?I18n.T("运行库齐全"):I18n.T("缺少 ")+String.Join(I18n.Index==1?", ":"、",missing))),
                I18n.F("当前加载核心为 Reloaded-II {0}，可在更新中心管理。",app.CoreVersionNow),I18n.T("完成"),null);
            Visible("Tools",true);
            var prior=app.VersionPrior;
            Btn("Rollback").Content=prior==null?I18n.T("暂无上一版"):I18n.T("切换到 ")+prior;
            Btn("Rollback").IsEnabled=prior!=null;
        }
        void Offer(Package remote){
            update=remote;
            Refresh();
            if(new Version(remote.version)<=new Version(app.VersionNow)){
                Info(I18n.T("已是最新版本"),I18n.T("GitHub 正式版   ·   FeMC ")+remote.version,"#1CAD83");return;
            }
            string notes=remote.notes.Replace("## ","").Trim();
            if(remote.version=="2.8.1")notes=I18n.T("修复了总攻击插画、特写动画的 T 字姿势及部分文本问题。");
            if(notes.Length>1200)notes=notes.Substring(0,1200)+"…";
            Dialog(I18n.T("发现新版本"),"FeMC "+app.VersionNow+"   →   "+remote.version+"      /      "+(remote.size/1048576.0).ToString("0.0")+" MB",
                notes+"\n\n"+I18n.T("下载后自动校验 SHA-256。")+(app.Installed?I18n.T("可在设置中回退。"):Catalog.Packed?I18n.T("内置版本仍保留在启动器中。"):""),
                I18n.T("下载并安装"),()=>Run("update"));
        }
        void RunDependencies(Package[] deps){pendingDeps=deps;Run("deps");}
        void RunDependencyRollback(Component c){pendingRollbackId=c.Id;pendingRollbackName=c.Name;Run("dep-restore");}
        void Fail(Exception ex){
            app.Log(ex.ToString());
            Info(I18n.T("操作未完成"),I18n.T("可在设置中查看启动日志"),"#E33564");
            Dialog(I18n.T("操作未完成"),ex.Message,I18n.T("可从「设置与工具」打开日志。已有的游戏文件不需要重新选择。"),I18n.T("知道了"),null);
        }
        void Report(string label,double value){
            Win.Dispatcher.InvokeAsync(()=>{
                if(cancel==null)return;
                active=value<=-2;
                if(active){Btn("Play").IsEnabled=false;Txt("PlayLabel").Text=value==-3?I18n.T("游戏中"):I18n.T("正在启动");}
                Info(label,active?I18n.T("请保持启动器运行"):"",active?"#1CAD83":"#F0447A");
                Visible("Progress",!active);Visible("Sub",active);
                var bar=UI<ProgressBar>("Progress");bar.IsIndeterminate=value<0;
                if(value>=0)bar.Value=100*Math.Min(value,1);
                if(value==-3)Win.WindowState=WindowState.Minimized;
            });
        }
        async void Run(string mode){
            if(cancel!=null)return;
            var deps=pendingDeps;
            var depId=pendingRollbackId;
            var depName=pendingRollbackName;
            active=false;
            cancel=new CancellationTokenSource();var token=cancel.Token;
            foreach(string b in new[]{"Options","About","ModOptions","Browse","Detect","Check","Original"})Btn(b).IsEnabled=false;
            LanguagePicker.IsEnabled=false;
            Btn("Play").IsDefault=false;
            Visible("Arrow",false);Txt("PlayLabel").Text=I18n.T("取消");
            var work=new Installer(app.Root,token,Report);
            Exception error=null;bool stopped=false;
            try{
                await Task.Run(()=>{
                    if(mode=="restore"){work.Restore();return;}
                    if(mode=="dep-restore"){work.RestoreDependency(game,depId);return;}
                    if(mode=="deps"){work.UpdateDependencies(game,deps);return;}
                    if(mode=="original"){Game.PlayOriginal(work,game,token,Report);return;}
                    work.Prepare(game,mode=="update"?update:null,mode=="repair");
                    if(mode=="play")Game.Play(work,game,token,Report);
                });
            }catch(OperationCanceledException){stopped=true;}
            catch(Exception ex){error=ex;}
            finally{
                active=false;cancel.Dispose();cancel=null;
                foreach(string b in new[]{"Options","About","ModOptions","Browse","Detect","Check","Original"})Btn(b).IsEnabled=true;
                LanguagePicker.IsEnabled=true;
                Btn("Play").IsDefault=true;
                Visible("Sub",true);
            }
            if(closing){Win.Close();return;}
            bool launched=mode=="play"||mode=="original";
            if(launched)Win.WindowState=WindowState.Normal;
            Refresh();
            SyncVersions();
            if(error!=null){Fail(error);return;}
            if(stopped){Info(I18n.T("操作已取消"),I18n.T("可以随时重试"),"#DE9047");return;}
            if(!launched){
                if(mode=="deps"){
                    Component single=deps.Length==1?items.FirstOrDefault(x=>x.Id==deps[0].id):null;
                    string detail=deps.Length==1?((single==null?deps[0].id:single.Name)+" "+deps[0].version):I18n.F("已更新 {0} 个组件",deps.Length);
                    Info(I18n.T("更新完成"),detail+I18n.T("   ·   下次启动即生效"),"#1CAD83");
                }else if(mode=="dep-restore"){
                    string ver=depId==Component.Loader?app.CoreVersionNow:Installer.VersionAt(Path.Combine(app.Mods,depId),depId)??"";
                    Info(I18n.T("已切换版本"),depName+" "+ver+I18n.T("   ·   下次启动即生效"),"#1CAD83");
                }else Info(mode=="update"?I18n.T("更新完成"):mode=="restore"?I18n.T("已切换版本"):I18n.T("重新安装完成"),"FeMC "+app.VersionNow+I18n.T("   ·   下次启动即生效"),"#1CAD83");
            }
        }
#if PREVIEW
        public void Render(string dir){
            Win.Left=-9000;Win.Top=-9000;Win.WindowStartupLocation=WindowStartupLocation.Manual;
            Win.ShowActivated=false;Win.ShowInTaskbar=false;Win.Show();
            Action<string> save=name=>{
                Win.UpdateLayout();
                var bitmap=new RenderTargetBitmap(860,576,96,96,PixelFormats.Pbgra32);
                bitmap.Render(Win);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using(var fs=File.Create(Path.Combine(dir,name+".png")))encoder.Save(fs);
            };
            save("preview");Options();save("tools");Hide();
            Offer(Catalog.Parse(Catalog.Json<Release>(File.ReadAllText(Path.Combine(dir,"release.json")))));save("update");
            Win.Close();
        }
#endif
    }
}
