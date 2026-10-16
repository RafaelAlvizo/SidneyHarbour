using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>Keeps the street around you lively: every few seconds it looks at the townsfolk near the
    /// player and, if there aren't enough little moments going on, sets some up — two neighbours walking
    /// over to chat, a few friends dancing together on an open patch, someone with an ice cream, someone
    /// taking a seat.  Quieter at night and in heavy rain.</summary>
    public class SidTownLife : MonoBehaviour
    {
        float next;
        readonly List<SidWalker> near = new List<SidWalker>();
        static readonly Vector3[] DanceSpots = { new Vector3(4, 0.3f, 31), new Vector3(-8, 0.15f, -3), new Vector3(-2, 0.3f, 50), new Vector3(-16, 0.15f, -60), new Vector3(-26, 0.15f, 14) };

        void Update()
        {
            if (Time.time < next) return;
            next = Time.time + 3f;
            var pl = SidPlayer.I; var g = SidGame.I;
            if (!pl || !g || g.Mode != SidGame.GameMode.Play || pl.InInterior) return;
            var p = pl.transform.position;
            near.Clear();
            foreach (var w in SidWalker.All) if (w && w.Visible && w.Booted && (w.transform.position - p).sqrMagnitude < 42 * 42) near.Add(w);
            if (near.Count < 2) return;
            float h = SidSave.State.Hours % 24f; bool night = h < 7.5f || h > 21.5f;
            float rain = SidWorld.I ? SidWorld.I.rain : 0;
            int chats = near.Count(w => w.Chatting) / 2, dancers = near.Count(w => w.DancingNow), snacks = near.Count(w => w.Snacking);
            int wantChats = night ? 2 : 3, wantDance = rain > 0.6f ? 1 : night ? 1 : 3, wantSnack = night ? 1 : rain > 0.6f ? 1 : 3;
            var idle = near.Where(w => w.Idle).OrderBy(_ => Random.value).ToList();
            // a chat: two neighbours meet halfway
            if (chats < wantChats && idle.Count >= 2)
            {
                var a = idle[0];
                // close enough to meet at their own unhurried pace (they walk at their stride now, ~0.6 m/s)
                var b = idle.Skip(1).OrderBy(w => (w.transform.position - a.transform.position).sqrMagnitude).FirstOrDefault(w => (w.transform.position - a.transform.position).sqrMagnitude < 18 * 18);
                if (b)
                {
                    var mid = (a.transform.position + b.transform.position) / 2;
                    if (NavMesh.SamplePosition(mid, out var hit, 4f, NavMesh.AllAreas))
                    {
                        var d = b.transform.position - a.transform.position; d.y = 0; d = d.sqrMagnitude > 0.01f ? d.normalized : Vector3.right;
                        a.Meet(b, hit.position - d * 0.6f); b.Meet(a, hit.position + d * 0.6f);
                        idle.Remove(a); idle.Remove(b);
                    }
                }
            }
            // a little dance party on an open patch (a known spot nearby, or just ahead of you)
            if (dancers < wantDance && idle.Count >= 2)
            {
                Vector3 spot = DanceSpots.OrderBy(s => (s - p).sqrMagnitude).First();
                if ((spot - p).sqrMagnitude > 45 * 45)
                {
                    var ahead = p + Vector3.ProjectOnPlane(pl.transform.forward, Vector3.up).normalized * 9f;
                    spot = ahead;
                }
                if (NavMesh.SamplePosition(spot, out var sh, 6f, NavMesh.AllAreas) && !Physics.CheckSphere(sh.position + Vector3.up * 1.2f, 1.2f, ~((1 << 2) | (1 << 4) | (1 << 8) | (1 << 9)), QueryTriggerInteraction.Ignore))
                {
                    int n = Mathf.Min(idle.Count, Random.Range(2, 4));
                    var group = idle.Where(w => (w.transform.position - sh.position).sqrMagnitude < 16 * 16).OrderBy(w => (w.transform.position - sh.position).sqrMagnitude).Take(n).ToList();
                    if (group.Count < 2) group.Clear();
                    float len = Random.Range(18f, 32f);
                    for (int i = 0; i < group.Count; i++)
                    {
                        var off = Quaternion.Euler(0, i * 360f / group.Count + Random.Range(-15f, 15f), 0) * Vector3.forward * 1.1f;
                        group[i].DanceAt(sh.position + off, len);
                        idle.Remove(group[i]);
                    }
                }
            }
            // snacks and sitting down
            if (snacks < wantSnack && idle.Count > 0) { idle[0].Snack(Random.Range(25f, 45f)); idle.RemoveAt(0); }
            if (!night && rain < 0.6f && idle.Count > 2 && Random.value < 0.35f) idle[idle.Count - 1].GoSit(30);
        }
    }
}
