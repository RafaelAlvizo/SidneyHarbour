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
    /// The props are the club's own modelled set (Tools/art_scripts/art/make_mystery_club.py; one FBX each under
    /// Resources/MysteryClub/Models, vertex-coloured, in the town's toy look); what they say (the signs, the crates'
    /// labels) is written on them here.</summary>
    public class SidMysteryWorld : MonoBehaviour
    {
        public static SidStore Library => SidStore.Get(SidLibrary.StoreId);
        public static SidStore Market => SidStore.Get("market");
        public static SidStore Wharf => SidStore.Get("fishmarket");
        /// <summary>The old Harbour Noticeboard in Beacon Plaza (now the town's dispatch board).</summary>
        public static Transform Noticeboard => SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Board)?.transform;

        static readonly Color WoodDark = SidUI.Hex("#6B4630"), Navy = SidUI.Hex("#2F4A6B"), Straw = SidUI.Hex("#E8C66A"), Truck = SidUI.Hex("#C8544B"),
            Teal = SidUI.Hex("#2E6F7E"), Chalk = SidUI.Hex("#FFF8E8"), ChalkGold = SidUI.Hex("#FFE7A6"), Ink = SidUI.Hex("#14233B"), StampRed = SidUI.Hex("#A8261F");

        readonly Dictionary<string, SidInteractable> points = new Dictionary<string, SidInteractable>();
        readonly Dictionary<string, SidJobActor> actors = new Dictionary<string, SidJobActor>();
        readonly List<MysMarker> markers = new List<MysMarker>();
        GameObject libraryRoot, signRoot, investigateRoot, recoverRoot, compassInCase, parcelInCrate;
        Transform crateLid, straw;
        bool libraryBuilt, signBuilt, lidOff; float retry;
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

        /// <summary>Hide (or bring back) the club's people and markers: the audit's clean pictures of the places.</summary>
        internal void ShowPeople(bool on)
        {
            foreach (var a in actors.Values) if (a) a.gameObject.SetActive(on);
            foreach (var m in markers) if (m) m.gameObject.SetActive(on);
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
            var display = Model("mys_display_case", "Display case", room, new Vector3(6.85f, 0, 3.0f), 255f, solid: true);
            compassInCase = Compass(Kid(display.transform, "Anchor_Compass") ?? display.transform, 1.7f, 18f);
            compassInCase.SetActive(false);
            Point("display", "Look", "Empty display case", display.transform, display.transform.position + Vector3.up * 0.9f, 1.3f);
            var table = Model("mys_packing_table", "Packing table", room, new Vector3(-6.75f, 0, 0.45f), 90f, solid: true);
            Point("table", "Inspect", "Packing table", table.transform, table.transform.position + Vector3.up * 0.9f, 1.4f);
            var basket = Model("mys_recycling_basket", "Recycling basket", room, new Vector3(-5.35f, 0, 1.25f), 20f, solid: true);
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
            // the club's name over its board, which hangs on the library's east wall (SidLibrary.BoardCentre: the wall
            // the room's fixed view shows; the plate faces into the room, towards -x)
            // (a TextMesh reads from behind its forward: forward points from the reader to the words)
            var board = SidLibrary.BoardCentre; float plateY = board.y + SidLibrary.BoardPlateLift;
            var plaque = Bit("Club plaque", libraryRoot.transform, room.TransformPoint(new Vector3(board.x - 0.045f, plateY, board.z)), m =>
            {
                m.Box(Vector3.zero, new Vector3(1.62f, 0.36f, 0.04f), SidUI.Hex("#F3E4CC"));
                m.Box(new Vector3(0, 0, -0.012f), new Vector3(1.54f, 0.28f, 0.04f), Teal);
            });
            plaque.transform.rotation = room.rotation * Quaternion.Euler(0, 90, 0);
            Text3D(libraryRoot.transform, "MYSTERY CLUB", room.TransformPoint(new Vector3(board.x - 0.082f, plateY + 0.005f, board.z)), Quaternion.Euler(0, room.eulerAngles.y + 90, 0), 0.2f, Chalk, 1.38f);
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
            signRoot = Model("mys_club_sign", "Mystery Club sign", null, spot.Value, o.eulerAngles.y, true, true);
            var f = signRoot.transform;
            // chalked on the front board, which leans back about 11 degrees
            var face = f.rotation * Quaternion.Euler(11.3f, 180, 0);
            var mid = (Kid(f, "Anchor_Sign") ?? f).position - face * Vector3.forward * 0.004f;
            if (!Kid(f, "Anchor_Sign")) mid = f.TransformPoint(new Vector3(0, 0.54f, 0.12f));
            Text3D(f, "MYSTERY\nCLUB", mid + face * Vector3.up * 0.15f, face, 0.115f, Chalk, 0.46f);
            Text3D(f, "New case open!", mid - face * Vector3.up * 0.09f, face, 0.052f, ChalkGold, 0.46f);
            Text3D(f, "Ask Maria inside", mid - face * Vector3.up * 0.17f, face, 0.045f, Chalk, 0.46f, SidUI.Bold);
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
            if (!recovering && recoverRoot) { Drop("attendant"); Destroy(recoverRoot); recoverRoot = null; points.Remove("attendant"); points.Remove("crates"); crateLid = null; parcelInCrate = null; straw = null; lidOff = false; }
            if (recoverRoot && t != null)
            {
                // opened while we watch: the lid lifts off with a puff of straw; a crate set out already open just shows it open
                if (t.opened && crateLid && !lidOff) LidOff(!fresh);
                if (parcelInCrate) parcelInCrate.SetActive(t.opened && !t.wave);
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
                    Model("mys_hand_truck", "Hand truck", investigateRoot.transform, spot.Value + o.right * 0.75f, o.eulerAngles.y + 24, true, true);
                    var workerAt = Stand(spot.Value - o.right * 0.15f, spot.Value.y, investigateRoot.transform) ?? spot.Value;
                    var a = SidJobActor.SpawnAs(cs?.interviewer?.npcModel ?? "folk_12", cs?.interviewer?.npc ?? "Delivery worker", workerAt, o.eulerAngles.y - 20, investigateRoot.transform);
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
                var spot = FindSpot(nb.position, new[] { r * 2.0f + f * 0.6f, -r * 2.0f + f * 0.6f, f * 2.0f, -f * 2.0f, r * 2.8f, -r * 2.8f, f * 2.2f + r * 1.6f, -f * 2.2f - r * 1.6f }, new Vector3(1.9f, 1.8f, 1.3f), Quaternion.LookRotation(f));
                if (spot.HasValue)
                {
                    var toBoard = Flat(nb.position - spot.Value); float yaw = toBoard.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toBoard).eulerAngles.y : 0;
                    // the stand's front (+z) faces away from the board: the clerk stands between them, players come to the front
                    var desk = Model("mys_dispatch_stand", "Dispatch stand", investigateRoot.transform, spot.Value, yaw + 180, true, true);
                    var dt = desk.transform; var sign = Kid(dt, "Anchor_Sign");
                    Text3D(dt, "DISPATCH", (sign ? sign.position : dt.TransformPoint(new Vector3(0, 1.63f, -0.11f))) + dt.forward * 0.004f, dt.rotation * Quaternion.Euler(0, 180, 0), 0.19f, Chalk, 0.95f);
                    // behind the stand if there is ground there, else at one of its ends
                    var clerkAt = dt.TransformPoint(new Vector3(0, 0, -0.8f));
                    foreach (var local in new[] { new Vector3(0, 0, -0.8f), new Vector3(1.25f, 0, -0.2f), new Vector3(-1.25f, 0, -0.2f), new Vector3(1.3f, 0, 0.5f), new Vector3(-1.3f, 0, 0.5f) })
                    {
                        var st = Stand(dt.TransformPoint(local), spot.Value.y, investigateRoot.transform);
                        if (st.HasValue) { clerkAt = st.Value; break; }
                    }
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
            const float Step = 1.14f;
            float width = n * Step + 0.3f;
            // The row faces the way players come from (the fish market's door).  It goes where the deck takes all of
            // it as it will really stand (turned towards the door, every corner on the boards, room to stand in front)
            // and, if at all possible, where the attendant has a place on the deck beside it.
            var offsets = new[] { r * 4f, -r * 4f, f * 3f, r * 5.5f + f * 1.5f, -r * 5.5f + f * 1.5f, r * 3f + f * 2.6f, -r * 3f + f * 2.6f, r * 7f, -r * 7f, f * 4.5f, f * 6f };
            Vector3? spot = null, attendantAt = null; var facing = Quaternion.LookRotation(-f);
            for (int pass = 0; pass < 2 && !spot.HasValue; pass++)
                foreach (var off in offsets)
                {
                    var p = o.position + Flat(off);
                    var face = Flat(o.position - p); var rot = Quaternion.LookRotation(face.sqrMagnitude > 0.25f ? face.normalized : -f);
                    var c = Footprint(p, o.position.y, new Vector3(width, 1.4f, 1.3f), rot);
                    if (!c.HasValue || !Stand(c.Value + rot * new Vector3(0, 0, 1.5f), c.Value.y, null).HasValue) continue;
                    var a = AttendantSpot(c.Value, rot, width);
                    if (!a.HasValue && pass == 0) continue;         // first look for a place that takes both
                    spot = c; facing = rot; attendantAt = a;
                    break;
                }
            if (!spot.HasValue) { Debug.LogWarning("mystery: no clear spot for the crates on the wharf"); spot = o.position + f * 2f; }
            var row = new GameObject("Crates"); row.transform.SetParent(recoverRoot.transform, false);
            row.transform.SetPositionAndRotation(spot.Value, facing);
            int right = cs.RightCrate;
            lidOff = false;
            for (int i = 0; i < n; i++)
            {
                var c = cs.crates[i];
                var crate = Model("mys_crate", "Crate " + c.number, row.transform, Vector3.zero, 0, false, true);
                var ct = crate.transform;
                ct.localPosition = new Vector3((i - (n - 1) / 2f) * Step, 0, 0); ct.localRotation = Quaternion.Euler(0, i % 2 == 0 ? 3 : -4, 0);
                // the label plate (0.50 x 0.22): the bird's stamp, the dispatch time and the crate's number
                var plate = Kid(ct, "Anchor_Label"); var at = (plate ? plate.position : ct.TransformPoint(new Vector3(0, 0.31f, 0.302f))) + ct.forward * 0.003f;
                var q = ct.rotation * Quaternion.Euler(0, 180, 0); var vr = q * Vector3.right;      // the reader's right
                Stamp(ct, SidMysteryArt.Bird(c.bird, Ink), at - vr * 0.15f, q, 0.17f);
                Text3D(ct, SidMysteryArt.BirdName(c.bird), at + vr * 0.085f + ct.up * 0.058f, q, 0.066f, Ink, 0.28f);
                Text3D(ct, c.time, at + vr * 0.085f - ct.up * 0.008f, q, 0.082f, StampRed, 0.28f);
                Text3D(ct, "No. " + c.number, at + vr * 0.085f - ct.up * 0.074f, q, 0.054f, Ink, 0.28f);
                if (i == right)
                {
                    crateLid = Kid(ct, "Lid"); straw = Kid(ct, "Straw");
                    if (crateLid) crateLidHome = crateLid.localPosition;
                    // the wave-marked parcel, nestled in the straw
                    var item = Kid(ct, "Anchor_Item") ?? ct;
                    parcelInCrate = Model("mys_parcel", "Parcel in the straw", item, new Vector3(0.04f, -0.03f, 0), 14f);
                    parcelInCrate.transform.localScale = Vector3.one * 1.5f;
                    parcelInCrate.SetActive(false);
                }
            }
            // the attendant: beside the crates on the deck; failing that by the fish market's door; never off the boards
            if (!attendantAt.HasValue)
                foreach (var off in new[] { f * 1.6f + r * 1.4f, f * 1.6f - r * 1.4f, f * 2.4f, r * 2.2f + f * 0.8f, -r * 2.2f + f * 0.8f })
                {
                    attendantAt = Stand(o.position + off, o.position.y, recoverRoot.transform);
                    if (attendantAt.HasValue) break;
                }
            if (attendantAt.HasValue)
            {
                var look = Flat(spot.Value + facing * new Vector3(0, 0, 1.6f) - attendantAt.Value);
                float yaw = look.sqrMagnitude > 0.04f ? Quaternion.LookRotation(look).eulerAngles.y : facing.eulerAngles.y;
                var a = SidJobActor.SpawnAs(cs.attendantModel ?? "folk_10", cs.attendant ?? "Harbour attendant", attendantAt.Value, yaw, recoverRoot.transform);
                if (a) { actors["attendant"] = a; Point("attendant", "Talk", (cs.attendant ?? "Attendant") + " · harbour attendant", a.transform, attendantAt.Value + Vector3.up, 1.6f); }
            }
            else Debug.LogWarning("mystery: no place on the deck for the harbour attendant (the crates still open the check)");
            Point("crates", "Check", "The crates", row.transform, spot.Value + Vector3.up * 0.6f, Mathf.Max(2.2f, width / 2f));
        }

        /// <summary>Where the attendant stands by a row of crates at <paramref name="c"/> facing <paramref name="rot"/>:
        /// off either end of the row or at its front corners, on the deck, with nothing between them and the people
        /// in front of the crates (a railing, say).</summary>
        static Vector3? AttendantSpot(Vector3 c, Quaternion rot, float width)
        {
            float half = width / 2f;
            var front = c + rot * new Vector3(0, 0, 1.5f);
            foreach (var local in new[] { new Vector3(half + 0.75f, 0, 0.3f), new Vector3(-half - 0.75f, 0, 0.3f), new Vector3(half + 0.55f, 0, 1.2f), new Vector3(-half - 0.55f, 0, 1.2f),
                         new Vector3(half - 0.2f, 0, 1.7f), new Vector3(-half + 0.2f, 0, 1.7f) })
            {
                var at = Stand(c + rot * local, c.y, null);
                if (!at.HasValue) continue;
                // walkable from the front of the crates: the deck all the way, and no rail in between
                bool open = true;
                for (int k = 1; k < 4 && open; k++) open = GroundAt(Vector3.Lerp(front, at.Value, k / 4f), c.y, out _, 0.3f);
                foreach (float h in new[] { 0.35f, 0.9f })
                    if (open && Walled(front + Vector3.up * h, at.Value + Vector3.up * h)) open = false;
                if (open) return at;
            }
            return null;
        }

        /// <summary>The right crate's lid comes off (everyone on the team sees it), with a puff of straw.</summary>
        public void OpenCrate() { if (crateLid && !lidOff) LidOff(true); }

        // the lid leaning against the back of its crate (the pose of the crate's "open" picture)
        static readonly Vector3 LidAside = new Vector3(-0.06f, 0.36f, -0.42f);
        static readonly Quaternion LidLean = Quaternion.Euler(-68, -4, 0);

        void LidOff(bool animate)
        {
            if (!crateLid) return;
            lidOff = true;
            if (animate && isActiveAndEnabled) StartCoroutine(Lift(crateLid));
            else { crateLid.localPosition = LidAside; crateLid.localRotation = LidLean; }
        }

        IEnumerator Lift(Transform lid)
        {
            var from = lid.localPosition; var q0 = lid.localRotation;
            // a wiggle (it sticks), then up and over to the back
            for (float t = 0; t < 1 && lid; t += Time.deltaTime / 0.35f)
            {
                lid.localRotation = q0 * Quaternion.Euler(Mathf.Sin(t * Mathf.PI * 4) * 4f, 0, Mathf.Sin(t * Mathf.PI * 3) * 3f);
                lid.localPosition = from + Vector3.up * 0.03f * t;
                yield return null;
            }
            if (straw) StartCoroutine(StrawPuff(straw.position + Vector3.up * 0.1f));
            var mid = lid ? lid.localPosition : from;
            for (float t = 0; t < 1 && lid; t += Time.deltaTime / 0.75f)
            {
                float e = 1 - (1 - t) * (1 - t);
                lid.localPosition = Vector3.Lerp(mid, LidAside, e) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.45f;
                lid.localRotation = Quaternion.Slerp(q0, LidLean, e);
                yield return null;
            }
            if (lid) { lid.localPosition = LidAside; lid.localRotation = LidLean; }
        }

        IEnumerator StrawPuff(Vector3 at)
        {
            var bits = new List<(Transform t, Vector3 v)>();
            var rnd = new System.Random();
            for (int i = 0; i < 18; i++)
            {
                var b = Bit("Straw bit", recoverRoot ? recoverRoot.transform : null, at, m => m.Box(Vector3.zero, new Vector3(0.12f, 0.012f, 0.02f), Straw));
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
                var c = Footprint(origin + Flat(off), origin.y, size, rot);
                if (c.HasValue) return c;
            }
            return null;
        }

        /// <summary>The ground under <paramref name="p"/>, when it is ground to stand on: level, about as high as
        /// <paramref name="y"/>, and not the sea bed (a deck's edge, a quay).</summary>
        static bool GroundAt(Vector3 p, float y, out Vector3 ground, float tolerance = 0.6f)
        {
            ground = p;
            if (!Physics.Raycast(new Vector3(p.x, y + 1.3f, p.z), Vector3.down, out var hit, 4.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            float sea = SidWorld.I ? SidWorld.I.seaY : -1.7f;
            if (hit.point.y < sea + 0.5f || Mathf.Abs(hit.point.y - y) > tolerance || hit.normal.y < 0.92f) return false;
            ground = hit.point;
            return true;
        }

        /// <summary>People, cars and the club's own props never count as being in the way: every player's game sets
        /// the case out by itself, and they must all find the same places whoever happens to be walking by.</summary>
        static bool Passing(Collider c, Transform ours = null)
        {
            if (!c) return true;
            var t = c.transform;
            if (c is CharacterController || c.attachedRigidbody) return true;
            if (t.GetComponentInParent<SidCharacter>() || t.GetComponentInParent<SidPlayer>() || t.GetComponentInParent<SidNetPlayer>()) return true;
            if (ours && t.IsChildOf(ours)) return true;
            return false;
        }

        static bool Clear(Vector3 centre, Vector3 half, Quaternion rot, Transform ours = null)
        {
            if (!Physics.CheckBox(centre, half, rot, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
            var hits = Physics.OverlapBox(centre, half, rot, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            return hits.All(h => Passing(h, ours));
        }

        /// <summary>Something solid (a rail, a wall) stands between two points.</summary>
        static bool Walled(Vector3 from, Vector3 to)
        {
            var d = to - from; float len = d.magnitude;
            if (len < 0.01f) return false;
            foreach (var hit in Physics.RaycastAll(from, d / len, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!Passing(hit.collider)) return true;
            foreach (var hit in Physics.RaycastAll(to, -d / len, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!Passing(hit.collider)) return true;
            return false;
        }

        /// <summary>Ground for a whole footprint turned to <paramref name="rot"/>: its middle, its corners and its long
        /// edges are all on the same level ground (so nothing hangs over a quay or a kerb), and nothing stands in it.</summary>
        static Vector3? Footprint(Vector3 p, float y, Vector3 size, Quaternion rot)
        {
            if (!GroundAt(p, y, out var c)) return null;
            var rx = rot * Vector3.right * (size.x / 2f); var rz = rot * Vector3.forward * (size.z / 2f);
            int steps = Mathf.Max(1, Mathf.CeilToInt(size.x / 1.2f));
            for (int i = 0; i <= steps; i++)
            {
                var along = rx * (i / (float)steps * 2f - 1f);
                if (!GroundAt(c + along + rz, c.y, out _, 0.3f) || !GroundAt(c + along - rz, c.y, out _, 0.3f)) return null;
            }
            if (!Clear(c + Vector3.up * (0.15f + size.y / 2f), new Vector3(size.x / 2f, size.y / 2f, size.z / 2f), rot)) return null;
            return c;
        }

        /// <summary>A place for one person to stand: level ground at about <paramref name="y"/> all round their feet,
        /// and nobody and nothing there already (things under <paramref name="ours"/> aside).</summary>
        static Vector3? Stand(Vector3 p, float y, Transform ours)
        {
            if (!GroundAt(p, y, out var c, 0.35f)) return null;
            foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                if (!GroundAt(c + d * 0.4f, c.y, out _, 0.25f)) return null;
            if (!Clear(c + Vector3.up * 1.0f, new Vector3(0.3f, 0.8f, 0.3f), Quaternion.identity, ours)) return null;
            return c;
        }

        /// <summary>Is this one of the case's people standing on solid ground (not over the water, not in mid-air)?
        /// The walk-through checks it.</summary>
        public bool Grounded(string actor)
        {
            if (!actors.TryGetValue(actor, out var a) || !a) return false;
            var p = a.transform.position;
            if (!GroundAt(p, p.y, out var g, 0.3f)) return false;
            foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                if (!GroundAt(g + d * 0.35f, g.y, out _, 0.3f)) return false;
            return true;
        }

        /// <summary>A child of a model by name, at any depth (its lid, its anchors).</summary>
        internal static Transform Kid(Transform root, string name)
        {
            if (!root) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t != root && t.name == name) return t;
            return null;
        }

        static Material glass;
        /// <summary>Clear glass for the display case and the magnifiers (the town's glass shader; null when it is missing).</summary>
        internal static Material Glass
        {
            get
            {
                if (glass) return glass;
                var sh = Shader.Find("Sidney/Glass"); if (!sh) return null;
                glass = new Material(sh) { name = "Mystery glass" };
                glass.SetColor("_Color", new Color(0.78f, 0.92f, 0.96f, 0.2f));
                if (glass.HasProperty("_Cull")) glass.SetFloat("_Cull", 0);
                return glass;
            }
        }

        /// <summary>One of the club's modelled props (Resources/MysteryClub/Models/<paramref name="id"/>) in the toy look:
        /// vertex colour on every painted face, clear glass on its panes.  At a local point of <paramref name="parent"/>,
        /// or a world point (<paramref name="world"/>).  <paramref name="solid"/>: players walk round it, and later
        /// spot searches avoid it.</summary>
        internal static GameObject Model(string id, string name, Transform parent, Vector3 at, float yaw, bool world = false, bool solid = false)
        {
            var prefab = Resources.Load<GameObject>("MysteryClub/Models/" + id);
            GameObject go;
            if (prefab) { go = Instantiate(prefab); go.name = "Mystery " + name; }
            else
            {
                // (a build without the model: a plain box keeps the place and the point)
                Debug.LogWarning("mystery: model " + id + " is missing");
                go = new GameObject("Mystery " + name);
                var m = new SidGardenMesh(); m.Box(new Vector3(0, 0.3f, 0), new Vector3(0.6f, 0.6f, 0.6f), WoodDark);
                SidGardenMesh.Show(go.transform, "Mesh", m.Build(name), SidGardenMesh.Toy);
            }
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
            Dress(go);
            if (solid)
            {
                var b = LocalBounds(go.transform);
                var bc = go.AddComponent<BoxCollider>(); bc.center = b.center; bc.size = Vector3.Max(b.size, new Vector3(0.1f, 0.1f, 0.1f));
            }
            return go;
        }

        static void Dress(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool pane = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    bool g = mats[i] && mats[i].name.StartsWith("M_Glass", System.StringComparison.Ordinal);
                    if (g) pane = true;
                    mats[i] = g ? Glass : SidGardenMesh.Toy;
                }
                if (pane && !Glass) { r.enabled = false; continue; }
                r.sharedMaterials = mats;
                if (pane) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
            }
        }

        /// <summary>The model's box in its root's space (every mesh of it).</summary>
        static Bounds LocalBounds(Transform root)
        {
            bool any = false; var b = new Bounds();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue;
                var mb = mf.sharedMesh.bounds; var toRoot = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                for (int k = 0; k < 8; k++)
                {
                    var p = toRoot.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        /// <summary>The Harbour Compass, lid open, its needle never quite still.</summary>
        static GameObject Compass(Transform parent, float scale, float yaw)
        {
            var go = Model("mys_compass", "Harbour Compass", parent, Vector3.zero, yaw);
            go.transform.localScale = Vector3.one * scale;
            var lid = Kid(go.transform, "Lid"); if (lid) lid.localRotation = Quaternion.Euler(108, 0, 0);
            var needle = Kid(go.transform, "Needle"); if (needle) needle.gameObject.AddComponent<MysNeedle>();
            return go;
        }

        /// <summary>A little drawn bit in the toy look (the straw that flies when the crate opens).</summary>
        static GameObject Bit(string name, Transform parent, Vector3 at, System.Action<SidGardenMesh> build)
        {
            var m = new SidGardenMesh(); build(m);
            var go = new GameObject("Mystery " + name);
            if (parent) go.transform.SetParent(parent, true);
            go.transform.position = at;
            SidGardenMesh.Show(go.transform, "Mesh", m.Build(name), SidGardenMesh.Toy);
            return go;
        }

        /// <summary>Words on a prop: one line is <paramref name="line"/> metres high, the whole no wider than
        /// <paramref name="maxWidth"/> (it shrinks to fit).  Depth-tested (SidSignText), so they stay on their face.</summary>
        static TextMesh Text3D(Transform parent, string text, Vector3 at, Quaternion rot, float line, Color color, float maxWidth = 0, Font font = null)
        {
            var go = new GameObject("Text " + text.Replace('\n', ' '));
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(at, Quaternion.identity);
            var tm = go.AddComponent<TextMesh>();
            // (a TextMesh line is about characterSize x fontSize / 10 units high)
            tm.font = font ? font : SidUI.Heavy; tm.text = text; tm.fontSize = 96; tm.characterSize = line / 9.6f / Mathf.Max(0.01f, go.transform.lossyScale.y);
            tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = color; tm.lineSpacing = 0.86f;
            var mr = go.GetComponent<MeshRenderer>(); if (tm.font) mr.sharedMaterial = tm.font.material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            if (maxWidth > 0) { float w = mr.bounds.size.x; if (w > maxWidth) tm.characterSize *= maxWidth / w; }
            go.transform.rotation = rot;
            go.AddComponent<SidSignText>();
            return tm;
        }

        /// <summary>A stamped picture on a prop (a bird on a crate's label), <paramref name="size"/> metres high.</summary>
        static void Stamp(Transform parent, Sprite picture, Vector3 at, Quaternion rot, float size)
        {
            if (!picture) return;
            var go = new GameObject("Stamp");
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(at, rot);
            var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = picture;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; sr.receiveShadows = false;
            float h = Mathf.Max(0.001f, picture.bounds.size.y);
            go.transform.localScale = Vector3.one * (size / h) / Mathf.Max(0.01f, parent ? parent.lossyScale.y : 1f);
        }
    }

    /// <summary>The compass needle: it settles towards north and trembles a little, as a real one does.</summary>
    public class MysNeedle : MonoBehaviour
    {
        float seed;
        void Awake() { seed = Random.value * 10f; }
        void Update()
        {
            float t = Time.time + seed;
            transform.localRotation = Quaternion.Euler(0, 28f + Mathf.Sin(t * 1.7f) * 7f + Mathf.Sin(t * 5.3f) * 2.5f, 0);
        }
    }

    /// <summary>A floating magnifying glass over the next step of the case: it bobs and sways towards the camera, shows
    /// only in the room (or outdoors) where it stands, grows with distance and shrinks away as you arrive.  The club's
    /// modelled magnifier; without it, the picture of one.</summary>
    public class MysMarker : MonoBehaviour
    {
        static Material shared;
        Renderer[] rends; Vector3 basePos; SidRoom room; float phase; bool model;

        public static MysMarker Make(Transform parent, Vector3 at)
        {
            GameObject q;
            bool has = Resources.Load<GameObject>("MysteryClub/Models/mys_magnifier");
            if (has)
            {
                q = SidMysteryWorld.Model("mys_magnifier", "marker", parent, at, 0, true);
                foreach (var r in q.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
            }
            else
            {
                if (!shared)
                {
                    var src = Resources.Load<Material>("Fx/M_Marker_Shop");
                    var tex = SidArcadeArt.Emoji("magnifier")?.texture;
                    if (!src || !tex) return null;
                    shared = new Material(src) { name = "Mystery marker", mainTexture = tex };
                }
                q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Mystery marker";
                Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(parent, true);
                q.transform.position = at;
                var r = q.GetComponent<Renderer>(); r.sharedMaterial = shared; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            }
            var m = q.AddComponent<MysMarker>();
            m.rends = q.GetComponentsInChildren<Renderer>(true); m.basePos = at; m.room = SidRoom.Of(parent); m.phase = at.x * 0.3f; m.model = has;
            return m;
        }

        void Show(bool on) { foreach (var r in rends) if (r && r.enabled != on) r.enabled = on; }

        public void Tick()
        {
            var cam = Camera.main; var pl = SidPlayer.I;
            if (!cam || rends == null || !pl) return;
            bool here = room ? SidRoom.Current == room : !pl.InInterior;
            float d = Vector3.Distance(cam.transform.position, basePos);
            float near = Vector3.ProjectOnPlane(pl.transform.position - basePos, Vector3.up).magnitude;
            float show = Mathf.Clamp01((near - 1.2f) / 1.6f);
            if (!here || d > 80 || show <= 0.01f) { Show(false); return; }
            Show(true);
            transform.position = basePos + Vector3.up * Mathf.Sin(Time.time * 2.4f + phase) * 0.1f;
            var to = cam.transform.position - transform.position;
            float far = Mathf.Lerp(1f, 2.6f, Mathf.Clamp01((d - 8f) / 50f)) / Mathf.Max(0.01f, transform.parent ? transform.parent.lossyScale.x : 1f);
            if (model)
            {
                // the glass's front (+z) towards the camera, swaying from side to side
                to.y = 0;
                if (to.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(to) * Quaternion.Euler(0, Mathf.Sin(Time.time * 1.6f + phase) * 32f, 0);
                transform.localScale = Vector3.one * 1.7f * far * show;
            }
            else
            {
                transform.rotation = Quaternion.LookRotation(-to, Vector3.up);
                transform.localScale = Vector3.one * 0.55f * far * show;
            }
        }
    }
}
