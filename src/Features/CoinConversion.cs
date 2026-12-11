using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    internal sealed class CoinConverter {
        readonly IClientData client;readonly IWindowActionSink sink;readonly Func<long> now;readonly Action<string> log;
        readonly Func<bool> enabled,platinum,allowed;
        readonly Dictionary<string,string> attempted=new Dictionary<string,string>();
        long nextScan,nextFailure;
        public CoinConverter(IClientData client,IWindowActionSink sink,Func<long> now,Action<string> log,Func<bool> enabled,Func<bool> platinum,Func<bool> allowed=null){
            this.client=client;this.sink=sink;this.now=now;this.log=log;this.enabled=enabled;this.platinum=platinum;this.allowed=allowed??delegate{return true;};
        }
        bool Safe(){
            if(!enabled()||!allowed())return false;
            var data=client as IWorldData;if(data==null)return false;
            var w=data.World();var p=w.Player;PlayerSafety.RequireAlive(p);
            if(p.Walking||p.Health*100/p.MaxHealth<50||w.TargetId!=0)return false;
            foreach(var c in w.Creatures)if(c.Kind=="monster"&&!c.Removed&&c.HealthPercent>0&&c.Z==p.Z&&Math.Max(Math.Abs(c.X-p.X),Math.Abs(c.Y-p.Y))<=8)return false;
            return true;
        }
        static string Root(ContainerSnapshot c){return c.Id+":"+c.Instance+":"+c.ItemInstance;}
        static string Fingerprint(ContainerItem item){return item.Id+":"+item.Count+":"+item.Instance;}
        bool Coin(ContainerItem item){return !item.Container&&item.Count==100&&(item.Id==3031||platinum()&&item.Id==3035);}
        public bool Tick(CancellationToken token){return Tick(token,false);}
        internal int ConvertPlatinumStacks(CancellationToken token){
            int clicks=0;
            while(clicks<256 && platinum() && Tick(token,true)){
                clicks++;
                // Allow the inventory to reflect the conversion before choosing another stack.
                for(int remaining=300;remaining>0;remaining-=10){
                    token.ThrowIfCancellationRequested();sink.Check();
                    if(token.WaitHandle.WaitOne(10))token.ThrowIfCancellationRequested();
                }
            }
            return clicks;
        }
        bool Tick(CancellationToken token,bool platinumOnly){
            token.ThrowIfCancellationRequested();if(!enabled()){attempted.Clear();nextScan=0;return false;}if(!platinumOnly&&now()<nextScan)return false;nextScan=now()+1000;
            if(sink==null||!VerifiedInput.Available(sink))return false;
            try{
                if(!Safe())return false;sink.Check();
                var containers=client as IContainerData;var ui=client as IContainerUiData;if(containers==null||ui==null)return false;
                bool any=false;foreach(var bag in containers.Containers())foreach(var item in bag.Items)if(Coin(item)){any=true;break;}
                if(!any){attempted.Clear();return false;}
                ContainerUiSnapshot snapshot;using(ActionWaitScope.Measure("Read","visible coin stacks"))snapshot=ui.ContainerUi();
                if(snapshot.ClientBounds.Size!=sink.ClientSize)return false;
                var liveKeys=new HashSet<string>();ContainerUiWindow selected=null;ContainerItem coin=null;Point point=Point.Empty;string chosenKey=null;
                foreach(var window in snapshot.Windows){
                    if(window.Container==null||!window.IdentityMatched||window.Transient||window.CorpseCandidate)continue;
                    foreach(var item in window.Container.Items){
                        if(!Coin(item)||String.IsNullOrEmpty(item.Instance))continue;
                        string key=Root(window.Container)+":"+item.Slot,fingerprint=Fingerprint(item);liveKeys.Add(key);string old;
                        if(attempted.TryGetValue(key,out old)&&old==fingerprint)continue;
                        ContainerUiSlot slot=null;foreach(var candidate in window.Slots)if(candidate.Slot==item.Slot){if(slot!=null)throw new InvalidOperationException("Duplicate coin slot.");slot=candidate;}
                        if(slot==null||!slot.IdentityMatched||!slot.Visible||!slot.Unobstructed||slot.ItemId!=item.Id||slot.Count!=100||slot.Bounds.Width<12||slot.Bounds.Height<12)continue;
                        if(coin==null && (!platinumOnly || item.Id==3035)){selected=window;coin=item;point=ContainerDragCheck.Centre(slot.Bounds);chosenKey=key;}
                    }
                }
                var stale=new List<string>();foreach(string key in attempted.Keys)if(!liveKeys.Contains(key))stale.Add(key);foreach(string key in stale)attempted.Remove(key);
                if(coin==null||attempted.Count>=256&&!attempted.ContainsKey(chosenKey))return false;
                VerifiedInput.Send(sink,point,VerifiedClickKind.CoinConvert,delegate{
                    token.ThrowIfCancellationRequested();if(!Safe())throw new InputTargetChangedException("Coin conversion yielded to movement, combat or another action.",null);
                    var fresh=ui.ContainerUi();if(fresh.ClientBounds.Size!=sink.ClientSize)throw new InputTargetChangedException("Coin window size changed.",null);
                    var window=ContainerDragCheck.Window(fresh,selected.Container);if(window.Transient||window.CorpseCandidate)throw new InputTargetChangedException("Coin source changed.",null);
                    var slot=ContainerDragCheck.ActualSlot(window,coin.Slot,point);ContainerItem current=null;
                    foreach(var item in window.Container.Items)if(item.Slot==coin.Slot){if(current!=null)throw new InputTargetChangedException("Duplicate coin item.",null);current=item;}
                    if(current==null||!Coin(current)||current.Instance!=coin.Instance||current.Id!=coin.Id||slot.ItemId!=coin.Id||slot.Count!=100)throw new InputTargetChangedException("Coin stack changed before the click.",null);
                },token);
                attempted[chosenKey]=Fingerprint(coin);
                // Drain visible stacks sooner; idle and unsuccessful scans stay at one second.
                nextScan=now()+300;
                log("Coin conversion: right-click sent to 100 "+(coin.Id==3031?"gold":"platinum")+" coins in "+selected.Container.Name+"; awaiting changed stack. Unchanged stacks are not clicked repeatedly.");
                return true;
            }catch(PlayerSafetyException){throw;}
            catch(InvalidOperationException e){sink.Check();if(now()>=nextFailure){nextFailure=now()+10000;log("Coin conversion deferred: "+e.Message);}return false;}
        }
    }
}
