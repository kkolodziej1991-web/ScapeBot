using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace LuaActions
{
    // A small persistent, character-scoped daily memory for optional player
    // greetings. It is deliberately separate from adaptive route learning so
    // resetting route data cannot make the bot greet everyone again.
    public sealed class GreetingStore
    {
        sealed class Entry { public string character, name, day; }
        sealed class Document { public int version = 1; public List<Entry> entries = new List<Entry>(); }
        readonly string path;
        readonly Action<string> log;
        readonly Dictionary<string,Entry> entries = new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
        static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength = 262144, RecursionLimit = 8 }; }
        static string Clean(string value, string label)
        {
            value = (value ?? "").Trim();
            if (value.Length == 0 || value.Length > 64) throw new ArgumentException("Ungueltiger " + label + ".");
            foreach (char c in value) if (Char.IsControl(c)) throw new ArgumentException("Ungueltiger " + label + ".");
            return value;
        }
        static string Key(string character, string name) { return character.Trim().ToLowerInvariant() + "\n" + name.Trim().ToLowerInvariant(); }
        static string Today() { return DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); }
        public GreetingStore(string root, Action<string> log)
        {
            path = Path.Combine(root, "greeted-players.json"); this.log = log ?? delegate { };
            Load();
        }
        void Load()
        {
            if (!File.Exists(path)) return;
            try
            {
                if (new FileInfo(path).Length > 262144) throw new InvalidDataException("Datei ist zu gross");
                var document = Serializer().Deserialize<Document>(File.ReadAllText(path));
                if (document == null || document.version != 1 || document.entries == null || document.entries.Count > 2048) throw new InvalidDataException("Format ungueltig");
                foreach (var entry in document.entries)
                {
                    if (entry == null || String.IsNullOrWhiteSpace(entry.character) || String.IsNullOrWhiteSpace(entry.name) || String.IsNullOrWhiteSpace(entry.day)) continue;
                    entries[Key(entry.character, entry.name)] = entry;
                }
                Prune(false);
            }
            catch (Exception e) { entries.Clear(); log("Begruessungsspeicher startet neu: " + e.Message); }
        }
        void Prune(bool save)
        {
            string today = Today();
            var old = new List<string>();
            foreach (var pair in entries) if (!String.Equals(pair.Value.day, today, StringComparison.Ordinal)) old.Add(pair.Key);
            foreach (var key in old) entries.Remove(key);
            if (save) Save();
        }
        void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var document = new Document(); foreach (var value in entries.Values) document.entries.Add(value);
                string temp = path + ".tmp"; File.WriteAllText(temp, Serializer().Serialize(document), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            }
            catch (Exception e) { log("Begruessungsspeicher konnte nicht gespeichert werden: " + e.Message); }
        }
        public bool TryClaim(string character, string name)
        {
            character = Clean(character, "Charaktername"); name = Clean(name, "Spielername");
            Prune(false); string key = Key(character, name); string today = Today();
            Entry current;
            if (entries.TryGetValue(key, out current) && String.Equals(current.day, today, StringComparison.Ordinal)) return false;
            entries[key] = new Entry { character = character, name = name, day = today };
            Save(); return true;
        }

#if TESTS
public static void Test(string root)
        {
            string folder = Path.Combine(root, "greeting-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            var first = new GreetingStore(folder, delegate { });
            if (!first.TryClaim("Armor Pen My Ass", "Alice") || first.TryClaim("Armor Pen My Ass", "Alice") || !first.TryClaim("Armor Pen My Ass", "Bob")) throw new Exception("daily greeting claim failed");
            var second = new GreetingStore(folder, delegate { });
            if (second.TryClaim("Armor Pen My Ass", "Alice") || !second.TryClaim("Other Character", "Alice")) throw new Exception("greeting memory was not character scoped");
            Directory.Delete(folder, true); Console.WriteLine("PASS: player greetings are persisted once per character and local day");
        }
#endif

    }
}
