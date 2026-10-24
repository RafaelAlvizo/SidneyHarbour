using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Interior polish for the rooms behind doors (the shops, the three closed shops and the apartment lobbies),
    /// shared by the town build and an in-place pass over the saved scene (PolishInteriors):
    /// · the door wall gets the chair rail and skirting the other three walls have;
    /// · the back wall's windows go where nothing stands in front of them (the lobby lift used to cover one, the
    ///   clothes shop's mirror and fitting room, the market's cabinets and Woods &amp; Co.'s dresser others);
    /// · Settle: pictures hang at eye level instead of in the crown moulding, decor stands on the surface below it,
    ///   nothing on the floor pokes through a wall, and each piece's collider fits its model;
    /// · a doormat inside every door; the realty's sofa beside the door instead of in front of it, its listing
    ///   pictures facing the room, and a roof that sits on the model house; plants out of the café's table groups and
    ///   the bookshop's shelves; no second vase or lamp in the posy and flowers Woods &amp; Co.'s table and nightstand
    ///   models already carry.</summary>
    public static partial class SidneyPolish
    {
        const string InteriorDir = "Assets/Sidney/Town/Generated/InteriorPolish";
        const float ArtPivot = 0.15f;       // the wall-art models hang their picture 1.3–1.9 m above the pivot: centre 1.75 m up
        const float PlantInset = 0.65f;     // a tall plant's leaves reach 0.62 m from its pot
        static string emitDir = GenDir;     // where Emit saves meshes (the in-place pass keeps its own folder)

        // objects an earlier run of the in-place pass made, handed back to Emit and Wall by name so a rerun keeps them
        // (and the scene file stays as it was); what is not asked for again is removed at the end of the room
        static readonly List<GameObject> reusable = new List<GameObject>();
        static void Release(IEnumerable<Transform> olds)
        {
            foreach (var t in olds)
            {
                if (reusable.Contains(t.gameObject)) continue;
                reusable.Add(t.gameObject);
                foreach (var c in t.GetComponents<Collider>()) c.enabled = false;      // out of the measurements until reused
            }
        }
        static GameObject Reuse(Transform parent, string name)
        {
            var go = reusable.FirstOrDefault(g => g && g.name == name && g.transform.parent == parent);
            if (go) reusable.Remove(go);
            return go;
        }
        static void DropUnreused() { foreach (var g in reusable) if (g) Object.DestroyImmediate(g); reusable.Clear(); }
        static bool Released(Transform t) => reusable.Contains(t.gameObject);

        internal static Room RoomFromShell(Transform shell, float doorX)
        {
            var b = shell.GetComponent<MeshFilter>().sharedMesh.bounds;
            return new Room { frame = Matrix4x4.TRS(shell.position, shell.rotation, Vector3.one), hw = b.extents.x - 0.12f, hd = b.extents.z - 0.12f, height = b.max.y - 0.12f, doorX = doorX };
        }

        static float Far(Room r) => Mathf.Clamp(r.doorX, -r.hw + 1.2f, r.hw - 1.2f) > 0 ? -1 : 1;      // Furnish: the side away from the door
        /// <summary>The café's and the bookshop's tall plant: in the front corner away from the door, clear of the
        /// tables and the bookcases it used to stand in.</summary>
        static Vector2 CornerPlant(Room r) => new Vector2(-Far(r) * (r.hw - PlantInset), r.hd - 0.7f);
        /// <summary>The florist's hanging plants: over the flower stands along the side walls (at half the width they
        /// hung through the pendant lamps).</summary>
        static float HangingPlantX(Room r) => r.hw - 1.3f;
        /// <summary>The realty's waiting sofa: against the door wall to the right of the door, facing the desks.</summary>
        static (Vector3 at, float yaw) RealtySofa(Room r) => (new Vector3(r.hw - 1.15f, 0, r.hd - 0.52f), 180);

        /// <summary>The realty's listing boards on both side walls, pictures facing the room.</summary>
        static MB Listings(Room r)
        {
            var lb = new MB(); float hw = r.hw, hd = r.hd;
            foreach (var sx in new[] { -1f, 1f })
                for (int k = 0; k < 3; k++)
                {
                    float z = -hd + 3.2f + k * 1.5f; if (z > hd - 1) break;
                    var rot = Quaternion.Euler(0, sx > 0 ? 90 : -90, 0);          // local -z (the picture side) towards the room
                    var c = new Vector3(sx * (hw - 0.03f), 1.6f, z);
                    lb.Box(c, new Vector3(0.9f, 0.9f, 0.03f), H("#FBF7EF"), rot);
                    lb.Box(c + rot * new Vector3(0, 0.12f, -0.02f), new Vector3(0.7f, 0.45f, 0.01f), H(BookCols[(k * 2 + (sx > 0 ? 1 : 0)) % BookCols.Length]) * 1.1f, rot);
                    lb.Box(c + rot * new Vector3(0, 0.05f, -0.03f), new Vector3(0.3f, 0.22f, 0.01f), H("#F4EBDB"), rot);
                    lb.Box(c + rot * new Vector3(0, 0.22f, -0.035f), new Vector3(0.36f, 0.1f, 0.01f), H("#B5654A"), rot);
                    lb.Box(c + rot * new Vector3(0, -0.3f, -0.02f), new Vector3(0.6f, 0.04f, 0.01f), H("#3F6E7A"), rot);
                }
            return lb;
        }

        /// <summary>The model house's roof (its walls are 0.5 × 0.3 × 0.4 with the top at 1.2): eaves, a ridge and a chimney.</summary>
        static void ModelHouseRoof(MB mb, Vector3 mh)
        {
            mb.Box(mh + new Vector3(0, 1.225f, 0), new Vector3(0.6f, 0.05f, 0.5f), H("#6E7F9A"));
            mb.Box(mh + new Vector3(0, 1.28f, 0), new Vector3(0.42f, 0.06f, 0.32f), H("#6E7F9A") * 1.08f);
            mb.Box(mh + new Vector3(0.14f, 1.33f, 0.06f), new Vector3(0.06f, 0.12f, 0.06f), H("#B5654A"));
        }

        /// <summary>After a room is furnished: a doormat inside the door (shops have one in their rugs), the pieces
        /// settled, and the back windows put where they can be seen.</summary>
        static List<string> FinishRoom(Transform roomRoot, Room r, string key)
        {
            if (!roomRoot.Find("Rugs") && !roomRoot.Cast<Transform>().Any(t => t.name == "Door mat" && !Released(t)))
            {
                var mat = new MB();
                mat.Box(new Vector3(r.doorX, 0.006f, r.hd - 0.6f), new Vector3(1.3f, 0.012f, 0.8f), H("#9C7148"));
                mat.Box(new Vector3(r.doorX, 0.009f, r.hd - 0.6f), new Vector3(1.1f, 0.012f, 0.6f), Color.Lerp(H(Palette.TryGetValue(key, out var pal) ? pal.lower : "#9C7148"), Color.white, 0.35f));
                Emit(mat, "Door mat", roomRoot, r.frame, null, false);
            }
            var log = Settle(roomRoot, r);
            log.AddRange(BackWindows(roomRoot, r, key));
            log.AddRange(SolidFittings(roomRoot, r));
            return log;
        }

        // ------------------------------------------------------------ nothing you can walk through
        const string FittingCollider = "Fitting collider";

        /// <summary>Spots (room frame, 0.1 m cells) where a furnishing stands at body height (0.15–1.75 m), at least
        /// 0.15 m out from the walls, with no collider there: the player walks through it as if it were a ghost.
        /// Each cell keeps the height of the tallest geometry in it.</summary>
        internal static Dictionary<Vector2Int, float> GhostCells(Transform roomRoot, Room r)
        {
            Physics.SyncTransforms();
            var tops = new Dictionary<Vector2Int, float>(); var body = new HashSet<Vector2Int>();
            foreach (var m in LocalMeshes(roomRoot, r))
            {
                var n = m.filter.name;
                if (n == "Shell" || n == "Windows" || n == "Window light" || n == "Rugs" || n == "Door mat") continue;
                if (m.b.max.y < 0.15f || m.b.min.y > 1.75f) continue;
                void Add(Vector3 p)
                {
                    if (p.y > 2.4f || Mathf.Abs(p.x) > r.hw - 0.15f || Mathf.Abs(p.z) > r.hd - 0.15f) return;
                    var c = new Vector2Int(Mathf.FloorToInt(p.x / 0.1f), Mathf.FloorToInt(p.z / 0.1f));
                    tops[c] = tops.TryGetValue(c, out var y) ? Mathf.Max(y, p.y) : p.y;
                    if (p.y >= 0.15f && p.y <= 1.75f) body.Add(c);
                }
                foreach (var p in m.v) Add(p);
                for (int i = 0; i < m.t.Length; i += 3) Add((m.v[m.t[i]] + m.v[m.t[i + 1]] + m.v[m.t[i + 2]]) / 3);
            }
            var ghosts = new Dictionary<Vector2Int, float>();
            foreach (var kv in tops.Where(t => body.Contains(t.Key)))
            {
                var centre = r.frame.MultiplyPoint3x4(new Vector3((kv.Key.x + 0.5f) * 0.1f, 0.95f, (kv.Key.y + 0.5f) * 0.1f));
                bool covered = Physics.OverlapBox(centre, new Vector3(0.05f, 0.8f, 0.05f), r.frame.rotation, ~0, QueryTriggerInteraction.Ignore)
                    .Any(c => c.enabled && !c.isTrigger && c.transform.IsChildOf(roomRoot));
                if (!covered) ghosts[kv.Key] = kv.Value;
            }
            return ghosts;
        }

        /// <summary>The ghost cells grouped into pieces (touching cells), each as a box in the room frame from the floor
        /// to the top of what stands there.</summary>
        internal static List<Bounds> GhostPieces(Dictionary<Vector2Int, float> ghosts)
        {
            var pieces = new List<Bounds>(); var seen = new HashSet<Vector2Int>();
            foreach (var start in ghosts.Keys.OrderBy(c => c.x).ThenBy(c => c.y))
            {
                if (!seen.Add(start)) continue;
                var queue = new Queue<Vector2Int>(); queue.Enqueue(start);
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, top = 0;
                while (queue.Count > 0)
                {
                    var c = queue.Dequeue();
                    x0 = Mathf.Min(x0, c.x * 0.1f); x1 = Mathf.Max(x1, (c.x + 1) * 0.1f); z0 = Mathf.Min(z0, c.y * 0.1f); z1 = Mathf.Max(z1, (c.y + 1) * 0.1f);
                    top = Mathf.Max(top, ghosts[c]);
                    for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                        {
                            var nb = new Vector2Int(c.x + dx, c.y + dz);
                            if (ghosts.ContainsKey(nb) && seen.Add(nb)) queue.Enqueue(nb);
                        }
                }
                top = Mathf.Min(top, 2.4f);
                pieces.Add(new Bounds(new Vector3((x0 + x1) / 2, top / 2, (z0 + z1) / 2), new Vector3(x1 - x0, top, z1 - z0)));
            }
            return pieces;
        }

        /// <summary>Give every furnishing without a collider a box that fits it (baskets, a dress form, stools,
        /// mannequins, a globe, cabinets and shelves on the back wall, balloon weights...).  Idempotent.</summary>
        static List<string> SolidFittings(Transform roomRoot, Room r)
        {
            Release(roomRoot.Cast<Transform>().Where(t => t.name == FittingCollider).ToList());
            var pieces = GhostPieces(GhostCells(roomRoot, r));
            foreach (var b in pieces) Wall(roomRoot, r.frame, b.center, b.size, FittingCollider);
            Physics.SyncTransforms();
            return pieces.Select(b => "solid now: " + b.size.ToString("F2") + " at " + b.center.ToString("F2")).ToList();
        }

        // ------------------------------------------------------------ measuring a room's meshes in its own frame
        internal sealed class LocalMesh { public MeshFilter filter; public Vector3[] v; public int[] t; public Bounds b; }

        static bool Character(Transform t) => t.GetComponentInParent<SidExtra>(true) || t.GetComponentInParent<SidCharacter>(true);

        /// <summary>Every mesh in the room (characters left out) with its vertices in the room frame.</summary>
        internal static List<LocalMesh> LocalMeshes(Transform roomRoot, Room r)
        {
            var inv = r.frame.inverse; var list = new List<LocalMesh>();
            foreach (var mf in roomRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh; if (!mesh || Character(mf.transform)) continue;
                var m = inv * mf.transform.localToWorldMatrix;
                var v = mesh.vertices; for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
                if (v.Length == 0) continue;
                var b = new Bounds(v[0], Vector3.zero); foreach (var p in v) b.Encapsulate(p);
                list.Add(new LocalMesh { filter = mf, v = v, t = mesh.triangles, b = b });
            }
            return list;
        }

        internal static bool Extents(IEnumerable<LocalMesh> meshes, out Bounds b)
        {
            b = default; bool any = false;
            foreach (var m in meshes) { if (!any) { b = m.b; any = true; } else b.Encapsulate(m.b); }
            return any;
        }

        /// <summary>The upward-facing surface of these meshes at (x, z), between lo and hi, nearest the height near
        /// (a table top rather than the candle in its middle or the shelf under it).</summary>
        internal static float? SurfaceAt(IEnumerable<LocalMesh> meshes, float x, float z, float lo, float hi, float near)
        {
            float? best = null;
            foreach (var m in meshes)
            {
                if (x < m.b.min.x || x > m.b.max.x || z < m.b.min.z || z > m.b.max.z || m.b.max.y < lo || m.b.min.y > hi) continue;
                for (int i = 0; i < m.t.Length; i += 3)
                {
                    Vector3 a = m.v[m.t[i]], c = m.v[m.t[i + 1]], d = m.v[m.t[i + 2]];
                    var n = Vector3.Cross(c - a, d - a); if (n.sqrMagnitude < 1e-12f) continue;
                    if (Mathf.Abs(n.normalized.y) < 0.7f) continue;
                    // barycentric in the ground plane
                    float den = (c.z - d.z) * (a.x - d.x) + (d.x - c.x) * (a.z - d.z); if (Mathf.Abs(den) < 1e-9f) continue;
                    float w1 = ((c.z - d.z) * (x - d.x) + (d.x - c.x) * (z - d.z)) / den, w2 = ((d.z - a.z) * (x - d.x) + (a.x - d.x) * (z - d.z)) / den, w3 = 1 - w1 - w2;
                    if (w1 < -1e-4f || w2 < -1e-4f || w3 < -1e-4f) continue;
                    float y = w1 * a.y + w2 * c.y + w3 * d.y;
                    if (y >= lo && y <= hi && (!best.HasValue || Mathf.Abs(y - near) < Mathf.Abs(best.Value - near))) best = y;
                }
            }
            return best;
        }

        /// <summary>Furnishings placed in a room (the prop models Put stands there), characters left out.</summary>
        internal static IEnumerable<Transform> RoomPieces(Transform roomRoot) => roomRoot.Cast<Transform>()
            .Where(t => PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject) && !Character(t));
        internal static bool WallHung(Transform t) => t.name.Contains("wall_");

        /// <summary>Pictures to eye level, decor onto the surface below it, floor pieces inside the walls, and each
        /// piece's box collider fitted to its model as it is turned (Put measures the world box it was placed with,
        /// which grows when the room is turned and stays that size when the piece is turned later).  Idempotent.</summary>
        static List<string> Settle(Transform roomRoot, Room r)
        {
            var log = new List<string>(); const float margin = 0.03f;
            var meshes = LocalMeshes(roomRoot, r);
            int fitted = 0;
            foreach (var piece in RoomPieces(roomRoot).ToList())
            {
                var box = piece.GetComponent<BoxCollider>();
                if (box && FitBox(piece, box)) fitted++;
                var own = meshes.Where(m => m.filter.transform.IsChildOf(piece)).ToList();
                if (!Extents(own, out var b)) continue;
                var shift = Vector3.zero;
                if (WallHung(piece))
                {
                    if (b.center.y < 1.4f || b.center.y > 2.1f) shift.y = 1.75f - b.center.y;
                }
                else if (b.min.y > margin)
                {
                    var top = SurfaceAt(meshes.Where(m => !own.Contains(m)), b.center.x, b.center.z, b.min.y - 0.4f, b.min.y + 0.4f, b.min.y);
                    if (top.HasValue && Mathf.Abs(top.Value - b.min.y) > 0.004f) shift.y = top.Value - b.min.y;
                }
                else
                {
                    if (b.max.x > r.hw - margin) shift.x = r.hw - margin - b.max.x; else if (b.min.x < -r.hw + margin) shift.x = -r.hw + margin - b.min.x;
                    if (b.max.z > r.hd - margin) shift.z = r.hd - margin - b.max.z; else if (b.min.z < -r.hd + margin) shift.z = -r.hd + margin - b.min.z;
                }
                if (shift == Vector3.zero) continue;
                piece.position += r.frame.MultiplyVector(shift);
                foreach (var m in own) { for (int i = 0; i < m.v.Length; i++) m.v[i] += shift; m.b.center += shift; }
                log.Add("settled " + piece.name + " by " + shift.ToString("F2"));
            }
            if (fitted > 0) log.Add("fitted " + fitted + " colliders to their models");
            return log;
        }

        static bool FitBox(Transform piece, BoxCollider box)
        {
            bool any = false; var b = new Bounds();
            var inv = piece.worldToLocalMatrix;
            foreach (var mf in piece.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue;
                var m = inv * mf.transform.localToWorldMatrix;
                foreach (var v in mf.sharedMesh.vertices) { var p = m.MultiplyPoint3x4(v); if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p); }
            }
            if (!any || ((box.center - b.center).magnitude < 0.01f && (box.size - b.size).magnitude < 0.01f)) return false;
            box.center = b.center; box.size = b.size;
            return true;
        }

        // ------------------------------------------------------------ back windows
        /// <summary>Spans of the back wall (room x) where something stands in front of the window band (1.15–2.75 m up,
        /// within 0.95 m of the wall).  Windows themselves, the shell, lamps and rugs don't count.</summary>
        internal static List<(float x0, float x1)> BackWallBlocked(List<LocalMesh> meshes, Room r)
        {
            var xs = new List<float>();
            foreach (var m in meshes)
            {
                var n = m.filter.name;
                if (n == "Shell" || n == "Windows" || n == "Window light" || n == "Pendants" || n == "Pendant bulbs" || n == "Rugs" || n == "Door mat") continue;
                if (m.b.min.z > -r.hd + 0.95f || m.b.min.y > 2.75f || m.b.max.y < 1.15f) continue;
                foreach (var p in m.v) if (p.z < -r.hd + 0.95f && p.y > 1.15f && p.y < 2.75f && Mathf.Abs(p.x) < r.hw) xs.Add(p.x);
            }
            xs.Sort();
            var spans = new List<(float, float)>();
            for (int i = 0; i < xs.Count;)
            {
                int j = i; while (j + 1 < xs.Count && xs[j + 1] - xs[j] < 0.12f) j++;
                spans.Add((xs[i] - 0.06f, xs[j] + 0.06f)); i = j + 1;
            }
            return spans;
        }

        /// <summary>Framed windows with a soft daylight panel on the back wall: one, or two in a wide room, each at its
        /// usual place or the nearest stretch of wall with nothing in front of it (none if there is no such stretch).</summary>
        static List<string> BackWindows(Transform roomRoot, Room r, string key)
        {
            var earlier = roomRoot.Cast<Transform>().Where(t => t.name == "Windows" || t.name == "Window light").ToList();
            Release(earlier.Where(t => emitDir != GenDir));
            foreach (var old in earlier.Where(t => !Released(t))) Object.DestroyImmediate(old.gameObject);      // the build's own (in the shell before)
            var blocked = BackWallBlocked(LocalMeshes(roomRoot, r), r);
            const float half = 0.73f;           // the sill is 1.45 wide
            var placed = new List<float>();
            bool Fits(float c) => c - half >= -r.hw + 0.25f && c + half <= r.hw - 0.25f
                && blocked.All(s => c + half + 0.05f < s.x0 || c - half - 0.05f > s.x1) && placed.All(q => Mathf.Abs(q - c) >= 2 * half + 0.3f);
            foreach (var want in r.hw > 3.6f ? new[] { -r.hw * 0.5f, r.hw * 0.5f } : new[] { 0f })
                for (float d = 0; d <= 2 * r.hw; d += 0.05f)
                {
                    if (Fits(want - d)) { placed.Add(want - d); break; }
                    if (Fits(want + d)) { placed.Add(want + d); break; }
                }
            var pal = Palette.TryGetValue(key, out var pp) ? pp : Palette["lobby"]; Color trim = H(pal.trim);
            var frames = new MB(); var day = new MB(); float hd = r.hd;
            foreach (var x in placed)
            {
                frames.Box(new Vector3(x, 1.95f, -hd + 0.05f), new Vector3(1.3f, 1.35f, 0.06f), trim);
                frames.Box(new Vector3(x, 1.95f, -hd + 0.085f), new Vector3(0.05f, 1.2f, 0.03f), trim);
                frames.Box(new Vector3(x, 1.95f, -hd + 0.085f), new Vector3(1.15f, 0.05f, 0.03f), trim);
                frames.Box(new Vector3(x, 1.25f, -hd + 0.12f), new Vector3(1.45f, 0.06f, 0.18f), trim);
                // the daylight panel sits just in front of the frame's face (on it, the two fought)
                day.Box(new Vector3(x, 1.95f, -hd + 0.088f), new Vector3(1.16f, 1.2f, 0.01f), Color.white);
            }
            Emit(frames, "Windows", roomRoot, r.frame);
            Emit(day, "Window light", roomRoot, r.frame, sky, false);
            return new List<string> { "back windows at x " + (placed.Count == 0 ? "none (the wall is furnished)" : string.Join(", ", placed.Select(x => x.ToString("F2")))) + "; blocked " + string.Join(" ", blocked.Select(s => "[" + s.x0.ToString("F2") + ", " + s.x1.ToString("F2") + "]")) };
        }

        // ------------------------------------------------------------ the in-place pass over the saved scene
        [MenuItem("Sidney Harbor/Polish rooms behind doors")]
        public static void PolishInteriors()
        {
            RunInteriorPolish();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        internal static void RunInteriorPolish()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
            var log = new List<string>();
            // the pass's own meshes (windows, mats, the model roof) are refilled where they are; leftovers go at the end
            Directory.CreateDirectory(InteriorDir); AssetDatabase.Refresh();
            toy = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Town/Generated/M_InteriorToy.mat");
            sky = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Town/Generated/M_WindowDaylight.mat");
            if (!toy || !sky) throw new InvalidOperationException("interior materials missing: build the town first");
            meshCount = 0; emitDir = InteriorDir;
            int rooms = 0;
            try
            {
                foreach (var room in Object.FindObjectsByType<SidRoom>(FindObjectsInactive.Include).OrderBy(x => x.GetComponentInParent<SidStore>(true) ? x.GetComponentInParent<SidStore>(true).id : x.name, StringComparer.Ordinal))
                {
                    if (room.GetComponentInChildren<SidInteriorLayout>(true)) continue;        // houses: their own template and audits
                    var shell = room.transform.Find("Shell"); var store = room.GetComponentInParent<SidStore>(true);
                    if (!shell || !store) continue;
                    var exit = room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Door && i.target == store.outside);
                    if (!exit) { log.Add("SKIP " + store.label + ": no way out to the street"); continue; }
                    var probe = RoomFromShell(shell, 0);
                    var r = RoomFromShell(shell, probe.frame.inverse.MultiplyPoint3x4(exit.transform.position).x);
                    string key = store.kind == SidStore.Kind.Apartment ? "lobby" : store.id;
                    log.Add("== " + store.label + " (" + key + ") " + (2 * r.hw).ToString("F1") + " x " + (2 * r.hd).ToString("F1") + ", door at x " + r.doorX.ToString("F2"));
                    Release(room.transform.Cast<Transform>().Where(t => t.name == "Door mat" || t.name == "Model house roof" || t.name == FittingCollider).ToList());
                    // the door wall gets its chair rail and skirting; the windows leave the shell (BackWindows puts them back)
                    Overwrite(shell.GetComponent<MeshFilter>(), ShellMesh(r, key, false));
                    Transform Local(Transform t, Vector3 at, float yaw) { t.SetPositionAndRotation(r.L(at.x, at.y, at.z), Quaternion.Euler(0, r.Yaw(yaw), 0)); log.Add("moved " + t.name + " to " + at.ToString("F2")); return t; }
                    var pieces = RoomPieces(room.transform).ToList();
                    Vector3 Lp(Transform t) => r.frame.inverse.MultiplyPoint3x4(t.position);
                    if (key == "lobby")
                        foreach (var plant in pieces.Where(t => t.name == "furn_plant_tall"))
                            Local(plant, new Vector3(Mathf.Sign(Lp(plant).x) * (r.hw - PlantInset), 0, r.hd - PlantInset), 0);
                    if (key == "flowers")
                    {
                        // the tall plant stood in the entrance; the hanging plants (all of the fittings above 2 m) hung in the lamps
                        foreach (var plant in pieces.Where(t => t.name == "furn_plant_tall"))
                            Local(plant, new Vector3(CornerPlant(r).x, 0, CornerPlant(r).y), 0);
                        var fittings = room.transform.Find("Fittings");
                        if (fittings) log.Add("hanging plants moved over the stands: " + Shift(fittings.GetComponent<MeshFilter>(), p => p.y > 2.0f && Mathf.Abs(Mathf.Abs(p.x) - r.hw * 0.5f) < 0.5f,
                            p => new Vector3(Mathf.Sign(p.x) * (HangingPlantX(r) - r.hw * 0.5f), 0, 0)) + " vertices");
                    }
                    if (key == "chinese")
                        foreach (var lamp in room.transform.Cast<Transform>().Where(t => t.name == "Pendants" || t.name == "Pendant bulbs").ToList())
                        { log.Add("removed " + lamp.name + " (the lanterns hang there)"); Object.DestroyImmediate(lamp.gameObject); }
                    if (key == "cafe" || key == "books")
                        foreach (var plant in pieces.Where(t => t.name == "furn_plant_tall" && Lp(t).z > 0))
                            Local(plant, new Vector3(CornerPlant(r).x, 0, CornerPlant(r).y), 0);
                    if (key == "furniture")
                    {
                        // the dining table has its own posy and the nightstand its own flowers and book: the extra vase
                        // and lamp stood in them
                        foreach (var extra in pieces.Where(t => t.name == "furn_vase_flowers" || t.name == "furn_table_lamp").ToList())
                        { log.Add("removed " + extra.name + " (its table already has its own)"); Object.DestroyImmediate(extra.gameObject); }
                    }
                    if (key == "realestate")
                    {
                        var sofa = pieces.FirstOrDefault(t => t.name == "furn_sofa_navy");
                        if (sofa) Local(sofa, RealtySofa(r).at, RealtySofa(r).yaw);
                        var listings = room.transform.Find("Listings");
                        if (listings) { Overwrite(listings.GetComponent<MeshFilter>(), Listings(r)); log.Add("listing pictures turned to face the room"); }
                        var fittings = room.transform.Find("Fittings");
                        var mh = new Vector3(0, 0, -0.9f);
                        if (fittings) log.Add("model house: removed " + Cut(fittings.GetComponent<MeshFilter>(), new Bounds(mh + new Vector3(0, 1.28f, 0), new Vector3(0.57f, 0.08f, 0.47f))) + " floating roof triangles");
                        var roof = new MB(); ModelHouseRoof(roof, mh); Emit(roof, "Model house roof", room.transform, r.frame);
                    }
                    log.AddRange(FinishRoom(room.transform, r, key));
                    DropUnreused();
                    rooms++;
                }
            }
            finally { emitDir = GenDir; reusable.Clear(); }
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            // the rooms' old daylight panels now belong to nothing (the shop-window strips at street level still do)
            var used = new HashSet<string>(AssetDatabase.GetDependencies(scene.path, true));
            int removed = 0;
            foreach (var path in AssetDatabase.FindAssets("t:Mesh", new[] { GenDir }).Select(AssetDatabase.GUIDToAssetPath).Where(p => p.EndsWith("_Windowlight.asset") && !used.Contains(p)).ToList())
                if (AssetDatabase.DeleteAsset(path)) removed++;
            foreach (var path in AssetDatabase.FindAssets("t:Mesh", new[] { InteriorDir }).Select(AssetDatabase.GUIDToAssetPath).Where(p => !used.Contains(p)).ToList())
                AssetDatabase.DeleteAsset(path);
            log.Insert(0, "rooms polished: " + rooms + "; unused room window meshes removed: " + removed);
            Directory.CreateDirectory("Reports/Sidney/InteriorPolish");
            File.WriteAllLines("Reports/Sidney/InteriorPolish/apply.txt", log);
            Debug.Log("SIDNEY_INTERIOR_POLISH " + rooms + " rooms");
        }

        /// <summary>Replace a generated mesh's contents where it is saved, so every reference to it stays as it was.</summary>
        static void Overwrite(MeshFilter mf, MB mb)
        {
            var fresh = mb.Build(mf.sharedMesh.name);
            if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(mf.sharedMesh))) { mf.sharedMesh = fresh; return; }
            EditorUtility.CopySerialized(fresh, mf.sharedMesh); EditorUtility.SetDirty(mf.sharedMesh);
            Object.DestroyImmediate(fresh);
        }

        /// <summary>Move the vertices of a saved generated mesh that match, each by its own offset.</summary>
        static int Shift(MeshFilter mf, Func<Vector3, bool> which, Func<Vector3, Vector3> by)
        {
            var mesh = mf.sharedMesh; var v = mesh.vertices; int moved = 0;
            for (int i = 0; i < v.Length; i++) if (which(v[i])) { v[i] += by(v[i]); moved++; }
            if (moved == 0) return 0;
            mesh.vertices = v; mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
            return moved;
        }

        /// <summary>Remove the triangles lying wholly inside a box (mesh space) from a saved generated mesh.</summary>
        static int Cut(MeshFilter mf, Bounds box)
        {
            var mesh = mf.sharedMesh; var v = mesh.vertices; var t = mesh.triangles; var keep = new List<int>(t.Length);
            for (int i = 0; i < t.Length; i += 3)
            {
                if (box.Contains(v[t[i]]) && box.Contains(v[t[i + 1]]) && box.Contains(v[t[i + 2]])) continue;
                keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]);
            }
            if (keep.Count == t.Length) return 0;
            mesh.SetTriangles(keep, 0); EditorUtility.SetDirty(mesh);
            return (t.Length - keep.Count) / 3;
        }
    }

    /// <summary>Measures every room behind a door (shops, the three closed shops, apartment lobbies, house interiors)
    /// with the player's standing capsule: the way in and out, whether every counter, lift and seat can be reached from
    /// the arrival spot, whether the furnishings stand on the floor, inside the walls and clear of each other, and
    /// whether anything stands in front of a window.  Writes Reports/Sidney/InteriorPolish/inspect.txt.</summary>
    public static class SidneyInteriorPolish
    {
        const string Scene = "Assets/Sidney/Scenes/Sidney.unity";
        const string Reports = "Reports/Sidney/InteriorPolish";
        // SidneyGameBuilder's player: CharacterController height 1.7, radius 0.3, centre 0.87, step 0.35
        const float Radius = 0.3f, Height = 1.7f, Centre = 0.87f, Step = 0.35f, Cell = 0.2f;

        static string V(Vector3 p) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:F2}, {1:F2}, {2:F2})", p.x, p.y, p.z);
        static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;

        public static void Inspect() => Inspect("inspect.txt", false);
        /// <summary>The pass, then the audit; fails the batch run if any problem remains.</summary>
        public static void ApplyAndValidate() { SidneyPolish.RunInteriorPolish(); Inspect("validation.txt", true); }

        static void Inspect(string file, bool strict)
        {
            EditorSceneManager.OpenScene(Scene);
            Directory.CreateDirectory(Reports);
            var lines = Audit(out int problems);
            File.WriteAllLines(Reports + "/" + file, lines);
            Debug.Log("SIDNEY_INTERIORS " + file + " problems=" + problems);
            if (Application.isBatchMode) EditorApplication.Exit(strict && problems > 0 ? 1 : 0);
        }

        /// <summary>Two views of every shop room and two lobbies (all lobbies share one plan): from the door looking in,
        /// and from the back looking at the door.  Needs graphics (run_unity_on_d.ps1 -Graphics).</summary>
        public static void ShotsBefore() => Shots("before");
        public static void ShotsAfter() => Shots("after");
        static void Shots(string folder)
        {
            EditorSceneManager.OpenScene(Scene);
            var cam = Camera.main ? Camera.main : Object.FindAnyObjectByType<Camera>();
            SidneyLook.Setup(cam); cam.nearClipPlane = 0.2f;
            Directory.CreateDirectory(Reports + "/" + folder);
            var spaces = Spaces().Where(sp => !sp.house).ToList();
            foreach (var sp in spaces) sp.room.gameObject.SetActive(false);
            int lobbies = 0;
            foreach (var sp in spaces)
            {
                bool lobby = sp.room.GetComponentInParent<SidStore>(true) is SidStore st && st.kind == SidStore.Kind.Apartment;
                if (lobby && lobbies++ >= 2) continue;
                sp.room.gameObject.SetActive(true);
                float doorX = sp.street ? sp.Local(sp.street.transform.position).x : 0;
                Vector3 W(float x, float y, float z) => sp.frame.TransformPoint(new Vector3(x, y, z));
                SidneyLook.SetTime(14, W(0, 1.6f, 0));
                SidneyDayCycle.Apply(14, RenderSettings.sun, new SidneyDayCycle.Sky { interior = 1 });
                string name = new string(sp.name.Where(char.IsLetterOrDigit).ToArray());
                SidneyPipelineTest.Shot(cam, W(doorX * 0.6f, 1.75f, sp.hd - 0.5f), W(0, 1.0f, -sp.hd), "InteriorPolish/" + folder + "/" + name + "_in.png", 72, 1280, 720);
                SidneyPipelineTest.Shot(cam, W(-doorX * 0.5f, 1.75f, -sp.hd + 1.2f), W(doorX, 1.1f, sp.hd), "InteriorPolish/" + folder + "/" + name + "_door.png", 72, 1280, 720);
                // close-ups of the pieces this pass moves or settles
                foreach (var piece in SidneyPolish.RoomPieces(sp.room.transform).Where(t => t.name == "furn_nightstand" || t.name == "furn_dining_table" || t.name == "furn_sofa_navy" || t.name == "furn_clock").GroupBy(t => t.name).Select(g => g.First()))
                {
                    var at = sp.Local(piece.position); var toward = new Vector3(-at.x, 0, -at.z).normalized;
                    SidneyPipelineTest.Shot(cam, W(at.x + toward.x * 2.2f, 1.55f, at.z + toward.z * 2.2f), W(at.x, 0.75f, at.z), "InteriorPolish/" + folder + "/" + name + "_" + piece.name + ".png", 60, 1280, 720);
                }
                sp.room.gameObject.SetActive(false);
            }
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>One room behind a door and what leads into and out of it.</summary>
        sealed class Space
        {
            public SidRoom room; public string name;
            public Transform frame;                 // floor centre, +z towards the door
            public float hw, hd, height;            // inner half width / half depth / ceiling
            public bool house;
            public SidInteractable street;          // the way back out to the pavement
            public List<SidInteractable> entries = new List<SidInteractable>(), exits = new List<SidInteractable>(), services = new List<SidInteractable>(), seats = new List<SidInteractable>();
            public Vector3 Local(Vector3 world) => frame.InverseTransformPoint(world);
        }

        static List<Space> Spaces()
        {
            var all = Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include);
            var spaces = new List<Space>();
            foreach (var room in Object.FindObjectsByType<SidRoom>(FindObjectsInactive.Include).OrderBy(r => PathOf(r.transform)))
            {
                var s = new Space { room = room };
                var layout = room.GetComponentInChildren<SidInteriorLayout>(true);
                if (layout)
                {
                    s.house = true; s.frame = layout.transform; s.hw = layout.size.x / 2; s.hd = layout.size.y / 2; s.height = layout.ceiling;
                    s.name = room.name;
                }
                else
                {
                    var shell = room.transform.Cast<Transform>().FirstOrDefault(t => t.name == "Shell" && t.GetComponent<MeshFilter>());
                    if (!shell) continue;
                    var b = shell.GetComponent<MeshFilter>().sharedMesh.bounds;
                    s.frame = shell; s.hw = b.extents.x - 0.12f; s.hd = b.extents.z - 0.12f; s.height = b.max.y - 0.12f;
                    var store = room.GetComponentInParent<SidStore>(true);
                    s.name = store ? store.label : room.transform.parent ? room.transform.parent.name : room.name;
                }
                foreach (var it in all)
                {
                    if (it.kind == SidKind.Door && it.target && SidRoom.Of(it.target) == room && SidRoom.Of(it.transform) != room) s.entries.Add(it);
                    if (SidRoom.Of(it.transform) != room) continue;
                    if (it.kind == SidKind.Door) { if (!it.target || SidRoom.Of(it.target) != room) s.exits.Add(it); }
                    else if (it.kind == SidKind.Seat) s.seats.Add(it);
                    else s.services.Add(it);
                }
                var owner = room.GetComponentInParent<SidStore>(true);
                s.street = s.exits.FirstOrDefault(x => owner && x.target == owner.outside) ?? s.exits.FirstOrDefault(x => x.target && !SidRoom.Of(x.target));
                spaces.Add(s);
            }
            return spaces;
        }

        static bool Solid(Collider c) => c && !c.isTrigger && c.enabled && c.gameObject.activeInHierarchy;

        static bool Clear(Vector3 feet)
        {
            var bottom = feet + Vector3.up * (Centre - Height / 2 + Radius + 0.04f);
            var top = feet + Vector3.up * (Centre + Height / 2 - Radius);
            return !Physics.OverlapCapsule(bottom, top, Radius, ~0, QueryTriggerInteraction.Ignore).Any(Solid);
        }

        static bool Floor(Vector3 near, float floorY, out Vector3 feet)
        {
            feet = near; float nearest = float.MaxValue; bool found = false;
            foreach (var hit in Physics.RaycastAll(new Vector3(near.x, floorY + 0.3f, near.z), Vector3.down, 0.65f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!Solid(hit.collider) || hit.normal.y < 0.85f || hit.distance >= nearest) continue;
                nearest = hit.distance; feet = hit.point + Vector3.up * 0.025f; found = true;
            }
            return found && Clear(feet);
        }

        /// <summary>Within reach of an interactable the way SidPlayer.FindTarget measures it (height counts half).</summary>
        static bool InReach(Vector3 feet, SidInteractable it)
        {
            var d = it.transform.position - feet; d.y *= 0.5f; return d.magnitude <= it.radius;
        }

        /// <summary>The floor the player can stand on in a room, flooded from the arrival spot with the full capsule.</summary>
        sealed class Flood
        {
            public int nx, nz; public float x0, z0;
            public bool[] free, seen; public Vector3[] feet;
            public IEnumerable<int> Reached => Enumerable.Range(0, seen.Length).Where(i => seen[i]);
            public IEnumerable<int> Sealed => Enumerable.Range(0, free.Length).Where(i => free[i] && !seen[i]);
        }

        static Flood FloodFrom(Space s, Vector3 start)
        {
            float floorY = s.frame.position.y;
            var f = new Flood { x0 = -s.hw, z0 = -s.hd };
            f.nx = Mathf.CeilToInt(2 * s.hw / Cell); f.nz = Mathf.CeilToInt(2 * s.hd / Cell);
            f.free = new bool[f.nx * f.nz]; f.seen = new bool[f.free.Length]; f.feet = new Vector3[f.free.Length];
            int first = -1; float best = float.MaxValue;
            for (int z = 0; z < f.nz; z++)
                for (int x = 0; x < f.nx; x++)
                {
                    int i = z * f.nx + x;
                    var at = s.frame.TransformPoint(new Vector3(f.x0 + (x + 0.5f) * Cell, 0, f.z0 + (z + 0.5f) * Cell));
                    f.free[i] = Floor(at, floorY, out f.feet[i]);
                    float d = Vector3.ProjectOnPlane(at - start, Vector3.up).sqrMagnitude;
                    if (f.free[i] && d < best) { best = d; first = i; }
                }
            if (first < 0 || best > 0.5f) return f;
            var queue = new Queue<int>(); queue.Enqueue(first); f.seen[first] = true;
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % f.nx, z = i / f.nx;
                foreach (int j in new[] { x > 0 ? i - 1 : -1, x + 1 < f.nx ? i + 1 : -1, z > 0 ? i - f.nx : -1, z + 1 < f.nz ? i + f.nx : -1 })
                {
                    if (j < 0 || !f.free[j] || f.seen[j] || Mathf.Abs(f.feet[j].y - f.feet[i].y) > Step) continue;
                    f.seen[j] = true; queue.Enqueue(j);
                }
            }
            return f;
        }

        static List<string> Audit(out int problems)
        {
            var lines = new List<string>(); int bad = 0;
            void Fail(string text) { bad++; lines.Add("FAIL " + text); }
            void Info(string text) => lines.Add("INFO " + text);
            var previous = new Dictionary<SidRoom, bool>();
            var spaces = Spaces();
            // measure one room at a time: the others stay as they are saved
            foreach (var s in spaces) { previous[s.room] = s.room.gameObject.activeSelf; s.room.gameObject.SetActive(false); }
            foreach (var s in spaces)
            {
                s.room.gameObject.SetActive(true); Physics.SyncTransforms();
                lines.Add("");
                lines.Add("== " + s.name + (s.house ? " (house)" : "") + " at " + V(s.frame.position) + " inner " + (2 * s.hw).ToString("F1") + " x " + (2 * s.hd).ToString("F1") + " x " + s.height.ToString("F1"));
                if (s.entries.Count == 0 && !s.house) Fail(s.name + ": no door leads in");
                if (s.exits.Count == 0) Fail(s.name + ": no way out");
                foreach (var e in s.entries)
                {
                    var arrive = e.target;
                    var local = s.Local(arrive.position);
                    bool on = Floor(arrive.position, s.frame.position.y, out var feet);
                    if (!on) Fail(s.name + ": arrival spot " + V(local) + " has no clear standing floor");
                    // face into the room, and no door prompt in front of you the moment you arrive
                    var facing = Vector3.ProjectOnPlane(arrive.forward, Vector3.up).normalized;
                    if (!s.house && Physics.Raycast(feet + Vector3.up * 1.2f, facing, out var ahead, 1.0f, ~0, QueryTriggerInteraction.Ignore))
                        Fail(s.name + ": you arrive at " + V(local) + " facing " + ahead.collider.name + " " + ahead.distance.ToString("F2") + " m ahead");
                    foreach (var x in s.exits.Where(x => InReach(feet, x)))
                    {
                        var to = Vector3.ProjectOnPlane(x.transform.position - feet, Vector3.up);
                        if (to.magnitude <= 0.8f || Vector3.Dot(facing, to.normalized) >= -0.2f) Fail(s.name + ": '" + x.verb + "' is offered the moment you arrive at " + V(local));
                    }
                }
                if (s.house) { lines.Add("  (furnished at runtime: SidInteriorNavigationAudit floods it)"); s.room.gameObject.SetActive(false); continue; }
                var entry = s.entries.FirstOrDefault(e => e.target && s.street && Vector3.Distance(e.target.position, s.street.transform.position) < 6) ?? s.entries.FirstOrDefault();
                var start = entry ? entry.target.position : s.frame.position;
                var flood = FloodFrom(s, start);
                int free = flood.free.Count(v => v), reached = flood.seen.Count(v => v);
                Info(s.name + ": standing floor " + (free * Cell * Cell).ToString("F1") + " m2, reached from the door " + (reached * Cell * Cell).ToString("F1") + " m2");
                var sealedOff = flood.Sealed.ToList();
                if (sealedOff.Count > 2) Fail(s.name + ": " + sealedOff.Count + " standing cells cut off from the door, e.g." + string.Concat(sealedOff.Take(6).Select(i => " " + V(s.Local(flood.feet[i])))));
                foreach (var x in s.exits)
                {
                    if (!flood.Reached.Any(i => InReach(flood.feet[i], x))) Fail(s.name + ": cannot reach '" + x.verb + " · " + x.label + "' at " + V(s.Local(x.transform.position)));
                    var lx = s.Local(x.transform.position);
                    if (x == s.street && lx.z < s.hd - 0.8f) Fail(s.name + ": the way out " + V(lx) + " is not at the door in the front wall");
                }
                foreach (var it in s.services)
                    if (!flood.Reached.Any(i => InReach(flood.feet[i], it))) Fail(s.name + ": cannot reach the " + it.kind + " '" + it.label + "' at " + V(s.Local(it.transform.position)));
                foreach (var it in s.seats.Where(t => !t.occupied))
                    if (!flood.Reached.Any(i => InReach(flood.feet[i], it))) Fail(s.name + ": cannot reach the " + it.label + " at " + V(s.Local(it.transform.position)));
                // the door you came in by: the strip in front of it must be open floor all the way to the arrival spot
                if (entry && s.street)
                {
                    var lx = s.Local(s.street.transform.position);
                    for (float z = s.hd - 0.45f; z > s.Local(entry.target.position).z; z -= 0.2f)
                        if (!Floor(s.frame.TransformPoint(new Vector3(lx.x, 0, z)), s.frame.position.y, out _)) { Fail(s.name + ": the entrance aisle is blocked at " + V(new Vector3(lx.x, 0, z))); break; }
                }
                // furnishings: on the floor (or on something), inside the walls, not through each other
                var r = SidneyPolish.RoomFromShell(s.frame, 0);
                var meshes = SidneyPolish.LocalMeshes(s.room.transform, r);
                var pieces = SidneyPolish.RoomPieces(s.room.transform).ToList();
                var pairs = new HashSet<(GameObject, GameObject)>();
                foreach (var p in pieces)
                {
                    var own = meshes.Where(m => m.filter.transform.IsChildOf(p)).ToList();
                    if (!SidneyPolish.Extents(own, out var b)) continue;
                    float over = Mathf.Max(b.max.x - s.hw, -s.hw - b.min.x, b.max.z - s.hd, -s.hd - b.min.z);
                    if (over > 0.01f) Fail(s.name + ": " + p.name + " pokes " + over.ToString("F2") + " m through the wall at " + V(b.center));
                    if (b.max.y > s.height - 0.12f) Fail(s.name + ": " + p.name + " reaches into the crown moulding / ceiling (top " + b.max.y.ToString("F2") + " of " + s.height.ToString("F2") + ")");
                    if (b.min.y < -0.03f) Fail(s.name + ": " + p.name + " is sunk " + (-b.min.y).ToString("F2") + " m into the floor");
                    if (SidneyPolish.WallHung(p) && (b.center.y < 1.4f || b.center.y > 2.1f)) Fail(s.name + ": " + p.name + " hangs at " + b.center.y.ToString("F2") + " m, not at eye level");
                    if (b.min.y > 0.03f && !SidneyPolish.WallHung(p))
                    {
                        var top = SidneyPolish.SurfaceAt(meshes.Where(m => !own.Contains(m)), b.center.x, b.center.z, b.min.y - 0.4f, b.min.y + 0.4f, b.min.y);
                        if (!top.HasValue) Fail(s.name + ": " + p.name + " floats " + b.min.y.ToString("F2") + " m above the floor at " + V(b.center));
                        else if (Mathf.Abs(top.Value - b.min.y) > 0.01f) Fail(s.name + ": " + p.name + " stands " + (b.min.y - top.Value).ToString("F2") + " m off the surface below it at " + V(b.center));
                    }
                    foreach (var c in p.GetComponentsInChildren<Collider>().Where(Solid))
                        foreach (var o in Physics.OverlapBox(c.bounds.center, c.bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Where(Solid))
                        {
                            if (o.transform.IsChildOf(p) || o.GetComponentInParent<SidExtra>(true) || o.GetComponentInParent<SidCharacter>(true)) continue;
                            if (o.name == "Floor" || o.name == "Ceiling") continue;
                            if (!Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, o, o.transform.position, o.transform.rotation, out _, out float depth) || depth < 0.06f) continue;
                            var owner = pieces.FirstOrDefault(q => o.transform.IsChildOf(q));
                            if (owner && !pairs.Add((owner.gameObject, p.gameObject))) continue;       // each pair once
                            pairs.Add((p.gameObject, owner ? owner.gameObject : o.gameObject));
                            Fail(s.name + ": " + p.name + " runs " + depth.ToString("F2") + " m into " + (owner ? owner.name : o.name) + " at " + V(s.Local(c.bounds.center)));
                        }
                }
                // nothing you can walk through
                foreach (var g in SidneyPolish.GhostPieces(SidneyPolish.GhostCells(s.room.transform, r)))
                    Fail(s.name + ": you can walk through the furnishing at " + V(g.center) + " (" + g.size.x.ToString("F2") + " x " + g.size.z.ToString("F2") + " m, " + g.size.y.ToString("F2") + " m tall): it has no collider");
                // windows: something standing in front of one hides it (and its daylight shows round the edges)
                var blocked = SidneyPolish.BackWallBlocked(meshes, r);
                foreach (var w in meshes.Where(m => m.filter.name == "Window light"))
                    for (int i = 0; i + 23 < w.v.Length; i += 24)
                    {
                        float x0 = Enumerable.Range(i, 24).Min(k => w.v[k].x), x1 = Enumerable.Range(i, 24).Max(k => w.v[k].x);
                        foreach (var span in blocked.Where(sp => sp.x0 < x1 && sp.x1 > x0))
                            Fail(s.name + ": something stands in front of the window at x " + ((x0 + x1) / 2).ToString("F2") + " (x " + span.x0.ToString("F2") + " to " + span.x1.ToString("F2") + ")");
                    }
                int windows = meshes.Where(m => m.filter.name == "Window light").Sum(m => m.v.Length / 24);
                int lights = s.room.GetComponentsInChildren<Light>(true).Length;
                Info(s.name + ": " + pieces.Count + " furnishings, " + s.services.Count + " service points, " + s.seats.Count + " seats, " + lights + " lights, " + windows + " back windows");
                if (lights == 0) Fail(s.name + ": no lights");
                if (!s.room.transform.Find("Rugs") && !s.room.transform.Find("Door mat")) Fail(s.name + ": no mat inside the door");
                s.room.gameObject.SetActive(false);
            }
            foreach (var kv in previous) kv.Key.gameObject.SetActive(kv.Value);
            Physics.SyncTransforms();
            // the street side of every door: a clear place to come out, the door you see where the prompt is, a badge
            lines.Add("");
            lines.Add("== Street doors"); int streetDoors = 0;
            foreach (var store in Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include).OrderBy(st => st.label))
            {
                if (!store.room || !store.outside) { Info(store.label + ": " + store.kind + " without a room"); continue; }
                var outside = store.outside;
                if (!Physics.Raycast(outside.position + Vector3.up * 0.5f, Vector3.down, out var g, 1.2f, ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore))
                    Fail(store.label + ": you come out over nothing at " + V(outside.position));
                else if (Mathf.Abs(g.point.y - outside.position.y) > 0.25f) Fail(store.label + ": you come out " + (outside.position.y - g.point.y).ToString("F2") + " m off the pavement");
                else if (!Clear(g.point + Vector3.up * 0.025f)) Fail(store.label + ": the pavement outside the door is blocked at " + V(outside.position) + " by " + string.Join(", ",
                    Physics.OverlapCapsule(g.point + Vector3.up * 0.4f, g.point + Vector3.up * 1.4f, Radius, ~0, QueryTriggerInteraction.Ignore).Where(Solid).Select(c => c.name)));
                var enter = store.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Door && i.interior);
                if (!enter) { Fail(store.label + ": no door in"); continue; }
                if (SidRoom.Of(enter.target) != store.room) Fail(store.label + ": the door leads somewhere other than its room");
                var panel = store.GetComponentsInChildren<MeshRenderer>(true).Where(rr => rr.name == "Door").OrderBy(rr => Vector3.Distance(rr.bounds.center, enter.transform.position)).FirstOrDefault();
                if (!panel) Fail(store.label + ": no door to see at the entrance");
                else
                {
                    var f = outside.forward; f.y = 0; f.Normalize();
                    var off = Vector3.ProjectOnPlane(panel.bounds.center - enter.transform.position, Vector3.up);
                    float sideways = Vector3.Cross(f, off).y;
                    if (Mathf.Abs(sideways) > 0.3f) Fail(store.label + ": the door prompt is " + sideways.ToString("F2") + " m beside the door you see");
                }
                if (!store.GetComponentsInChildren<SidDoorMarker>(true).Any()) Fail(store.label + ": no door badge");
                streetDoors++;
            }
            Info(streetDoors + " street doors checked");
            problems = bad;
            lines.Insert(0, "RESULT " + (bad == 0 ? "PASS" : "FAIL") + " problems=" + bad + " rooms=" + spaces.Count);
            return lines;
        }
    }
}
