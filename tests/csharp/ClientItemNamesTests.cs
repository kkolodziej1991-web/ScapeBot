using System;
using System.Collections.Generic;
using System.Text;

namespace LuaActions
{
    public static class ClientItemNamesTests
    {
        static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS: automatic item names "+name);}
        // Synthetic process memory: no live inputs or process access in tests.
        sealed class Memory
        {
            public const long Image=0x140000000;
            readonly Dictionary<long,byte> bytes=new Dictionary<long,byte>();
            long next=0x200000;
            public long Catalog,Row,Type,Name;
            public Func<long,int,byte[],byte[]> Filter;
            public void Put(long address,byte[] value){for(int i=0;i<value.Length;i++)bytes[address+i]=value[i];}
            public void U64(long address,ulong value){Put(address,BitConverter.GetBytes(value));}
            public void U32(long address,uint value){Put(address,BitConverter.GetBytes(value));}
            long Allocate(int count){long p=next;next+=count+128;Put(p,new byte[count]);return p;}
            public byte[] Read(long address,int count){var b=new byte[count];for(int i=0;i<count;i++)if(!bytes.TryGetValue(address+i,out b[i]))throw new InvalidOperationException("Unmapped fixture address");return Filter==null ? b : Filter(address,count,b);}
            static ulong TableValue(long p){return (0x1fff4UL<<47)|(ulong)p;}
            public ulong Text(string text){var utf8=Encoding.UTF8.GetBytes(text);long p=Allocate(25+utf8.Length);Put(p+9,new byte[]{4});U32(p+20,(uint)utf8.Length);Put(p+24,utf8);return (0x1fffbUL<<47)|(ulong)p;}
            public long Table(ulong key,ulong value){long p=Allocate(64),node=Allocate(24);Put(p+9,new byte[]{11});U64(p+40,(ulong)node);U64(node,value);U64(node+8,key);return p;}
            public Memory(bool array)
            {
                ulong name=Text("wand of inferno");Name=(long)(name&0x7fffffffffffUL);
                Row=Table(Text("name"),name);
                Catalog=Table(BitConverter.ToUInt64(BitConverter.GetBytes(3071.0),0),TableValue(Row));
                if(array){
                    long a=Allocate(3072*8);for(int i=0;i<3072;i++)U64(a+i*8,UInt64.MaxValue);
                    U64(a+3071*8,TableValue(Row));U64(Catalog+16,(ulong)a);U32(Catalog+48,3072);
                    U64(BitConverter.ToInt64(Read(Catalog+40,8),0),UInt64.MaxValue);
                }
                long analyzer=Table(Text("ItemsData"),TableValue(Catalog));
                long modules=Table(Text("game_analyzers"),TableValue(analyzer));
                long globals=Table(Text("modules"),TableValue(modules));
                long state=Allocate(80);Put(state+9,new byte[]{6});U64(state+72,(ulong)globals);U64(Image+0xF00050,(ulong)state);
                long types=Allocate(4096*16);U64(Image+0xEFE320,(ulong)types);U64(Image+0xEFE328,(ulong)(types+4096*16));
                Type=Allocate(40);U64(types+3071*16,(ulong)Type);U64(Type,(ulong)(Image+0xB73048));Put(Type+0x22,BitConverter.GetBytes((ushort)3071));
            }
            public Dictionary<int,string> Names(){return ClientItemNameReader.Read(Read,Image);}
        }
        static void Reject(Memory memory,string name){bool rejected=false;try{memory.Names();}catch(InvalidOperationException){rejected=true;}Check(rejected,name);}
        public static void Run()
        {
            var m=new Memory(false);Check(m.Names()[3071]=="wand of inferno","hash catalog resolves validated client item ID");
            Check(new Memory(true).Names()[3071]=="wand of inferno","array catalog uses numeric array indices");
            long node=BitConverter.ToInt64(m.Read(m.Catalog+40,8),0);m.U64(node+8,(0x1fff2UL<<47)|3071UL);Check(m.Names().Count==1,"integer numeric keys supported");
            m=new Memory(false);m.Put(m.Type+0x22,BitConverter.GetBytes((ushort)3061));Reject(m,"catalog ID mismatch rejects whole read");
            m=new Memory(false);m.U32(m.Catalog+52,65535);Reject(m,"oversized table rejected before allocation");
            m=new Memory(false);m.U64(Memory.Image+0xF00050,0);Reject(m,"null root rejected");
            m=new Memory(false);m.Put(m.Name+24,new byte[]{255});Reject(m,"invalid UTF-8 rejected");
            m=new Memory(false);int rowReads=0;long row=m.Row;
            m.Filter=delegate(long a,int n,byte[] b){if(a==row && n==64 && ++rowReads>1)b[9]=0;return b;};Reject(m,"changing row cannot publish partial names");
            m=new Memory(false);long catalogNode=BitConverter.ToInt64(m.Read(m.Catalog+40,8),0);int nodeReads=0;
            m.Filter=delegate(long a,int n,byte[] b){if(a==catalogNode && ++nodeReads>1)b[0]^=1;return b;};Reject(m,"changing catalog rejected");
            var o=new LootOptions {DestinationContainerId=5,DestinationBagType=26500};
            var dragon=o.MergeCatalog(LootCatalog.Dragon());NamedLootItem wand=dragon.Items.Find(delegate(NamedLootItem i){return i.Slug=="wand-of-inferno";});wand.Selected=true;
            o.MergeCatalog(new MonsterLootRule {Monster="Dragon Lord",Items=new List<NamedLootItem>{new NamedLootItem {Name="  WAND   OF INFERNO ",Slug="wand-of-inferno"}}});
            var names=new Dictionary<int,string>{{3071,"wand of inferno"}};
            AutomaticLootNames.Apply(o,names);
            Check(wand.ClientId==3071 && o.MonsterRules[1].Items[0].ClientId==3071,"all monster lists map by exact normalized name");
            Check(wand.Selected && !o.MonsterRules[1].Items[0].Selected && o.DestinationContainerId==5 && o.DestinationBagType==26500 && !o.Enabled,"mapping preserves choices, shared destination and activation state");
            Check(o.Copy().PriorityIds("Dragon",0,null).Contains(3071),"resolved selection persists and reaches existing loot transfer logic");
            Check(AutomaticLootNames.Apply(o,names)==0,"cached catalog application is idempotent");
            names[3072]="wand of inferno";AutomaticLootNames.Apply(o,names);Check(wand.ClientId==0,"ambiguous names invalidate a stale assignment instead of guessing");
            names.Clear();names[3071]="wand of inferno replica";AutomaticLootNames.Apply(o,names);Check(wand.ClientId==0,"similar names cannot select a different item");
        }
    }
}
