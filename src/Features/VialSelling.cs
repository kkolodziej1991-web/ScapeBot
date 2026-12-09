using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LuaActions {
    internal sealed class VialTradeView {
        public UiWidgetSnapshot Root,Window,SellTab,BuyTab,Row,Quantity,Trade;
        public string SelectedName,TradeText;public int SelectedId,Owned;
        public long Money,UnitPrice;public int Amount;
        internal static long Number(string text){long n;return Int64.TryParse(Regex.Replace(text??"",@"[^0-9]",""),out n)?n:-1;}
        internal void ReadSelection(UiWidgetSnapshot info,Func<UiWidgetSnapshot,string> text){
            SelectedId=0;SelectedName="";Owned=-1;Quantity=null;UnitPrice=-1;Amount=-1;
            // Before selecting an item, infoBox is hidden and the UI reader
            // intentionally omits its descendants. Selection must still work.
            if(info==null||!info.Visible)return;
            Quantity=info.Child("quantityScroll");SelectedName=text(info.Child("selectedName"));
            var match=Regex.Match(text(info.Child("selectedId")),@"^Id:\s*(\d+)$");SelectedId=match.Success?Int32.Parse(match.Groups[1].Value):0;
            int owned;if(Int32.TryParse(Regex.Replace(text(info.Child("available")),@"[, .]",""),out owned)&&owned>=0)Owned=owned;
            UnitPrice=Number(text(info.Child("unitPrice")));var value=Quantity==null?null:Quantity.Child("valueLabel");long amount=value==null?-1:Number(text(value));if(amount>=0&&amount<=Int32.MaxValue)Amount=(int)amount;
        }
        public Point Centre(UiWidgetSnapshot widget){
            if(widget==null||!widget.Visible||!widget.Enabled||widget.Bounds.Width<8||widget.Bounds.Height<8||!Window.Bounds.Contains(widget.Bounds))throw new InvalidOperationException("Keep the NPC trade controls visible and enabled.");
            var point=new Point(widget.Bounds.Left+widget.Bounds.Width/2,widget.Bounds.Top+widget.Bounds.Height/2);
            if(widget==Quantity){var inc=widget.Child("incrementButton");if(inc==null)throw new InvalidOperationException("Trade quantity control is unavailable.");point.X=inc.Bounds.Left-2;}
            var hit=Root.Hit(point);
            if(!Contains(widget,hit))throw new InvalidOperationException("NPC trade control is covered.");return point;
        }
        static bool Contains(UiWidgetSnapshot parent,UiWidgetSnapshot target){if(parent==null||target==null)return false;if(parent==target)return true;foreach(var c in parent.Children)if(Contains(c,target))return true;return false;}
        internal static bool EmptyName(string name){return String.Equals(name,"vial",StringComparison.OrdinalIgnoreCase)||String.Equals(name,"empty vial",StringComparison.OrdinalIgnoreCase);}
        public void RequireVial(HashSet<int> ids,string mode="Sell"){if(TradeText!=mode||!ids.Contains(SelectedId)||!EmptyName(SelectedName))throw new InvalidOperationException("Select an empty vial on the NPC "+mode+" tab.");}
    }
    public sealed partial class ClientData {
        internal VialTradeView VialTrade(HashSet<int> ids){
            return UiSnapshotRecovery.Read(delegate{return ReadSnapshot(delegate{
                var reader=new ClientUiReader(delegate(long a,int n){return ReadClient(a,n);},Info.Base,profile);var root=reader.Read();var found=new List<UiWidgetSnapshot>();root.Find("npcWindow",found);
                if(found.Count!=1)throw new InvalidOperationException("Open NPC Trade before selling vials.");var window=found[0];
                var action=window.Child("actionPanel");var info=action==null?null:action.Child("infoBox");var box=action==null?null:action.Child("tradeBox");
                if(info==null||box==null)throw new InvalidOperationException("NPC trade panel is unavailable.");
                var view=new VialTradeView {Root=root,Window=window,SellTab=window.Child("sellTab"),BuyTab=window.Child("buyTab"),Trade=box.Child("tradeButton")};
                view.TradeText=reader.Text(view.Trade);view.ReadSelection(info,reader.Text);
                var moneyBox=action.Child("moneyBox");view.Money=VialTradeView.Number(reader.Text(moneyBox==null?null:moneyBox.Child("money")));
                var frame=window.Child("itemsFrame");var panel=frame==null?null:frame.Child("itemsPanel");
                if(panel!=null)foreach(var row in panel.Children){if(!row.Visible)continue;var item=row.Child("item");var name=row.Child("name");if(item!=null&&item.Visible&&ids.Contains(item.ItemId)&&name!=null&&VialTradeView.EmptyName(reader.Text(name))){if(view.Row!=null)throw new InvalidOperationException("More than one empty-vial trade entry is visible.");view.Row=row;}}
                reader.Verify();return view;
            },"NPC trade UI");},UiReadSafetyCheck,UiReadCancellation);
        }
    }
    internal sealed class VialSelling {
        public int Remaining {get;private set;}
        readonly Func<VialTradeView> read;readonly IActionSink sink;readonly HashSet<int> ids;
        public VialSelling(Func<VialTradeView> read,IActionSink sink,HashSet<int> ids){this.read=read;this.sink=sink;this.ids=new HashSet<int>(ids);}
        internal void Click(Func<VialTradeView,UiWidgetSnapshot> choose,bool selected,CancellationToken token,Action<VialTradeView> capture=null,string mode="Sell"){
            var before=read();if(selected)before.RequireVial(ids,mode);var target=choose(before);var point=before.Centre(target);
            VerifiedInput.Send(sink,point,VerifiedClickKind.NpcTrade,delegate{var current=read();if(selected)current.RequireVial(ids,mode);var actual=choose(current);if(current.Window.Address!=before.Window.Address||actual==null||actual.Address!=target.Address||current.Centre(actual)!=point)throw new InputTargetChangedException("NPC trade target changed.",null);if(capture!=null)capture(current);},token);
        }
        internal VialTradeView Wait(Func<VialTradeView,bool> done,CancellationToken token){var timer=Stopwatch.StartNew();while(timer.ElapsedMilliseconds<2500){token.ThrowIfCancellationRequested();var current=read();if(done(current))return current;if(token.WaitHandle.WaitOne(20))token.ThrowIfCancellationRequested();}throw new InvalidOperationException("NPC trade response was not confirmed. No repeated trade click sent.");}
        public string Sell(CancellationToken token){
            if(ids.Count==0)throw new InvalidOperationException("Recognize the empty-vial type before selling.");
            if(read().TradeText!="Sell"){Click(v=>v.SellTab,false,token);Wait(v=>v.TradeText=="Sell",token);}
            Click(v=>v.Row,false,token);var selected=Wait(v=>ids.Contains(v.SelectedId)&&v.TradeText=="Sell",token);selected.RequireVial(ids);
            int initial=selected.Owned;Remaining=initial;if(initial<0)throw new InvalidOperationException("Cannot read the NPC vial count.");if(initial==0)return "No empty vials owned.";
            var total=Stopwatch.StartNew();int remaining=initial;
            for(int sale=0;sale<1000&&remaining>0&&total.ElapsedMilliseconds<120000;sale++){
                token.ThrowIfCancellationRequested();
                if(remaining>1)Click(v=>v.Quantity,true,token);
                int before=remaining,amount=-1;long money=-1,price=-1,window=0;
                Click(v=>v.Trade,true,token,v=>{amount=v.Amount;money=v.Money;price=v.UnitPrice;window=v.Window.Address;});
                var after=Wait(v=>v.Window.Address==window&&v.TradeText=="Sell"&&
                    (v.SelectedId==selected.SelectedId&&v.Owned>=0&&v.Owned<before||FinalSale(v,before,amount,money,price)),token);
                remaining=after.SelectedId==selected.SelectedId&&after.Owned>=0?after.Owned:0;Remaining=remaining;
            }
            return "Sold "+(initial-remaining)+" empty vials; "+remaining+" remaining.";
        }
        internal static bool FinalSale(VialTradeView after,int owned,int amount,long money,long price){
            return owned>0&&amount==owned&&money>=0&&price>0&&price<=Int64.MaxValue/owned&&after.SelectedId==0&&after.Row==null&&after.Money>=money&&after.Money-money==price*owned;
        }
    }
    internal static class VialBatchSale {
        public static bool Run(Action pull,Func<bool> hasBatch,Func<int> sell,Action putBack,CancellationToken token,string incomplete="Vials remain unsold. Batch kept in Main; finish selling before Put back."){
            token.ThrowIfCancellationRequested();pull();token.ThrowIfCancellationRequested();if(!hasBatch())return false;
            if(sell()!=0)throw new InvalidOperationException(incomplete);
            token.ThrowIfCancellationRequested();putBack();return true;
        }
    }
}
