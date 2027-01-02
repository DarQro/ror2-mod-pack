using System;
using System.Collections.Generic;

namespace HoldToRevive
{
    /// <summary>
    /// Server-side bookkeeping of who is holding Interact on whom, and for how long.
    /// Has no Unity dependency so it can be tested outside the game.
    /// </summary>
    public sealed class HoldTracker
    {
        /// <summary>Clients repeat their hold every 0.5s; a hold not repeated for this long is dropped.</summary>
        public const float HoldTimeout = 2f;

        private sealed class Hold
        {
            public uint Target;
            public float Elapsed;
            public float SinceHeard;
        }

        private readonly Dictionary<uint, Hold> holds = new Dictionary<uint, Hold>();
        private readonly List<uint> scratch = new List<uint>();

        /// <param name="target">The downed player being revived, or 0 when Interact was released.</param>
        public void SetHold(uint reviver, uint target)
        {
            if (target == 0)
            {
                holds.Remove(reviver);
                return;
            }
            if (holds.TryGetValue(reviver, out Hold hold) && hold.Target == target)
            {
                hold.SinceHeard = 0f;
                return;
            }
            holds[reviver] = new Hold { Target = target };
        }

        /// <summary>Advances every hold and appends each target whose hold completed.</summary>
        /// <param name="canRevive">(reviver, target) => still alive, in range, target still down.</param>
        /// <param name="expired">(target) => too late to start; only holds already under way carry on.</param>
        public void Tick(float deltaTime, float duration, Func<uint, uint, bool> canRevive, Func<uint, bool> expired,
            List<uint> completed)
        {
            scratch.Clear();
            scratch.AddRange(holds.Keys);
            foreach (uint reviver in scratch)
            {
                Hold hold = holds[reviver];
                hold.SinceHeard += deltaTime;
                if (hold.SinceHeard > HoldTimeout)
                {
                    holds.Remove(reviver);
                    continue;
                }
                if (!canRevive(reviver, hold.Target) || (hold.Elapsed <= 0f && expired(hold.Target)))
                {
                    hold.Elapsed = 0f;
                    continue;
                }
                hold.Elapsed += deltaTime;
                if (hold.Elapsed >= duration && !completed.Contains(hold.Target))
                {
                    completed.Add(hold.Target);
                }
            }
            foreach (uint target in completed)
            {
                RemoveTarget(target);
            }
        }

        /// <summary>Seconds held on this target by whoever has held longest; 0 if nobody is.</summary>
        public float GetElapsed(uint target)
        {
            float best = 0f;
            foreach (Hold hold in holds.Values)
            {
                if (hold.Target == target && hold.Elapsed > best)
                {
                    best = hold.Elapsed;
                }
            }
            return best;
        }

        public void RemoveTarget(uint target)
        {
            scratch.Clear();
            foreach (KeyValuePair<uint, Hold> pair in holds)
            {
                if (pair.Value.Target == target)
                {
                    scratch.Add(pair.Key);
                }
            }
            foreach (uint reviver in scratch)
            {
                holds.Remove(reviver);
            }
        }

        public void Clear()
        {
            holds.Clear();
        }
    }
}
