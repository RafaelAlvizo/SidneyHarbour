using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Mystery Club in the town (built at runtime, so a town rebuild never loses it, and placed only relative
    /// to existing places, never by world coordinates; TOWN_RULES §0):
    /// <list type="bullet">
    /// <item>Sidney Library: Maria and the club's corner by the community board (the club board), the empty display case;
    /// the packing table and the recycling basket by the west wall; a chalkboard sign outside the door;</item>
    /// <item>during a case, for its players only: the delivery worker with a hand truck at Fresh Market's door, the
    /// dispatch clerk and desk at the noticeboard in Beacon Plaza, the harbour attendant and the crates at the Fish Market
    /// on Beacon Wharf.</item>
    /// </list>
    /// Outdoor spots are searched around the place for clear, level ground (no walls, benches or lamps in the way).
    /// The props are low-poly, vertex-coloured shapes in the town's toy look (SidGardenMesh), placeholders that a modelled
    /// set can replace (Docs/MYSTERY_CLUB.md).</summary>
    public class SidMysteryWorld : MonoBehaviour
    {
        public static SidStore Library => SidStore.Get(SidLibrary.StoreId);
        public static SidStore Market => SidStore.Get("market");
        public static SidStore Wharf => SidStore.Get("fishmarket");
        /// <summary>The old Harbour Noticeboard in Beacon Plaza (now the town's dispatch board).</summary>
        public static Transform Noticeboard => SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Board)?.transform;

        static readonly Color WoodDark = SidUI.Hex("#6B4630"), Wood = SidUI.Hex("#9C6B44"), WoodLight = SidUI.Hex("#C08F5E"), Velvet = SidUI.Hex("#8E2F3A"),
            Brass = SidUI.Hex("#C9973A"), Card = SidUI.Hex("#C99D68"), CardDark = SidUI.Hex("#A87D4C"), Paper = SidUI.Hex("#FBF3E2"), Navy = SidUI.Hex("#2F4A6B"),
            Stamp = SidUI.Hex("#3E6FA8"), Chalk = SidUI.Hex("#2F4A3E"), Straw = SidUI.Hex("#E8C66A"), Truck = SidUI.Hex("#C8544B");

        readonly Dictionary<string, SidInteractable> points = new Dictionary<string, SidInteractable>();
        readonly Dictionary<string, SidJobActor> actors = new Dictionary<string, SidJobActor>();
        readonly List<MysMarker> markers = new List<MysMarker>();
        GameObject libraryRoot, signRoot, investigateRoot, recoverRoot, compassInCase, compassInCrate, crateLid, strawRoot;
        bool libraryBuilt, signBuilt; float retry;
        Vector3 crateLidHome;

        void Update()
        {
            if (!SidGame.I || !SidGame.I.Started) return;
            if ((!libraryBuilt || !signBuilt) && Time.unscaledTime > retry)
            {
                retry = Time.unscaledTime + 2f;
                try { if (!libraryBuilt) BuildLibrary(); if (!signBuilt) BuildSign(); }
                catch (System.Exception e) { Debug.LogException(e); libraryBuilt = signBuilt = true; }
                if (libraryBuilt) Refresh();
            }
            TickActors();
        }

        // ------------------------------------------------------------------------------------------------ queries
        /// <summary>Where a club point is (for the goal card and the route).</summary>
        public Vector3? PointAt(string id)
        {
            if (points.TryGetValue(id, out var it) && it) return it.transform.position;
            switch (id)
            {
                case "worker": return Market ? Market.DoorPosition : (Vector3?)null;
                case "clerk": return Noticeboard ? Noticeboard.position : (Vector3?)null;
                case "crates": case "attendant": return Wharf ? Wharf.DoorPosition : (Vector3?)null;
                case "maria": case "display": case "table": case "basket": return Library ? Library.DoorPosition : (Vector3?)null;
            }
            return null;
        }

        public void Bark(string actor, string text) { if (actors.TryGetValue(actor, out var a) && a) a.Say(text, 4f); }
        /// <summary>The club point is set up in this town (tests and audits).</summary>
        public bool Has(string id) => points.TryGetValue(id, out var it) && it;
        public bool HasActor(string id) => actors.TryGetValue(id, out var a) && a;

        // ------------------------------------------------------------------------------------------------ the library
        void BuildLibrary()
        {
            var lib = Library;
            if (!lib || !lib.room) return;
            var room = lib.room.transform;
            libraryRoot = new GameObject("Mystery Club (library)");
            libraryRoot.transform.SetParent(room, false);
            // room space: x across (the desk is west), z towards the street door (z = +5), floor at y = 0
            var display = Prop("Display case", room, new Vector3(6.85f, 0, 3.0f), 255f, DisplayCase);
            compassInCase = Prop("Compass on show", display.transform, new Vector3(0, 0.99f, 0), 0, m => Compass(m, 1f));
            compassInCase.SetActive(false);
            Point("display", "Look", "Empty display case", display.transform, display.transform.position + Vector3.up * 0.9f, 1.3f);
            var table = Prop("Packing table", room, new Vector3(-6.75f, 0, 0.45f), 90f, PackingTable);
            Point("table", "Inspect", "Packing table", table.transform, table.transform.position + Vector3.up * 0.9f, 1.4f);
            var basket = Prop("Recycling basket", room, new Vector3(-5.35f, 0, 1.25f), 0, Basket);
            Point("basket", "Search", "Recycling basket", basket.transform, basket.transform.position + Vector3.up * 0.5f, 1.2f);
            // Maria beside the club board, looking out over the room
            var mariaAt = room.TransformPoint(new Vector3(4.85f, 0.02f, 3.65f));
            var maria = SidJobActor.SpawnAs(SidMysteryArt.MariaModel, "Maria", mariaAt, room.eulerAngles.y - 115f, libraryRoot.transform);
            if (maria)
            {
                SidMysteryArt.DressMaria(maria.body.gameObject);
                actors["maria"] = maria;
                var it = Point("maria", "Talk", "Maria · Mystery Club", maria.transform, mariaAt + Vector3.up * 1.0f, 1.6f);
            }
            // the community board is the club's board now
            foreach (var b in lib.room.GetComponentsInChildren<SidInteractable>(true))
                if (b && b.kind == SidKind.Library && b.id == "board") { b.label = "Mystery Club board"; b.verb = "Open"; }
            // a little club pennant on the board's wall
            // (a TextMesh reads from behind its forward: forward points from the reader to the words)
            Text3D(libraryRoot.transform, "MYSTERY CLUB", room.TransformPoint(new Vector3(6.0f, 2.32f, 4.93f)), Quaternion.Euler(0, room.eulerAngles.y, 0), 0.09f, SidUI.Hex("#2E6F7E"));
            libraryBuilt = true;
            Debug.Log("mystery: the club's corner is set up in the library");
        }

        void BuildSign()
        {
            var lib = Library;
            if (!lib || !lib.outside) return;
            var o = lib.outside;
            var spot = FindSpot(o.position, new[] { o.right * 1.9f, -o.right * 1.9f, o.right * 2.6f + o.forward * 0.4f, -o.right * 2.6f + o.forward * 0.4f, o.forward * 1.2f + o.right * 1.2f }, new Vector3(0.8f, 1.2f, 0.7f), o.rotation);
            if (!spot.HasValue) { signBuilt = true; Debug.LogWarning("mystery: no clear spot for the club sign outside the library"); return; }
            signRoot = Prop("Mystery Club sign", null, spot.Value, o.eulerAngles.y, ASign, true);
            var f = signRoot.transform;
            Text3D(f, "MYSTERY\nCLUB", f.TransformPoint(new Vector3(0, 0.78f, 0.14f)), Quaternion.Euler(12, f.eulerAngles.y + 180, 0), 0.055f, Color.white);
            Text3D(f, "New case open!\nAsk Maria inside", f.TransformPoint(new Vector3(0, 0.42f, 0.215f)), Quaternion.Euler(12, f.eulerAngles.y + 180, 0), 0.03f, SidUI.Hex("#FFE7A6"));
            Point("sign", "Read", "Mystery Club sign", f, spot.Value + Vector3.up * 0.8f, 1.5f);
            signBuilt = true;
        }

        // ------------------------------------------------------------------------------------------------ during a case
        /// <summary>Our team's phase changed: put out (or take away) the people and props of its leads, the markers and
        /// the compass in the display case.</summary>
        public void Refresh()
        {
            var t = SidMystery.Team; var p = SidMystery.Phase; var cs = SidMystery.Case;
            bool onCase = SidMystery.OnCase;
            bool investigating = onCase && (p == MysPhase.Investigate || p == MysPhase.Board);
            bool recovering = onCase && (p == MysPhase.Recover || p == MysPhase.Return);
            if (investigating && !investigateRoot) BuildInvestigation(cs);
            if (!investigating && investigateRoot) { Drop("worker"); Drop("clerk"); Destroy(investigateRoot); investigateRoot = null; points.Remove("worker"); points.Remove("clerk"); points.Remove("dispatch"); }
            bool fresh = false;
            if (recovering && !recoverRoot) { BuildRecovery(cs); fresh = true; }
            if (!recovering && recoverRoot) { Drop("attendant"); Destroy(recoverRoot); recoverRoot = null; points.Remove("attendant"); points.Remove("crates"); crateLid = null; compassInCrate = null; strawRoot = null; }
            if (recoverRoot && t != null)
            {
                // opened while we watch: the lid lifts off with a puff of straw; a crate set out already open just shows it open
                if (t.opened && crateLid && crateLid.transform.localPosition == crateLidHome) LidOff(!fresh);
                if (compassInCrate) compassInCrate.SetActive(t.opened && !t.wave);
            }
            var current = SidMysteryCases.Current;
            bool solved = (t != null && t.Phase == MysPhase.Complete) || (!onCase && SidSave.State != null && current != null && SidSave.State.Flag("mystery:" + current.id));
            if (compassInCase) compassInCase.SetActive(solved);
            Markers();
        }

        void Drop(string id) { if (actors.TryGetValue(id, out var a) && a) Destroy(a.gameObject); actors.Remove(id); }

        void BuildInvestigation(MysCase cs)
        {
            investigateRoot = new GameObject("Mystery Club leads");
            // the delivery worker and their hand truck at Fresh Market's door
            var market = Market;
            if (market && market.outside)
            {
                var o = market.outside;
                var spot = FindSpot(o.position, new[] { o.right * 2.6f, -o.right * 2.6f, o.right * 3.6f, -o.right * 3.6f, o.right * 2.4f + o.forward * 1.2f, -o.right * 2.4f + o.forward * 1.2f }, new Vector3(1.6f, 1.6f, 1.1f), o.rotation);
                if (spot.HasValue)
                {
                    var truck = Prop("Hand truck", investigateRoot.transform, spot.Value + o.right * 0.7f, o.eulerAngles.y + 20, HandTruck, true);
                    var a = SidJobActor.SpawnAs(cs?.interviewer?.npcModel ?? "folk_12", cs?.interviewer?.npc ?? "Delivery worker", spot.Value - o.right * 0.15f, o.eulerAngles.y - 20, investigateRoot.transform);
                    if (a) { actors["worker"] = a; Point("worker", "Talk", (cs?.interviewer?.npc ?? "Worker") + " · " + (cs?.interviewer?.npcRole ?? "delivery worker"), a.transform, spot.Value + Vector3.up, 1.8f); }
                }
                else Debug.LogWarning("mystery: no clear spot for the delivery worker at Fresh Market");
            }
            // the dispatch clerk and desk at the noticeboard
            var nb = Noticeboard;
            if (nb)
            {
                var f = Flat(nb.forward).sqrMagnitude > 0.01f ? Flat(nb.forward).normalized : Vector3.forward;
                var r = Vector3.Cross(Vector3.up, f);
                var spot = FindSpot(nb.position, new[] { r * 2.0f + f * 0.6f, -r * 2.0f + f * 0.6f, f * 2.0f, -f * 2.0f, r * 2.8f, -r * 2.8f, f * 2.2f + r * 1.6f, -f * 2.2f - r * 1.6f }, new Vector3(1.8f, 1.6f, 1.2f), Quaternion.LookRotation(f));
                if (spot.HasValue)
                {
                    var toBoard = Flat(nb.position - spot.Value); float yaw = toBoard.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toBoard).eulerAngles.y : 0;
                    // the desk's front (+z) faces away from the board: the clerk stands between them, players come to the front
                    var desk = Prop("Dispatch desk", investigateRoot.transform, spot.Value, yaw + 180, DispatchDesk, true);
                    Text3D(desk.transform, "DISPATCH", desk.transform.TransformPoint(new Vector3(0, 1.62f, -0.17f)), Quaternion.Euler(0, desk.transform.eulerAngles.y + 180, 0), 0.04f, Color.white);
                    var clerkAt = desk.transform.TransformPoint(new Vector3(0, 0, -0.75f));
                    var a = SidJobActor.SpawnAs(cs?.analyst?.npcModel ?? "folk_6", cs?.analyst?.npc ?? "Dispatch clerk", clerkAt, desk.transform.eulerAngles.y, investigateRoot.transform);
                    if (a) actors["clerk"] = a;
                    Point("clerk", "Sort slips", (cs?.analyst?.npc ?? "Clerk") + " · " + (cs?.analyst?.npcRole ?? "dispatch clerk"), desk.transform, spot.Value + Vector3.up, 2.0f);
                }
                else Debug.LogWarning("mystery: no clear spot for the dispatch desk in Beacon Plaza");
            }
        }

        void BuildRecovery(MysCase cs)
        {
            recoverRoot = new GameObject("Mystery Club recovery");
            var w = Wharf;
            if (!w || cs == null) return;
            var o = w.outside ? w.outside : w.transform;
            var f = Flat(o.forward).sqrMagnitude > 0.01f ? Flat(o.forward).normalized : Vector3.forward; var r = Vector3.Cross(Vector3.up, f);
            int n = Mathf.Min(cs.crates.Length, 5);
            float width = n * 1.05f + 1.6f;
            var spot = FindSpot(o.position, new[] { r * 4f, -r * 4f, f * 3f, r * 5.5f + f * 1.5f, -r * 5.5f + f * 1.5f, r * 7f, -r * 7f, f * 4.5f }, new Vector3(width, 1.4f, 1.6f), Quaternion.LookRotation(f));
            if (!spot.HasValue) { Debug.LogWarning("mystery: no clear spot for the crates on the wharf"); spot = o.position + f * 2f; }
            var row = new GameObject("Crates"); row.transform.SetParent(recoverRoot.transform, false);
            var face = Flat(o.position - spot.Value);         // the labelled fronts face the way players come from
            row.transform.SetPositionAndRotation(spot.Value, Quaternion.LookRotation(face.sqrMagnitude > 0.25f ? face.normalized : -f));
            int right = cs.RightCrate;
            for (int i = 0; i < n; i++)
            {
                var c = cs.crates[i];
                var local = new Vector3((i - (n - 1) / 2f) * 1.05f, 0, 0);
                var crate = Prop("Crate " + c.number, row.transform, Vector3.zero, 0, m => CrateBody(m), true);
                crate.transform.localPosition = local; crate.transform.localRotation = Quaternion.Euler(0, (i % 2 == 0 ? 3 : -4), 0);
                var ct = crate.transform;
                Text3D(ct, c.bird.ToUpperInvariant(), ct.TransformPoint(new Vector3(0, 0.42f, 0.31f)), Quaternion.Euler(0, ct.eulerAngles.y + 180, 0), 0.032f, Navy);
                Text3D(ct, c.time, ct.TransformPoint(new Vector3(-0.22f, 0.18f, 0.31f)), Quaternion.Euler(0, ct.eulerAngles.y + 180, 0), 0.026f, Truck);
                Text3D(ct, "No. " + c.number, ct.TransformPoint(new Vector3(0.22f, 0.18f, 0.31f)), Quaternion.Euler(0, ct.eulerAngles.y + 180, 0), 0.026f, WoodDark);
                var lid = Prop("Lid", ct, new Vector3(0, 0.63f, 0), 0, m => m.Box(Vector3.zero, new Vector3(0.84f, 0.06f, 0.64f), WoodLight), false);
                lid.transform.localPosition = new Vector3(0, 0.63f, 0);
                if (i == right)
                {
                    crateLid = lid; crateLidHome = lid.transform.localPosition;
                    strawRoot = Prop("Straw", ct, new Vector3(0, 0.55f, 0), 0, m => { for (int k = 0; k < 9; k++) m.Blob(new Vector3((k % 3 - 1) * 0.22f, 0.02f, (k / 3 - 1) * 0.16f), new Vector3(0.14f, 0.05f, 0.1f), Straw); });
                    compassInCrate = Prop("Compass in straw", ct, new Vector3(0, 0.61f, 0), 0, m => Compass(m, 1.2f));
                    compassInCrate.SetActive(false);
                }
            }
            var attendantAt = row.transform.TransformPoint(new Vector3(width / 2f + 0.2f, 0, 0.4f));
            var a = SidJobActor.SpawnAs(cs.attendantModel ?? "folk_10", cs.attendant ?? "Harbour attendant", attendantAt, row.transform.eulerAngles.y + 180 - 30, recoverRoot.transform);
            if (a) { actors["attendant"] = a; Point("attendant", "Talk", (cs.attendant ?? "Attendant") + " · harbour attendant", a.transform, attendantAt + Vector3.up, 1.6f); }
            Point("crates", "Check", "The crates", row.transform, spot.Value + Vector3.up * 0.6f, Mathf.Max(2.2f, width / 2f));
        }

        /// <summary>The right crate's lid comes off (everyone on the team sees it), with a puff of straw.</summary>
        public void OpenCrate() { if (crateLid && crateLid.transform.localPosition == crateLidHome) LidOff(true); }

        void LidOff(bool animate)
        {
            if (!crateLid) return;
            if (animate && isActiveAndEnabled) StartCoroutine(Lift(crateLid.transform));
            else { crateLid.transform.localPosition = crateLidHome + new Vector3(0.55f, -0.35f, 0.35f); crateLid.transform.localRotation = Quaternion.Euler(0, 25, 70); }
        }

        IEnumerator Lift(Transform lid)
        {
            var from = lid.localPosition; var to = crateLidHome + new Vector3(0.55f, -0.35f, 0.35f);
            var q0 = lid.localRotation; var q1 = Quaternion.Euler(0, 25, 70);
            for (float t = 0; t < 1 && lid; t += Time.deltaTime / 0.8f)
            {
                float e = 1 - (1 - t) * (1 - t);
                lid.localPosition = Vector3.Lerp(from, to, e) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.4f;
                lid.localRotation = Quaternion.Slerp(q0, q1, e);
                yield return null;
            }
            if (lid) { lid.localPosition = to; lid.localRotation = q1; }
            if (strawRoot) StartCoroutine(StrawPuff(strawRoot.transform.position));
        }

        IEnumerator StrawPuff(Vector3 at)
        {
            var bits = new List<(Transform t, Vector3 v)>();
            var rnd = new System.Random();
            for (int i = 0; i < 18; i++)
            {
                var b = Prop("Straw bit", recoverRoot ? recoverRoot.transform : null, at, 0, m => m.Box(Vector3.zero, new Vector3(0.12f, 0.012f, 0.02f), Straw), true);
                b.transform.rotation = Random.rotation;
                bits.Add((b.transform, new Vector3((float)rnd.NextDouble() - 0.5f, 1.4f + (float)rnd.NextDouble(), (float)rnd.NextDouble() - 0.5f) * 1.6f));
            }
            for (float t = 0; t < 1.4f; t += Time.deltaTime)
            {
                for (int i = 0; i < bits.Count; i++)
                {
                    var (tr, v) = bits[i]; if (!tr) continue;
                    v += Vector3.down * 4.5f * Time.deltaTime; tr.position += v * Time.deltaTime; tr.Rotate(200 * Time.deltaTime, 90 * Time.deltaTime, 0);
                    bits[i] = (tr, v);
                }
                yield return null;
            }
            foreach (var (tr, _) in bits) if (tr) Destroy(tr.gameObject);
        }

        // ------------------------------------------------------------------------------------------------ people
        void TickActors()
        {
            var pl = SidPlayer.I; if (!pl) return;
            foreach (var pair in actors)
            {
                var a = pair.Value; if (!a || !a.isActiveAndEnabled) continue;
                var d = Flat(pl.transform.position - a.transform.position);
                if (d.sqrMagnitude < 16f) a.Face(pl.transform.position);
                bool near = d.sqrMagnitude < 12f;
                bool was = waved.Contains(pair.Key);
                if (near && !was) { waved.Add(pair.Key); a.Wave(); if (pair.Key == "maria") a.Say(MariaGreeting(), 4f); }
                else if (!near && d.sqrMagnitude > 40f && was) waved.Remove(pair.Key);
            }
            foreach (var m in markers) if (m) m.Tick();
        }
        readonly HashSet<string> waved = new HashSet<string>();

        static string MariaGreeting()
        {
            var t = SidMystery.Team;
            if (t == null) return "Hello! Fancy a mystery? The club board is right here.";
            switch (t.Phase)
            {
                case MysPhase.Lobby: return "Gather your team, and we'll begin!";
                case MysPhase.Investigate: return "Any luck with your lead?";
                case MysPhase.Board: return "The case board is ready for your evidence!";
                case MysPhase.Recover: return "Off to the wharf with you!";
                case MysPhase.Return: return "Is that... the compass? Bring it here!";
                default: return "Our Harbour Helpers! Welcome back.";
            }
        }

        // ------------------------------------------------------------------------------------------------ markers
        /// <summary>Floating magnifiers over the points that are this player's next step.</summary>
        void Markers()
        {
            foreach (var m in markers) if (m) Destroy(m.gameObject);
            markers.Clear();
            var t = SidMystery.Team;
            if (t == null) { Mark("maria", 2.25f); return; }
            if (!SidMystery.OnCase) { if (t.Phase == MysPhase.Lobby) Mark("maria", 2.25f); return; }
            switch (t.Phase)
            {
                case MysPhase.Investigate:
                    if (SidMystery.Has(MysRole.Observer) && !MysRoles.Has(t.clues, MysRole.Observer)) { Mark("display", 1.9f); Mark("table", 1.6f); Mark("basket", 1.3f); }
                    if (SidMystery.Has(MysRole.Interviewer) && !MysRoles.Has(t.clues, MysRole.Interviewer)) Mark("worker", 2.3f);
                    if (SidMystery.Has(MysRole.Analyst) && !MysRoles.Has(t.clues, MysRole.Analyst)) Mark("clerk", 2.3f);
                    break;
                case MysPhase.Board: case MysPhase.Return: Mark("maria", 2.25f); break;
                case MysPhase.Recover: Mark("crates", 1.6f); Mark("attendant", 2.3f); break;
            }
        }

        void Mark(string id, float height)
        {
            if (!points.TryGetValue(id, out var it) || !it) return;
            var m = MysMarker.Make(it.transform, it.transform.position + Vector3.up * (height - (it.transform.position.y - Ground(it.transform.position))));
            if (m) markers.Add(m);
        }

        static float Ground(Vector3 p)
        {
            return Physics.Raycast(p + Vector3.up * 0.2f, Vector3.down, out var hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.point.y : p.y - 1f;
        }

        // ------------------------------------------------------------------------------------------------ helpers
        SidInteractable Point(string id, string verb, string label, Transform parent, Vector3 world, float radius)
        {
            var go = new GameObject("Mystery point " + id);
            go.transform.SetParent(parent, true);
            go.transform.position = world;
            var it = go.AddComponent<SidInteractable>();
            it.kind = SidKind.Mystery; it.id = id; it.verb = verb; it.label = label; it.radius = radius;
            points[id] = it;
            return it;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        /// <summary>The first of the offsets around <paramref name="origin"/> with level, open ground for a footprint of
        /// <paramref name="size"/> (no colliders in the way, not water, about the same height as the origin).</summary>
        static Vector3? FindSpot(Vector3 origin, Vector3[] offsets, Vector3 size, Quaternion rot)
        {
            foreach (var off in offsets)
            {
                var p = origin + Flat(off);
                if (!Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var hit, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (hit.point.y < -1.2f || Mathf.Abs(hit.point.y - origin.y) > 0.6f || hit.normal.y < 0.92f) continue;
                var c = hit.point + Vector3.up * (0.15f + size.y / 2f);
                if (Physics.CheckBox(c, new Vector3(size.x / 2f, size.y / 2f, size.z / 2f), rot, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    // the only thing there may be the local player
                    var hits = Physics.OverlapBox(c, new Vector3(size.x / 2f, size.y / 2f, size.z / 2f), rot, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    if (hits.Any(h => !SidPlayer.I || !h.transform.IsChildOf(SidPlayer.I.transform))) continue;
                }
                return hit.point;
            }
            return null;
        }

        /// <summary>A toy-look prop built by <paramref name="build"/>, at a room-space point (parent = a room) or a world point.</summary>
        static GameObject Prop(string name, Transform parent, Vector3 at, float yaw, System.Action<SidGardenMesh> build, bool world = false)
        {
            var m = new SidGardenMesh(); build(m);
            var go = new GameObject("Mystery " + name);
            if (parent && !world)
            {
                go.transform.SetParent(parent, false);
                go.transform.localPosition = at; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            }
            else
            {
                if (parent) go.transform.SetParent(parent, true);
                go.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            }
            var mesh = m.Build(name);
            SidGardenMesh.Show(go.transform, "Mesh", mesh, SidGardenMesh.Toy);
            // the furniture-sized props are solid (players walk round them; later spot searches avoid them)
            if (Solid.Contains(name) || name.StartsWith("Crate ", System.StringComparison.Ordinal))
            {
                var bc = go.AddComponent<BoxCollider>();
                var b = mesh.bounds; bc.center = b.center; bc.size = Vector3.Max(b.size, new Vector3(0.1f, 0.1f, 0.1f));
            }
            return go;
        }
        static readonly HashSet<string> Solid = new HashSet<string> { "Display case", "Packing table", "Recycling basket", "Mystery Club sign", "Hand truck", "Dispatch desk" };

        static void Text3D(Transform parent, string text, Vector3 at, Quaternion rot, float size, Color color)
        {
            var go = new GameObject("Text " + text.Replace('\n', ' '));
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(at, rot);
            var tm = go.AddComponent<TextMesh>();
            tm.font = SidUI.Heavy; tm.text = text; tm.fontSize = 64; tm.characterSize = size; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = color;
            var mr = go.GetComponent<MeshRenderer>(); if (tm.font) mr.sharedMaterial = tm.font.material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.AddComponent<SidSignText>();
        }

        // ------------------------------------------------------------------------------------------------ the props
        static void DisplayCase(SidGardenMesh m)
        {
            m.Box(new Vector3(0, 0.45f, 0), new Vector3(0.62f, 0.9f, 0.62f), WoodDark);
            m.Box(new Vector3(0, 0.05f, 0), new Vector3(0.7f, 0.1f, 0.7f), Wood);
            m.Box(new Vector3(0, 0.92f, 0), new Vector3(0.7f, 0.05f, 0.7f), WoodLight);
            m.Box(new Vector3(0, 0.97f, 0), new Vector3(0.38f, 0.05f, 0.38f), Velvet);
            foreach (var (x, z) in new[] { (-0.32f, -0.32f), (0.32f, -0.32f), (-0.32f, 0.32f), (0.32f, 0.32f) }) m.Box(new Vector3(x, 1.17f, z), new Vector3(0.03f, 0.46f, 0.03f), Brass);
            m.Box(new Vector3(0, 1.4f, -0.32f), new Vector3(0.67f, 0.03f, 0.03f), Brass); m.Box(new Vector3(0, 1.4f, 0.32f), new Vector3(0.67f, 0.03f, 0.03f), Brass);
            m.Box(new Vector3(-0.32f, 1.4f, 0), new Vector3(0.03f, 0.03f, 0.67f), Brass); m.Box(new Vector3(0.32f, 1.4f, 0), new Vector3(0.03f, 0.03f, 0.67f), Brass);
            m.Box(new Vector3(0, 0.62f, 0.315f), new Vector3(0.34f, 0.14f, 0.02f), Paper);           // the placard
            m.Box(new Vector3(0, 0.66f, 0.327f), new Vector3(0.24f, 0.02f, 0.005f), Navy);
            m.Box(new Vector3(0, 0.6f, 0.327f), new Vector3(0.18f, 0.015f, 0.005f), Navy);
            m.Box(new Vector3(0.1f, 1.06f, 0.08f), new Vector3(0.16f, 0.12f, 0.01f), Paper, Quaternion.Euler(-20, 10, 0));   // "coming soon" card
        }

        static void Compass(SidGardenMesh m, float s)
        {
            m.Disc(new Vector3(0, 0.012f, 0) * s, 0.075f * s, Brass, Vector3.up, 16);
            m.Box(new Vector3(0, 0.006f, 0) * s, new Vector3(0.13f, 0.012f, 0.13f) * s, SidUI.Hex("#A87A2C"), Quaternion.Euler(0, 22.5f, 0));
            m.Disc(new Vector3(0, 0.014f, 0) * s, 0.058f * s, SidUI.Hex("#FFF5E0"), Vector3.up, 16);
            m.Box(new Vector3(0, 0.016f, 0.02f) * s, new Vector3(0.012f, 0.004f, 0.045f) * s, SidUI.Hex("#C8544B"));
            m.Box(new Vector3(0, 0.016f, -0.02f) * s, new Vector3(0.012f, 0.004f, 0.045f) * s, Navy);
            m.Box(new Vector3(0, 0.05f, -0.075f) * s, new Vector3(0.13f, 0.09f, 0.012f) * s, Brass, Quaternion.Euler(-15, 0, 0));   // the open lid
            m.Box(new Vector3(0, 0.05f, -0.068f) * s, new Vector3(0.08f, 0.012f, 0.004f) * s, SidUI.Hex("#8E6420"), Quaternion.Euler(-15, 0, 0)); // its wave
            m.Box(new Vector3(0, 0.012f, 0.088f) * s, new Vector3(0.025f, 0.02f, 0.02f) * s, Brass);
        }

        static void PackingTable(SidGardenMesh m)
        {
            m.Box(new Vector3(0, 0.76f, 0), new Vector3(1.4f, 0.05f, 0.72f), WoodLight);
            foreach (var (x, z) in new[] { (-0.64f, -0.3f), (0.64f, -0.3f), (-0.64f, 0.3f), (0.64f, 0.3f) }) m.Box(new Vector3(x, 0.37f, z), new Vector3(0.06f, 0.74f, 0.06f), Wood);
            m.Box(new Vector3(0, 0.2f, 0), new Vector3(1.26f, 0.03f, 0.6f), Wood);                     // the low shelf
            m.Box(new Vector3(-0.35f, 0.89f, 0), new Vector3(0.34f, 0.22f, 0.28f), Card);              // an open parcel box
            m.Box(new Vector3(-0.35f, 0.9f, 0.142f), new Vector3(0.34f, 0.05f, 0.005f), Stamp);       // its wave band
            m.Box(new Vector3(0.15f, 0.79f, 0.05f), new Vector3(0.36f, 0.006f, 0.26f), Paper, Quaternion.Euler(0, 12, 0));
            m.Box(new Vector3(0.18f, 0.795f, 0.1f), new Vector3(0.3f, 0.006f, 0.2f), SidUI.Hex("#F3E7D3"), Quaternion.Euler(0, -8, 0));
            m.Box(new Vector3(0.48f, 0.8f, -0.18f), new Vector3(0.12f, 0.03f, 0.08f), Navy);           // the stamp pad
            m.Box(new Vector3(0.48f, 0.84f, -0.05f), new Vector3(0.04f, 0.08f, 0.04f), WoodDark);       // a stamp
            m.Blob(new Vector3(0.46f, 0.82f, 0.18f), 0.05f, SidUI.Hex("#D9C29A"));                     // string
            m.Disc(new Vector3(0.2f, 0.82f, -0.22f), 0.06f, SidUI.Hex("#B7B1A8"), Vector3.forward, 10);    // tape
            m.Box(new Vector3(-0.45f, 0.1f, 0), new Vector3(0.3f, 0.16f, 0.24f), CardDark);
            m.Box(new Vector3(0.2f, 0.08f, 0.05f), new Vector3(0.4f, 0.12f, 0.3f), Card);
        }

        static void Basket(SidGardenMesh m)
        {
            const int N = 12; const float R = 0.24f;
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2 / N;
                var p = new Vector3(Mathf.Cos(a) * R, 0.24f, Mathf.Sin(a) * R);
                m.Box(p, new Vector3(0.13f, 0.46f, 0.025f), i % 2 == 0 ? SidUI.Hex("#4F8FA0") : SidUI.Hex("#5B9DAF"), Quaternion.Euler(0, -a * Mathf.Rad2Deg + 90, 0));
            }
            m.Disc(new Vector3(0, 0.02f, 0), R, SidUI.Hex("#3E7686"), Vector3.up, 12);
            var rnd = new System.Random(3);
            for (int i = 0; i < 9; i++)
            {
                var p = new Vector3(((float)rnd.NextDouble() - 0.5f) * 0.3f, 0.42f + (float)rnd.NextDouble() * 0.08f, ((float)rnd.NextDouble() - 0.5f) * 0.3f);
                if (i % 3 == 0) m.Blob(p, 0.06f, Paper);
                else m.Box(p, new Vector3(0.14f, 0.006f, 0.1f), i % 2 == 0 ? Paper : SidUI.Hex("#F3E7D3"), Quaternion.Euler((float)rnd.NextDouble() * 40 - 20, (float)rnd.NextDouble() * 180, (float)rnd.NextDouble() * 40 - 20));
            }
        }

        static void ASign(SidGardenMesh m)
        {
            m.Box(new Vector3(0, 0.55f, 0.12f), new Vector3(0.66f, 1.0f, 0.04f), Chalk, Quaternion.Euler(-12, 0, 0));
            m.Box(new Vector3(0, 0.55f, -0.12f), new Vector3(0.66f, 1.0f, 0.04f), Chalk, Quaternion.Euler(12, 0, 0));
            m.Box(new Vector3(0, 0.55f, 0.15f), new Vector3(0.72f, 1.06f, 0.02f), WoodLight, Quaternion.Euler(-12, 0, 0));
            m.Box(new Vector3(0, 0.55f, 0.16f), new Vector3(0.64f, 0.98f, 0.02f), Chalk, Quaternion.Euler(-12, 0, 0));
            m.Box(new Vector3(0, 1.07f, 0), new Vector3(0.7f, 0.05f, 0.08f), WoodDark);
        }

        static void HandTruck(SidGardenMesh m)
        {
            m.Stem(new Vector3(-0.18f, 0.05f, 0), new Vector3(-0.18f, 1.25f, -0.16f), 0.04f, Truck);
            m.Stem(new Vector3(0.18f, 0.05f, 0), new Vector3(0.18f, 1.25f, -0.16f), 0.04f, Truck);
            m.Box(new Vector3(0, 1.22f, -0.15f), new Vector3(0.4f, 0.04f, 0.04f), Truck);
            m.Box(new Vector3(0, 0.6f, -0.07f), new Vector3(0.36f, 0.03f, 0.03f), Truck);
            m.Box(new Vector3(0, 0.025f, 0.12f), new Vector3(0.42f, 0.03f, 0.26f), SidUI.Hex("#8C8F94"));
            foreach (var x in new[] { -0.25f, 0.25f }) m.Disc(new Vector3(x, 0.13f, -0.06f), 0.13f, SidUI.Hex("#2E3138"), Vector3.right, 12);
            m.Box(new Vector3(0, 0.2f, 0.12f), new Vector3(0.4f, 0.3f, 0.3f), Card);
            m.Box(new Vector3(0.02f, 0.48f, 0.1f), new Vector3(0.34f, 0.26f, 0.26f), CardDark);
            m.Box(new Vector3(-0.02f, 0.69f, 0.1f), new Vector3(0.22f, 0.16f, 0.18f), Card);
            m.Box(new Vector3(-0.02f, 0.69f, 0.191f), new Vector3(0.22f, 0.03f, 0.005f), Stamp);       // the little wave-marked parcel's twins
            m.Box(new Vector3(0.45f, 0.15f, 0.25f), new Vector3(0.3f, 0.3f, 0.3f), CardDark, Quaternion.Euler(0, 15, 0));
        }

        static void DispatchDesk(SidGardenMesh m)
        {
            m.Box(new Vector3(0, 0.74f, 0), new Vector3(1.1f, 0.05f, 0.55f), WoodLight);
            foreach (var (x, z) in new[] { (-0.5f, -0.22f), (0.5f, -0.22f), (-0.5f, 0.22f), (0.5f, 0.22f) }) m.Box(new Vector3(x, 0.36f, z), new Vector3(0.05f, 0.72f, 0.05f), Wood);
            m.Box(new Vector3(-0.25f, 0.8f, 0), new Vector3(0.34f, 0.07f, 0.26f), WoodDark);          // the slip tray
            for (int i = 0; i < 4; i++) m.Box(new Vector3(-0.25f + (i - 1.5f) * 0.02f, 0.84f + i * 0.004f, (i - 1.5f) * 0.02f), new Vector3(0.24f, 0.004f, 0.16f), i % 2 == 0 ? Paper : SidUI.Hex("#FDEFC9"), Quaternion.Euler(0, i * 9 - 12, 0));
            m.Box(new Vector3(0.25f, 0.86f, 0.05f), new Vector3(0.26f, 0.2f, 0.2f), Card);               // a parcel waiting
            m.Box(new Vector3(0.25f, 0.86f, 0.151f), new Vector3(0.26f, 0.03f, 0.005f), Truck);
            m.Stem(new Vector3(0.5f, 0.76f, -0.2f), new Vector3(0.5f, 1.5f, -0.2f), 0.04f, WoodDark);    // the sign post, at the back
            m.Box(new Vector3(0, 1.62f, -0.2f), new Vector3(1.0f, 0.24f, 0.04f), SidUI.Hex("#2E6F7E"));
        }

        static void CrateBody(SidGardenMesh m)
        {
            m.Box(new Vector3(0, 0.3f, 0), new Vector3(0.8f, 0.6f, 0.6f), Wood);
            foreach (var y in new[] { 0.06f, 0.3f, 0.54f }) { m.Box(new Vector3(0, y, 0.302f), new Vector3(0.8f, 0.07f, 0.01f), WoodDark); m.Box(new Vector3(0, y, -0.302f), new Vector3(0.8f, 0.07f, 0.01f), WoodDark); }
            foreach (var x in new[] { -0.38f, 0.38f }) foreach (var z in new[] { -0.28f, 0.28f }) m.Box(new Vector3(x, 0.3f, z), new Vector3(0.06f, 0.6f, 0.06f), WoodDark);
            m.Box(new Vector3(0, 0.42f, 0.309f), new Vector3(0.5f, 0.14f, 0.005f), SidUI.Hex("#E9D9BC"));     // the label
        }
    }

    /// <summary>A floating magnifier over the next step of the case: it bobs, faces the camera, shows only in the room
    /// (or outdoors) where it stands and fades as you arrive.</summary>
    public class MysMarker : MonoBehaviour
    {
        static Material shared;
        Renderer rend; MaterialPropertyBlock block; Vector3 basePos; SidRoom room; float phase;

        public static MysMarker Make(Transform parent, Vector3 at)
        {
            if (!shared)
            {
                var src = Resources.Load<Material>("Fx/M_Marker_Shop");
                var tex = SidArcadeArt.Emoji("magnifier")?.texture;
                if (!src || !tex) return null;
                shared = new Material(src) { name = "Mystery marker", mainTexture = tex };
            }
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Mystery marker";
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(parent, true);
            q.transform.position = at;
            var r = q.GetComponent<Renderer>(); r.sharedMaterial = shared; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            var m = q.AddComponent<MysMarker>();
            m.rend = r; m.block = new MaterialPropertyBlock(); m.basePos = at; m.room = SidRoom.Of(parent); m.phase = at.x * 0.3f;
            q.transform.localScale = Vector3.one * 0.6f;
            return m;
        }

        public void Tick()
        {
            var cam = Camera.main; var pl = SidPlayer.I;
            if (!cam || !rend || !pl) return;
            bool here = room ? SidRoom.Current == room : !pl.InInterior;
            float d = Vector3.Distance(cam.transform.position, basePos);
            if (!here || d > 80) { rend.enabled = false; return; }
            rend.enabled = true;
            float near = Vector3.ProjectOnPlane(pl.transform.position - basePos, Vector3.up).magnitude;
            float alpha = Mathf.Clamp01((near - 1.2f) / 2f);
            transform.position = basePos + Vector3.up * Mathf.Sin(Time.time * 2.4f + phase) * 0.1f;
            transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);
            transform.localScale = Vector3.one * 0.55f * Mathf.Lerp(1f, 2.6f, Mathf.Clamp01((d - 8f) / 50f)) / Mathf.Max(0.01f, transform.parent ? transform.parent.lossyScale.x : 1f);
            rend.GetPropertyBlock(block); block.SetColor("_Color", new Color(1, 1, 1, alpha)); rend.SetPropertyBlock(block);
        }
    }
}
