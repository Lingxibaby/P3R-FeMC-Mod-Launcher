using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace Femc {
    internal sealed partial class Shell {
        ModBook modBook;
        ModPage currentPage;
        string[] categories;
        ModSetting[] matching=new ModSetting[0];
        int offset;
        const int PageSize=50;
        bool filling;
        readonly Dictionary<ModPage,TextBlock> pageCounts=new Dictionary<ModPage,TextBlock>();
        string Query {get{return UI<TextBox>("ModSearch").Text.Trim();}}
        ListBox Side {get{return UI<ListBox>("ModList");}}
        ComboBox Groups {get{return UI<ComboBox>("ModGroup");}}
        static Brush Paint(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
        Style EditorStyle(string name){return (Style)UI<Border>("ModPanel").FindResource(name);}
        bool AllowDiscard(){
            if(modBook==null||modBook.Changes==0)return true;
            return MessageBox.Show(Win,I18n.F("有 {0} 项设置尚未保存。要放弃更改吗？",modBook.Changes),I18n.T("MOD 选项"),
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        }
        void SetupModOptions(){
            SetupGallery();
            Bind("ModOptions",ShowMods);
            Bind("ModBack",LeaveMods);Bind("ModMin",()=>Win.WindowState=WindowState.Minimized);
            Bind("ModExit",()=>Win.Close());
            Bind("ClearSearch",()=>UI<TextBox>("ModSearch").Clear());
            UI<Grid>("ModHeader").MouseLeftButtonDown+=(s,e)=>{
                if(e.ButtonState==MouseButtonState.Pressed&&!(e.OriginalSource is TextBox))Win.DragMove();
            };
            UI<TextBox>("ModSearch").TextChanged+=(s,e)=>{if(modBook!=null&&!filling)FilterMods(null,null);};
            Side.SelectionChanged+=(s,e)=>{if(!filling&&modBook!=null)ShowFields(null);};
            Groups.SelectionChanged+=(s,e)=>{if(!filling&&modBook!=null)SelectGroup();};
            Bind("PagePrev",()=>{offset=Math.Max(0,offset-PageSize);DrawFields();});
            Bind("PageNext",()=>{if(offset+PageSize<matching.Length)offset+=PageSize;DrawFields();});
            Bind("ResetGroup",()=>{
                foreach(var setting in matching)setting.Text=setting.Default;
                DrawFields();
            });
            Bind("UndoAll",()=>{
                foreach(var p in modBook.Pages)foreach(var setting in p.Fields)setting.Text=setting.Before;
                DrawFields();
            });
            Bind("SaveOptions",SaveMods);
            Win.KeyDown+=(s,e)=>{
                if(modBook==null||gallery!=null)return;
                if(e.Key==Key.Escape){
                    if(Query!="")UI<TextBox>("ModSearch").Clear();else LeaveMods();
                    e.Handled=true;
                }
                if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.F){UI<TextBox>("ModSearch").Focus();e.Handled=true;}
                if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.S&&Btn("SaveOptions").IsEnabled){SaveMods();e.Handled=true;}
            };
        }
        void ShowMods(){
            if(cancel!=null)return;
            var fresh=new ModBook(app);
            UI<TextBox>("ModSearch").Clear();
            modBook=fresh;
            UI<Grid>("ContentPanel").IsEnabled=false;
            Visible("ModPanel",true);
            Btn("Play").IsDefault=false;
            FilterMods(Catalog.Mod,null);
            Btn("ModBack").Focus();
        }
        void LeaveMods(){
            if(!AllowDiscard())return;
            modBook=null;currentPage=null;
            Visible("ModPanel",false);
            UI<Grid>("ContentPanel").IsEnabled=true;Btn("Play").IsDefault=true;Btn("ModOptions").Focus();
            UI<StackPanel>("Editors").Children.Clear();Side.Items.Clear();pageCounts.Clear();
        }
        void NotifyOptions(string message,bool error){
            var hint=Txt("ModHint");hint.Text=message;hint.ToolTip=message;
            hint.Foreground=Paint(error?"#B81650":"#72677E");
        }
        void SaveMods(){
            try{
                if(modBook==null||modBook.Changes==0)return;
                var invalid=modBook.Pages.SelectMany(p=>p.Fields).FirstOrDefault(x=>x.Changed&&x.Validate()!=null);
                if(invalid!=null){NotifyOptions(invalid.Def.label+" · "+invalid.Validate(),true);return;}
                string id=currentPage==null?null:currentPage.Def.id;
                string group=Groups.SelectedIndex<0?null:categories[Groups.SelectedIndex];
                int n=modBook.Changes;
                int pos=offset;
                double scroll=UI<ScrollViewer>("FieldScroll").VerticalOffset;
                modBook.Save();
                modBook=new ModBook(app);
                FilterMods(id,group);
                if(pos>0&&pos<matching.Length){offset=pos;DrawFields();}
                UI<ScrollViewer>("FieldScroll").ScrollToVerticalOffset(scroll);
                NotifyOptions(I18n.F("已保存 {0} 项设置，下次启动 FeMC 生效。",n),false);
                Txt("ModHint").Foreground=Paint("#107657");
            }catch(Exception ex){
                app.Log(ex.ToString());NotifyOptions(I18n.F("保存未完成 · {0}",ex.Message),true);
                MessageBox.Show(Win,ex.Message,I18n.T("保存 MOD 选项"),MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        }
        static bool Match(string text,string q){return (text??"").IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0;}
        static ModSetting[] Hits(ModPage p,string q){
            if(q==""||Match(p.Def.label,q)||Match(p.Def.id,q))return p.Fields;
            if(p.Def.id==Catalog.Mod&&Match(I18n.T("人物外观"),q))return p.Fields.Where(f=>previewKeys.Contains(f.Def.key)).ToArray();
            return p.Fields.Where(x=>Match(x.SearchText,q)).ToArray();
        }
        void FilterMods(string selected,string group){
            string q=Query;
            Visible("ClearSearch",q!="");Visible("SearchHint",q=="");
            if(selected==null&&currentPage!=null)selected=currentPage.Def.id;
            filling=true;
            Side.Items.Clear();pageCounts.Clear();int index=0;
            foreach(var p in modBook.Pages){
                var count=Hits(p,q).Length;
                if(count==0&&q!=""&&!Match(p.Def.label,q)&&!Match(p.Def.id,q))continue;
                var row=new DockPanel();
                var chip=new TextBlock{Text=count>0?count.ToString():p.Problem==null?"—":"!",FontSize=12,
                    VerticalAlignment=VerticalAlignment.Center,Foreground=Paint("#8A5A6C"),Margin=new Thickness(4,1,0,0)};
                DockPanel.SetDock(chip,Dock.Right);row.Children.Add(chip);pageCounts[p]=chip;
                row.Children.Add(new TextBlock{Text=p.Def.label,TextTrimming=TextTrimming.CharacterEllipsis,FontSize=13.5,VerticalAlignment=VerticalAlignment.Center});
                var tab=new ListBoxItem{Tag=p,Content=row,ToolTip=p.Def.id+"   ·   "+(p.Version??I18n.T("未知"))+"\n"+p.Def.description};
                AutomationProperties.SetName(tab,p.Def.label);
                if(p.Def.id==selected)index=Side.Items.Count;
                Side.Items.Add(tab);
            }
            Txt("ModCount").Text=q==""?I18n.F("{0} 个 MOD   ·   {1} 个选项",modBook.Pages.Length,modBook.Pages.Sum(x=>x.Fields.Length)):I18n.F("匹配 {0} 个 MOD",Side.Items.Count);
            if(Side.Items.Count>0){Side.SelectedIndex=index;Side.ScrollIntoView(Side.SelectedItem);}
            filling=false;
            ShowFields(group);
        }
        void ShowFields(string preferred){
            filling=true;
            var item=Side.SelectedItem as ListBoxItem;
            currentPage=item==null?null:(ModPage)item.Tag;
            var p=currentPage;
            Txt("CurrentMod").Text=p==null?I18n.T("没有匹配的选项"):p.Def.label;
            Txt("CurrentDesc").Text=p==null?I18n.T("换一个关键词再试。"):(p.Version??I18n.T("版本未知"))+"    ·    "+p.Def.description;
            if(p!=null&&p.Def.id==Catalog.Mod&&p.Problem==null)Txt("CurrentDesc").Text=p.Version+"    ·    "+I18n.T("从右侧分类切换插画、配音、音乐和配色。");
            Txt("CurrentDesc").ToolTip=p==null?null:p.Def.description+"\n"+(p.PathName??p.Def.id);
            Groups.Items.Clear();
            var fields=p==null?new ModSetting[0]:Hits(p,Query);
            var list=fields.GroupBy(x=>x.Def.group).ToArray();
            bool all=list.Length>1&&Query!="";
            categories=(all?new[]{I18n.T("全部结果")}:new string[0]).Concat(list.Select(x=>x.Key)).ToArray();
            if(all)Groups.Items.Add(I18n.T("全部结果")+"   ·   "+fields.Length);
            foreach(var cat in list)Groups.Items.Add((cat.Any(HasArt)?I18n.T("人物外观"):cat.Key)+"   ·   "+cat.Count());
            if(Groups.Items.Count>0)Groups.SelectedIndex=Math.Max(0,Array.IndexOf(categories,preferred));
            Visible("ModGroup",Groups.Items.Count>0);
            filling=false;SelectGroup();
        }
        void SelectGroup(){
            string cat=Groups.SelectedIndex<0?"":categories[Groups.SelectedIndex];
            matching=currentPage==null?new ModSetting[0]:Hits(currentPage,Query).Where(f=>cat==I18n.T("全部结果")||f.Def.group==cat).ToArray();
            if(currentPage!=null&&currentPage.Def.id==Catalog.Mod&&currentPage.Problem==null)
                Txt("CurrentDesc").Text=currentPage.Version+"    ·    "+(matching.Any(HasArt)?I18n.T("点击缩略图放大，比较并选用不同款式。"):I18n.T("从右侧分类切换插画、配音、音乐和配色。"));
            offset=0;
            DrawFields();
        }
        void DrawFields(){
            var panel=UI<StackPanel>("Editors");panel.Children.Clear();
            bool empty=matching.Length==0;
            Visible("FieldScroll",!empty);Visible("NoOptions",empty);
            Txt("EmptyReason").Text=currentPage==null?I18n.T("可搜索组件名、功能、配色或配置字段。"):
                currentPage.Problem??I18n.F("该组件没有独立设置。\n{0}",currentPage.Def.id);
            Visible("Pages",matching.Length>PageSize);
            Btn("PagePrev").IsEnabled=offset>0;Btn("PageNext").IsEnabled=offset+PageSize<matching.Length;
            Txt("PageNumber").Text=(1+offset/PageSize)+" / "+((matching.Length+PageSize-1)/PageSize);
            foreach(var f in matching.Skip(offset).Take(PageSize))panel.Children.Add(Editor(f));
            UI<ScrollViewer>("FieldScroll").ScrollToTop();
            Changed();
        }
        void Changed(){
            int n=modBook.Changes;
            foreach(var pair in pageCounts)pair.Value.Foreground=Paint(pair.Key.Changes>0?"#B81650":"#8A5A6C");
            Btn("UndoAll").IsEnabled=n>0;
            Btn("ResetGroup").Content=Query==""?I18n.T("恢复本组默认"):I18n.T("重置匹配项");
            Btn("ResetGroup").ToolTip=I18n.F("恢复当前分类内 {0} 项的默认值，包含其他分页。点击保存后生效。",matching.Length);
            Btn("ResetGroup").IsEnabled=matching.Any(x=>x.Text!=x.Default);
            var bad=modBook.Pages.SelectMany(p=>p.Fields).FirstOrDefault(x=>x.Changed&&x.Validate()!=null);
            Btn("SaveOptions").IsEnabled=n>0&&bad==null;
            Btn("SaveOptions").Content=n==0?I18n.T("保存设置"):I18n.F("保存 {0} 项",n);
            string tip=matching.Any(f=>f.Def.type=="color")?I18n.T("色值为 #RRGGBBAA，末两位表示不透明度。"):
                currentPage!=null&&currentPage.Def.id=="Unreal.UE4SS.Reloaded"?I18n.T("高级设置可能影响启动，建议保留默认值。"):I18n.T("保存后，下次启动 FeMC 生效。");
            NotifyOptions(bad==null?tip:bad.Def.label+" · "+bad.Validate(),bad!=null);
        }
        Border Editor(ModSetting f){
            var d=f.Def;
            string tooltip=I18n.F("{0}    /    默认值  {1}",d.key,f.DefaultLabel)+
                (String.IsNullOrWhiteSpace(d.original)?"":"\n"+d.original)+(String.IsNullOrWhiteSpace(d.help)?"":"\n"+d.help);
            var border=new Border{BorderBrush=Paint("#FADDE6"),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(1,10,1,10),MinHeight=52,Tag=f};
            var g=new Grid();border.Child=g;
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(d.type=="bool"?53:205)});
            g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(35)});
            var title=new TextBlock{Text=d.label,TextWrapping=TextWrapping.Wrap,FontSize=14,FontWeight=FontWeights.SemiBold};
            var desc=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0),
                ToolTip=new TextBlock{Text=tooltip,MaxWidth=420,TextWrapping=TextWrapping.Wrap}};
            desc.Children.Add(title);
            if(!String.IsNullOrWhiteSpace(d.description))desc.Children.Add(new TextBlock{Text=d.description,TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(0,4,0,0),FontSize=12,Foreground=Paint("#8A5A6C"),LineHeight=18});
            var art=HasArt(f)?ArtChoices(f):null;
            Button showArt=null;
            if(art!=null){
                var holder=new DockPanel();
                showArt=new Button{Padding=new Thickness(1),BorderThickness=new Thickness(1),VerticalAlignment=VerticalAlignment.Center,
                    Width=85,Height=66,Margin=new Thickness(0,0,12,0),Tag=d.key};
                border.Padding=new Thickness(1,7,1,7);
                DockPanel.SetDock(showArt,Dock.Left);
                holder.Children.Add(showArt);holder.Children.Add(desc);
                g.Children.Add(holder);
            }else g.Children.Add(desc);
            var reset=new Button{Content="\uE7A7",Style=(Style)Win.FindResource("Small"),Width=31,Height=30,FontSize=13,HorizontalAlignment=HorizontalAlignment.Right,
                VerticalAlignment=VerticalAlignment.Center,ToolTip=I18n.F("恢复默认值 · {0}",f.DefaultLabel),Foreground=Paint("#8A5A6C")};
            reset.Click+=(s,e)=>{
                f.Text=f.Default;
                var panel=UI<StackPanel>("Editors");
                int i=panel.Children.IndexOf(border);if(i>=0){panel.Children.RemoveAt(i);panel.Children.Insert(i,Editor(f));}
                Changed();
            };
            AutomationProperties.SetName(reset,I18n.F("重置{0}",d.label));
            Grid.SetColumn(reset,2);g.Children.Add(reset);
            Action changed=()=>{
                if(showArt!=null)RowPreview(showArt,f,art);
                reset.IsEnabled=f.Text!=f.Default;
                title.Foreground=Paint(f.Changed?"#C81F5B":"#3A1224");
            };
            Action refresh=()=>{changed();Changed();};
            FrameworkElement input;
            if(d.type=="bool"){
                var chk=new CheckBox{Style=EditorStyle("OptionSwitch"),IsChecked=f.Text=="true",HorizontalAlignment=HorizontalAlignment.Right};
                chk.Click+=(s,e)=>{f.Text=chk.IsChecked==true?"true":"false";refresh();};
                input=chk;
            }else if(d.type=="enum"){
                var c=new ComboBox{Style=EditorStyle("OptionChoice")};
                if(art!=null&&art.Any(a=>a.Value==f.Text)){
                    c.ItemTemplate=(DataTemplate)UI<Border>("ModPanel").FindResource("ArtItem");
                    foreach(var choice in art)c.Items.Add(choice);
                }else foreach(var v in d.choices)c.Items.Add(v.ToString());
                int i=Array.FindIndex(d.choices,v=>v.key==f.Text);
                if(i<0){c.Items.Add(I18n.F("未识别 · {0}",f.Text));i=c.Items.Count-1;}
                c.SelectedIndex=i;c.ToolTip=c.SelectedItem;
                c.SelectionChanged+=(s,e)=>{
                    if(c.SelectedIndex<0)return;
                    f.Text=c.SelectedIndex<d.choices.Length?d.choices[c.SelectedIndex].key:f.Before;
                    c.ToolTip=c.SelectedItem;refresh();
                };
                c.PreviewMouseWheel+=(s,e)=>{
                    if(c.IsDropDownOpen)return;
                    e.Handled=true;var sv=UI<ScrollViewer>("FieldScroll");sv.ScrollToVerticalOffset(sv.VerticalOffset-e.Delta*0.56);
                };
                input=c;
            }else{
                var wrap=new DockPanel();
                var text=new TextBox{Text=f.Text,Background=Brushes.Transparent,BorderThickness=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center,
                    Padding=new Thickness(7,0,5,0),FontSize=13.5,MaxLength=d.type=="color"?9:4096};
                AutomationProperties.SetName(text,d.label);
                var frame=new Border{BorderBrush=Paint("#F4CBD8"),Background=Paint("#FFF4F7"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Height=34,Child=text};
                Button swatch=null;
                if(d.type=="color"){
                    text.FontFamily=new FontFamily("Consolas");text.FontSize=14;
                    swatch=new Button{Padding=new Thickness(0),Width=52,Height=33,Margin=new Thickness(0,0,9,0),BorderBrush=Paint("#F4CBD8"),ToolTip=I18n.T("选择颜色，保留不透明度")};
                    var sample=new Border{CornerRadius=new CornerRadius(5),Width=48,Height=29};
                    swatch.Content=sample;
                    Action showColor=()=>{
                        sample.Background=ModSetting.Hex(f.Text)?Paint("#"+f.Text.Substring(1,6)):Brushes.Transparent;
                        sample.Opacity=ModSetting.Hex(f.Text)?Convert.ToInt32(f.Text.Substring(7,2),16)/255.0:1;
                    };
                    showColor();
                    swatch.Click+=(s,e)=>{
                        var hex=ModSetting.Hex(f.Text)?f.Text:f.Default;
                        using(var dlg=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(hex.Substring(0,7))}){
                            if(dlg.ShowDialog(new PickerOwner(Win))!=Forms.DialogResult.OK)return;
                            var color=dlg.Color;text.Text=String.Format("#{0:X2}{1:X2}{2:X2}",color.R,color.G,color.B)+hex.Substring(7);
                        }
                    };
                    text.TextChanged+=(s,e)=>{f.Text=text.Text;showColor();};
                    DockPanel.SetDock(swatch,Dock.Left);wrap.Children.Add(swatch);
                }
                wrap.Children.Add(frame);
                text.TextChanged+=(s,e)=>{
                    f.Text=text.Text;frame.BorderBrush=Paint(f.Validate()==null?"#F4CBD8":"#B81650");refresh();
                };
                input=wrap;
            }
            if(showArt!=null)showArt.Click+=(s,e)=>OpenGallery(f,art,showArt,input);
            input.Tag=d.key;input.VerticalAlignment=VerticalAlignment.Center;AutomationProperties.SetName(input,d.label);
            Grid.SetColumn(input,1);g.Children.Add(input);changed();
            return border;
        }
        sealed class PickerOwner:Forms.IWin32Window {
            public IntPtr Handle{get;private set;}
            public PickerOwner(Window w){Handle=new System.Windows.Interop.WindowInteropHelper(w).Handle;}
        }
    }
}
