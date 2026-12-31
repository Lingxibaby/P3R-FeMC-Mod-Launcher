using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Diagnostics;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
class CheckUI {
    static void Check(bool ok,string msg){Console.WriteLine((ok?"PASS ":"FAIL ")+msg);if(!ok)throw new Exception(msg);}
    static void CheckAbout(Window w,Action<string> save,Action<string> click){
        Func<string,FrameworkElement> item=name=>(FrameworkElement)w.FindName(name);
        Func<string,bool> visible=name=>item(name).IsVisible;
        Func<string,bool> ready=name=>visible(name)&&item(name).IsEnabled;
        Func<string,string> text=name=>((TextBlock)item(name)).Text;
        Func<string,Rect> bounds=name=>{
            var el=item(name);
            return el.TransformToVisual(w).TransformBounds(new Rect(el.RenderSize));
        };
        var viewport=new Rect(w.RenderSize);
        viewport.Inflate(1,1);
        Check(ready("About")&&viewport.Contains(bounds("About")),"home About entry visible and enabled");
        click("About");save("about");
        Check(visible("AboutPanel")&&text("Heading")=="关于"&&!visible("Tools"),"About opens from home");
        Check(text("NoResale")=="禁止倒卖！禁止倒卖！禁止倒卖！"&&text("FreeLabel")=="免费资源","exact free resource and no-resale text");
        Check(text("Creator")=="启动器制作：铃晰"&&text("Contact")=="bug反馈：yz225568@qq.com","exact author and feedback address");
        // Check the button state without writing to the system clipboard.
        Check(ready("CopyMail"),"email copy action visible and enabled");
        var card=bounds("Card");
        Check(viewport.Contains(card),"About card fits the launcher");
        card.Inflate(1,1);
        foreach(string name in new[]{"Heading","AboutPanel","NoResale","FreeLabel","Creator","Contact","CopyMail","Confirm","Dismiss"}){
            var area=bounds(name);
            Check(visible(name)&&area.Width>0&&area.Height>0&&card.Contains(area),"About card fits "+name);
        }
        click("Dismiss");w.UpdateLayout();
        Check(!visible("Shade")&&ready("About")&&ready("Play"),"dismiss About to launcher");
        click("About");w.UpdateLayout();
        Check(visible("AboutPanel")&&ready("Confirm"),"reopen About");
        click("Confirm");w.UpdateLayout();
        Check(!visible("Shade")&&ready("Options"),"confirm About to launcher");
        click("Options");w.UpdateLayout();
        Func<bool> toolsReady=()=>text("Heading")=="设置与工具"&&visible("Tools")&&!visible("AboutPanel")&&
            visible("Summary")&&visible("NoteBox")&&ready("ToolsAbout");
        Check(toolsReady(),"settings restored after About");
        Check(viewport.Contains(bounds("Card"))&&bounds("Card").Contains(bounds("ToolsAbout")),"settings and About shortcut fit");
        click("ToolsAbout");w.UpdateLayout();
        Check(text("Heading")=="关于"&&visible("AboutPanel")&&!visible("Tools")&&ready("Confirm"),"About opens from settings");
        click("Confirm");w.UpdateLayout();
        Check(toolsReady(),"confirm About returns to settings");
        click("Dismiss");w.UpdateLayout();
        Check(!visible("Shade")&&ready("About")&&ready("Play"),"dismiss settings after About");
    }
    public class Dependency {
        public string id {get;set;}
        public string version {get;set;}
    }
    // Build a new, disposable profile from release metadata, never from the player's files.
    static string Profile(Assembly ass){
        string root=Path.GetFullPath(Path.Combine(@"evidence\v250\ui-test","run-"+Guid.NewGuid().ToString("N").Substring(0,10)));
        Directory.CreateDirectory(root);
        Action<string,string> write=(rel,data)=>{
            var file=Path.Combine(root,rel);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file,data);
        };
        write("manual-check.flag","1");
        write("language.txt","zh-CN");
        write("game.txt",Path.Combine(root,@"old\P3R\Binaries\Win64\P3R.exe"));
        write(@"R2\User\Mods\p3rpc.essentials\Config.json","{\"IntroSkip\":\"None\"}");
        write(@"R2\User\Mods\p3rpc.femc\Config.json","{\"TestExtension\":{\"Value\":\"你好\"},\"AOATrue\":\"esaadrien\"}");
        write("settings-sample.json","{\"BustupTrue\":\"Lisa\",\"CutinTrue\":\"berrycha\",\"GroupEventTrue\":\"bichelle\",\"KyotoEventTrue\":\"ely\",\"LevelUpTrue\":\"Ely\"}");
        var json=new JavaScriptSerializer();
        using(var reader=new StreamReader(ass.GetManifestResourceStream("dependencies"))){
            var deps=json.Deserialize<Dependency[]>(reader.ReadToEnd());
            Check(deps.Length==22,"22 embedded dependency manifests");
            foreach(var d in deps.Concat(new[]{new Dependency{id="p3rpc.femc",version="2.8.1"}})){
                if(!System.Text.RegularExpressions.Regex.IsMatch(d.id,@"^[A-Za-z0-9][A-Za-z0-9._-]*$"))throw new InvalidDataException();
                write(Path.Combine(@"R2\Mods",d.id,"ModConfig.json"),json.Serialize(new{ModId=d.id,ModVersion=d.version}));
            }
        }
        using(var engine=ass.GetManifestResourceStream("engine"))
        using(var zip=new ZipArchive(engine,ZipArchiveMode.Read)){
            foreach(var name in new[]{"FeMC.Host.dll","Loader/X64/Reloaded.Mod.Loader.dll"}){
                var file=Path.Combine(root,"Core",name);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using(var source=zip.GetEntry(name).Open())using(var dest=File.Create(file))source.CopyTo(dest);
            }
        }
        return root;
    }
    [STAThread] static int Main(string[] args){
        Console.OutputEncoding=System.Text.Encoding.UTF8;
        var app=new Application();
        var ass=Assembly.LoadFile(Path.GetFullPath(args[0]));
        var t=ass.GetType("Femc.Shell");
        string root=Profile(ass);
        Directory.CreateDirectory(@"evidence\v250\ui");
        string cache=Path.Combine(root,"game.txt"),stale=File.ReadAllText(cache);
        Check(!File.Exists(stale),"stale saved location in isolated profile");
        const BindingFlags fields=BindingFlags.NonPublic|BindingFlags.Instance;
        var shell=t.GetConstructor(fields,null,new Type[]{typeof(string)},null).Invoke(new object[]{root});
        var w=(Window)t.GetField("Win",fields).GetValue(shell);
        w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=-9900;w.Top=-9900;w.ShowActivated=false;w.ShowInTaskbar=false;int result=2;
        w.Loaded+=async (s,e)=>{try{
            Action<string> save=n=>{
                w.UpdateLayout();
                var bmp=new RenderTargetBitmap(860,576,96,96,PixelFormats.Pbgra32);bmp.Render(w);
                var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
                using(var stream=File.Create("evidence/v250/ui/"+n+".png"))enc.Save(stream);
            };
            Func<string,Button> btn=n=>(Button)w.FindName(n);
            Action<string> click=n=>btn(n).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Func<string,string> text=n=>((TextBlock)w.FindName(n)).Text;
            var list=(ListBox)w.FindName("ModList");var groups=(ComboBox)w.FindName("ModGroup");
            var panel=(StackPanel)w.FindName("Editors");var search=(TextBox)w.FindName("ModSearch");
            Func<int,FrameworkElement> editor=i=>(FrameworkElement)((Grid)((Border)panel.Children[i]).Child).Children[2];
            Func<int,TextBox> box=i=>(TextBox)((Border)((DockPanel)editor(i)).Children.Cast<UIElement>().Last()).Child;
            Func<Task> waitForLocation=async ()=>{
                var watch=Stopwatch.StartNew();
                do{
                    await Task.Delay(40);
                    if(watch.Elapsed.TotalSeconds>30){
                        save("detection-timeout");
                        throw new TimeoutException("Location scan: "+text("PathText")+" / "+text("Status")+" / "+text("Sub"));
                    }
                }while(!btn("Detect").IsEnabled||!text("PathText").EndsWith("P3R.exe",StringComparison.OrdinalIgnoreCase));
                Console.WriteLine("Location detected in "+watch.ElapsedMilliseconds+" ms: "+text("PathText"));
            };
            await waitForLocation();
            var path=text("PathText");
            Check(!String.Equals(stale,path,StringComparison.OrdinalIgnoreCase)&&File.Exists(path),"real installed game found without selecting a file");
            Check(path.EndsWith(@"\P3R\Binaries\Win64\P3R.exe",StringComparison.OrdinalIgnoreCase),"Win64 executable selected");
            var paks=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path),@"..\..\Content\Paks"));
            Check(File.Exists(Path.Combine(paks,"global.utoc"))&&Directory.EnumerateFiles(paks,"*.pak").Any(),"game content present");
            Check(String.Equals(path,File.ReadAllText(cache).Trim(),StringComparison.OrdinalIgnoreCase),"invalid game.txt replaced automatically");
            Check(btn("Browse").IsEnabled&&btn("Play").IsEnabled&&text("PlayLabel")=="启动 FeMC"&&text("DetectLabel")=="自动检测","manual selection and launch controls available");
            // Let the banner and controls finish their entrance before capturing the home page.
            await Task.Delay(900);
            save("home");
            bool rescanning=false;
            DependencyPropertyChangedEventHandler watcher=(sender,change)=>{if(!(bool)change.NewValue)rescanning=true;};
            btn("Detect").IsEnabledChanged+=watcher;
            click("Detect");
            await waitForLocation();
            btn("Detect").IsEnabledChanged-=watcher;
            Check(rescanning,"manual rescan starts and restores detection control");
            Check(text("DetectLabel")=="自动检测"&&btn("Browse").IsEnabled&&btn("Play").IsEnabled&&text("PlayLabel")=="启动 FeMC","controls ready again");
            Check(String.Equals(path,text("PathText"),StringComparison.OrdinalIgnoreCase)&&String.Equals(path,File.ReadAllText(cache).Trim(),StringComparison.OrdinalIgnoreCase),"manual rescan keeps the same installed game");
            save("rescan");
            Check(w.Title=="哈姆子mod启动器"&&text("AppName")==w.Title,"launcher title and visible name");
            Check(((TextBlock)w.FindName("AppName")).ActualWidth>80,"title laid out");
            CheckAbout(w,save,click);
            var languages=(ComboBox)w.FindName("LanguagePicker");
            Check(languages.Items.Cast<string>().SequenceEqual(new[]{"简体中文","English","日本語"}),"language choices");
            var config=Path.Combine(root,@"R2\User\Mods\p3rpc.femc\Config.json");
            var untouched=File.ReadAllBytes(config);
            var savedAt=Path.Combine(root,"language.txt");
            var savedCode=new[]{"zh-CN","en-US","ja-JP"};
            foreach(int lang in new[]{1,2,0}){
                var code=savedCode[lang];
                languages.SelectedIndex=lang;
                await Task.Delay(65);w.UpdateLayout();
                Check(File.ReadAllText(savedAt)==code&&String.Equals(w.Language.IetfLanguageTag,code,StringComparison.OrdinalIgnoreCase),"persist language "+code);
                Check(text("AppName")==w.Title&&text("PlayLabel")==new[]{"启动 FeMC","Launch FeMC","FeMC を起動"}[lang],"main language "+code);
                Check(text("DetectLabel")==new[]{"自动检测","Detect","自動検出"}[lang],"rescan button "+code);
                Check(text("PathText")==path,"location unchanged "+code);
                if(lang==1)Check(!System.Text.RegularExpressions.Regex.IsMatch(text("PathHint"),@"[\u4E00-\u9FFF]"),"cached hint translated");
                save(code);
                click("Options");await Task.Delay(400);save(code+"-tools");
                var version=ass.GetName().Version.ToString(3);
                var credits=((StackPanel)w.FindName("Tools")).Children.OfType<DockPanel>()
                    .SelectMany(d=>d.Children.OfType<TextBlock>()).Single().Text;
                Check(credits.Contains(version)&&credits.Contains(w.Title),"localized launcher version "+code);
                Check(text("Heading")==new[]{"设置与工具","Settings & tools","設定とツール"}[lang],"tools language "+code);
                click("ToolsAbout");await Task.Delay(400);save(code+"-about");
                Check(text("Heading")==new[]{"关于","About","概要"}[lang]&&text("Contact").Contains("yz225568@qq.com"),"about language "+code);
                click("Dismiss");
                // Exercise the offline view without initiating a real web check.
                t.GetField("lastScan",fields).SetValue(shell,DateTime.UtcNow);
                click("Check");await Task.Delay(400);save(code+"-updates");
                Check(((ItemsControl)w.FindName("UpdateList")).Items.Count==24&&text("Heading")==new[]{"更新中心","Update center","更新センター"}[lang],"24 update rows "+code);
                click("Dismiss");
                // The diagonal wipe takes 550 ms and the gallery fades in over 200 ms.
                click("ModOptions");await Task.Delay(700);save(code+"-mods");
                Check(list.Items.Count==23&&text("ModCount").Contains("865"),"all settings "+code);
                var category=new[]{"人物外观","Appearance","キャラクター外観"}[lang];
                Check(groups.Items[0].ToString().Contains(category),"appearance group "+code);
                var tile=(Button)((DockPanel)((Grid)((Border)panel.Children[0]).Child).Children[0]).Children[0];
                tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(350);save(code+"-gallery");
                Check(text("GalleryTitle")==new[]{"总攻击终结插画","All-Out Attack finisher","総攻撃フィニッシュイラスト"}[lang],"translated field label "+code);
                Check(((Image)w.FindName("ArtFull")).Source!=null&&btn("GalleryChoose").Content.ToString()==new[]{"保留当前","Keep current","変更しない"}[lang],"gallery localization "+code);
                click("GalleryNext");
                Check(btn("GalleryChoose").Content.ToString()==new[]{"选用这款","Use style","これを使う"}[lang],"gallery choice "+code);
                click("GalleryClose");
                search.Text=category;
                Check(panel.Children.Count==10,"localized search "+code);
                click("ClearSearch");
                click("ModBack");
                Check(File.ReadAllBytes(config).SequenceEqual(untouched),"no config edits "+code);
                var reopened=t.GetConstructor(fields,null,new Type[]{typeof(string)},null).Invoke(new object[]{root});
                var testWindow=(Window)t.GetField("Win",fields).GetValue(reopened);
                Check(((ComboBox)testWindow.FindName("LanguagePicker")).SelectedIndex==lang&&testWindow.Title==w.Title,"language restored on reopen "+code);
                testWindow.Close();
            }
            // Another valid position must remain selected until the user explicitly accepts the change.
            var second=Profile(ass);
            var alternate=Path.Combine(second,@"自选 游戏位置\P3R");
            var alternateExe=Path.Combine(alternate,@"Binaries\Win64\P3R.exe");
            var alternateCache=Path.Combine(second,"game.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(alternateExe));
            Directory.CreateDirectory(Path.Combine(alternate,@"Content\Paks"));
            File.WriteAllText(alternateExe,"non-executable test fixture");
            File.WriteAllText(Path.Combine(alternate,@"Content\Paks\global.utoc"),"fixture");
            File.WriteAllText(Path.Combine(alternate,@"Content\Paks\chunk.pak"),"fixture");
            File.WriteAllText(alternateCache,alternateExe);
            var instance=t.GetConstructor(fields,null,new Type[]{typeof(string)},null).Invoke(new object[]{second});
            var other=(Window)t.GetField("Win",fields).GetValue(instance);
            other.WindowStartupLocation=WindowStartupLocation.Manual;other.Left=-9900;other.Top=-9900;other.ShowActivated=false;other.ShowInTaskbar=false;
            try{
                Func<string,Button> button=n=>(Button)other.FindName(n);
                Action<string> press=n=>button(n).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Func<string> shown=()=>((TextBlock)other.FindName("PathText")).Text;
                Func<Task> settle=async ()=>{
                    var clock=Stopwatch.StartNew();
                    do{
                        await Task.Delay(50);
                        if(clock.Elapsed.TotalSeconds>18)throw new TimeoutException("game switch");
                    }while(!button("Detect").IsEnabled&&!button("Dismiss").IsVisible);
                };
                other.Show();await settle();
                Check(String.Equals(alternateExe,shown(),StringComparison.OrdinalIgnoreCase),"startup respects a valid saved location");
                press("Detect");await settle();
                Check(button("Dismiss").IsVisible&&((TextBlock)other.FindName("Note")).Text.Contains(path)
                    &&File.ReadAllText(alternateCache)==alternateExe,"different installation requires confirmation");
                press("Dismiss");
                Check(shown()==alternateExe&&File.ReadAllText(alternateCache)==alternateExe,"cancel keeps the original location");
                press("Detect");await settle();
                Check(button("Confirm").IsVisible&&button("Confirm").IsEnabled,"location switch offered again");
                press("Confirm");
                Check(File.ReadAllText(alternateCache)==path&&shown()==path,"only confirmed location was persisted");
            }finally{other.Close();}
            var timer=Stopwatch.StartNew();
            click("ModOptions");w.UpdateLayout();
            Console.WriteLine("First open "+timer.ElapsedMilliseconds+"ms "+text("ModCount"));
            Check(list.Items.Count==23&&text("ModCount").Contains("865"),"23 components 865 settings");
            await Task.Delay(120);save("mod");
            Check(groups.Items.Count>15&&panel.Children.Count==10,"first art group");
            var aoa=(ComboBox)editor(0);Check(aoa.SelectedIndex==5&&aoa.Items.Count==14,"official art and default");
            Func<int,Button> thumb=i=>(Button)((DockPanel)((Grid)((Border)panel.Children[i]).Child).Children[0]).Children[0];
            var gallery=(WrapPanel)w.FindName("GalleryTiles");
            var preview=(Image)w.FindName("ArtFull");
            var filter=(TextBox)w.FindName("GallerySearch");
            Action<int> open=i=>thumb(i).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            open(2);await Task.Delay(100);save("portraits");
            click("ZoomIn");Check(((Border)w.FindName("ArtZoom")).IsVisible&&((Image)w.FindName("ZoomPicture")).Source==preview.Source,"full image");
            click("ZoomClose");Check(!((Border)w.FindName("ArtZoom")).IsVisible&&((Border)w.FindName("GalleryPanel")).IsEnabled,"back to gallery");
            Check(gallery.Children.Count==49&&text("GalleryCaption")=="Adrien","portrait browser");
            click("GalleryNext");Check(text("GalleryCaption")=="Neptune","next candidate");
            click("GalleryPrev");Check(text("GalleryCaption")=="Adrien","previous candidate");
            filter.Text="Lisa";Check(gallery.Children.Count==1&&preview.Source!=null,"alias filtered");
            filter.Text="no-match-string";Check(!btn("GalleryChoose").IsEnabled&&preview.Source==null,"empty search");
            click("GalleryClear");click("GalleryClose");
            Check(((ComboBox)editor(2)).SelectedIndex==0&&!btn("SaveOptions").IsEnabled,"cancel without changes");
            int visited=0;
            for(int i=0;i<10;i++){
                open(i);
                if(i==0||i==3||i==5||i==8||i==9){await Task.Delay(75);save("example-"+i);}
                if(i==5){click("ZoomIn");save("zoom");click("ZoomClose");}
                foreach(Button tile in gallery.Children){
                    tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(preview.Source==null)throw new Exception("no preview for row "+i+" "+tile.Tag);
                    if(btn("GalleryAlternate").IsVisible){
                        var first=preview.Source;click("GalleryAlternate");
                        if(preview.Source==null||preview.Source==first)throw new Exception("pair "+i+" "+tile.Tag);
                        visited++;
                    }
                    visited++;
                }
                click("GalleryClose");
            }
            Check(visited==116,"100 choices and 16 alternate previews loaded");
            var toggle=(CheckBox)editor(9);toggle.IsChecked=false;toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            open(9);click("GalleryChoose");Check(toggle.IsChecked==true&&!btn("SaveOptions").IsEnabled,"enable option without stock image");
            open(0);((Button)gallery.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(aoa.SelectedIndex==5,"tentative preview separate from settings");
            click("GalleryChoose");Check(aoa.SelectedIndex==0&&btn("SaveOptions").IsEnabled,"apply gallery selection");
            save("changed");
            search.Text="人物外观";Check(panel.Children.Count==10,"search by menu name");search.Clear();
            groups.SelectedIndex=1;
            var chk=(CheckBox)editor(2);chk.IsChecked=false;chk.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            save("voice");
            search.Text="MailIconOuterCircleColorEx";
            Check(panel.Children.Count==1&&box(0).Text=="#90214DAF","RGBA channels");
            box(0).Text="#G123";Check(!btn("SaveOptions").IsEnabled,"bad color blocked");
            box(0).Text="#36125580";Check(btn("SaveOptions").IsEnabled,"valid color");
            search.Clear();groups.SelectedIndex=Enumerable.Range(0,groups.Items.Count).First(i=>groups.Items[i].ToString().StartsWith("配色"));
            await Task.Delay(80);save("colors");
            search.Text="服装";save("search");search.Clear();
            list.SelectedIndex=1;save("p3r");
            Check(text("CurrentMod")=="P3R 基础设置"&&panel.Children.Count==5,"essentials list");
            ((ComboBox)editor(1)).SelectedIndex=2;
            list.SelectedIndex=2;save("costume");
            Check(text("CurrentMod")=="服装框架","costumes");
            list.SelectedIndex=22;save("library");Check(panel.Children.Count==0&&text("EmptyReason").Contains("独立"),"no configurable fields exposed");
            list.SelectedIndex=0;
            int total=0;
            for(int i=0;i<list.Items.Count;i++){
                list.SelectedIndex=i;
                for(int j=0;j<groups.Items.Count;j++){
                    groups.SelectedIndex=j;
                    total+=panel.Children.Count;
                    while(btn("PageNext").IsEnabled){click("PageNext");total+=panel.Children.Count;}
                }
            }
            Check(total==865,"visited every editable option");
            list.SelectedIndex=0;
            Check(btn("SaveOptions").IsEnabled&&(string)btn("SaveOptions").Content=="保存 4 项","4 pending changes across mods");
            click("SaveOptions");
            Check(text("ModHint").Contains("已保存 4"),"saved");
            var baseDir=Path.Combine(root,@"R2\User\Mods");
            string main=File.ReadAllText(Path.Combine(baseDir,@"p3rpc.femc\Config.json"));
            Check(main.Contains("你好")&&main.Contains("\"AOATrue\":\"Ely\"")&&main.Contains("\"bluehairandpronounce\":false")&&main.Contains("\"A\":128")&&main.Contains("\"R\":54"),"user JSON preserves unknown values and typed choice/bool/color");
            Check(File.ReadAllText(Path.Combine(baseDir,@"p3rpc.essentials\Config.json")).Contains("\"IntroSkip\":\"MainMenu\""),"enum names serialized");
            Check(Directory.GetFiles(Path.Combine(root,"OptionsBackup"),"Config.json",SearchOption.AllDirectories).Length>=2,"automatic backups");
            click("ModBack");click("ModOptions");Check(((ComboBox)editor(0)).SelectedIndex==0,"choice loaded again");
            click("ResetGroup");Check(((ComboBox)editor(0)).SelectedIndex==5,"restore defaults");
            click("UndoAll");Check(((ComboBox)editor(0)).SelectedIndex==0&&!btn("SaveOptions").IsEnabled,"revert pending changes");
            click("ModBack");Check(btn("Play").IsEnabled&&btn("Check").IsEnabled,"back to launcher");
            click("Options");Check(text("Heading")=="设置与工具","tools still available");save("settings");click("Dismiss");
            var meta=Path.Combine(root,@"R2\Mods\p3rpc.femc\ModConfig.json");
            var old=File.ReadAllBytes(meta);
            try {
                File.WriteAllText(meta,"{\"ModId\":\"p3rpc.femc\",\"ModVersion\":\"2.7.0\"}");
                click("ModOptions"); Check(text("ModCount").Contains("864"),"bundled version 2.7.0");
                visited=0;
                for(int i=0;i<10;i++){
                    open(i);
                    foreach(Button tile in gallery.Children){
                        tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if(preview.Source==null)throw new Exception("2.7.0 preview "+tile.Tag);
                        if((string)tile.Tag=="Kaia"){
                            var a=gallery.Children.Cast<Button>().First(b=>(string)b.Tag=="Kaia");
                            Check(a!=null,"legacy Kaia image loaded");
                        }
                        if(btn("GalleryAlternate").IsVisible){
                            click("GalleryAlternate");if(preview.Source==null)throw new Exception("legacy alt");visited++;
                        }
                        visited++;
                    }
                    click("GalleryClose");
                }
                Check(visited==107,"92 choices and 15 alternate images loaded on 2.7.0");click("ModBack");
            }finally{File.WriteAllBytes(meta,old);}
            var fixture=Path.Combine(root,"settings-sample.json");
            if(File.Exists(fixture)){
                var dest=Path.Combine(baseDir,@"p3rpc.femc\Config.json");
                File.Copy(fixture,dest,true);
                click("ModOptions");await Task.Delay(100);save("user-menu");
                Check(!btn("SaveOptions").IsEnabled,"existing settings unmodified on open");
                foreach(int idx in new[]{2,3,4,5,6}){
                    var combo=(ComboBox)editor(idx);
                    var name=combo.SelectedItem.ToString();
                    open(idx);await Task.Delay(65);
                    Check(text("GalleryCaption")==name&&preview.Source!=null,"existing choice "+name);
                    save("user-art-"+idx);click("GalleryClose");
                }
                click("ModBack");
                Check(File.ReadAllBytes(dest).SequenceEqual(File.ReadAllBytes(fixture)),"existing configuration identical after browsing");
            }
            result=0;
        }catch(Exception ex){Console.WriteLine(ex.ToString());t.GetField("modBook",fields).SetValue(shell,null);}w.Close();};
        app.Run(w);return result;
    }
}



