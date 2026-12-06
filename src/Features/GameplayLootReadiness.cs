using System;
using System.Drawing;
namespace LuaActions {
    internal sealed class SelectedLootDestinationStatus {
        public bool Ready;
        public string Reason;
        public long CheckedAt;
        public int DestinationContainerId;
    }
    // Route policy may inspect this cached hint; every actual transfer still
    // performs its own fresh source/destination and input validation.
    internal sealed class SelectedLootReadiness {
        readonly LootOptions options;readonly IContainerData data;
        SelectedLootDestinationStatus cached;bool lastActive;
        public SelectedLootReadiness(LootOptions options,IContainerData data){this.options=options==null?null:options.Copy();this.data=data;}
        public SelectedLootDestinationStatus Check(long now,bool transactionActive) {
            if(cached!=null && lastActive==transactionActive && now>=cached.CheckedAt && now-cached.CheckedAt<250)return cached;
            lastActive=transactionActive;
            var result=new SelectedLootDestinationStatus {Ready=true,Reason="",CheckedAt=now,DestinationContainerId=options==null?-1:options.DestinationContainerId};
            if(options!=null && (options.Enabled || options.SpecialLootWhenGoldOnly)) {
                try {
                    if(data==null)throw new InvalidOperationException("Container data is unavailable.");
                    var destination=options.ResolveDestination(data.Containers(),!transactionActive,delegate{});
                    result.DestinationContainerId=options.DestinationContainerId;
                    if(destination==null)result.Reason="Open assigned destination backpack (window "+options.DestinationContainerId+").";
                    else if(destination.ItemId!=options.DestinationBagType)result.Reason="Destination window "+destination.Id+" contains "+destination.Name+" (type "+destination.ItemId+"); expected backpack type "+options.DestinationBagType+".";
                    else if(destination.FirstIndex!=0 || destination.TotalSize!=destination.Items.Length)result.Reason="Show the destination backpack's first, fully loaded page.";
                    else if(destination.Capacity<=0 || destination.Items.Length>=destination.Capacity)result.Reason="Destination backpack is full; make room before selected-item collection can resume.";
                    result.Ready=String.IsNullOrEmpty(result.Reason);
                } catch(PlayerSafetyException){throw;}
                catch(InvalidOperationException e){result.Ready=false;result.Reason="Selected-item destination cannot be read: "+e.Message;}
            }
            cached=result;return result;
        }
    }
    internal static class GameplayLootReadiness {
        public static string Check(int width,int height,Size actual,LootOptions options,ContainerSnapshot[] bags,bool transactionActive) {
            if(actual.Width!=width || actual.Height!=height)return "F6 calibration is "+width+"x"+height+", but this client is "+actual.Width+"x"+actual.Height+". Stop, recalibrate F6 in this client and restart the helper.";
            if(options==null || !options.Enabled && !options.SpecialLootWhenGoldOnly)return "";
            if(!transactionActive)foreach(var bag in bags)if(bag.Id==options.CorpseContainerId)
                return "Close assigned corpse window "+bag.Id+" ("+bag.Name+"). If this is your own bag, correct the corpse assignment under Loot > Containers instead.";
            var destination=options.ResolveDestination(bags,!transactionActive,delegate{});
            if(destination==null)return "Open your assigned destination backpack (window "+options.DestinationContainerId+").";
            if(destination.ItemId!=options.DestinationBagType)return "Destination window now contains a different bag. Reassign it under Loot > Containers.";
            if(destination.FirstIndex!=0 || destination.TotalSize!=destination.Items.Length)return "Show the destination backpack's first, fully loaded page.";
            if(!transactionActive&&options.Enabled&&destination.Capacity>0&&destination.Items.Length>=destination.Capacity)return "Destination backpack is full. Make room or assign another destination under Looting > Containers.";
            return "";
        }
    }
}
