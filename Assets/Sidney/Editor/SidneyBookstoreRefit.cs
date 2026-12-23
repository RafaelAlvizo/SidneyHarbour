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
    /// <summary>The Sidney Bookstore's room (SH-077): Thea Dueck's collection on show on the two tables, no chairs, and
    /// the counter with the cash register at the front on the left, sideways: the keeper stands with their back to the
    /// left wall and looks across the shop.  The town build uses
    /// BookCounter and TheaDisplay (SidneyPolish.Furnish); RefitBookstore makes the same change to the saved scene.</summary>
    public static partial class SidneyPolish
    {
        const string BookDisplay = "Thea Dueck's collection", BookCovers = "Thea Dueck's covers", BookArt = "Assets/Sidney/Bookstore", BookDir = "Assets/Sidney/Town/Generated/Bookstore";

        /// <summary>The middle of the Bookstore's counter (room frame): at the front, on the side away from the door (the
        /// left of the picture), with room for the keeper between it and the bookcase on that wall.</summary>
        static Vector3 BookCounter(Room r) => new Vector3(Far(r) * (r.hw - 1.9f), 0, r.hd - 2.0f);
        /// <summary>Which way the Bookstore's counter is turned: sideways, its front to the middle of the shop.</summary>
        static Quaternion BookCounterTurn(Room r) => Quaternion.Euler(0, -90 * Far(r), 0);
        /// <summary>How far behind the counter the keeper stands, and how far in front of it the customer.</summary>
        const float BookKeeper = 0.85f, BookCustomer = 0.75f, BookCounterDeep = 0.8f;

        /// <summary>The author's six books (Bookstore/Textures, the covers as she publishes them): the picture and the colour
        /// of the rest of the book.</summary>
        static readonly (string file, string colour)[] TheaTitles =
        {
            ("Thea_1_embroidered-evidence", "#1C1C1C"), ("Thea_2_threads-of-deception", "#1D4358"), ("Thea_3_a-pattern-of-lies", "#333625"),
            ("Thea_4_dangerous-notions", "#52352B"), ("Thea_5_a-threadneedle-christmas", "#5A0000"), ("Thea_6_threadneedle-street-books-1-3", "#183847"),
        };
        const int SheetSize = 1024, SheetAcross = 3, SheetDown = 2;

        /// <summary>A book's part of the sheet of covers (three across, two down, the first at the top left).</summary>
        static Rect CoverPart(int book)
        {
            const float inset = 1f / SheetSize; int w = SheetSize / SheetAcross, h = SheetSize / SheetDown;
            float x = book % SheetAcross * w / (float)SheetSize, y = (SheetDown - 1 - book / SheetAcross) * h / (float)SheetSize;
            return Rect.MinMaxRect(x + inset, y + inset, x + w / (float)SheetSize - inset, y + h / (float)SheetSize - inset);
        }

        /// <summary>The material with all six covers on one sheet, drawn again from the pictures in Bookstore/Textures.  A
        /// cover is never stretched: one that is taller than the books loses a little of its plain margin.</summary>
        static Material TheaCovers()
        {
            int w = SheetSize / SheetAcross, h = SheetSize / SheetDown;
            var sheet = new Texture2D(SheetSize, SheetSize, TextureFormat.RGB24, false);
            sheet.SetPixels32(new Color32[SheetSize * SheetSize]);
            for (int b = 0; b < TheaTitles.Length; b++)
            {
                var cover = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                if (!cover.LoadImage(File.ReadAllBytes(BookArt + "/Textures/" + TheaTitles[b].file + ".png"))) throw new Exception("no cover " + TheaTitles[b].file);
                float cw = cover.width - 4, ch = cover.height - 4;          // (without the edge of the picture)
                if (ch * w > cw * h) ch = cw * h / w; else cw = ch * w / h;
                int x0 = b % SheetAcross * w, y0 = (SheetDown - 1 - b / SheetAcross) * h;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        sheet.SetPixel(x0 + x, y0 + y, cover.GetPixelBilinear(.5f + ((x + .5f) / w - .5f) * cw / cover.width, .5f + ((y + .5f) / h - .5f) * ch / cover.height));
                Object.DestroyImmediate(cover);
            }
            sheet.Apply();
            string path = BookArt + "/Textures/T_TheaCovers.png";
            File.WriteAllBytes(path, sheet.EncodeToPNG()); Object.DestroyImmediate(sheet);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default; imp.mipmapEnabled = true; imp.mipMapBias = -.7f; imp.anisoLevel = 8; imp.filterMode = FilterMode.Trilinear;
            imp.wrapMode = TextureWrapMode.Clamp; imp.maxTextureSize = SheetSize; imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            Directory.CreateDirectory(BookArt + "/Materials");
            string mp = BookArt + "/Materials/M_TheaCovers.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (!m) { m = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m, mp); }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            // (some light of their own, so the dark covers read under the shop's lamps)
            m.mainTexture = tex; m.SetFloat("_Glossiness", .12f); m.SetFloat("_Metallic", 0);
            m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", tex); m.SetColor("_EmissionColor", new Color(.35f, .35f, .35f));
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The author's books on a display table (its floor centre at <paramref name="tc"/>): all six on stands
        /// facing the door, in two stepped rows, and stacks of them lying in front.  Their covers go to
        /// <paramref name="fronts"/>.  (Room frame: a reader at the door looks along -z, with +x on their left.)</summary>
        static void TheaDisplay(MB mb, MB fronts, Vector3 tc, int table)
        {
            const float top = SidBookstore.TableTop, wide = .285f, tall = wide * 1.5f, thick = .04f, apart = .305f;
            Color dark = H("#6E4A30"), page = H("#F4EBDB");
            // a runner, and a step for the row behind
            mb.Box(tc + new Vector3(0, top + 0.006f, 0), new Vector3(0.94f, 0.012f, 1.74f), H("#3E967E"));
            float[] z = { 0f, -0.55f }, step = { 0f, 0.26f };
            mb.Box(tc + new Vector3(0, top + 0.012f + step[1] / 2, z[1] - .02f), new Vector3(0.93f, step[1], 0.42f), H("#A9774C"));
            var lean = Quaternion.Euler(-14, 0, 0);          // (back, towards the shelves; the cover faces the door)
            for (int row = 0; row < 2; row++)
                for (int k = 0; k < 3; k++)
                {
                    // (the first three in front on the table by the door, the others in front on the one behind)
                    int book = (row * 3 + k + (table % 2 == 0 ? 3 : 0)) % TheaTitles.Length;
                    var colour = H(TheaTitles[book].colour);
                    var at = tc + new Vector3((1 - k) * apart, top + 0.012f + step[row], z[row]);
                    mb.Box(at + new Vector3(0, 0.02f, 0.02f), new Vector3(0.2f, 0.03f, 0.18f), dark);
                    var mid = at + new Vector3(0, 0.03f, 0.04f) + lean * new Vector3(0, tall / 2, 0);
                    mb.Box(mid, new Vector3(wide - .012f, tall - .01f, thick), page, lean);
                    foreach (float side in new[] { -1f, 1f }) mb.Box(mid + lean * new Vector3(0, 0, side * (thick / 2 + .003f)), new Vector3(wide, tall, .006f), colour, lean);
                    mb.Box(mid + lean * new Vector3(wide / 2 - .003f, 0, 0), new Vector3(.006f, tall, thick + .01f), colour, lean);
                    fronts.Picture(mid + lean * new Vector3(0, 0, thick / 2 + .0075f), lean * Vector3.left * (wide / 2), lean * Vector3.up * (tall / 2), CoverPart(book));
                }
            // stacks lying in front of them, face up
            const float lie = .27f, longer = lie * 1.5f;
            for (int s = 0; s < 3; s++)
                for (int k = 0, high = 3 - (s + table) % 2; k < high; k++)
                {
                    int book = (s * 2 + k * 3 + table + 5 - (high - 1) * 3 + 6) % TheaTitles.Length;
                    var colour = H(TheaTitles[book].colour);
                    var q = Quaternion.Euler(0, (k * 5 + s * 3) % 7 - 3, 0);
                    var at = tc + new Vector3((1 - s) * apart, top + 0.012f + .025f + k * .05f, 0.57f);
                    mb.Box(at, new Vector3(lie - .012f, thick, longer - .01f), page, q);
                    foreach (float side in new[] { -1f, 1f }) mb.Box(at + Vector3.up * side * (thick / 2 + .002f), new Vector3(lie, .005f, longer), colour, q);
                    mb.Box(at + q * new Vector3(lie / 2 - .003f, 0, 0), new Vector3(.006f, thick + .008f, longer), colour, q);
                    if (k == high - 1) fronts.Picture(at + Vector3.up * (thick / 2 + .006f), q * Vector3.left * (lie / 2), q * Vector3.back * (longer / 2), CoverPart(book));
                }
        }

        /// <summary>Move and turn one furnishing within a saved merged mesh: the vertices within <paramref name="half"/> of
        /// where it stands (from the floor up to half.y), with their normals.</summary>
        static int Place(MeshFilter mf, Vector3 from, Quaternion was, Vector3 half, Vector3 to, Quaternion turn)
        {
            var mesh = mf.sharedMesh; var v = mesh.vertices; var n = mesh.normals; var by = turn * Quaternion.Inverse(was); int moved = 0;
            for (int i = 0; i < v.Length; i++)
            {
                var p = Quaternion.Inverse(was) * (v[i] - from);
                if (Mathf.Abs(p.x) > half.x || p.y > half.y || Mathf.Abs(p.z) > half.z) continue;
                v[i] = to + by * (v[i] - from); if (n.Length == v.Length) n[i] = by * n[i];
                moved++;
            }
            if (moved == 0) return 0;
            mesh.vertices = v; if (n.Length == v.Length) mesh.normals = n;
            mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
            return moved;
        }

        [MenuItem("Sidney Harbor/Sidney Bookstore/Refit the saved room (SH-077)")]
        public static void RefitBookstore()
        {
            var log = new List<string>(); bool ok = false;
            try
            {
                var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                toy = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Town/Generated/M_InteriorToy.mat");
                if (!toy) throw new InvalidOperationException("interior material missing");
                var store = Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(s => s.id == SidBookstore.StoreId && s.room);
                var room = store.room.transform; var shell = room.Find("Shell");
                var exit = room.GetComponentsInChildren<SidInteractable>(true).First(i => i.kind == SidKind.Door && i.target == store.outside);
                var r = RoomFromShell(shell, 0);
                r = RoomFromShell(shell, r.frame.inverse.MultiplyPoint3x4(exit.transform.position).x);
                Vector3 Lp(Transform t) => r.frame.inverse.MultiplyPoint3x4(t.position);
                log.Add("room " + (2 * r.hw).ToString("F2") + " x " + (2 * r.hd).ToString("F2") + ", door at x " + r.doorX.ToString("F2"));

                // 1. nowhere to sit
                foreach (var t in RoomPieces(room).Where(t => t.name.StartsWith("furn_chair") || t.name.StartsWith("furn_armchair")).ToList())
                { log.Add("removed " + t.name + " at " + Lp(t).ToString("F2")); Object.DestroyImmediate(t.gameObject); }
                var seats = room.GetComponentsInChildren<SidInteractable>(true).Where(i => i.seat).ToList();
                if (seats.Count > 0) throw new Exception(seats.Count + " seats are left: " + string.Join(", ", seats.Select(s => s.transform.parent.name + "/" + s.name)));
                foreach (var c in room.GetComponentsInChildren<SidExtra>(true)) log.Add("NOTE a townsperson in the room: " + c.name + " at " + Lp(c.transform).ToString("F2"));

                // 2. the counter and its register at the front on the left, sideways, with its collider, its point and the
                // keeper's spot (from wherever and however it stands now)
                var fittings = room.Find("Fittings").GetComponent<MeshFilter>();
                if (!AssetDatabase.GetAssetPath(fittings.sharedMesh).StartsWith("Assets/")) throw new Exception("the fittings are not a saved mesh");
                var counter = room.Find("Counter"); var from = Lp(counter); from.y = 0;
                var keeper = store.keeperSpot ? store.keeperSpot : room.Find("Keeper");
                var shop = room.GetComponentsInChildren<SidInteractable>(true).First(i => i.kind == SidKind.Shop && i.id == store.id);
                var back = Lp(keeper) - from; back.y = 0;
                var was = Quaternion.LookRotation(-back.normalized); var to = BookCounter(r); var turn = BookCounterTurn(r);
                if ((to - from).magnitude > 0.01f || Quaternion.Angle(was, turn) > 1)
                {
                    int moved = Place(fittings, from, was, new Vector3(1.6f, 1.6f, 0.5f), to, turn);
                    if (moved == 0) throw new Exception("no counter in the fittings");
                    log.Add("counter " + from.ToString("F2") + " turned " + was.eulerAngles.y.ToString("F0") + " to " + to.ToString("F2") + " turned " + turn.eulerAngles.y.ToString("F0") + " (" + moved + " vertices)");
                }
                else log.Add("the counter is in its place already");
                counter.SetPositionAndRotation(r.frame.MultiplyPoint3x4(to + Vector3.up * 0.5f), r.frame.rotation);
                counter.GetComponent<BoxCollider>().size = new Vector3(BookCounterDeep, 1.0f, 2.9f);
                keeper.SetPositionAndRotation(r.frame.MultiplyPoint3x4(to + turn * Vector3.back * BookKeeper + Vector3.up * 0.02f), r.frame.rotation * turn);
                shop.transform.position = r.frame.MultiplyPoint3x4(to + turn * Vector3.forward * BookCustomer + Vector3.up);
                log.Add("keeper at " + Lp(keeper).ToString("F2") + ", the shop's point at " + Lp(shop.transform).ToString("F2"));

                // 3. the author's books on the tables, in place of the reading lamps
                var mb = new MB(); var fronts = new MB(); int n = 0;
                foreach (var t in room.Cast<Transform>().Where(t => t.name == "Table").OrderBy(t => Lp(t).z).ToList())
                {
                    var tc = Lp(t); tc.y = 0;
                    log.Add("table at " + tc.ToString("F2") + ": " + Cut(fittings, new Bounds(tc + new Vector3(0, 1.05f, 0), new Vector3(0.9f, 0.58f, 1.7f))) + " triangles of lamps and papers removed");
                    TheaDisplay(mb, fronts, tc, n++);
                }
                if (n == 0) throw new Exception("no tables");
                Directory.CreateDirectory(BookDir); AssetDatabase.Refresh();
                Release(room.Cast<Transform>().Where(t => t.name == BookDisplay || t.name == BookCovers).ToList());
                emitDir = BookDir; meshCount = 0;
                Emit(mb, BookDisplay, room, r.frame);
                Emit(fronts, BookCovers, room, r.frame, TheaCovers(), false);
                log.Add(TheaTitles.Length + " covers on the books: " + string.Join(", ", TheaTitles.Select(t => t.file)));
                log.AddRange(SolidFittings(room, r));
                DropUnreused();

                // 4. where people can walk
                Physics.SyncTransforms();
                var nav = Object.FindAnyObjectByType<SidNavMesh>();
                if (!nav) throw new Exception("no navigation loader in the saved scene");
                var hidden = SidneyHousing.PrepareNavBake();
                try { nav.data = SidneyGameBuilder.BakeNavMesh(); }
                finally { SidneyHousing.RestoreNavBake(hidden); }
                EditorUtility.SetDirty(nav);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                log.Add("OK, scene saved"); ok = true;
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            finally { emitDir = GenDir; reusable.Clear(); }
            Directory.CreateDirectory("Reports/Sidney/Bookstore");
            File.WriteAllLines("Reports/Sidney/Bookstore/refit.txt", log);
            RefitDone(ok);
        }
    }
}
