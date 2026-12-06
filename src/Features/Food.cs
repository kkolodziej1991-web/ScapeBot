using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace LuaActions
{
    // A low-frequency, verified inventory right-click. It never drags, never
    // guesses a grid position and never turns a missing meal into a hunt stop.
    internal sealed class FoodController
    {
        readonly IClientData client;
        readonly IContainerData containers;
        readonly IContainerUiData ui;
        readonly IItemNameData names;
        readonly IActionSink sink;
        readonly Func<long> now;
        readonly Action<string> log;
        readonly Func<ContainerSnapshot,bool> excludedContainer;
        readonly Action<int,CancellationToken> wait;
        sealed class FoodKind {public string Name;public HashSet<int> Ids=new HashSet<int>();}
        string configuredName;
        List<FoodKind> configuredItems;
        long nextAttempt;
        string lastFailure;
        long nextFailureLog;

        internal FoodController(IClientData client,IActionSink sink,Func<long> now,Action<string> log,Func<ContainerSnapshot,bool> excludedContainer,Action<int,CancellationToken> wait=null)
        {
            if(client==null)throw new ArgumentNullException("client");if(sink==null)throw new ArgumentNullException("sink");if(now==null)throw new ArgumentNullException("now");
            this.client=client;
            this.containers=client as IContainerData;
            this.ui=client as IContainerUiData;
            this.names=client as IItemNameData;
            this.sink=sink;
            this.now=now;
            this.log=log ?? delegate { };
            this.excludedContainer=excludedContainer ?? delegate {return false;};
            this.wait=wait ?? delegate(int ms,CancellationToken token) {if(token.WaitHandle.WaitOne(ms))token.ThrowIfCancellationRequested();};
        }
        internal static string Normalize(string value) {return Regex.Replace((value ?? "").Trim(),@"\s+"," ").ToLowerInvariant();}
        internal static List<string> ParseNames(string value)
        {
            if(value==null || value.Length<1 || value.Length>200 || value.Any(Char.IsControl))throw new ArgumentException("Itemnamen muessen 1-200 sichere Zeichen enthalten.");
            var result=new List<string>();
            foreach(string part in value.Split(new[]{',',';'},StringSplitOptions.RemoveEmptyEntries)) {
                string name=Normalize(part);
                if(name.Length<1 || name.Length>100 || !Regex.IsMatch(name,@"\A[a-z0-9][a-z0-9 '\-]{0,99}\z"))throw new ArgumentException("Ungueltiger Food-Itemname: "+part.Trim());
                if(!result.Contains(name))result.Add(name);
            }
            if(result.Count<1 || result.Count>8)throw new ArgumentException("Ein bis acht Food-Itemnamen durch Kommas trennen.");
            return result;
        }
        internal static Dictionary<int,string> ResolveIds(IItemNameData names,string value)
        {
            var result=new Dictionary<int,string>();
            if(names==null)return result;
            var requested=ParseNames(value);var catalog=names.ItemNames();
            foreach(string name in requested)foreach(var pair in catalog)if(Normalize(pair.Value)==name && !result.ContainsKey(pair.Key))result.Add(pair.Key,name);
            return result;
        }
        void Failure(string message,long retryMs=5000)
        {
            long time=now();nextAttempt=time+retryMs;
            if(message!=lastFailure || time>=nextFailureLog) {lastFailure=message;nextFailureLog=time+30000;log("Auto-Food wartet: "+message);}
        }
        bool Resolve(List<string> requested)
        {
            string key=String.Join(",",requested.ToArray());
            if(key==configuredName && configuredItems!=null)return configuredItems.Count>0;
            configuredName=key;configuredItems=new List<FoodKind>();
            if(names==null) {Failure("Client-Itemnamen sind nicht verfuegbar.",60000);return false;}
            Dictionary<int,string> catalog;
            try {catalog=names.ItemNames();}
            catch(InvalidOperationException e) {Failure("Itemliste konnte nicht gelesen werden: "+e.Message,10000);return false;}
            var missing=new List<string>();var resolved=new List<string>();
            foreach(string name in requested) {
                var kind=new FoodKind {Name=name};foreach(var pair in catalog)if(Normalize(pair.Value)==name)kind.Ids.Add(pair.Key);
                if(kind.Ids.Count==0)missing.Add(name);else {configuredItems.Add(kind);resolved.Add(name+"="+String.Join(",",kind.Ids.OrderBy(v=>v)));}
            }
            if(configuredItems.Count==0) {Failure("keiner der angegebenen Namen wurde in der Client-Itemliste gefunden: "+String.Join(", ",requested.ToArray()),60000);return false;}
            log("Auto-Food: "+String.Join("; ",resolved.ToArray())+" erkannt"+(missing.Count==0 ? "" : "; unbekannt ignoriert: "+String.Join(", ",missing.ToArray()))+". Reihenfolge ist Prioritaet; nur sichtbare Plaetze in offenen eigenen Rucksaecken.");
            lastFailure=null;return true;
        }
        static ContainerItem ItemAt(ContainerSnapshot container,int slot)
        {foreach(var item in container.Items)if(item.Slot==slot)return item;return null;}
        bool Consumed(ContainerSnapshot before,ContainerItem meal)
        {
            ContainerSnapshot current=null;
            try {using(ActionWaitScope.Measure("Read","food consumption confirmation"))foreach(var c in containers.Containers())if(c.Id==before.Id){if(current!=null)return false;current=c;}}
            catch(InvalidOperationException e) {Failure("Verbrauch konnte nicht bestaetigt werden: "+e.Message);return false;}
            if(current==null || current.Instance!=before.Instance || current.ItemInstance!=before.ItemInstance || current.ItemId!=before.ItemId)return false;
            return current.Count(meal.Id)<before.Count(meal.Id);
        }
        internal bool Tick(bool enabled,string itemName,int intervalMs,bool allowed,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(!enabled)return false;
            List<string> requested;
            try {requested=ParseNames(itemName);}catch(ArgumentException e){Failure(e.Message,60000);return false;}
            long time=now();if(!allowed || time<nextAttempt)return false;
            if(containers==null || ui==null || !VerifiedInput.Available(sink)) {Failure("verifizierte Container-Eingabe ist nicht verfuegbar",60000);return false;}
            if(!Resolve(requested) || now()<nextAttempt)return false;
            PlayerSnapshot player;
            try {player=client.Player();}
            catch(InvalidOperationException e) {Failure("Spielerzustand konnte nicht gelesen werden: "+e.Message);return false;}
            if(player.Walking) {nextAttempt=now()+250;return false;}
            ContainerUiSnapshot snapshot;
            try {using(ActionWaitScope.Measure("Read","food inventory UI scan"))snapshot=ui.ContainerUi();}
            catch(InvalidOperationException e) {Failure("Rucksackfenster konnte nicht sicher gelesen werden: "+e.Message);return false;}
            ContainerUiWindow chosen=null;ContainerItem meal=null;ContainerUiSlot slot=null;string mealName=null;
            foreach(var food in configuredItems) {
                foreach(var window in snapshot.Windows.OrderBy(w=>w.Container==null ? Int32.MaxValue : w.Container.Id)) {
                    if(window.Container==null || window.Transient || window.CorpseCandidate || excludedContainer(window.Container) || !window.IdentityMatched)continue;
                    foreach(var item in window.Container.Items.OrderBy(i=>i.Slot)) {
                        if(!food.Ids.Contains(item.Id) || item.Container)continue;
                        ContainerUiSlot candidate=null;foreach(var s in window.Slots)if(s.Slot==item.Slot){candidate=s;break;}
                        if(candidate!=null && candidate.ItemId==item.Id && candidate.IdentityMatched && candidate.Visible && candidate.Unobstructed && candidate.Bounds.Width>=12 && candidate.Bounds.Height>=12) {chosen=window;meal=item;slot=candidate;mealName=food.Name;break;}
                    }
                    if(meal!=null)break;
                }
                if(meal!=null)break;
            }
            if(meal==null) {Failure("keines der Food-Items liegt in einem sichtbaren Platz eines offenen eigenen Rucksacks: "+String.Join(", ",requested.ToArray()),10000);return false;}
            var expected=chosen.Container;var point=ContainerDragCheck.Centre(slot.Bounds);int expectedSlot=meal.Slot,expectedId=meal.Id;
            try {
                VerifiedInput.Send(sink,point,VerifiedClickKind.FoodUse,delegate {
                    try {
                        using(ActionWaitScope.Measure("Read","food press-time UI revalidation")) {
                        var fresh=ui.ContainerUi();
                        var liveWindow=ContainerDragCheck.Window(fresh,expected);
                        if(liveWindow.Transient || liveWindow.CorpseCandidate || excludedContainer(liveWindow.Container))throw new InvalidOperationException("Quelle ist kein eigener Rucksack mehr.");
                        ContainerUiSlot liveSlot=null;foreach(var candidate in liveWindow.Slots)if(candidate.Slot==expectedSlot){if(liveSlot!=null)throw new InvalidOperationException("Doppelter Item-Platz.");liveSlot=candidate;}
                        // Moving the cursor onto food may create a client tooltip
                        // above the slot. The initial read already required an
                        // unobstructed slot. At mouse-down, retain every identity,
                        // visibility and geometry check but allow that hover-only
                        // layer; the verified right-click still cannot drag anything.
                        if(liveSlot==null || !liveSlot.IdentityMatched || !liveSlot.Visible || liveSlot.Bounds.Width<12 || liveSlot.Bounds.Height<12 || ContainerDragCheck.Centre(liveSlot.Bounds)!=point)
                            throw new InvalidOperationException("Item-Platz ist nicht mehr sichtbar oder hat sich verschoben.");
                        var liveItem=ItemAt(liveWindow.Container,expectedSlot);
                        if(liveSlot.ItemId!=expectedId || liveItem==null || liveItem.Id!=expectedId || liveItem.Instance!=meal.Instance)
                            throw new InvalidOperationException("Item hat sich vor dem Rechtsklick geaendert.");
                        }
                    }
                    catch(InputTargetChangedException) {throw;}
                    catch(InvalidOperationException e) {throw new InputTargetChangedException("Auto-Food: "+e.Message,e);}
                },token);
            }
            catch(InputTargetChangedException e) {Failure("Klickziel hat sich geaendert: "+e.Message);return false;}
            catch(ProtectedRuneInputException e) {Failure("Runenschutz blockiert den Futterplatz; F10-Aufnahme pruefen: "+e.Message,30000);return false;}
            log("Auto-Food: Rechtsklick auf "+mealName+" gesendet; Verbrauch wird geprueft.");
            wait(100,token);
            if(!Consumed(expected,meal)) {Failure("Rechtsklick wurde nicht als Verbrauch bestaetigt",Math.Min(intervalMs,30000));return false;}
            nextAttempt=now()+intervalMs;lastFailure=null;
            log("Auto-Food: "+mealName+" gegessen; naechster Versuch in "+Math.Round(intervalMs/1000.0,1)+" s.");
            return true;
        }
    }
}
