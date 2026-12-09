using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;

namespace LuaActions
{
    public sealed class LootGrid
    {
        [DisplayName("First slot: X"),Description("Horizontal centre of the first visible item slot, in client pixels.")]
        public int X {get;set;}
        [DisplayName("First slot: Y"),Description("Vertical centre of the first visible item slot, in client pixels.")]
        public int Y {get;set;}
        [DisplayName("Columns"),Description("Number of visible columns. Scroll the container to the top.")]
        public int Columns {get;set;}
        [DisplayName("Visible rows"),Description("Number of fully visible rows. Only visible slots can be clicked.")]
        public int Rows {get;set;}
        [DisplayName("Slot spacing (pixels)"),Description("Distance between adjacent slot centres, horizontally and vertically.")]
        public int Spacing {get;set;}
        public LootGrid() {X=-1;Y=-1;Columns=4;Rows=5;Spacing=34;}
        public Point Slot(int n) {if(n<0 || n>=Columns*Rows) throw new InvalidOperationException("Item slot outside calibrated visible grid"); return new Point(X+(n%Columns)*Spacing,Y+(n/Columns)*Spacing);}
        public void Validate(int width,int height) {if(Columns<1 || Columns>12 || Rows<1 || Rows>40 || Spacing<16 || Spacing>100 || X<0 || Y<0 || Slot(Columns*Rows-1).X>=width || Slot(Columns*Rows-1).Y>=height) throw new ArgumentException("Calibrate both visible container grids within the client.");}
        public override string ToString() {return X+","+Y+"; "+Columns+" x "+Rows+" slots";}
    }
    public sealed partial class LootOptions
    {
        [Category("1. Corpse detection"),DisplayName("Corpse IDs"),Description("Recognize known corpse types on loaded tiles, including gold-only mode. Register corpses only. Leave empty to disable extra detection. Changes apply on the next start.")]
        public string KnownCorpseIds {get;set;}
        [Category("2. Loot selection"),DisplayName("Collect items"),Description("Transfer selected corpse items into the assigned destination bag. Configure items and both windows first. Gold right-click looting remains available when disabled.")]
        public bool Enabled {get;set;}
        [Category("2. Loot selection"),DisplayName("Loot special-monster extras even in gold-only mode"),Description("Normal corpses use gold right-click looting. Recognized special monsters also transfer extra items from corpses and nested bags into the destination.")]
        public bool SpecialLootWhenGoldOnly {get;set;}
        [Category("2. Loot selection"),DisplayName("Search nested bags"),Description("Search nested corpse bags in the same window using client slot and back-button data. Limited to four levels and 16 bags per attempt.")]
        public bool SearchNestedContainers {get;set;}
        [Category("2. Loot selection"),DisplayName("Item IDs (priority)"),Description("Selected item IDs. Each transfer is confirmed in the destination before the next item.")]
        public string ItemIds {get;set;}
        [Category("3. Container assignment"),DisplayName("Corpse window"),Description("Container window index used for newly opened corpses. Open a corpse, read containers and assign it.")]
        public int CorpseContainerId {get;set;}
        [Category("3. Container assignment"),DisplayName("Destination container"),Description("Container window index of your destination bag. It must differ from the corpse window.")]
        public int DestinationContainerId {get;set;}
        [Category("3. Container assignment"),DisplayName("Backpack type"),Description("Item type of the destination backpack. Saved on assignment and checked before transfers."),ReadOnly(true)]
        public int DestinationBagType {get;set;}
        [Browsable(false)]
        public string DestinationBagName {get;set;}
        [Browsable(false)]
        public LootGrid CorpseGrid {get;set;}
        [Browsable(false)]
        public LootGrid BagGrid {get;set;}
        [Browsable(false)]
        public int CloseX {get;set;}
        [Browsable(false)]
        public int CloseY {get;set;}
        // Retained for old settings/test adapters; live navigation reads the
        // back button from the explicitly assigned corpse window.
        [Browsable(false)]
        public int ParentX {get;set;}
        [Browsable(false)]
        public int ParentY {get;set;}
        [Browsable(false)]
        public int Width {get;set;}
        [Browsable(false)]
        public int Height {get;set;}
        [ScriptIgnore,Browsable(false)]
        public List<string> RuntimeNormalMonsterNames {get;set;}
        [ScriptIgnore,Browsable(false)] public List<int> RuntimeSortingItemIds {get;set;}
        public LootOptions() {KnownCorpseIds="6023, 6070, 10431, 18190, 18195, 18198, 18202";ItemIds="";CorpseContainerId=-1;DestinationContainerId=-1;CorpseGrid=new LootGrid();BagGrid=new LootGrid();CloseX=-1;CloseY=-1;ParentX=-1;ParentY=-1;SearchNestedContainers=true;RuntimeNormalMonsterNames=new List<string>();}
        public HashSet<int> KnownIds() {ValidateCorpseLearning();var ids=ParseIds(KnownCorpseIds,"Known corpse");foreach(var rule in MonsterRules ?? new List<MonsterLootRule>())foreach(var id in rule.CorpseIds)ids.Add(id);foreach(var c in LearnedCorpses ?? new List<LearnedCorpse>())ids.Add(c.Id);return ids;}
        public HashSet<int> SelectedIds() {
            if(RuntimeSortingItemIds!=null){var selected=new HashSet<int>();foreach(var id in RuntimeSortingItemIds){if(id<1||id>65535)throw new ArgumentException("Sorting loot IDs must be between 1 and 65535.");selected.Add(id);}return selected;}
            return ParseIds(ItemIds,"Loot");
        }
        public List<int> PriorityIds() {
            if(RuntimeSortingItemIds!=null){SelectedIds();var selected=new List<int>();foreach(var id in RuntimeSortingItemIds)if(!selected.Contains(id))selected.Add(id);return selected;}
            SelectedIds(); var result=new List<int>();
            foreach(var word in (ItemIds??"").Split(new[]{',',';',' ','\r','\n'},StringSplitOptions.RemoveEmptyEntries)) {
                int id=Int32.Parse(word); if(!result.Contains(id)) result.Add(id);
            }
            return result;
        }
        static HashSet<int> ParseIds(string value,string label) {
            var ids=new HashSet<int>();
            foreach(var word in (value??"").Split(new[]{',',';',' ','\r','\n'},StringSplitOptions.RemoveEmptyEntries)) {
                int id; if(!Int32.TryParse(word,out id) || id<1 || id>65535) throw new ArgumentException(label+" IDs must be numbers from 1 to 65535."); ids.Add(id);
            }
            if(ids.Count>128) throw new ArgumentException(label+": select at most 128 item types."); return ids;
        }
        public void Validate() {
            ValidateNamedRules();KnownIds();
            if(!Enabled && !SpecialLootWhenGoldOnly) return;
            var ids=Enabled ? SelectedIds() : new HashSet<int>();
            if(Enabled&&RuntimeSortingItemIds==null) foreach(var rule in MonsterRules ?? new List<MonsterLootRule>())foreach(var item in rule.Items)if(item.Selected) {
                if(item.ClientId==0)throw new ArgumentException(item.Name+": noch nicht im Clientkatalog erkannt. Unter Loot-Auswahl / Items die Client-Itemliste laden.");
                ids.Add(item.ClientId);
            }
            // Automatic special-variant loot is meaningful even with no normal
            // selections or explicit per-variant rule. Still validate both ends.
            if(CorpseContainerId<0 || CorpseContainerId>255 || DestinationContainerId<0 || DestinationContainerId>255 || CorpseContainerId==DestinationContainerId || DestinationBagType<1) throw new ArgumentException("Select separate corpse and destination containers.");
            if(AutomaticSlots)return;
            if(Width<100 || Height<100 || Width>16384 || Height>16384 || CloseX<0 || CloseY<0 || CloseX>=Width || CloseY>=Height) throw new ArgumentException("Capture the corpse close button and container grids.");
            CorpseGrid.Validate(Width,Height);BagGrid.Validate(Width,Height);
        }
        public LootOptions Copy() {
            var json=new JavaScriptSerializer();var copy=json.Deserialize<LootOptions>(json.Serialize(this));
            copy.RuntimeNormalMonsterNames=new List<string>(RuntimeNormalMonsterNames ?? new List<string>());copy.RuntimeSortingItemIds=RuntimeSortingItemIds==null?null:new List<int>(RuntimeSortingItemIds);return copy;
        }
        // The live setup enables this. Legacy adapters retain their explicit
        // calibration path; they must never pretend to provide native UI data.
        [Browsable(false)] public bool AutomaticSlots {get;set;}
        // A geometry sanity check, not a live widget lookup. A header button
        // in a different sidebar column must not navigate the destination bag.
        public bool IsCorpseHeaderPoint(int x,int y) {
            if(CorpseGrid==null || CorpseGrid.X<0 || CorpseGrid.Y<0 || CorpseGrid.Spacing<16 || CloseX<0 || CloseY<0)return false;
            int margin=Math.Max(24,CorpseGrid.Spacing);
            int left=Math.Min(CloseX,CorpseGrid.X)-margin;
            int right=Math.Max(CloseX,CorpseGrid.X+(CorpseGrid.Columns-1)*CorpseGrid.Spacing)+margin;
            return x>=0 && y>=0 && x<Width && y<Height && x>=left && x<=right && y<CorpseGrid.Y && Math.Abs(y-CloseY)<=margin;
        }
        public void AssignDestination(ContainerSnapshot container) {
            if(container==null || container.Id<0 || container.Id>255 || container.ItemId<1 ||
                (new ContainerUiWindow {Container=container}).CorpseCandidate || KnownIds().Contains(container.ItemId))
                throw new ArgumentException("Einen eigenen Zielrucksack auswaehlen, nicht das Corpse window.");
            // Open-container indices can change after reopening bags. A valid
            // explicit choice releases a conflicting stale assignment; it
            // never silently assigns the other role to a guessed window.
            if(container.Id==CorpseContainerId) {
                CorpseContainerId=-1;ResetCorpseCalibration();
            }
            if(DestinationContainerId!=container.Id || DestinationBagType!=container.ItemId) {
                // A different backpack cannot inherit another window's drop coordinates.
                BagGrid.X=-1;BagGrid.Y=-1;BagGrid.Spacing=0;
            }
            DestinationContainerId=container.Id;DestinationBagType=container.ItemId;DestinationBagName=container.Name;
        }
        bool DestinationMatches(ContainerSnapshot container) {
            if(container==null || container.Id==CorpseContainerId || container.ItemId!=DestinationBagType || (new ContainerUiWindow {Container=container}).CorpseCandidate)return false;
            return String.IsNullOrWhiteSpace(DestinationBagName) || String.Equals(DestinationBagName.Trim(),(container.Name??"").Trim(),StringComparison.OrdinalIgnoreCase);
        }
        // Container indices are assigned by open-window order and can change
        // after a client restart. Rebind only between transactions, and only
        // when type + saved name identify exactly one currently open bag.
        internal ContainerSnapshot ResolveDestination(ContainerSnapshot[] all,bool allowRebind,Action<string> log) {
            ContainerSnapshot current=null;foreach(var c in all)if(c.Id==DestinationContainerId){current=c;break;}
            if(DestinationMatches(current))return current;
            if(!allowRebind)return current;
            ContainerSnapshot match=null;int matches=0;
            foreach(var c in all)if(DestinationMatches(c)){match=c;matches++;}
            if(matches!=1)return current;
            int old=DestinationContainerId;DestinationContainerId=match.Id;
            if(log!=null)log("Loot destination bag recovered: "+(DestinationBagName??match.Name)+"; Window "+old+" -> "+match.Id+".");
            return match;
        }
        void ResetCorpseCalibration() {
            CorpseGrid.X=CorpseGrid.Y=-1;CorpseGrid.Spacing=0;
            CloseX=CloseY=ParentX=ParentY=-1;
        }
        public void AssignCorpse(ContainerSnapshot container) {
            if(container==null || container.Id<0 || container.Id>255 || container.ItemId<1 ||
                (!(new ContainerUiWindow {Container=container}).CorpseCandidate && !KnownIds().Contains(container.ItemId)))
                throw new ArgumentException("Select the opened corpse itself, not your own backpack or a nested bag.");
            if(container.Id==DestinationContainerId) {
                DestinationContainerId=-1;DestinationBagType=0;DestinationBagName=null;
                BagGrid.X=BagGrid.Y=-1;BagGrid.Spacing=0;
            }
            if(CorpseContainerId!=container.Id)ResetCorpseCalibration();
            CorpseContainerId=container.Id;
        }
        public static LootOptions Load(string root) {
            var path=Path.Combine(root,"loot-settings.json");
            var options=File.Exists(path) ? new JavaScriptSerializer().Deserialize<LootOptions>(File.ReadAllText(path)) : null;
            if(options==null) options=new LootOptions();
            // Persisted settings are an editable draft. Repair missing structure,
            // but preserve incomplete calibration and validate only before use.
            if(options.CorpseGrid==null) options.CorpseGrid=new LootGrid();
            if(options.BagGrid==null) options.BagGrid=new LootGrid();
            return options;
        }
        public void Save(string root) {var path=Path.Combine(root,"loot-settings.json");File.WriteAllText(path+".tmp",new JavaScriptSerializer().Serialize(this));if(File.Exists(path)) File.Replace(path+".tmp",path,path+".bak");else File.Move(path+".tmp",path);}
    }
    // One native gesture per Tick. Combat/healing can run between verification reads.
    public sealed class SelectiveLootSession
    {
        static readonly HashSet<string> OverlayFoodNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "meat","ham","dragon ham","fish","saltwater fish","salmon","northern pike","rainbow trout","green perch",
            "brown mushroom","white mushroom","red mushroom","dark mushroom","some mushrooms","mushroom",
            "bread","roll","cheese","egg","apple","banana","orange","pear","melon","pumpkin","carrot","tomato","corncob","grapes","blueberry","blueberries","cherry","cherries","coconut","cookie","cookies"
        };
        enum LootPhase { Idle, AwaitingOpen, SelectingItem, AwaitingFood, AwaitingTransfer, AwaitingClose, AwaitingChild, AwaitingParent, AwaitingCancelOpen, AwaitingCancelClose }
        sealed class ContainerFrame {
            public int Type; public string Name,Contents;
            public HashSet<int> VisitedSlots=new HashSet<int>();
        }
        readonly Stack<ContainerFrame> parents=new Stack<ContainerFrame>();
        ContainerFrame frame;
        int sourceType,childType,openedChildren;
        string sourceRootInstance;
        string retainedSourceInstance,retainedSourceRoot;
        int retainedSourceType,retainedCloseAttempts;
        long retainedCloseAt;
        readonly LootOptions config; readonly IContainerData data; readonly IWindowActionSink sink; readonly IItemDragSink transfer; readonly Action<string> log;
        readonly List<int> selected;
        readonly Dictionary<int,string> corpseFood;
        readonly int corpseFoodInterval;
        readonly HashSet<string> attemptedFood=new HashSet<string>();
        readonly HashSet<int> novelBaseline=new HashSet<int>();
        bool novelLoot;
        string novelMonster,novelBaselineMonster;
        string key,sourceInstance,destinationInstance,destinationRootInstance,basicOnlyReason; int corpseId,attempts;
        LootPhase phase;
        long started,deadline,nextCorpseFood; int movedId,beforeSource,beforeDestination,foodId,beforeFood;
        string foodName;
        long? readFailureSince;
        long? cleanupStarted;
        int clickRechecks;
        int openingRetries;
        public Action<string,long,bool> ResponseObserved;
        long phaseStarted;
        readonly List<string> relevantItems=new List<string>();
        readonly HashSet<int> windowsBeforeOpen=new HashSet<int>();
        public int VerifiedTransfers {get;private set;}
        public int ObservedCorpseId {get;private set;}
        public string ObservedCorpseName {get;private set;}
        public string RelevantItems {get{return String.Join(", ",relevantItems.ToArray());}}
        public string ActiveKey {get{return key ?? "";}}
        // Evidence for the exact successful opening only; retain it through
        // cleanup so callers can annotate that corpse even on terminal results.
        public string BasicLootKey {get;private set;}
        public string ActivePhase {get{return phase.ToString();}}
        public int SourceContainerId {get{return config.CorpseContainerId;}}
        // Once the assigned source window has been adopted, its root identity
        // is stronger evidence than the ground object's short-lived address.
        public bool HasOpenedSource {get{return key!=null && sourceInstance!=null && phase!=LootPhase.AwaitingOpen && phase!=LootPhase.AwaitingCancelOpen;}}
        public long Age(long now){return key==null ? 0 : Math.Max(0,now-started);}
        public bool Cancel(long now,CancellationToken token) {
            if(key==null)return true;
            token.ThrowIfCancellationRequested();sink.Check();
            if(!cleanupStarted.HasValue)cleanupStarted=now;
            // Cleanup must not hold an escape or combat movement indefinitely.
            // An unavailable/covered close button can also throw before the
            // close-attempt counter advances, so use an independent deadline.
            if(now-cleanupStarted.Value>=2500) {
                log("Loot cleanup unconfirmed after 2.5 seconds; unfinished corpse retained and movement released. Inspect and close the corpse window manually.");
                Clear();return true;
            }
            var all=data.Containers();var source=ResolveOpeningSource(all);var destination=Find(all,config.DestinationContainerId);
            AdoptReturnedParent(source);
            var guarded=sink as IContainerTransactionSink;if(guarded!=null)guarded.Bind(source,destination);
            if(phase==LootPhase.AwaitingCancelClose) {
                if(source==null || !Owns(source)) {log("Loot cleanup verified: interrupted corpse window is closed.");Clear();return true;}
                if(now>=deadline) {
                    if(attempts>=3) {
                        log("Loot cleanup unconfirmed after three close attempts; unfinished corpse retained and movement released. Inspect and close the corpse window manually.");
                        Clear();return true;
                    }
                    CloseSource(token,true);deadline=now+750;attempts++;
                    log("Loot cleanup retry: interrupted corpse window is still open; verified close sent again.");
                }
                return false;
            }
            if(phase==LootPhase.AwaitingOpen || phase==LootPhase.AwaitingCancelOpen) {
                if(source==null) {
                    if(phase!=LootPhase.AwaitingCancelOpen) {
                        phase=LootPhase.AwaitingCancelOpen;deadline=now+400;
                        log("Loot interaction interrupted after the corpse click; waiting briefly for its window so it can be closed safely.");
                    }
                    if(now<deadline)return false;
                    log("Loot cleanup finished: no corpse window appeared after the interrupted click.");Clear();return true;
                }
                if(source.ItemId!=corpseId) {
                    log("Loot interaction interrupted; unfinished corpse retained; no unrelated window closed.");Clear();return true;
                }
                Adopt(source);
            }
            if(Owns(source) && WindowValid()) {
                CloseSource(token,true);phase=LootPhase.AwaitingCancelClose;deadline=now+750;attempts=1;
                log("Loot interaction interrupted; unfinished corpse retained; owned container close sent and will be verified.");
                return false;
            }
            log("Loot interaction interrupted; unfinished corpse retained; no unrelated window closed.");Clear();return true;
        }
        // Compatibility for direct callers/tests. Production uses the timed,
        // repeatable cancellation handshake above.
        public void Cancel(CancellationToken token) {
            long now=Math.Max(0,started);
            if(!Cancel(now,token) && phase==LootPhase.AwaitingCancelClose)Cancel(now+1,token);
        }
        public SelectiveLootSession(LootOptions config,IContainerData data,IWindowActionSink sink,Action<string> log,Dictionary<int,string> corpseFood=null,int corpseFoodInterval=60000) {
            config.Validate();this.config=config.Copy();this.data=data;this.sink=sink;this.log=log;transfer=sink as IItemDragSink;selected=config.PriorityIds();
            this.corpseFood=corpseFood==null ? new Dictionary<int,string>() : new Dictionary<int,string>(corpseFood);
            if(corpseFoodInterval<10000 || corpseFoodInterval>3600000)throw new ArgumentException("Corpse food interval must be 10000-3600000 ms.");this.corpseFoodInterval=corpseFoodInterval;
            if(data==null || sink==null || transfer==null) throw new InvalidOperationException("Selective loot requires LIVE and container data.");
            if(!transfer.CanDrag)throw new InvalidOperationException(Native.DragBlockedMessage);
        }
        static ContainerSnapshot Find(ContainerSnapshot[] all,int id) {foreach(var c in all) if(c.Id==id) return c;return null;}
        ContainerSnapshot ResolveOpeningSource(ContainerSnapshot[] all) {
            var source=Find(all,config.CorpseContainerId);
            if(!config.AutomaticSlots || key==null ||
                (phase!=LootPhase.AwaitingOpen && phase!=LootPhase.AwaitingCancelOpen))return source;
            // An assigned number may now belong to a quiver/backpack. Only
            // windows absent before this click can belong to this transaction.
            ContainerSnapshot found=null;
            foreach(var c in all) {
                // Adopt only one newly opened window of the exact clicked type.
                // Pre-existing windows and the player's destination are excluded.
                if(c.Id==config.DestinationContainerId || windowsBeforeOpen.Contains(c.Id) || c.ItemId!=corpseId)continue;
                if(found!=null)return null;
                found=c;
            }
            if(found==null)return null;
            if(found.Id==config.CorpseContainerId)return found;
            var input=sink as IContainerSourceRebindSink;if(input==null)return null;
            int old=config.CorpseContainerId;input.RebindSource(old,found);config.CorpseContainerId=found.Id;
            log("Loot-Corpse window erkannt: Window "+old+" -> "+found.Id+" ("+found.Name+"); newly opened after the corpse click.");
            return found;
        }
        bool CompletePage(ContainerSnapshot c) {return c!=null && c.FirstIndex==0 && c.TotalSize==c.Items.Length;}
        bool WindowValid() {sink.Check();return config.AutomaticSlots || sink.ClientSize.Width==config.Width && sink.ClientSize.Height==config.Height;}
        void CloseSource(CancellationToken token,bool cleanup=false) {
            var slots=sink as IContainerSlotInput;
            if(config.AutomaticSlots) {if(slots==null)throw new InvalidOperationException("Automatic loot requires verified client UI data.");var cleanupSink=sink as IContainerCleanupSink;if(cleanup&&cleanupSink!=null)cleanupSink.CloseOwnedSource(token);else slots.CloseSource(token);}
            else sink.Click(config.CloseX,config.CloseY,"left",token);
        }
        // Explicit test entry: adopt only the already-open root corpse. The same
        // state machine then handles selection, child bags, transfers and close.
        public void BeginOpened(ContainerSnapshot source,ContainerSnapshot destination,long now) {
            if(key!=null)throw new InvalidOperationException("Loot transaction already active.");
            if(destination!=null)destination=config.ResolveDestination(new[]{source,destination},true,log);
            if(!WindowValid() || source==null || destination==null || source.Id!=config.CorpseContainerId || destination.Id!=config.DestinationContainerId || destination.ItemId!=config.DestinationBagType || !CompletePage(source) || !CompletePage(destination))throw new InvalidOperationException("Loot test: the assigned corpse and destination bag must be fully open.");
            var guarded=sink as IContainerTransactionSink;if(guarded!=null)guarded.Bind(source,destination);
            var label=new ContainerUiWindow {Container=source};
            if(!label.CorpseCandidate && !config.KnownIds().Contains(source.ItemId))throw new InvalidOperationException("Loot-Test: Im Corpse window ist keine erkannte Leiche. Die Leiche selbst oeffnen, keine Untertasche.");
            relevantItems.Clear();key="opened-test";corpseId=source.ItemId;started=now;destinationInstance=destination.Instance;destinationRootInstance=destination.ItemInstance;VerifiedTransfers=0;
            Adopt(source);frame=new ContainerFrame {Type=source.ItemId,Name=source.Name};phase=LootPhase.SelectingItem;
            selected.Clear();if(config.Enabled || !config.SpecialLootWhenGoldOnly)selected.AddRange(config.PriorityIds(null,corpseId,source.Name));
            ConfigureNovelLoot(null,corpseId,source.Name);
            log("Loot-Test: "+source.Name+" -> "+destination.Name+"; "+selected.Count+" selected item types.");LogContents(source);
            if(selected.Count==0 && !novelLoot)log("Loot test: for "+LootCatalog.NormalizeMonster(source.Name)+" no items are selected. Select this monster and the desired items under Looting / Items.");
        }
        public string TickOpened(long now,Func<bool> valid,CancellationToken token) {return Tick("opened-test",corpseId,now,delegate {return false;},valid,token);}
        void Clear() {key=null;sourceInstance=null;sourceRootInstance=null;destinationInstance=null;destinationRootInstance=null;basicOnlyReason=null;phase=LootPhase.Idle;attempts=0;clickRechecks=0;readFailureSince=null;cleanupStarted=null;parents.Clear();frame=null;openedChildren=0;novelLoot=false;novelMonster=novelBaselineMonster=null;novelBaseline.Clear();attemptedFood.Clear();foodId=beforeFood=0;foodName=null;windowsBeforeOpen.Clear();}
        bool Owns(ContainerSnapshot c) {return c!=null && c.Instance==sourceInstance && c.ItemId==sourceType && c.ItemInstance==sourceRootInstance;}
        void AdoptReturnedParent(ContainerSnapshot source){if(phase!=LootPhase.AwaitingParent||parents.Count==0||source==null||Owns(source)||!CompletePage(source))return;var expected=parents.Peek();if(source.ItemId!=expected.Type||source.Name!=expected.Name||Contents(source)!=expected.Contents)return;frame=parents.Pop();Adopt(source);phase=LootPhase.SelectingItem;log("Loot returned to: "+source.Name+"; matched parent retained through interruption.");}
        void Adopt(ContainerSnapshot c) {
            sourceInstance=c.Instance;sourceRootInstance=c.ItemInstance;sourceType=c.ItemId;
            if(retainedSourceInstance!=c.Instance || retainedSourceRoot!=c.ItemInstance)retainedCloseAttempts=0;
            retainedSourceInstance=c.Instance;retainedSourceRoot=c.ItemInstance;retainedSourceType=c.ItemId;
        }
        void LogContents(ContainerSnapshot c) {
            AddNovelItems(c);
            var entries=new List<string>();
            foreach(var item in c.Items) {
                string itemName=config.ItemName(item.Id) ?? "item "+item.Id;
                entries.Add(itemName+" x"+item.Count+(corpseFood.ContainsKey(item.Id) && !item.Container ? " [food direct]" : selected.Contains(item.Id) ? " [selected]" : " [not selected]"));
                if(!item.Container && selected.Contains(item.Id) && !corpseFood.ContainsKey(item.Id) && !OverlayFoodNames.Contains(itemName.Trim())) {
                    string alert=item.Count>1 ? itemName+" x"+item.Count : itemName;
                    if(!relevantItems.Contains(alert))relevantItems.Add(alert);
                }
            }
            log("Loot contents: "+c.Name+"; "+(entries.Count==0 ? "empty" : String.Join(", ",entries.ToArray()))+"; active selected types="+selected.Count+".");
        }
        void ConfigureNovelLoot(string monster,int id,string containerName)
        {
            HashSet<int> ids;
            novelLoot=config.TryNovelLoot(monster,id,containerName,out novelMonster,out novelBaselineMonster,out ids);
            novelBaseline.Clear();foreach(int item in ids)novelBaseline.Add(item);
            if(novelLoot)log("Variant loot: "+novelMonster+" compared with "+novelBaselineMonster+"; collecting non-container item types absent from the base loot table.");
        }
        void AddNovelItems(ContainerSnapshot source)
        {
            if(!novelLoot || source==null)return;
            var first=new List<int>();
            foreach(var item in source.Items)if(!item.Container && !novelBaseline.Contains(item.Id) && !selected.Contains(item.Id) && !first.Contains(item.Id))first.Add(item.Id);
            // Rare-only types are moved before general or explicitly selected
            // loot. Preserve their visible slot order while promoting them.
            for(int i=first.Count-1;i>=0;i--)selected.Insert(0,first[i]);
        }
        static string Contents(ContainerSnapshot c) {
            var signature=new System.Text.StringBuilder();
            foreach(var i in c.Items)signature.Append(i.Slot).Append(':').Append(i.Id).Append(':').Append(i.Count).Append(':').Append(i.Container).Append(';');
            return signature.ToString();
        }
        string Defer(string message,ContainerSnapshot source,CancellationToken token) {
            log("Loot pending: "+message);
            // Only close the window this transaction actually opened.
            if(Owns(source) && WindowValid()) CloseSource(token,true);
            Clear();return "deferred";
        }
        string DestinationIssue(ContainerSnapshot dest) {
            if(dest==null)return "destination window "+config.DestinationContainerId+" is closed; reopen the configured loot backpack";
            if(dest.ItemId!=config.DestinationBagType)return "destination window "+dest.Id+" now shows "+dest.Name+" (type "+dest.ItemId+") instead of saved backpack type "+config.DestinationBagType+"; reopen the loot backpack and check the corpse/backpack window assignments";
            if(!CompletePage(dest))return "destination window "+dest.Id+" is paged or not fully loaded (first="+dest.FirstIndex+", total="+dest.TotalSize+", read="+dest.Items.Length+")";
            return null;
        }
        public string Tick(string corpseKey,int itemId,long now,Func<bool> open,Func<bool> worldValid,CancellationToken token,string monsterName=null)
        {
            try {
                var previous=phase;int transfers=VerifiedTransfers;long previousDeadline=deadline;
                var result=TickCore(corpseKey,itemId,now,open,worldValid,token,monsterName);clickRechecks=0;
                if(ResponseObserved!=null){
                    if((previous==LootPhase.AwaitingOpen||previous==LootPhase.AwaitingChild||previous==LootPhase.AwaitingParent)&&phase!=previous&&result!="deferred"&&result!="busy")ResponseObserved("Window",now-phaseStarted,true);
                    if(previous==LootPhase.AwaitingTransfer&&VerifiedTransfers>transfers)ResponseObserved("Transfer",now-phaseStarted,true);
                    if(result=="deferred"&&now>=previousDeadline&&(previous==LootPhase.AwaitingOpen||previous==LootPhase.AwaitingTransfer))ResponseObserved(previous==LootPhase.AwaitingOpen?"Window":"Transfer",now-phaseStarted,false);
                }
                if(previous!=phase||VerifiedTransfers>transfers)phaseStarted=now;
                return result;
            } catch(InputTargetChangedException e) {
                sink.Check();token.ThrowIfCancellationRequested();
                log("Loot click recheck pending: "+e.Message);
                if(key!=null && ++clickRechecks<2 && now-started<=15000)return "pending";
                // A rejected press sent no click. Re-read and close only the
                // container still owned by this transaction before deferring.
                try {Cancel(token);}
                catch(InputTargetChangedException closeError) {log("Loot close pending: "+closeError.Message);}
                Clear();return "deferred";
            }
        }
        string TickCore(string corpseKey,int itemId,long now,Func<bool> open,Func<bool> worldValid,CancellationToken token,string monsterName)
        {
            token.ThrowIfCancellationRequested();
            if(!WindowValid()) return Defer("client size changed; recalibrate loot windows",null,token);
            // No container scan or input is needed for another corpse while
            // the current bounded transaction owns the calibrated window.
            if(key!=null && key!=corpseKey && now-started<=15000) return "busy";
            ContainerSnapshot[] all;
            try {all=data.Containers();} catch(InvalidOperationException e) {
                if(key!=null && now-started<=15000) {
                    if(!readFailureSince.HasValue) {readFailureSince=now;log("Loot data temporarily unavailable; retaining the active transaction: "+e.Message);}
                    if(now-readFailureSince.Value<1500) return "pending";
                }
                log("Loot data unavailable; transaction deferred. Inspect the corpse window if it is still open: "+e.Message);
                Clear();return "deferred";
            }
            readFailureSince=null;
            var source=ResolveOpeningSource(all);var dest=config.ResolveDestination(all,key==null,log);
            var guarded=sink as IContainerTransactionSink;if(guarded!=null)guarded.Bind(source,dest);
            if(key!=null && now-started>15000) return Defer("container transaction timed out",source,token);
            if(key!=null && key!=corpseKey) return "busy";
            var destinationIssue=DestinationIssue(dest);
            // Optional item transfers must not suppress the game's basic corpse
            // right-click. An existing item transaction still defers normally;
            // only a new attempt may use the opening-and-cleanup-only path.
            if(key!=null && basicOnlyReason==null && destinationIssue!=null)return Defer(destinationIssue,source,token);
            if(key==null) {
                if(source!=null) {
                    if(config.AutomaticSlots && source.Id!=config.DestinationContainerId &&
                        now>=started && now-started<60000 &&
                        !String.IsNullOrEmpty(retainedSourceInstance) && !String.IsNullOrEmpty(retainedSourceRoot) &&
                        source.Instance==retainedSourceInstance && source.ItemInstance==retainedSourceRoot && source.ItemId==retainedSourceType &&
                        retainedCloseAttempts<3) {
                        if(now<retainedCloseAt)return "deferred";
                        Adopt(source);CloseSource(token,true);retainedCloseAttempts++;retainedCloseAt=now+750;
                        log("Loot recovery: close sent for previously owned corpse window "+source.Id+"; attempt "+retainedCloseAttempts+"/3. New corpse remains pending.");
                        Clear();return "deferred";
                    }
                    bool corpseWindow=new ContainerUiWindow {Container=source}.CorpseCandidate || config.KnownIds().Contains(source.ItemId) || source.ItemId==itemId;
                    if(!config.AutomaticSlots || !(sink is IContainerSourceRebindSink) || corpseWindow)
                        return Defer("assigned corpse window "+source.Id+" is already open: "+source.Name+" (type "+source.ItemId+"); close the corpse or reassign its window before starting this loot attempt",null,token);
                    log("Loot: assigned window "+source.Id+" contains "+source.Name+" (type "+source.ItemId+"); leaving it untouched and waiting for a new corpse window after the click.");
                }
                relevantItems.Clear();key=corpseKey;corpseId=itemId;started=now;basicOnlyReason=destinationIssue;destinationInstance=dest==null?null:dest.Instance;destinationRootInstance=dest==null?null:dest.ItemInstance;
                windowsBeforeOpen.Clear();foreach(var c in all)windowsBeforeOpen.Add(c.Id);
                if(!worldValid() || !open()) {Clear();return "deferred";}
                BasicLootKey=corpseKey;
                if(basicOnlyReason!=null)log("Loot: basic corpse right-click sent; selected item transfer deferred: "+basicOnlyReason+". Item collection remains unverified.");
                openingRetries=0;phase=LootPhase.AwaitingOpen;deadline=now+2000;return "pending";
            }
            if(basicOnlyReason==null && (dest.Instance!=destinationInstance || dest.ItemInstance!=destinationRootInstance)) return Defer("destination bag was replaced",source,token);
            if(phase==LootPhase.AwaitingClose) {
                if(source==null) {
                    bool basicOnly=basicOnlyReason!=null;Clear();
                    if(basicOnly){log("Loot: basic corpse window closed; selected item collection remains unverified and queued for retry.");return "basic-only";}
                    log("Loot verified: no selected items remain in the checked corpse containers.");return "complete";
                }
                if(!Owns(source)) {Clear();return "deferred";}
                if(now>=deadline) {
                    if(attempts<2){CloseSource(token,true);attempts++;deadline=now+750;log("Loot close retry: owned corpse window is still open; attempt "+(attempts+1)+"/3.");return "pending";}
                    return Defer("corpse window did not close after three attempts; check that its close button is visible",null,token);
                }
                return "pending";
            }
            if(phase==LootPhase.AwaitingOpen) {
                if(source==null) {
                    if(now>=deadline) {
                        bool possibleWindow=false;
                        foreach(var candidate in all)if(candidate.Id!=config.DestinationContainerId&&(candidate.ItemId==corpseId||!windowsBeforeOpen.Contains(candidate.Id)))possibleWindow=true;
                        if(config.AutomaticSlots&&openingRetries==0&&!possibleWindow&&now-started<4000&&worldValid()) {
                            openingRetries++;
                            if(open()){deadline=now+1000;log("Loot opening retry: no corpse window appeared; fresh corpse and player checks passed. One final right-click sent.");return "pending";}
                        }
                        return Defer("corpse container did not open in the assigned window "+config.CorpseContainerId+"; no unique newly opened window matched item "+corpseId,null,token);
                    }
                    return "pending";
                }
                if(source.ItemId!=corpseId) return Defer("opened container does not match the corpse",null,token);
                Adopt(source);frame=new ContainerFrame {Type=source.ItemId,Name=source.Name};phase=LootPhase.SelectingItem;
                if((new ContainerUiWindow {Container=source}).CorpseCandidate) {
                    ObservedCorpseId=source.ItemId;ObservedCorpseName=LootCatalog.NormalizeMonster(source.Name);
                }
                if(basicOnlyReason==null) {
                    selected.Clear();if(config.Enabled || !config.SpecialLootWhenGoldOnly)selected.AddRange(config.PriorityIds(monsterName,corpseId,source.Name));
                    ConfigureNovelLoot(monsterName,corpseId,source.Name);
                    log("Corpse contents read: "+source.Name+"; "+source.Items.Length+" item slots.");
                    LogContents(source);
                }
            }
            if(basicOnlyReason!=null) {
                // Keep rejected close retries on this opening-only path too.
                // No selected items, food, or child bags may use this attempt.
                if(!Owns(source))return Defer("basic corpse window closed or changed; selected items remain pending",null,token);
                CloseSource(token);phase=LootPhase.AwaitingClose;attempts=0;deadline=now+1500;return "pending";
            }
            if(phase==LootPhase.AwaitingChild || phase==LootPhase.AwaitingParent) {
                if(!worldValid()){AdoptReturnedParent(source);return Defer("player/corpse position changed during container navigation",Owns(source) ? source : null,token);}
                if(source==null || Owns(source)) {
                    if(now>=deadline)return Defer("bag navigation not confirmed in the corpse window; check same-window opening and the visible back button",source,token);
                    return "pending";
                }
                if(!CompletePage(source))return Defer("nested container has unread pages",null,token);
                if(phase==LootPhase.AwaitingChild) {
                    if(source.ItemId!=childType)return Defer("opened bag does not match the clicked item",null,token);
                    frame=new ContainerFrame {Type=source.ItemId,Name=source.Name};
                    log("Loot bag opened: "+source.Name+"; depth "+parents.Count+"; keeping corpse monster selection.");
                    LogContents(source);
                } else {
                    var expected=parents.Peek();
                    if(source.ItemId!=expected.Type || source.Name!=expected.Name || Contents(source)!=expected.Contents)
                        return Defer("parent contents changed unexpectedly; remaining bags not verified",null,token);
                    frame=parents.Pop();log("Loot returned to: "+source.Name);
                }
                Adopt(source);phase=LootPhase.SelectingItem;
            }
            if(!Owns(source)) return Defer("corpse container closed or changed",null,token);
            if(!CompletePage(source)) return Defer("corpse has unread pages; inspect remaining pages manually",source,token);
            if(!worldValid()) return Defer("player/corpse position changed during looting",source,token);
            if(phase==LootPhase.AwaitingFood) {
                if(source.Count(foodId)<beforeFood) {
                    log("Loot-Food: "+foodName+" direkt aus "+source.Name+" gegessen.");nextCorpseFood=now+corpseFoodInterval;phase=LootPhase.SelectingItem;attempts=0;
                } else if(now>=deadline) {
                    // Fullness or a rejected server-side use must never hold the
                    // corpse or route. The exact item instance remains marked
                    // for this transaction, so it is not clicked repeatedly.
                    log("Loot food: consumption of "+foodName+" not confirmed; continuing without repeating the food click.");nextCorpseFood=now+Math.Min(corpseFoodInterval,10000);phase=LootPhase.SelectingItem;attempts=0;
                } else return "pending";
            }
            if(phase==LootPhase.AwaitingTransfer) {
                if(source.Count(movedId)<beforeSource && dest.Count(movedId)>beforeDestination) {VerifiedTransfers++;log("Loot transfer verified: item "+movedId+" arrived in destination bag.");phase=LootPhase.SelectingItem;attempts=0;}
                else {if(now>=deadline) {
                    log("Loot transfer not confirmed: item "+movedId+"; source "+beforeSource+" -> "+source.Count(movedId)+"; target window "+dest.Id+" ("+dest.Name+") "+beforeDestination+" -> "+dest.Count(movedId)+". Check the assigned backpack, visible destination slot, scrolling and any quantity popup.");
                    sink.TryCancelWalk();return Defer("item transfer not confirmed; check target window, visible free slots and any quantity popup",source,token);
                }return "pending";}
            }
            if(corpseFood.Count>0 && now>=nextCorpseFood) {
                ContainerItem meal=null;string label=null;
                foreach(var item in source.Items) {
                    string name;if(!item.Container && corpseFood.TryGetValue(item.Id,out name) && !attemptedFood.Contains(item.Id+"@"+item.Instance)) {meal=item;label=name;break;}
                }
                if(meal!=null) {
                    var plannedMeal=meal;attemptedFood.Add(meal.Id+"@"+meal.Instance);beforeFood=source.Count(meal.Id);foodId=meal.Id;foodName=label;
                    Func<bool> validateFood=delegate {
                        if(!WindowValid() || !worldValid())return false;
                        var fresh=data.Containers();var live=Find(fresh,config.CorpseContainerId);var target=Find(fresh,config.DestinationContainerId);
                        if(!Owns(live) || !CompletePage(live) || target==null || target.Instance!=destinationInstance || target.ItemInstance!=destinationRootInstance)return false;
                        foreach(var item in live.Items)if(item.Slot==plannedMeal.Slot)return item.Id==plannedMeal.Id && item.Instance==plannedMeal.Instance && item.Count==plannedMeal.Count && !item.Container;
                        return false;
                    };
                    try {
                        if(config.AutomaticSlots) {
                            var slots=sink as IContainerSlotInput;if(slots==null)throw new InvalidOperationException("Automatic loot requires verified client UI data.");
                            slots.UseItem(meal.Slot,meal.Id,meal.Instance,validateFood,token);
                        } else {
                            Point point=config.CorpseGrid.Slot(meal.Slot);
                            if(!validateFood())throw new InputTargetChangedException("Loot food: item slot changed.",null);
                            sink.Click(point.X,point.Y,"right",token);
                        }
                    }
                    catch(InvalidOperationException e) {
                        log("Loot-Food Eingabe verworfen: "+e.Message);nextCorpseFood=now+Math.Min(corpseFoodInterval,10000);phase=LootPhase.SelectingItem;return "pending";
                    }
                    phase=LootPhase.AwaitingFood;deadline=now+1000;log("Loot food: right-click on "+foodName+" in "+source.Name+" sent; verifying consumption.");return "pending";
                }
            }
            ContainerItem wanted=null;
            foreach(var id in selected) {
                foreach(var item in source.Items) if(item.Id==id && !corpseFood.ContainsKey(item.Id)) {wanted=item;break;}
                if(wanted!=null) break;
            }
            if(wanted==null) {
                // A global corpse-food list must not turn every ordinary corpse
                // into a recursive bag search. Food that is directly visible in
                // the current corpse level is still used above. Descend only
                // when this monster has explicitly selected loot, or when the
                // confirmed special-variant policy needs to discover rare types.
                if(config.SearchNestedContainers && (selected.Count>0 || novelLoot)) {
                    ContainerItem child=null;
                    foreach(var item in source.Items)if(item.Container && !frame.VisitedSlots.Contains(item.Slot)) {child=item;break;}
                    if(child!=null) {
                        if(!(sink is IContainerParentNavigation) && !config.IsCorpseHeaderPoint(config.ParentX,config.ParentY))
                            return Defer("bag inside corpse: calibrate 'Zurueck-Pfeil' in the CORPSE window header, not the destination backpack",source,token);
                        if(parents.Count>=4 || openedChildren>=16)return Defer("nested bag search limit reached; contents not fully checked",source,token);
                        Point point;
                        try {point=config.AutomaticSlots ? Point.Empty : config.CorpseGrid.Slot(child.Slot);}catch(InvalidOperationException e){return Defer(e.Message,source,token);}
                        ContainerSnapshot[] fresh;
                        try {fresh=data.Containers();}catch(InvalidOperationException e) {
                            if(++attempts==1)log("Loot bag recheck pending: "+e.Message);
                            return "pending";
                        }
                        var freshSource=Find(fresh,config.CorpseContainerId);var freshDest=Find(fresh,config.DestinationContainerId);
                        if(!WindowValid() || !worldValid() || !Owns(freshSource) || !CompletePage(freshSource) ||
                            freshDest==null || freshDest.Instance!=destinationInstance || freshDest.ItemInstance!=destinationRootInstance || child.Slot>=freshSource.Items.Length ||
                            freshSource.Items[child.Slot].Instance!=child.Instance || freshSource.Items[child.Slot].Id!=child.Id || !freshSource.Items[child.Slot].Container)
                            return Defer("bag slot changed before opening",null,token);
                        var timed=sink as ILootClickSink;
                        if(config.AutomaticSlots) {
                            var slots=sink as IContainerSlotInput;if(slots==null)throw new InvalidOperationException("Automatic loot requires verified client UI data.");slots.OpenChild(child.Slot,token);
                        } else if(timed!=null)timed.LootClick(point.X,point.Y,token);else sink.Click(point.X,point.Y,"right",token);
                        frame.Contents=Contents(freshSource);frame.VisitedSlots.Add(child.Slot);parents.Push(frame);childType=child.Id;openedChildren++;
                        phase=LootPhase.AwaitingChild;deadline=now+1500;return "pending";
                    }
                }
                if(parents.Count>0) {
                    var navigation=sink as IContainerParentNavigation;
                    if(navigation!=null)navigation.ReturnToParent(token);else sink.Click(config.ParentX,config.ParentY,"left",token);
                    phase=LootPhase.AwaitingParent;deadline=now+1500;return "pending";
                }
                CloseSource(token);phase=LootPhase.AwaitingClose;attempts=0;deadline=now+1500;return "pending";
            }
            if(dest.Items.Length>=dest.Capacity) return Defer("destination bag full",source,token);
            Point from,to;
            try {from=config.AutomaticSlots ? Point.Empty : config.CorpseGrid.Slot(wanted.Slot);to=config.AutomaticSlots ? Point.Empty : config.BagGrid.Slot(dest.Items.Length);} catch(InvalidOperationException e) {return Defer(e.Message,source,token);}
            var planned=wanted;int destSlot=dest.Items.Length;
            Func<bool> validate=delegate {
                if(!WindowValid() || !worldValid()) return false;
                var fresh=data.Containers();var a=Find(fresh,config.CorpseContainerId);var b=Find(fresh,config.DestinationContainerId);
                return CompletePage(a) && CompletePage(b) && Owns(a) && b.Instance==destinationInstance && b.ItemInstance==destinationRootInstance && b.Items.Length==destSlot && b.Items.Length<b.Capacity && a.Items.Length>planned.Slot && a.Items[planned.Slot].Instance==planned.Instance && a.Items[planned.Slot].Id==planned.Id && a.Items[planned.Slot].Count==planned.Count;
            };
            beforeSource=source.Count(wanted.Id);beforeDestination=dest.Count(wanted.Id);movedId=wanted.Id;
            bool sent;
            try {
                if(config.AutomaticSlots) {
                    var slots=sink as IContainerSlotInput;if(slots==null)throw new InvalidOperationException("Automatic loot requires verified client UI data.");
                    sent=slots.Transfer(wanted.Slot,destSlot,validate,token,out from,out to);
                } else sent=transfer.Drag(from.X,from.Y,to.X,to.Y,validate,token);
            }
            catch(InvalidOperationException e) {
                sink.Check(); // Focus/window failures retain their normal pause/stop behavior.
                log("Loot transfer recheck pending: "+e.Message);
                if(++attempts>=2) return Defer("container rechecks failed twice; selected items remain pending",source,token);
                return "pending";
            }
            if(!sent) {
                if(++attempts>=2) return Defer("transfer inputs rejected twice",source,token);
                return "pending";
            }
            phase=LootPhase.AwaitingTransfer;deadline=now+1500;log("Loot transfer sent: item "+wanted.Id+" x"+wanted.Count+"; target window "+dest.Id+" ("+dest.Name+"), slot "+(destSlot+1)+", drop "+to.X+","+to.Y+"; awaiting both container updates.");return "pending";
        }
    }
}
