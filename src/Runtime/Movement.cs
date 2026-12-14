using System;
using System.Diagnostics;
using System.Threading;

namespace LuaActions
{
    internal sealed class HealingRecoveryPending : Exception { }
    public sealed class PositionStepper
    {
        readonly IClientData client;
        readonly IActionSink sink;
        readonly Func<long> now;
        readonly Action<int, CancellationToken> wait;
        internal Action<PlayerSnapshot, CancellationToken> HealthCheck;
        internal Func<PlayerSnapshot, bool> CanStep;
        internal Func<bool> RouteStillClear;
        string lastConfirmedDirection;
        internal Func<PlayerSnapshot, bool> RecoveryPending;
        internal Action<long,bool> ResponseObserved;
        internal Func<int> PollInterval;
        int PollMs {get{return PollInterval==null?5:Math.Max(2,Math.Min(10,PollInterval()));}}
        long? settlingSince;
        // Only populated after a key was sent and the client remained still
        // for the full acknowledgement window. Pre-input guards are not obstacles.
        internal PlayerSnapshot NoProgressFrom;
        // A movement animation that remains unresolved must not terminate the
        // complete hunt. The planner can keep healing/attacking and retry the
        // route after the next fresh world snapshot.
        internal bool MovementTimedOut;
        public PositionStepper(IClientData client, IActionSink sink) : this(client, sink, Clock(), Pause) { }
        internal PositionStepper(IClientData client, IActionSink sink, Func<long> now, Action<int, CancellationToken> wait)
        { this.client = client; this.sink = sink; this.now = now; this.wait = wait; }
        static Func<long> Clock() { var clock = Stopwatch.StartNew(); return delegate { return clock.ElapsedMilliseconds; }; }
        static void Pause(int ms, CancellationToken token) { ActionWaitScope.Wait(ms,token); }
        PlayerSnapshot Read(int minHealth, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); sink.Check(); var p = client.Player();
            if (HealthCheck != null) HealthCheck(p, token);
            if (p.MaxHealth <= 0 || p.Health * 100 / p.MaxHealth < minHealth) {
                if (RecoveryPending!=null && RecoveryPending(p)) throw new HealingRecoveryPending();
                throw new InvalidOperationException("HP below configured threshold; movement stopped. Healing did not recover HP in time or is disabled.");
            }
            return p;
        }
        public bool Step(string direction, int minHealth, CancellationToken token, bool planWhileWalking = false, int walkingBudgetMs = 0)
        {
            NoProgressFrom=null;
            MovementTimedOut=false;
            try { return StepCore(direction,minHealth,token,planWhileWalking,walkingBudgetMs); }
            catch (HealingRecoveryPending) { return false; }
        }
        bool StepCore(string direction, int minHealth, CancellationToken token, bool planWhileWalking, int walkingBudgetMs)
        {
            string movementKey;
            string horizontalKey=null,verticalKey=null;
            switch (direction)
            {
                case "UP": movementKey = "W"; break;
                case "LEFT": movementKey = "A"; break;
                case "DOWN": movementKey = "S"; break;
                case "RIGHT": movementKey = "D"; break;
                case "UP_LEFT": movementKey=null;horizontalKey="A";verticalKey="W";break;
                case "UP_RIGHT": movementKey=null;horizontalKey="D";verticalKey="W";break;
                case "DOWN_LEFT": movementKey=null;horizontalKey="A";verticalKey="S";break;
                case "DOWN_RIGHT": movementKey=null;horizontalKey="D";verticalKey="S";break;
                default: throw new ArgumentException("World.step needs a cardinal or diagonal direction.");
            }
            if (minHealth < 1 || minHealth > 100) throw new ArgumentException("Invalid HP threshold.");
            long started = now(); var before = Read(minHealth, token);
            var origin = before;
            bool continuing = RouteStillClear != null && movementKey != null && direction == lastConfirmedDirection;
            long nextCheck = started + walkingBudgetMs;
            if(before.Walking && !settlingSince.HasValue)settlingSince=started;
            while (before.Walking)
            {
                if (now() - settlingSince.Value >= 2000)
                {
                    // A stale walking flag is a recoverable client/input
                    // condition. Returning control to Lua lets combat,
                    // healing and target selection continue instead of
                    // ending the complete hunt.
                    MovementTimedOut=true;
                    settlingSince=now();
                    return false;
                }
                // Return to Lua during combat so due spells and new threats
                // are considered while this animation finishes. No extra key
                // or no-progress evidence is produced by this cooperative yield.
                if(walkingBudgetMs>0 && now()>=nextCheck) {
                    // A normal straight step can exceed 100 ms. Keep its
                    // direction ready while polling threats and vitals.
                    if(!continuing || now()-started>=250 || !RouteStillClear())return false;
                    nextCheck=now()+walkingBudgetMs;
                }
                else wait(PollMs, token);
                before = Read(minHealth, token);
                if (before.X != origin.X || before.Y != origin.Y || before.Z != origin.Z) {settlingSince=null;return false;}
            }
            settlingSince=null;
            if (CanStep != null && !CanStep(before)) return false;
            token.ThrowIfCancellationRequested(); sink.Check();
            lastConfirmedDirection=null;
            if (movementKey!=null) sink.Key(movementKey, 15, token);
            else {
                var diagonal=sink as IDiagonalActionSink;
                if(diagonal==null) throw new InvalidOperationException("Diagonale Bewegung wird von diesem Eingabepfad nicht unterstuetzt.");
                diagonal.Chord(horizontalKey,verticalKey,15,token);
            }
            started = now();
            while (true)
            {
                var p = Read(minHealth, token);
                bool moved = p.X != before.X || p.Y != before.Y || p.Z != before.Z;
                // Plan during the animation; the next call still waits for
                // settlement before sending its one movement key.
                if (moved && (planWhileWalking || !p.Walking)){
                    if(p.Z==before.Z && p.X-before.X==(direction=="RIGHT"?1:direction=="LEFT"?-1:0)
                        && p.Y-before.Y==(direction=="DOWN"?1:direction=="UP"?-1:0))lastConfirmedDirection=direction;
                    if(ResponseObserved!=null)ResponseObserved(now()-started,true);return true;
                }
                if (now() - started >= 2000)
                {
                    // The input was sent but the map did not acknowledge a
                    // tile change. Surface the origin to the route planner so
                    // it can quarantine that direction and choose another
                    // path, while keeping the hunt alive.
                    MovementTimedOut=true;
                    NoProgressFrom=before;
                    if(ResponseObserved!=null)ResponseObserved(now()-started,false);
                    settlingSince=null;
                    return false;
                }
                if (!moved && !p.Walking && now() - started >= 400) {NoProgressFrom=before;if(ResponseObserved!=null)ResponseObserved(now()-started,false);return false;}
                wait(PollMs, token);
            }
        }
    }
}
