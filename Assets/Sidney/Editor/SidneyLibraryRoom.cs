using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>The Sidney Library's room, below the town (see SidneyLibrary.cs).  16 × 10 m and 4 m high, laid out as the
    /// approved floor plan.  The plan is written in "plan" coordinates: px to the right as you stand in the doorway looking
    /// in, db the distance from the back wall; the room's own space is x = -px, z = -5 + db (the door is at +z).
    /// The plan: the big arched window and two columns on the back wall, wall bookcases either side of it; the round
    /// table with four olive armchairs on a round green rug just in front of it; three double-sided island bookcases with
    /// stacked books, each on its own rug, down the middle; the lounge (two armchairs, a table, a floor lamp, an oval rug)
    /// on the left; a tall bookcase and the lighthouse painting on the right; the curved reception desk front right; a low
    /// bookcase with a plant front left; the mat by the door.  Windows are only where the facade has them (WIN-3): the two
    /// front windows (the street), two on the east wall and the back (the sea and lighthouse); the west wall is the
    /// party wall with Morning Tide and has none.</summary>
    public static partial class SidneyPolish
    {
        const float LibHW = 8f, LibHD = 5f, LibH = 4f;
        static readonly Color LPlaster = H("#F3D5AF"), LDado = H("#E7C196"), LFloorA = H("#D49A66"), LFloorB = H("#CB8F5D"), LRugBorder = H("#E7E5BB"), LRugGreen = H("#8FA55B"), LWinFrame = H("#6B6F78");

        static SidInteractable LSeat(Transform parent, Vector3 seatPos, Quaternion facing, string label, float top, float radius)
        {
            var sp = new GameObject("SeatPoint").transform; sp.SetParent(parent, true); sp.SetPositionAndRotation(seatPos, facing);
            var g = new GameObject(label); g.transform.SetParent(parent, true); g.transform.position = seatPos + Vector3.up * 0.55f;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Library; it.id = "seat"; it.label = label; it.verb = "Sit"; it.key = "E";
            it.radius = radius; it.seat = sp; it.seatTop = top;
            return it;
        }
        static SidInteractable LPoint(Transform parent, string id, string label, string verb, Vector3 pos, float radius)
        {
            var g = new GameObject(label + " (" + id + ")"); g.transform.SetParent(parent, true); g.transform.position = pos;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Library; it.id = id; it.label = label; it.verb = verb; it.key = "E"; it.radius = radius;
            return it;
        }
        static SidLibraryZone LZone(Transform parent, string name, SidLibraryZone.Kind kind, Matrix4x4 F, Vector3 centre, Vector3 size, IEnumerable<SidInteractable> points)
        {
            var g = new GameObject("Zone " + name); g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(F.MultiplyPoint3x4(centre), F.rotation);
            var z = g.AddComponent<SidLibraryZone>(); z.kind = kind; z.size = size; z.points = points.Where(p => p).ToArray();
            return z;
        }
        /// <summary>A box collider turned by <paramref name="yaw"/> (room space), for the curved desk.</summary>
        static void LWallYaw(Transform parent, Matrix4x4 F, Vector3 centre, Vector3 size, float yaw, string name)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(F.MultiplyPoint3x4(centre), F.rotation * Quaternion.Euler(0, yaw, 0));
            g.AddComponent<BoxCollider>().size = size;
        }
        static void LTint(GameObject go)
        {
            if (!go || !libUph) return;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials; bool swap = false;
                for (int i = 0; i < mats.Length; i++) if (mats[i] && mats[i].name == "M_Upholstery") { mats[i] = libUph; swap = true; }
                if (swap) r.sharedMaterials = mats;
            }
        }

        static Room LibRoom(Transform root, Vector3 above, float yaw, out Transform arrive, out Transform roomRoot)
        {
            roomRoot = new GameObject("Room").transform; roomRoot.SetParent(root); roomRoot.gameObject.AddComponent<SidRoom>();
            float hw = LibHW, hd = LibHD, h = LibH;
            var r = new Room { frame = Matrix4x4.TRS(new Vector3(above.x, LibRoomY, above.z), Quaternion.Euler(0, yaw, 0), Vector3.one), hw = hw, hd = hd, height = h, doorX = 0 };
            roomRoot.position = r.frame.GetColumn(3); roomRoot.rotation = r.frame.rotation;
            var F = r.frame; float t = 0.14f;
            Wall(roomRoot, F, new Vector3(0, -0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), "Floor");
            Wall(roomRoot, F, new Vector3(0, h + 0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), "Ceiling");
            foreach (var sx in new[] { -1f, 1f }) Wall(roomRoot, F, new Vector3(sx * (hw + t / 2), h / 2, 0), new Vector3(t, h, hd * 2));
            foreach (var sz in new[] { -1f, 1f }) Wall(roomRoot, F, new Vector3(0, h / 2, sz * (hd + t / 2)), new Vector3(hw * 2 + t * 2, h, t));
            arrive = Spot(roomRoot, "Arrive", r.L(0, 0.05f, hd - 1.6f), r.Yaw(180));
            LibShell(roomRoot, r);
            LibFurnish(roomRoot, r);
            return r;
        }

        /// <summary>A window on the room's wall: frame and arch corners drawn on the wall, a painted view card in it.</summary>
        static void LRoomWindow(Transform parent, Room r, MB sh, Matrix4x4 M, float hwd, float yb, float ys, float ry, Material view, string label)
        {
            LWindowDecal(sh, M, hwd, yb, ys, ry, LWinFrame, LPlaster, null);
            var F = r.frame; float top = ys + ry;
            var centre = F.MultiplyPoint3x4(M.MultiplyPoint3x4(new Vector3(0, (yb + top) / 2, 0.006f)));
            var normal = F.rotation * (M.rotation * Vector3.forward);
            var c = Card(parent, "Window view", centre, normal, Vector3.up, hwd * 2, top - yb, view);
            c.shadowCastingMode = ShadowCastingMode.Off;
            var lightAt = F.MultiplyPoint3x4(M.MultiplyPoint3x4(new Vector3(0, 2.0f, 0.9f)));
            var l = CLight(parent, "Window daylight (" + label + ")", lightAt, new Color(0.95f, 0.96f, 1f), 4.2f, 0.45f);
        }

        /// <summary>The pictures on the room's walls (room space): the lighthouse painting on the party wall, and the
        /// community notice board on the east wall by the front corner, over the low bookcase (SidLibrary.BoardCentre:
        /// the room's fixed view looks in over the front wall, so nothing that has to be seen hangs on that wall).</summary>
        static MB LibWallPictures()
        {
            float hw = LibHW, hd = LibHD;
            var pm = new MB();
            var PW = Matrix4x4.TRS(new Vector3(-hw, 0, -hd + 7.0f), Quaternion.Euler(0, 90, 0), Vector3.one);
            BoxM(pm, PW, new Vector3(0, 1.95f, 0.03f), new Vector3(1.0f, 1.3f, 0.06f), LWood);
            BoxM(pm, PW, new Vector3(0, 1.95f, 0.065f), new Vector3(0.88f, 1.18f, 0.02f), H("#9CCBEF"));
            BoxM(pm, PW, new Vector3(0, 1.55f, 0.08f), new Vector3(0.88f, 0.28f, 0.02f), H("#5FB0D6"));
            BoxM(pm, PW, new Vector3(0.05f, 1.95f, 0.09f), new Vector3(0.14f, 0.6f, 0.02f), H("#F8F4EC"));
            BoxM(pm, PW, new Vector3(0.05f, 2.0f, 0.1f), new Vector3(0.14f, 0.12f, 0.02f), H("#D9534A")); BoxM(pm, PW, new Vector3(0.05f, 2.27f, 0.1f), new Vector3(0.18f, 0.08f, 0.02f), H("#D9534A"));
            BoxM(pm, PW, new Vector3(-0.28f, 1.62f, 0.09f), new Vector3(0.3f, 0.14f, 0.02f), H("#79AE6E"));
            // (drawn round y = 1.5 on its own wall plane, then hung at the board's height on the east wall, facing into the room)
            var at = SidLibrary.BoardCentre;
            var NB = Matrix4x4.TRS(new Vector3(at.x, at.y - 1.5f, at.z), Quaternion.Euler(0, -90, 0), Vector3.one);
            BoxM(pm, NB, new Vector3(0, 1.5f, 0.03f), new Vector3(1.3f, 0.95f, 0.06f), LWood);
            BoxM(pm, NB, new Vector3(0, 1.5f, 0.065f), new Vector3(1.2f, 0.85f, 0.02f), H("#C9985A"));
            for (int k = 0; k < 5; k++) BoxM(pm, NB, new Vector3(-0.42f + k * 0.21f, 1.5f + ((k % 2) * 2 - 1) * 0.12f, 0.08f), new Vector3(0.16f, 0.2f, 0.01f), H(LSpines[(k * 2 + 1) % LSpines.Length]));
            return pm;
        }

        /// <summary>Draws the wall pictures again into the mesh the saved scene already uses (the same asset, so the
        /// scene itself is not touched), then cuts the room's open copies for the fixed view again (SidneyLibraryOpenRoom).
        /// For a change to the pictures alone; a town build draws the whole library.</summary>
        [MenuItem("Sidney Harbor/Library/Redraw the wall pictures")]
        public static void LibRedrawWallPictures()
        {
            const string dir = "Assets/Sidney/Town/Generated/Library", tail = "_Librarywallpictures.asset";
            var found = AssetDatabase.FindAssets("t:Mesh", new[] { dir }).Select(AssetDatabase.GUIDToAssetPath).Where(p => p.EndsWith(tail, StringComparison.Ordinal)).ToArray();
            bool ok = found.Length == 1;
            if (ok)
            {
                var earlier = AssetDatabase.LoadAssetAtPath<Mesh>(found[0]);
                var mesh = LibWallPictures().Build("Library wall pictures");
                EditorUtility.CopySerialized(mesh, earlier); earlier.name = System.IO.Path.GetFileNameWithoutExtension(found[0]);
                EditorUtility.SetDirty(earlier); UnityEngine.Object.DestroyImmediate(mesh);
                AssetDatabase.SaveAssets();
                Debug.Log("SIDNEY_LIBRARY_PICTURES redrawn " + found[0] + ": bounds " + earlier.bounds.min.ToString("F2") + " .. " + earlier.bounds.max.ToString("F2"));
            }
            else Debug.LogError("SIDNEY_LIBRARY_PICTURES " + found.Length + " meshes named *" + tail + " in " + dir + " (one expected)");
            if (ok) SidneyLibraryOpenRoom.Build();          // (leaves the editor itself in batch mode)
            else if (Application.isBatchMode) EditorApplication.Exit(1);
        }

        static void LibShell(Transform parent, Room r)
        {
            float hw = LibHW, hd = LibHD, h = LibH;
            var F = r.frame; var rot = F.rotation;
            var sh = new MB(); var lg = new MB();
            // ---- floor planks (honey), walls, ceiling
            int np = 40; float pw = 2 * hw / np;
            for (int i = 0; i < np; i++) { var c = (i % 2 == 0 ? LFloorA : LFloorB) * (0.96f + 0.08f * (float)libRng.NextDouble()); LR(sh, -hw + i * pw + 0.004f, -hw + (i + 1) * pw - 0.004f, -0.04f, 0f, -hd, hd, c); }
            LR(sh, -hw - 0.1f, hw + 0.1f, 0, h, -hd - 0.1f, -hd, LPlaster); LR(sh, -hw - 0.1f, hw + 0.1f, 0, h, hd, hd + 0.1f, LPlaster);
            LR(sh, -hw - 0.1f, -hw, 0, h, -hd, hd, LPlaster); LR(sh, hw, hw + 0.1f, 0, h, -hd, hd, LPlaster);
            LR(sh, -hw - 0.1f, hw + 0.1f, h, h + 0.1f, -hd - 0.1f, hd + 0.1f, H("#F8E8CF"));
            // dado panelling, baseboard and crown rail all round
            void Ring(float y0, float y1, float d, Color c)
            {
                LR(sh, -hw, hw, y0, y1, -hd, -hd + d, c); LR(sh, -hw, hw, y0, y1, hd - d, hd, c);
                LR(sh, -hw, -hw + d, y0, y1, -hd, hd, c); LR(sh, hw - d, hw, y0, y1, -hd, hd, c);
            }
            Ring(0.1f, 0.95f, 0.03f, LDado); Ring(0f, 0.1f, 0.05f, LWoodDk); Ring(0.95f, 1.02f, 0.06f, LWood); Ring(h - 0.16f, h, 0.08f, LWood);
            // two columns flanking the back window, a cross beam and two beams down the ceiling
            foreach (var x in new[] { -2.6f, 2.6f })
            {
                sh.Cyl(new Vector3(x, 0.12f, -4.4f), 0.3f, h - 0.5f, LWood, 16, null, 0.27f);
                LR(sh, x - 0.4f, x + 0.4f, 0f, 0.12f, -4.8f, -4.0f, LWoodDk); LR(sh, x - 0.42f, x + 0.42f, h - 0.4f, h - 0.3f, -4.82f, -3.98f, LWoodLt);
                LR(sh, x - 0.18f, x + 0.18f, h - 0.3f, h, -hd, hd, LWood);
                Wall(parent, F, new Vector3(x, h / 2, -4.4f), new Vector3(0.6f, h, 0.6f), "Column");
            }
            LR(sh, -hw, hw, h - 0.3f, h, -4.1f, -3.8f, LWood);
            // the front door seen from inside: frame and two leaves
            LR(sh, -1.0f, -0.9f, 0f, 2.6f, hd - 0.06f, hd, LWoodDk); LR(sh, 0.9f, 1.0f, 0f, 2.6f, hd - 0.06f, hd, LWoodDk); LR(sh, -1.0f, 1.0f, 2.5f, 2.6f, hd - 0.06f, hd, LWoodDk);
            LR(sh, -0.9f, -0.02f, 0f, 2.5f, hd - 0.05f, hd - 0.02f, LGreen); LR(sh, 0.02f, 0.9f, 0f, 2.5f, hd - 0.05f, hd - 0.02f, LGreen);
            LR(sh, -0.78f, -0.14f, 0.95f, 2.2f, hd - 0.07f, hd - 0.05f, H("#BFD9DC")); LR(sh, 0.14f, 0.78f, 0.95f, 2.2f, hd - 0.07f, hd - 0.05f, H("#BFD9DC"));
            LR(sh, -0.17f, -0.12f, 1.0f, 1.45f, hd - 0.12f, hd - 0.07f, LBrass); LR(sh, 0.12f, 0.17f, 1.0f, 1.45f, hd - 0.12f, hd - 0.07f, LBrass);
            // ceiling lights (flush mounts)
            foreach (var (x, z) in new[] { (-5f, -2.2f), (5f, -2.2f), (-5f, 2.2f), (5f, 2.2f) })
            {
                sh.Cyl(new Vector3(x, h - 0.1f, z), 0.34f, 0.1f, LBrass, 18);
                lg.Cyl(new Vector3(x, h - 0.115f, z), 0.26f, 0.02f, Color.white, 18);
                CLight(parent, "Ceiling light", F.MultiplyPoint3x4(new Vector3(x, h - 0.6f, z)), new Color(1f, 0.82f, 0.58f), 7.5f, 0.95f);
            }
            CLight(parent, "Fill light", F.MultiplyPoint3x4(new Vector3(0, h - 0.6f, -1.2f)), new Color(1f, 0.87f, 0.7f), 9f, 0.5f);
            CLight(parent, "Fill light", F.MultiplyPoint3x4(new Vector3(0, h - 0.6f, 2.8f)), new Color(1f, 0.87f, 0.7f), 9f, 0.5f);
            Emit(sh, "Library shell", parent, F); Emit(lg, "Library ceiling glow", parent, F, libGlow, false);

            // ---- windows, only where the facade has them (WIN-3)
            var wm = new MB();
            Matrix4x4 FrontM(float x) => Matrix4x4.TRS(new Vector3(x, 0, hd), Quaternion.Euler(0, 180, 0), Vector3.one);
            foreach (var x in new[] { -3.25f, 3.25f }) LRoomWindow(parent, r, wm, FrontM(x), 1.2f, 0.9f, 2.4f, 0.7f, cafeDay, "front");
            foreach (var db in new[] { 2.7f, 6.8f }) LRoomWindow(parent, r, wm, Matrix4x4.TRS(new Vector3(hw, 0, -hd + db), Quaternion.Euler(0, -90, 0), Vector3.one), 0.85f, 0.9f, 2.7f, 0.5f, libSkyDay, "east");
            LRoomWindow(parent, r, wm, Matrix4x4.identity * Matrix4x4.TRS(new Vector3(0, 0, -hd), Quaternion.identity, Vector3.one), 1.3f, 0.9f, 2.8f, 1.0f, libSkyDay, "back");
            foreach (var x in new[] { -3.9f, 3.9f }) LRoomWindow(parent, r, wm, Matrix4x4.TRS(new Vector3(x, 0, -hd), Quaternion.identity, Vector3.one), 0.8f, 3.05f, 3.65f, 0f, libSkyDay, "back high");
            Emit(wm, "Library window frames", parent, F);

            // ---- the lighthouse painting on the party wall, the community notice board on the east wall
            Emit(LibWallPictures(), "Library wall pictures", parent, F);
            // sconces on the back wall, with their glow
            void Sconce(Vector3 at, Vector3 n)
            {
                CModel("cafe_sconce", parent, F.MultiplyPoint3x4(at), rot * Quaternion.LookRotation(n), 1f, false);
                Card(parent, "Sconce glow", F.MultiplyPoint3x4(at + Vector3.up * 0.17f) + rot * n * 0.015f, rot * n, rot * Vector3.up, 1.0f, 1.0f, cafeHalo);
            }
            foreach (var px in new[] { -6.8f, -3.5f, -1.95f, 2.1f, 3.5f, 6.8f }) Sconce(new Vector3(-px, 2.3f, -hd), Vector3.forward);
            Sconce(new Vector3(-hw, 2.25f, -hd + 5.6f), Vector3.right); Sconce(new Vector3(-hw, 2.25f, -hd + 8.3f), Vector3.right);
            LibLog.Add("room shell: 4 windows' worth of frames (2 front, 2 east, 1 big and 2 high on the back), columns 2, ceiling lights 4");
        }
    }
}
