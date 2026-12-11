using System;
using System.Collections.Generic;
using System.Threading;

namespace LuaActions {
    internal static class BackpackRebuildTests {
        sealed class Bag {
            static int serial;
            public readonly string Key="rebuild-"+(++serial);
            public Bag Parent;public bool Container=true;public int Type=2854,Count=1,Capacity=20;
            public readonly List<Bag> Items=new List<Bag>();
            public Bag Add(Bag child){child.Parent=this;Items.Add(child);return child;}
        }
        sealed class Port : IVialPackingPort {
            public readonly Bag Outer=new Bag(),Storage=new Bag();public readonly Dictionary<int,Bag> Views=new Dictionary<int,Bag>();
            public bool Prepend,FailAfterMove,SeparateRootObjects;public Action AfterMove;public int Moves;
            public int Opens,Closes,ToggledExisting;int nextWindow=3;
            public bool FailUiOnce,FailUiAlways;public int RecoveryBacks;
            public Port(){Outer.Add(Storage);Views[1]=Outer;Views[2]=Storage;}
            public ContainerSnapshot Read(int window){
                var bag=Views[window];var items=new List<ContainerItem>();
                foreach(var child in bag.Items)items.Add(new ContainerItem {Id=child.Type,Count=child.Count,Slot=items.Count,Container=child.Container,Instance=child.Key});
                return new ContainerSnapshot {Id=window,ItemId=bag.Type,Name="backpack",ItemInstance=bag.Key+(SeparateRootObjects?"-root-"+window:""),Instance="window-"+window+bag.Key,Capacity=bag.Capacity,TotalSize=items.Count,Items=items.ToArray()};
            }
            public ContainerSnapshot Open(ContainerSnapshot parent,ContainerItem child,CancellationToken token){token.ThrowIfCancellationRequested();if(Views[parent.Id]!=Storage&&(FailUiOnce||FailUiAlways)){FailUiOnce=false;throw new BackpackNavigationUnavailableException("simulated hidden item slot");}Views[parent.Id]=Views[parent.Id].Items[child.Slot];return Read(parent.Id);}
            public ContainerSnapshot Back(ContainerSnapshot child,ContainerSnapshot parent,CancellationToken token){token.ThrowIfCancellationRequested();Views[child.Id]=Views[child.Id].Parent;RecoveryBacks++;return Read(child.Id);}
            public void Move(ContainerSnapshot source,ContainerItem item,ContainerSnapshot destination,CancellationToken token){
                token.ThrowIfCancellationRequested();var from=Views[source.Id];var to=Views[destination.Id];var child=from.Items[item.Slot];
                if(child.Key!=item.Instance||to.Items.Count>=to.Capacity)throw new Exception("invalid mock transfer");
                for(var p=to;p!=null;p=p.Parent)if(p==child)throw new Exception("cyclic mock transfer");
                from.Items.RemoveAt(item.Slot);if(Prepend){to.Items.Insert(0,child);child.Parent=to;}else to.Add(child);Moves++;
                if(AfterMove!=null)AfterMove();if(FailAfterMove)throw new InvalidOperationException("lost transfer acknowledgement");
            }
            public BackpackRebuildPort NewWindowPort(){
                return new BackpackRebuildPort(this,delegate{var result=new List<ContainerSnapshot>();foreach(int window in Views.Keys)result.Add(Read(window));return result.ToArray();},
                    delegate(ContainerSnapshot parent,ContainerItem item,CancellationToken token){
                        token.ThrowIfCancellationRequested();var child=Views[parent.Id].Items[item.Slot];int old=-1;
                        foreach(var entry in Views)if(entry.Value==child){old=entry.Key;break;}
                        if(old>=0){Views.Remove(old);ToggledExisting++;return;}
                        Views[nextWindow++]=child;Opens++;
                    },delegate(ContainerSnapshot child,CancellationToken token){token.ThrowIfCancellationRequested();Views.Remove(child.Id);Closes++;},delegate{},1,2);
            }
        }
        static void Check(bool value,string text){if(!value)throw new Exception("Backpack rebuild: "+text);Console.WriteLine("PASS: backpack rebuild "+text);}
        static Bag Vials(Bag bag,int count){for(int i=0;i<count;i++)bag.Add(new Bag {Container=false,Type=2006});return bag;}
        static Bag Main(Port p,bool filled=false){var main=p.Storage.Add(new Bag());for(int i=0;i<20;i++){var group=main.Add(new Bag());for(int j=0;j<20;j++){var leaf=group.Add(new Bag());if(filled)Vials(leaf,20);}}return main;}
        static BackpackRebuild Session(Port p){return new BackpackRebuild(p,p.Read(1),p.Read(2),new HashSet<int>{2006});}
        static int VialCount(Bag bag){int count=0;foreach(var item in bag.Items)count+=item.Container?VialCount(item):item.Type==2006?item.Count:0;return count;}
        static void Bags(Bag root,List<Bag> list){foreach(var child in root.Items)if(child.Container){list.Add(child);Bags(child,list);}}
        static void Shape(Bag main){Check(main.Items.Count==20,"main has 20 holders");foreach(var group in main.Items){if(group.Items.Count!=20)throw new Exception("holder does not contain 20 backpacks");foreach(var leaf in group.Items)if(leaf.Items.Count!=0&&leaf.Items.Count!=20)throw new Exception("partial leaf entered rebuilt tree");}}
        public static void Run(){
            int readyReads=0;var readyPoint=BackpackRebuildPort.WaitForTarget(delegate{if(++readyReads<3)throw new BackpackNavigationUnavailableException("updating");return new System.Drawing.Point(10,20);},delegate{},CancellationToken.None,delegate{});
            Check(readyReads==3&&readyPoint.X==10,"transient UI mismatches retry observations before any click");
            using(var waitCancel=new CancellationTokenSource()){
                bool stopped=false;try{BackpackRebuildPort.WaitForTarget(delegate{waitCancel.Cancel();throw new BackpackNavigationUnavailableException("hidden");},delegate{},waitCancel.Token,delegate{});}catch(OperationCanceledException){stopped=true;}Check(stopped,"Stop cancels waiting for a visible navigation target");
            }
            var transient=new Port {FailUiOnce=true};Main(transient);var transientPlan=Session(transient);transientPlan.Scan(CancellationToken.None);
            Check(transient.Moves==0&&transient.Views[2]==transient.Storage&&transientPlan.MainBackpacks==1,"blocked deeper navigation returns to storage and successfully rescans once");
            var persistent=new Port {FailUiAlways=true};Main(persistent);bool persistentStopped=false;try{Session(persistent).Scan(CancellationToken.None);}catch(BackpackNavigationUnavailableException){persistentStopped=true;}
            Check(persistentStopped&&persistent.Moves==0&&persistent.Views[2]==persistent.Storage&&persistent.RecoveryBacks==2,"persistent visibility failure returns to the known root after two attempts");
            var blockedRun=new Port();var blockedMain=Main(blockedRun);Vials(blockedMain.Items[19].Items[19],20);var blockedPlan=Session(blockedRun);blockedPlan.Scan(CancellationToken.None);blockedRun.FailUiOnce=true;
            bool restoredRun=false;try{blockedPlan.Run(CancellationToken.None);}catch(BackpackNavigationUnavailableException){restoredRun=true;}
            Check(restoredRun&&blockedRun.Views[1]==blockedRun.Outer&&blockedRun.Views[2]==blockedRun.Storage&&blockedRun.Moves==0,"blocked rebuild navigation restores roots without replaying transfers");
            foreach(bool prepend in new[]{false,true}){
                var windows=new Port {SeparateRootObjects=true,Prepend=prepend};var main=Main(windows);Vials(main.Items[19].Items[19],20);windows.Storage.Add(Vials(new Bag(),7));
                var navigation=windows.NewWindowPort();var rebuild=new BackpackRebuild(navigation,windows.Read(1),windows.Read(2),new HashSet<int>{2006});
                rebuild.Scan(CancellationToken.None);
                Check(windows.ToggledExisting==0&&windows.Views.Count==2&&windows.Views[1]==windows.Outer&&windows.Views[2]==windows.Storage,"preview preserves both selected roots and closes only its temporary windows");
                Check(windows.Opens==windows.Closes&&windows.Moves==0,"preview follows new window IDs without moving items");
                rebuild.Run(CancellationToken.None);
                Check(windows.ToggledExisting==0&&windows.Views.Count==2&&VialCount(windows.Storage)==20&&windows.Outer.Items.Count==2,"rebuild reuses open roots without toggling them closed, "+(prepend?"prepend":"append"));
                Shape(windows.Storage.Items[0]);
            }
            var separate=new Port {SeparateRootObjects=true};Main(separate,true);var separatePlan=Session(separate);separatePlan.Scan(CancellationToken.None);separatePlan.Run(CancellationToken.None);
            Check(separatePlan.FullBackpacks==400&&separate.Moves==0,"separate parent-icon and open-root objects are linked through verified contents");
            var ambiguous=new Port {SeparateRootObjects=true};ambiguous.Outer.Add(new Bag());bool ambiguousRejected=false;
            try{Session(ambiguous).Scan(CancellationToken.None);}catch(InvalidOperationException){ambiguousRejected=true;}
            Check(ambiguousRejected&&ambiguous.Moves==0,"indistinguishable storage candidates stop before any transfer");
            foreach(bool prepend in new[]{false,true}){
                var p=new Port {Prepend=prepend};var main=Main(p);Vials(main.Items[19].Items[19],20);Vials(main.Items[18].Items[19],20);
                var partial=p.Storage.Add(Vials(new Bag(),7));
                var session=Session(p);session.Scan(CancellationToken.None);
                Check(p.Moves==0&&session.FullBackpacks==2&&session.PartialBackpacks==1,"preview scans without moving items");
                session.Run(CancellationToken.None);
                Check(p.Outer.Items.Contains(partial)&&partial.Items.Count==7,"partial backpack is preserved in outer bag");
                Check(p.Storage.Items.Count==1&&VialCount(p.Storage)==40&&VialCount(p.Outer)==47,"vials and backpacks are conserved");
                Shape(p.Storage.Items[0]);
                Check(VialCount(p.Storage.Items[0].Items[0].Items[0])==20&&VialCount(p.Storage.Items[0].Items[0].Items[1])==20,"full vial leaves are first with "+(prepend?"prepend":"append")+" insertion");
                Check(p.Views[1]==p.Outer&&p.Views[2]==p.Storage,"root windows are restored after completion");
            }
            var complete=new Port();Main(complete,true);var completePlan=Session(complete);completePlan.Scan(CancellationToken.None);completePlan.Run(CancellationToken.None);
            Check(completePlan.FullBackpacks==400&&VialCount(complete.Storage)==8000&&complete.Moves==0,"an already complete 8000-vial main needs no moves");
            var two=new Port {Prepend=true};var empty=Main(two);var second=Main(two);Vials(second.Items[19].Items[19],20);
            var twoPlan=Session(two);twoPlan.Scan(CancellationToken.None);twoPlan.Run(CancellationToken.None);
            Check(two.Storage.Items.Count==2&&VialCount(two.Storage.Items[0])==20&&VialCount(two.Storage.Items[1])==0,"first main receives filled leaves and later main is ready empty");Shape(two.Storage.Items[0]);Shape(two.Storage.Items[1]);
            var tangled=new Port {Prepend=true};var left=Main(tangled);var right=Main(tangled);var misplaced=right.Items[19];right.Items.RemoveAt(19);left.Items[0].Items[0].Add(misplaced);Vials(misplaced.Items[19],20);
            var tangledPlan=Session(tangled);tangledPlan.Scan(CancellationToken.None);tangledPlan.Run(CancellationToken.None);
            Check(tangled.Storage.Items.Count==2&&VialCount(tangled.Storage.Items[0])==20&&VialCount(tangled.Storage.Items[1])==0,"misnested holder is recovered from inside another leaf");Shape(tangled.Storage.Items[0]);Shape(tangled.Storage.Items[1]);
            for(int seed=1;seed<=6;seed++){
                var scrambled=new Port {Prepend=seed%2==0};var start=Main(scrambled);Main(scrambled);Vials(start.Items[19].Items[19],20);
                var bags=new List<Bag>();Bags(scrambled.Storage,bags);var random=new Random(seed);
                for(int shuffle=0;shuffle<150;shuffle++){
                    var item=bags[random.Next(bags.Count)];var destination=bags[random.Next(bags.Count)];
                    if(destination.Items.Count>=20||destination.Items.Exists(x=>!x.Container))continue;
                    bool cyclic=false;for(var p=destination;p!=null;p=p.Parent)if(p==item)cyclic=true;if(cyclic)continue;
                    item.Parent.Items.Remove(item);destination.Add(item);
                }
                var rebuilt=Session(scrambled);rebuilt.Scan(CancellationToken.None);rebuilt.Run(CancellationToken.None);
                Check(scrambled.Storage.Items.Count==2&&VialCount(scrambled.Storage.Items[0])==20&&VialCount(scrambled.Storage.Items[1])==0,"random shuffled nesting preserves full-first order, seed "+seed);Shape(scrambled.Storage.Items[0]);Shape(scrambled.Storage.Items[1]);
            }
            var foreign=new Port();foreign.Storage.Add(new Bag()).Add(new Bag {Container=false,Type=999});
            bool rejected=false;try{Session(foreign).Scan(CancellationToken.None);}catch(InvalidOperationException){rejected=true;}Check(rejected&&foreign.Moves==0,"foreign items abort preview before any move");
            var insufficient=new Port();for(int i=0;i<20;i++)insufficient.Storage.Add(Vials(new Bag(),20));
            rejected=false;try{Session(insufficient).Scan(CancellationToken.None);}catch(InvalidOperationException){rejected=true;}Check(rejected&&insufficient.Moves==0,"missing structural backpacks fail before moving items");
            var crowded=new Port();Main(crowded);for(int i=0;i<19;i++)crowded.Outer.Add(new Bag());
            rejected=false;try{Session(crowded).Scan(CancellationToken.None);}catch(InvalidOperationException){rejected=true;}Check(rejected&&crowded.Moves==0,"outer staging capacity is checked before moving");
            var lost=new Port();var shuffled=Main(lost);Vials(shuffled.Items[19].Items[19],20);var lostPlan=Session(lost);lostPlan.Scan(CancellationToken.None);lost.FailAfterMove=true;
            rejected=false;try{lostPlan.Run(CancellationToken.None);}catch(InvalidOperationException){rejected=true;}Check(rejected&&lost.Moves==1,"lost acknowledgement never repeats a transfer");
            var cancelled=new Port();var cancelMain=Main(cancelled);Vials(cancelMain.Items[19].Items[19],20);var cancelPlan=Session(cancelled);cancelPlan.Scan(CancellationToken.None);
            using(var token=new CancellationTokenSource()){
                cancelled.AfterMove=token.Cancel;bool stopped=false;try{cancelPlan.Run(token.Token);}catch(OperationCanceledException){stopped=true;}
                Check(stopped&&cancelled.Moves==1,"Stop prevents further transfers after the in-flight move");
            }
        }
    }
}
