using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace LuaActions
{
    public sealed class NamedLootItem
    {
        public string Name,Slug;
        public int ClientId;
        public bool Selected;
        public bool CapturedFromContainer;
    }
    public sealed class MonsterLootRule
    {
        public string Monster,SourceUrl;
        public List<NamedLootItem> Items=new List<NamedLootItem>();
        public List<int> CorpseIds=new List<int>();
        // Optional exact-monster rule: collect non-container item types that
        // are absent from the complete mapped loot table of another monster.
        // This is intentionally data-driven; no visual guess or substring
        // match can turn an ordinary corpse into a variant corpse.
        public bool LootNovelItems;
        public string CompareLootWith;
        public override string ToString() {return Monster;}
    }
    public static class LootCatalog
    {
        internal sealed class HttpFailure : IOException {
            public readonly int Status;
            public HttpFailure(int status,Uri uri,Exception inner=null) : base("TibiaScape antwortet mit HTTP "+status+" fuer "+uri.AbsoluteUri+". Bitte spaeter erneut laden; gespeicherte Listen bleiben erhalten.",inner){Status=status;}
        }
        internal sealed class TransportFailure : IOException {
            public TransportFailure(Uri uri,Exception inner) : base("TibiaScape ist fuer "+uri.AbsoluteUri+" voruebergehend nicht erreichbar. Bitte erneut laden; gespeicherte Listen bleiben erhalten.",inner){}
        }
        public static string NormalizeMonster(string name)
        {
            string n=(name ?? "").Trim().ToLowerInvariant();
            n=Regex.Replace(n,@"^(?:dead |slain |remains of |corpse of )","");
            return Regex.Replace(n,@"^(?:a |an )","").Trim();
        }
        public static Uri MonsterUri(string nameOrUrl)
        {
            string text=(nameOrUrl ?? "").Trim();Uri uri;
            if(text.IndexOf("://",StringComparison.Ordinal)<0) text="https://tibiascape.com/library/monsters/"+Regex.Replace(text.ToLowerInvariant(),@"\s+","-");
            if(!Uri.TryCreate(text,UriKind.Absolute,out uri) || uri.Scheme!="https" || uri.Host!="tibiascape.com" || !uri.IsDefaultPort || uri.UserInfo!="" || uri.Query!="" || uri.Fragment!="" || !Regex.IsMatch(uri.AbsolutePath,@"\A/library/monsters/[a-z0-9-]+\z"))
                throw new ArgumentException("Monstername oder https://tibiascape.com/library/monsters/... angeben.");
            return uri;
        }
        public static MonsterLootRule Parse(string html,Uri source)
        {
            MonsterUri(source.AbsoluteUri);
            if(html==null || html.Length>2000000) throw new ArgumentException("Monsterseite zu gross.");
            var title=Regex.Match(html,@"<div\s+class=""library-header-name""[^>]*>([^<]+)</div>",RegexOptions.IgnoreCase);
            if(!title.Success) throw new InvalidDataException("Monstername auf der Bibliotheksseite nicht gefunden.");
            var rule=new MonsterLootRule {Monster=WebUtility.HtmlDecode(title.Groups[1].Value).Trim(),SourceUrl=source.AbsoluteUri};
            var section=Regex.Match(html,@"<div\s+class=""library-loot-table""[^>]*>\s*<table[^>]*>([\s\S]*?)</table>",RegexOptions.IgnoreCase);
            if(!section.Success)throw new InvalidDataException("Loot-Tabelle auf der Monsterseite nicht gefunden.");
            var slugs=new HashSet<string>();
            foreach(Match row in Regex.Matches(section.Groups[1].Value,@"<tr\b[^>]*>([\s\S]*?)</tr>",RegexOptions.IgnoreCase)) {
                var item=Regex.Match(row.Groups[1].Value,@"<a\s+href=""/library/items/([a-z0-9-]+)""[^>]*>([^<]+)</a>",RegexOptions.IgnoreCase);
                if(!item.Success || !slugs.Add(item.Groups[1].Value)) continue;
                rule.Items.Add(new NamedLootItem {Slug=item.Groups[1].Value,Name=WebUtility.HtmlDecode(item.Groups[2].Value).Trim()});
            }
            if(rule.Items.Count==0) throw new InvalidDataException("Keine Loot-Tabelle erkannt; vorhandene Auswahl bleibt erhalten.");
            new LootOptions {MonsterRules=new List<MonsterLootRule> {rule}}.ValidateNamedRules();
            return rule;
        }
        public static MonsterLootRule Download(string nameOrUrl)
        {
            return Download(nameOrUrl,Fetch,System.Threading.Thread.Sleep);
        }
        internal static MonsterLootRule Download(string nameOrUrl,Func<Uri,string> fetch,Action<int> wait)
        {
            var uri=MonsterUri(nameOrUrl);
            for(int attempt=0;attempt<2;attempt++) {
                try {return Parse(fetch(uri),uri);}
                catch(HttpFailure e) {
                    // A reported 400 was followed by a successful read of the
                    // exact same valid URL. Retry once, never loop indefinitely.
                    if(attempt!=0 || (e.Status!=400 && e.Status!=408 && e.Status!=500 && e.Status!=502 && e.Status!=503 && e.Status!=504))throw;
                    wait(350);
                }
                catch(TransportFailure) {
                    if(attempt!=0)throw;
                    wait(350);
                }
            }
            throw new IOException("Loot-Tabelle konnte nicht geladen werden.");
        }
        static string Fetch(Uri uri)
        {
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            var request=(HttpWebRequest)WebRequest.Create(uri);request.Timeout=15000;request.ReadWriteTimeout=15000;request.AllowAutoRedirect=false;
            request.KeepAlive=false;request.Accept="text/html";request.UserAgent="LuaActions/0.21.3 (monster loot catalog)";
            request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            try {
            using(var response=(HttpWebResponse)request.GetResponse()) {
                if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>2000000) throw new InvalidDataException("Monsterseite nicht verfuegbar oder zu gross.");
                using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)) {
                    var text=new StringBuilder();var buffer=new char[8192];int count;
                    while((count=reader.Read(buffer,0,buffer.Length))>0) {if(text.Length+count>2000000)throw new InvalidDataException("Monsterseite zu gross.");text.Append(buffer,0,count);}
                    return text.ToString();
                }
            }
            }catch(WebException e) {
                var response=e.Response as HttpWebResponse;if(response==null)throw new TransportFailure(uri,e);
                int status=(int)response.StatusCode;response.Dispose();throw new HttpFailure(status,uri,e);
            }
        }
        public static MonsterLootRule Dragon()
        {
            // Public loot names, fetched 2026-09-16. No website/image IDs are
            // assumed to be client IDs. All mappings start unverified/unselected.
            var r=new MonsterLootRule {Monster="Dragon",SourceUrl="https://tibiascape.com/library/monsters/dragon"};
            foreach(var name in new[]{"gold coin","dragon ham","steel shield","longsword","steel helmet","broadsword","plate legs","wand of inferno","dragon hammer","life crystal","burst arrow","double axe","serpent sword","dragon shield","crossbow","time ring","radiant time ring"})
                r.Items.Add(new NamedLootItem {Name=name,Slug=name.Replace(' ','-')});
            return r;
        }
    }
    public sealed partial class LootOptions
    {
        [Browsable(false)] public List<MonsterLootRule> MonsterRules {get;set;}
        public void AddRuntimeNormalMonsterNames(params string[] lists)
        {
            if(RuntimeNormalMonsterNames==null)RuntimeNormalMonsterNames=new List<string>();
            var known=new HashSet<string>(RuntimeNormalMonsterNames,StringComparer.OrdinalIgnoreCase);
            foreach(string list in lists ?? new string[0])foreach(string raw in (list??"").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)) {
                string name=raw.Trim();
                if(name.Length==0 || name.Length>80 || Regex.IsMatch(name,@"[\x00-\x1f\x7f]"))continue;
                if(known.Add(name))RuntimeNormalMonsterNames.Add(name);
            }
        }
        public void ValidateNamedRules()
        {
            if(MonsterRules==null) return;
            if(MonsterRules.Count>64) throw new ArgumentException("Maximal 64 Monster-Lootlisten.");
            var monsters=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var rule in MonsterRules) {
                if(rule==null || String.IsNullOrWhiteSpace(rule.Monster) || rule.Monster.Length>80 || !monsters.Add(rule.Monster.Trim()) || rule.Items==null || rule.Items.Count>128 || rule.CorpseIds==null || rule.CorpseIds.Count>32 ||
                    (rule.CompareLootWith!=null && (rule.CompareLootWith.Length>80 || Regex.IsMatch(rule.CompareLootWith,@"[\x00-\x1f\x7f]")))) throw new ArgumentException("Invalid monster loot list.");
                var names=new HashSet<string>();
                foreach(var item in rule.Items) {
                    if(item==null || String.IsNullOrWhiteSpace(item.Name) || item.Name.Length>100 || item.Slug==null || !Regex.IsMatch(item.Slug,@"\A[a-z0-9-]{1,100}\z") || !names.Add(item.Slug) || item.ClientId<0 || item.ClientId>65535 || (item.CapturedFromContainer && item.ClientId==0)) throw new ArgumentException("Invalid loot assignment.");
                }
                foreach(int id in rule.CorpseIds) if(id<1 || id>65535)throw new ArgumentException("Invalid corpse type.");
            }
            foreach(var rule in MonsterRules) if(rule.LootNovelItems) {
                if(String.IsNullOrWhiteSpace(rule.CompareLootWith) || String.Equals(rule.Monster.Trim(),rule.CompareLootWith.Trim(),StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException(rule.Monster+": Fuer Varianten-Loot eine andere vollstaendige Basisliste waehlen.");
                MonsterLootRule baseline=null;
                foreach(var candidate in MonsterRules)if(String.Equals(candidate.Monster.Trim(),rule.CompareLootWith.Trim(),StringComparison.OrdinalIgnoreCase))baseline=candidate;
                if(baseline==null)throw new ArgumentException(rule.Monster+": Basis-Lootliste '"+rule.CompareLootWith+"' fehlt.");
                if(baseline.Items.Count==0)throw new ArgumentException(rule.Monster+": Basis-Lootliste '"+baseline.Monster+"' ist leer.");
                foreach(var item in baseline.Items)if(item.ClientId==0)
                    throw new ArgumentException(rule.Monster+": Basis-Lootliste '"+baseline.Monster+"' ist noch nicht vollstaendig im Client erkannt ("+item.Name+").");
            }
        }
        MonsterLootRule Rule(string name)
        {
            foreach(var rule in MonsterRules ?? new List<MonsterLootRule>())if(String.Equals(rule.Monster.Trim(),(name??"").Trim(),StringComparison.OrdinalIgnoreCase))return rule;
            return null;
        }
        bool IsKnownOrdinaryMonster(string name) {
            string actual=LootCatalog.NormalizeMonster(name);
            foreach(var rule in MonsterRules ?? new List<MonsterLootRule>())
                if(String.Equals(LootCatalog.NormalizeMonster(rule.Monster),actual,StringComparison.OrdinalIgnoreCase))return !rule.LootNovelItems;
            foreach(var corpse in LearnedCorpses ?? new List<LearnedCorpse>())
                if(String.Equals(corpse.Monster,actual,StringComparison.OrdinalIgnoreCase))return true;
            foreach(string known in RuntimeNormalMonsterNames ?? new List<string>())
                if(String.Equals(LootCatalog.NormalizeMonster(known),actual,StringComparison.OrdinalIgnoreCase))return true;
            return false;
        }
        static bool CandidateAfterModifier(string actual,string candidate)
        {
            var actualWords=(actual??"").Trim().Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            var candidateWords=(candidate??"").Trim().Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            if(actualWords.Length<2 || candidateWords.Length==0 || candidateWords.Length>=actualWords.Length)return false;
            // A special name may have more than one generated prefix and may
            // retain a normal subtype after its base name, for example
            // "Blighted Prismatic Minotaur Guard". Match a saved normal
            // monster as a complete word phrase after at least one modifier;
            // ordinary "Minotaur Guard" therefore stays ordinary when it has
            // no leading modifier.
            for(int start=1;start+candidateWords.Length<=actualWords.Length;start++) {
                bool same=true;
                for(int n=0;n<candidateWords.Length;n++)if(!String.Equals(actualWords[start+n],candidateWords[n],StringComparison.OrdinalIgnoreCase)){same=false;break;}
                if(same)return true;
            }
            return false;
        }
        string SourceMonster(string monster,int corpseId,string containerName)
        {
            return String.IsNullOrWhiteSpace(monster) ? CorpseMonster(corpseId) ?? LootCatalog.NormalizeMonster(containerName) : monster.Trim();
        }
        public MonsterLootRule ConfigureNovelVariant(string monster,string baselineMonster)
        {
            ValidateNamedRules();
            string variant=(monster??"").Trim(),baselineName=(baselineMonster??"").Trim();
            if(String.IsNullOrWhiteSpace(variant) || String.IsNullOrWhiteSpace(baselineName) || String.Equals(variant,baselineName,StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Variante und Basis-Monster muessen verschiedene Namen haben.");
            var baseline=Rule(baselineName);
            if(baseline==null)throw new ArgumentException("Zuerst die vollstaendige Lootliste fuer "+baselineName+" laden.");
            foreach(var item in baseline.Items)if(item.ClientId==0)throw new ArgumentException("Die Basisliste "+baseline.Monster+" ist noch nicht vollstaendig erkannt: "+item.Name+".");
            if(baseline.Items.Count==0)throw new ArgumentException("Die Basisliste "+baseline.Monster+" ist leer.");
            var rule=Rule(variant);
            if(rule==null) {
                if(MonsterRules.Count>=64)throw new ArgumentException("Maximal 64 Monster-Lootlisten.");
                rule=new MonsterLootRule {Monster=variant};MonsterRules.Add(rule);
            }
            rule.LootNovelItems=true;rule.CompareLootWith=baseline.Monster;
            ValidateNamedRules();return rule;
        }
        bool ResolveNovelLoot(string source,out MonsterLootRule variant,out MonsterLootRule baseline)
        {
            variant=baseline=null;string actual=LootCatalog.NormalizeMonster(source);
            if(String.IsNullOrWhiteSpace(actual))return false;
            var exact=Rule(actual);
            if(exact!=null && exact.LootNovelItems) {
                baseline=Rule(exact.CompareLootWith);variant=exact;return baseline!=null;
            }
            if(IsKnownOrdinaryMonster(actual))return false;
            // Any named modifier can produce a special monster (for example
            // Infernal Minotaur or Blighted Prismatic Minotaur Guard). Resolve
            // the longest saved normal word phrase after one or more modifier
            // words instead of maintaining a finite prefix list. Exact normal
            // names were already excluded above, while compound names such as
            // Minotaur Mage resolve only against their own exact table.
            string baseName=actual;bool recognizedModifier=false;
            // Keep the original explicit prefixes as a safe fallback for a
            // special monster whose normal base table has not been loaded yet
            // (for example Chaotic Larva). Known saved tables still take the
            // generic suffix path below, so new modifiers such as Infernal do
            // not need to be added here.
            bool stripped;
            do {
                stripped=false;
                foreach(string prefix in new[]{"twisted","unholy","chaotic","savage","corrupted","forsaken","frost","dreaded"})
                    if(baseName.StartsWith(prefix+" ",StringComparison.OrdinalIgnoreCase) && baseName.Length>prefix.Length+1) {baseName=baseName.Substring(prefix.Length+1).Trim();recognizedModifier=true;stripped=true;break;}
            } while(stripped);
            // Partially mapped base tables are still useful here: an unknown
            // normal drop may be collected from the rare corpse, which is safer
            // than leaving an unknown rare drop behind.
            int longest=0;
            foreach(var candidate in MonsterRules ?? new List<MonsterLootRule>()) {
                if(candidate==null || candidate.LootNovelItems || candidate.Items==null || candidate.Items.Count==0)continue;
                string name=LootCatalog.NormalizeMonster(candidate.Monster);
                if(String.Equals(name,actual,StringComparison.OrdinalIgnoreCase))continue;
                if(name.Length<=longest || !CandidateAfterModifier(actual,name) && !(baseName!=name && baseName.EndsWith(" "+name,StringComparison.OrdinalIgnoreCase)))continue;
                bool mapped=false;foreach(var item in candidate.Items)if(item.ClientId>0){mapped=true;break;}
                if(mapped){baseline=candidate;longest=name.Length;}
            }
            // Hunt profiles already know the ordinary creature names they are
            // built for. Use those names even when the optional web catalog is
            // unavailable. A loaded catalog still wins as the precise normal
            // drop exclusion table; otherwise every non-container item in the
            // confirmed special corpse is collected.
            foreach(string runtimeName in RuntimeNormalMonsterNames ?? new List<string>()) {
                string name=LootCatalog.NormalizeMonster(runtimeName);
                if(name.Length<=longest || String.Equals(name,actual,StringComparison.OrdinalIgnoreCase) || !CandidateAfterModifier(actual,name))continue;
                baseline=Rule(name) ?? new MonsterLootRule {Monster=runtimeName.Trim(),Items=new List<NamedLootItem>()};longest=name.Length;
            }
            if(baseline==null && !recognizedModifier)return false;
            // Without a complete base table there is no safe exclusion set. Treat every
            // non-container item in this confirmed special corpse as valuable.
            if(baseline==null)baseline=new MonsterLootRule {Monster=baseName,Items=new List<NamedLootItem>()};
            variant=exact ?? new MonsterLootRule {Monster=(source??actual).Trim()};return true;
        }
        public bool IsNovelMonster(string monster)
        {
            MonsterLootRule variant,baseline;return ResolveNovelLoot(monster,out variant,out baseline);
        }
        internal bool TryNovelLoot(string monster,int corpseId,string containerName,out string variantMonster,out string baselineMonster,out HashSet<int> baselineIds)
        {
            variantMonster=baselineMonster=null;baselineIds=new HashSet<int>();if(RuntimeSortingItemIds!=null)return false;
            string source=SourceMonster(monster,corpseId,containerName);
            // A shorter corpse title (e.g. "slain skeleton") must not override
            // the exact known living species "Demon Skeleton" either.
            if(IsKnownOrdinaryMonster(source))return false;
            MonsterLootRule rule,baseline;
            if(!ResolveNovelLoot(source,out rule,out baseline)) {
                // In attack-all mode the hunt profile may not contain every
                // ordinary creature name. Once the corpse is open, however,
                // its client container title is authoritative enough to
                // distinguish "Infernal Pirate Marauder" from the ordinary
                // "dead pirate marauder" without maintaining a prefix list.
                // Require a complete word phrase after at least one leading
                // modifier so ordinary compound monsters do not become rare.
                string actual=LootCatalog.NormalizeMonster(monster);
                string corpseBase=LootCatalog.NormalizeMonster(containerName);
                if(String.IsNullOrWhiteSpace(actual) || String.IsNullOrWhiteSpace(corpseBase) ||
                    String.Equals(actual,corpseBase,StringComparison.OrdinalIgnoreCase) ||
                    !CandidateAfterModifier(actual,corpseBase)) return false;
                baseline=Rule(corpseBase) ?? new MonsterLootRule {Monster=corpseBase,Items=new List<NamedLootItem>()};
                rule=Rule(actual) ?? new MonsterLootRule {Monster=(monster??actual).Trim()};
            }
            foreach(var item in baseline.Items)if(item.ClientId>0)baselineIds.Add(item.ClientId);
            variantMonster=rule.Monster;baselineMonster=baseline.Monster;return true;
        }
        public MonsterLootRule MergeCatalog(MonsterLootRule incoming)
        {
            new LootOptions {MonsterRules=new List<MonsterLootRule>{incoming}}.ValidateNamedRules();
            if(MonsterRules==null)MonsterRules=new List<MonsterLootRule>();
            MonsterLootRule existing=null;
            foreach(var rule in MonsterRules) if(String.Equals(rule.Monster,incoming.Monster,StringComparison.OrdinalIgnoreCase))existing=rule;
            if(existing==null) {if(MonsterRules.Count>=64)throw new ArgumentException("Maximal 64 Monster-Lootlisten.");existing=new MonsterLootRule {Monster=incoming.Monster};MonsterRules.Add(existing);}
            existing.SourceUrl=incoming.SourceUrl;
            foreach(var item in incoming.Items) {
                bool found=false;int sameName=0;
                foreach(var old in existing.Items)if(BackpackLootImport.NameKey(old.Name)==BackpackLootImport.NameKey(item.Name))sameName++;
                foreach(var old in existing.Items)if(old.Slug==item.Slug || (old.CapturedFromContainer && sameName==1 && BackpackLootImport.NameKey(old.Name)==BackpackLootImport.NameKey(item.Name)))found=true;
                if(found)continue;
                var added=new NamedLootItem {Name=item.Name,Slug=item.Slug};
                foreach(var rule in MonsterRules)foreach(var old in rule.Items)if(old.Slug==item.Slug && old.ClientId>0)added.ClientId=old.ClientId;
                if(existing.Items.Count>=128)throw new ArgumentException("Maximal 128 Items pro Monster.");existing.Items.Add(added);
            }
            return existing;
        }
        public void AssignItem(string slug,int id)
        {
            if(id<1 || id>65535)throw new ArgumentException("Invalid container item.");
            foreach(var rule in MonsterRules ?? new List<MonsterLootRule>())foreach(var item in rule.Items)if(item.Slug==slug)item.ClientId=id;
        }
        public string ItemName(int id)
        {
            foreach(var rule in MonsterRules ?? new List<MonsterLootRule>())foreach(var item in rule.Items)if(item.ClientId==id)return item.Name;
            return null;
        }
        public string CorpseMonster(int id)
        {
            string found=null;
            foreach(var c in LearnedCorpses ?? new List<LearnedCorpse>())if(c.Id==id)found=c.Monster;
            foreach(var rule in MonsterRules ?? new List<MonsterLootRule>()) if(rule.CorpseIds.Contains(id)) {
                if(found!=null && !String.Equals(found,rule.Monster,StringComparison.OrdinalIgnoreCase))return null;
                found=rule.Monster;
            }
            return found;
        }
        public List<int> PriorityIds(string monster,int corpseId,string containerName)
        {
            var ids=PriorityIds();if(RuntimeSortingItemIds!=null)return ids;
            string wanted=SourceMonster(monster,corpseId,containerName);
            foreach(var rule in MonsterRules ?? new List<MonsterLootRule>()) if(String.Equals(rule.Monster,wanted,StringComparison.OrdinalIgnoreCase))
                foreach(var item in rule.Items)if(item.Selected && item.ClientId>0 && !ids.Contains(item.ClientId))ids.Add(item.ClientId);
            return ids;
        }
    }
}
