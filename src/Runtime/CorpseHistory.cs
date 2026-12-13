using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;

namespace LuaActions
{
    internal static class CorpseHistory
    {
        struct Entry
        {
            public DynValue Key;
            public double Seen;
        }

        // Match MoonSharp's pairs order and unstable sort, including ties.
        // Return only eviction candidates. Lua owns all session mutations.
        internal static DynValue Overflow(Script script, DynValue memory, double now)
        {
            if (memory.Type != DataType.Table || memory.Table.MetaTable != null) return DynValue.Nil;
            var entries = new List<Entry>(4608);
            foreach (var pair in memory.Table.Pairs)
            {
                if (pair.Value.IsNil()) continue;
                // Bound work outside the Lua instruction budget.
                if (entries.Count >= 8192 || pair.Value.Type != DataType.Table) return DynValue.Nil;
                var seen = pair.Value.Table.Get("seen");
                if (seen.Type != DataType.Number || Double.IsNaN(seen.Number)) return DynValue.Nil;
                entries.Add(new Entry { Key = pair.Key, Seen = seen.Number });
            }
            entries.Sort((a,b) => a.Seen.CompareTo(b.Seen));
            var keys = new Table(script);
            for (int i = 0; i < entries.Count; i++)
            {
                if (i >= entries.Count - 4096 && now - entries[i].Seen < 3600000) break;
                keys.Set(i + 1, entries[i].Key);
            }
            return DynValue.NewTuple(DynValue.NewTable(keys), DynValue.NewNumber(entries.Count));
        }
    }
}
