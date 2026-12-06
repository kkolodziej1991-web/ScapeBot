using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    public sealed class LootSortRule {public int ItemId {get;set;}public string Name {get;set;}public string Category {get;set;}}
    public sealed class BagBinding {
        public int WindowId,ItemId;public string Instance,ItemInstance,Name;
        public static BagBinding From(ContainerSnapshot c){return new BagBinding {WindowId=c.Id,ItemId=c.ItemId,Instance=c.Instance,ItemInstance=c.ItemInstance,Name=c.Name};}
        public bool Matches(ContainerSnapshot c){return c!=null && c.Id==WindowId && c.ItemId==ItemId && c.Instance==Instance && c.ItemInstance==ItemInstance && c.Name==Name;}
        public override string ToString(){return "Window "+WindowId+": "+Name+" (type "+ItemId+")";}
    }
    public sealed class LootSortSettings {
        public HashSet<int> KnownSortingItemIds=new HashSet<int>();public List<LootSortRule> Rules=new List<LootSortRule>();
        public Dictionary<string,BagBinding> Destinations=new Dictionary<string,BagBinding>();
        public List<BagBinding> Sources=new List<BagBinding>();
        public int DestinationDepth;public bool OpenNested=true;public string SortingSpeed="Max";public bool VaryCursorPath=true,RememberSourceContents=true;public int PollMs {get{return SortingSpeed=="Instant"?15:150;}} public int InputDelayMs {get{return SortingSpeed=="Instant"?0:SortingSpeed=="Fast"?300:SortingSpeed=="Normal"?600:SortingSpeed=="Slow"?1000:150;}} public void WaitForNavigation(CancellationToken token){int delay=InputDelayMs-150;if(delay>0&&token.WaitHandle.WaitOne(delay))token.ThrowIfCancellationRequested();}
        public void Validate(){
            if(Sources.Count==0)throw new ArgumentException("Select at least one source bag.");
            var windows=new HashSet<int>();foreach(var s in Sources)if(!windows.Add(s.WindowId))throw new ArgumentException("Duplicate source window.");
            foreach(var d in Destinations.Values)if(windows.Contains(d.WindowId))throw new ArgumentException("A source backpack cannot also be a destination. Different categories may share a destination.");
            BagBinding spare;if(Destinations.TryGetValue("Spare Backpacks",out spare))foreach(var pair in Destinations)if(pair.Key!="Spare Backpacks"&&pair.Value.WindowId==spare.WindowId)throw new ArgumentException("Spare backpacks must be in a separate supply window."); ValidateRules();
            if(Destinations.Count==0)throw new ArgumentException("Assign a destination bag for at least one category.");
        }
        public void ValidateRules(){var ids=new HashSet<int>();foreach(var r in Rules)if(r.ItemId<1||r.ItemId>65535||!ids.Add(r.ItemId)||String.IsNullOrWhiteSpace(r.Category))throw new ArgumentException("Each item ID must have exactly one valid sorting category.");}
    }
    internal sealed class LootSortMove {
        public ContainerSnapshot Source,Destination;public ContainerItem Item;public string Category;public bool OpenChild,Provision;
    }
    internal static class LootSortPlanner {
        static readonly HashSet<int> BackpackIds=new HashSet<int>(new[]{2854,2870,2866,9602,5949,2865,2868,2867,2872});
        public static ContainerSnapshot Find(ContainerSnapshot[] bags,BagBinding binding){foreach(var c in bags)if(binding.Matches(c))return c;return null;}
        public static string IdleReason(LootSortSettings settings,ContainerSnapshot[] bags,HashSet<string> blocked) {
            var reasons=new List<string>();int items=0;
            Action<string> add=message=>{if(reasons.Count<3 && !reasons.Contains(message))reasons.Add(message);};
            foreach(var binding in settings.Sources){
                var source=Find(bags,binding);
                if(source==null){add("source window "+binding.WindowId+" closed/replaced; read and reassign containers");continue;}
                if(source.FirstIndex!=0){add("source window "+source.Id+" is not on its first page");continue;}
                foreach(var item in source.Items){
                    if(item.Container&&!settings.Rules.Exists(mapped=>mapped.ItemId==item.Id))continue;items++;
                    if(blocked.Contains(item.Instance??"")){add("unconfirmed item "+item.Id+" skipped; inspect before restarting");continue;}
                    var rule=settings.Rules.Find(r=>r.ItemId==item.Id);BagBinding target;
                    if(rule==null){if(!settings.KnownSortingItemIds.Contains(item.Id))add("no sorting rule for item ID "+item.Id);continue;}
                    if(!settings.Destinations.TryGetValue(rule.Category,out target)){add("assign a destination for "+rule.Category);continue;}
                    if(blocked.Contains("category:"+rule.Category)){add(rule.Category+" skipped after an input failure; inspect before restarting");continue;}
                    var destination=Find(bags,target);
                    if(destination==null){add("destination for "+rule.Category+" closed/replaced; read and reassign containers");continue;}
                    if(destination.FirstIndex!=0){add("destination for "+rule.Category+" is not on its first page");continue;}
                    BagBinding supply;if(settings.Destinations.TryGetValue("Spare Backpacks",out supply)&&destination.Capacity-Math.Max(destination.TotalSize,destination.Items.Length)<=1){bool nested=false;foreach(var child in destination.Items)if(child.Container)nested=true;if(!nested){if(destination.Items.Length>=destination.Capacity)add("destination for "+rule.Category+" is full with no nested backpack; free one slot for expansion");else add("spare backpacks unavailable or exhausted; last destination slot reserved for expansion");}} if(destination.Items.Length>=destination.Capacity)add("destination for "+rule.Category+" is full; expose a free slot or a recognized nested backpack");
                }
            }
            return reasons.Count>0 ? String.Join("; ",reasons.ToArray()) : items==0 ? "selected source bags contain no sortable items" : settings.KnownSortingItemIds.Count>0?"no remaining items for this category":"no eligible transfer; check source and destination assignments";
        }
        public static LootSortMove Next(LootSortSettings settings,ContainerSnapshot[] bags,HashSet<string> blocked) {
            foreach(var binding in settings.Sources) {
                var source=Find(bags,binding);if(source==null || source.FirstIndex!=0)continue;
                foreach(var item in source.Items) {
                    if(item.Container&&!settings.Rules.Exists(mapped=>mapped.ItemId==item.Id) || blocked.Contains(item.Instance??""))continue;
                    LootSortRule rule=settings.Rules.Find(r=>r.ItemId==item.Id);BagBinding target;
                    if(rule==null || !settings.Destinations.TryGetValue(rule.Category,out target))continue;
                    var destination=Find(bags,target);if(destination==null || destination.Id==source.Id || destination.FirstIndex!=0 || blocked.Contains("category:"+rule.Category))continue;
                    BagBinding supplyBinding;bool reserve=settings.Destinations.TryGetValue("Spare Backpacks",out supplyBinding);
                    int free=destination.Capacity-Math.Max(destination.TotalSize,destination.Items.Length);
                    if(reserve&&free<=1){
                        for(int n=destination.Items.Length-1;n>=0;n--){var nested=destination.Items[n];if(nested.Container&&!settings.KnownSortingItemIds.Contains(nested.Id)&&!settings.Rules.Exists(mapped=>mapped.ItemId==nested.Id))return new LootSortMove {Source=source,Destination=destination,Item=nested,Category=rule.Category,OpenChild=true};}
                        var supply=Find(bags,supplyBinding);
                        if(free==1&&supply!=null&&supply.FirstIndex==0&&supply.Id!=destination.Id)foreach(var spare in supply.Items)if(spare.Container&&!settings.KnownSortingItemIds.Contains(spare.Id)&&!settings.Rules.Exists(mapped=>mapped.ItemId==spare.Id)&&!blocked.Contains(spare.Instance??""))return new LootSortMove {Source=supply,Destination=destination,Item=spare,Category=rule.Category,Provision=true};
                        continue;
                    }
                    if(free>0)return new LootSortMove {Source=source,Destination=destination,Item=item,Category=rule.Category};
                    if(settings.OpenNested)foreach(var nested in destination.Items)
                        if(nested.Container && BackpackIds.Contains(nested.Id))return new LootSortMove {Source=source,Destination=destination,Item=nested,Category=rule.Category,OpenChild=true};
                }
            }
            return null;
        }
    }
    internal sealed class LootSortSession {
        readonly LootSortSettings settings;readonly IContainerData data;readonly Func<ContainerUiSnapshot> ui;readonly IWindowActionSink sink;readonly Action<string> log;
        readonly HashSet<string> blocked=new HashSet<string>();
        readonly Dictionary<string,int> depths=new Dictionary<string,int>();
        LootSortMove pending;long deadline,nextInput;int sourceBefore,destinationBefore;
        public bool DestinationBlocked {get;private set;} public bool HadFailures {get;private set;} string lastIdleReason;bool unsafeReported;
        public LootSortSession(LootSortSettings settings,IContainerData data,Func<ContainerUiSnapshot> ui,IWindowActionSink sink,Action<string> log){settings.Validate();this.settings=settings;this.data=data;this.ui=ui;this.sink=sink;this.log=log;}
        public string Tick(long now,Func<bool> valid,CancellationToken token) {
            sink.Check();token.ThrowIfCancellationRequested();var bags=data.Containers();
            if(pending!=null) {
                if(pending.OpenChild) {
                    // The server's open-container response creates a separate
                    // root item. Its address need not equal the inventory item
                    // clicked. Require the same window, expected type and a
                    // changed root/container identity, as in corpse navigation.
                    ContainerSnapshot child=null;foreach(var b in bags)if(b.Id==pending.Destination.Id && b.ItemId==pending.Item.Id && b.FirstIndex==0 && (b.Instance!=pending.Destination.Instance || b.ItemInstance!=pending.Destination.ItemInstance))child=b;
                    if(child!=null){settings.DestinationDepth++;var shared=new List<string>();foreach(var pair in settings.Destinations)if(pair.Value.Matches(pending.Destination))shared.Add(pair.Key);foreach(var category in shared){settings.Destinations[category]=BagBinding.From(child);int depth;depths.TryGetValue(category,out depth);depths[category]=depth+1;}log("Sorter: opened nested "+child.Name+" for "+String.Join(", ",shared.ToArray()));pending=null;nextInput=now+settings.InputDelayMs;return "pending";}
                } else {
                    var src=LootSortPlanner.Find(bags,BagBinding.From(pending.Source));var dst=LootSortPlanner.Find(bags,BagBinding.From(pending.Destination));
                    if(src!=null && dst!=null && sourceBefore-src.Count(pending.Item.Id)==pending.Item.Count && dst.Count(pending.Item.Id)-destinationBefore==pending.Item.Count) {
                        log(pending.Provision?"Sorter: spare backpack placed and verified for "+pending.Category:"Sorter verified: "+pending.Item.Id+" x"+pending.Item.Count+" -> "+pending.Category);pending=null;nextInput=now+settings.InputDelayMs;return "pending";
                    }
                }
                if(now<deadline)return "pending";
                blocked.Add((pending.OpenChild||pending.Provision) ? "category:"+pending.Category : pending.Item.Instance??"");
                HadFailures=true;if(pending.OpenChild||pending.Provision)DestinationBlocked=true;log("Sorter: result not confirmed; skipped "+pending.Category+" / item "+pending.Item.Id+". Check the bags before restarting.");pending=null;return "pending";
            }
            if(now<nextInput)return "pending";
            if(!valid()){if(!unsafeReported){log("Sorter waiting: stand still; no nearby monsters or HP loss; HP must be at least 40%.");unsafeReported=true;}return "waiting";}unsafeReported=false;
            var move=LootSortPlanner.Next(settings,bags,blocked);if(move==null){string reason=LootSortPlanner.IdleReason(settings,bags,blocked);if(lastIdleReason!=reason){log("Sorter idle: "+reason);lastIdleReason=reason;}return "idle";}lastIdleReason=null;
            int currentDepth;if(move.OpenChild && depths.TryGetValue(move.Category,out currentDepth) && currentDepth>=8){blocked.Add("category:"+move.Category);log("Sorter: nested bag limit reached for "+move.Category);return "pending";}
            try {
                SortingSlots.Ensure(move.OpenChild?move.Destination:move.Source,move.Item.Slot,move.OpenChild,ui,sink,valid,log,token);if(!move.OpenChild)SortingSlots.Ensure(move.Destination,move.Destination.Items.Length,true,ui,sink,valid,log,token);var config=new LootOptions {Enabled=true,AutomaticSlots=true,CorpseContainerId=move.OpenChild ? move.Destination.Id : move.Source.Id,DestinationContainerId=move.OpenChild ? move.Source.Id : move.Destination.Id,DestinationBagType=move.OpenChild ? move.Source.ItemId : move.Destination.ItemId,DestinationBagName=move.OpenChild ? move.Source.Name : move.Destination.Name};
                var input=new ContainerLootSink(sink,ui,config);
                if(move.OpenChild){input.Bind(move.Destination,move.Source);input.OpenChild(move.Item.Slot,valid,token);}
                else {input.Bind(move.Source,move.Destination);Point from,to;sourceBefore=move.Source.Count(move.Item.Id);destinationBefore=move.Destination.Count(move.Item.Id);if(!input.Transfer(move.Item.Slot,move.Destination.Items.Length,valid,token,out from,out to)){nextInput=now+500;return "pending";}}
                pending=move;deadline=now+5000;return "pending";
            } catch(SortingSlotUnavailableException e){HadFailures=true;DestinationBlocked=e.Destination;blocked.Add("category:"+move.Category);log("Sorter: "+e.Message);return "pending";} catch(InputTargetChangedException e){HadFailures=true;blocked.Add("category:"+move.Category);log("Sorter: "+e.Message);return "pending";}
            catch(InvalidOperationException e){HadFailures=true;sink.Check();blocked.Add("category:"+move.Category);log("Sorter: "+e.Message+" Reassign/expand the bag and restart sorting.");return "pending";}
        }
    }
}
