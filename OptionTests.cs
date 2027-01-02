using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
namespace Femc {
    internal static class OptionTests {
        static void Assert(bool ok,string msg){if(!ok)throw new Exception(msg);Console.WriteLine("PASS "+msg);}
        static void Change(ModSetting s){
            switch(s.Def.type){
                case "color":s.Text=s.Text=="#33774480"?"#102233FF":"#33774480";break;
                case "enum":s.Text=s.Def.choices.First(x=>x.key!=s.Text).key;break;
                case "bool":s.Text=s.Text=="true"?"false":"true";break;
                case "float":s.Text="1.25";break;
                case "string":s.Text="test";break;
                default:s.Text=s.Text=="10"?"12":"10";break;
            }
        }
        internal static int Run(Installer app){
            if(!File.Exists(Path.Combine(app.Root,"fixtures-only"))||Directory.Exists(app.Data)||Directory.Exists(app.Previous))
                throw new Exception("Requires fresh, isolated fixtures-only directory");
            var book=new ModBook(app);
            Assert(book.Pages.Length==23&&book.Pages.Count(p=>p.Fields.Length==0)==3,"23 MODs, three optionless libraries");
            Assert(book.Pages[0].Version=="2.8.1"&&book.Pages.Sum(p=>p.Fields.Length)==865&&book.Pages.All(p=>p.Problem==null),"fresh 2.8.1 schema");
            Assert(!Directory.Exists(app.Data),"reading makes no configuration files");
            Action<string,string> setVersion=(id,version)=>Installer.Write(Path.Combine(app.Mods,id,"ModConfig.json"),
                Catalog.Encode(new{ModId=id,ModVersion=version}));
            setVersion(Catalog.Mod,"2.7.0");
            setVersion("reloaded.sharedlib.hooks","1.16.3");
            setVersion("p3rpc.eventframework","1.3.0");
            book=new ModBook(app);
            Assert(book.Pages[0].Version=="2.7.0"&&book.Pages.Sum(p=>p.Fields.Length)==864&&book.Pages.All(p=>p.Problem==null),"legacy 2.7.0 schema and dependency options");
            foreach(var setting in book.Pages.SelectMany(p=>p.Fields))
                if(setting.Validate()!=null)throw new Exception(setting.Def.key+" "+setting.Validate());
            var main=book.Pages[0];
            Assert(main.Fields.Single(x=>x.Def.key=="AOATrue").Def.choices.All(x=>x.key!="Lenard"),"2.7.0 choices");
            setVersion(Catalog.Mod,"2.8.1");
            setVersion("reloaded.sharedlib.hooks","1.16.4");
            setVersion("p3rpc.eventframework","1.3.1");
            book=new ModBook(app);
            Assert(book.Pages[0].Version=="2.8.1"&&book.Pages.Sum(p=>p.Fields.Length)==865,"upgraded 2.8.1 schema");
            Assert(book.Pages.All(p=>p.Problem==null),"all exact versions selected");
            Assert(book.Pages.Single(p=>p.Def.id=="UE.Toolkit.Reloaded").PathName.EndsWith(@"\Profile\User\Mods\UE.Toolkit.Reloaded\Config_p3r.exe.json"),"application-specific toolkit file");
            var dest=book.Pages[0].PathName;
            foreach(var p in book.Pages)
                foreach(var f in p.Fields){
                    if(f.Validate()!=null)throw new Exception(f.Def.key+" default "+f.Text);
                    Change(f);
                }
            Assert(book.Changes==865,"all editable rows changed");
            var pct=book.Pages.SelectMany(p=>p.Fields).Single(f=>f.Def.key=="MaxMemoryUsageDuringAssetLoading");
            pct.Text="120";
            try{book.Save();throw new Exception("accepted invalid percent");}catch(InvalidDataException){}
            Assert(!File.Exists(dest),"check all before writing");pct.Text="10";
            book.Save();
            var after=new ModBook(app);
            foreach(var p in book.Pages){
                var copy=after.Pages.Single(x=>x.Def.id==p.Def.id);
                Assert(copy.Problem==null&&p.Fields.Select(x=>x.Text).SequenceEqual(copy.Fields.Select(x=>x.Text)),p.Def.id+" round trip");
            }
            Assert(Directory.GetFiles(Path.Combine(app.Data,"User","Mods"),"*.json",SearchOption.AllDirectories).Length==20,"exactly 20 user configs");
            Installer.Write(dest,"{\"AOATrue\":\"Lenard\",\"CustomBustups\":false,\"Data\":{\"future\":34}}");
            bool conflict=false;
            try{ModBook.CheckSwitch(app,"2.7.0");}catch(InvalidDataException ex){conflict=ex.Message.Contains("总攻击终结插画");}
            Assert(conflict,"old version incompatible choice caught");
            var before=File.ReadAllBytes(dest);
            book=new ModBook(app);
            var art=book.Pages[0].Fields.Single(x=>x.Def.key=="AOATrue");art.Text=art.Default;
            book.Save();ModBook.CheckSwitch(app,"2.7.0");
            var changed=Catalog.Json<Dictionary<string,object>>(File.ReadAllText(dest));
            Assert((bool)changed["CustomBustups"]==false&&changed.ContainsKey("Data")&&changed.Count==3,"partial edit preserved unknown keys and unmapped values");
            Assert(File.ReadAllBytes(dest)[0]==123&&Directory.GetFiles(Path.Combine(app.Root,"OptionsBackup"),"Config.json",SearchOption.AllDirectories)
                .Any(p=>File.ReadAllBytes(p).SequenceEqual(before)),"exact backup and UTF-8 without BOM");
            Installer.Write(dest,"{\"AOATrue\":\"ELY\",\"AOAText\":0}");
            book=new ModBook(app);ModBook.CheckSwitch(app,"2.7.0");
            Assert(book.Pages[0].Fields.First().Text=="Ely"&&book.Pages[0].Fields[1].Text=="DontLookBack","existing enum notation");
            Change(book.Pages[0].Fields.First());Installer.Write(dest,"{\"other\":true}");
            try{book.Save();throw new Exception("overwrote a concurrent edit");}catch(IOException){}
            Assert(File.ReadAllText(dest)=="{\"other\":true}","external edits protected");
            var other=book.Pages[1].PathName;
            var otherBytes=File.ReadAllBytes(other);
            File.Delete(other);Directory.CreateDirectory(other);
            book=new ModBook(app);Change(book.Pages[0].Fields[0]);Change(book.Pages[1].Fields[0]);
            try{book.Save();throw new Exception("failed to reject target conflict");}catch(IOException){}catch(UnauthorizedAccessException){}
            Assert(File.ReadAllText(dest)=="{\"other\":true}","rollback after second write fails");
            Directory.Delete(other);File.WriteAllBytes(other,otherBytes);
            Installer.Write(dest,"{broken");
            book=new ModBook(app);
            Assert(book.Pages[0].Problem!=null&&book.Pages[1].Fields.Length>0&&!book.Pages[0].Fields.Any(),"invalid JSON isolated");
            Installer.Write(Path.Combine(app.Current,"ModConfig.json"),"{\"ModId\":\"p3rpc.femc\",\"ModVersion\":\"9.9.9\"}");
            Assert(new ModBook(app).Pages[0].Problem!=null,"unsupported version kept read only");
            return 0;
        }
    }
}
