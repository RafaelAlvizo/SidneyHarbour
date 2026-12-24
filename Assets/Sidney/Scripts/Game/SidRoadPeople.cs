using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>How townsfolk on foot react to cars (Dec 2026 traffic pass, after GTA's street life):
    /// · <see cref="MakeWay"/>: someone standing in a car's way steps aside to the nearer side of it, about a metre clear
    ///   (a driver who has waited a moment, or a horn);
    /// · <see cref="Startle"/>: someone who steps out in front of a moving car hops back out of its path with a yelp.
    /// Players (local or online) are never moved: cars wait for them, honk, or drive round them.
    /// Nobody on a zebra crossing is pushed off it: they are crossing, and the car waits.</summary>
    internal sealed class SidRoadPeople : MonoBehaviour
    {
        static SidRoadPeople I;
        sealed class Step { public Transform who; public NavMeshAgent agent; public Vector3 dir; public float left, speed; }
        readonly List<Step> steps = new List<Step>();
        static readonly Dictionary<Transform, float> recent = new Dictionary<Transform, float>();
        static readonly string[] Yelps = { "Whoa!", "Eek!", "Oops, sorry!", "Yikes!", "Watch it!", "My goodness!" };
        static readonly string[] Shuffles = { "Oh! Sorry.", "Excuse me!", "Right, right…", "Coming through?" };

        /// <summary>Checks and audits: how many people have hopped out of a car's way.</summary>
        internal static int Startled { get; private set; }
        internal static int MadeWay { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; recent.Clear(); Startled = MadeWay = 0; }

        /// <summary>A townsperson (not a player) who can be asked to move.</summary>
        internal static bool Movable(Transform who)
        {
            if (!who || (SidPlayer.I && who == SidPlayer.I.transform) || who.GetComponent<SidNetPlayer>()) return false;
            if (who.TryGetComponent<SidNPC>(out var npc)) return npc.isActiveAndEnabled && !npc.atHome && !npc.Knocked;
            if (who.TryGetComponent<SidWalker>(out var walker)) return walker.isActiveAndEnabled && walker.Visible && !walker.Knocked;
            if (who.TryGetComponent<SidJobActor>(out var actor)) return actor.OnFoot;
            return false;
        }

        static bool Busy(Transform who, float cooldown)
        {
            if (recent.TryGetValue(who, out var at) && Time.time - at < cooldown) return true;
            if (I) foreach (var s in I.steps) if (s.who == who) return true;
            return false;
        }

        /// <summary>Someone standing in front of the car steps back beside it, about a metre clear (never off a crossing
        /// they are using).</summary>
        internal static void MakeWay(Transform who, Transform car, bool force = false)
        {
            if (!car || !Movable(who) || Busy(who, 2.5f)) return;
            if (!force && SidSignal.OnCrosswalk(who.position)) return;
            var side = car.right; side.y = 0;
            float across = Vector3.Dot(who.position - car.position, side);
            Add(who, side.normalized * (across < 0 ? -1 : 1), Mathf.Max(.6f, 2.3f - Mathf.Abs(across)), 3.2f);
            MadeWay++;
            if (Random.value < .35f) Say(who, Shuffles);
        }

        /// <summary>Someone stepped out in front of a moving car: a quick hop back out of its path, and a yelp.</summary>
        internal static void Startle(Transform who, Transform car)
        {
            if (!car || !Movable(who) || Busy(who, 3f)) return;
            var side = car.right; side.y = 0; side.Normalize();
            float across = Vector3.Dot(who.position - car.position, side);
            // back the way they came where we can tell, otherwise to the nearer side of the car's path
            var dir = side * (across < 0 ? -1 : 1);
            if (who.TryGetComponent<NavMeshAgent>(out var agent) && agent.enabled && agent.velocity.sqrMagnitude > .04f)
            {
                var back = -agent.velocity; back.y = 0;
                if (Mathf.Abs(Vector3.Dot(back.normalized, side)) > .5f) dir = side * Mathf.Sign(Vector3.Dot(back, side));
            }
            Add(who, dir, Mathf.Max(.9f, 2.4f - Mathf.Abs(across)), 4.6f);
            Startled++;
            Say(who, Yelps);
            if (who.TryGetComponent<SidWalker>(out var w) && w.motor) w.motor.Face(car.position);
        }

        static void Add(Transform who, Vector3 dir, float distance, float speed)
        {
            if (!I) I = new GameObject("Road people").AddComponent<SidRoadPeople>();
            recent[who] = Time.time;
            I.steps.Add(new Step { who = who, agent = who.GetComponent<NavMeshAgent>(), dir = dir, left = distance, speed = speed });
        }

        static void Say(Transform who, string[] lines)
        {
            var p = SidPlayer.I;
            if (!SidHUD.I || !p || SidGame.I == null || SidGame.I.Mode != SidGame.GameMode.Play) return;
            if ((p.transform.position - who.position).sqrMagnitude > 22 * 22) return;
            SidHUD.I.Bark(who, lines[Random.Range(0, lines.Length)], 2.2f);
        }

        void Update()
        {
            for (int i = steps.Count - 1; i >= 0; i--)
            {
                var st = steps[i];
                if (!st.who || st.left <= 0) { steps.RemoveAt(i); continue; }
                float d = Mathf.Min(st.left, st.speed * Time.deltaTime); st.left -= d;
                if (st.agent && st.agent.enabled && st.agent.isOnNavMesh) st.agent.Move(st.dir * d);
                else st.who.position += st.dir * d;
            }
            if (recent.Count > 64)
            {
                var old = new List<Transform>();
                foreach (var pair in recent) if (!pair.Key || Time.time - pair.Value > 10) old.Add(pair.Key);
                foreach (var k in old) recent.Remove(k);
            }
        }
    }
}
