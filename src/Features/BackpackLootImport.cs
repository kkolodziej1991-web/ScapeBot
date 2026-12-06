using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LuaActions
{
    public sealed class BackpackLootSnapshot
    {
        public int Pid;
        public string Character,Notice;
        public ContainerSnapshot[] Containers=new ContainerSnapshot[0];
        public Dictionary<int,string> Names=new Dictionary<int,string>();
    }
    public sealed class BackpackLootSelection
    {
        public int Id,Slot;
        public string Name,Instance;
    }
    public static class BackpackLootImport
    {
        public static string NameKey(string name) {return Regex.Replace((name ?? "").Trim(),@"\s+"," ").ToLowerInvariant();}
        public static string MonsterName(string input)
        {
            string name=(input ?? "").Trim();
            if(name.Contains("://"))name=LootCatalog.MonsterUri(name).Segments.Last().Replace('-',' ');
            name=Regex.Replace(name,@"\s+"," ");
            if(String.IsNullOrWhiteSpace(name) || name.Length>80 || name.Any(Char.IsControl))throw new ArgumentException("Zuerst einen Monsternamen unter Items auswaehlen oder eingeben.");
            return name;
        }
        public static bool IsBag(ContainerSnapshot c,HashSet<int> corpseIds)
        {
            return c!=null && c.Items!=null && !new ContainerUiWindow {Container=c}.CorpseCandidate && (corpseIds==null || !corpseIds.Contains(c.ItemId));
        }
        public static void Verify(BackpackLootSnapshot original,ContainerSnapshot window,BackpackLootSnapshot fresh,IList<BackpackLootSelection> selected)
        {
            if(original==null || fresh==null || window==null || original.Pid!=fresh.Pid || original.Pid<=0 || original.Character!=fresh.Character)
                throw new InvalidOperationException("Client hat sich geaendert. Rucksaecke erneut auslesen.");
            var matches=fresh.Containers.Where(c=>c.Id==window.Id).ToArray();
            if(matches.Length!=1 || matches[0].Instance!=window.Instance || matches[0].ItemInstance!=window.ItemInstance || matches[0].ItemId!=window.ItemId || matches[0].FirstIndex!=window.FirstIndex || String.IsNullOrEmpty(window.Instance) || String.IsNullOrEmpty(window.ItemInstance))
                throw new InvalidOperationException("Rucksack geschlossen, gewechselt oder andere Seite. Erneut auslesen.");
            if(selected==null || selected.Count==0 || selected.Count>128)throw new ArgumentException("Bitte 1 bis 128 Gegenstaende markieren.");
            foreach(var chosen in selected) {
                var old=window.Items.Where(i=>i.Slot==chosen.Slot).ToArray();var now=matches[0].Items.Where(i=>i.Slot==chosen.Slot).ToArray();
                if(old.Length!=1 || now.Length!=1 || chosen.Id<1 || chosen.Id>65535 || old[0].Id!=chosen.Id || now[0].Id!=chosen.Id || String.IsNullOrEmpty(chosen.Instance) || old[0].Instance!=chosen.Instance || now[0].Instance!=chosen.Instance)
                    throw new InvalidOperationException("Gegenstand auf Platz "+(window.FirstIndex+chosen.Slot+1)+" hat sich geaendert. Erneut auslesen und auswaehlen.");
            }
        }
        // Commit the entire batch only after all names/limits are valid. No game input path.
        public static MonsterLootRule Add(LootOptions options,string monster,IList<BackpackLootSelection> selected)
        {
            string name=MonsterName(monster);
            if(selected==null || selected.Count==0 || selected.Count>128)throw new ArgumentException("Bitte 1 bis 128 Gegenstaende auswaehlen.");
            foreach(var item in selected)if(item==null || item.Id<1 || item.Id>65535 || String.IsNullOrWhiteSpace(item.Name) || item.Name.Trim().Length>100 || item.Name.Any(Char.IsControl))throw new ArgumentException("Itemname muss 1 bis 100 Zeichen lang sein.");
            var draft=options.Copy();draft.ValidateNamedRules();
            if(draft.MonsterRules==null)draft.MonsterRules=new List<MonsterLootRule>();
            var rule=draft.MonsterRules.FirstOrDefault(r=>String.Equals(r.Monster,name,StringComparison.OrdinalIgnoreCase));
            if(rule==null){if(draft.MonsterRules.Count>=64)throw new ArgumentException("Maximal 64 Monster-Lootlisten.");rule=new MonsterLootRule {Monster=name};draft.MonsterRules.Add(rule);}
            foreach(var specimen in selected.GroupBy(s=>s.Id).Select(g=>g.First())) {
                string itemName=specimen.Name.Trim();
                var existing=rule.Items.FirstOrDefault(i=>i.ClientId==specimen.Id);
                if(existing==null){var named=rule.Items.Where(i=>NameKey(i.Name)==NameKey(itemName) && (i.ClientId==0 || i.ClientId==specimen.Id)).ToArray();if(named.Length==1)existing=named[0];}
                if(existing==null) {
                    if(rule.Items.Count>=128)throw new ArgumentException("Maximal 128 Items pro Monster. Es wurde nichts hinzugefuegt.");
                    string slug=Regex.Replace(NameKey(itemName),"[^a-z0-9]+","-").Trim('-');
                    if(slug.Length==0 || rule.Items.Any(i=>i.Slug==slug))slug="client-item-"+specimen.Id;
                    if(rule.Items.Any(i=>i.Slug==slug))throw new ArgumentException("Item-Bezeichnung bereits vergeben. Einen eindeutigen Namen verwenden.");
                    existing=new NamedLootItem {Name=itemName,Slug=slug};rule.Items.Add(existing);
                }
                existing.Name=itemName;existing.ClientId=specimen.Id;existing.Selected=true;existing.CapturedFromContainer=true;
            }
            draft.ValidateNamedRules();options.MonsterRules=draft.MonsterRules;
            return rule;
        }
    }
}
