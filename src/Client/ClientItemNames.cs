using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace LuaActions
{
    internal interface IItemNameData { Dictionary<int,string> ItemNames(); }
    public sealed partial class ClientData : IItemNameData
    {
        // Read-only access to the existing analyzer catalog. No Lua is executed
        // in the game, and no process memory is modified.
        public Dictionary<int,string> ItemNames() {
            return ReadSnapshot(delegate {Player();return ClientItemNameReader.Read(delegate(long a,int n){return ReadClient(a,n);},Info.Base,profile);},"Itemnamen");
        }
    }
    public sealed class ClientItemNameReader
    {
        const ulong PointerMask=0x7fffffffffffUL;
        const uint StringTag=0x1fffb,TableTag=0x1fff4,NilTag=0x1ffff,IntTag=0x1fff2;
        readonly Func<long,int,byte[]> read;
        readonly long imageBase; readonly ClientProfile profile;
        readonly Stopwatch elapsed=Stopwatch.StartNew();
        int bytesRead;
        sealed class TableImage {
            public long Address;public byte[] Header,Nodes,Array;
            public List<KeyValuePair<ulong,ulong>> Entries=new List<KeyValuePair<ulong,ulong>>();
        }
        ClientItemNameReader(Func<long,int,byte[]> read,long imageBase,ClientProfile profile=null){this.read=read;this.imageBase=imageBase;this.profile=profile;}
        byte[] Bytes(long address,int count) {
            if(address<0x10000 || address>(long)PointerMask-count || count<0 || count>1048576 || bytesRead>16*1024*1024-count || elapsed.ElapsedMilliseconds>4000)
                throw new InvalidOperationException("Itemnamen: ungueltiger Lesebereich oder Leselimit erreicht.");
            bytesRead+=count;var b=read(address,count);if(b==null || b.Length!=count)throw new InvalidOperationException("Itemnamen unvollstaendig gelesen.");return b;
        }
        static uint Tag(ulong v){return (uint)(v>>47);}
        static long Pointer(ulong v){return (long)(v&PointerMask);}
        static long I64(byte[] b,int offset){return BitConverter.ToInt64(b,offset);}
        static bool Same(byte[] a,byte[] b){if(a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
        string String(ulong value) {
            if(Tag(value)!=StringTag)return null;
            long address=Pointer(value);var h=Bytes(address,24);int length=BitConverter.ToInt32(h,20);
            if(h[9]!=4 || length<0 || length>256)throw new InvalidOperationException("Itemnamen: ungueltiger Lua-String.");
            var text=Bytes(address+24,length+1);
            var after=Bytes(address,24);
            if(after[9]!=4 || BitConverter.ToInt32(after,20)!=length || text[length]!=0 || !Same(text,Bytes(address+24,length+1)))
                throw new InvalidOperationException("Itemname waehrend des Lesens geaendert.");
            try{return new UTF8Encoding(false,true).GetString(text,0,length);}catch(DecoderFallbackException e){throw new InvalidOperationException("Itemname ist kein UTF-8.",e);}
        }
        TableImage Table(long address) {
            var h=Bytes(address,64);uint arraySize=BitConverter.ToUInt32(h,48),mask=BitConverter.ToUInt32(h,52);
            if(h[9]!=11 || arraySize>65536 || mask>16383 || ((mask+1)&mask)!=0)
                throw new InvalidOperationException("Itemnamen: ungueltige Lua-Tabelle.");
            var t=new TableImage {Address=address,Header=h,Nodes=Bytes(I64(h,40),checked((int)(mask+1)*24)),Array=arraySize==0 ? new byte[0] : Bytes(I64(h,16),checked((int)arraySize*8))};
            for(int i=0;i<arraySize;i++){ulong v=BitConverter.ToUInt64(t.Array,i*8);if(Tag(v)!=NilTag)t.Entries.Add(new KeyValuePair<ulong,ulong>(BitConverter.ToUInt64(BitConverter.GetBytes((double)i),0),v));}
            for(int i=0;i<=mask;i++){ulong v=BitConverter.ToUInt64(t.Nodes,i*24);if(Tag(v)!=NilTag)t.Entries.Add(new KeyValuePair<ulong,ulong>(BitConverter.ToUInt64(t.Nodes,i*24+8),v));}
            return t;
        }
        void Stable(TableImage t) {
            var h=Bytes(t.Address,64);
            if(h[9]!=11 || I64(h,16)!=I64(t.Header,16) || I64(h,40)!=I64(t.Header,40) || I64(h,48)!=I64(t.Header,48) ||
                !Same(t.Nodes,Bytes(I64(h,40),t.Nodes.Length)) || (t.Array.Length>0 && !Same(t.Array,Bytes(I64(h,16),t.Array.Length))))
                throw new InvalidOperationException("Itemnamen-Tabelle waehrend des Lesens geaendert.");
        }
        ulong Field(TableImage t,string name) {
            ulong result=UInt64.MaxValue;bool found=false;
            foreach(var entry in t.Entries)if(Tag(entry.Key)==StringTag && String(entry.Key)==name){if(found)throw new InvalidOperationException("Doppeltes Itemnamen-Feld.");result=entry.Value;found=true;}
            return result;
        }
        TableImage Child(TableImage t,string name) {
            ulong value=Field(t,name);if(Tag(value)!=TableTag)throw new InvalidOperationException("Client-Itemliste noch nicht geladen: "+name);
            return Table(Pointer(value));
        }
        bool SameChild(TableImage table,string name,long expected) {ulong value=Field(table,name);return Tag(value)==TableTag && Pointer(value)==expected;}
        static int ItemId(ulong value) {
            double number=Tag(value)==IntTag ? (double)unchecked((int)(uint)value) : BitConverter.ToDouble(BitConverter.GetBytes(value),0);
            if(Double.IsNaN(number) || number<1 || number>65535 || number!=Math.Floor(number))throw new InvalidOperationException("Itemliste enthaelt eine ungueltige ID.");
            return (int)number;
        }
        Dictionary<int,string> ReadAll() {
            long lua=I64(Bytes(imageBase+ClientProfile.Rva(profile,0xF00050),8),0);var state=Bytes(lua,80);
            if(state[9]!=6)throw new InvalidOperationException("Lua-Clientprofil unpassend.");
            var globals=Table(I64(state,72));var modules=Child(globals,"modules");var analyzer=Child(modules,"game_analyzers");var catalog=Child(analyzer,"ItemsData");
            var types=Bytes(imageBase+ClientProfile.Rva(profile,0xEFE320),16);long begin=I64(types,0),end=I64(types,8);
            if(end<begin || (end-begin)%16!=0 || (end-begin)/16>65536 || (end-begin)/16<100)throw new InvalidOperationException("Itemtyp-Tabelle ungueltig.");
            var result=new Dictionary<int,string>();
            foreach(var entry in catalog.Entries) {
                int id=ItemId(entry.Key);if(Tag(entry.Value)!=TableTag || id>=(end-begin)/16)throw new InvalidOperationException("Itemkatalog passt nicht zu den Clienttypen.");
                var row=Table(Pointer(entry.Value));string name=String(Field(row,"name"));
                if(System.String.IsNullOrWhiteSpace(name) || name.Length>100)throw new InvalidOperationException("Itemname fehlt im Clientkatalog.");
                foreach(char c in name)if(Char.IsControl(c))throw new InvalidOperationException("Itemname enthaelt Steuerzeichen.");
                // Independently confirm that the catalog key is a loaded client
                // item ID, rather than treating it as a server ID or sprite ID.
                long type=I64(Bytes(begin+id*16,8),0);var header=Bytes(type,40);
                if(I64(header,0)!=imageBase+ClientProfile.Rva(profile,0xB73048) || header[0x20]!=0 || BitConverter.ToUInt16(header,0x22)!=id)
                    throw new InvalidOperationException("Client-Itemtyp und Namenskatalog widersprechen sich.");
                Stable(row);
                if(result.ContainsKey(id))throw new InvalidOperationException("Doppelte Client-Item-ID.");result.Add(id,name);
            }
            Stable(catalog);
            // Parent tables have unrelated live fields, so only revalidate the
            // exact path to the item catalog instead of all analyzer counters.
            if(I64(Bytes(imageBase+ClientProfile.Rva(profile,0xF00050),8),0)!=lua || I64(Bytes(lua+72,8),0)!=globals.Address ||
                !SameChild(Table(globals.Address),"modules",modules.Address) || !SameChild(Table(modules.Address),"game_analyzers",analyzer.Address) ||
                !SameChild(Table(analyzer.Address),"ItemsData",catalog.Address) || !Same(types,Bytes(imageBase+ClientProfile.Rva(profile,0xEFE320),16)))
                throw new InvalidOperationException("Client-Itemliste wurde ersetzt.");
            if(result.Count==0)throw new InvalidOperationException("Client-Itemliste ist leer.");
            return result;
        }
        public static Dictionary<int,string> Read(Func<long,int,byte[]> read,long imageBase,ClientProfile profile=null){return new ClientItemNameReader(read,imageBase,profile).ReadAll();}
    }
    public static class AutomaticLootNames
    {
        static string Key(string name){return Regex.Replace((name ?? "").Trim(),@"\s+"," ").ToLowerInvariant();}
        public static int Apply(LootOptions options,Dictionary<int,string> names) {
            var ids=new Dictionary<string,int>();var ambiguous=new HashSet<string>();
            foreach(var pair in names){string key=Key(pair.Value);int old;if(ids.TryGetValue(key,out old) && old!=pair.Key)ambiguous.Add(key);else ids[key]=pair.Key;}
            int changed=0;
            foreach(var rule in options.MonsterRules ?? new List<MonsterLootRule>())foreach(var item in rule.Items) {
                // An explicitly selected container item identifies the type directly,
                // even when its display name is missing, custom or ambiguous.
                if(item.CapturedFromContainer && item.ClientId>0)continue;
                int id;string key=Key(item.Name);
                if(ambiguous.Contains(key) || !ids.TryGetValue(key,out id))id=0;
                if(item.ClientId!=id){item.ClientId=id;changed++;}
            }
            return changed;
        }
    }
}
