using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace LuaActions
{
    public static class RouteTests
    {
        static int count;
        static void Check(bool ok, string message) { if (!ok) throw new Exception("FAIL: " + message); count++; Console.WriteLine("PASS: " + message); }
        sealed class Fixture : IClientData, IActionSink, IDiagonalActionSink
        {
            public long Time, IssuedAt = -1;
            public int Duration, Keys;
            public int Diagonals;
            public string LastChord;
            public int HealKeys;
            public double Health=100, DroppedHealth=10;
            public long FirstHeal=-1;
            public bool Blocked, LoseFocus, DropHealth;
            public bool Drift;
            public ClientInfo Info { get { return new ClientInfo(); } }
            public PlayerSnapshot Player()
            {
                bool moving = IssuedAt >= 0 && !Blocked;
                return new PlayerSnapshot { Name = "Fixture", X = moving ? 100+Keys+(Drift && Time>=50 ? 1 : 0) : 100, Y = 100, Z = 7, Health = DropHealth && Time >= 50 ? DroppedHealth : Health, MaxHealth = 100, Walking = moving && Time - IssuedAt < Duration };
            }
            public string ReadValue(long a, string t) { throw new NotSupportedException(); }
            public void Check() { if (LoseFocus && Time >= 40) throw new InvalidOperationException("Focus lost"); }
            public void Key(string key, int hold, CancellationToken token) { token.ThrowIfCancellationRequested(); if (key=="2") { HealKeys++; if (FirstHeal<0) FirstHeal=Time; } else { Keys++; IssuedAt = Time; } Time += hold; }
            public void Chord(string horizontal, string vertical, int hold, CancellationToken token) { token.ThrowIfCancellationRequested(); Diagonals++; LastChord=horizontal+"+"+vertical; Keys++; IssuedAt=Time; Time+=hold; }
            public void Click(int x, int y, string button, CancellationToken token) { throw new Exception("No clicks expected"); }
            public PositionStepper Stepper() { return new PositionStepper(this, this, delegate { return Time; }, delegate(int ms, CancellationToken token) { token.ThrowIfCancellationRequested(); Time += ms; }); }
            public HealingController Healer() { return new HealingController(this,this,delegate { return Time; },delegate { },"2",50,1000); }
        }
        public static void Run(string root)
        {
            count = 0;
            string optionsSource="local profile={\n rounds = 3,\n route = {{x=100,y=100,z=7}}\n}\n-- preserve this comment\nHunt.run(profile)\n";
            var settings=HuntSettings.Read(optionsSource); settings.DelaySeconds=5;
            string configured=settings.Write(optionsSource); var loaded=HuntSettings.Read(configured);
            Check(loaded.Rounds==3 && loaded.DelaySeconds==5 && loaded.Attacks[0].Key=="F" && loaded.Attacks[0].Mana==25 && loaded.Attacks[0].CooldownSeconds==1 && loaded.Attacks[0].MinTargets==1 && loaded.LightKey=="^" && loaded.LightMana==10 && loaded.LightSeconds==60 && !loaded.LightOnlyWhenNoMonsters && !loaded.Attacks[0].OnlyWhenNoMonsters,"spell keys, mana, intervals, quiet-spell defaults, target count and route rounds round-trip through UI settings");
            Check(loaded.Attacks[0].BlockedTargets=="","existing spell rows allow attack spells against all hunted monsters by default");
            loaded.Attacks[0].BlockedTargets="Minotaur Guard, Dragon Lord";
            string blockedSaved=loaded.Write(configured);var blockedSpellSettings=HuntSettings.Read(blockedSaved);
            Check(blockedSpellSettings.Attacks[0].BlockedTargets=="Minotaur Guard, Dragon Lord" && blockedSpellSettings.Write(blockedSaved)==blockedSaved,"per-spell monster exclusions persist and round-trip without changing the route");
            string legacyGlobalBlock=configured.Replace(", blockedTargets={}","").Replace("    attackRange =","    spellBlockedTargets = {'Minotaur Guard'},\r\n    attackRange =");
            Check(HuntSettings.Read(legacyGlobalBlock).Attacks[0].BlockedTargets=="Minotaur Guard","short-lived global spell exclusions migrate into each existing spell row");
            bool badSpellBlock=false;loaded.Attacks[0].BlockedTargets="Minotaur_Guard";try{loaded.Validate();}catch(ArgumentException){badSpellBlock=true;}
            Check(badSpellBlock,"attack-spell exclusion names reject unsupported characters");
            loaded.Attacks[0].BlockedTargets="";
            string magePath=Path.Combine(root,"scripts","minotaur-world.lua");
            var carried=HuntSettings.Read(File.ReadAllText(magePath));
            string carriedIntoRoute=MainForm.ApplyCarriedHuntSettings(configured,carried);var carriedResult=HuntSettings.Read(carriedIntoRoute);
            Check(carriedResult.Rounds==carried.Rounds && carriedResult.DelaySeconds==carried.DelaySeconds && carriedResult.AttackRange==carried.AttackRange && carriedResult.Attacks.Count==carried.Attacks.Count && carriedResult.Attacks[0].Key==carried.Attacks[0].Key && carriedResult.Attacks[0].BlockedTargets==carried.Attacks[0].BlockedTargets && carriedResult.HealingMode==carried.HealingMode && carriedResult.ManaPotionKey==carried.ManaPotionKey && carriedResult.SafeMonsterNames==carried.SafeMonsterNames,"opening another route carries the Minotaur Mage hunting settings into it");
            Check(RouteDocument.Read(carriedIntoRoute).Points.Count==1 && RouteDocument.Read(carriedIntoRoute).Points[0].X==100,"carrying hunt settings preserves the opened route");
            Check(MainForm.ApplyCarriedHuntSettings("bot.log('data')",carried)=="bot.log('data')","non-hunt scripts are opened unchanged while carried settings remain available");
            Check(!loaded.GreetPlayers,"existing profiles keep daily player greetings disabled until enabled");
            loaded.GreetPlayers=true;
            Check(HuntSettings.Read(loaded.Write(configured)).GreetPlayers,"daily player greeting option survives profile serialization");
            loaded.GreetPlayers=false;
            Check(configured.Contains("-- preserve this comment") && RouteDocument.Read(configured).Points.Count==1 && loaded.Write(configured)==configured,"settings edits preserve the route and stay stable when applied twice");
            Check(!loaded.Attacks[0].HighestHealth,"existing spells keep highest-HP targeting disabled");
            var highestSpell=HuntSettings.Read(configured);highestSpell.Attacks[0].HighestHealth=true;
            var highestSaved=highestSpell.Write(configured);var highestReloaded=HuntSettings.Read(highestSaved);
            Check(highestReloaded.Attacks[0].HighestHealth && highestReloaded.Write(highestSaved)==highestSaved,"per-spell highest-HP checkbox persists and round-trips without changing route");
            bool badHighest=false;try {HuntSettings.Read(highestSaved.Replace("highestHealth=true","highestHealth=1"));}catch(ArgumentException){badHighest=true;}
            Check(badHighest,"highest-HP option rejects nonboolean settings");
            var quietSpell=HuntSettings.Read(configured);quietSpell.Attacks[0].OnlyWhenNoMonsters=true;
            var quietSaved=quietSpell.Write(configured);var quietReloaded=HuntSettings.Read(quietSaved);
            Check(quietReloaded.Attacks[0].OnlyWhenNoMonsters && quietReloaded.Write(quietSaved)==quietSaved,"per-spell quiet visibility checkbox persists and round-trips without changing route");
            bool badQuiet=false;try {HuntSettings.Read(quietSaved.Replace("onlyWhenNoMonsters=true","onlyWhenNoMonsters=1"));}catch(ArgumentException){badQuiet=true;}
            Check(badQuiet,"quiet visibility option rejects nonboolean settings");
            var countedSpell=HuntSettings.Read(configured);countedSpell.Attacks[0].MinTargets=3;
            Check(HuntSettings.Read(countedSpell.Write(configured)).Attacks[0].MinTargets==3,"attack-spell minimum target count survives profile serialization");
            bool invalidSpellCount=false;countedSpell.Attacks[0].MinTargets=0;try{countedSpell.Validate();}catch(ArgumentException){invalidSpellCount=true;}
            Check(invalidSpellCount,"attack-spell minimum target count below one is rejected by the settings UI");
            Check(loaded.HealingEnabled && loaded.HealingKey=="2" && loaded.HealingPercent==50 && loaded.HealingSeconds==1,"existing profiles acquire default healing below 50 percent with key 2 every second");
            Check(!loaded.FoodEnabled && loaded.FoodName=="brown mushroom" && loaded.FoodSeconds==60 && !loaded.FoodFromCorpses,"existing profiles keep optional brown-mushroom and corpse-food eating disabled with safe defaults");
            loaded.FoodEnabled=true;loaded.FoodName="brown mushroom";loaded.FoodSeconds=75;
            var foodSettings=HuntSettings.Read(loaded.Write(configured));
            Check(foodSettings.FoodEnabled && foodSettings.FoodName=="brown mushroom" && foodSettings.FoodSeconds==75,"auto-food item and interval survive profile serialization");
            loaded.FoodName="meat, brown mushroom";loaded.FoodFromCorpses=true;
            var directFood=HuntSettings.Read(loaded.Write(configured));
            Check(directFood.FoodName=="meat, brown mushroom" && directFood.FoodFromCorpses,"ordered multi-food list and direct corpse use survive profile serialization");
            loaded.FoodEnabled=false;loaded.FoodSeconds=60;
            Check(!loaded.ExperimentalKiting,"existing profiles leave experimental kiting disabled");
            Check(!loaded.KiteTowardLastWaypoint,"existing profiles leave route-directed kiting disabled");
            Check(loaded.DiagonalWalking && !loaded.DiagonalKiting,"existing profiles enable shortcut-only diagonal walking without enabling diagonal kiting");
            Check(!loaded.FocusTarget,"existing profiles leave target focus disabled");
            Check(loaded.FocusPursuitMaxNearby==0 && loaded.FocusPursuitRange==3,"existing profiles keep the conservative focused-pursuit pressure defaults");
            Check(loaded.PriorityTargetNames=="","existing profiles leave the optional target-priority list empty");
            loaded.FocusTarget=true;loaded.PriorityTargetNames="Necromancer, Infernalist";loaded.PriorityMinNearby=1;loaded.FocusPursuitMaxNearby=2;loaded.FocusPursuitRange=4;
            var pursuitSettings=HuntSettings.Read(loaded.Write(configured));
            Check(pursuitSettings.FocusTarget && pursuitSettings.PriorityTargetNames=="Necromancer, Infernalist" && pursuitSettings.PriorityMinNearby==1 && pursuitSettings.FocusPursuitMaxNearby==2 && pursuitSettings.FocusPursuitRange==4,"priority targets, target focus pressure count and radius survive saved UI settings");
            loaded.FocusTarget=false;loaded.PriorityTargetNames="";
            loaded.LightOnlyWhenNoMonsters=true;
            Check(HuntSettings.Read(loaded.Write(configured)).LightOnlyWhenNoMonsters,"quiet-light visibility condition survives profile serialization");
            loaded.LightOnlyWhenNoMonsters=false;
            loaded.DiagonalWalking=false;loaded.DiagonalKiting=true;
            var diagonalSettings=HuntSettings.Read(loaded.Write(configured));
            Check(!diagonalSettings.DiagonalWalking && diagonalSettings.DiagonalKiting,"diagonal walking and diagonal kiting persist independently");
            loaded.DiagonalWalking=true;loaded.DiagonalKiting=false;
            loaded.KiteTowardLastWaypoint=true;
            Check(HuntSettings.Read(loaded.Write(configured)).KiteTowardLastWaypoint,"route-directed kiting survives profile serialization");
            loaded.KiteTowardLastWaypoint=false;
            Check(loaded.KiteDistance==3,"existing profiles retain the three-tile retreat distance");
            Check(loaded.LootDistance==3,"existing profiles retain three-tile loot distance");
            loaded.LootDistance=1;
            Check(HuntSettings.Read(loaded.Write(configured)).LootDistance==1,"loot distance round-trips through saved profile settings");
            loaded.LootDistance=10;
            Check(HuntSettings.Read(loaded.Write(configured)).LootDistance==10,"extended loot distance survives profile serialization");
            Check(!loaded.LootBeforeRoute,"existing profiles keep opportunistic looting by default");
            Check(loaded.PassableShortcuts,"existing profiles allow physically passable object tiles when they produce a shorter route");
            loaded.PassableShortcuts=false;
            Check(!HuntSettings.Read(loaded.Write(configured)).PassableShortcuts,"passable-object shortcut preference survives profile serialization");
            loaded.PassableShortcuts=true;
            Check(!loaded.EscapeForeignMonsters && loaded.SafeMonsterNames=="","existing profiles leave foreign-monster retreat disabled");
            Check(!loaded.EscapePortalMonsters,"existing profiles leave portal retreat disabled until explicitly enabled");
            loaded.EscapePortalMonsters=true;
            Check(HuntSettings.Read(loaded.Write(configured)).EscapePortalMonsters,"portal retreat survives profile serialization");
            loaded.EscapePortalMonsters=false;
            loaded.EscapeForeignMonsters=true;loaded.SafeMonsterNames="Troll, Minotaur";
            var escapeSettings=HuntSettings.Read(loaded.Write(configured));
            Check(escapeSettings.EscapeForeignMonsters && escapeSettings.SafeMonsterNames=="Troll, Minotaur","foreign-monster retreat and safe name families survive profile serialization");
            loaded.EscapeForeignMonsters=false;loaded.SafeMonsterNames="";
            loaded.LootBeforeRoute=true;
            Check(HuntSettings.Read(loaded.Write(configured)).LootBeforeRoute,"loot-before-route setting survives saving");
            loaded.KiteDistance=5;
            Check(HuntSettings.Read(loaded.Write(configured)).KiteDistance==5,"configured kiting distance round-trips through profile settings");
            loaded.SkinEnabled=true;
            Check(HuntSettings.Read(loaded.Write(configured)).SkinEnabled,"skin toggle round-trips through managed settings");
            string legacySkin="local profile={skin={enabled=true,key='1',targets={'Minotaur','Minotaur Mage','Minotaur Guard','Minotaur Archer'}},route={{x=100,y=100,z=7}}}\nHunt.run(profile)\n";
            var skinSettings=HuntSettings.Read(legacySkin);
            Check(skinSettings.SkinTargets.EndsWith(", Dragon"),"old Minotaur-only template is upgraded to include Dragon in the editable skin list");
            string skinSaved=skinSettings.Write(legacySkin);
            Check(HuntSettings.Read(skinSaved).SkinTargets==skinSettings.SkinTargets && skinSettings.Write(skinSaved)==skinSaved,"skin names persist through managed settings without being overwritten by the old base profile");
            skinSettings.SkinTargets="Dragon, Dragon Lord";
            Check(HuntSettings.Read(skinSettings.Write(skinSaved)).SkinTargets=="Dragon, Dragon Lord","custom skin species survive saving and reopening");
            skinSettings.SkinTargets="Minotaur";
            Check(HuntSettings.Read(skinSettings.Write(skinSaved)).SkinTargets=="Minotaur","an explicit skin restriction is never expanded by legacy migration");
            string namedTargets="local profile={\n targets = {'Minotaur', 'Minotaur Guard', 'Minotaur Archer'},\n route={{x=100,y=100,z=7}}\n}\nHunt.run(profile)\n";
            Check(HuntSettings.Read(namedTargets).TargetNames=="Minotaur, Minotaur Guard, Minotaur Archer","ordinary hunt target names are exposed to generic special-monster recognition");
            var f2Document=RouteDocument.Read(configured); var f2Points=f2Document.Points;
            f2Points[0].Z=7; f2Points[0].Direction="F2"; f2Points[0].ToZ=6;
            var savedF2=RouteDocument.Read(f2Document.Write(f2Points)).Points[0];
            Check(savedF2.Direction=="F2" && savedF2.Type=="Hoch per F2" && savedF2.ToZ==6,"F2 waypoint type and destination survive route serialization");
            f2Points[0].Direction="RIGHT_CLICK_UP"; f2Points[0].ToZ=6;
            var savedRightClick=RouteDocument.Read(f2Document.Write(f2Points)).Points[0];
            Check(savedRightClick.Direction=="RIGHT_CLICK_UP" && savedRightClick.Type=="Hoch per Rechtsklick" && savedRightClick.ToZ==6,"right-click-up waypoint type and destination survive route serialization");
            foreach(string diagonal in new[]{"UP_LEFT","UP_RIGHT","DOWN_LEFT","DOWN_RIGHT"}) {
                f2Points[0].Direction=diagonal;f2Points[0].ToZ=null;
                var savedDiagonal=RouteDocument.Read(f2Document.Write(f2Points)).Points[0];
                Check(savedDiagonal.Direction==diagonal && savedDiagonal.Type=="Diagonalschritt" && !savedDiagonal.ToZ.HasValue,"explicit "+diagonal+" route step survives serialization without a floor change");
            }
            loaded.ExperimentalKiting=true;
            Check(!loaded.ExperimentalAdaptive,"adaptive hunting defaults off for existing profiles");
            loaded.ExperimentalAdaptive=true;
            Check(HuntSettings.Read(loaded.Write(configured)).ExperimentalAdaptive,"adaptive hunting survives managed profile serialization");
            Check(HuntSettings.Read(loaded.Write(configured)).ExperimentalKiting,"experimental kiting toggle survives profile serialization");
            loaded.AttackRange=4;
            Check(HuntSettings.Read(loaded.Write(configured)).AttackRange==4,"weapon range round-trips separately from attack-spell range");
            Check(HuntSettings.Read(optionsSource.Replace(" rounds = 3,"," attackRange = 5,\n rounds = 3,")).AttackRange==5,"settings preserve the weapon range of older profiles");
            loaded.HealingMode="rune"; loaded.Rune=new RuneHealingSettings { RuneX=700,RuneY=150,SelfX=400,SelfY=300,Width=800,Height=600 };
            var runeSettings=HuntSettings.Read(loaded.Write(configured));
            Check(runeSettings.HealingMode=="rune" && runeSettings.Rune.RuneX==700 && runeSettings.Rune.SelfY==300 && runeSettings.Rune.Width==800,"rune healing mode and both click positions survive saving and reopening");
            loaded.Rune=new RuneHealingSettings {RuneX=700,RuneY=150,SelfX=400,SelfY=300,Width=800,Height=600,RuneItemId=3160,RuneContainerId=7,RuneContainerType=2854,RuneContainerName="Evil backpack",RuneSlot=4,AutoSelf=true};
            runeSettings=HuntSettings.Read(loaded.Write(configured));
            Check(runeSettings.Rune.Dynamic && runeSettings.Rune.RuneItemId==3160 && runeSettings.Rune.RuneContainerId==7 && runeSettings.Rune.RuneContainerType==2854 && runeSettings.Rune.RuneContainerName=="Evil backpack" && runeSettings.Rune.RuneSlot==4 && runeSettings.Rune.AutoSelf,"dynamic rune item, backpack, slot and automatic self target survive profile serialization");
            loaded.HealingMode="hybrid"; loaded.HealingManaAbove=200;
            var hybridSettings=HuntSettings.Read(loaded.Write(configured));
            Check(hybridSettings.HealingMode=="hybrid" && hybridSettings.HealingManaAbove==200 && hybridSettings.Rune.RuneX==700,"hybrid mode and mana threshold preserve rune calibration on save");
            loaded.HealingEnabled=false; loaded.HealingKey="3"; loaded.HealingPercent=60; loaded.HealingSeconds=1.5m;
            var healSettings=HuntSettings.Read(loaded.Write(configured));
            Check(!healSettings.HealingEnabled && healSettings.HealingKey=="3" && healSettings.HealingPercent==60 && healSettings.HealingSeconds==1.5m,"healing toggle, key, threshold and cooldown round-trip");
            bool badOptions=false;
            try { HuntSettings.Read(configured.Replace("rounds = 3", "rounds = (function() while true do end end)()")); } catch (ArgumentException) { badOptions=true; }
            Check(badOptions,"settings display rejects executable Lua without running it");
            Check(Native.ParseKey("^")==220,"light hotkey uses the verified German circumflex key");
            using (var panel=new HuntSettingsPanel(delegate { return optionsSource; },delegate(string value) { optionsSource=value; },delegate { }))
            { panel.Reload(optionsSource); panel.Commit(); Check(HuntSettings.Read(optionsSource).Rounds==3,"settings panel applies controls into the existing profile"); }
            string openFloorRoute="local profile={\nroute = {{x=100,y=100,z=7,transition={key='DOWN',toZ=8}}}\n}\nHunt.run(profile)";
            using (var panel=new RoutePanel(delegate { return openFloorRoute; },delegate(string value) { openFloorRoute=value; },delegate { return new PlayerSnapshot(); },delegate { }))
            {
                panel.Reload(openFloorRoute); bool missingReturn=false;
                try { panel.ValidateForStart(true); } catch (InvalidOperationException e) { missingReturn=e.Message.Contains("Rueckweg fehlt"); }
                Check(missingReturn,"repeat route preflight reports missing return stairs before LIVE");
            }
            string source = "local profile={\r\n name='keep me', skin={enabled=false},\r\n route = {\r\n {x=100,y=100,z=7,transition={key='DOWN',to={x=102,y=103,z=8}}},\r\n -- ROUTE END\r\n }\r\n}\r\nHunt.run(profile)";
            var doc = RouteDocument.Read(source);
            Check(doc.Points.Count == 2 && doc.Points[0].ToZ == 8 && doc.Points[1].X == 102 && doc.Points[1].Y == 103, "legacy stair endpoint becomes a preserved post-stair waypoint");
            string updated = doc.Write(doc.Points);
            Check(updated.Contains("name='keep me', skin={enabled=false}") && updated.EndsWith("Hunt.run(profile)"), "route edits preserve hunt settings and script suffix");
            Check(updated.Contains("toZ=8") && !updated.Contains("to={"), "UI writes floor-based stair entries");
            var readBack = RouteDocument.Read(updated);
            Check(readBack.Points.Count == 2 && readBack.Points[0].Direction == "DOWN", "route UI format round-trips");
            bool rejected = false;
            try { RouteDocument.Read("route = {(function() while true do end end)()}"); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "route display refuses executable Lua expressions");
            var capture = new PlayerSnapshot { Name = "UI Fixture", X = 104, Y = 103, Z = 8 };
            using (var panel = new RoutePanel(delegate { return updated; }, delegate(string text) { updated = text; }, delegate { return capture; }, delegate { }))
            {
                panel.Reload(updated); panel.AddWaypoint(); panel.AddStair();
                var saved = RouteDocument.Read(updated);
                Check(saved.Points.Count == 4 && saved.Points[3].Direction == "RIGHT" && saved.Points[3].ToZ == 9, "UI buttons add a point and stairs using selected direction and floor without game focus");
                string before = updated; rejected = false;
                try { panel.AddStair(); } catch (InvalidOperationException) { rejected = true; }
                Check(rejected && updated == before, "repeated stair capture on the old floor is rejected without changing the route");
                capture = new PlayerSnapshot { Name = "UI Fixture", X = 106, Y = 108, Z = 9 };
                panel.AddWaypoint(); panel.ValidateForStart();
                saved = RouteDocument.Read(updated);
                Check(saved.Points.Count == 5 && saved.Points[4].X == 106 && saved.Points[4].Y == 108 && saved.Points[4].Z == 9, "each UI capture reads the updated character position");
            }
            string rightClickRoute = "local profile={\n route = {{x=100,y=100,z=7}}\n}\nHunt.run(profile)";
            var rightClickCapture = new PlayerSnapshot { Name = "UI Fixture", X = 110, Y = 110, Z = 7 };
            using (var panel = new RoutePanel(delegate { return rightClickRoute; }, delegate(string text) { rightClickRoute = text; }, delegate { return rightClickCapture; }, delegate { }))
            {
                panel.Reload(rightClickRoute); panel.AddRightClickUp();
                var saved = RouteDocument.Read(rightClickRoute);
                Check(saved.Points.Count == 2 && saved.Points[1].Direction == "RIGHT_CLICK_UP" && saved.Points[1].ToZ == 6, "UI records a right-click-up transition at the character position");
            }
            string diagonalRoute="local profile={\n route = {{x=100,y=100,z=7}}\n}\nHunt.run(profile)";
            var diagonalCapture=new PlayerSnapshot {Name="UI Fixture",X=111,Y=112,Z=7};
            using(var panel=new RoutePanel(delegate{return diagonalRoute;},delegate(string text){diagonalRoute=text;},delegate{return diagonalCapture;},delegate{})) {
                panel.Reload(diagonalRoute);panel.AddDiagonal("UP_LEFT");panel.AddDiagonal("UP_RIGHT");panel.AddDiagonal("DOWN_LEFT");panel.AddDiagonal("DOWN_RIGHT");
                var saved=RouteDocument.Read(diagonalRoute);
                Check(saved.Points.Count==5 && saved.Points[1].Direction=="UP_LEFT" && saved.Points[2].Direction=="UP_RIGHT" && saved.Points[3].Direction=="DOWN_LEFT" && saved.Points[4].Direction=="DOWN_RIGHT","route UI exposes all four explicit diagonal directions");
            }
            string invalidRoute = "local profile={\n route = {\n{x=63177,y=31810,z=6,transition={key='RIGHT',toZ=7}},\n{x=63177,y=31810,z=6,transition={key='UP',toZ=7}}\n}\n}\nHunt.run(profile)";
            string inserted="local profile={\n skin={enabled=false},\n route = {{x=100,y=100,z=7},{x=104,y=100,z=7},{x=106,y=100,z=7}}\n}\nHunt.run(profile)";
            var insertCapture=new PlayerSnapshot { Name="Insert fixture", X=101, Y=100, Z=7 };
            using (var panel=new RoutePanel(delegate { return inserted; },delegate(string value) { inserted=value; },delegate { return insertCapture; },delegate { })) {
                panel.Reload(inserted); panel.SelectRow(0); panel.InsertionMode=1; panel.AddWaypoint();
                panel.Reload(inserted); insertCapture.X=102; panel.AddWaypoint();
                var result=RouteDocument.Read(inserted);
                Check(result.Points.Count==5 && result.Points[1].X==101 && result.Points[2].X==102 && result.Points[3].X==104 && result.Points[4].X==106,"successive middle insertions keep order and selection across editor reloads");
                panel.SelectRow(0); panel.InsertionMode=2; insertCapture.X=99; panel.AddWaypoint();
                result=RouteDocument.Read(inserted);
                Check(result.Points[0].X==99 && result.Points[1].X==100 && inserted.Contains("skin={enabled=false}"),"insertion before the first point preserves the route and profile settings");
                panel.SelectRow(2); panel.InsertionMode=1; insertCapture.X=103; panel.AddStair();
                result=RouteDocument.Read(inserted); int issueRow;
                Check(result.Points[3].Direction=="RIGHT" && result.Points[3].ToZ==8 && result.Points[4].X==102 && RouteDocument.ConnectionIssue(result.Points,out issueRow)!=null && issueRow==4,"middle stair insertion retains following points and reports the next-floor mismatch");
                string before=inserted; bool badFloor=false;
                try { panel.AddWaypoint(); } catch (InvalidOperationException) { badFloor=true; }
                Check(badFloor && inserted==before,"middle capture validates against its predecessor instead of the final route point");
                panel.InsertionMode=0; insertCapture.X=108; panel.AddWaypoint();
                result=RouteDocument.Read(inserted);
                Check(result.Points[result.Points.Count-1].X==108,"end insertion still appends regardless of selected row");
            }
            string overlayRoute="local profile={\n route = {{x=100,y=100,z=7},{x=102,y=100,z=7}}\n}\nHunt.run(profile)";
            var overlayCapture=new PlayerSnapshot {Name="Overlay fixture",X=104,Y=100,Z=7};
            using(var panel=new RoutePanel(delegate{return overlayRoute;},delegate(string value){overlayRoute=value;},delegate{return overlayCapture;},delegate{})) {
                panel.Reload(overlayRoute);panel.SelectRow(0);panel.InsertionMode=2;int baseline=panel.PointCount;panel.ShowCapture(overlayCapture);
                Check(panel.OverlaySummary(0).Contains("104:100:7")&&panel.OverlaySummary(0).Contains("0 neu"),"overlay summary shows current world position and bounded recording count");
                panel.AppendWaypoint();var recorded=RouteDocument.Read(overlayRoute);
                Check(recorded.Points.Count==3&&recorded.Points[2].X==104&&recorded.Points[0].X==100,"overlay capture always appends despite the main editor insertion mode");
                overlayCapture.X=105;panel.AppendStair();recorded=RouteDocument.Read(overlayRoute);
                Check(recorded.Points[3].Direction=="RIGHT"&&recorded.Points[3].ToZ==8,"overlay stair uses the visible direction and floor settings");
                panel.UndoRecorded(baseline);recorded=RouteDocument.Read(overlayRoute);
                Check(recorded.Points.Count==3&&String.IsNullOrEmpty(recorded.Points[2].Direction),"overlay undo removes only the latest point from this recording session");
                panel.UndoRecorded(baseline);bool boundedUndo=false;try{panel.UndoRecorded(baseline);}catch(InvalidOperationException){boundedUndo=true;}
                Check(boundedUndo&&RouteDocument.Read(overlayRoute).Points.Count==baseline,"overlay undo cannot remove route points from before recording started");
                overlayCapture.X=106;string captureToken=panel.AppendWaypoint();var editedRoute=RouteDocument.Read(overlayRoute);editedRoute.Points[editedRoute.Points.Count-1].X=107;overlayRoute=editedRoute.Write(editedRoute.Points);panel.Reload(overlayRoute);
                bool changedUndo=false;try{panel.UndoRecorded(baseline,captureToken);}catch(InvalidOperationException){changedUndo=true;}
                Check(changedUndo&&RouteDocument.Read(overlayRoute).Points.Count==baseline+1,"overlay undo refuses a point changed outside its recording session");
                panel.StairDirection=2;panel.ToggleStairFloor();
                Check(panel.OverlayDirection=="Sued"&&panel.OverlayFloor=="Hoch -1","overlay exposes the stair direction and floor it will record");
            }
            var invalid = RouteDocument.Read(invalidRoute); int badRow;
            string issue = RouteDocument.ConnectionIssue(invalid.Points, out badRow);
            Check(badRow == 1 && issue.Contains("Etage 7") && issue.Contains("Etage 6"), "screenshot route identifies the conflicting next floor and row");
            using (var panel = new RoutePanel(delegate { return invalidRoute; }, delegate(string text) { invalidRoute = text; }, delegate { return capture; }, delegate { }))
            {
                panel.Reload(invalidRoute); rejected = false;
                try { panel.ValidateForStart(); } catch (InvalidOperationException e) { rejected = e.Message.Contains("Punkt 2"); }
                Check(rejected, "inconsistent route is rejected in UI preflight before LIVE starts");
            }
            foreach (int duration in new[] { 80, 240, 600 })
            {
                var f = new Fixture { Duration = duration };
                Check(f.Stepper().Step("RIGHT", 40, CancellationToken.None) && f.Keys == 1 && f.Time >= duration && f.Time < duration + 15,
                    "movement follows observed " + duration + " ms duration without fixed post-step pause");
            }
            var diagonalFixture = new Fixture { Duration = 240 };
            Check(diagonalFixture.Stepper().Step("DOWN_RIGHT",40,CancellationToken.None) && diagonalFixture.Diagonals==1 && diagonalFixture.LastChord=="D+S",
                "diagonal movement holds the horizontal and vertical keys as one chord");
            var blocked = new Fixture { Blocked = true };
            var blockedStepper=blocked.Stepper();
            Check(!blockedStepper.Step("UP", 40, CancellationToken.None) && blocked.Keys == 1 && blocked.Time < 450 && blockedStepper.NoProgressFrom.X==100, "blocked movement returns confirmed failure feedback without queuing repeated inputs");
            blockedStepper.CanStep=delegate {return false;};
            Check(!blockedStepper.Step("UP",40,CancellationToken.None) && blockedStepper.NoProgressFrom==null && blocked.Keys==1,"pre-input guard rejection clears old failure evidence and does not invent an obstacle");
            foreach (bool focus in new[] { true, false })
            {
                var f = new Fixture { Duration = 300, LoseFocus = focus, DropHealth = !focus }; rejected = false;
                try { f.Stepper().Step("RIGHT", 40, CancellationToken.None); } catch (InvalidOperationException) { rejected = true; }
                Check(rejected && f.Keys == 1 && f.Time <= 60, focus ? "movement stops polling on focus loss" : "movement reacts to low HP during a step");
            }
            using (var cancel = new CancellationTokenSource())
            {
                var f = new Fixture { Duration = 300 };
                var stepper = new PositionStepper(f, f, delegate { return f.Time; }, delegate(int ms, CancellationToken token) { f.Time += ms; cancel.Cancel(); token.ThrowIfCancellationRequested(); });
                rejected = false; try { stepper.Step("RIGHT", 40, cancel.Token); } catch (OperationCanceledException) { rejected = true; }
                Check(rejected && f.Keys == 1, "movement cancellation prevents another step");
            }
            var healingFixture=new Fixture { Health=50 }; var healer=healingFixture.Healer();
            healer.Check(CancellationToken.None);
            Check(healingFixture.HealKeys==0,"exactly 50 percent does not trigger healing");
            healingFixture.Health=49; healingFixture.Time=100; healer.Check(CancellationToken.None);
            Check(healingFixture.HealKeys==1 && healingFixture.FirstHeal==100 && healer.BlocksSpells,"below 50 percent sends key 2 at the next 100 ms check and reserves spell priority");
            healingFixture.Time=1114; healer.Check(healingFixture.Player(),CancellationToken.None);
            Check(healingFixture.HealKeys==1,"healing does not repeat before one second after the prior input");
            healingFixture.Time=1115; healer.Check(healingFixture.Player(),CancellationToken.None);
            Check(healingFixture.HealKeys==2,"persistent low HP repeats healing after one second");
            healingFixture.Health=80; healingFixture.Time=2200; healer.Check(CancellationToken.None);
            Check(healingFixture.HealKeys==2 && !healer.BlocksSpells,"recovery stops healing and releases attack and light spells");
            healingFixture.Health=0; healingFixture.Time=2300; rejected=false;
            try {healer.Check(CancellationToken.None);} catch(PlayerSafetyException) {rejected=true;}
            Check(rejected && healingFixture.HealKeys==2,"zero health stops the session without healing input");
            var longStep=new Fixture { Duration=1800, DropHealth=true, DroppedHealth=49 }; var longHealer=longStep.Healer();
            var monitored=longStep.Stepper(); monitored.HealthCheck=longHealer.Check;
            Check(monitored.Step("RIGHT",40,CancellationToken.None) && longStep.Keys==1 && longStep.HealKeys==2 && longStep.FirstHeal>=50 && longStep.FirstHeal<=65 && longStep.Time<1820,"healing interrupts a long movement wait within 15 ms of HP loss without adding movement pauses");
            var critical=new Fixture { Health=30 }; var criticalStep=critical.Stepper(); criticalStep.HealthCheck=critical.Healer().Check;
            rejected=false; try { criticalStep.Step("RIGHT",40,CancellationToken.None); } catch (InvalidOperationException) { rejected=true; }
            Check(rejected && critical.HealKeys==1 && critical.Keys==0,"critical HP sends healing before retaining the existing movement emergency stop");
            var unfocused=new Fixture { Health=49, LoseFocus=true, Time=100 };
            rejected=false; try { unfocused.Healer().Check(CancellationToken.None); } catch (InvalidOperationException) { rejected=true; }
            Check(rejected && unfocused.HealKeys==0,"healing sends no input after focus loss");
            using (var cancel=new CancellationTokenSource()) {
                cancel.Cancel(); rejected=false; var stopped=new Fixture { Health=49 };
                try { stopped.Healer().Check(cancel.Token); } catch (OperationCanceledException) { rejected=true; }
                Check(rejected && stopped.HealKeys==0,"cancelled healing sends no key");
            }
            var flowing=new Fixture { Duration=240 }; var flowStepper=flowing.Stepper();
            {
                var previous=new WorldSnapshot {Player=new PlayerSnapshot {Z=7,Walking=true},
                    Creatures=new[]{new CreatureSnapshot {Id=17,Kind="monster",X=4,Z=7,HealthPercent=90}}};
                var eye=new CreatureSnapshot {Id=17,Kind="monster",X=4,Z=7,HealthPercent=70};
                var fresh=new WorldSnapshot {Player=new PlayerSnapshot {Z=7},Creatures=new[]{eye}};
                Check(Runner.PursuitUnchanged(previous,fresh,17),"settled chase remains valid after damage");
                eye.X++;
                Check(!Runner.PursuitUnchanged(previous,fresh,17),"movement of the target invalidates pending input");
                eye.X--;eye.Removed=true;
                Check(!Runner.PursuitUnchanged(previous,fresh,17),"lost target cancels prepared movement");
                eye.Removed=false;fresh.Creatures=new[]{eye,new CreatureSnapshot {Id=18,Kind="monster",X=1,Z=7,HealthPercent=100}};
                Check(!Runner.PursuitUnchanged(previous,fresh,17),"new monster forces fresh pursuit decision");
            }
            Check(flowStepper.Step("RIGHT",40,CancellationToken.None,true) && flowing.Time==15 && flowing.Player().Walking,"observed tile change releases Lua planning before the walking animation finishes");
            flowing.Time+=80; // Simulated map read and planner work overlaps the current animation.
            Check(flowStepper.Step("RIGHT",40,CancellationToken.None,true) && flowing.Keys==2 && flowing.IssuedAt>=240 && flowing.IssuedAt<250,"next planned movement starts at settlement without adding planner time afterward or queuing keys");
            var changed=new Fixture { Duration=240, Drift=true }; var changedStep=changed.Stepper();
            var responsive=new Fixture {Duration=240};var responsiveStep=responsive.Stepper();
            var straight=new Fixture {Duration=83};var straightStep=straight.Stepper();
            int scans=0;
            straightStep.RouteStillClear=delegate {scans++;return true;};
            straightStep.Step("RIGHT",40,CancellationToken.None,true,25);
            Check(straightStep.Step("RIGHT",40,CancellationToken.None,true,25) && scans==2 &&
                straight.IssuedAt==85 && straight.Keys==2,"clear straight route resumes within one poll without replanning or early input");
            straightStep.RouteStillClear=delegate {return false;};
            Check(!straightStep.Step("RIGHT",40,CancellationToken.None,true,25) && straight.Time==125 && straight.Keys==2,
                "new threat releases the retained route step at the first check");
            straightStep.RouteStillClear=delegate {throw new Exception("turn retained");};
            Check(!straightStep.Step("UP",40,CancellationToken.None,true,25) && straight.Keys==2,"turns keep the normal planning budget");
            var longWalk=new Fixture {Duration=240};var boundedRouteStep=longWalk.Stepper();
            boundedRouteStep.RouteStillClear=delegate {return true;};
            boundedRouteStep.Step("RIGHT",40,CancellationToken.None,true,25);
            Check(boundedRouteStep.Step("RIGHT",40,CancellationToken.None,true,25) && longWalk.IssuedAt==240 && longWalk.Keys==2,
                "straight 240 ms animation avoids a mid-step planning interruption");
            longWalk.Duration=500;
            Check(!boundedRouteStep.Step("RIGHT",40,CancellationToken.None,true,25) && longWalk.Time==505 && longWalk.Keys==2,
                "clear route returns to full planning after 250 ms");
            responsiveStep.Step("RIGHT",40,CancellationToken.None,true);
            Check(!responsiveStep.Step("RIGHT",40,CancellationToken.None,true,25) && responsive.Time==40 && responsive.Keys==1 && responsiveStep.NoProgressFrom==null,
                "combat movement returns to planning within 25 ms without a duplicate key or false blockage");
            bool resumedStep=false;
            while(!resumedStep)resumedStep=responsiveStep.Step("RIGHT",40,CancellationToken.None,true,25);
            Check(responsive.Keys==2 && responsive.IssuedAt>=240 && responsive.IssuedAt<245,
                "cooperative combat movement resumes immediately at animation settlement");
            var wedged=new Fixture {Duration=5000};var wedgedStep=wedged.Stepper();wedgedStep.Step("RIGHT",40,CancellationToken.None,true);
            bool boundedSettlement=false;
            for(int i=0;i<100;i++) {
                wedgedStep.Step("RIGHT",40,CancellationToken.None,true,25);
                if(wedgedStep.MovementTimedOut) { boundedSettlement=true; break; }
            }
            Check(boundedSettlement && wedged.Keys==1 && wedged.Time>=2000 && wedged.Time<2050,
                "cooperative movement reports a bounded timeout without terminating the hunt");
            changedStep.Step("RIGHT",40,CancellationToken.None,true);
            Check(!changedStep.Step("RIGHT",40,CancellationToken.None,true) && changed.Keys==1,"position drift invalidates the planned direction before the next movement key");
            var occupied=new Fixture { Duration=240 }; var occupiedStep=occupied.Stepper();
            occupiedStep.Step("RIGHT",40,CancellationToken.None,true); long checkedAt=-1;
            occupiedStep.CanStep=delegate { checkedAt=occupied.Time; return false; };
            Check(!occupiedStep.Step("RIGHT",40,CancellationToken.None,true) && occupied.Keys==1 && checkedAt>=240,"destination is revalidated after settlement and a new obstacle prevents the next key");
            var pipelineHealth=new Fixture { Duration=1800, DropHealth=true, DroppedHealth=49 }; var pipelineStep=pipelineHealth.Stepper(); pipelineStep.HealthCheck=pipelineHealth.Healer().Check;
            pipelineStep.Step("RIGHT",40,CancellationToken.None,true);
            Check(pipelineStep.Step("RIGHT",40,CancellationToken.None,true) && pipelineHealth.FirstHeal<=65 && pipelineHealth.HealKeys==2,"healing remains active while the next planned step waits for settlement");
            var recovery=new Fixture { Health=30 }; var recoveryHealer=recovery.Healer();
            var recoveryStep=recovery.Stepper(); recoveryStep.HealthCheck=recoveryHealer.Check;
            recoveryStep.RecoveryPending=delegate(PlayerSnapshot p) { return recoveryHealer.WaitingForRecovery(p,40); };
            Check(!recoveryStep.Step("RIGHT",40,CancellationToken.None,true) && recovery.HealKeys==1 && recovery.Keys==0,"critical HP defers movement for healing instead of stopping immediately after the heal key");
            recovery.Time=1015; recoveryHealer.Check(CancellationToken.None);
            Check(recovery.HealKeys==2 && recoveryHealer.WaitingForRecovery(recovery.Player(),40),"healing retries within the same critical recovery window");
            recovery.Time=1515;
            Check(recoveryHealer.WaitingForRecovery(recovery.Player(),40) && !recoveryStep.Step("RIGHT",40,CancellationToken.None,true) && recovery.Keys==0,
                "critical HP retains healing and blocks movement after the former 1.5-second stop deadline");
            recovery.Health=45;
            Check(!recoveryHealer.WaitingForRecovery(recovery.Player(),40) && recoveryStep.Step("RIGHT",40,CancellationToken.None,true),"observed recovery above the emergency threshold resumes movement");
            recovery.Health=30;
            Check(recoveryHealer.WaitingForRecovery(recovery.Player(),40),"a new critical episode after recovery reenters the protective hold");
            recovery.Health=0;
            Check(!recoveryHealer.WaitingForRecovery(recovery.Player(),40),"zero health never delays the emergency stop");
            Console.WriteLine(count + " route UI and movement tests passed; no native inputs.");
        }
    }
}
