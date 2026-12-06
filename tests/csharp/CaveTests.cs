using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Diagnostics;
using System.IO;

namespace LuaActions
{
    public static class CaveTests
    {
        static int passed;
        static void Assert(bool value, string name) { if (!value) throw new Exception("FAIL: " + name); passed++; Console.WriteLine("PASS: " + name); }
        static Raster Solid(int width, int height, int color)
        {
            var raster = new Raster { Width = width, Height = height, Data = new int[width * height] };
            for (int i = 0; i < raster.Data.Length; i++) raster.Data[i] = color;
            return raster;
        }
        static void Cross(Raster image, Point point)
        { for (int i = -4; i <= 4; i++) { image.Data[point.Y * image.Width + point.X + i] = 0xffffff; image.Data[(point.Y + i) * image.Width + point.X] = 0xffffff; } }
        static void Paste(Raster image, Raster patch, Point top)
        { for (int y = 0; y < patch.Height; y++) Array.Copy(patch.Data, y * patch.Width, image.Data, (top.Y + y) * image.Width + top.X, patch.Width); }
        static HuntFrame Frame(BattleState battle, int x, bool target)
        { return new HuntFrame { Battle = battle, Targeted = target, Match = new MapMatch { Found = true, Center = new Point(x, 50), Score = 1 } }; }
        public static void Run(string root)
        {
            passed = 0;
            var empty = Solid(160, 100, 0x292929);
            Assert(CaveVision.Battle(empty, empty).Battle == BattleState.Empty, "empty battle reference");
            var occupied = Solid(160, 100, 0x292929);
            for (int x = 35; x < 105; x++) occupied.Data[25 * 160 + x] = 0x00cc22;
            Assert(CaveVision.Battle(occupied, empty).Battle == BattleState.Occupied, "health bar detects creature");
            for (int n = 0; n < 10; n++) { occupied.Data[10 * 160 + 3 + n] = 0xbb0000; occupied.Data[(10 + n) * 160 + 3] = 0xbb0000; }
            Assert(CaveVision.Battle(occupied, empty).Targeted, "target corner recognized");
            Assert(CaveVision.Battle(Solid(160, 100, 0x666666), empty).Battle == BattleState.Unknown, "changed UI is unknown, not empty");
            var template = Solid(25, 25, 0); var random = new Random(74);
            for (int i = 0; i < template.Data.Length; i++) template.Data[i] = random.Next(0xeeeeee);
            Cross(template, new Point(12, 12));
            var map = Solid(160, 160, 0x222222); Paste(map, template, new Point(100, 60)); Cross(map, new Point(80, 80));
            var match = CaveVision.Find(map, template, new Point(80, 80), CancellationToken.None);
            Assert(match.Found && match.Center == new Point(112, 72), "waypoint located away from player");
            Paste(map, template, new Point(10, 10));
            Assert(!CaveVision.Find(map, template, new Point(80, 80), CancellationToken.None).Found, "duplicate waypoint terrain rejected");
            Assert(!CaveVision.Find(Solid(100, 100, 0x222222), Solid(25, 25, 0x222222), new Point(50, 50), CancellationToken.None).Found, "uniform minimap cannot be a waypoint");
            var shifted = Solid(100, 100, 0x111111); Paste(shifted, template, new Point(38, 38)); Cross(shifted, new Point(50, 50));
            Assert(CaveVision.Find(shifted, template, new Point(50, 50), CancellationToken.None).Found, "arrival matches despite player cross");
            Assert(CaveVision.HasCross(shifted, new Point(50, 50)) && !CaveVision.HasCross(shifted, new Point(80, 80)), "player cross anchors minimap");
            var center = new Point(50, 50); var state = new HuntState();
            Assert(state.Step(Frame(BattleState.Empty, 90, false), center, 0).Action == HuntAction.None, "empty battle debounce");
            Assert(state.Step(Frame(BattleState.Empty, 90, false), center, 600).Action == HuntAction.Walk, "clear battle permits walking");
            Assert(state.Step(Frame(BattleState.Occupied, 90, false), center, 700).Action == HuntAction.HaltWalk, "combat interrupts walking first");
            Assert(state.Step(Frame(BattleState.Occupied, 90, false), center, 800).Action == HuntAction.Attack, "target acquired after walk cancellation");
            Assert(state.Step(Frame(BattleState.Occupied, 90, true), center, 2200).Action == HuntAction.None, "existing target retained");
            Assert(state.Step(Frame(BattleState.Empty, 90, false), center, 2300).Action == HuntAction.None, "combat ending debounced");
            Assert(state.Step(Frame(BattleState.Empty, 90, false), center, 3000).Action == HuntAction.Walk, "route resumes after battle");
            Assert(state.Step(Frame(BattleState.Empty, 50, false), center, 3100).Action == HuntAction.None, "arrival first observation");
            state.Step(Frame(BattleState.Empty, 50, false), center, 3200);
            Assert(state.Step(Frame(BattleState.Empty, 50, false), center, 3300).Action == HuntAction.Reached, "three observations confirm arrival");
            state = new HuntState(); state.Step(Frame(BattleState.Empty, 90, false), center, 0); state.Step(Frame(BattleState.Empty, 90, false), center, 600);
            Assert(state.Step(Frame(BattleState.Unknown, 90, false), center, 700).Action == HuntAction.HaltWalk, "unknown battle cancels movement");
            bool rejected = false; try { state.Step(Frame(BattleState.Unknown, 90, false), center, 2800); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "unknown battle times out");
            state = new HuntState(); state.Step(Frame(BattleState.Empty, 90, false), center, 0); state.Step(Frame(BattleState.Empty, 90, false), center, 600);
            rejected = false; try { state.Step(Frame(BattleState.Empty, 90, false), center, 32000); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "stuck route times out without claiming arrival");
            state = new HuntState(); state.Step(Frame(BattleState.Occupied, 90, true), center, 0);
            rejected = false; try { state.Step(Frame(BattleState.Occupied, 90, true), center, 91000); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "combat timeout");
            state = new HuntState(); var lostPoint = Frame(BattleState.Empty, 90, false); lostPoint.Match.Found = false;
            state.Step(lostPoint, center, 0); state.Step(lostPoint, center, 600);
            rejected = false; try { state.Step(lostPoint, center, 5800); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "missing or ambiguous waypoint stops route");
            state = new HuntState(); state.Step(Frame(BattleState.Empty, 50, false), center, 0); state.Step(Frame(BattleState.Empty, 50, false), center, 600);
            state.Step(Frame(BattleState.Occupied, 50, false), center, 700); state.Step(Frame(BattleState.Empty, 50, false), center, 800);
            Assert(state.Step(Frame(BattleState.Empty, 50, false), center, 1400).Action != HuntAction.Reached, "combat resets arrival confirmation");
            var config = new CaveConfig { ClientWidth = 300, ClientHeight = 300, CrossX = 50, CrossY = 50, Map = new Area(new Rectangle(0, 0, 100, 100)), Battle = new Area(new Rectangle(130, 0, 160, 100)), EmptyBattle = empty };
            config.Route.Add(new Waypoint { Name = "A", Image = template }); config.Route.Add(new Waypoint { Name = "B", Image = template });
            var log = new List<string>(); var preview = new PreviewSink();
            new Runner(preview, log.Add, config).Run("for round=1,2 do for i=1,bot.routeSize() do local ok=bot.walkTo(i); if not ok then bot.key('F1') end end end", CancellationToken.None);
            Assert(log.Count == 4 && log[0].Contains("A") && log[1].Contains("B") && log[2].Contains("A") && preview.Keys == 0 && preview.Clicks == 0, "Lua route loops, return values and dry-run isolation");
            rejected = false; try { new CaveSession(config, preview, log.Add).WalkTo(3, CancellationToken.None); } catch (ArgumentException) { rejected = true; }
            Assert(rejected, "invalid route index rejected");
            var copy = config.Copy(); config.Route[0].Name = "Changed";
            Assert(copy.Route[0].Name == "A" && copy.EmptyBattle.Valid(160, 100), "configuration snapshot preserves route and images");
            using (var canceled = new CancellationTokenSource())
            {
                canceled.Cancel(); bool stopped = false;
                try { CaveVision.Find(map, template, center, canceled.Token); } catch (OperationCanceledException) { stopped = true; }
                Assert(stopped, "image matching cancellation");
            }
            var watch = Stopwatch.StartNew(); CaveVision.Find(map, template, new Point(80, 80), CancellationToken.None);
            Console.WriteLine("160x160 minimap matching: " + watch.ElapsedMilliseconds + " ms");
            string reference = Path.Combine(root, "..", "battle-route-companion", "checkpoint-test-star.png");
            if (File.Exists(reference))
            {
                using (var image = new Bitmap(reference))
                {
                    var original = new Raster(image); var anchor = new Point(166, 123);
                    Assert(CaveVision.HasCross(original, anchor), "player cross in existing TibiaScape screenshot");
                    var patch = original.Crop(new Rectangle(anchor.X - 12, anchor.Y - 12, 25, 25));
                    var terrain = Solid(original.Width, original.Height, 0);
                    for (int y = 0; y < original.Height - 9; y++) for (int x = 0; x < original.Width - 18; x++) terrain.Data[y * terrain.Width + x] = original.At(x + 18, y + 9);
                    Cross(terrain, anchor); watch.Restart(); var actual = CaveVision.Find(terrain, patch, anchor, CancellationToken.None);
                    Assert(actual.Found && actual.Center == new Point(148, 114), "real minimap terrain recognized after simulated scrolling");
                    Console.WriteLine("Existing screenshot " + original.Width + "x" + original.Height + ": " + watch.ElapsedMilliseconds + " ms, score " + actual.Score);
                }
            }
            Console.WriteLine(passed + " cavebot tests passed; no native inputs.");
        }
    }
}
