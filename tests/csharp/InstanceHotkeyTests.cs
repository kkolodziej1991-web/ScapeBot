using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace LuaActions
{
    public static class InstanceHotkeyTests
    {
        sealed class Registry
        {
            public readonly HashSet<string> Keys = new HashSet<string>();
            public InstanceHotkeys Window()
            {
                var owned = new Dictionary<int, string>();
                return new InstanceHotkeys(delegate(int id, uint modifiers, uint key) {
                    string binding = modifiers + ":" + key;
                    if (!Keys.Add(binding)) return false;
                    owned.Add(id, binding);
                    return true;
                }, delegate(int id) { Keys.Remove(owned[id]); owned.Remove(id); });
            }
        }
        static void Assert(bool condition, string name)
        { if (!condition) throw new Exception("FAIL: " + name); Console.WriteLine("PASS: " + name); }

        public static void Run()
        {
            var registry = new Registry();
            using (var first = registry.Window())
            using (var second = registry.Window())
            using (var third = registry.Window())
            using (var fourth = registry.Window())
            using (var fifth = registry.Window())
            {
                Assert(first.Acquire() && first.Modifiers == 0, "first bot retains F5-F10");
                Assert(second.Acquire() && second.Modifiers == 2, "second bot remains available using Ctrl+F5-F10");
                Assert(second.Key(6) == "Ctrl+F6" && second.Help.Contains("Ctrl+F10") && second.Help.Contains("Ctrl+F8"), "help reflects calibration, rune and stop shortcuts");
                Assert(third.Acquire() && third.Modifiers == 1 && fourth.Acquire() && fourth.Modifiers == 3, "additional bots use distinct complete shortcut sets");
                Assert(!fifth.Acquire() && !fifth.Available && registry.Keys.Count == 24, "exhaustion leaves LIVE unavailable without disturbing existing bots");
                second.Dispose();
                Assert(first.Available && registry.Keys.Count == 18 && fifth.Acquire() && fifth.Modifiers == 2, "closing one bot releases only its shortcuts for reuse");
                Assert(fifth.Acquire() && registry.Keys.Count == 24, "repeated acquisition does not leak registrations");
            }
            Assert(registry.Keys.Count == 0, "disposing all windows releases every shortcut");

            // F8 is free but F6 is occupied by a different application. Roll back
            // F8 and F7 before trying the next set; neither may be stranded.
            registry = new Registry();
            string external = "16384:117";
            registry.Keys.Add(external);
            using (var window = registry.Window())
            {
                Assert(window.Acquire() && window.Modifiers == 2 && registry.Keys.Count == 7, "partial conflict rolls back before selecting alternate shortcuts");
                Assert(!registry.Keys.Contains("16384:119") && !registry.Keys.Contains("16384:118"), "failed candidate does not retain F8 or F7");
            }
            Assert(registry.Keys.Count == 1 && registry.Keys.Contains(external), "cleanup preserves another application's registration");

            int outstanding = 0;
            using (var window = new InstanceHotkeys(delegate(int id, uint modifiers, uint key) { if (id == 703) throw new InvalidOperationException("fixture"); outstanding++; return true; }, delegate(int id) { outstanding--; }))
            {
                bool failed = false;
                try { window.Acquire(); } catch (InvalidOperationException) { failed = true; }
                Assert(failed && outstanding == 0 && !window.Available, "exception during acquisition releases partial shortcut set");
            }
        }

        public static void NativeTest()
        {
            // Real HWND registrations, without showing windows or sending input.
            using (var firstWindow = new Form())
            using (var secondWindow = new Form())
            using (var first = new InstanceHotkeys(firstWindow.Handle))
            using (var second = new InstanceHotkeys(secondWindow.Handle))
            {
                Assert(first.Acquire() && second.Acquire() && first.Modifiers != second.Modifiers, "Windows accepts two bot windows with separate shortcut sets");
                Console.WriteLine("Native assignments: " + first.Range + "; " + second.Range);
                first.Dispose();
                using (var replacement = new InstanceHotkeys(firstWindow.Handle))
                    Assert(replacement.Acquire() && replacement.Modifiers != second.Modifiers, "Windows shortcut set can be reacquired after closing its owner");
            }
        }
    }
}
