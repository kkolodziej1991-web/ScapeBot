using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace LuaActions {
    internal sealed class BackgroundInputUnavailableException : InvalidOperationException {
        public BackgroundInputUnavailableException(string reason):base(reason){}
    }
    internal static class WindowKeyboard {
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint key,uint mode);
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SendMessageTimeout(IntPtr window,uint message,UIntPtr key,IntPtr flags,uint options,uint timeout,out UIntPtr result);
        internal static uint Flags(int key,bool up,uint scan){return 1u|(scan<<16)|((key>=37&&key<=40)?1u<<24:0u)|(up?0xC0000000u:0u);}
        internal static void Gesture(int[] keys,int hold,Action<int,bool> send,Action check,Action<int> wait,CancellationToken token) {
            if(keys==null||keys.Length<1||keys.Length>2||hold<0||hold>5000)throw new ArgumentException("Invalid window keyboard gesture.");
            var attempted=new List<int>();
            try {
                foreach(int key in keys){token.ThrowIfCancellationRequested();check();attempted.Add(key);send(key,false);}
                wait(hold);token.ThrowIfCancellationRequested();check();
            } finally {
                Exception failure=null;
                for(int index=attempted.Count-1;index>=0;index--)try{send(attempted[index],true);}catch(Exception error){failure=error;}
                if(failure!=null)throw failure;
            }
        }
        internal static void Send(IntPtr window,int pid,int[] keys,int hold,Action check,CancellationToken token) {
            Gesture(keys,hold,delegate(int key,bool up) {
                // Releases stay bound to the same process, including after a pause or minimization.
                if(!Native.Matches(window,pid)){if(up)return;throw new InvalidOperationException("The selected game process changed.");}
                UIntPtr result;uint flags=Flags(key,up,MapVirtualKey((uint)key,0));
                if(SendMessageTimeout(window,up?0x101u:0x100u,new UIntPtr((uint)key),new IntPtr(unchecked((int)flags)),2,250,out result)==IntPtr.Zero)
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"The game window did not acknowledge a keyboard message.");
            },check,ms=>ActionWaitScope.Wait(ms,token,"window keyboard hold"),token);
        }
    }
}
