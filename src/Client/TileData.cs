using System;
using System.Collections.Generic;

namespace LuaActions
{
    internal static class GroundHazards
    {
        // This client's observed walkable lava pool and its edge overlays.
        // Keep one ID source for the planner and the fresh native step check.
        static readonly int[] LavaIds={22675,14100,14101,14102,14103,14104,14105,14106,14107,14109,14111};
        public static bool EmergencyOnly(TileSnapshot tile) {
            foreach(var item in tile.Items)if(Array.IndexOf(LavaIds,item.Id)>=0)return true;
            return false;
        }
        public static string LuaDefinitions() {
            var entries=new List<string>();foreach(int id in LavaIds)entries.Add("["+id+"]=true");
            return "TerrainSafety={lavaIds={"+String.Join(",",entries.ToArray())+"}}\n";
        }
    }
    public sealed class TileItem
    {
        public int Id;
        public string Instance;
        public bool Corpse;
        public bool Container;
        public bool DragTop;
        public string LootState="unknown";
        public bool EmptyCorpseShader;
    }
    public sealed class TileSnapshot
    {
        public int X, Y, Z;
        public bool Walkable;
        public bool AvoidPath;
        public bool BlocksSight=true;
        public TileItem[] Items = new TileItem[0];
    }
    public interface IMapData { TileSnapshot Tile(int x, int y, int z); }
    internal interface IMapObservationData { TileSnapshot[] ReadArea(int left,int top,int right,int bottom,int z,System.Threading.CancellationToken token); }
    // A cache for one observation only, never for terrain or tile contents.
    internal sealed class MapBlockObservation {
        readonly Func<int,long> resolve;
        readonly Dictionary<int,long> blocks=new Dictionary<int,long>();
        public MapBlockObservation(Func<int,long> resolve){this.resolve=resolve;}
        public long Node(int x,int y){int key=(y/32)*2048+x/32;long node;if(!blocks.TryGetValue(key,out node)){node=resolve(key);blocks.Add(key,node);}return node;}
        public void Validate(){foreach(var block in blocks)if(resolve(block.Key)!=block.Value)throw new InvalidOperationException("Map block changed during observation.");}
    }
    public sealed partial class ClientData : IMapData,IMapObservationData
    {
        readonly Dictionary<int, bool[]> itemFlags = new Dictionary<int, bool[]>();
        readonly HashSet<int> highlightedCorpseTypes=new HashSet<int>();
        bool[] Flags(int id)
        {
            bool[] flags;
            if (itemFlags.TryGetValue(id, out flags)) return flags;
            var types = ReadClient(Info.Base + profile.Rva(0xEFE320), 16);
            long begin = BitConverter.ToInt64(types, 0), end = BitConverter.ToInt64(types, 8);
            if (id <= 0 || end < begin || (end - begin) % 16 != 0 || id >= (end - begin) / 16) throw new InvalidOperationException("Unknown item type.");
            long type = Pointer(begin + id * 16);
            var vector = ReadClient(type + 0x28, 16);
            long first = BitConverter.ToInt64(vector, 0), last = BitConverter.ToInt64(vector, 8);
            if (last < first || last - first > 2048 || (last - first) % 8 != 0) throw new InvalidOperationException("Invalid item attributes.");
            byte[] attrs = last == first ? new byte[0] : ReadClient(first, (int)(last - first));
            flags = new bool[256];
            for (int i = 0; i < attrs.Length / 8; i++) flags[i] = BitConverter.ToInt64(attrs, i * 8) != 0;
            itemFlags.Add(id, flags); return flags;
        }
        public TileSnapshot Tile(int x, int y, int z)
        {
            if (x < 0 || x >= 65535 || y < 0 || y >= 65535 || z < 0 || z > 15) throw new ArgumentException("Invalid tile position.");
            return ReadSnapshot(delegate { return ReadTile(x,y,z); },"Tile " + x + "," + y + "," + z);
        }
        TileSnapshot ReadTile(int x,int y,int z)
        {
            long head=Pointer(Info.Base+profile.Rva(0xEFD740)+z*16);
            return ReadTileAtNode(x,y,z,FindMapBlock(head,(y/32)*2048+x/32));
        }
        long FindMapBlock(long head,int key) {
            long node=Pointer(head+8);int steps=0;
            while (node != head)
            {
                if (++steps > 64) throw new InvalidOperationException("Map tree changed.");
                var entry = ReadClient(node, 40);
                if (entry[25] != 0) throw new InvalidOperationException("Invalid map node.");
                int current = BitConverter.ToInt32(entry, 32);
                if (current == key) break;
                node = BitConverter.ToInt64(entry, key < current ? 0 : 16);
            }
            return node==head?0:node;
        }
        TileSnapshot[] IMapObservationData.ReadArea(int left,int top,int right,int bottom,int z,System.Threading.CancellationToken token) {
            if(left<0||top<0||right>=65535||bottom>=65535||right<left||bottom<top||right-left>16||bottom-top>16||z<0||z>15)throw new ArgumentException("Invalid observation area.");
            long root=Info.Base+profile.Rva(0xEFD740)+z*16;var header=ReadClient(root,16);long head=BitConverter.ToInt64(header,0);
            var blocks=new MapBlockObservation(key=>FindMapBlock(head,key));
            var tiles=new List<TileSnapshot>();
            for(int y=top;y<=bottom;y++)for(int x=left;x<=right;x++){
                token.ThrowIfCancellationRequested();
                // Read vectors, item identities, attributes and corpse shaders
                // afresh; only the containing block lookup is shared.
                tiles.Add(ReadTileAtNode(x,y,z,blocks.Node(x,y)));
            }
            token.ThrowIfCancellationRequested();blocks.Validate();var after=ReadClient(root,16);
            if(BitConverter.ToInt64(after,0)!=head||BitConverter.ToInt64(after,8)!=BitConverter.ToInt64(header,8))throw new InvalidOperationException("Map tree changed during observation.");
            return tiles.ToArray();
        }
        TileSnapshot ReadTileAtNode(int x,int y,int z,long node) {
            var result=new TileSnapshot {X=x,Y=y,Z=z};
            if(node==0)return result;
            long slot = node + 40 + ((y % 32) * 32 + x % 32) * 16;
            long tile = Pointer(slot); if (tile == 0) return result;
            var vector = ReadClient(tile + 0x50, 16);
            long begin = BitConverter.ToInt64(vector, 0), end = BitConverter.ToInt64(vector, 8);
            if (end < begin || end - begin > 4096 || (end - begin) % 16 != 0) throw new InvalidOperationException("Invalid tile contents.");
            var items = new List<TileItem>(); bool ground = false, blocked = false, blocksSight=false;
            var contents = end == begin ? new byte[0] : ReadClient(begin, (int)(end - begin));
            bool commonSeen=false;
            for (int i = 0; i < contents.Length; i += 16)
            {
                long address = BitConverter.ToInt64(contents, i);
                var thing = ReadClient(address, 0x48);
                if (BitConverter.ToInt64(thing, 0) != Info.Base + profile.Rva(0xB66140)) continue;
                int id = BitConverter.ToUInt16(thing, 0x40); var flags = Flags(id);
                if (i == 0) ground = flags[0];
                blocked |= flags[12]; result.AvoidPath |= flags[15]; blocksSight |= flags[14];
                // OTClient orders common things top-first. Never use its
                // immovable-item fallback: it could select terrain or a creature.
                bool common=!flags[0] && !flags[1] && !flags[2] && !flags[3];
                bool dragTop=common && !commonSeen && !flags[13] && !flags[5];
                commonSeen |= common;
                string lootState="unknown";bool corpse=flags[26],emptyShader=false;
                if(corpse||flags[4]||highlightedCorpseTypes.Contains(id)){string shader=CorpseHighlight.Read(delegate(long at,int count){return ReadClient(at,count);},address);emptyShader=String.IsNullOrEmpty(shader);lootState=CorpseHighlight.State(shader,corpse||highlightedCorpseTypes.Contains(id));if(lootState=="unlooted"){highlightedCorpseTypes.Add(id);corpse=true;}else if(highlightedCorpseTypes.Contains(id))corpse=true;}
                items.Add(new TileItem { Id = id, Instance = address.ToString("X"), Corpse = corpse, Container = flags[4], DragTop=dragTop,LootState=lootState,EmptyCorpseShader=emptyShader });
            }
            var after = ReadClient(tile + 0x50, 16);
            if (Pointer(slot) != tile || BitConverter.ToInt64(after, 0) != begin || BitConverter.ToInt64(after, 8) != end) throw new InvalidOperationException("Tile changed during read.");
            result.BlocksSight=blocksSight; result.Walkable = ground && !blocked; result.Items = items.ToArray(); return result;
        }
    }
}
