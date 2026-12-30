using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;

namespace Femc {
    internal sealed partial class Shell {
        readonly List<Action> staticLabels=new List<Action>();
        ComboBox LanguagePicker {get{return UI<ComboBox>("LanguagePicker");}}
        // Snapshot only the authored strings, before filling any live controls.
        // The same window stays open while downloads and the update scan run.
        void RegisterText(DependencyObject element,DependencyProperty property){
            if(BindingOperations.IsDataBound(element,property))return;
            var value=element.ReadLocalValue(property) as string;
            if(String.IsNullOrEmpty(value))return;
            foreach(char c in value)if(c>='\u4e00'&&c<='\u9fff'){
                staticLabels.Add(()=>element.SetValue(property,I18n.T(value)));
                break;
            }
        }
        void RegisterLabels(DependencyObject node){
            var element=node as FrameworkElement;
            if(element==null)return;
            RegisterText(element,FrameworkElement.ToolTipProperty);
            RegisterText(element,AutomationProperties.NameProperty);
            if(element is Window)RegisterText(element,Window.TitleProperty);
            if(element is TextBlock)RegisterText(element,TextBlock.TextProperty);
            if(element is ContentControl)RegisterText(element,ContentControl.ContentProperty);
            foreach(object child in LogicalTreeHelper.GetChildren(element)){
                var next=child as FrameworkElement;
                if(next!=null)RegisterLabels(next);
            }
        }
        void ApplyLanguage(){
            Win.Language=XmlLanguage.GetLanguage(I18n.Code);
            foreach(var apply in staticLabels)apply();
            bool zh=I18n.Index==0;
            bool en=I18n.Index==1;
            var font=new FontFamily(zh?"Microsoft YaHei UI":en?"Segoe UI, Microsoft YaHei UI":"Yu Gothic UI, Meiryo, Microsoft YaHei UI");
            Win.FontFamily=font;
            foreach(string name in new[]{"HeroName","HeroShadow"}){
                var title=Txt(name);
                title.FontFamily=en?new FontFamily("Arial Black"):font;
                title.FontSize=en?81:89;
                Canvas.SetTop(title,(name=="HeroName"?4:9)+(en?5:0));
            }
            Txt("NoResale").FontSize=zh?23:en?18:21;
            Btn("Original").FontSize=zh?16:14;
            Txt("AppName").FontFamily=font;
        }
        void SetupLanguage(){
            RegisterLabels(Win);
            var box=LanguagePicker;
            box.ItemsSource=I18n.Names;
            box.SelectedIndex=I18n.Index;
            ApplyLanguage();
            box.SelectionChanged+=(s,e)=>{
                if(box.SelectedIndex<0||box.SelectedIndex==I18n.Index)return;
                try{
                    I18n.Save(app.Root,box.SelectedIndex);
                }catch(Exception problem){
                    box.SelectedIndex=I18n.Index;
                    app.Log(problem.ToString());
                    Dialog(I18n.T("语言设置未保存"),I18n.T("请检查数据目录的写入权限。"),"",I18n.T("知道了"),null);
                    return;
                }
                ApplyLanguage();
                Refresh();
                CheckBadge();
            };
        }
    }
}
