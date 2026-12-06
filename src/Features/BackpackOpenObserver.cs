using System;
using System.Drawing;
using System.Runtime.InteropServices;
namespace LuaActions {
    // Observe manual right-clicks only; never inject or suppress client input.
    internal sealed class BackpackOpenObserver : IDisposable {
        delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
        [StructLayout(LayoutKind.Sequential)] struct Mouse {public Point Point;public uint Data,Flags,Time;public IntPtr Extra;}
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id,Hook hook,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        readonly Hook callback;readonly Action<Point> clicked;IntPtr handle;
        public BackpackOpenObserver(Action<Point> clicked){this.clicked=clicked;callback=Observe;handle=SetWindowsHookEx(14,callback,GetModuleHandle(null),0);}
        IntPtr Observe(int code,IntPtr message,IntPtr data){if(code>=0&&message.ToInt32()==0x204){var mouse=(Mouse)Marshal.PtrToStructure(data,typeof(Mouse));if((mouse.Flags&1)==0)try{clicked(mouse.Point);}catch{}}return CallNextHookEx(handle,code,message,data);}
        public void Dispose(){if(handle!=IntPtr.Zero){UnhookWindowsHookEx(handle);handle=IntPtr.Zero;}}
    }
}
