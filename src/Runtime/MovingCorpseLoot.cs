using System;
using System.Drawing;
using System.Threading;
using MoonSharp.Interpreter;

namespace LuaActions {
    internal static class MovingLootProjection {
        // Client walk offsets are native 32-pixel camera displacements. The
        // saved F6 pitch scales those displacements to the current viewport.
        internal static Point Point(PlayerSnapshot p,int x,int y,int z,int cx,int cy,int pitch){
            if(p.Z!=z||Math.Max(Math.Abs(p.X-x),Math.Abs(p.Y-y))>1)throw new InvalidOperationException("Corpse left moving-loot range.");
            if(p.Walking&&(!p.HasWalkOffset||p.WalkDirection<0||p.WalkDirection>7||Math.Abs((long)p.WalkOffsetX)>32||Math.Abs((long)p.WalkOffsetY)>32))throw new InvalidOperationException("Moving-loot camera offset is unavailable.");
            int ox=p.Walking?(int)Math.Round(p.WalkOffsetX*pitch/32.0):0,oy=p.Walking?(int)Math.Round(p.WalkOffsetY*pitch/32.0):0;
            return new Point(cx+(x-p.X)*pitch-ox,cy+(y-p.Y)*pitch-oy);
        }
    }
    public sealed partial class Runner {
        DynValue MovingCorpseRightClick(Table args,IWorldData data,IMapData map,CancellationToken token,int gap){
            var corpse=args.Get(2).Table;var view=args.Get(3).Table;
            if(corpse==null||view==null)throw new ArgumentException("Corpse and view required.");
            Set(corpse,"nativeBlockReason","");
            var window=sink as IWindowActionSink;var ground=client as IGroundUiData;
            if(window==null||ground==null||!VerifiedInput.Available(sink))return DynValue.NewString("moving-deferred");
            int x=Field(corpse,"x",0,65534),y=Field(corpse,"y",0,65534),z=Field(corpse,"z",0,15),id=Field(corpse,"id",1,65535);
            var instance=corpse.Get("instance");if(instance.Type!=DataType.String)throw new ArgumentException("Corpse identity required.");
            int width=Field(view,"width",100,16384),height=Field(view,"height",100,16384),cx=Field(view,"cx",0,width-1),cy=Field(view,"cy",0,height-1),pitch=Field(view,"step",8,200);
            try {
                sink.Check();token.ThrowIfCancellationRequested();
                if(worldClock.ElapsedMilliseconds<Math.Max(corpseInputReadyAt,movingLootReadyAt)||selectiveLoot!=null&&!String.IsNullOrEmpty(selectiveLoot.ActiveKey))return DynValue.NewString("moving-deferred");
                if(window.ClientSize!=new Size(width,height))throw new InvalidOperationException("Recalibrate F6 before moving loot.");
                var origin=client.Player();PlayerSafety.RequireAlive(origin);
                if(plannedPosition!=null&&(origin.X!=plannedPosition.X||origin.Y!=plannedPosition.Y||origin.Z!=plannedPosition.Z))return DynValue.NewString("moving-deferred");
                Point point=MovingLootProjection.Point(origin,x,y,z,cx,cy,pitch);long mapAddress=0;Rectangle? mapBounds=null;
                Action verify=delegate {
                    sink.Check();token.ThrowIfCancellationRequested();
                    var p=client.Player();PlayerSafety.RequireAlive(p);
                    if(p.X!=origin.X||p.Y!=origin.Y||p.Z!=origin.Z||p.Walking!=origin.Walking||p.Walking&&p.WalkDirection!=origin.WalkDirection||
                        p.Health*100/p.MaxHealth<recoveryThreshold||healing!=null&&healing.BlocksMovement)throw new InputTargetChangedException("Moving-loot player state changed.",null);
                    var projected=MovingLootProjection.Point(p,x,y,z,cx,cy,pitch);
                    if(Math.Abs(projected.X-point.X)>Math.Max(2,pitch/4)||Math.Abs(projected.Y-point.Y)>Math.Max(2,pitch/4))throw new InputTargetChangedException("Corpse moved outside the click's central area.",null);
                    if(!AccessibleCorpse(map.Tile(x,y,z),id,instance.String,false))throw new InputTargetChangedException("Moving-loot corpse identity or top item changed.",null);
                    var world=data.World();
                    if(CorpseCovered(world,x,y,z,true)||PassLootThreat(world,p,gap)||GameplayCorpseThreat(world,corpse))throw new InputTargetChangedException("A creature or threat blocks moving loot.",null);
                    var root=ground.GroundUi();var uiMap=ClientUiTargets.GameMap(root,window.ClientSize);var area=uiMap.PaddingBounds;area.Inflate(-4,-4);
                    if(!area.Contains(point)||root.Hit(point)!=uiMap||Math.Abs(cx-(uiMap.PaddingBounds.Left+uiMap.PaddingBounds.Width/2))>pitch/3+2||Math.Abs(cy-(uiMap.PaddingBounds.Top+uiMap.PaddingBounds.Height/2))>pitch/3+2||
                        mapBounds.HasValue&&(mapBounds.Value!=uiMap.PaddingBounds||mapAddress!=uiMap.Address))throw new InputTargetChangedException("Moving-loot map is covered or calibration changed.",null);
                    mapAddress=uiMap.Address;mapBounds=uiMap.PaddingBounds;
                    var final=client.Player();PlayerSafety.RequireAlive(final);
                    var finalPoint=MovingLootProjection.Point(final,x,y,z,cx,cy,pitch);
                    if(final.X!=origin.X||final.Y!=origin.Y||final.Z!=origin.Z||final.Walking!=origin.Walking||final.Walking&&final.WalkDirection!=origin.WalkDirection||final.Health*100/final.MaxHealth<recoveryThreshold||
                        Math.Abs(finalPoint.X-point.X)>Math.Max(2,pitch/4)||Math.Abs(finalPoint.Y-point.Y)>Math.Max(2,pitch/4))throw new InputTargetChangedException("Moving-loot projection changed during verification.",null);
                };
                verify();VerifiedInput.Send(sink,point,VerifiedClickKind.MovingLoot,verify,token);
                // Rate-limit further moving clicks without imposing the
                // stationary corpse-input movement lock on the next step.
                movingLootReadyAt=worldClock.ElapsedMilliseconds+VirtualLootTiming.CorpseGap(CurrentLootSpeed);
                log("Moving right-click loot sent: "+x+","+y+","+z+" (item "+id+"); awaiting client loot state.");
                return DynValue.NewString("moving-sent");
            }catch(PlayerSafetyException){throw;}
            catch(InvalidOperationException e){sink.Check();CorpseDeferred(corpse,e.Message);return DynValue.NewString("moving-deferred");}
        }
    }
}
