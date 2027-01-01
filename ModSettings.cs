using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Femc {
    public sealed class ModDef {
        public string id,version,file,label,description;
        public OptionDef[] fields;
    }
    public sealed class OptionDef {
        public string key,label,description,group,type,original,help;
        public object value;
        public ChoiceDef[] choices;
        public double? min,max;
    }
    public sealed class ChoiceDef {
        public string key,label;
        public int? number;
        public override string ToString(){return label??key;}
    }
    internal sealed class ModSetting {
        internal readonly OptionDef Def;
        internal readonly string Default,Before,SearchText;
        internal string Text;
        internal bool Changed {get{return Text!=Before;}}
        static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        static readonly string[] Channels={"R","G","B","A"};
        internal ModSetting(OptionDef def,Dictionary<string,object> json){
            Def=def;
            Default=Display(def.value);
            object v;
            Before=json.TryGetValue(def.key,out v)?Display(v):Default;
            Text=Before;
            SearchText=String.Join(" ",new[]{def.key,def.label,def.group,def.description,def.original,
                String.Join(" ",(def.choices??new ChoiceDef[0]).Select(x=>x.key+" "+x.label))});
        }
        string Display(object value){
            if(value==null)return "";
            if(Def.type=="color"){
                var data=value as Dictionary<string,object>;
                if(data==null)return "";
                try{
                    return "#"+String.Concat(Channels.Select(k=>Convert.ToByte(data[k],Inv).ToString("X2")));
                }catch{return "";}
            }
            if(Def.type=="enum"&&Def.choices!=null){
                var match=Def.choices.FirstOrDefault(v=>String.Equals(v.key,Convert.ToString(value,Inv),StringComparison.OrdinalIgnoreCase));
                if(match==null)match=Def.choices.FirstOrDefault(v=>v.number.HasValue&&v.number.Value.ToString(Inv)==Convert.ToString(value,Inv));
                if(match!=null)return match.key;
            }
            return value is bool?((bool)value?"true":"false"):Convert.ToString(value,Inv);
        }
        public string DefaultLabel {
            get {
                if(Def.type=="bool")return Default=="true"?I18n.T("开启"):(I18n.Index==0?"关闭":I18n.T("已关闭"));
                var choice=(Def.choices??new ChoiceDef[0]).FirstOrDefault(v=>v.key==Default);
                return choice==null?(Default==""?I18n.T("空"):Default):choice.ToString();
            }
        }
        internal static bool Hex(string value){return Regex.IsMatch(value??"",@"^#[0-9a-fA-F]{8}$");}
        internal string Validate(){
            string s=Text??"";
            double numeric;
            switch(Def.type){
                case "bool":return s=="true"||s=="false"?null:I18n.T("请选择开关状态");
                case "enum":return Def.choices!=null&&Def.choices.Any(x=>x.key==s)?null:I18n.T("请从列表选择");
                case "color":return Hex(s)?null:I18n.T("请输入 #RRGGBBAA 色值");
                case "int":int i;if(!Int32.TryParse(s,NumberStyles.Integer,Inv,out i))return I18n.T("请输入整数");numeric=i;break;
                case "uint":uint u;if(!UInt32.TryParse(s,NumberStyles.Integer,Inv,out u))return I18n.T("请输入非负整数");numeric=u;break;
                case "float":float f;if(!Single.TryParse(s,NumberStyles.Float,Inv,out f)||Single.IsInfinity(f)||Single.IsNaN(f))return I18n.T("请输入有效数字");numeric=f;break;
                case "string":return s.Length>4096?I18n.T("内容过长"):null;
                default:return I18n.T("此选项类型暂不支持");
            }
            if(Def.min.HasValue&&numeric<Def.min)return I18n.F("最小值为 {0}",Def.min.Value.ToString(Inv));
            if(Def.max.HasValue&&numeric>Def.max)return I18n.F("最大值为 {0}",Def.max.Value.ToString(Inv));
            return null;
        }
        internal object Value(object previous){
            string error=Validate();
            if(error!=null)throw new InvalidDataException(Def.label+" · "+error);
            switch(Def.type){
                case "bool":return Text=="true";
                case "color":
                    var prior=previous as Dictionary<string,object>;
                    var rgba=prior==null?new Dictionary<string,object>():new Dictionary<string,object>(prior);
                    for(int k=0;k<4;k++)rgba[Channels[k]]=Convert.ToInt32(Text.Substring(k*2+1,2),16);
                    return rgba;
                case "float":return Single.Parse(Text,NumberStyles.Float,Inv);
                case "int":return Int32.Parse(Text,Inv);
                case "uint":return UInt32.Parse(Text,Inv);
                default:return Text;
            }
        }
    }

    internal sealed class ModPage {
        internal ModDef Def;
        internal string PathName,Problem,Version;
        internal ModSetting[] Fields=new ModSetting[0];
        internal Dictionary<string,object> Values;
        internal byte[] Original;
        internal int Changes {get{return Fields.Count(x=>x.Changed);}}
        internal static byte[] Read(string path){
            if(!File.Exists(path))return null;
            var info=new FileInfo(path);
            if(info.Length>4000000)throw new InvalidDataException(I18n.T("配置文件过大，已保留原文件。"));
            return File.ReadAllBytes(path);
        }
        internal bool Unchanged(){
            var current=Read(PathName);
            return current==null?Original==null:Original!=null&&current.SequenceEqual(Original);
        }
        internal void Load(string folder){
            if(Def.fields.Length==0)return;
            try{
                PathName=Installer.Inside(folder,Def.file);
                Original=Read(PathName);
                if(Original==null)Values=new Dictionary<string,object>();
                else{
                    var content=new UTF8Encoding(false,true).GetString(Original).TrimStart('\uFEFF');
                    if(!content.TrimStart().StartsWith("{"))throw new InvalidDataException();
                    Values=Catalog.Json<Dictionary<string,object>>(content);
                }
                Fields=Def.fields.Select(x=>new ModSetting(x,Values)).ToArray();
            }catch(Exception){Problem=I18n.F("无法读取 {0}。请检查文件格式或访问权限，原文件已保留。",Def.file);}
        }
        internal byte[] Edited(){
            var clone=new Dictionary<string,object>(Values);
            foreach(var f in Fields.Where(s=>s.Changed)){
                object v;clone.TryGetValue(f.Def.key,out v);
                clone[f.Def.key]=f.Value(v);
            }
            var json=Catalog.Encode(clone);
            if(Installer.Utf8.GetByteCount(json)>4000000)throw new InvalidDataException(I18n.T("配置文件过大。"));
            return Installer.Utf8.GetBytes(json);
        }
    }

    internal sealed class ModBook {
        internal readonly ModPage[] Pages;
        readonly Installer app;
        internal int Changes {get{return Pages.Sum(x=>x.Changes);}}
        internal ModBook(Installer app){
            this.app=app;
            var installed=Component.All(app);
            var result=new List<ModPage>();
            foreach(var group in I18n.Definitions().GroupBy(d=>d.id)){
                var c=installed.Single(z=>z.Id==group.Key);
                var def=group.SingleOrDefault(d=>d.version==c.Local);
                var p=new ModPage{Def=def??group.First(),Version=c.Local};
                if(def==null)p.Problem=c.Local==null?I18n.T("本机版本无法识别，请在设置中修复组件。"):I18n.T("当前版本尚无匹配的选项表。为保留已有设置，暂不写入。");
                else p.Load(Installer.Inside(Path.Combine(app.Data,@"User\Mods"),group.Key));
                result.Add(p);
            }
            Pages=result.ToArray();
        }
        internal static bool HasSchema(string id,string version){
            return I18n.Definitions().Any(d=>String.Equals(d.id,id,StringComparison.OrdinalIgnoreCase)&&d.version==version);
        }
        internal static bool HasFields(string id){
            return I18n.Definitions().Any(d=>String.Equals(d.id,id,StringComparison.OrdinalIgnoreCase)&&d.fields!=null&&d.fields.Length>0);
        }
        // Older builds can reject enum names introduced by a newer FeMC build.
        internal static void CheckSwitch(Installer app,string version){
            if(app.VersionNow==version)return;
            var def=I18n.Definitions().SingleOrDefault(d=>d.id==Catalog.Mod&&d.version==version);
            if(def==null)return;
            var page=new ModPage{Def=def};
            page.Load(Path.Combine(app.Data,@"User\Mods",Catalog.Mod));
            if(page.Problem!=null)throw new InvalidDataException(I18n.F("切换前需要修复 FeMC 配置。{0}",page.Problem));
            var conflicts=page.Fields.Where(f=>f.Def.type=="enum"&&page.Values.ContainsKey(f.Def.key)&&f.Validate()!=null)
                .Select(f=>f.Def.label).ToArray();
            if(conflicts.Length>0)throw new InvalidDataException(I18n.F("FeMC {0} 不支持当前的部分选项。请先到「MOD 选项」恢复以下选项的默认值并保存，再切换版本。\n{1}",version,String.Join(I18n.T("、"),conflicts)));
        }
        static void SetFile(string path,byte[] data){
            if(data==null){File.Delete(path);return;}
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllBytes(tmp,data);
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        // Preserve original bytes and unknown JSON values. Never touch managed mod packages.
        internal void Save(){
            Installer.RequireIdle();
            var batch=Pages.Where(p=>p.Changes>0).Select(p=>new{page=p,bytes=p.Edited()}).ToList();
            if(batch.Count==0)return;
            var versions=Component.All(app);
            foreach(var item in batch){
                var p=item.page;
                if(p.Problem!=null||versions.Single(c=>c.Id==p.Def.id).Local!=p.Version||!p.Unchanged())
                    throw new IOException(I18n.F("{0} 的版本或配置已经变化，请重新打开选项。",p.Def.label));
            }
            string backup=Path.Combine(app.Root,"OptionsBackup",DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
            foreach(var item in batch){
                var p=item.page;
                if(p.Original!=null)SetFile(Path.Combine(backup,p.Def.id,p.Def.file),p.Original);
            }
            var committed=new Stack<ModPage>();
            try{
                Installer.RequireIdle();
                foreach(var item in batch){
                    var p=item.page;
                    if(!p.Unchanged())throw new IOException(I18n.F("{0} 的配置已变化，请重新打开选项。",p.Def.label));
                    SetFile(p.PathName,item.bytes);committed.Push(p);
                }
            }catch{
                bool restored=true;
                foreach(var p in committed){
                    try{SetFile(p.PathName,p.Original);}catch{restored=false;}
                }
                if(!restored)throw new IOException(I18n.T("未能恢复全部配置，请查看数据目录中的 OptionsBackup。"));
                throw;
            }
        }
    }
}
