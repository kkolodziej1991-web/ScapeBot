using System;

namespace LuaActions {
    internal static class TargetSelection {
        public static CreatureSnapshot Current(WorldSnapshot world,uint id,string name,int z) {
            CreatureSnapshot target=null;
            foreach(var c in world.Creatures)if(c.Id==id){if(target!=null)return null;target=c;}
            return target==null?null:Find(world,id,name,target.X,target.Y,z);
        }
        public static CreatureSnapshot Find(WorldSnapshot world,uint id,string name,int x,int y,int z) {
            CreatureSnapshot target=null;
            foreach(var c in world.Creatures)if(c.Id==id){if(target!=null)return null;target=c;}
            if(target==null||target.Kind!="monster"||target.Removed||target.HealthPercent<=0||target.Name!=name||target.X!=x||target.Y!=y||target.Z!=z||!WorldReadArea.Contains(world.Player,x,y,z))return null;
            foreach(var c in world.Creatures)if(c.Id!=id&&!c.Removed&&c.HealthPercent>0&&c.X==x&&c.Y==y&&c.Z==z)return null;
            return target;
        }
        public static bool ClearSight(IMapData map,PlayerSnapshot from,CreatureSnapshot target) {
            if(from.Z!=target.Z||!WorldReadArea.Contains(from,target.X,target.Y,target.Z))return false;
            int x=from.X,y=from.Y,dx=target.X-x,dy=target.Y-y,nx=Math.Abs(dx),ny=Math.Abs(dy),sx=dx>=0?1:-1,sy=dy>=0?1:-1,ix=0,iy=0;
            Func<int,int,bool> clear=(a,b)=>{if(a<0||b<0||a>=65535||b>=65535)return false;return !map.Tile(a,b,target.Z).BlocksSight;};
            while(ix<nx||iy<ny) {
                int a=(1+2*ix)*ny,b=(1+2*iy)*nx;
                if(a==b){if(!clear(x+sx,y)||!clear(x,y+sy))return false;x+=sx;y+=sy;ix++;iy++;}
                else if(a<b){x+=sx;ix++;}else{y+=sy;iy++;}
                if(!clear(x,y))return false;
            }
            return true;
        }
    }
}
