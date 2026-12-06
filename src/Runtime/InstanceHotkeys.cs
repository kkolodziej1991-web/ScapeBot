using System;
using System.Collections.Generic;

namespace LuaActions
{
    // Reserve a complete set for each window. A failed candidate is rolled back,
    // so two processes cannot leave each other with half of a shortcut set.
    internal sealed class InstanceHotkeys : IDisposable
    {
        static readonly uint[] ModifierChoices = { 0, 2, 1, 3 };
        static readonly uint[] Keys = { 0x77, 0x76, 0x75, 0x74, 0x78, 0x79 };
        readonly Func<int, uint, uint, bool> register;
        readonly Action<int> unregister;
        readonly List<int> registered = new List<int>();
        public bool Available { get; private set; }
        public uint Modifiers { get; private set; }
        public string Prefix { get { return Modifiers == 2 ? "Ctrl+" : Modifiers == 1 ? "Alt+" : Modifiers == 3 ? "Ctrl+Alt+" : ""; } }
        public string Key(int number) { return Prefix + "F" + number; }
        public string Range { get { return Key(5) + " through " + Key(10); } }
        public string Help { get { return Key(5) + "  Record stairs\n" + Key(6) + "  Calibrate view (arm on Home first)\n" + Key(7) + "  Record waypoint\n" + Key(8) + "  Stop\n" + Key(9) + "  Pause / Resume\n" + Key(10) + " Record healing rune\n\nF8 remains an emergency stop for all bot sessions. Input requires the selected game client in the foreground."; } }

        public InstanceHotkeys(IntPtr window)
            : this(delegate(int id, uint modifiers, uint key) { return Native.RegisterHotKey(window, id, modifiers, key); },
                   delegate(int id) { Native.UnregisterHotKey(window, id); }) { }

        internal InstanceHotkeys(Func<int, uint, uint, bool> register, Action<int> unregister)
        { this.register = register; this.unregister = unregister; }

        public bool Acquire()
        {
            if (Available) return true;
            foreach (uint modifiers in ModifierChoices)
            {
                try
                {
                    for (int index = 0; index < Keys.Length; index++)
                    {
                        int id = 701 + index;
                        if (!register(id, modifiers | 0x4000, Keys[index])) break;
                        registered.Add(id);
                    }
                    if (registered.Count == Keys.Length)
                    {
                        Modifiers = modifiers;
                        Available = true;
                        return true;
                    }
                }
                finally { if (!Available) Release(); }
            }
            return false;
        }

        void Release()
        {
            for (int index = registered.Count - 1; index >= 0; index--) unregister(registered[index]);
            registered.Clear();
            Available = false;
        }

        public void Dispose() { Release(); }
    }
}
