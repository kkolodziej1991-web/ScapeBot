using System;
using System.Diagnostics;
using System.Threading;

namespace LuaActions {
    // Conservative first stage: one outstanding transaction; never replay an uncertain click.
    internal static class TradeConfirmation {
        internal static void ValidateBefore(VialTradeView before,int sequence,bool maximum){
            if(sequence!=1&&sequence!=2)throw new ArgumentOutOfRangeException("sequence");
            string mode=sequence==1?"Buy":"Sell";
            if(before==null||before.Window==null||before.Trade==null||before.TradeText!=mode||before.SelectedId<=0||!VialTradeView.EmptyName(before.SelectedName)||before.Amount<1||before.UnitPrice<=0||before.Money<0||before.UnitPrice>Int64.MaxValue/before.Amount)
                throw new InvalidOperationException("Confirmed trade requires a selected empty vial, readable quantity, price and gold on the "+mode+" tab. No trade click sent.");
            if(!before.Trade.Enabled)throw new InvalidOperationException("Confirmed trade: NPC button is disabled. No trade click sent; check capacity, stock and backpack contents.");
            int expectedMaximum=sequence==2&&before.Owned>=0?Math.Min(100,before.Owned):100;
            if(maximum&&before.Amount!=expectedMaximum)
                throw new InvalidOperationException("Confirmed trade: maximum quantity is not confirmed (expected "+expectedMaximum+", read "+before.Amount+"). No trade click sent; check the slider/maximum shortcut.");
        }
        internal static void RequireUnchanged(VialTradeView before,VialTradeView current,int sequence,bool maximum){
            ValidateBefore(current,sequence,maximum);
            if(current.Window.Address!=before.Window.Address||current.Trade.Address!=before.Trade.Address||current.Trade.Bounds!=before.Trade.Bounds||current.SelectedId!=before.SelectedId||current.Amount!=before.Amount||current.UnitPrice!=before.UnitPrice||current.Money!=before.Money)
                throw new InvalidOperationException("Confirmed trade state changed before pressing. No trade click sent.");
        }
        internal static bool Send(Func<VialTradeView> read,Action<VialTradeView> send,int sequence,CancellationToken token,Action<string> log,int timeoutMs=2500,bool maximum=false){
            if(timeoutMs<0||timeoutMs>60000)throw new ArgumentOutOfRangeException("timeoutMs");
            token.ThrowIfCancellationRequested();
            string mode=sequence==1?"Buy":"Sell";
            var before=read();
            ValidateBefore(before,sequence,maximum);
            long value=before.UnitPrice*before.Amount;
            if(sequence==1&&before.Money<value||sequence==2&&before.Money>Int64.MaxValue-value)
                throw new InvalidOperationException("Confirmed trade: invalid gold balance for this quantity. No trade click sent.");
            long expected=sequence==1?before.Money-value:before.Money+value;
            int amount=before.Amount;var timer=Stopwatch.StartNew();
            token.ThrowIfCancellationRequested();send(before);
            while(true){
                token.ThrowIfCancellationRequested();var after=read();
                if(after==null||after.Window==null||after.Window.Address!=before.Window.Address||after.TradeText!=mode)
                    throw new InvalidOperationException("Confirmed trade: NPC window or tab changed after input. Transaction uncertain; no repeat sent.");
                bool finalSale=sequence==2&&after.SelectedId==0&&before.Owned==amount&&after.Money==expected;
                if(!finalSale&&(after.SelectedId!=before.SelectedId||!VialTradeView.EmptyName(after.SelectedName)||after.UnitPrice!=before.UnitPrice))
                    throw new InvalidOperationException("Confirmed trade: selected item or price changed after input. Transaction uncertain; no repeat sent.");
                bool inventoryConfirmed=sequence!=2||before.Owned<0||finalSale||after.Owned>=0&&before.Owned-after.Owned==amount;
                if(after.Money==expected&&inventoryConfirmed){
                    if(log!=null)log("Confirmed "+mode+": "+amount+" vials; gold "+before.Money+" -> "+expected+"; "+timer.ElapsedMilliseconds+" ms. Gold confirmation is not a full-backpack audit.");
                    return sequence==2&&before.Owned==amount&&(finalSale||after.Owned==0);
                }
                if(after.Money>=0&&after.Money!=before.Money&&after.Money!=expected)
                    throw new InvalidOperationException("Confirmed trade: unexpected gold change (possible partial transaction). Stopped; no repeat sent.");
                if(timer.ElapsedMilliseconds>=timeoutMs)
                    throw new InvalidOperationException("Confirmed trade timed out. The original transaction may still complete. Backpack kept at trade position; no repeat sent.");
                if(token.WaitHandle.WaitOne(20))token.ThrowIfCancellationRequested();
            }
        }
    }
}
