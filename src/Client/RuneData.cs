using System;
using System.Collections.Generic;
using System.Text;
namespace LuaActions {
    public sealed class RuneDetail {public int ItemId,Charges;public string Identity,Rarity;public bool Unidentified;}
    public sealed partial class ClientData {
        public bool AlchemyTerrain(int itemId){return Flags(itemId)[0];}
        public RuneDetail RuneDetails(ContainerItem item){return ReadSnapshot(delegate{return AlchemyRuneReader.Read(delegate(long address,int count){return ReadClient(address,count);},Info.Base,item,profile);},"Rune attributes");}
    }
    internal static class AlchemyRuneReader {

#if TESTS
internal static void Test(){
            const long address=0x1000,image=0x2000,attributesAddress=0x3000,rarityAddress=0x4000;
            foreach(int charges in new[]{1,2,25,100})foreach(bool packed in new[]{false,true}){
                var header=new byte[0x100];var attributes=new byte[11];string rarity=packed?"unidentified_rarity":"common_rarity";
                Array.Copy(BitConverter.GetBytes(image+0xB66140),0,header,0,8);Array.Copy(BitConverter.GetBytes((ushort)3160),0,header,0x40,2);
                Array.Copy(BitConverter.GetBytes(attributesAddress),0,header,0xF6,8);header[0xFE]=1;
                Array.Copy(BitConverter.GetBytes((ushort)503),0,attributes,0,2);Array.Copy(BitConverter.GetBytes((ulong)charges),0,attributes,2,8);attributes[10]=1;
                Array.Copy(BitConverter.GetBytes((long)rarity.Length),0,header,0xA8,8);Array.Copy(BitConverter.GetBytes((long)(packed?31:15)),0,header,0xB0,8);
                if(packed)Array.Copy(BitConverter.GetBytes(rarityAddress),0,header,0x98,8);else Array.Copy(Encoding.UTF8.GetBytes(rarity),0,header,0x98,rarity.Length);
                Func<long,int,byte[]> read=delegate(long location,int size){if(location==address)return (byte[])header.Clone();if(location==attributesAddress)return (byte[])attributes.Clone();if(location==rarityAddress)return Encoding.UTF8.GetBytes(rarity);throw new Exception("Unexpected rune read.");};
                var item=new ContainerItem {Id=3160,Count=1,Instance=address.ToString("X")};var result=Read(read,image,item);
                if(result.Charges!=charges||result.Unidentified!=packed)throw new Exception("Rune charges must come from custom attributes, not item count.");
                attributes[0]=0;bool rejected=false;try{Read(read,image,item);}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("Missing charge attribute must be rejected.");
                attributes[0]=0xF7;int reads=0;rejected=false;try{Read(delegate(long location,int size){var data=read(location,size);if(location==attributesAddress&&++reads==2)data[2]++;return data;},image,item);}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("Changing rune charges must be rejected.");
            }
        }
#endif

        public static RuneDetail Read(Func<long,int,byte[]> read,long image,ContainerItem item,ClientProfile profile=null){long address;if(item==null||!Int64.TryParse(item.Instance,System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out address))throw new InvalidOperationException("Rune identity missing.");var header=read(address,0x100);if(BitConverter.ToInt64(header,0)!=image+ClientProfile.Rva(profile,0xB66140)||BitConverter.ToUInt16(header,0x40)!=item.Id)throw new InvalidOperationException("Rune changed before charge read.");long pointer=BitConverter.ToInt64(header,0xF6);int count=header[0xFE];if(count<1||count>64)throw new InvalidOperationException("Rune charge attributes unavailable.");var attributes=read(pointer,count*11);int charges=-1;for(int i=0;i<count;i++){if(BitConverter.ToUInt16(attributes,i*11)!=503)continue;if(charges!=-1||attributes[i*11+10]!=1)throw new InvalidOperationException("Rune charges are ambiguous.");ulong value=BitConverter.ToUInt64(attributes,i*11+2);if(value<1||value>10000)throw new InvalidOperationException("Rune charge value invalid.");charges=(int)value;}if(charges<1)throw new InvalidOperationException("Rune has no confirmed charge attribute.");long length=BitConverter.ToInt64(header,0xA8),capacity=BitConverter.ToInt64(header,0xB0);if(length<0||length>128||capacity<length||capacity>65535)throw new InvalidOperationException("Rune rarity invalid.");string rarity=length==0?"":Encoding.UTF8.GetString(capacity<=15?header:read(BitConverter.ToInt64(header,0x98),(int)length),capacity<=15?0x98:0,(int)length);var after=read(address,0x100);if(BitConverter.ToUInt16(after,0x40)!=item.Id||BitConverter.ToInt64(after,0xF6)!=pointer||after[0xFE]!=count)throw new InvalidOperationException("Rune attributes changed during read.");var repeated=read(pointer,count*11);for(int i=0;i<attributes.Length;i++)if(attributes[i]!=repeated[i])throw new InvalidOperationException("Rune charges changed during read.");return new RuneDetail {ItemId=item.Id,Identity=item.Instance,Charges=charges,Rarity=rarity,Unidentified=rarity.IndexOf("unidentified",StringComparison.OrdinalIgnoreCase)>=0};}
    }
}
