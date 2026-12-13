using System;
using System.ComponentModel;
using System.IO;

namespace LuaActions {
    public sealed class TradeMacroDelays {
        [Category("Buy / Sell"),DisplayName("Backpack slot retry timeout (ms)"),Description("Waits for an empty backpack source or an unconfirmed pickup/return to update. A missed drag can retry twice with normal drag timing if the same backpack and destination remain unchanged; move observation waits at least 200 ms. No added pause when ready. Default 2000 ms; range 0-60000 ms.")]
        public int BackpackReadyTimeoutMs {get;set;}
        [Category("Buy / Sell"),DisplayName("Before returning backpack, including MAX (ms)"),Description("Shared pause before starting the return drag. Applies to Buy and Sell, including MAX. Default 50 ms; range 0-60000 ms.")]
        public int ReturnSettleMs {get;set;}
        [Category("Buy / F1"),DisplayName("1. Before taking backpack (ms)"),Description("Pause at the start of each Buy loop. Range: 0-60000 ms.")]
        public int BuyStartMs {get;set;}
        [Category("Buy / F1"),DisplayName("2. Taking backpack: drag pause (ms)"),Description("Wait before releasing the backpack at the Buy destination. Range: 0-1000 ms.")]
        public int BuyTakeDragMs {get;set;}
        [Category("Buy / F1"),DisplayName("3. After placing backpack (ms)"),Description("Fallback pause when pickup verification is unavailable. Confirmed pickups continue immediately. Range: 0-60000 ms.")]
        public int BuyAfterTakeMs {get;set;}
        [Category("Buy / Sell"),DisplayName("After each Buy/Sell click (ms)"),Description("Shared pause after each repeated Buy or Sell click. Range: 0-60000 ms.")]
        public int BuyClickGapMs {get;set;}
        [Category("Buy / F1"),DisplayName("5. Before returning backpack (ms)"),Description("Additional pause after the purchase clicks, before taking the backpack back. Range: 0-60000 ms.")]
        public int BuyBeforeReturnMs {get;set;}
        [Category("Buy / F1"),DisplayName("6. Returning backpack: drag pause (ms)"),Description("Wait before releasing the backpack in its original position. Range: 0-1000 ms.")]
        public int BuyReturnDragMs {get;set;}
        [Category("Buy / F1"),DisplayName("7. After returning backpack (ms)"),Description("Fallback pause after return. Confirmed returns continue immediately. Range: 0-60000 ms.")]
        public int BuyEndMs {get;set;}
        [Category("Sell / F2"),DisplayName("1. Before taking backpack (ms)"),Description("Pause at the start of Sell. Range: 0-60000 ms.")]
        public int SellStartMs {get;set;}
        [Category("Sell / F2"),DisplayName("2. Taking backpack: drag pause (ms)"),Description("Wait before releasing the backpack at the Sell destination. Range: 0-1000 ms.")]
        public int SellTakeDragMs {get;set;}
        [Category("Sell / F2"),DisplayName("3. After placing backpack (ms)"),Description("Fallback pause when pickup verification is unavailable. Confirmed pickups continue immediately. Range: 0-60000 ms.")]
        public int SellAfterTakeMs {get;set;}
        [Category("Sell / F2"),DisplayName("4. After Sell click 1 (ms)"),Description("Pause between Sell clicks 1 and 2. Range: 0-60000 ms.")]
        [Browsable(false)] public int SellAfterClick1Ms {get;set;}
        [Category("Sell / F2"),DisplayName("5. After Sell click 2 (ms)"),Description("Pause between Sell clicks 2 and 3. Range: 0-60000 ms.")]
        [Browsable(false)] public int SellAfterClick2Ms {get;set;}
        [Category("Sell / F2"),DisplayName("6. After Sell click 3 (ms)"),Description("Pause before returning the backpack. Range: 0-60000 ms.")]
        [Browsable(false)] public int SellAfterClick3Ms {get;set;}
        [Category("Sell / F2"),DisplayName("7. Returning backpack: drag pause (ms)"),Description("Wait before releasing the backpack in its original position. Range: 0-1000 ms.")]
        public int SellReturnDragMs {get;set;}
        [Category("Sell / F2"),DisplayName("8. After returning backpack (ms)"),Description("Fallback pause after return. Confirmed returns continue immediately. Range: 0-60000 ms.")]
        public int SellEndMs {get;set;}
        public TradeMacroDelays(){
            BackpackReadyTimeoutMs=2000;
            ReturnSettleMs=50;
            BuyStartMs=BuyTakeDragMs=BuyBeforeReturnMs=BuyReturnDragMs=80;BuyAfterTakeMs=100;BuyClickGapMs=40;BuyEndMs=150;
            SellStartMs=SellTakeDragMs=SellReturnDragMs=50;SellAfterTakeMs=SellAfterClick3Ms=100;SellAfterClick1Ms=60;SellAfterClick2Ms=40;
        }
        public void Validate(){
            foreach(PropertyDescriptor field in TypeDescriptor.GetProperties(this)){
                if(field.PropertyType!=typeof(int))continue;
                int value=(int)field.GetValue(this),maximum=field.Name.IndexOf("Drag",StringComparison.Ordinal)>=0?1000:60000;
                if(value<0||value>maximum)throw new InvalidDataException(field.DisplayName+" must be between 0 and "+maximum+" ms.");
            }
        }
    }
}
