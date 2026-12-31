using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>SH-088: a kit cottage with a smaller living room (Primrose Cottage, the free starter house).  The kit
    /// cottages (Primrose, Sagebrook, Rosehip) share one interior plan, built once by the installer under every lot; this
    /// gives one house type its own shape of that plan without rebuilding the town, and only while a house of that type
    /// stands on the lot.
    ///
    /// The shape is one number pair in Resources/sidney_plots.json, on the house type: "livingCut": [from, to], a strip of
    /// the living room's floor (frame z, front to back) the house does without.  The strip is taken out and everything in
    /// front of it (the front wall with its door and windows, the doormat, the lamp and the beam there, the way in and the
    /// way out) moves back by its depth, so the living room is that much shallower.  Nothing behind the strip moves: the
    /// kitchen, the bedroom, the doorway between the living room and the bedroom and the wall it is in keep their size and
    /// their place, and so does every saved piece of furniture in them.  The strip must lie inside the living room and
    /// touch no other room (checked: a cut that does not is refused and the plan stays as installed).
    ///
    /// What is reshaped, all of it reversibly (SidCottagePlanState keeps the installed plan; a lot rebuilt with another
    /// cottage gets the full-size room back): every mesh of the plan (cut along the strip's two edges, the middle dropped,
    /// the front closed up), the wall, floor and ceiling colliders, the lights, the arrival spot and the Exit prompt, and
    /// the measured plan decorating, the room view and the chore board read (SidInteriorLayout: rooms, walls and their
    /// openings, keep-clear areas, what hangs overhead).  Apply runs before SidCottageRooms cuts the plan by room, so the
    /// room-by-room view, the camera, furniture placement and walking all see the smaller room as the room.</summary>
    public static class SidCottageShape
    {
        const string Resource = "sidney_plots";
        static Dictionary<string, Vector2> cuts;
        static readonly Dictionary<(Mesh, string), Mesh> cutMeshes = new Dictionary<(Mesh, string), Mesh>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { cuts = null; cutMeshes.Clear(); }

        /// <summary>The strip of living room floor this house type does without (frame z from..to), if it has one.</summary>
        public static bool CutFor(string typeId, out float from, out float to)
        {
            from = to = 0;
            if (cuts == null) Load();
            if (string.IsNullOrEmpty(typeId) || !cuts.TryGetValue(typeId, out var c)) return false;
            from = c.x; to = c.y;
            return true;
        }

        static void Load()
        {
            cuts = new Dictionary<string, Vector2>();
            try
            {
                var ta = Resources.Load<TextAsset>(Resource);
                var root = ta ? SidneyJson.Parse(ta.text) as Dictionary<string, object> : null;
                var list = root?.L("types");
                if (list == null) return;
                foreach (var o in list)
                {
                    var d = o as Dictionary<string, object>; var cut = d?.L("livingCut");
                    if (cut == null || cut.Count < 2 || !(cut[0] is double a) || !(cut[1] is double b) || b - a < 0.05) continue;
                    cuts[d.S("id")] = new Vector2((float)a, (float)b);
                }
            }
            catch (Exception e) { Debug.LogWarning("SidCottageShape: the house shapes in " + Resource + ".json could not be read; every cottage keeps the installed plan: " + e.Message); }
        }

        static string Key(float z0, float z1) => Mathf.RoundToInt(z0 * 1000) + ":" + Mathf.RoundToInt(z1 * 1000);

        /// <summary>The shape this frame has now ("" = as installed).</summary>
        public static string ShapeOf(Transform frame)
        {
            var st = frame ? frame.GetComponent<SidCottagePlanState>() : null;
            return st ? st.shape ?? "" : "";
        }

        /// <summary>Give a kit cottage's interior frame the shape of this house type (as installed for a type without one).
        /// Call it with no house registered in the frame, before SidCottageRooms.Ensure.  Any other kind of plan is left alone.</summary>
        public static void Apply(Transform frame, string typeId)
        {
            if (!frame) return;
            var layout = frame.GetComponent<SidInteriorLayout>();
            if (!layout || SidPlotInterior.Kind(layout.houseType) != SidPlotInterior.Cottage) return;
            string want = CutFor(typeId, out float z0, out float z1) ? Key(z0, z1) : "";
            var st = frame.GetComponent<SidCottagePlanState>();
            if (want == (st ? st.shape ?? "" : "")) return;
            // the room-by-room view was cut from the other shape: it is made again from this one (SidCottageRooms.Ensure)
            SidCottageRooms.Undo(frame);
            if (st && st.captured) Restore(layout, st);
            if (st) st.shape = "";
            if (want.Length == 0) return;
            if (!st) st = frame.gameObject.AddComponent<SidCottagePlanState>();
            string problem = Cut(frame, layout, st, z0, z1);
            if (problem != null)
            {
                if (st.captured) Restore(layout, st);
                Debug.LogWarning("SidCottageShape: " + typeId + " keeps the installed plan: " + problem);
                return;
            }
            st.shape = want;
            Debug.Log("SidCottageShape: " + typeId + " has its own living room (" + (z1 - z0).ToString("0.##") + " m shallower)");
        }

        // ------------------------------------------------------------ the installed plan, kept and put back
        static void Capture(Transform frame, SidInteriorLayout layout, SidCottagePlanState st)
        {
            st.pieceFilters.Clear(); st.pieceMeshes.Clear();
            foreach (var mf in Pieces(frame)) { st.pieceFilters.Add(mf); st.pieceMeshes.Add(mf.sharedMesh); }
            st.rooms = new List<Rect>(layout.rooms);
            st.walls = CopyWalls(layout.walls);
            st.keepClear = new List<Rect>(layout.keepClear);
            st.overhead = new List<Bounds>(layout.overhead);
            st.moved.Clear(); st.movedAt.Clear();
            foreach (Transform c in frame)
                if (c.GetComponent<Light>() || c.name == "Arrive" || c.name == "Exit House" || c.name == "Arrive back" || c.name == "Exit House back") { st.moved.Add(c); st.movedAt.Add(c.localPosition); }
            st.boxes.Clear(); st.boxCentres.Clear(); st.boxSizes.Clear(); st.boxOn.Clear();
            var cols = frame.Find("Colliders");
            if (cols)
                foreach (var box in cols.GetComponentsInChildren<BoxCollider>(true)) { st.boxes.Add(box); st.boxCentres.Add(box.center); st.boxSizes.Add(box.size); st.boxOn.Add(box.enabled); }
            st.captured = true;
        }

        static void Restore(SidInteriorLayout layout, SidCottagePlanState st)
        {
            SidHomePaint.Strip(layout.transform);
            for (int i = 0; i < st.pieceFilters.Count && i < st.pieceMeshes.Count; i++) if (st.pieceFilters[i]) st.pieceFilters[i].sharedMesh = st.pieceMeshes[i];
            layout.rooms = new List<Rect>(st.rooms);
            layout.walls = CopyWalls(st.walls);
            layout.keepClear = new List<Rect>(st.keepClear);
            layout.overhead = new List<Bounds>(st.overhead);
            for (int i = 0; i < st.moved.Count && i < st.movedAt.Count; i++) if (st.moved[i]) st.moved[i].localPosition = st.movedAt[i];
            for (int i = 0; i < st.boxes.Count; i++)
            {
                var box = st.boxes[i]; if (!box) continue;
                box.center = st.boxCentres[i]; box.size = st.boxSizes[i]; box.enabled = st.boxOn[i];
            }
            Physics.SyncTransforms();
        }

        static List<SidWallSeg> CopyWalls(List<SidWallSeg> walls)
        {
            var copy = new List<SidWallSeg>(walls.Count);
            foreach (var w in walls)
                copy.Add(new SidWallSeg { a = w.a, b = w.b, height = w.height, inward = w.inward, openings = w.openings != null ? new List<SidOpening>(w.openings) : new List<SidOpening>() });
            return copy;
        }

        /// <summary>The plan's own meshes: the frame's direct children (furniture and what other systems hang in the room live
        /// under their own roots, or carry their own markers).</summary>
        static List<MeshFilter> Pieces(Transform frame)
        {
            var list = new List<MeshFilter>();
            foreach (Transform c in frame)
            {
                var mf = c.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh && c.GetComponent<MeshRenderer>() && !c.GetComponent<SidFurniture>() && !c.GetComponent<SidRoomFixture>()) list.Add(mf);
            }
            return list;
        }

        // ------------------------------------------------------------ taking the strip out
        /// <summary>Null when the frame now has the strip z0..z1 taken out of its living room; else why it cannot.</summary>
        static string Cut(Transform frame, SidInteriorLayout layout, SidCottagePlanState st, float z0, float z1)
        {
            float d = z1 - z0;
            int living = SidHomeEssentials.LivingRoom(layout);
            if (living < 0) return "the plan names no living room";
            var room = layout.rooms[living];
            if (z0 <= room.yMin + 1.5f || z1 >= room.yMax) return "the strip " + z0 + ".." + z1 + " is not inside the living room (" + room.yMin + ".." + room.yMax + ", with room left for the front door)";
            for (int i = 0; i < layout.rooms.Count; i++)
                if (i != living && layout.rooms[i].yMax > z0 + 0.001f && layout.rooms[i].yMin < z1 - 0.001f) return "the strip would cut into the " + (i < layout.roomNames.Count ? layout.roomNames[i] : "room " + i);
            // (the installed pieces only: whatever else has been put under the frame since is not the plan's)
            var pieces = st.captured ? st.pieceFilters.FindAll(mf => mf && mf.sharedMesh) : Pieces(frame);
            foreach (var mf in pieces)
            {
                var m = mf.sharedMesh; var t = mf.transform;
                if (!m.isReadable || m.subMeshCount != 1 || m.GetTopology(0) != MeshTopology.Triangles) return "the mesh " + m.name + " cannot be cut";
                if (t.localPosition != Vector3.zero || t.localRotation != Quaternion.identity || t.localScale != Vector3.one) return "the piece " + t.name + " is not in the frame's own space";
            }
            if (!st.captured) Capture(frame, layout, st);
            string key = Key(z0, z1);
            float F(float z) => z <= z0 ? z + d : z >= z1 ? z : z1;

            foreach (var mf in pieces) mf.sharedMesh = CutMesh(mf.sharedMesh, z0, z1, key);

            // walls, floor and ceiling you can't walk through: each box keeps what is left of it
            foreach (var box in st.boxes)
            {
                if (!box) continue;
                var c = frame.InverseTransformPoint(box.transform.TransformPoint(box.center));
                float a = F(c.z - box.size.z / 2), b = F(c.z + box.size.z / 2);
                if (b - a < 0.01f) { box.enabled = false; continue; }
                box.center += new Vector3(0, 0, (a + b) / 2 - c.z);
                box.size = new Vector3(box.size.x, box.size.y, b - a);
            }
            foreach (var t in st.moved) if (t) { var p = t.localPosition; p.z = F(p.z); t.localPosition = p; }

            // the measured plan
            // (a room, an area or a wall the strip does not reach is left exactly as it was, to the last digit)
            for (int i = 0; i < layout.rooms.Count; i++) { var r = layout.rooms[i]; if (r.yMin >= z1) continue; layout.rooms[i] = Rect.MinMaxRect(r.xMin, F(r.yMin), r.xMax, F(r.yMax)); }
            for (int i = 0; i < layout.walls.Count; i++)
            {
                var w = layout.walls[i]; float len = w.Length;
                if (len < 0.001f || (w.a.y >= z1 && w.b.y >= z1)) continue;
                var dir = (w.b - w.a) / len;
                Vector2 Map(Vector2 p) => new Vector2(p.x, F(p.y));
                var a = Map(w.a); var b = Map(w.b);
                var openings = new List<SidOpening>();
                if (w.openings != null)
                    foreach (var op in w.openings)
                    {
                        var o = op;
                        o.from = Vector2.Dot(Map(w.a + dir * op.from) - a, dir); o.to = Vector2.Dot(Map(w.a + dir * op.to) - a, dir);
                        if (o.to - o.from > 0.05f) openings.Add(o);         // (one wholly inside the strip is gone with it)
                    }
                w.a = a; w.b = b; w.openings = openings;
                layout.walls[i] = w;
            }
            // nothing stands in front of the doors or in the walk from the front door: an area in front of the strip moves
            // with the door, one that reached across it is shortened, and one that only ends in it (the walk along the back
            // of the room to the bedroom doorway) stays where it is: that floor is still the back of the living room
            for (int i = 0; i < layout.keepClear.Count; i++)
            {
                var k = layout.keepClear[i];
                bool lowIn = k.yMin > z0 && k.yMin < z1, highIn = k.yMax > z0 && k.yMax < z1;
                if (lowIn || highIn || k.yMin >= z1) continue;
                layout.keepClear[i] = Rect.MinMaxRect(k.xMin, F(k.yMin), k.xMax, F(k.yMax));
            }
            var over = new List<Bounds>();
            foreach (var o in layout.overhead)
            {
                if (o.min.z >= z1) { over.Add(o); continue; }
                float a = F(o.min.z), b = F(o.max.z);
                if (b - a < 0.01f) continue;
                var nb = new Bounds(); nb.SetMinMax(new Vector3(o.min.x, o.min.y, a), new Vector3(o.max.x, o.max.y, b));
                over.Add(nb);
            }
            layout.overhead = over;
            Physics.SyncTransforms();
            return null;
        }

        /// <summary>A mesh of the plan without the strip: cut along z0 and z1, the triangles between them dropped, the ones in
        /// front moved back to close the gap.  One per installed mesh and strip, shared by every lot.</summary>
        static Mesh CutMesh(Mesh m, float z0, float z1, string key)
        {
            if (cutMeshes.TryGetValue((m, key), out var have) && have) return have;
            float d = z1 - z0;
            var vs = m.vertices; var ns = m.normals; var cs = m.colors; var us = m.uv; var ts = m.triangles;
            bool hasN = ns.Length == vs.Length, hasC = cs.Length == vs.Length, hasU = us.Length == vs.Length;
            var tris = new List<SidCottageRooms.V>(ts.Length);
            for (int i = 0; i < ts.Length; i++)
            {
                int k = ts[i];
                tris.Add(new SidCottageRooms.V { p = vs[k], n = hasN ? ns[k] : Vector3.up, c = hasC ? cs[k] : Color.white, uv = hasU ? us[k] : Vector2.zero });
            }
            tris = SidCottageRooms.Slice(tris, 2, z0);
            tris = SidCottageRooms.Slice(tris, 2, z1);
            var p = new List<Vector3>(tris.Count); var n = new List<Vector3>(tris.Count); var c = new List<Color>(tris.Count); var uv = new List<Vector2>(tris.Count); var t = new List<int>(tris.Count);
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                float mid = (tris[i].p.z + tris[i + 1].p.z + tris[i + 2].p.z) / 3;
                if (mid > z0 && mid < z1) continue;
                float shift = mid <= z0 ? d : 0;
                for (int k = 0; k < 3; k++)
                {
                    var v = tris[i + k];
                    p.Add(new Vector3(v.p.x, v.p.y, v.p.z + shift)); n.Add(v.n); c.Add(v.c); uv.Add(v.uv); t.Add(t.Count);
                }
            }
            var cut = new Mesh { name = m.name + " (cut " + key + ")", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            cut.SetVertices(p); if (hasN) cut.SetNormals(n); if (hasC) cut.SetColors(c); if (hasU) cut.SetUVs(0, uv);
            cut.SetTriangles(t, 0); cut.RecalculateBounds();
            if (!hasN) cut.RecalculateNormals();
            return cutMeshes[(m, key)] = cut;
        }
    }
}
