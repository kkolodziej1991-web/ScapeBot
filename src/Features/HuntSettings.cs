using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using MoonSharp.Interpreter;

namespace LuaActions
{
    public sealed class AttackSpellSettings
    {
        public bool Enabled { get; set; }
        public string Key { get; set; }
        public int Mana { get; set; }
        public decimal CooldownSeconds { get; set; }
        public int Range { get; set; }
        public int MinTargets { get; set; }
        public bool HighestHealth { get; set; }
        public bool OnlyWhenNoMonsters { get; set; }
        public string BlockedTargets { get; set; }
        public AttackSpellSettings() { Enabled = true; Key = "F"; Mana = 25; CooldownSeconds = 1; Range = 1; MinTargets = 1; BlockedTargets=""; }
    }
    public sealed class HuntSettings
    {
        public int Rounds = 1;
        public int AttackRange = 1;
        public decimal DelaySeconds;
        public bool ReturnToStart, LightEnabled = true;
        public string LightKey = "^";
        public int LightMana = 10;
        public decimal LightSeconds = 60;
        public bool LightOnlyWhenNoMonsters;
        public bool HealingEnabled = true;
        public string HealingKey = "2";
        public int HealingPercent = 50;
        public decimal HealingSeconds = 1;
        public string HealingMode="key";
        public int HealingManaAbove=200;
        public bool HealthPotionEnabled;
        public string HealthPotionKey="F4";
        public int HealthPotionBelow=60;
        public decimal HealthPotionSeconds=1;
        public string RecoveryPriority="heal,health,mana";
        public static readonly string[] RecoveryOrders={"heal,health,mana","health,heal,mana"};
        public bool ManaPotionEnabled;
        public string ManaPotionKey="F3";
        public int ManaPotionBelow=200;
        public decimal ManaPotionSeconds=1;
        public bool FoodEnabled;
        public string FoodName="brown mushroom";
        public decimal FoodSeconds=60;
        public bool FoodFromCorpses;
        public bool ExperimentalKiting;public bool DefensivePositioning;
        public bool KiteTowardLastWaypoint;
        public bool DiagonalWalking=true;
        public bool DiagonalKiting;
        public bool FocusTarget;
        public int FocusPursuitMaxNearby;
        public int PriorityMinNearby;
        public int FocusPursuitRange=3;
        public string PriorityTargetNames="";
        public bool GreetPlayers;
        public bool ExperimentalAdaptive;
        public int KiteDistance=3;
        public int LootDistance=3;
        public bool LootBeforeRoute;
        public bool LootBeforeCombat;
        public bool RightClickLootWhileMoving;
        public bool PassableShortcuts=true;
        public bool EscapeForeignMonsters;
        public bool EscapePortalMonsters;
        public string SafeMonsterNames="";
        public string SpellBlockedTargets="";
        public string TargetNames="";
        public bool SkinEnabled;
        public string SkinTargets;
        public RuneHealingSettings Rune;
        public List<AttackSpellSettings> Attacks = new List<AttackSpellSettings> { new AttackSpellSettings() };
        const string Begin = "-- HUNT OPTIONS BEGIN", End = "-- HUNT OPTIONS END";
        static readonly Regex RunCall = new Regex(@"(?m)^[ \t]*Hunt\.run\(([A-Za-z_][A-Za-z_0-9]*)\)[ \t]*\r?$" );
        public static bool Supports(string source) { return RunCall.Matches(source).Count == 1; }
        static decimal Number(Table t, string name, decimal fallback)
        {
            var v = t.Get(name); if (v.IsNil()) return fallback;
            if (v.Type != DataType.Number || Double.IsNaN(v.Number) || Double.IsInfinity(v.Number)) throw new ArgumentException("Invalid option: " + name);
            return (decimal)v.Number;
        }
        static bool Flag(Table t, string name, bool fallback)
        { var v = t.Get(name); if (v.IsNil()) return fallback; if (v.Type != DataType.Boolean) throw new ArgumentException("Invalid option: " + name); return v.Boolean; }
        static string Text(Table t, string name, string fallback)
        { var v = t.Get(name); if (v.IsNil()) return fallback; if (v.Type != DataType.String) throw new ArgumentException("Invalid option: " + name); return v.String; }
        public static HuntSettings Read(string source)
        {
            if (!Supports(source)) throw new ArgumentException("Ein Hunt.run(profil)-Skript laden.");
            var result = new HuntSettings();
            var targetList=Regex.Match(source,@"(?m)^\s*targets\s*=\s*\{([^}]*)\}");
            if(targetList.Success) {
                string targetLiteral=targetList.Groups[1].Value;
                if(!Regex.IsMatch(targetLiteral,@"\A\s*(?:'[A-Za-z0-9 -]+'\s*,?\s*)*\z"))throw new ArgumentException("Jagdziele als einfache Namenliste angeben.");
                var found=new List<string>();foreach(Match m in Regex.Matches(targetLiteral,@"'([^']+)'"))found.Add(m.Groups[1].Value);
                if(found.Count>64)throw new ArgumentException("Jagdziele: maximal 64 Namen.");
                result.TargetNames=String.Join(", ",found.ToArray());
            }
            var skinMatch=Regex.Match(source,@"\bskin\s*=\s*\{\s*enabled\s*=\s*(true|false)"); result.SkinEnabled=skinMatch.Success && skinMatch.Groups[1].Value=="true";
            var skinList=Regex.Match(source,@"\bskin\s*=\s*\{[^}]*?\btargets\s*=\s*\{([^}]*)\}");
            if(skinList.Success) {
                string skinLiteral=skinList.Groups[1].Value;
                if(!Regex.IsMatch(skinLiteral,@"\A\s*(?:'[A-Za-z0-9 -]+'\s*,?\s*)*\z")) throw new ArgumentException("Skin-Ziele als einfache Namenliste angeben.");
                var found=new List<string>();foreach(Match m in Regex.Matches(skinLiteral,@"'([^']+)'")) found.Add(m.Groups[1].Value);
                var legacy=new HashSet<string>(found,StringComparer.OrdinalIgnoreCase);
                if(found.Count==4 && legacy.SetEquals(new[]{"Minotaur","Minotaur Mage","Minotaur Guard","Minotaur Archer"})) found.Add("Dragon");
                result.SkinTargets=String.Join(", ",found.ToArray());
            }
            var baseRange=Regex.Match(source,@"(?m)^\s*attackRange\s*=\s*(\d+)\s*[,}]");
            if (baseRange.Success) result.AttackRange=Int32.Parse(baseRange.Groups[1].Value,CultureInfo.InvariantCulture);
            int start = source.IndexOf(Begin, StringComparison.Ordinal), end = source.IndexOf(End, StringComparison.Ordinal);
            if (start < 0 && end < 0)
            {
                var rounds = Regex.Match(source, @"(?m)^\s*rounds\s*=\s*(\d+)\s*[,}]");
                if (rounds.Success) result.Rounds = Int32.Parse(rounds.Groups[1].Value, CultureInfo.InvariantCulture);
                result.ReturnToStart=result.Rounds>1;
                result.Validate(); return result;
            }
            if (start < 0 || end <= start || source.IndexOf(Begin, start + Begin.Length, StringComparison.Ordinal) >= 0 || source.IndexOf(End, end + End.Length, StringComparison.Ordinal) >= 0)
                throw new ArgumentException("Optionsblock unvollstaendig oder doppelt.");
            string body = source.Substring(start + Begin.Length, end - start - Begin.Length).Trim();
            var call = Regex.Match(body, @"\AHunt\.configure\(([A-Za-z_][A-Za-z_0-9]*),\s*(\{[\s\S]*\})\)\z");
            if (!call.Success || call.Groups[1].Value != RunCall.Match(source).Groups[1].Value) throw new ArgumentException("Optionsblock passt nicht zum Hunt-Profil.");
            string literal = call.Groups[2].Value;
            // Only literal data reaches MoonSharp. No calls, indexing, operators or loops.
            var tokens = new Regex(@"\G(?:\s+|[{},=]|\d+|'[^'\\\r\n]*'|""[^""\\\r\n]*""|[A-Za-z_][A-Za-z_0-9]*)");
            var names = new HashSet<string>(new[] { "rightClickLootWhileMoving", "skinTargets", "priorityTargets", "escapeForeignMonsters", "escapePortalMonsters", "safeMonsterNames", "spellBlockedTargets", "blockedTargets", "focusTarget", "priorityMinNearby", "focusPursuitMaxNearby", "focusPursuitRange", "greetPlayers", "diagonalWalking", "diagonalKiting", "kiteTowardLastWaypoint", "preferDiagonal", "lootBeforeRoute", "lootBeforeCombat", "passableShortcuts", "lootDistance", "kiteDistance", "skinEnabled", "experimentalKiting", "defensivePositioning", "experimentalAdaptive", "rounds", "roundDelayMs", "returnToStart", "attackRange", "attackSpells", "lightSpell", "onlyWhenNoMonsters", "healing", "healthPotion", "recoveryPriority", "manaPotion", "belowMana", "food", "itemName", "eatFromCorpses", "mode", "manaAbove", "rune", "runeX", "runeY", "selfX", "selfY", "width", "height", "itemId", "containerId", "containerType", "containerName", "slot", "autoSelf", "belowPercent", "enabled", "key", "mana", "cooldownMs", "intervalMs", "range", "minTargets", "highestHealth", "true", "false" });
            for (int at = 0; at < literal.Length;)
            {
                var token = tokens.Match(literal, at);
                if (!token.Success || token.Index != at || (Char.IsLetter(token.Value[0]) && !names.Contains(token.Value))) throw new ArgumentException("Die Options-UI unterstuetzt nur Literalwerte.");
                at += token.Length;
            }
            var table = new Script(CoreModules.None).DoString("return " + literal).Table;
            result.Rounds = checked((int)Number(table, "rounds", 1));
            result.KiteDistance=checked((int)Number(table,"kiteDistance",3)); result.ExperimentalKiting=Flag(table,"experimentalKiting",false);result.DefensivePositioning=Flag(table,"defensivePositioning",false); result.KiteTowardLastWaypoint=Flag(table,"kiteTowardLastWaypoint",false); result.DiagonalWalking=Flag(table,"diagonalWalking",true); result.DiagonalKiting=Flag(table,"diagonalKiting",false); result.FocusTarget=Flag(table,"focusTarget",false); result.PriorityMinNearby=checked((int)Number(table,"priorityMinNearby",0)); result.FocusPursuitMaxNearby=checked((int)Number(table,"focusPursuitMaxNearby",0)); result.FocusPursuitRange=checked((int)Number(table,"focusPursuitRange",3)); result.GreetPlayers=Flag(table,"greetPlayers",false); result.ExperimentalAdaptive=Flag(table,"experimentalAdaptive",false); result.SkinEnabled=Flag(table,"skinEnabled",result.SkinEnabled);
            var priorityNames=table.Get("priorityTargets");
            if(!priorityNames.IsNil()) {
                if(priorityNames.Type!=DataType.Table || priorityNames.Table.Length>64) throw new ArgumentException("Prioritaetsziele: maximal 64 Namen.");
                var managedNames=new List<string>();for(int i=1;i<=priorityNames.Table.Length;i++) {var name=priorityNames.Table.Get(i);if(name.Type!=DataType.String) throw new ArgumentException("Ungueltiger Name in den Prioritaetszielen.");managedNames.Add(name.String);}
                result.PriorityTargetNames=String.Join(", ",managedNames.ToArray());
            }
            var skinNames=table.Get("skinTargets");
            if(!skinNames.IsNil()) {
                if(skinNames.Type!=DataType.Table || skinNames.Table.Length>64) throw new ArgumentException("Skin-Ziele: maximal 64 Namen.");
                var managedTargets=new List<string>();for(int i=1;i<=skinNames.Table.Length;i++) {var name=skinNames.Table.Get(i);if(name.Type!=DataType.String) throw new ArgumentException("Ungueltiger Skin-Name.");managedTargets.Add(name.String);}
                result.SkinTargets=String.Join(", ",managedTargets.ToArray());
            }
            result.AttackRange=checked((int)Number(table,"attackRange",result.AttackRange));
            result.LootDistance=checked((int)Number(table,"lootDistance",3));
            result.LootBeforeRoute=Flag(table,"lootBeforeRoute",false);result.LootBeforeCombat=Flag(table,"lootBeforeCombat",false);
            result.RightClickLootWhileMoving=Flag(table,"rightClickLootWhileMoving",false);
            result.PassableShortcuts=Flag(table,"passableShortcuts",true);
            result.EscapeForeignMonsters=Flag(table,"escapeForeignMonsters",false);
            result.EscapePortalMonsters=Flag(table,"escapePortalMonsters",false);
            var safeNames=table.Get("safeMonsterNames");
            if(!safeNames.IsNil()) {
                if(safeNames.Type!=DataType.Table || safeNames.Table.Length>64) throw new ArgumentException("Erlaubte Monster: maximal 64 Namen.");
                var managedNames=new List<string>();for(int i=1;i<=safeNames.Table.Length;i++) {var name=safeNames.Table.Get(i);if(name.Type!=DataType.String) throw new ArgumentException("Ungueltiger erlaubter Monstername.");managedNames.Add(name.String);}
                result.SafeMonsterNames=String.Join(", ",managedNames.ToArray());
            }
            var blockedNames=table.Get("spellBlockedTargets");
            if(!blockedNames.IsNil()) {
                if(blockedNames.Type!=DataType.Table || blockedNames.Table.Length>64) throw new ArgumentException("Zauber-Sperrliste: maximal 64 Namen.");
                var managedNames=new List<string>();for(int i=1;i<=blockedNames.Table.Length;i++) {var name=blockedNames.Table.Get(i);if(name.Type!=DataType.String) throw new ArgumentException("Ungueltiger Name in der Zauber-Sperrliste.");managedNames.Add(name.String);}
                result.SpellBlockedTargets=String.Join(", ",managedNames.ToArray());
            }
            result.DelaySeconds = Number(table, "roundDelayMs", 0) / 1000;
            result.ReturnToStart = Flag(table, "returnToStart", true);
            var healingValue=table.Get("healing");
            if (!healingValue.IsNil()) {
                if (healingValue.Type!=DataType.Table) throw new ArgumentException("Ungueltige Heilungseinstellungen.");
                var heal=healingValue.Table;
                result.HealingEnabled=Flag(heal,"enabled",true); result.HealingKey=Text(heal,"key","2");
                result.HealingPercent=checked((int)Number(heal,"belowPercent",50)); result.HealingSeconds=Number(heal,"cooldownMs",1000)/1000;
                result.HealingMode=Text(heal,"mode","key"); result.HealingManaAbove=checked((int)Number(heal,"manaAbove",200));
                var r=heal.Get("rune");
                if (!r.IsNil()) {
                    if (r.Type!=DataType.Table) throw new ArgumentException("Ungueltige Runenkalibrierung.");
                    result.Rune=new RuneHealingSettings { RuneX=(int)Number(r.Table,"runeX",-1), RuneY=(int)Number(r.Table,"runeY",-1), SelfX=(int)Number(r.Table,"selfX",-1), SelfY=(int)Number(r.Table,"selfY",-1), Width=(int)Number(r.Table,"width",0), Height=(int)Number(r.Table,"height",0),
                        RuneItemId=(int)Number(r.Table,"itemId",0),RuneContainerId=(int)Number(r.Table,"containerId",-1),RuneContainerType=(int)Number(r.Table,"containerType",0),RuneContainerName=Text(r.Table,"containerName",null),RuneSlot=(int)Number(r.Table,"slot",-1),AutoSelf=Flag(r.Table,"autoSelf",false) };
                }
            }
            result.RecoveryPriority=Text(table,"recoveryPriority","heal,health,mana");
            var healthValue=table.Get("healthPotion");
            if(!healthValue.IsNil()) {
                if(healthValue.Type!=DataType.Table)throw new ArgumentException("Invalid health potion settings.");
                result.HealthPotionEnabled=Flag(healthValue.Table,"enabled",false);
                result.HealthPotionKey=Text(healthValue.Table,"key","F4");
                result.HealthPotionBelow=checked((int)Number(healthValue.Table,"belowPercent",60));
                result.HealthPotionSeconds=Number(healthValue.Table,"intervalMs",1000)/1000;
            }
            var potionValue=table.Get("manaPotion");
            if(!potionValue.IsNil()) {
                if(potionValue.Type!=DataType.Table)throw new ArgumentException("Ungueltige Mana-Trank-Einstellungen.");
                result.ManaPotionEnabled=Flag(potionValue.Table,"enabled",false);
                result.ManaPotionKey=Text(potionValue.Table,"key","F3");
                result.ManaPotionBelow=checked((int)Number(potionValue.Table,"belowMana",200));
                result.ManaPotionSeconds=Number(potionValue.Table,"intervalMs",1000)/1000;
            }
            var foodValue=table.Get("food");
            if(!foodValue.IsNil()) {
                if(foodValue.Type!=DataType.Table)throw new ArgumentException("Ungueltige Auto-Food-Einstellungen.");
                result.FoodEnabled=Flag(foodValue.Table,"enabled",false);
                result.FoodName=Text(foodValue.Table,"itemName","brown mushroom");
                result.FoodSeconds=Number(foodValue.Table,"intervalMs",60000)/1000;
                result.FoodFromCorpses=Flag(foodValue.Table,"eatFromCorpses",false);
            }
            var light = table.Get("lightSpell").Table;
            if (light == null) throw new ArgumentException("lightSpell fehlt.");
            result.LightEnabled = Flag(light, "enabled", true); result.LightKey = Text(light, "key", "^");
            result.LightMana = checked((int)Number(light, "mana", 10)); result.LightSeconds = Number(light, "intervalMs", 60000) / 1000; result.LightOnlyWhenNoMonsters = Flag(light, "onlyWhenNoMonsters", false);
            var attacks = table.Get("attackSpells").Table;
            if (attacks == null || attacks.Length > 8) throw new ArgumentException("attackSpells: maximal 8 Eintraege.");
            result.Attacks.Clear();
            for (int i = 1; i <= attacks.Length; i++)
            {
                var t = attacks.Get(i).Table; if (t == null) throw new ArgumentException("Ungueltiger Angriffszauber.");
                var attack=new AttackSpellSettings { Enabled = Flag(t, "enabled", false), Key = Text(t, "key", "F"), Mana = checked((int)Number(t, "mana", 25)), CooldownSeconds = Number(t, "cooldownMs", 1000) / 1000, Range = checked((int)Number(t, "range", 1)), MinTargets = checked((int)Number(t, "minTargets", 1)), HighestHealth=Flag(t,"highestHealth",false), OnlyWhenNoMonsters=Flag(t,"onlyWhenNoMonsters",false) };
                var perSpell=t.Get("blockedTargets");
                if(!perSpell.IsNil()) {
                    if(perSpell.Type!=DataType.Table || perSpell.Table.Length>64) throw new ArgumentException("Zauber-Sperrliste: maximal 64 Namen je Zauber.");
                    var blocked=new List<string>();for(int n=1;n<=perSpell.Table.Length;n++){var entry=perSpell.Table.Get(n);if(entry.Type!=DataType.String)throw new ArgumentException("Ungueltiger Name in der Zauber-Sperrliste.");blocked.Add(entry.String);}
                    attack.BlockedTargets=String.Join(", ",blocked.ToArray());
                } else if(!String.IsNullOrWhiteSpace(result.SpellBlockedTargets)) attack.BlockedTargets=result.SpellBlockedTargets;
                result.Attacks.Add(attack);
            }
            result.Validate(); return result;
        }
        internal static string Key(string key)
        {
            key = (key ?? "").Trim().ToUpperInvariant();
            if (!Regex.IsMatch(key, @"\A(?:[A-Z0-9]|F(?:[1-9]|1[0-2])|\^)\z") || key == "W" || key == "A" || key == "S" || key == "D" || key == "F5" || key == "F6" || key == "F7" || key == "F8" || key == "F9" || key == "F10")
                throw new ArgumentException("Hotkey: Buchstabe, Zahl, F-Taste oder ^; WASD und F5-F10 sind reserviert.");
            Native.ParseKey(key); return key;
        }
        public void Validate()
        {
            if(SkinTargets!=null) {
                var names=SkinTargets.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries);if(names.Length>64) throw new ArgumentException("Skin-Ziele: maximal 64 Namen.");
                foreach(var name in names) if(!Regex.IsMatch(name.Trim(),@"\A[A-Za-z][A-Za-z0-9 -]{0,79}\z")) throw new ArgumentException("Skin-Ziele: Monsternamen durch Kommas trennen.");
            }
            if (KiteDistance<2 || KiteDistance>6) throw new ArgumentException("Kiting-Abstand: 2-6 Felder.");
            if(FocusPursuitMaxNearby<0 || FocusPursuitMaxNearby>20 || FocusPursuitRange<1 || FocusPursuitRange>7) throw new ArgumentException("Zielverfolgung: 0-20 andere Monster in 1-7 Feldern.");
            if(PriorityMinNearby<0 || PriorityMinNearby>FocusPursuitMaxNearby)throw new ArgumentException("Prioritaetsziele: Minimum muss zwischen 0 und dem Maximum anderer Monster liegen.");
            var priorityNames=(PriorityTargetNames ?? "").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries);
            if(priorityNames.Length>64) throw new ArgumentException("Prioritaetsziele: maximal 64 Namen.");
            foreach(var name in priorityNames) if(!Regex.IsMatch(name.Trim(),@"\A[A-Za-z][A-Za-z0-9 -]{0,79}\z")) throw new ArgumentException("Prioritaetsziele: Monsternamen durch Kommas trennen.");
            if (LootDistance<1 || LootDistance>10) throw new ArgumentException("Loot-Reichweite: 1-10 Felder.");
            if (AttackRange<1 || AttackRange>7) throw new ArgumentException("Angriffsreichweite: 1-7 Felder.");
            if (Rounds < 1 || Rounds > 1000 || DelaySeconds < 0 || DelaySeconds > 3600 || (!ReturnToStart && DelaySeconds > 0)) throw new ArgumentException("1-1000 Runden, Pause 0-3600 s; eine Pause braucht Rueckkehr zum Start.");
            if (LightMana < 0 || LightMana > 1000000 || LightSeconds < .25m || LightSeconds > 3600 || Attacks.Count > 8) throw new ArgumentException("Ungueltige Zauberwerte.");
            LightKey = Key(LightKey);
            HealingKey = Key(HealingKey);
            HealthPotionKey=Key(HealthPotionKey);
            if(HealthPotionBelow<1||HealthPotionBelow>100||HealthPotionSeconds<.25m||HealthPotionSeconds>60)throw new ArgumentException("Health potion: HP 1-100%, interval 0.25-60 s.");
            if(Array.IndexOf(RecoveryOrders,RecoveryPriority)<0)throw new ArgumentException("Invalid recovery priority.");
            ManaPotionKey=Key(ManaPotionKey);
            if(ManaPotionBelow<1 || ManaPotionBelow>1000000 || ManaPotionSeconds<.25m || ManaPotionSeconds>60)
                throw new ArgumentException("Mana-Trank: Grenze 1-1000000 Mana, Abstand 0.25-60 s.");
            if (HealingManaAbove<0 || HealingManaAbove>1000000) throw new ArgumentException("Mana-Grenze ungueltig.");
            if (HealingMode!="key" && HealingMode!="rune" && HealingMode!="hybrid") throw new ArgumentException("Heilart muss Taste oder Rune sein.");
            if (Rune!=null) Rune.Validate();
            if (HealingPercent<1 || HealingPercent>100 || HealingSeconds<.25m || HealingSeconds>1.5m) throw new ArgumentException("Heilung: HP 1-100 %, Wiederholung 0.25-1.5 s.");
            FoodName=(FoodName ?? "").Trim();
            if(FoodName.IndexOfAny(new[]{'\'','\\','\r','\n'})>=0)throw new ArgumentException("Auto-Food: ungueltige Zeichen in den Itemnamen.");
            try {FoodController.ParseNames(FoodName);}catch(ArgumentException e){throw new ArgumentException("Auto-Food: "+e.Message);}
            if(FoodSeconds<10 || FoodSeconds>3600)throw new ArgumentException("Auto-Food: Abstand 10-3600 s.");
            foreach (var s in Attacks)
            {
                s.Key = Key(s.Key);
                if (s.Mana < 0 || s.Mana > 1000000 || s.CooldownSeconds < .25m || s.CooldownSeconds > 3600 || s.Range < 1 || s.Range > 7 || s.MinTargets < 1 || s.MinTargets > 64) throw new ArgumentException("Zauber: Mana >= 0, Intervall 0.25-3600 s, Reichweite 1-7, Mindestziele 1-64.");
                var spellBlocked=(s.BlockedTargets ?? "").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries);
                if(spellBlocked.Length>64) throw new ArgumentException("Zauber-Sperrliste: maximal 64 Namen je Zauber.");
                foreach(var name in spellBlocked) if(!Regex.IsMatch(name.Trim(),@"\A[A-Za-z][A-Za-z0-9 -]{0,79}\z")) throw new ArgumentException("Zauber-Sperrliste: Monsternamen durch Kommas trennen.");
            }
            var safeNames=(SafeMonsterNames ?? "").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries);
            if(safeNames.Length>64) throw new ArgumentException("Erlaubte Monster: maximal 64 Namen.");
            foreach(var name in safeNames) if(!Regex.IsMatch(name.Trim(),@"\A[A-Za-z][A-Za-z0-9 -]{0,79}\z")) throw new ArgumentException("Erlaubte Monster: Namen durch Kommas trennen.");
            if(EscapeForeignMonsters && safeNames.Length==0) throw new ArgumentException("Fuer den Fremdmonster-Rueckzug mindestens einen erlaubten Monsternamen eintragen.");
        }
        static string Bool(bool v) { return v ? "true" : "false"; }
        static string Ms(decimal value) { return Decimal.ToInt32(value * 1000).ToString(CultureInfo.InvariantCulture); }
        static string Literal(string value) {
            if(value==null)return null;
            if(value.IndexOfAny(new[]{'\'','\\','\r','\n'})>=0)throw new ArgumentException("Rucksackname enthaelt Zeichen, die nicht sicher im Profil gespeichert werden koennen.");
            return "'"+value+"'";
        }
        public string Write(string source)
        {
            Validate(); if (!Supports(source)) throw new ArgumentException("Hunt.run(profil) fehlt.");
            int start = source.IndexOf(Begin, StringComparison.Ordinal), end = source.IndexOf(End, StringComparison.Ordinal);
            if (start >= 0 || end >= 0)
            {
                Read(source); int after=end+End.Length;
                if (after<source.Length && source[after]=='\r') after++;
                if (after<source.Length && source[after]=='\n') after++;
                source = source.Remove(start, after-start);
            }
            var run = RunCall.Match(source); string name = run.Groups[1].Value;
            var b = new StringBuilder(Begin + "\r\nHunt.configure(" + name + ", {\r\n");
            b.Append("    defensivePositioning = "+Bool(DefensivePositioning)+",\r\n");
            b.Append("    experimentalKiting = "+Bool(ExperimentalKiting)+",\r\n");
            b.Append("    kiteTowardLastWaypoint = "+Bool(KiteTowardLastWaypoint)+",\r\n");
            b.Append("    diagonalWalking = "+Bool(DiagonalWalking)+",\r\n");
            b.Append("    diagonalKiting = "+Bool(DiagonalKiting)+",\r\n");
            b.Append("    focusTarget = "+Bool(FocusTarget)+",\r\n");
            b.Append("    priorityMinNearby = "+PriorityMinNearby+",\r\n");
            b.Append("    focusPursuitMaxNearby = "+FocusPursuitMaxNearby+",\r\n");
            b.Append("    focusPursuitRange = "+FocusPursuitRange+",\r\n");
            var priorityNames=new List<string>();foreach(var priorityName in (PriorityTargetNames ?? "").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)) priorityNames.Add("'"+priorityName.Trim()+"'");
            b.Append("    priorityTargets = {"+String.Join(", ",priorityNames.ToArray())+"},\r\n");
            b.Append("    greetPlayers = "+Bool(GreetPlayers)+",\r\n");
            b.Append("    experimentalAdaptive = "+Bool(ExperimentalAdaptive)+",\r\n");
            b.Append("    skinEnabled = "+Bool(SkinEnabled)+",\r\n");
            if(SkinTargets!=null) {
                var names=new List<string>();foreach(var skinName in SkinTargets.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)) names.Add("'"+skinName.Trim()+"'");
                b.Append("    skinTargets = {"+String.Join(", ",names.ToArray())+"},\r\n");
            }
            b.Append("    kiteDistance = "+KiteDistance+",\r\n");
            b.Append("    lootDistance = "+LootDistance+",\r\n");
            b.Append("    lootBeforeCombat = "+(LootBeforeCombat ? "true" : "false")+",\r\n");
            b.Append("    rightClickLootWhileMoving = "+Bool(RightClickLootWhileMoving)+",\r\n");
            b.Append("    lootBeforeRoute = "+(LootBeforeRoute ? "true" : "false")+",\r\n");
            b.Append("    passableShortcuts = "+Bool(PassableShortcuts)+",\r\n");
            b.Append("    escapeForeignMonsters = "+Bool(EscapeForeignMonsters)+",\r\n");
            b.Append("    escapePortalMonsters = "+Bool(EscapePortalMonsters)+",\r\n");
            var safeNames=new List<string>();foreach(var safeName in (SafeMonsterNames ?? "").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)) safeNames.Add("'"+safeName.Trim()+"'");
            b.Append("    safeMonsterNames = {"+String.Join(", ",safeNames.ToArray())+"},\r\n");
            b.Append("    attackRange = " + AttackRange + ",\r\n");
            b.Append("    rounds = " + Rounds + ", roundDelayMs = " + Ms(DelaySeconds) + ", returnToStart = " + Bool(ReturnToStart) + ",\r\n    attackSpells = {\r\n");
            foreach (var s in Attacks) {
                var blocked=new List<string>();foreach(var blockedName in (s.BlockedTargets ?? "").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)) blocked.Add("'"+blockedName.Trim()+"'");
                b.Append("        {enabled=" + Bool(s.Enabled) + ", key='" + s.Key + "', mana=" + s.Mana + ", cooldownMs=" + Ms(s.CooldownSeconds) + ", range=" + s.Range + ", minTargets=" + s.MinTargets + ", highestHealth="+Bool(s.HighestHealth)+", onlyWhenNoMonsters="+Bool(s.OnlyWhenNoMonsters)+", blockedTargets={"+String.Join(", ",blocked.ToArray())+"}},\r\n");
            }
            b.Append("    },\r\n    lightSpell = {enabled=" + Bool(LightEnabled) + ", key='" + LightKey + "', mana=" + LightMana + ", intervalMs=" + Ms(LightSeconds) + ", onlyWhenNoMonsters=" + Bool(LightOnlyWhenNoMonsters) + "},\r\n");
            b.Append("    healing = {enabled=" + Bool(HealingEnabled) + ", mode='" + HealingMode + "', key='" + HealingKey + "', belowPercent=" + HealingPercent + ", cooldownMs=" + Ms(HealingSeconds));
            b.Append(", manaAbove="+HealingManaAbove);
            if (Rune!=null) {
                b.Append(", rune={runeX="+Rune.RuneX+", runeY="+Rune.RuneY+", selfX="+Rune.SelfX+", selfY="+Rune.SelfY+", width="+Rune.Width+", height="+Rune.Height);
                if(Rune.Dynamic)b.Append(", itemId="+Rune.RuneItemId+", containerId="+Rune.RuneContainerId+", containerType="+Rune.RuneContainerType+", containerName="+Literal(Rune.RuneContainerName)+", slot="+Rune.RuneSlot+", autoSelf="+Bool(Rune.AutoSelf));
                b.Append("}");
            }
            b.Append("},\r\n");
            b.Append("    healthPotion = {enabled="+Bool(HealthPotionEnabled)+", key='"+HealthPotionKey+"', belowPercent="+HealthPotionBelow+", intervalMs="+Ms(HealthPotionSeconds)+"},\r\n");
            b.Append("    recoveryPriority = '"+RecoveryPriority+"',\r\n");
            b.Append("    manaPotion = {enabled="+Bool(ManaPotionEnabled)+", key='"+ManaPotionKey+"', belowMana="+ManaPotionBelow+", intervalMs="+Ms(ManaPotionSeconds)+"},\r\n");
            b.Append("    food = {enabled="+Bool(FoodEnabled)+", itemName="+Literal(FoodName)+", intervalMs="+Ms(FoodSeconds)+", eatFromCorpses="+Bool(FoodFromCorpses)+"}\r\n") ;
            b.Append("})\r\n" + End + "\r\n");
            string result = source.Insert(run.Index, b.ToString());
            if (result.Length > 65536) throw new ArgumentException("Skript maximal 64 KiB.");
            return result;
        }
    }
    public sealed class HuntSettingsPanel : UserControl
    {
        readonly Button runeCapture=new Button {Text="Record rune (F10)",AutoSize=true};
        string runeCaptureShortcut="F10";
        public string RuneCaptureShortcut { set { runeCaptureShortcut=value;runeCapture.Text="Record rune ("+value+")"; } }
        readonly Func<string> source;
        readonly Action<string> update, log;
        readonly NumericUpDown rounds = Numeric(1,1000,1,0), delay = Numeric(0,3600,0,2), lightMana = Numeric(0,1000000,10,0), lightSeconds = Numeric(.25m,3600,60,2);
        readonly CheckBox returnStart = new CheckBox { Text="Zum ersten Wegpunkt zurueckkehren", AutoSize=true, Checked=true };
        readonly CheckBox lightEnabled = new CheckBox { Text="Licht aktiv", AutoSize=true, Checked=true };
        readonly CheckBox lightOnlyWhenNoMonsters = new CheckBox { Text="Nur ohne sichtbare Monster", AutoSize=true };
        readonly TextBox lightKey = new TextBox { Text="^", Width=65 };
        readonly CheckBox healingEnabled = new CheckBox { Text="Heilung aktiv", AutoSize=true, Checked=true };
        readonly NumericUpDown kiteDistance=Numeric(2,6,3,0);
        readonly NumericUpDown priorityMinNearby=Numeric(0,20,0,0);
        readonly NumericUpDown focusPursuitMaxNearby=Numeric(0,20,0,0),focusPursuitRange=Numeric(1,7,3,0);
        readonly TextBox priorityTargetNames=new TextBox {Width=430};
        readonly NumericUpDown lootDistance=Numeric(1,10,3,0);
        readonly CheckBox lootBeforeCombat=new CheckBox {Text="Loot killed mobs before selecting the next target",AutoSize=true};
        readonly CheckBox movingRightClickLoot=new CheckBox {Text="Rechtsklick-Loot beim Laufen (experimentell, nur Gold)",AutoSize=true};
        readonly CheckBox lootBeforeRoute=new CheckBox { Text="Erreichbare Leichen zuerst looten; blockierte spaeter", AutoSize=true };
        readonly CheckBox passableShortcuts=new CheckBox { Text="Begehbare Bodenobjekte nutzen, wenn der Weg dadurch kuerzer ist", AutoSize=true, Checked=true };
        readonly CheckBox escapeForeignMonsters=new CheckBox { Text="Bei fremdem Monster zum ersten Wegpunkt zurueckziehen", AutoSize=true };
        readonly CheckBox escapePortalMonsters=new CheckBox { Text="Bei Nightmare-Portal oder seinen Gefahrenfeldern sofort zurueckziehen", AutoSize=true };
        readonly TextBox safeMonsterNames=new TextBox {Width=430};
        readonly TextBox skinTargets=new TextBox {Width=640};
        readonly CheckBox skinEnabled=new CheckBox { Text="Skinnen aktiv", AutoSize=true };
        readonly CheckBox focusTarget = new CheckBox { Text="Aktuelles Ziel festhalten und fliehendes Ziel verfolgen", AutoSize=true };
        readonly CheckBox greetPlayers = new CheckBox { Text="Andere Spieler einmal taeglich mit 'oi' begruessen (nach 3 s Sichtkontakt)", AutoSize=true };
        readonly CheckBox diagonalWalking = new CheckBox { Text="Diagonal laufen, wenn der Gesamtweg dadurch kuerzer wird", AutoSize=true, Checked=true };
        readonly CheckBox diagonalKiting = new CheckBox { Text="Diagonales Kiten / seitliche Kampfpositionen", AutoSize=true };
        readonly CheckBox kiteTowardLastWaypoint = new CheckBox { Text="Zum letzten Wegpunkt kiten", AutoSize=true };
        readonly CheckBox defensivePositioning=new CheckBox {Text="Defensive positioning: use walls / chokepoints",AutoSize=true};
        readonly CheckBox experimentalKiting = new CheckBox { Text="Experimentell: Kiting + Zielwahl", AutoSize=true };
        readonly CheckBox experimentalAdaptive = new CheckBox { Text="Experimentell: Lernendes Hunting", AutoSize=true };
        readonly TextBox healingKey = new TextBox { Text="2", Width=65 };
        readonly NumericUpDown healingPercent=Numeric(1,100,50,0), healingSeconds=Numeric(.25m,1.5m,1,2);
        readonly NumericUpDown healingManaAbove=Numeric(0,1000000,200,0);
        readonly CheckBox healthPotionEnabled=new CheckBox {Text="Healing potion",AutoSize=true};
        readonly TextBox healthPotionKey=new TextBox {Text="F4",Width=65};
        readonly NumericUpDown healthPotionBelow=Numeric(1,100,60,0),healthPotionSeconds=Numeric(.25m,60,1,2);
        readonly ComboBox recoveryPriority=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=340};
        readonly CheckBox manaPotionEnabled=new CheckBox {Text="Mana-Trank automatisch",AutoSize=true};
        readonly TextBox manaPotionKey=new TextBox {Text="F3",Width=65};
        readonly NumericUpDown manaPotionBelow=Numeric(1,1000000,200,0), manaPotionSeconds=Numeric(.25m,60,1,2);
        readonly CheckBox foodEnabled=new CheckBox {Text="Food automatisch essen",AutoSize=true};
        readonly CheckBox foodFromCorpses=new CheckBox {Text="Direkt aus Leichen",AutoSize=true};
        readonly TextBox foodName=new TextBox {Text="brown mushroom",Width=190};
        readonly NumericUpDown foodSeconds=Numeric(10,3600,60,0);
        readonly NumericUpDown attackRange=Numeric(1,7,1,0);
        readonly ComboBox healingMode=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList, Width=135 };
        readonly Label runeStatus=new Label { AutoSize=true, Padding=new Padding(0,6,0,0) };
        RuneHealingSettings rune;
        readonly DataGridView spells = new DataGridView();
        readonly Label message = new Label { AutoSize=true, MaximumSize=new Size(930,0) };
        readonly TabControl sections=new AccentTabControl {Dock=DockStyle.Fill};
        readonly ToolTip tips=new ToolTip {AutoPopDelay=12000,InitialDelay=350,ReshowDelay=100};
        BindingList<AttackSpellSettings> attacks;
        bool syncing, available; Control quickSettings;
        bool unrestrictedSkin;
        static NumericUpDown Numeric(decimal min, decimal max, decimal value, int digits)
        { return new NumericUpDown { Minimum=min, Maximum=max, Value=value, DecimalPlaces=digits, Increment=digits==0 ? 1 : .25m, Width=90 }; }
        static void Labelled(FlowLayoutPanel row, string label, Control control)
        { row.Controls.Add(new Label { Text=label, AutoSize=true, Padding=new Padding(0,5,0,0) }); row.Controls.Add(control); }
        static FlowLayoutPanel SettingsPage()
        { return new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(6)}; }
        public HuntSettingsPanel(Func<string> source, Action<string> update, Action<string> log, Action resetLearning=null)
        {
            this.source=source; this.update=update; this.log=log; Dock=DockStyle.Fill; Padding=new Padding(4);
            var shell=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=2};shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));shell.RowStyles.Add(new RowStyle(SizeType.Absolute,34));Controls.Add(shell);shell.Controls.Add(sections);
            message.Dock=DockStyle.Fill;message.Padding=new Padding(4,5,0,0);shell.Controls.Add(message);
            var general=SettingsPage();var combat=SettingsPage();var lootPage=SettingsPage();var safety=SettingsPage();var supply=SettingsPage();
            var generalTab=new TabPage("Allgemein");generalTab.Controls.Add(general);var combatTab=new TabPage("Kampf");combatTab.Controls.Add(combat);var lootTab=new TabPage("Loot / Skin");lootTab.Controls.Add(lootPage);var safetyTab=new TabPage("Schutz");safetyTab.Controls.Add(safety);var supplyTab=new TabPage("Versorgung");supplyTab.Controls.Add(supply);var spellTab=new TabPage("Zauber");
            sections.TabPages.AddRange(new[]{generalTab,combatTab,lootTab,safetyTab,supplyTab,spellTab});
            var route=new FlowLayoutPanel { AutoSize=true };Labelled(route,"Runden:",rounds); Labelled(route,"Pause (s):",delay); route.Controls.Add(returnStart);general.Controls.Add(route);
            general.Controls.Add(diagonalWalking);general.Controls.Add(greetPlayers);
            tips.SetToolTip(diagonalWalking,"Route, Zielverfolgung und Leichenwege nutzen Diagonalen nur bei einer kuerzeren Verbindung.");
            var adaptiveRow=new FlowLayoutPanel { AutoSize=true };adaptiveRow.Controls.Add(experimentalAdaptive);
            var reset=new Button { Text="Alle Lerndaten zuruecksetzen",AutoSize=true,Enabled=resetLearning!=null };
            reset.Click+=delegate { try { if(resetLearning!=null) resetLearning(); } catch(Exception e) { log("Lerndaten: "+e.Message); } };
            adaptiveRow.Controls.Add(reset);general.Controls.Add(adaptiveRow);
            experimentalAdaptive.CheckedChanged+=delegate { TryCommit(); };
            var kiteRow=new FlowLayoutPanel {AutoSize=true};kiteRow.Controls.Add(experimentalKiting);kiteRow.Controls.Add(diagonalKiting);kiteRow.Controls.Add(kiteTowardLastWaypoint);Labelled(kiteRow,"Abstand:",kiteDistance);combat.Controls.Add(kiteRow);combat.Controls.Add(defensivePositioning);
            var priorityRow=new FlowLayoutPanel {AutoSize=true};Labelled(priorityRow,"Prioritaetsziele:",priorityTargetNames);Labelled(priorityRow,"andere Monster min.:",priorityMinNearby);combat.Controls.Add(priorityRow);
            var focusRow=new FlowLayoutPanel {AutoSize=true};focusRow.Controls.Add(focusTarget);Labelled(focusRow,"andere Monster max.:",focusPursuitMaxNearby);Labelled(focusRow,"Radius:",focusPursuitRange);combat.Controls.Add(focusRow);
            tips.SetToolTip(priorityTargetNames,"Kommagetrennte Monsternamen, die vor anderen Jagdzielen ausgewaehlt und verfolgt werden, solange der eingestellte Gruppendruck erlaubt ist.");
            tips.SetToolTip(priorityMinNearby,"Minimum anderer lebender Monster im Radius um deinen Charakter. Das Prioritaetsziel selbst zaehlt nicht. 0 = keine Mindestanzahl. Maximum und Radius stehen darunter.");
            tips.SetToolTip(focusTarget,"Das festgehaltene fliehende Ziel bleibt bevorzugt, solange der eingestellte Gruppendruck nicht ueberschritten wird.");
            skinEnabled.CheckedChanged+=delegate { TryCommit(); };lootPage.Controls.Add(skinEnabled);
            var skinRow=new FlowLayoutPanel {AutoSize=true};Labelled(skinRow,"Skin-Monster:",skinTargets);lootPage.Controls.Add(skinRow);skinTargets.Validated+=delegate {TryCommit();};
            var lootRow=new FlowLayoutPanel {AutoSize=true};Labelled(lootRow,"Reichweite:",lootDistance);lootPage.Controls.Add(lootRow);lootPage.Controls.Add(lootBeforeRoute);lootPage.Controls.Add(lootBeforeCombat);lootPage.Controls.Add(movingRightClickLoot);lootPage.Controls.Add(passableShortcuts);
            movingRightClickLoot.CheckedChanged+=delegate{TryCommit();};
            tips.SetToolTip(movingRightClickLoot,"Nur einfacher Rechtsklick-Loot beim Laufen. Item-Transfers, Leichen verschieben und Skinning warten weiterhin auf Stillstand. Unsichere Klicks werden auf einen spaeteren sicheren Vorbeigang verschoben.");
            lootDistance.ValueChanged+=delegate { TryCommit(); };lootBeforeRoute.CheckedChanged+=delegate { TryCommit(); };lootBeforeCombat.CheckedChanged+=delegate {TryCommit();};passableShortcuts.CheckedChanged+=delegate { TryCommit(); };
            safety.Controls.Add(escapePortalMonsters);var escapeRow=new FlowLayoutPanel {AutoSize=true};escapeRow.Controls.Add(escapeForeignMonsters);Labelled(escapeRow,"Erlaubte Namen:",safeMonsterNames);safety.Controls.Add(escapeRow);
            tips.SetToolTip(escapePortalMonsters,"Portal-Monster und bestaetigte Gefahrenfelder loesen sofort den sicheren Rueckzug aus.");
            escapePortalMonsters.CheckedChanged+=delegate {TryCommit();};escapeForeignMonsters.CheckedChanged+=delegate {safeMonsterNames.Enabled=escapeForeignMonsters.Checked;TryCommit();};safeMonsterNames.Validated+=delegate {TryCommit();};
            defensivePositioning.CheckedChanged+=delegate{TryCommit();};
            experimentalKiting.CheckedChanged+=delegate {diagonalKiting.Enabled=kiteTowardLastWaypoint.Enabled=experimentalKiting.Checked;TryCommit();};kiteTowardLastWaypoint.CheckedChanged+=delegate {TryCommit();};diagonalKiting.CheckedChanged+=delegate {TryCommit();};kiteDistance.ValueChanged+=delegate { TryCommit(); };
            focusTarget.CheckedChanged+=delegate {focusPursuitMaxNearby.Enabled=focusPursuitRange.Enabled=focusTarget.Checked || !String.IsNullOrWhiteSpace(priorityTargetNames.Text);TryCommit();};
            priorityTargetNames.Validated+=delegate {focusPursuitMaxNearby.Enabled=focusPursuitRange.Enabled=focusTarget.Checked || !String.IsNullOrWhiteSpace(priorityTargetNames.Text);TryCommit();};greetPlayers.CheckedChanged+=delegate { TryCommit(); };diagonalWalking.CheckedChanged+=delegate { TryCommit(); };
            var heal=new FlowLayoutPanel {AutoSize=true};
            healingMode.Items.AddRange(new object[] { "Taste direkt", "Rune (Klicks)", "Mana / Rune" }); healingMode.SelectedIndex=0;
            heal.Controls.Add(healingEnabled);heal.Controls.Add(healingMode);Labelled(heal,"Taste:",healingKey);Labelled(heal,"HP unter:",healingPercent);Labelled(heal,"Abstand:",healingSeconds);supply.Controls.Add(heal);
            var runeRow=new FlowLayoutPanel {AutoSize=true};
            runeCapture.Click+=delegate { log("Open the rune backpack in the selected game, hover the rune and press "+runeCaptureShortcut+". Stand still, then save."); };
            Labelled(runeRow,"Heiltaste ab Mana:",healingManaAbove);runeRow.Controls.Add(runeCapture);runeRow.Controls.Add(runeStatus);supply.Controls.Add(runeRow);
            var healthRow=new FlowLayoutPanel {AutoSize=true};healthRow.Controls.Add(healthPotionEnabled);Labelled(healthRow,"Key:",healthPotionKey);Labelled(healthRow,"HP below %:",healthPotionBelow);Labelled(healthRow,"Interval (s):",healthPotionSeconds);supply.Controls.Add(healthRow);
            recoveryPriority.Items.AddRange(new object[]{"Spell/rune first","Healing potion first"});recoveryPriority.SelectedIndex=0;
            var recoveryRow=new FlowLayoutPanel {AutoSize=true};Labelled(recoveryRow,"Healing priority:",recoveryPriority);supply.Controls.Add(recoveryRow);
            tips.SetToolTip(recoveryPriority,"Preferred healing method when both are due. Mana potions stay lower priority. Health and mana potions share a cooldown.");
            var potionRow=new FlowLayoutPanel {AutoSize=true};potionRow.Controls.Add(manaPotionEnabled);Labelled(potionRow,"Taste:",manaPotionKey);Labelled(potionRow,"Mana unter:",manaPotionBelow);Labelled(potionRow,"Abstand:",manaPotionSeconds);supply.Controls.Add(potionRow);
            var foodRow=new FlowLayoutPanel {AutoSize=true};foodRow.Controls.Add(foodEnabled);foodRow.Controls.Add(foodFromCorpses);Labelled(foodRow,"Items:",foodName);Labelled(foodRow,"Abstand:",foodSeconds);supply.Controls.Add(foodRow);
            tips.SetToolTip(foodFromCorpses,"Food im sichtbaren Leichenfenster direkt essen. Item-Loot muss eingerichtet und aktiv sein.");
            spells.AutoGenerateColumns=false; spells.AllowUserToAddRows=false; spells.AllowUserToDeleteRows=false; spells.RowHeadersVisible=false;
            spells.Dock=DockStyle.Fill; spells.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
            spells.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName="Enabled", HeaderText="Aktiv", FillWeight=55 });
            foreach (var pair in new[] { new[]{"Key","Taste"}, new[]{"Mana","Mana mindestens"}, new[]{"CooldownSeconds","Cooldown (s)"}, new[]{"Range","Reichweite"}, new[]{"MinTargets","Mindestziele"} })
                spells.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName=pair[0], HeaderText=pair[1] });
            spells.Columns.Add(new DataGridViewCheckBoxColumn {DataPropertyName="HighestHealth",HeaderText="Hoechste HP (%)",FillWeight=110,ToolTipText="Fuer diesen Zauber das erlaubte Monster mit den hoechsten verbleibenden HP in Prozent innerhalb der Zauberreichweite auswaehlen. Nach dem Zauber bleibt dieses Monster das Angriffsziel, auch bei aktivem Zielfokus."});
            spells.Columns.Add(new DataGridViewCheckBoxColumn {DataPropertyName="OnlyWhenNoMonsters",HeaderText="Nur ohne sichtbare Monster",FillWeight=135,ToolTipText="Diesen Zauber nur in ruhigen Situationen verwenden. Bei sichtbaren lebenden Monstern wird er uebersprungen; ohne Monster darf er auch ohne Ziel wirken."});
            spells.Columns.Add(new DataGridViewTextBoxColumn {DataPropertyName="BlockedTargets",HeaderText="Nicht gegen Monster",FillWeight=165,ToolTipText="Kommagetrennte Monsternamen, gegen die genau dieser Angriffszauber nicht eingesetzt wird."});
            spells.CellEndEdit += delegate { TryCommit(); };
            spells.CurrentCellDirtyStateChanged += delegate { if (spells.IsCurrentCellDirty && spells.CurrentCell is DataGridViewCheckBoxCell) spells.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            spells.CellValueChanged += delegate { if (!syncing && spells.CurrentCell is DataGridViewCheckBoxCell) TryCommit(); };
            spells.DataError += delegate(object sender, DataGridViewDataErrorEventArgs e) { e.ThrowException=false; message.Text="Bitte gueltige Zahlen eingeben."; };
            var spellLayout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(4)};spellLayout.RowStyles.Add(new RowStyle(SizeType.Percent,100));spellLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));spellLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));spellTab.Controls.Add(spellLayout);spellLayout.Controls.Add(spells);
            var buttons=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false};
            Labelled(buttons,"Waffenreichweite (Felder):",attackRange);
            var add=new Button { Text="+ Zauber", AutoSize=true }; add.Click += delegate { if (attacks!=null && attacks.Count<8) { attacks.Add(new AttackSpellSettings()); TryCommit(); } }; buttons.Controls.Add(add);
            var remove=new Button { Text="Entfernen", AutoSize=true }; remove.Click += delegate { if (spells.CurrentRow!=null) { attacks.RemoveAt(spells.CurrentRow.Index); TryCommit(); } }; buttons.Controls.Add(remove);spellLayout.Controls.Add(buttons);
            var light=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false};light.Controls.Add(lightEnabled);light.Controls.Add(lightOnlyWhenNoMonsters);Labelled(light,"Taste:",lightKey);Labelled(light,"Mana:",lightMana);Labelled(light,"Alle (s):",lightSeconds);spellLayout.Controls.Add(light);
            rounds.ValueChanged += delegate { if (!syncing && rounds.Value>1) returnStart.Checked=true; TryCommit(); };
            delay.ValueChanged += delegate { if (!syncing && delay.Value>0) returnStart.Checked=true; TryCommit(); };
            foreach (var n in new[]{healthPotionBelow,healthPotionSeconds,lightMana,lightSeconds,healingPercent,healingSeconds,attackRange,healingManaAbove,foodSeconds,manaPotionBelow,manaPotionSeconds,priorityMinNearby,focusPursuitMaxNearby,focusPursuitRange}) n.ValueChanged += delegate { TryCommit(); };
            healthPotionEnabled.CheckedChanged+=delegate{healthPotionKey.Enabled=healthPotionBelow.Enabled=healthPotionSeconds.Enabled=healthPotionEnabled.Checked;TryCommit();};healthPotionKey.Validated+=delegate{TryCommit();};recoveryPriority.SelectedIndexChanged+=delegate{TryCommit();};
            manaPotionEnabled.CheckedChanged+=delegate {manaPotionKey.Enabled=manaPotionBelow.Enabled=manaPotionSeconds.Enabled=manaPotionEnabled.Checked;TryCommit();};manaPotionKey.Validated+=delegate {TryCommit();};
            foodEnabled.CheckedChanged+=delegate {foodName.Enabled=foodSeconds.Enabled=foodFromCorpses.Enabled=foodEnabled.Checked;TryCommit();};foodFromCorpses.CheckedChanged+=delegate{TryCommit();};foodName.Validated+=delegate {TryCommit();};
            healingEnabled.CheckedChanged += delegate { TryCommit(); }; healingKey.Validated += delegate { TryCommit(); };
            healingMode.SelectedIndexChanged+=delegate { healingKey.Enabled=healingMode.SelectedIndex!=1; TryCommit(); };
            returnStart.CheckedChanged += delegate { TryCommit(); }; lightEnabled.CheckedChanged += delegate { TryCommit(); }; lightOnlyWhenNoMonsters.CheckedChanged += delegate { TryCommit(); }; lightKey.Validated += delegate { TryCommit(); };
        }
        static Control QuickField(Control root,Control original){if(root.Tag==original)return root;foreach(Control child in root.Controls){var found=QuickField(child,original);if(found!=null)return found;}return null;}
        internal static void QuickSettingsTest(string root){
            string text=System.IO.File.ReadAllText(System.IO.Path.Combine(root,"scripts","minotaur-world.lua"));int writes=0;
            using(var settings=new HuntSettingsPanel(delegate{return text;},delegate(string next){text=next;writes++;},delegate{},delegate{}))using(var quick=settings.CreateQuickSettings()){
                settings.Reload(text);if(writes!=0||!quick.Enabled)throw new Exception("Quick settings reload must be read only and enable supported profiles.");
                var hp=(NumericUpDown)QuickField(quick,settings.healingPercent);hp.Value=61;if(HuntSettings.Read(text).HealingPercent!=61)throw new Exception("Quick HP edit was not committed.");
                var skin=(CheckBox)QuickField(quick,settings.skinEnabled);skin.Checked=!skin.Checked;if(HuntSettings.Read(text).SkinEnabled!=skin.Checked)throw new Exception("Quick skin toggle was not committed.");
                var changed=HuntSettings.Read(text);changed.HealingPercent=47;changed.SkinEnabled=!skin.Checked;text=changed.Write(text);int before=writes;settings.Reload(text);
                if(hp.Value!=47||skin.Checked!=changed.SkinEnabled||writes!=before)throw new Exception("Profile reload must synchronize quick settings without rewriting the profile.");
                settings.defensivePositioning.Checked=true;if(!HuntSettings.Read(text).DefensivePositioning)throw new Exception("Defensive positioning setting must persist.");
                settings.healthPotionEnabled.Checked=true;settings.healthPotionBelow.Value=64;settings.recoveryPriority.SelectedIndex=1;
                var healthEdited=HuntSettings.Read(text);
                if(!healthEdited.HealthPotionEnabled||healthEdited.HealthPotionBelow!=64||healthEdited.RecoveryPriority!="health,heal,mana")throw new Exception("Healing potion controls must persist priority and threshold.");
                before=writes;settings.Reload(text);if(writes!=before||settings.recoveryPriority.SelectedIndex!=1)throw new Exception("Healing potion reload must preserve settings without writes.");
                settings.Enabled=false;if(quick.Enabled)throw new Exception("Busy settings must disable quick edits.");settings.Enabled=true;
                settings.Reload("print('unsupported')");if(quick.Enabled)throw new Exception("Unsupported scripts must disable quick settings.");
            }
            Console.WriteLine("PASS: quick settings commit changes, follow profile reload without feedback, and lock for busy/unsupported profiles");
        }
        public Control CreateQuickSettings() {
            var grid=new TableLayoutPanel {AutoSize=true,ColumnCount=2,RowCount=2,Width=570,Margin=Padding.Empty};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,280));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,280));
            var heal=QuickGroup("Healing",grid,0,0);var row=QuickRow(heal);QuickToggle(row,"Enabled",healingEnabled);QuickNumber(row,"HP %",healingPercent,45);QuickChoice(heal,"Mode",healingMode);
            var combat=QuickGroup("Combat / loot",grid,1,0);QuickNumber(combat,"Attack range",attackRange);row=QuickRow(combat);QuickToggle(row,"Skin corpses",skinEnabled);QuickToggle(row,"Hold target",focusTarget);
            var supplies=QuickGroup("Supplies",grid,0,1);row=QuickRow(supplies);QuickToggle(row,"Mana potion",manaPotionEnabled);QuickNumber(row,"Below",manaPotionBelow,40);QuickToggle(supplies,"Eat food",foodEnabled);
            var walking=QuickGroup("Walking",grid,1,1);row=QuickRow(walking);QuickToggle(row,"Diagonal",diagonalWalking);QuickToggle(row,"Return to start",returnStart);QuickNumber(walking,"Rounds",rounds);
            quickSettings=grid;EnabledChanged+=delegate{grid.Enabled=Enabled&&available;};grid.Enabled=Enabled&&available;
            return grid;
        }
        static FlowLayoutPanel QuickRow(Control parent){var row=new FlowLayoutPanel {AutoSize=true,WrapContents=false,Margin=Padding.Empty};parent.Controls.Add(row);return row;}
        static FlowLayoutPanel QuickGroup(string title,TableLayoutPanel grid,int x,int y){var group=new GroupBox {Text=title,Dock=DockStyle.Fill,AutoSize=true,Padding=new Padding(6,15,6,2),Margin=new Padding(1)};var body=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=Padding.Empty};group.Controls.Add(body);grid.Controls.Add(group,x,y);return body;}
        void QuickToggle(Control parent,string text,CheckBox original){var field=new CheckBox {Text=text,Tag=original,AutoSize=true,Checked=original.Checked,Margin=new Padding(0,2,0,2)};field.CheckedChanged+=delegate{if(!syncing&&original.Checked!=field.Checked)original.Checked=field.Checked;};original.CheckedChanged+=delegate{field.Checked=original.Checked;};parent.Controls.Add(field);}
        void QuickNumber(Control parent,string text,NumericUpDown original,int labelWidth=105){var row=new FlowLayoutPanel {AutoSize=true,WrapContents=false,Margin=Padding.Empty};row.Controls.Add(new Label {Text=text,AutoSize=false,Width=labelWidth,Height=23,Padding=new Padding(0,4,0,0)});var field=new NumericUpDown {Tag=original,Width=66,Minimum=original.Minimum,Maximum=original.Maximum,DecimalPlaces=original.DecimalPlaces,Increment=original.Increment,Value=original.Value};field.ValueChanged+=delegate{if(!syncing&&original.Value!=field.Value)original.Value=field.Value;};original.ValueChanged+=delegate{field.Value=original.Value;};row.Controls.Add(field);parent.Controls.Add(row);}
        void QuickChoice(Control parent,string text,ComboBox original){var row=new FlowLayoutPanel {AutoSize=true,WrapContents=false,Margin=Padding.Empty};row.Controls.Add(new Label {Text=text,Width=65,Height=23,Padding=new Padding(0,4,0,0)});var field=new ComboBox {Width=130,DropDownStyle=ComboBoxStyle.DropDownList};foreach(var item in original.Items)field.Items.Add(item);field.SelectedIndex=original.SelectedIndex;field.SelectedIndexChanged+=delegate{if(!syncing&&original.SelectedIndex!=field.SelectedIndex)original.SelectedIndex=field.SelectedIndex;};original.SelectedIndexChanged+=delegate{field.SelectedIndex=original.SelectedIndex;};row.Controls.Add(field);parent.Controls.Add(row);}

        public void Reload(string text)
        {
            if (syncing) return; syncing=true;
            try
            {
                var s=HuntSettings.Read(text); rounds.Value=s.Rounds; delay.Value=s.DelaySeconds; returnStart.Checked=s.ReturnToStart;
                focusTarget.Checked=s.FocusTarget;priorityTargetNames.Text=s.PriorityTargetNames ?? "";priorityMinNearby.Value=s.PriorityMinNearby;focusPursuitMaxNearby.Value=s.FocusPursuitMaxNearby;focusPursuitRange.Value=s.FocusPursuitRange;focusPursuitMaxNearby.Enabled=focusPursuitRange.Enabled=s.FocusTarget || !String.IsNullOrWhiteSpace(s.PriorityTargetNames); greetPlayers.Checked=s.GreetPlayers; diagonalWalking.Checked=s.DiagonalWalking; diagonalKiting.Checked=s.DiagonalKiting; kiteTowardLastWaypoint.Checked=s.KiteTowardLastWaypoint; experimentalAdaptive.Checked=s.ExperimentalAdaptive; experimentalKiting.Checked=s.ExperimentalKiting;defensivePositioning.Checked=s.DefensivePositioning; diagonalKiting.Enabled=kiteTowardLastWaypoint.Enabled=s.ExperimentalKiting; kiteDistance.Value=s.KiteDistance; skinEnabled.Checked=s.SkinEnabled; unrestrictedSkin=s.SkinTargets==null;skinTargets.Text=s.SkinTargets ?? "";
                attackRange.Value=s.AttackRange;
                lootDistance.Value=s.LootDistance;
                lootBeforeRoute.Checked=s.LootBeforeRoute;lootBeforeCombat.Checked=s.LootBeforeCombat;
                movingRightClickLoot.Checked=s.RightClickLootWhileMoving;
                passableShortcuts.Checked=s.PassableShortcuts;
                escapePortalMonsters.Checked=s.EscapePortalMonsters;escapeForeignMonsters.Checked=s.EscapeForeignMonsters;safeMonsterNames.Text=s.SafeMonsterNames ?? "";safeMonsterNames.Enabled=s.EscapeForeignMonsters;
                lightEnabled.Checked=s.LightEnabled; lightOnlyWhenNoMonsters.Checked=s.LightOnlyWhenNoMonsters; lightKey.Text=s.LightKey; lightMana.Value=s.LightMana; lightSeconds.Value=s.LightSeconds;
                healingEnabled.Checked=s.HealingEnabled; healingKey.Text=s.HealingKey; healingPercent.Value=s.HealingPercent; healingSeconds.Value=s.HealingSeconds;
                healingMode.SelectedIndex=s.HealingMode=="hybrid" ? 2 : s.HealingMode=="rune" ? 1 : 0; healingKey.Enabled=healingMode.SelectedIndex!=1; rune=s.Rune; healingManaAbove.Value=s.HealingManaAbove;
                healthPotionEnabled.Checked=s.HealthPotionEnabled;healthPotionKey.Text=s.HealthPotionKey;healthPotionBelow.Value=s.HealthPotionBelow;healthPotionSeconds.Value=s.HealthPotionSeconds;healthPotionKey.Enabled=healthPotionBelow.Enabled=healthPotionSeconds.Enabled=s.HealthPotionEnabled;recoveryPriority.SelectedIndex=Array.IndexOf(HuntSettings.RecoveryOrders,s.RecoveryPriority);
                manaPotionEnabled.Checked=s.ManaPotionEnabled;manaPotionKey.Text=s.ManaPotionKey;manaPotionBelow.Value=s.ManaPotionBelow;manaPotionSeconds.Value=s.ManaPotionSeconds;manaPotionKey.Enabled=manaPotionBelow.Enabled=manaPotionSeconds.Enabled=s.ManaPotionEnabled;
                foodEnabled.Checked=s.FoodEnabled;foodFromCorpses.Checked=s.FoodFromCorpses;foodName.Text=s.FoodName;foodSeconds.Value=s.FoodSeconds;foodName.Enabled=foodSeconds.Enabled=foodFromCorpses.Enabled=s.FoodEnabled;
                runeStatus.Text=rune==null ? "Noch keine Rune kalibriert." : rune.Dynamic ? "Rune: Item "+rune.RuneItemId+" in "+rune.RuneContainerName+", Platz "+(rune.RuneSlot+1)+" (automatisch verfolgt)" : "Rune ("+rune.RuneX+","+rune.RuneY+") -> Charakter ("+rune.SelfX+","+rune.SelfY+")";
                attacks=new BindingList<AttackSpellSettings>(s.Attacks); spells.DataSource=attacks; available=true;if(quickSettings!=null)quickSettings.Enabled=Enabled;
                message.Text="Diese Jagd-Einstellungen bleiben beim Oeffnen und Speichern anderer Hunt-Routen erhalten. Entwurf automatisch gesichert; F5-F10 und WASD sind reserviert.";
            }
            catch (Exception e) { available=false;if(quickSettings!=null)quickSettings.Enabled=false; message.Text=e.Message; }
            finally { syncing=false; }
        }
        internal void ShowManaPotionForSmokeTest() {sections.SelectedIndex=4;}
        internal void ShowSpellOptionsForSmokeTest() {sections.SelectedIndex=5;}
        void TryCommit() { if (syncing || !available) return; try { Commit(); } catch (Exception e) { message.Text=e.Message; log(e.Message); } }
        public void Commit()
        {
            if (syncing || !HuntSettings.Supports(source())) return;
            if (!available) throw new InvalidOperationException(message.Text);
            syncing=true;
            try
            {
                if (!spells.EndEdit()) throw new InvalidOperationException("Zauber-Tabellenwert zuerst korrigieren.");
                var settings=new HuntSettings { Rounds=(int)rounds.Value, DelaySeconds=delay.Value, ReturnToStart=returnStart.Checked, LightEnabled=lightEnabled.Checked, LightOnlyWhenNoMonsters=lightOnlyWhenNoMonsters.Checked, LightKey=lightKey.Text, LightMana=(int)lightMana.Value, LightSeconds=lightSeconds.Value, Attacks=new List<AttackSpellSettings>(attacks) };
                settings.HealingEnabled=healingEnabled.Checked; settings.HealingKey=healingKey.Text; settings.HealingPercent=(int)healingPercent.Value; settings.HealingSeconds=healingSeconds.Value;
                settings.AttackRange=(int)attackRange.Value;
                settings.LootDistance=(int)lootDistance.Value;
                settings.LootBeforeRoute=lootBeforeRoute.Checked;settings.LootBeforeCombat=lootBeforeCombat.Checked;
                settings.RightClickLootWhileMoving=movingRightClickLoot.Checked;
                settings.PassableShortcuts=passableShortcuts.Checked;
                settings.EscapePortalMonsters=escapePortalMonsters.Checked;settings.EscapeForeignMonsters=escapeForeignMonsters.Checked;settings.SafeMonsterNames=safeMonsterNames.Text.Trim();
                settings.FocusTarget=focusTarget.Checked;settings.PriorityTargetNames=priorityTargetNames.Text.Trim();settings.PriorityMinNearby=(int)priorityMinNearby.Value;settings.FocusPursuitMaxNearby=(int)focusPursuitMaxNearby.Value;settings.FocusPursuitRange=(int)focusPursuitRange.Value; settings.GreetPlayers=greetPlayers.Checked; settings.DiagonalWalking=diagonalWalking.Checked; settings.DiagonalKiting=diagonalKiting.Checked; settings.KiteTowardLastWaypoint=kiteTowardLastWaypoint.Checked; settings.ExperimentalAdaptive=experimentalAdaptive.Checked; settings.ExperimentalKiting=experimentalKiting.Checked;settings.DefensivePositioning=defensivePositioning.Checked; settings.KiteDistance=(int)kiteDistance.Value; settings.SkinEnabled=skinEnabled.Checked; settings.SkinTargets=unrestrictedSkin && String.IsNullOrWhiteSpace(skinTargets.Text) ? null : skinTargets.Text.Trim();
                settings.HealingMode=healingMode.SelectedIndex==2 ? "hybrid" : healingMode.SelectedIndex==1 ? "rune" : "key"; settings.Rune=rune; settings.HealingManaAbove=(int)healingManaAbove.Value;
                settings.HealthPotionEnabled=healthPotionEnabled.Checked;settings.HealthPotionKey=healthPotionKey.Text;settings.HealthPotionBelow=(int)healthPotionBelow.Value;settings.HealthPotionSeconds=healthPotionSeconds.Value;settings.RecoveryPriority=HuntSettings.RecoveryOrders[Math.Max(0,recoveryPriority.SelectedIndex)];
                settings.ManaPotionEnabled=manaPotionEnabled.Checked;settings.ManaPotionKey=manaPotionKey.Text;settings.ManaPotionBelow=(int)manaPotionBelow.Value;settings.ManaPotionSeconds=manaPotionSeconds.Value;
                settings.FoodEnabled=foodEnabled.Checked;settings.FoodName=foodName.Text;settings.FoodSeconds=foodSeconds.Value;settings.FoodFromCorpses=foodFromCorpses.Checked;
                string next=settings.Write(source()); if (next!=source()) update(next);
                message.Text="Im Entwurf uebernommen und fuer weitere Hunt-Routen beibehalten. 'Speichern unter' schreibt die Profildatei.";
            }
            finally { syncing=false; }
        }
    }
}
