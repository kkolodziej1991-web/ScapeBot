using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace LuaActions {
    internal sealed class TradeHelperHotkeys : IDisposable {
        internal const int Buy=951,Sell=952,Stop=953;
        readonly Func<int,uint,uint,bool> register;readonly Action<int> unregister;
        readonly List<int> owned=new List<int>();
        public bool Available {get;private set;}
        public string Failure {get;private set;}
        public TradeHelperHotkeys(IntPtr window):this(delegate(int id,uint modifiers,uint key){return Native.RegisterHotKey(window,id,modifiers,key);},delegate(int id){Native.UnregisterHotKey(window,id);}){}
        internal TradeHelperHotkeys(Func<int,uint,uint,bool> register,Action<int> unregister){this.register=register;this.unregister=unregister;}
        internal static bool ValidActionKey(Keys key){return key!=Keys.F3&&TradeMacroSettings.ValidKey(key);}
        public bool Acquire(Keys buy,Keys sell){
            if(Available)return true;
            if(!ValidActionKey(buy)||!ValidActionKey(sell)||buy==sell){Failure="Choose different Buy/Sell hotkeys. Plain F3 stops this helper; F8 is the emergency stop.";return false;}
            int[] ids={Stop,Buy,Sell};Keys[] keys={Keys.F3,buy,sell};
            try{
                for(int i=0;i<ids.Length;i++){
                    var key=keys[i];uint modifiers=0x4000;
                    if((key&Keys.Control)!=0)modifiers|=2;if((key&Keys.Alt)!=0)modifiers|=1;if((key&Keys.Shift)!=0)modifiers|=4;
                    if(!register(ids[i],modifiers,(uint)(key&Keys.KeyCode))){Failure=i==0?"F3 Stop is in use. Close the application using F3 before activating this helper.":(i==1?"Buy":"Sell")+" hotkey is in use. Choose another Buy/Sell hotkey.";return false;}
                    owned.Add(ids[i]);
                }
                Available=true;Failure=null;return true;
            }finally{if(!Available)Dispose();}
        }
        public void Dispose(){for(int i=owned.Count-1;i>=0;i--)unregister(owned[i]);owned.Clear();Available=false;}
    }
}
