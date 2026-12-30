using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Femc {
    internal sealed partial class Shell {
        string locationHint;
        bool locating,locationClosed,locationSaveFailed;

        void DrawLocation(){
            Txt("PathText").Text=game??I18n.T("请选择游戏文件 P3R.exe");
            Txt("PathText").ToolTip=game??I18n.T(@"游戏安装目录下的 P3R\Binaries\Win64\P3R.exe");
            Txt("PathHint").Text=locationHint==null?I18n.T("支持 Steam 版《女神异闻录 3 Reload》"):I18n.Retranslate(locationHint);
            if(game!=null&&locationSaveFailed)Txt("PathHint").Text+="  ·  "+I18n.T("无法保存路径，下次将重新检测");
            Txt("PathHint").ToolTip=Txt("PathHint").Text;
        }
        void UseLocation(GameLocation result){
            game=result.Exe;
            locationHint=result.Source;
            locationSaveFailed=!SteamLocator.Remember(app,game);
            Refresh();
        }
        void SelectFile(){
            var dlg=new OpenFileDialog{Title=I18n.T("请选择游戏安装目录中的 P3R.exe"),Filter="Persona 3 Reload|P3R.exe",CheckFileExists=true,Multiselect=false};
            if(game!=null&&Directory.Exists(Path.GetDirectoryName(game)))dlg.InitialDirectory=Path.GetDirectoryName(game);
            else if(Directory.Exists(Game.SteamRoot))dlg.InitialDirectory=Game.SteamRoot;
            if(dlg.ShowDialog(Win)!=true)return;
            if(SteamLocator.Local(dlg.FileName)==null){
                Dialog(I18n.T("请选择本机游戏"),I18n.T("需要本地磁盘或已连接的移动磁盘上的 Steam 版游戏。"),"",I18n.T("重新选择"),SelectFile);
                return;
            }
            if(!Game.Valid(dlg.FileName)){
                Dialog(I18n.T("游戏目录不完整"),I18n.T("无法验证所选的 P3R.exe。"),I18n.T(@"请选择游戏目录 P3R\Binaries\Win64 下的 P3R.exe，并确认 Content\Paks 中的资源已安装。"),I18n.T("重新选择"),SelectFile);
                return;
            }
            UseLocation(new GameLocation(dlg.FileName,I18n.T("已手动选择  ·  游戏文件已验证")));
        }
        void LocationBusy(bool value){
            locating=value;
            LanguagePicker.IsEnabled=!value;
            foreach(string key in new[]{"Detect","Browse","Options","About","ModOptions","Check","Original","Play"})
                Btn(key).IsEnabled=!value;
            Txt("DetectLabel").Text=value?I18n.T("检测中…"):I18n.T("自动检测");
            if(!value)return;
            if(game==null)Txt("PathText").Text=I18n.T("正在查找 Steam 版游戏…");
            Txt("PathHint").Text=I18n.T("正在核对安装位置和游戏文件");
            Txt("PlayLabel").Text=I18n.T("检测中…");
            Info(I18n.T("正在检测游戏位置"),I18n.T("完成后会自动记住有效路径。"),"#DE9047");
        }
        async void Locate(bool force,bool play){
            if(locating||locationClosed||cancel!=null)return;
            LocationBusy(true);
            var current=game;
            bool keepCurrent=false;
            string previous=null;
            GameLocation result=null;
            Exception issue=null;
            try {
                var scan=Task.Run(()=>{
                    previous=current??SteamLocator.Saved(app);
                    result=SteamLocator.Detect(previous,force);
                    keepCurrent=force&&current!=null&&result!=null
                        &&!String.Equals(current,result.Exe,StringComparison.OrdinalIgnoreCase)&&Game.Valid(current);
                });
                // Let the user retry or browse even if Windows is waiting on a disconnected drive.
                if(await Task.WhenAny(scan,Task.Delay(12000))!=scan)throw new TimeoutException("Steam library lookup timed out");
                await scan;
            }catch(Exception ex){issue=ex;app.Log("Detect game: "+ex);}
            if(locationClosed)return;
            LocationBusy(false);
            if(issue!=null){
                Refresh();
                Info(I18n.T("未能完成自动检测"),I18n.T("请重试或手动选择游戏目录中的 P3R.exe。"),"#DE9047");
                return;
            }
            if(result==null){
                game=null;
                locationHint=String.IsNullOrEmpty(previous)?I18n.T("未在 Steam 游戏库中找到有效安装"):I18n.T("上次位置已失效，请检查游戏所在的磁盘");
                Refresh();
                return;
            }
            if(keepCurrent){
                Refresh();
                Dialog(I18n.T("发现另一处游戏安装"),I18n.T("原位置仍然可用，是否改用新位置？"),
                    I18n.F("当前位置\n{0}\n\n检测到的位置\n{1}",current,result.Exe),
                    I18n.T("使用新位置"),()=>{
                        if(Game.Valid(result.Exe))UseLocation(result);
                        else Info(I18n.T("新位置已失效"),I18n.T("请重新检测或手动选择游戏。"),"#DE9047");
                    });
                Visible("Source",false);
                return;
            }
            bool same=String.Equals(previous,result.Exe,StringComparison.OrdinalIgnoreCase);
            string hint=result.FromSaved?
                (force?I18n.T("未找到其他安装  ·  已保留有效位置"):result.Source):
                (!same&&previous!=null?I18n.T("已自动更新位置"):I18n.T("已自动检测"))+"  ·  "+result.Source;
            if(play&&same&&locationHint!=null)hint=locationHint;
            UseLocation(new GameLocation(result.Exe,hint));
            if(play)Run("play");
        }
    }
}
