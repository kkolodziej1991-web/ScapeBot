using System;
using System.Drawing;
using System.Text;
using System.Threading;

namespace LuaActions {
    internal sealed class RouteToolInput {
        sealed class Changed : InvalidOperationException {public Changed(string message):base(message){}}
        sealed class Tool {
            public ContainerSnapshot Bag;
            public ContainerItem Item;
            public Point Point;
        }
        bool cleanupPending;
        public string LastFailure {get;private set;}
        static Tool Find(IContainerUiData source,int itemId,Size size) {
            var ui=source.ContainerUi();
            if(ui.ClientBounds.Size!=size)throw new Changed("The client size changed while reading the rope/tool.");
            Tool found=null;
            foreach(var window in ui.Windows) {
                if(window.Container==null||!window.IdentityMatched||window.CorpseCandidate||window.Container.Name=="alchemy table")continue;
                foreach(var slot in window.Slots) {
                    if(slot.ItemId!=itemId||!slot.IdentityMatched||!slot.Visible||!slot.Unobstructed||slot.Bounds.Width<12||slot.Bounds.Height<12)continue;
                    var item=Array.Find(window.Container.Items,i=>i.Id==itemId&&i.Slot==slot.Slot);
                    if(item==null||String.IsNullOrEmpty(item.Instance)||String.IsNullOrEmpty(window.Container.Instance))continue;
                    if(found!=null)throw new Changed("Several matching tools are visible. Leave one rope/tool visible in an open backpack.");
                    found=new Tool {Bag=window.Container,Item=item,Point=ContainerDragCheck.Centre(slot.Bounds)};
                }
            }
            if(found==null)throw new Changed("Open the backpack containing the selected rope/tool and keep its slot visible.");
            return found;
        }
        static string Tile(IMapData map,PlayerSnapshot player) {
            var tile=map.Tile(player.X,player.Y,player.Z);
            if(tile.X!=player.X||tile.Y!=player.Y||tile.Z!=player.Z)throw new Changed("The rope spot is no longer readable.");
            var result=new StringBuilder();
            foreach(var item in tile.Items)result.Append(item.Id).Append(':').Append(item.Instance).Append('|');
            return result.ToString();
        }
        public bool Use(IClientData client,IActionSink sink,int itemId,PlayerSnapshot expected,int minHealth,CancellationToken token,Action<int,CancellationToken> wait=null) {
            if(itemId<1||itemId>65535)throw new ArgumentException("Select a rope/tool item first.");
            var live=sink as IWindowActionSink;var containers=client as IContainerUiData;var ground=client as IGroundUiData;var map=client as IMapData;
            if(live==null||containers==null||ground==null||map==null||!VerifiedInput.Available(sink))throw new InvalidOperationException("Rope up requires LIVE input and readable backpack and map UI.");
            LastFailure=null;token.ThrowIfCancellationRequested();
            try {
                if(expected==null)throw new Changed("Rope up requires a planned route position.");
                var size=live.ClientSize;
                Action safe=delegate {
                    token.ThrowIfCancellationRequested();sink.Check();
                    var p=client.Player();PlayerSafety.RequireAlive(p);
                    if(p.Walking||p.X!=expected.X||p.Y!=expected.Y||p.Z!=expected.Z||p.Name!=expected.Name||p.Health*100/p.MaxHealth<minHealth||live.ClientSize!=size)
                        throw new Changed("Rope up deferred: movement, low health, character or window size changed.");
                };
                safe();
                if(cleanupPending){if(!live.TryCancelWalk())throw new Changed("Waiting to cancel an interrupted tool cursor.");cleanupPending=false;safe();}
                var tool=Find(containers,itemId,size);
                var target=ClientUiTargets.PlayerCentre(ground.GroundUi(),size);
                var tile=Tile(map,expected);
                Action verify=delegate {
                    safe();var current=Find(containers,itemId,size);
                    if(current.Point!=tool.Point||current.Bag.Id!=tool.Bag.Id||current.Bag.Instance!=tool.Bag.Instance||current.Bag.ItemInstance!=tool.Bag.ItemInstance||current.Item.Slot!=tool.Item.Slot||current.Item.Instance!=tool.Item.Instance)
                        throw new Changed("The rope/tool moved or its backpack changed before the click.");
                    if(ClientUiTargets.PlayerCentre(ground.GroundUi(),size)!=target||Tile(map,expected)!=tile)throw new Changed("The rope spot or map UI changed before the click.");
                    safe();
                };
                VerifiedInput.Send(sink,tool.Point,VerifiedClickKind.ToolUse,delegate {verify();cleanupPending=true;},token);
                if(wait==null)ActionWaitScope.Wait(75,token,"rope tool activation");else wait(75,token);
                VerifiedInput.Send(sink,target,VerifiedClickKind.ToolTarget,verify,token);
                cleanupPending=false;
                return true;
            } catch(Changed error){LastFailure=error.Message;return false;}
            finally {if(cleanupPending&&live.TryCancelWalk())cleanupPending=false;}
        }
    }
}
