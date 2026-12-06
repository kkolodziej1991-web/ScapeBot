using System;
using System.IO;
using System.Collections.Generic;
using System.Web.Script.Serialization;
namespace LuaActions {
    internal sealed class AlchemyPreferences {
        public int RuneId=3160,Tables=3,CollectionLimit=1000,SourcePid;public string RuneName="Ultimate healing rune",SourceCharacter;public bool Identify=true,DropEmpty;public BagBinding Source;
        public static AlchemyPreferences Load(string root){string path=Path.Combine(root,"alchemy-settings.json");if(!File.Exists(path))return new AlchemyPreferences();var value=new JavaScriptSerializer().Deserialize<AlchemyPreferences>(File.ReadAllText(path))??new AlchemyPreferences();if(value.RuneId<1||value.RuneId>65535){value.RuneId=3160;value.RuneName="Ultimate healing rune";}if(value.Tables<1||value.Tables>1000)value.Tables=3;if(value.CollectionLimit<1||value.CollectionLimit>1000)value.CollectionLimit=1000;return value;}
        public void Save(string root){Directory.CreateDirectory(root);string path=Path.Combine(root,"alchemy-settings.json"),temporary=path+".tmp";File.WriteAllText(temporary,new JavaScriptSerializer().Serialize(this));if(File.Exists(path))File.Replace(temporary,path,path+".bak");else File.Move(temporary,path);}
        public static BagBinding RestoreSource(AlchemyPreferences saved,int pid,ContainerSnapshot[] bags,string character){if(saved.Source==null||saved.SourcePid!=pid||String.IsNullOrEmpty(saved.SourceCharacter)||saved.SourceCharacter!=character)return null;foreach(var bag in bags)if(saved.Source.Matches(bag))return BagBinding.From(bag);return null;}

#if TESTS
internal static void Test(){string folder=Path.Combine(Path.GetTempPath(),"AlchemyPreferences-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);if(Load(folder).RuneId!=3160)throw new Exception("UH must be the missing-config fallback.");var settings=new AlchemyPreferences {RuneId=3191,RuneName="Great fireball rune",Tables=30,CollectionLimit=45,Identify=false,DropEmpty=true};settings.Save(folder);var restored=Load(folder);if(restored.RuneId!=3191||restored.Tables!=30||restored.CollectionLimit!=45||restored.Identify||!restored.DropEmpty)throw new Exception("Alchemy settings must survive restart independently.");var bag=new ContainerSnapshot {Id=0,ItemId=2854,Name="backpack",Instance="root",ItemInstance="bag"};settings.Source=BagBinding.From(bag);settings.SourcePid=42;settings.SourceCharacter="Relax";if(RestoreSource(settings,42,new[]{bag},"Relax")==null||RestoreSource(settings,43,new[]{bag},"Relax")!=null)throw new Exception("Only the same live client/bag identity can restore a source automatically.");}
#endif

    }
    internal sealed class AlchemyRuneChoice {
        public int Id;public string Name,Alias;public override string ToString(){return (String.IsNullOrEmpty(Alias)?"":Alias+" - ")+Name;}
        public bool Matches(string text){return ToString().IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0||Id.ToString()==text;}
    }
    internal static class AlchemyRuneChoices {
        public static List<AlchemyRuneChoice> BuiltIn(){return new List<AlchemyRuneChoice> {new AlchemyRuneChoice {Id=3160,Name="Ultimate healing rune",Alias="UH"},new AlchemyRuneChoice {Id=3191,Name="Great fireball rune",Alias="GFB"}};}
        public static string Alias(string name){string value=(name??"").ToLowerInvariant();return value.Contains("ultimate healing")?"UH":value.Contains("great fireball")?"GFB":value.Contains("sudden death")?"SD":value.Contains("heavy magic missile")?"HMM":value.Contains("light magic missile")?"LMM":value.Contains("explosion")?"EXP":"";}
        public static AlchemyRuneChoice Resolve(List<AlchemyRuneChoice> choices,string text){text=(text??"").Trim();foreach(var choice in choices)if(String.Equals(choice.Alias,text,StringComparison.OrdinalIgnoreCase)||String.Equals(choice.Name,text,StringComparison.OrdinalIgnoreCase)||String.Equals(choice.ToString(),text,StringComparison.OrdinalIgnoreCase))return choice;int id;if(Int32.TryParse(text,out id)&&id>=1&&id<=65535){var existing=choices.Find(choice=>choice.Id==id);return existing??new AlchemyRuneChoice {Id=id,Name="Rune "+id};}var matches=choices.FindAll(choice=>choice.Matches(text));return matches.Count==1?matches[0]:null;}

#if TESTS
internal static void Test(){var choices=BuiltIn();if(Resolve(choices,"UH").Id!=3160||Resolve(choices,"gfb").Id!=3191||Resolve(choices,"fireball").Id!=3191||Resolve(choices,"999").Id!=999||Resolve(choices,"rune")!=null)throw new Exception("Rune selection must resolve names/aliases/search and custom IDs without guessing ambiguous text.");}
#endif

    }
}
