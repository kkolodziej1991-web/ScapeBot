using System;
using System.Collections.Generic;
using System.Text;

namespace LuaActions
{
    public sealed class ContainerItem
    {
        public int Id,Count,Slot;
        public string Instance;
        public bool Stackable,Container;
    }
    public sealed class ContainerSnapshot
    {
        public int Id,Capacity,FirstIndex,TotalSize,ItemId;
        public bool HasPages;
        public string Name,Instance,ItemInstance;
        public ContainerItem[] Items;
        public override string ToString() { return Id+": "+Name+" ("+Items.Length+"/"+Capacity+", type "+ItemId+")"; }
        public int Count(int id) { int n=0; foreach(var i in Items) if(i.Id==id) n+=i.Count; return n; }
    }
    public interface IContainerData { ContainerSnapshot[] Containers(); }
    public sealed partial class ClientData : IContainerData
    {
        public ContainerSnapshot[] Containers() { return ReadSnapshot(delegate { Player(); return ContainerReader.Read(delegate(long a,int n) {return ReadClient(a,n);},Info.Base,delegate(int id) {return Flags(id)[5];},delegate(int id) {return Flags(id)[4];},profile); },"Container snapshot"); }
    }
    public static class ContainerReader
    {
        public static ContainerSnapshot[] Read(Func<long,int,byte[]> read,long imageBase,Func<int,bool> stackable,Func<int,bool> container=null,ClientProfile profile=null)
        {
            long root=imageBase+ClientProfile.Rva(profile,0xEFD3B0);
            byte[] registry=read(root,16); long head=BitConverter.ToInt64(registry,0),count=BitConverter.ToInt64(registry,8);
            if(head<=0 || count<0 || count>64) throw new InvalidOperationException("Invalid container registry");
            var result=new List<ContainerSnapshot>(); var seen=new HashSet<long>(); var pending=new Stack<long>();
            pending.Push(BitConverter.ToInt64(read(head+8,8),0)); int allItems=0;
            while(pending.Count>0) {
                long node=pending.Pop(); if(node==head) continue;
                if(!seen.Add(node) || seen.Count>count) throw new InvalidOperationException("Container tree changed");
                var entry=read(node,56); if(entry[25]!=0) throw new InvalidOperationException("Invalid container node");
                pending.Push(BitConverter.ToInt64(entry,0)); pending.Push(BitConverter.ToInt64(entry,16));
                int id=BitConverter.ToInt32(entry,32); long address=BitConverter.ToInt64(entry,40); if(address==0) continue;
                var h=read(address,0x90);
                if(BitConverter.ToInt64(h,0)!=imageBase+ClientProfile.Rva(profile,0xB657E0) || id<0 || id>255) throw new InvalidOperationException("Invalid container object");
                long map=BitConverter.ToInt64(h,0x70),size=BitConverter.ToInt64(h,0x78),offset=BitConverter.ToInt64(h,0x80),length=BitConverter.ToInt64(h,0x88);
                if(length<0 || length>256 || offset<0 || (length>0 && (size<1 || size>4096 || (size&(size-1))!=0))) throw new InvalidOperationException("Invalid container deque");
                allItems+=(int)length; if(allItems>4096) throw new InvalidOperationException("Container item limit exceeded");
                int capacity=BitConverter.ToInt32(h,0x24),first=BitConverter.ToInt32(h,0x60),total=BitConverter.ToInt32(h,0x5c);
                if(capacity<1 || capacity>256 || first<0 || first>65535 || total<0 || total>65535 || length>capacity) throw new InvalidOperationException("Invalid container dimensions");
                long nameLength=BitConverter.ToInt64(h,0x48),nameCapacity=BitConverter.ToInt64(h,0x50);
                if(nameLength<0 || nameLength>128 || nameCapacity<nameLength || nameCapacity>65535) throw new InvalidOperationException("Invalid container name");
                var text=nameCapacity<=15 ? h : read(BitConverter.ToInt64(h,0x38),(int)nameLength);
                string name=new UTF8Encoding(false,true).GetString(text,nameCapacity<=15 ? 0x38 : 0,(int)nameLength);
                long rootItem=BitConverter.ToInt64(h,0x28); var itemHeader=read(rootItem,0x48);
                if(BitConverter.ToInt64(itemHeader,0)!=imageBase+ClientProfile.Rva(profile,0xB66140)) throw new InvalidOperationException("Invalid container root item");
                var c=new ContainerSnapshot {Id=id,Instance=address.ToString("X"),ItemInstance=rootItem.ToString("X"),ItemId=BitConverter.ToUInt16(itemHeader,0x40),Name=name,Capacity=capacity,FirstIndex=first,TotalSize=total,HasPages=h[0x5b]!=0,Items=new ContainerItem[(int)length]};
                for(int slot=0;slot<length;slot++) {
                    long block=BitConverter.ToInt64(read(map+((offset+slot)&(size-1))*8,8),0);
                    long item=BitConverter.ToInt64(read(block,8),0); var bytes=read(item,0x48);
                    if(BitConverter.ToInt64(bytes,0)!=imageBase+ClientProfile.Rva(profile,0xB66140)) throw new InvalidOperationException("Invalid container item type");
                    int itemId=BitConverter.ToUInt16(bytes,0x40); bool stacks=stackable(itemId);
                    int amount=stacks ? BitConverter.ToUInt16(bytes,0x44) : 1;
                    if(itemId==0 || amount<1) throw new InvalidOperationException("Invalid container item/count");
                    c.Items[slot]=new ContainerItem {Id=itemId,Count=amount,Slot=slot,Instance=item.ToString("X"),Stackable=stacks,Container=container!=null && container(itemId)};
                    var fresh=read(item,0x48);
                    if(BitConverter.ToUInt16(fresh,0x40)!=itemId || (stacks && BitConverter.ToUInt16(fresh,0x44)!=amount) || BitConverter.ToInt64(read(block,8),0)!=item) throw new InvalidOperationException("Container item changed during read");
                }
                var after=read(address,0x90);
                for(int i=0x20;i<0x90;i++) if(after[i]!=h[i]) throw new InvalidOperationException("Container changed during read");
                if(BitConverter.ToInt64(read(node+40,8),0)!=address) throw new InvalidOperationException("Container replaced during read");
                result.Add(c);
            }
            var final=read(root,16); for(int i=0;i<16;i++) if(final[i]!=registry[i]) throw new InvalidOperationException("Container registry changed");
            return result.ToArray();
        }
    }
}
