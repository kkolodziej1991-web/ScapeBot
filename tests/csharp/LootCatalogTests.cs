using System;
using System.Collections.Generic;
using System.IO;
namespace LuaActions
{
    public static class LootCatalogTests
    {
        static void Check(bool ok,string name) {if(!ok)throw new Exception(name);Console.WriteLine("PASS: loot catalog "+name);}
        public static void Run(string root)
        {
            var parsed=LootCatalog.Parse(File.ReadAllText(Path.Combine(root,"development","dragon-library.html")),LootCatalog.MonsterUri("Dragon"));
            Check(parsed.Monster=="Dragon" && parsed.Items.Count==17,"real public Dragon page yields 17 unique names with duplicate gold merged");
            var options=new LootOptions();var dragon=options.MergeCatalog(parsed);
            NamedLootItem crystal=null;foreach(var i in dragon.Items) {Check(i.ClientId==0 && !i.Selected,"website name starts without invented ID or selected loot: "+i.Name);if(i.Slug=="life-crystal")crystal=i;}
            var other=new MonsterLootRule {Monster="Dragon Lord",Items=new List<NamedLootItem> {new NamedLootItem {Name="life crystal",Slug="life-crystal"},new NamedLootItem {Name="fire sword",Slug="fire-sword"}}};options.MergeCatalog(other);
            // Test-only ID; not a real-client mapping.
            options.AssignItem("life-crystal",42);crystal.Selected=true;
            Check(options.MonsterRules[1].Items[0].ClientId==42 && !options.MonsterRules[1].Items[0].Selected,"verified name mapping is shared but loot selections stay per monster");
            Check(options.PriorityIds("Dragon",0,null).Contains(42) && options.PriorityIds("Dragon Lord",0,null).Count==0,"Dragon selections never leak to Dragon Lord");
            Check(options.PriorityIds(null,0,"Dead Dragon").Contains(42) && options.PriorityIds(null,0,"Dead Dragon Lord").Count==0,"corpse window names match whole monster names, not substrings");
            Check(options.PriorityIds(null,0,"Backpack").Count==0,"unknown source does not take every monster's selected items");
            dragon.CorpseIds.Add(123);
            Check(options.KnownIds().Contains(123) && options.CorpseMonster(123)=="Dragon" && options.PriorityIds(null,123,null).Contains(42),"registered corpse types supply both name and selection without guessing");
            options.MonsterRules[1].CorpseIds.Add(123);
            Check(options.CorpseMonster(123)==null,"ambiguous corpse type cannot invent a monster identity");options.MonsterRules[1].CorpseIds.Clear();
            options.MergeCatalog(LootCatalog.Dragon());
            Check(crystal.Selected && crystal.ClientId==42 && dragon.CorpseIds.Contains(123),"refresh preserves selections, mappings and registered corpse types");
            options.ItemIds="99";Check(options.PriorityIds("Unknown",0,null).Count==1,"legacy general item selection remains separate and available");
            var copy=options.Copy();Check(copy.MonsterRules[0].Items.Exists(delegate(NamedLootItem i){return i.Slug=="life-crystal" && i.Selected && i.ClientId==42;}),"JSON round-trip preserves per-monster selection and name mapping");
            var variants=new LootOptions {MonsterRules=new List<MonsterLootRule>{new MonsterLootRule {Monster="Troll",Items=new List<NamedLootItem>{
                new NamedLootItem {Name="gold coin",Slug="gold-coin",ClientId=3031},new NamedLootItem {Name="spear",Slug="spear",ClientId=3277}}}}};
            variants.ConfigureNovelVariant("Twisted Troll","Troll");variants.ConfigureNovelVariant("Dreaded Troll","Troll");
            string variantName,baselineName;HashSet<int> baselineIds;
            var skeletons=new LootOptions {MonsterRules=new List<MonsterLootRule>{
                new MonsterLootRule {Monster="Skeleton",Items=new List<NamedLootItem>{new NamedLootItem {Name="bone",Slug="bone",ClientId=42}}},
                new MonsterLootRule {Monster="Demon Skeleton",Items=new List<NamedLootItem>{new NamedLootItem {Name="throwing star",Slug="throwing-star",ClientId=3287},new NamedLootItem {Name="time ring",Slug="time-ring",ClientId=3053}}}}};
            Check(!skeletons.IsNovelMonster("Demon Skeleton") && !skeletons.TryNovelLoot("Demon Skeleton",3990,"slain skeleton",out variantName,out baselineName,out baselineIds),
                "exact Demon Skeleton species overrides shorter Skeleton and abbreviated corpse-title fallback");
            Check(skeletons.PriorityIds("Demon Skeleton",3990,"slain skeleton").Count==0,
                "unchecked Demon Skeleton items do not become selected through another species");
            Check(skeletons.TryNovelLoot("Infernal Demon Skeleton",3990,"slain skeleton",out variantName,out baselineName,out baselineIds) && baselineName=="Demon Skeleton" && baselineIds.Contains(3287) && baselineIds.Contains(3053),
                "genuine special Demon Skeleton uses its own complete normal loot exclusions");
            var exactProfile=new LootOptions();exactProfile.AddRuntimeNormalMonsterNames("Skeleton, Demon Skeleton");
            Check(!exactProfile.IsNovelMonster("Demon Skeleton") && !exactProfile.TryNovelLoot("Demon Skeleton",3990,"slain skeleton",out variantName,out baselineName,out baselineIds),
                "exact ordinary runtime names also win when the loot catalog is absent");
            skeletons.ConfigureNovelVariant("Demon Skeleton","Skeleton");
            Check(skeletons.IsNovelMonster("Demon Skeleton") && skeletons.TryNovelLoot("Demon Skeleton",3990,"slain skeleton",out variantName,out baselineName,out baselineIds),
                "an explicitly configured variant remains an intentional override");
            Check(variants.TryNovelLoot("Twisted Troll",0,"dead troll",out variantName,out baselineName,out baselineIds) && variantName=="Twisted Troll" && baselineName=="Troll" && baselineIds.Contains(3031) && baselineIds.Contains(3277),"exact variant resolves the complete Troll exclusion set");
            Check(!variants.TryNovelLoot("Troll",0,"dead troll",out variantName,out baselineName,out baselineIds) && !variants.TryNovelLoot("Dragon",0,"dead twisted troll",out variantName,out baselineName,out baselineIds),"ordinary and unrelated monsters never inherit variant loot");
            var goblins=new LootOptions {MonsterRules=new List<MonsterLootRule>{new MonsterLootRule {Monster="Goblin",Items=new List<NamedLootItem>{
                new NamedLootItem {Name="bone club",Slug="bone-club",ClientId=3337},new NamedLootItem {Name="unmapped normal",Slug="unmapped-normal"}}}}};
            Check(goblins.TryNovelLoot("Forsaken Goblin",0,"dead forsaken goblin",out variantName,out baselineName,out baselineIds) && goblins.IsNovelMonster("Forsaken Goblin") && variantName=="Forsaken Goblin" && baselineName=="Goblin" && baselineIds.Contains(3337),"prefixed special Goblin automatically uses the longest known base table despite an unmapped normal entry");
            foreach(string prefix in new[]{"Twisted","Unholy","Chaotic","Savage","Corrupted","Forsaken","Frost","Dreaded"})Check(goblins.IsNovelMonster(prefix+" Goblin"),prefix+" prefix enables automatic variant comparison for a known base monster");
            Check(goblins.TryNovelLoot("Infernal Goblin",0,"dead goblin",out variantName,out baselineName,out baselineIds) && baselineName=="Goblin","unknown special modifiers such as Infernal use the longest saved base table");
            Check(goblins.TryNovelLoot("Ancient Goblin",0,"dead goblin",out variantName,out baselineName,out baselineIds) && baselineName=="Goblin","future named modifiers use the same suffix rule");
            var minotaur=new LootOptions {MonsterRules=new List<MonsterLootRule>{new MonsterLootRule {Monster="Minotaur",Items=new List<NamedLootItem>{new NamedLootItem {Name="chain armor",Slug="chain-armor",ClientId=3358}}}}};
            Check(minotaur.TryNovelLoot("Infernal Minotaur",0,"dead minotaur",out variantName,out baselineName,out baselineIds) && baselineName=="Minotaur" && baselineIds.Contains(3358),"Infernal Minotaur uses the saved Minotaur table");
            Check(minotaur.TryNovelLoot("Infernal Minotaur Archer",0,"dead minotaur",out variantName,out baselineName,out baselineIds) && minotaur.IsNovelMonster("Infernal Minotaur Archer") && baselineName=="Minotaur" && baselineIds.Contains(3358),"Infernal Minotaur Archer uses the saved Minotaur table without a separate variant definition");
            var minotaurMage=new LootOptions {MonsterRules=new List<MonsterLootRule>{new MonsterLootRule {Monster="Minotaur Mage",Items=new List<NamedLootItem>{new NamedLootItem {Name="wand",Slug="wand",ClientId=3073}}}}};
            Check(minotaurMage.IsNovelMonster("Infernal Unstoppable Minotaur Mage") && minotaurMage.TryNovelLoot("Infernal Unstoppable Minotaur Mage",0,"dead minotaur",out variantName,out baselineName,out baselineIds) && baselineName=="Minotaur Mage" && baselineIds.Contains(3073),"multiple generated modifiers resolve Minotaur Mage as the special base");
            Check(minotaur.TryNovelLoot("Plagued Minotaur Archer",0,"dead minotaur",out variantName,out baselineName,out baselineIds) && minotaur.IsNovelMonster("Plagued Minotaur Archer") && baselineName=="Minotaur" && baselineIds.Contains(3358),"unlisted generated prefixes such as Plagued still resolve the configured Minotaur base");
            Check(minotaur.TryNovelLoot("Blighted Prismatic Minotaur Guard",0,"dead minotaur",out variantName,out baselineName,out baselineIds) && minotaur.IsNovelMonster("Blighted Prismatic Minotaur Guard") && baselineName=="Minotaur" && baselineIds.Contains(3358),"multiple generated prefixes resolve the longest known base monster even when a normal subtype follows it");
            var guardTable=new LootOptions {MonsterRules=new List<MonsterLootRule>{new MonsterLootRule {Monster="Minotaur",Items=new List<NamedLootItem>{new NamedLootItem {Name="chain armor",Slug="chain-armor",ClientId=3358}}},new MonsterLootRule {Monster="Minotaur Guard",Items=new List<NamedLootItem>{new NamedLootItem {Name="brass helmet",Slug="brass-helmet",ClientId=3359}}}}};
            Check(guardTable.TryNovelLoot("Blighted Prismatic Minotaur Guard",0,"dead minotaur",out variantName,out baselineName,out baselineIds) && baselineName=="Minotaur Guard" && baselineIds.Contains(3359) && !baselineIds.Contains(3358),"when available, the complete normal subtype wins over its shorter base name");
            var profileNames=new LootOptions();profileNames.AddRuntimeNormalMonsterNames("Minotaur, Minotaur Guard, Minotaur Archer");
            Check(profileNames.TryNovelLoot("Astral Blighted Minotaur Guard",0,"dead minotaur",out variantName,out baselineName,out baselineIds) && baselineName=="Minotaur Guard" && baselineIds.Count==0,"arbitrary modifiers use the longest normal monster name from the hunt profile without a web catalog");
            Check(!profileNames.IsNovelMonster("Minotaur Guard") && !profileNames.IsNovelMonster("Minotaur Archer"),"exact ordinary profile monsters never become special variants");
            var profileCopy=profileNames.Copy();Check(profileCopy.IsNovelMonster("Celestial Minotaur Archer"),"runtime profile monster names survive the Runner settings copy");
            var corpseTitleFallback=new LootOptions();
            Check(corpseTitleFallback.TryNovelLoot("Infernal Pirate Marauder",0,"dead pirate marauder",out variantName,out baselineName,out baselineIds) && variantName=="Infernal Pirate Marauder" && baselineName=="pirate marauder" && baselineIds.Count==0,
                "confirmed corpse title identifies an arbitrary special monster missing from attack-all profile names");
            Check(!corpseTitleFallback.TryNovelLoot("Pirate Marauder",0,"dead pirate marauder",out variantName,out baselineName,out baselineIds) &&
                !corpseTitleFallback.TryNovelLoot("Minotaur Guard",0,"dead minotaur",out variantName,out baselineName,out baselineIds) &&
                !corpseTitleFallback.TryNovelLoot("Infernal Pirate Marauder",0,"dead rotworm",out variantName,out baselineName,out baselineIds),
                "corpse-title fallback rejects ordinary compound and unrelated monsters");
            var pirateTable=new LootOptions {MonsterRules=new List<MonsterLootRule>{new MonsterLootRule {Monster="Pirate Marauder",Items=new List<NamedLootItem>{new NamedLootItem {Name="gold coin",Slug="gold-coin",ClientId=3031}}}}};
            Check(pirateTable.TryNovelLoot("Astral Pirate Marauder",0,"dead pirate marauder",out variantName,out baselineName,out baselineIds) && baselineIds.Contains(3031),
                "corpse-title fallback reuses the saved normal loot exclusions when available");
            Check(goblins.TryNovelLoot("Chaotic Larva",0,"dead chaotic larva",out variantName,out baselineName,out baselineIds) && baselineName=="larva" && baselineIds.Count==0,"special monster without a base table safely selects every non-container item");
            Check(!goblins.IsNovelMonster("Goblin") && !goblins.IsNovelMonster("Forsaken") && !goblins.IsNovelMonster("Goblin Champion"),"ordinary and missing-base-name creatures never become automatic variants");
            var variantCopy=variants.Copy();
            Check(variantCopy.MonsterRules.Exists(delegate(MonsterLootRule r){return r.Monster=="Dreaded Troll" && r.LootNovelItems && r.CompareLootWith=="Troll";}),"variant comparison survives settings JSON round-trip");
            bool incomplete=false;
            try {new LootOptions {MonsterRules=new List<MonsterLootRule>{new MonsterLootRule {Monster="Troll",Items=new List<NamedLootItem>{new NamedLootItem {Name="unknown",Slug="unknown"}}},new MonsterLootRule {Monster="Frost Troll",LootNovelItems=true,CompareLootWith="Troll"}}}.ValidateNamedRules();}catch(ArgumentException){incomplete=true;}
            Check(incomplete,"variant mode refuses an incomplete base table that could misclassify ordinary drops");
            foreach(string bad in new[]{"https://example.com/library/monsters/dragon","http://tibiascape.com/library/monsters/dragon","https://tibiascape.com/account","../account","https://tibiascape.com/library/monsters/dragon?other=1"}) {
                bool rejected=false;try{LootCatalog.MonsterUri(bad);}catch(ArgumentException){rejected=true;}Check(rejected,"rejects unsupported catalog URL");
            }
            bool failed=false;try{LootCatalog.Parse("<script>do something</script>",LootCatalog.MonsterUri("dragon"));}catch(InvalidDataException){failed=true;}
            Check(failed,"malformed page is rejected as data without executing scripts");
            string wyvernHtml=File.ReadAllText(Path.Combine(root,"development","wyvern-library.html"));
            var wyvern=LootCatalog.Parse(wyvernHtml,LootCatalog.MonsterUri("wyvern"));
            Check(wyvern.Monster=="Wyvern" && wyvern.Items.Count==7 && wyvern.Items.Exists(delegate(NamedLootItem i){return i.Slug=="wyvern-fang";}) && wyvern.Items.Exists(delegate(NamedLootItem i){return i.Slug=="silver-seraph";}),"real Wyvern page yields all seven loot names");
            int attempts=0,waited=0;
            wyvern=LootCatalog.Download("wyvern",delegate(Uri uri){if(++attempts==1)throw new LootCatalog.HttpFailure(400,uri);return wyvernHtml;},delegate(int ms){waited+=ms;});
            Check(wyvern.Monster=="Wyvern" && attempts==2 && waited==350,"temporary HTTP 400 retries the same valid URL exactly once");
            attempts=0;waited=0;
            wyvern=LootCatalog.Download("wyvern",delegate(Uri uri){if(++attempts==1)throw new LootCatalog.TransportFailure(uri,new IOException("offline"));return wyvernHtml;},delegate(int ms){waited+=ms;});
            Check(wyvern.Monster=="Wyvern" && attempts==2 && waited==350,"temporary connection failure retries the same valid URL exactly once");
            attempts=0;waited=0;failed=false;
            try {LootCatalog.Download("wyvern",delegate(Uri uri){attempts++;throw new LootCatalog.HttpFailure(400,uri);},delegate(int ms){waited+=ms;});}
            catch(LootCatalog.HttpFailure e){failed=e.Message.Contains("HTTP 400") && e.Message.Contains("/wyvern");}
            Check(failed && attempts==2 && waited==350,"persistent HTTP 400 is bounded and identifies the requested monster URL");
            foreach(int status in new[]{403,404,429}) {
                attempts=0;waited=0;failed=false;
                try{LootCatalog.Download("wyvern",delegate(Uri uri){attempts++;throw new LootCatalog.HttpFailure(status,uri);},delegate(int ms){waited+=ms;});}catch(LootCatalog.HttpFailure){failed=true;}
                Check(failed && attempts==1 && waited==0,"HTTP "+status+" is not repeatedly requested");
            }
            attempts=0;waited=0;failed=false;
            try{LootCatalog.Download("wyvern",delegate(Uri uri){attempts++;return "invalid page";},delegate(int ms){waited+=ms;});}catch(InvalidDataException){failed=true;}
            Check(failed && attempts==1 && waited==0,"parser errors do not trigger network retry loops");
        }
    }
}
