using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;

namespace Femc {
    internal static class I18n {
        internal static readonly string[] Codes={"zh-CN","en-US","ja-JP"};
        internal static readonly string[] Names={"简体中文","English","日本語"};
        static volatile int index;
        internal static string Code {get{return Codes[index];}}
        internal static int Index {get{return index;}}
        static readonly Lazy<Dictionary<string,string[]>> Strings=new Lazy<Dictionary<string,string[]>>(
            ()=>Load("ui-i18n","panels-i18n","backend-i18n"));
        static readonly Lazy<Dictionary<string,string[]>> Options=new Lazy<Dictionary<string,string[]>>(
            ()=>Load("options-i18n"));
        static Dictionary<string,string[]> Load(params string[] names){
            var all=new Dictionary<string,string[]>(StringComparer.Ordinal);
            foreach(string name in names){
                foreach(var pair in Catalog.Json<Dictionary<string,string[]>>(Catalog.Resource(name))){
                    if(pair.Value.Length!=2||pair.Value.Any(String.IsNullOrWhiteSpace))
                        throw new InvalidDataException("Invalid translation: "+name+" "+pair.Key);
                    if(!all.ContainsKey(pair.Key))all.Add(pair.Key,pair.Value);
                }
            }
            return all;
        }
        internal static void Read(string root){
            string lang=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            index=lang=="zh"?0:lang=="ja"?2:1;
            try{
                string file=Path.Combine(root,"language.txt");
                if(!File.Exists(file))return;
                int saved=Array.IndexOf(Codes,File.ReadAllText(file).Trim());
                if(saved>=0)index=saved;
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static void Save(string root,int selected){
            if(selected<0||selected>=Codes.Length)throw new ArgumentOutOfRangeException("selected");
            Installer.Write(Path.Combine(root,"language.txt"),Codes[selected]);
            index=selected;
        }
        internal static string T(string original){
            int lang=index;
            if(lang==0||String.IsNullOrEmpty(original))return original;
            string[] pair;
            return Strings.Value.TryGetValue(original,out pair)?pair[lang-1]:original;
        }
        internal static string F(string pattern,params object[] args){
            return String.Format(CultureInfo.GetCultureInfo(Code),T(pattern),args);
        }
        // A detection result or network error may arrive in the previous language.
        internal static string Retranslate(string value){
            if(String.IsNullOrEmpty(value))return value;
            if(Strings.Value.ContainsKey(value))return T(value);
            foreach(var pair in Strings.Value)
                if(pair.Value[0]==value||pair.Value[1]==value)return T(pair.Key);
            const string sep="  ·  ";
            return value.Contains(sep)?String.Join(sep,value.Split(new[]{sep},StringSplitOptions.None).Select(Retranslate)):value;
        }
        // Never translate IDs, stored values or enum keys. Use a fresh schema when
        // changing language so the previous UI can still finish any pending work.
        static readonly Lazy<ModDef[]>[] Schemas=Enumerable.Range(0,3).Select(lang=>
            new Lazy<ModDef[]>(()=>LoadSchema(lang))).ToArray();
        internal static ModDef[] Definitions(){return Schemas[index].Value;}
        static ModDef[] LoadSchema(int lang){
            var schema=Catalog.Json<ModDef[]>(Catalog.Resource("mod-settings"));
            if(lang==0)return schema;
            Func<string,string> local=s=>{
                string[] pair;
                return s!=null&&Options.Value.TryGetValue(s,out pair)?pair[lang-1]:s;
            };
            foreach(var mod in schema){
                mod.label=local(mod.label);mod.description=local(mod.description);
                foreach(var field in mod.fields){
                    field.label=local(field.label);field.group=local(field.group);
                    field.description=local(field.description);
                    if(field.choices!=null)foreach(var choice in field.choices)choice.label=local(choice.label);
                }
            }
            return schema;
        }
    }
}
