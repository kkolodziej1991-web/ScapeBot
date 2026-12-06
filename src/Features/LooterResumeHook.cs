using System;
using System.Runtime.InteropServices;
namespace LuaActions {
    internal sealed class LooterResumeHook : IDisposable {
        delegate IntPtr Callback(int code,IntPtr message,IntPtr data);readonly Callback callback;readonly int key;readonly Func<bool> focused;readonly Action resume;IntPtr hook;bool down;
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int id,Callback callback,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        public LooterResumeHook(int key,Func<bool> focused,Action resume){this.key=key;this.focused=focused;this.resume=resume;callback=Handle;hook=SetWindowsHookEx(13,callback,GetModuleHandle(null),0);if(hook==IntPtr.Zero)throw new InvalidOperationException("Resume key listener could not start ("+Marshal.GetLastWin32Error()+").");}
        IntPtr Handle(int code,IntPtr message,IntPtr data){try{if(code>=0&&Marshal.ReadInt32(data)==key){int kind=message.ToInt32();if(kind==0x101||kind==0x105)down=false;else if(kind==0x100||kind==0x104){if(!down&&focused())resume();down=true;}}}catch(InvalidOperationException){}return CallNextHookEx(hook,code,message,data);}
        public void Dispose(){if(hook!=IntPtr.Zero){UnhookWindowsHookEx(hook);hook=IntPtr.Zero;}GC.KeepAlive(callback);}
    }
}
