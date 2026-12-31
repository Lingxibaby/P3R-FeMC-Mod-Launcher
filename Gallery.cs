using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Femc {
    internal sealed partial class Shell {
        ZipArchive portraitArchive;
        readonly Dictionary<string,BitmapImage> smallPictures=new Dictionary<string,BitmapImage>(StringComparer.OrdinalIgnoreCase);
        static readonly string[] previewKeys={"AOATrue","AOAText","BustupTrue","CutinTrue","GroupEventTrue","KyotoEventTrue","LevelUpTrue","PartyPanelTrue","ShardTrue","CustomBustups"};
        internal sealed class Art {
            public string Name { get; set; }
            public Brush Backdrop { get; set; }
            public ImageBrush Illustration { get; set; }
            internal string Id,Value;
            public override string ToString(){return Name;}
        }
        sealed class GalleryState {
            public ModSetting Setting;
            public Art[] Choices;
            public List<int> Filtered=new List<int>();
            public Dictionary<int,Button> Buttons=new Dictionary<int,Button>();
            public int Index;
            public bool Alt;
            public Button Owner;
            public FrameworkElement Input;
        }
        GalleryState gallery;
        bool HasArt(ModSetting f){
            return currentPage!=null&&currentPage.Def.id==Catalog.Mod&&previewKeys.Contains(f.Def.key);
        }
        BitmapImage PictureFor(string id,bool small){
            BitmapImage picture;
            if(small&&smallPictures.TryGetValue(id,out picture))return picture;
            try{
                if(portraitArchive==null)portraitArchive=new ZipArchive(Catalog.Open("portraits"),ZipArchiveMode.Read);
                var entry=portraitArchive.GetEntry(id+(small?".small.png":".large.png"));
                if(entry==null)return null;
                using(var s=entry.Open())using(var memory=new MemoryStream()){
                    s.CopyTo(memory);memory.Position=0;
                    picture=new BitmapImage();picture.BeginInit();picture.CacheOption=BitmapCacheOption.OnLoad;
                    picture.StreamSource=memory;picture.EndInit();picture.Freeze();
                }
                if(small)smallPictures[id]=picture;
                return picture;
            }catch(Exception ex){app.Log("Artwork "+id+" "+ex.Message);return null;}
        }
        Art MakeArt(ModSetting f,string value,string name){
            string key=f.Def.key;
            string id=key+"."+value;
            if(key=="BustupTrue"&&value=="Kaia"&&currentPage.Version=="2.7.0")id+=".270";
            var pic=PictureFor(id,true);
            var brush=new ImageBrush(pic);
            bool portrait=key=="BustupTrue"||key=="CustomBustups"||key=="ShardTrue";
            bool landscape=key=="CutinTrue"||key=="GroupEventTrue"||key=="KyotoEventTrue";
            brush.Stretch=landscape?Stretch.UniformToFill:Stretch.Uniform;
            if(portrait){
                brush.ViewboxUnits=BrushMappingMode.RelativeToBoundingBox;
                brush.Viewbox=new Rect(0,0,1,key=="BustupTrue"?.72:.78);
            }
            if(key=="KyotoEventTrue")brush.AlignmentX=AlignmentX.Left;
            brush.Freeze();
            return new Art{Id=id,Name=name,Value=value,Illustration=brush,
                Backdrop=Paint(key=="AOAText"?"#B81650":key=="LevelUpTrue"?"#FFC0CF":"#FFE3EC")};
        }
        Art[] ArtChoices(ModSetting f){
            if(f.Def.key=="CustomBustups")return new[]{MakeArt(f,"true","Adrien")};
            return f.Def.choices.Select(c=>MakeArt(f,c.key,c.ToString())).ToArray();
        }
        Border ArtworkTile(Art a,double w,double h,bool full){
            var frame=new Border{Background=a.Backdrop,CornerRadius=new CornerRadius(7),Width=w,Height=h};
            var brush=a.Illustration;
            if(w>=150){
                brush=brush.Clone();brush.ImageSource=PictureFor(a.Id,false)??a.Illustration.ImageSource;
            }
            var image=new Border{Background=brush,CornerRadius=new CornerRadius(6)};
            if(a.Id.StartsWith("AOAText."))image.Margin=new Thickness(6);
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            frame.Child=image;
            if(full)frame.ToolTip=a.Name;
            return frame;
        }
        void RowPreview(Button button,ModSetting f,Art[] art){
            var selected=art.FirstOrDefault(a=>a.Value==f.Text);
            bool off=f.Def.key=="CustomBustups"&&f.Text!="true";
            if(off)selected=art[0];
            if(selected==null||selected.Illustration.ImageSource==null){
                button.Content=I18n.T("查看");button.ToolTip=I18n.T("点击查看可选图片");return;
            }
            var frame=ArtworkTile(selected,81,62,false);
            var container=new Grid();container.Children.Add(frame);
            if(off)frame.Opacity=.48;
            var marker=new Border{VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Right,
                Background=Paint("#AD4A0F2A"),CornerRadius=new CornerRadius(5,0,6,0),Padding=new Thickness(4,3,4,3)};
            marker.Child=new TextBlock{FontFamily=new FontFamily(off?(I18n.Code=="ja-JP"?"Yu Gothic UI":"Microsoft YaHei UI"):"Segoe MDL2 Assets"),
                Text=off?I18n.T("已关闭"):"\uE8A3",FontSize=10,Foreground=Brushes.White};
            container.Children.Add(marker);button.Content=container;
            button.ToolTip=(off?I18n.T("预览启用后的效果"):selected.Name)+"  ·  "+I18n.T("点击查看大图");
            AutomationProperties.SetName(button,I18n.F("预览 {0} {1}",f.Def.label,selected.Name));
        }
        void Zoom(bool expand){
            if(gallery==null)return;
            var picture=UI<Image>("ArtFull").Source;
            if(expand&&picture==null)return;
            UI<Border>("GalleryPanel").IsEnabled=!expand;
            Visible("ArtZoom",expand);
            UI<Image>("ZoomPicture").Source=expand?picture:null;
            if(expand){
                UI<Border>("ZoomBackdrop").Background=UI<Border>("ArtStage").Background;
                Txt("ZoomLabel").Text=gallery.Setting.Def.label+"   /   "+Txt("GalleryCaption").Text+"      ·      "+I18n.T("点击图片返回");
                Btn("ZoomClose").Focus();
            }else Btn("GalleryChoose").Focus();
        }
        void SetupGallery(){
            Bind("ZoomIn",()=>Zoom(true));Bind("ZoomClose",()=>Zoom(false));
            UI<Border>("ArtStage").MouseLeftButtonUp+=(s,e)=>{e.Handled=true;Zoom(true);};
            UI<Border>("ZoomBackdrop").MouseLeftButtonUp+=(s,e)=>{e.Handled=true;Zoom(false);};
            Bind("GalleryClose",()=>CloseGallery(false));
            Bind("GalleryChoose",()=>CloseGallery(true));
            Bind("GalleryPrev",()=>MoveGallery(-1));
            Bind("GalleryNext",()=>MoveGallery(1));
            Bind("GalleryClear",()=>UI<TextBox>("GallerySearch").Clear());
            Bind("GalleryAlternate",()=>{
                if(gallery==null)return;gallery.Alt=!gallery.Alt;PaintGallery(false);
            });
            UI<TextBox>("GallerySearch").TextChanged+=(s,e)=>{if(gallery!=null)FilterGallery();};
            Win.PreviewKeyDown+=(s,e)=>{
                if(gallery==null)return;
                if(UI<Border>("ArtZoom").IsVisible){
                    if(e.Key==Key.Escape||e.Key==Key.Enter||e.Key==Key.Space)Zoom(false);
                    e.Handled=true;return;
                }
                if(e.Key==Key.Escape){e.Handled=true;CloseGallery(false);return;}
                if(Keyboard.Modifiers==ModifierKeys.Control&&(e.Key==Key.S||e.Key==Key.F)){
                    e.Handled=true;
                    if(e.Key==Key.F&&UI<TextBox>("GallerySearch").IsVisible)UI<TextBox>("GallerySearch").Focus();
                    return;
                }
                if(UI<TextBox>("GallerySearch").IsKeyboardFocused)return;
                if(e.Key==Key.Left||e.Key==Key.Right){e.Handled=true;MoveGallery(e.Key==Key.Right?1:-1);}
            };
            Win.Closed+=(s,e)=>{if(portraitArchive!=null)portraitArchive.Dispose();};
        }
        void OpenGallery(ModSetting f,Art[] choices,Button owner,FrameworkElement input){
            if(gallery!=null||choices.Length==0)return;
            UI<TextBox>("GallerySearch").Clear();
            gallery=new GalleryState{Setting=f,Owner=owner,Input=input,Choices=choices,
                Index=Math.Max(0,Array.FindIndex(choices,c=>c.Value==f.Text))};
            Txt("GalleryTitle").Text=f.Def.label;Txt("GalleryTitle").ToolTip=f.Def.label;Txt("GalleryTitle").MaxWidth=280;Txt("GalleryTitle").TextTrimming=TextTrimming.CharacterEllipsis;
            Txt("GalleryCount").Text=I18n.F("{0} 款",choices.Length);
            bool single=choices.Length==1;
            Visible("GalleryFind",choices.Length>=9);
            Visible("SoloDetails",single);Visible("GalleryScroll",!single);
            Visible("GalleryPrev",!single);Visible("GalleryNext",!single);
            Txt("SoloStatus").Text=f.Text=="true"?I18n.T("当前已启用"):I18n.T("当前已关闭");
            Txt("SoloStatus").Foreground=Paint(f.Text=="true"?"#12765D":"#967446");
            UI<Border>("ModPanel").IsEnabled=false;
            Visible("GalleryPanel",true);
            FilterGallery();
            Btn("GalleryChoose").Focus();
        }
        void FilterGallery(){
            var g=gallery;
            string q=UI<TextBox>("GallerySearch").Text.Trim();
            Visible("GallerySearchHint",q=="");Visible("GalleryClear",q!="");
            var tiles=UI<WrapPanel>("GalleryTiles");tiles.Children.Clear();
            g.Buttons.Clear();g.Filtered.Clear();
            int count=g.Choices.Length;
            tiles.ItemWidth=count==2?302:count<=6?173:116;
            tiles.ItemHeight=count<=4?171:114;
            for(int i=0;i<g.Choices.Length;i++){
                int index=i;
                var a=g.Choices[i];
                if(!Match(a.Name,q)&&!Match(a.Value,q))continue;
                g.Filtered.Add(index);
                var option=new Button{Padding=new Thickness(3,3,3,2),Margin=new Thickness(3,2,3,3),
                    BorderThickness=new Thickness(1.5),Tag=a.Value,ToolTip=a.Name};
                var contents=new StackPanel();
                double tw=tiles.ItemWidth-17,th=tiles.ItemHeight-38;
                contents.Children.Add(ArtworkTile(a,tw,th,false));
                contents.Children.Add(new TextBlock{Text=a.Name,FontSize=12,Margin=new Thickness(0,4,0,0),TextTrimming=TextTrimming.CharacterEllipsis,
                    Width=tw,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
                option.Content=contents;
                AutomationProperties.SetName(option,a.Name);
                option.Click+=(s,e)=>{if(gallery!=g)return;g.Index=index;g.Alt=false;PaintGallery(false);};
                tiles.Children.Add(option);g.Buttons.Add(i,option);
            }
            if(g.Filtered.Count!=0&&!g.Filtered.Contains(g.Index)){g.Index=g.Filtered[0];g.Alt=false;}
            Visible("GalleryEmpty",g.Filtered.Count==0);
            UI<ScrollViewer>("GalleryScroll").ScrollToTop();
            PaintGallery(true);
        }
        void PaintGallery(bool scroll){
            var g=gallery;
            bool has=g.Filtered.Count>0;
            Btn("GalleryChoose").IsEnabled=has;
            Btn("GalleryPrev").IsEnabled=Btn("GalleryNext").IsEnabled=g.Filtered.Count>1;
            bool pair=g.Setting.Def.key=="AOATrue"||g.Setting.Def.key=="KyotoEventTrue";
            Visible("GalleryAlternate",pair&&has);
            Btn("GalleryAlternate").Content=I18n.F("切换画面  {0} / 2",g.Alt?2:1);
            foreach(var kv in g.Buttons){
                bool on=kv.Key==g.Index;
                kv.Value.BorderBrush=on?Paint("#F0447A"):Brushes.Transparent;
                kv.Value.Background=on?Paint("#FFE3EC"):Brushes.Transparent;
                kv.Value.Foreground=on?Paint("#B81650"):Paint("#5A2A3D");
            }
            var img=UI<Image>("ArtFull");
            var stage=UI<Border>("ArtStage");
            if(!has){
                img.Source=null;Visible("ArtFallback",false);
                Txt("GalleryPosition").Text=Txt("GalleryCaption").Text="";return;
            }
            var a=g.Choices[g.Index];
            string k=g.Setting.Def.key;
            bool enabled=a.Value==g.Setting.Text;
            var bg=new LinearGradientBrush();
            bg.StartPoint=new Point(0,0);bg.EndPoint=new Point(1,1);
            bg.GradientStops.Add(new GradientStop(k=="AOAText"?Color.FromRgb(192,25,78):Color.FromRgb(255,246,249),0));
            bg.GradientStops.Add(new GradientStop(k=="AOAText"?Color.FromRgb(58,23,54):
                k=="LevelUpTrue"?Color.FromRgb(255,167,201):Color.FromRgb(249,211,227),1));
            stage.Background=bg;
            img.Source=PictureFor(a.Id+(g.Alt?".alt":""),false);
            img.Margin=new Thickness(k=="AOAText"?34:10);
            Visible("ArtFallback",img.Source==null);
            Txt("GalleryCaption").Text=a.Name;Txt("GalleryCaption").ToolTip=a.Name;
            Txt("GalleryPosition").Text=(g.Filtered.IndexOf(g.Index)+1)+" / "+g.Filtered.Count+(enabled?"    ·    "+I18n.T("当前选择"):"");
            Btn("GalleryChoose").Content=enabled?I18n.T("保留当前"):k=="CustomBustups"?I18n.T("启用立绘"):I18n.T("选用这款");
            Txt("GalleryNote").Text=enabled?(g.Choices.Length>1?I18n.T("按 ← 或 → 键切换预览。"):I18n.T("点击左图可放大查看。")):I18n.T("选用后，回到选项页保存设置。");
            if(scroll&&g.Choices.Length>1){UI<WrapPanel>("GalleryTiles").UpdateLayout();g.Buttons[g.Index].BringIntoView();}
        }
        void MoveGallery(int step){
            var g=gallery;
            if(g==null||g.Filtered.Count<2)return;
            int pos=g.Filtered.IndexOf(g.Index);
            g.Index=g.Filtered[(pos+step+g.Filtered.Count)%g.Filtered.Count];g.Alt=false;
            PaintGallery(true);
        }
        void CloseGallery(bool apply){
            var g=gallery;
            if(g==null)return;
            gallery=null;
            Visible("GalleryPanel",false);
            UI<Border>("ModPanel").IsEnabled=true;
            UI<Image>("ArtFull").Source=null;
            UI<WrapPanel>("GalleryTiles").Children.Clear();
            if(apply&&g.Filtered.Count>0){
                var c=g.Input as ComboBox;
                if(c!=null)c.SelectedIndex=g.Index;
                else{
                    var chk=(CheckBox)g.Input;
                    if(chk.IsChecked!=true){chk.IsChecked=true;chk.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));}
                }
            }
            g.Owner.Focus();
        }
    }
}
