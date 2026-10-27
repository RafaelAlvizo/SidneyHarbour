using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Independent transform interpolation can cut across another avatar even when
    /// every accepted pose is clear. Constrain only the displayed bodies after interpolation;
    /// the host's accepted positions and the local controller remain untouched.</summary>
    [DefaultExecutionOrder(40)]
    public sealed class SidPlayerContactPresentation : MonoBehaviour
    {
        sealed class Entry
        {
            public SidPlayerIdentity.Player player;
            public SidCharacter body;
            public Vector3 previous;
            public ulong id;
            public bool ready, fixedBody, seen;
        }
        readonly Dictionary<SidPlayerIdentity.Player, Entry> cache = new Dictionary<SidPlayerIdentity.Player, Entry>();
        readonly List<Entry> entries = new List<Entry>(4), stale = new List<Entry>(4);
        readonly List<SidPlayerContacts.Body> placed = new List<SidPlayerContacts.Body>(4);
        ulong nextId = 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() => new GameObject("Player contact presentation").AddComponent<SidPlayerContactPresentation>();

        void LateUpdate()
        {
            entries.Clear(); placed.Clear(); stale.Clear();
            foreach (var entry in cache.Values) entry.seen = false;
            foreach (var p in SidPlayerIdentity.Players)
            {
                if (!p.Active || p.Hidden || !p.HasPosition || !p.Target || !p.Body) continue;
                if (p.Local) { if (!SidPlayerContacts.LocalSolid) continue; }
                else
                {
                    var proxy = p.Target.Find("Player contact capsule");
                    if (!proxy || !proxy.GetComponent<CapsuleCollider>().enabled) continue;
                }
                if (!cache.TryGetValue(p, out var e))
                { e = new Entry { player = p, id = nextId++ }; cache.Add(p, e); }
                if (e.body != p.Body) { e.body = p.Body; e.ready = false; }
                e.seen = true; e.fixedBody = p.Local || p.Body.Sitting; entries.Add(e);
            }
            foreach (var e in cache.Values) if (!e.seen) stale.Add(e);
            foreach (var e in stale) cache.Remove(e.player);
            // Local and seated bodies keep their real position. Moving visitors yield
            // in stable join order rather than alternately pushing each other's displays.
            entries.Sort((a, b) => a.fixedBody != b.fixedBody ? (a.fixedBody ? -1 : 1) : a.id.CompareTo(b.id));
            foreach (var e in entries)
            {
                var p = e.player;
                var target = p.Local ? SidPlayer.I.transform.position : p.Target.position;
                var shape = SidPlayerContacts.Shape(e.id, target, true, e.body.Sitting);
                if (!e.fixedBody)
                {
                    shape.feet = e.ready && (e.previous - target).sqrMagnitude < 9 ? e.previous : target;
                    var original = shape.feet; bool separated = false;
                    // A lower-priority display may already cover the last displayed point.
                    // Separate horizontally, without forces, before sweeping the next frame.
                    for (int pass = 0; pass < 6; pass++) foreach (var other in placed)
                    {
                        float gap = SidPlayerContacts.Separation(shape, other, out var n);
                        if (gap >= SidPlayerContacts.Gap) continue;
                        var flat = new Vector3(n.x, 0, n.z);
                        if (flat.sqrMagnitude < .00001f) flat = e.id < other.id ? Vector3.left : Vector3.right;
                        flat.Normalize();
                        float distance = gap + shape.radius + other.radius;
                        float vertical = Mathf.Abs(n.y * distance), sum = shape.radius + other.radius + SidPlayerContacts.Gap;
                        float needed = Mathf.Sqrt(Mathf.Max(0, sum * sum - vertical * vertical));
                        var offset = shape.feet - other.feet; offset.y = 0;
                        shape.feet += flat * Mathf.Max(0, needed - offset.magnitude + .0001f); separated = true;
                    }
                    if (separated && !SidPlayerContacts.WorldClear(shape))
                    { shape.feet = original; shape.feet = SidPlayerContacts.Free(shape, placed); }
                    shape.feet = SidPlayerContacts.Resolve(shape, target - shape.feet, placed, true, out _);
                    e.body.transform.position = shape.feet;
                    p.Position = shape.feet; // nameplates follow the displayed body; atlas keeps the network position
                }
                else if (!p.Local) e.body.transform.position = target;
                e.previous = shape.feet; e.ready = true; placed.Add(shape);
            }
        }
    }
}
