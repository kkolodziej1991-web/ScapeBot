using System;
using System.Collections.Generic;
using System.Threading;
namespace LuaActions {
    internal sealed class VialBuying {
        readonly Func<VialTradeView> read;readonly VialSelling input;readonly HashSet<int> ids;
        public int Remaining {get;private set;}
        public VialBuying(Func<VialTradeView> read,IActionSink sink,HashSet<int> ids){this.read=read;this.ids=new HashSet<int>(ids);input=new VialSelling(read,sink,ids);}
        void Select(CancellationToken token){
            if(read().TradeText!="Buy"){input.Click(v=>v.BuyTab,false,token);input.Wait(v=>v.TradeText=="Buy",token);}
            input.Click(v=>v.Row,false,token);input.Wait(v=>v.TradeText=="Buy"&&ids.Contains(v.SelectedId)&&VialTradeView.EmptyName(v.SelectedName),token).RequireVial(ids,"Buy");
        }
        public string BuyMaximumSix(CancellationToken token){
            if(ids.Count==0)throw new InvalidOperationException("Recognize the empty-vial type before buying.");
            int total=0;
            for(int purchase=0;purchase<6;purchase++){
                token.ThrowIfCancellationRequested();Select(token);
                input.Click(v=>v.Quantity,true,token,mode:"Buy");
                long before=0,cost=0,window=0;int amount=0;
                input.Click(v=>v.Trade,true,token,v=>{
                    amount=v.Amount;
                    if(amount<1||v.UnitPrice<=0||v.UnitPrice>Int64.MaxValue/amount||v.Money<v.UnitPrice*amount)throw new InvalidOperationException("The NPC cannot complete the next maximum purchase.");
                    before=v.Money;cost=v.UnitPrice*amount;window=v.Window.Address;
                },"Buy");
                input.Wait(v=>v.Window.Address==window&&v.TradeText=="Buy"&&v.Money>=0&&before-v.Money==cost,token);
                total+=amount;
            }
            return "Bought "+total+" empty vials in six maximum purchases.";
        }
        public string Buy(int count,CancellationToken token){
            if(count<=0||count>20000||ids.Count==0)throw new InvalidOperationException("Pull an empty backpack batch and recognize vials before buying.");
            Remaining=count;Select(token);
            for(int purchases=0;Remaining>0&&purchases<1000;purchases++){
                token.ThrowIfCancellationRequested();var current=read();current.RequireVial(ids,"Buy");
                int target=Math.Min(Remaining,Math.Min(100,current.Owned));if(target<1)throw new InvalidOperationException("The NPC cannot supply more vials. Batch kept in Main.");
                if(target>=50){input.Click(v=>v.Quantity,true,token,mode:"Buy");current=read();}
                for(int steps=0;current.Amount!=target&&steps<128;steps++){
                    int previous=current.Amount;if(previous<1)throw new InvalidOperationException("Cannot read the vial purchase quantity.");
                    string button=previous>target?"decrementButton":"incrementButton";
                    input.Click(v=>v.Quantity.Child(button),true,token,mode:"Buy");current=input.Wait(v=>v.TradeText=="Buy"&&v.SelectedId==current.SelectedId&&v.Amount!=previous,token);
                }
                if(current.Amount!=target)throw new InvalidOperationException("Could not set the exact vial quantity. No Buy click sent.");
                long before=-1,cost=-1,window=0;
                input.Click(v=>v.Trade,true,token,v=>{
                    if(v.Amount!=target||v.UnitPrice<=0||v.UnitPrice>Int64.MaxValue/target||v.Money<v.UnitPrice*target)throw new InvalidOperationException("Vial quantity, price or available gold changed. No Buy click sent.");
                    before=v.Money;cost=v.UnitPrice*target;window=v.Window.Address;
                },"Buy");
                input.Wait(v=>v.Window.Address==window&&v.TradeText=="Buy"&&v.Money>=0&&before-v.Money==cost,token);
                Remaining-=target;if(Remaining>0)Select(token);
            }
            if(Remaining>0)throw new InvalidOperationException("Purchase limit reached. Batch kept in Main.");
            return "Bought "+count+" empty vials.";
        }
    }
}
