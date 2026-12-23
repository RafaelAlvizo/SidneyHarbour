using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in check of the Sidney Library's fixed view (-sidneyLibraryViewAudit &lt;folder&gt; -sidneySaveDir &lt;folder&gt;
    /// -sidneyClickMove; folders without spaces), in the real game: going in through the street door puts the camera in
    /// its fixed place with the whole room in the picture; it cannot be turned, zoomed or moved; the room is shown open;
    /// the author's books on the middle island bookcase answer a click on themselves with the library's one action
    /// (Thea's Books: the author's page of books, opened once; a stand-in takes the address, so no browser opens here)
    /// and nothing beside them does; before any click the card beside the pointer says where it leads; the sign stands
    /// over the books; the other shelves, the seats and the floor play as before; the Exit button goes back to Beacon
    /// Avenue and the Follow camera, the HUD, the room and the collision are as they were.  Writes checks.txt and
    /// pictures (drawn into a 1600 x 900 texture) and quits with 0 when everything passed.</summary>
    public sealed class SidLibraryViewAudit : MonoBehaviour
    {
        const string Flag = "-sidneyLibraryViewAudit";
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors, shot; bool finished;
        RenderTexture screen;
        float basePitch, baseDistance, baseYaw; Vector3 baseOffset;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg(Flag) != null && !FindAnyObjectByType<SidLibraryViewAudit>())
                new GameObject("Library view checks").AddComponent<SidLibraryViewAudit>();
        }

        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg(Flag)); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; SidPlayer.TestInput = Vector3.zero; SidLibrary.OpenLink = null; }
        void Log(string m, string s, LogType t) { if (t == LogType.Error || t == LogType.Exception) { errors++; Write("ERROR " + m + " " + (s ?? "").Split('\n')[0]); } }
        void Write(string line) { lines.Add(line); try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch (IOException) { } }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Info(string label) => Write("INFO " + label);
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(1500); if (!finished) { Check(false, "completes within twenty-five minutes"); Finish(); } }
        void Finish()
        {
            if (finished) return; finished = true;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            int code = failures == 0 && errors == 0 ? 0 : 1;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(code);
#else
            Application.Quit(code);
#endif
        }

        static SidPlayer Pl => SidPlayer.I;
        static SidCamera Cam => SidCamera.I;
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        static string F(float v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        IEnumerator Until(Func<bool> p, float s) { float end = Time.realtimeSinceStartup + s; while (!p() && Time.realtimeSinceStartup < end) yield return null; }

        /// <summary>The picture the camera draws now (without the HUD, or with it: the canvas drawn by the camera for one
        /// frame).  <paramref name="pointAt"/>: the pointer rests on that spot of the world while the picture is taken.</summary>
        IEnumerator Shot(string name, bool hud = false, Vector3? pointAt = null)
        {
            yield return new WaitForSecondsRealtime(0.3f);
            var canvas = hud && SidHUD.I ? SidHUD.I.GetComponentInParent<Canvas>() : null;
            if (canvas) canvas = canvas.rootCanvas;
            RenderMode mode = RenderMode.ScreenSpaceOverlay;
            Cam.cam.targetTexture = screen;
            if (pointAt.HasValue) Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(pointAt.Value);
            if (canvas) { mode = canvas.renderMode; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = Cam.cam; canvas.planeDistance = 1f; yield return null; Canvas.ForceUpdateCanvases(); yield return null; }
            if (pointAt.HasValue) { yield return null; yield return null; yield return null; Canvas.ForceUpdateCanvases(); }
            var view = SidLibraryView.I;
            if (view && view.Active) { view.Pose(Cam.cam.aspect, out var eye, out var rot); Cam.transform.SetPositionAndRotation(eye, rot); }
            Cam.cam.Render();
            var keep = RenderTexture.active; RenderTexture.active = screen;
            var tex = new Texture2D(screen.width, screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, screen.width, screen.height), 0, 0); tex.Apply();
            RenderTexture.active = keep;
            File.WriteAllBytes(Path.Combine(folder, (++shot).ToString("00") + "-" + name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            Pl.Click.TestPointer = null;
            Cam.cam.targetTexture = null;
            if (canvas) { canvas.renderMode = mode; canvas.worldCamera = null; }
            yield return null; yield return null;
        }

        /// <summary>Point at a spot in the world and click there, as the mouse would.</summary>
        IEnumerator ClickAt(Vector3 world)
        {
            Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(world);
            yield return null;
            Pl.Click.TestPress = true;
            yield return null; yield return null;
            Pl.Click.TestPointer = null;
        }
        /// <summary>What the pointer would use at a spot in the world (and whether the link's card is showing meanwhile).</summary>
        IEnumerator HoverAt(Vector3 world, Action<SidInteractable, bool> got)
        {
            Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(world);
            yield return null; yield return null; yield return null;
            var view = SidLibraryView.I;
            got(Pl.Click.Hover, view && view.PreviewShown);
            Pl.Click.TestPointer = null;
            yield return null;
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var opened = new List<string>();
            SidLibrary.OpenLink = url => opened.Add(url);          // (no browser opens while the checks run)
            SidGame.I.NewGame("Library view check", new SidLook());
            yield return new WaitForSecondsRealtime(7);
            yield return Until(() => SidGame.I.Mode == SidGame.GameMode.Play, 30);
            var game = SidGame.I; var world = SidWorld.I;
            world.clockRunning = false; SidSave.State.minutes = 14 * 60;
            screen = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { name = "Library view check" };
            Info("window " + Screen.width + " x " + Screen.height + ", camera " + Cam.cam.pixelWidth + " x " + Cam.cam.pixelHeight);

            Check(SidPov.Click, "point and click play (the way players play)");
            var store = SidStore.Get(SidLibrary.StoreId);
            var view = SidLibraryView.I; var lib = SidLibrary.I;
            Check(store && store.room && store.outside && view && lib, "the Sidney Library has its room, its street door and its fixed view");
            if (!store || !view || !lib) { Finish(); yield break; }
            var room = store.room.transform;
            Vector3 L(float x, float y, float z) => room.TransformPoint(new Vector3(x, y, z));
            var hudRoot = SidHUD.I.transform;
            var streetDoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == store.room && !SidRoom.Of(i.transform));
            Check(streetDoor && view.ExitDoor, "the street door into the library, and the room's door back out");
            if (!streetDoor || !view.ExitDoor) { Finish(); yield break; }
            var books = lib.TheaBooks;
            var shelves = room.GetComponentsInChildren<SidInteractable>(true).Where(i => i.kind == SidKind.Library && i.id == "shelf").ToList();
            Check(books && shelves.Contains(books) && shelves.Count == 6 && Flat(room.InverseTransformPoint(books.transform.position) - SidLibrary.TheaIsland).magnitude < 0.1f,
                "the author's books are the shelf point of the middle island bookcase (" + shelves.Count + " shelf points in the room)");
            if (!books) { Finish(); yield break; }
            Check(books.Prompt.Contains(SidLibrary.TheaBooksLabel), "they are named for what they are: \"" + books.Prompt + "\"");
            Check(SidLibrary.TheaBooksUrl == "https://www.theadueck.com/books", "the link is the author's page of books (" + SidLibrary.TheaBooksUrl + ")");

            // ---- how the camera was before this view: in and out with the view switched off (what leaving must give back)
            var libraryCamera = SidCamera.FixedViews.FirstOrDefault(callback => ReferenceEquals(callback.Target, view));
            view.enabled = false;
            game.PlaceAt(new SidSpawn { pos = store.outside.position, yaw = store.outside.eulerAngles.y + 180 });
            yield return new WaitForSecondsRealtime(1.0f);
            game.Interact(streetDoor);
            yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(1.0f);
            Check(Pl.InInterior && !view.Active && libraryCamera != null && !SidCamera.FixedViews.Contains(libraryCamera) && Vector3.Distance(Cam.transform.position, Pl.transform.position) < 8f, "with the view switched off the library has the Follow camera, as before");
            yield return Shot("before-this-view");
            game.Interact(view.ExitDoor);
            yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(2.5f);
            basePitch = Cam.pitch; baseDistance = Cam.distance; baseOffset = Cam.transform.position - Pl.transform.position; baseYaw = Cam.yaw;
            Info("leaving before this view: camera " + F(baseOffset.magnitude) + " m from the player, looking down " + F(basePitch) + " degrees");
            view.enabled = true;
            yield return null; yield return null;
            int buttonsBefore = hudRoot.GetComponentsInChildren<Button>(true).Length;
            var turns = new[] { "View controls/Button Turn left", "View controls/Button Turn right" }.Select(n => hudRoot.Find(n)).Where(t => t).Select(t => t.GetComponent<CanvasGroup>()).ToArray();

            // ---- on Beacon Avenue, the Follow camera as it is everywhere
            game.PlaceAt(new SidSpawn { pos = store.outside.position, yaw = store.outside.eulerAngles.y + 180 });
            yield return new WaitForSecondsRealtime(1.5f);
            var clear0 = Cam.cam.clearFlags; var bg0 = Cam.cam.backgroundColor; bool occ0 = Cam.cam.useOcclusionCulling;
            Check(!view.Active && Cam.mode == SidCamera.CamMode.Follow && SidClickMove.Areas == null, "on the street the camera is the Follow camera (no fixed view, no click areas)");
            Check(turns.Length == 2 && turns.All(t => !t.gameObject.activeInHierarchy), "on the street the HUD shows no turn arrows (they are Town view's own)");
            var townView = hudRoot.Find(SidLibraryView.TownViewButton);
            Check(townView && townView.gameObject.activeInHierarchy && townView.GetComponentInChildren<Text>().text == SidHudView.TownWords, "and so is its \"Town view\" button");

            // ---- in through the street door
            game.Interact(streetDoor);
            yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(Pl.InInterior && SidRoom.Current == store.room && view.Active, "going in turns the fixed view on");
            view.Pose(Cam.cam.aspect, out var eye, out var rot);
            Check(Vector3.Distance(Cam.transform.position, eye) < 0.01f && Quaternion.Angle(Cam.transform.rotation, rot) < 0.05f && Mathf.Abs(Cam.cam.fieldOfView - SidLibraryView.Fov) < 0.01f,
                "the camera stands in its fixed place (" + room.InverseTransformPoint(Cam.transform.position).ToString("F2") + " in the room, looking down " + F(SidLibraryView.Pitch) + " degrees, lens " + F(Cam.cam.fieldOfView) + ")");
            Check(Cam.mode == SidCamera.CamMode.Follow, "the Follow orbit waits behind it (camera mode still Follow)");
            float hw = SidLibraryView.HalfWidth, hd = SidLibraryView.HalfDepth, h = SidLibraryView.Height;
            bool InPicture(Vector3 w, float edge = 0f) { var v = Cam.cam.WorldToViewportPoint(w); return v.z > 0 && v.x >= edge && v.x <= 1 - edge && v.y >= edge && v.y <= 1 - edge; }
            var corners = new List<Vector3>();
            foreach (float x in new[] { -hw, hw }) foreach (float z in new[] { -hd, hd }) foreach (float y in new[] { 0f, h }) corners.Add(L(x, y, z));
            Check(corners.All(c => InPicture(c)), "the whole room is in the picture (floor, side walls, back wall)");
            Check(InPicture(Pl.transform.position + Vector3.up * 0.8f, 0.03f), "the player is in the picture at the door");
            Check(view.Areas.Count(a => a.action != SidLibraryView.Board) == 1 && view.Areas[0].use == books && view.Areas[0].action == SidLibraryView.TheaBooks && InPicture(room.TransformPoint(view.Areas[0].box.center), 0.1f),
                "one click area for the library's one action (" + SidLibraryView.TheaBooks + "), in the picture");
            var boardPt = room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Library && i.id == "board");
            var boardArea = view.Areas.FirstOrDefault(a => a.action == SidLibraryView.Board);
            Check(boardPt && view.Areas.Count == 2 && boardArea.use == boardPt && InPicture(room.TransformPoint(boardArea.box.center), 0.02f), "and one for the notice board the room already had, in the picture too");
            var parts = SidLibraryView.OpenParts.Select(n => room.Find(n)).ToArray();
            var partR = parts.Select(t => t ? t.GetComponent<MeshRenderer>() : null).ToArray();
            var opens = parts.Select(t => t ? t.Find(SidLibraryView.OpenName) : null).ToArray();
            Check(partR.All(r => r && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) && opens.All(o => o && o.gameObject.activeInHierarchy),
                "the room is shown open: no ceiling and no front wall between the camera and the room (" + opens.Count(o => o) + " of " + parts.Length + " parts)");
            var windowViews = room.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Window view").ToArray();
            var frontViews = windowViews.Where(r => room.InverseTransformPoint(r.bounds.center).z > hd - 0.42f).ToArray();
            Check(frontViews.Length == 2 && frontViews.All(r => r.forceRenderingOff) && windowViews.Except(frontViews).All(r => !r.forceRenderingOff),
                "the street pictures behind the two front windows go with the front wall; the other " + (windowViews.Length - frontViews.Length) + " windows stay");
            var hidden = room.GetComponentsInChildren<Renderer>(true).Where(r => r.forceRenderingOff).Select(r => r.name).ToList();
            Info("not drawn in this view: " + string.Join(", ", hidden.GroupBy(n => n).Select(g => g.Count() + " x " + g.Key)));
            Check(Cam.cam.clearFlags == CameraClearFlags.SolidColor, "a dark backdrop lies round the room");
            yield return Shot("fixed-view");
            yield return Shot("fixed-view-with-hud", true);

            // ---- the camera cannot be moved
            var pos1 = Cam.transform.position; var rot1 = Cam.transform.rotation; float yaw1 = Cam.yaw, pitch1 = Cam.pitch, dist1 = Cam.distance, zoom1 = SidSave.Settings.viewZoom;
            Cam.Turn(90);
            for (int i = 0; i < 12; i++) yield return null;
            Check(Vector3.Distance(Cam.transform.position, pos1) < 0.001f && Quaternion.Angle(Cam.transform.rotation, rot1) < 0.01f, "asking the camera to turn does nothing");
            // (from the aisle beside the middle bookcase: straight in from the door that bookcase is in the way)
            game.PlaceAt(new SidSpawn { pos = L(1.75f, 0.05f, 3.6f), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
            yield return new WaitForSecondsRealtime(0.4f);
            Check(view.Active && Vector3.Distance(Cam.transform.position, pos1) < 0.001f, "being put somewhere else in the room does not move the camera");
            var stood = Pl.transform.position;
            SidPlayer.TestInput = new Vector3(0, 0, 1);
            yield return new WaitForSecondsRealtime(1.0f);
            SidPlayer.TestInput = new Vector3(1, 0, 0);
            yield return new WaitForSecondsRealtime(0.8f);
            SidPlayer.TestInput = Vector3.zero;
            yield return null;
            float walked = Flat(Pl.transform.position - stood).magnitude;
            Check(walked > 1.0f && Vector3.Distance(Cam.transform.position, pos1) < 0.001f && Quaternion.Angle(Cam.transform.rotation, rot1) < 0.01f,
                "walking about (" + F(walked) + " m with the keys) does not move the camera");
            Check(room.InverseTransformPoint(Pl.transform.position).z < room.InverseTransformPoint(stood).z - 0.5f, "the up key walks into the picture (towards the back of the room)");
            Check(Mathf.Abs(Cam.yaw - yaw1) < 0.01f && Mathf.Abs(Cam.pitch - pitch1) < 0.01f && Mathf.Abs(Cam.distance - dist1) < 0.01f && Mathf.Abs(SidSave.Settings.viewZoom - zoom1) < 0.0001f,
                "the Follow orbit is untouched meanwhile (heading, angle, distance, zoom)");
            Check(turns.All(t => t.alpha < 0.01f && !t.blocksRaycasts && !t.interactable), "the HUD's turn arrows step aside (nothing to turn)");
            var hints = hudRoot.Cast<Transform>().Select(c => c.GetComponent<Text>()).Where(t => t).Select(t => t.text).ToList();
            Check(hints.Contains(SidLibraryView.Hint) && !hints.Any(t => t.Contains("turns the view")), "the HUD's hint line speaks of this room (no turning or zooming the view)");

            // ---- the Exit button, and no other new button
            var exit = view.ExitButton;
            bool OnScreen(RectTransform r)
            {
                if (!r) return false;
                var cs = new Vector3[4]; r.GetWorldCorners(cs); var hc = new Vector3[4]; ((RectTransform)hudRoot).GetWorldCorners(hc);
                return cs.All(c => c.x >= hc[0].x - 0.5f && c.x <= hc[2].x + 0.5f && c.y >= hc[0].y - 0.5f && c.y <= hc[2].y + 0.5f);
            }
            Check(exit && exit.gameObject.activeInHierarchy && exit.interactable && exit.GetComponentInChildren<Text>().text == "Exit" && OnScreen((RectTransform)exit.transform), "an Exit button is on the HUD, on screen");
            int buttonsNow = hudRoot.GetComponentsInChildren<Button>(true).Length;
            Check(buttonsNow == buttonsBefore + 1, "Exit is the only button added (" + buttonsBefore + " HUD buttons before, " + buttonsNow + " now): no button for the books");
            Check(townView && !townView.gameObject.activeInHierarchy, "the \"Town view\" button is not shown in the library");
            // of the buttons at the edges of the picture (the view's own row), Exit is the only one left
            var row = hudRoot.Find("View controls");
            var rowShown = row ? row.GetComponentsInChildren<Button>(false).Where(b => { var g = b.GetComponent<CanvasGroup>(); return !g || g.alpha > 0.01f; }).Select(b => b.name).ToList() : new List<string>();
            Check(row && rowShown.Count == 0, "none of the HUD's view buttons is shown: Exit is the only one (" + (rowShown.Count == 0 ? "none" : string.Join(", ", rowShown)) + ")");

            // ---- the sign on the end of the author's bookcase (the end that faces the door and the camera)
            var sign = lib.Sign;
            var words = sign ? sign.GetComponentInChildren<TextMesh>(true) : null;
            string inscription = words ? words.text.Replace("\n", " ") : "";
            Check(sign && sign.gameObject.activeInHierarchy && inscription == SidLibrary.TheaSignText && inscription == "Thea Dueck's collection", "a sign with the inscription \"" + inscription + "\"");
            if (sign && words)
            {
                // the whole sign (its board and its words) lies on that end of the bookcase: no wider than the bookcase,
                // between the floor and the top deck, and nowhere else in the room
                var island = SidLibrary.TheaIsland; var isl = SidLibrary.TheaIslandSize; float end = island.z + isl.z / 2;
                var box = new Bounds(room.InverseTransformPoint(sign.position), Vector3.zero);
                foreach (var r in sign.GetComponentsInChildren<Renderer>(true))
                {
                    var lb = r.localBounds;
                    foreach (float sx in new[] { -1f, 1f }) foreach (float sy in new[] { -1f, 1f }) foreach (float sz in new[] { -1f, 1f })
                        box.Encapsulate(room.InverseTransformPoint(r.transform.TransformPoint(lb.center + Vector3.Scale(lb.extents, new Vector3(sx, sy, sz)))));
                }
                Check(box.min.x >= island.x - isl.x / 2 - 0.001f && box.max.x <= island.x + isl.x / 2 + 0.001f && box.min.y >= 0.1f && box.max.y <= isl.y + 0.001f && box.min.z >= end - 0.01f && box.max.z <= end + 0.1f,
                    "the sign fits on the front end of the middle bookcase (" + box.min.ToString("F2") + " .. " + box.max.ToString("F2") + " in the room)");
                var wb = words.GetComponent<Renderer>().localBounds;
                Check(wb.size.x > 0.4f && wb.size.x <= SidLibrary.SignSize.x - 0.08f && wb.size.y <= SidLibrary.SignSize.y - 0.08f, "its words fit on its board (" + F(wb.size.x) + " x " + F(wb.size.y) + " m on " + F(SidLibrary.SignSize.x) + " x " + F(SidLibrary.SignSize.y) + ")");
                var a = Cam.cam.WorldToScreenPoint(words.transform.TransformPoint(wb.center - wb.extents)); var b = Cam.cam.WorldToScreenPoint(words.transform.TransformPoint(wb.center + wb.extents));
                Info("the inscription is " + F(Mathf.Abs(b.x - a.x)) + " x " + F(Mathf.Abs(b.y - a.y)) + " px in the picture");
                Check(InPicture(sign.position, 0.05f) && Vector3.Dot(words.transform.forward, Cam.transform.forward) > 0.5f, "it faces the camera, in the picture");
                Check(sign.GetComponentsInChildren<Collider>(true).Length == 0 && !hudRoot.GetComponentsInChildren<Text>(true).Any(t => t.text.Contains("collection")), "it is part of the room (nothing on the HUD, nothing in the way of a click)");
                // nothing stands over the reading table at the back any more
                Check(box.min.z > 2.0f, "the reading area at the back is clear of it");
            }

            // ---- Thea's Books: pointing names the books and says where a click leads; a click opens the link, once
            var uses = new List<SidInteractable>();
            SidGame.Handlers.TryGetValue(SidKind.Library, out var libraryHandler);
            SidGame.Handlers[SidKind.Library] = it => { uses.Add(it); libraryHandler?.Invoke(it); };
            var area = view.Areas[0]; var bc = area.box.center; var be = area.box.extents;
            {
                var inside = new List<Vector3> { bc + new Vector3(0, be.y, 0), bc + new Vector3(0, 0, be.z) };
                foreach (float sx in new[] { -0.8f, 0.8f }) foreach (float sz in new[] { -0.85f, 0.85f }) inside.Add(bc + new Vector3(sx * be.x, be.y, sz * be.z));       // the stacks on top
                foreach (float sx in new[] { -0.8f, 0.8f }) foreach (float sy in new[] { -0.8f, 0.8f }) inside.Add(bc + new Vector3(sx * be.x, sy * be.y, be.z));       // the end that faces the camera
                int on = 0, told = 0;
                foreach (var p in inside)
                {
                    SidInteractable got = null; bool card = false; yield return HoverAt(room.TransformPoint(p), (g, c) => { got = g; card = c; });
                    if (got == books) on++; if (card) told++;
                }
                Check(on == inside.Count, "pointing anywhere on the books names them (" + on + " of " + inside.Count + " points: \"" + books.Prompt + "\")");
                Check(told == inside.Count, "and the card beside the pointer says where a click leads, before any click (" + told + " of " + inside.Count + ")");
                var outside = new List<Vector3>();
                foreach (float sx in new[] { -1f, 1f }) { outside.Add(bc + new Vector3(sx * (be.x + 0.3f), -be.y, be.z)); outside.Add(bc + new Vector3(sx * (be.x + 0.3f), -be.y, 0)); }
                outside.Add(bc + new Vector3(0, -be.y, be.z + 0.5f));
                int off = 0, quiet = 0;
                foreach (var p in outside)
                {
                    SidInteractable got = null; bool card = false; yield return HoverAt(room.TransformPoint(p), (g, c) => { got = g; card = c; });
                    if (got != books) off++; if (!card) quiet++;
                }
                Check(off == outside.Count && quiet == outside.Count, "pointing at the floor beside the bookcase does neither (" + off + " and " + quiet + " of " + outside.Count + ")");
                var texts = view.Preview ? view.Preview.GetComponentsInChildren<Text>(true).Select(t => t.text).ToList() : new List<string>();
                Check(texts.Contains(SidLibrary.TheaBooksSite) && texts.Any(t => t.Contains("web browser")) && texts.Any(t => t.Contains("website")), "the card names the website and says it opens in the web browser (" + string.Join(" / ", texts) + ")");
                Check(opened.Count == 0 && uses.Count == 0, "pointing alone opens nothing");
                yield return Shot("pointing-at-the-books", true, room.TransformPoint(bc + new Vector3(0, be.y, 0.4f)));
            }
            foreach (var start in new[] { new Vector3(1.75f, 0.05f, 3.6f), new Vector3(-5.5f, 0.05f, -1.0f) })
            {
                if (Pl.IsSeated) Pl.Stand();
                game.PlaceAt(new SidSpawn { pos = room.TransformPoint(start), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
                yield return new WaitForSecondsRealtime(0.4f);
                opened.Clear(); uses.Clear(); int links0 = SidLibrary.LinksOpened;
                var from = Pl.transform.position;
                yield return ClickAt(room.TransformPoint(bc + new Vector3(0, be.y, 0.3f)));
                Check(Pl.Click.Using == books || uses.Contains(books), "a click on the books sets off towards them (from " + start.ToString("F1") + ")");
                yield return Until(() => uses.Count > 0, 16);
                yield return new WaitForSecondsRealtime(0.5f);
                float gone = Flat(Pl.transform.position - from).magnitude, near = Flat(Pl.transform.position - books.transform.position).magnitude;
                Check(uses.Count == 1 && uses[0] == books && opened.Count == 1 && opened[0] == SidLibrary.TheaBooksUrl && SidLibrary.LinksOpened == links0 + 1 && SidLibrary.LastLink == SidLibrary.TheaBooksUrl,
                    "the click opens " + SidLibrary.TheaBooksUrl + ", once (" + opened.Count + " opened, " + uses.Count + " used; walked " + F(gone) + " m, " + F(near) + " m from the books)");
                Check(game.Mode == SidGame.GameMode.Play && !SidWindows.HasOpen && view.Active, "the game plays on behind the browser (no window, the same view)");
            }
            yield return Shot("after-the-click", true);

            // ---- where the click area is, drawn over the picture
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(room, false); g.transform.localPosition = area.box.center; g.transform.localRotation = Quaternion.identity; g.transform.localScale = area.box.size;
                g.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Sprites/Default")) { color = new Color(1f, 0.15f, 0.15f, 0.4f) };
                yield return Shot("click-area");
                Destroy(g);
                yield return null;
            }

            // ---- the rest of the room plays as before: the other shelves, the desk, the board, a seat, the floor
            opened.Clear(); uses.Clear();
            foreach (var other in shelves.Where(s => s != books))
            {
                SidInteractable got = null; bool card = true; yield return HoverAt(other.transform.position, (g, c) => { got = g; card = c; });
                Check(got == other && !card && other.verb == "Browse", "another shelf is pointed at as before, with no link (" + (got ? got.Prompt : "nothing") + ")");
            }
            {
                var fiction = shelves.Where(s => s != books).OrderBy(s => Vector3.Distance(s.transform.position, books.transform.position)).First();
                game.PlaceAt(new SidSpawn { pos = L(1.75f, 0.05f, 3.6f), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
                yield return new WaitForSecondsRealtime(0.4f);
                yield return ClickAt(fiction.transform.position);
                yield return Until(() => uses.Count > 0, 16);
                yield return new WaitForSecondsRealtime(0.3f);
                Check(uses.Count == 1 && uses[0] == fiction && opened.Count == 0, "a click on the next bookcase (" + fiction.label + ") is its own note, and opens no link (" + uses.Count + " used, " + opened.Count + " opened)");
            }
            {
                var it = room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Library && i.id == "desk");
                SidInteractable got = null; bool card = true;
                if (it) yield return HoverAt(it.transform.position, (g, c) => { got = g; card = c; });
                Check(it && got == it && !card, "the desk is still clicked as before (" + (got ? got.Prompt : "nothing") + ")");
            }

            // ---- the notice board (the Mystery Club's board): on the east wall now, where this picture shows it
            {
                var at = SidLibrary.BoardCentre;
                var pictures = room.Find("Library wall pictures"); var shown = pictures ? pictures.Find(SidLibraryView.OpenName) : null;
                var mesh = shown ? shown.GetComponent<MeshFilter>().sharedMesh : null;
                Check(mesh && mesh.bounds.max.x > at.x - 0.05f && mesh.bounds.max.z < hd - 0.3f && shown.gameObject.activeInHierarchy && !shown.GetComponent<Renderer>().forceRenderingOff,
                    "the notice board hangs on the east wall and is drawn in this view (the pictures reach x " + (mesh ? F(mesh.bounds.max.x) : "?") + ", none on the front wall)");
                Check(InPicture(room.TransformPoint(at)) && Vector3.Dot(room.TransformDirection(Vector3.left), room.TransformPoint(at) - Cam.transform.position) < 0, "its face is turned towards the camera, in the picture");
                var plates = room.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Text MYSTERY CLUB" || (r.transform.parent && r.transform.parent.name == "Mystery Club plaque")).ToList();
                Check(plates.Count == 2 && plates.All(r => !r.forceRenderingOff && r.gameObject.activeInHierarchy && Mathf.Abs(room.InverseTransformPoint(r.bounds.center).z - at.z) < 0.1f && room.InverseTransformPoint(r.bounds.center).x > at.x - 0.2f),
                    "the Mystery Club's name plate hangs over it there (" + plates.Count + " parts)");
                Check(Vector3.Distance(room.InverseTransformPoint(boardPt.transform.position), SidLibrary.BoardPoint) < 0.01f, "its prompt stands on the floor in front of it (" + room.InverseTransformPoint(boardPt.transform.position).ToString("F2") + ")");
                var bb = boardArea.box; int on = 0, asked = 0;
                foreach (float sy in new[] { -0.8f, 0f, 0.8f }) foreach (float sz in new[] { -0.8f, 0f, 0.8f })
                {
                    SidInteractable got = null; yield return HoverAt(room.TransformPoint(bb.center + new Vector3(-bb.extents.x, sy * bb.extents.y, sz * bb.extents.z)), (g, c) => got = g);
                    asked++; if (got == boardPt) on++;
                }
                Check(on == asked, "pointing anywhere on the board names it (" + on + " of " + asked + " points: \"" + boardPt.Prompt + "\")");
                // a click on it walks up and opens it (the club's own board is not opened here: its handler is stood in for)
                game.PlaceAt(new SidSpawn { pos = L(1.75f, 0.05f, 3.6f), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
                yield return new WaitForSecondsRealtime(0.4f);
                var real = SidGame.Handlers[SidKind.Library]; var boardUses = new List<SidInteractable>();
                SidGame.Handlers[SidKind.Library] = it => boardUses.Add(it);
                yield return ClickAt(room.TransformPoint(bb.center + new Vector3(-bb.extents.x, 0, 0)));
                yield return Until(() => boardUses.Count > 0, 16);
                yield return new WaitForSecondsRealtime(0.3f);
                SidGame.Handlers[SidKind.Library] = real;
                Check(boardUses.Count == 1 && boardUses[0] == boardPt && opened.Count == 0, "a click on the board walks up to it and opens it, once (" + boardUses.Count + " used; the player " + F(Flat(Pl.transform.position - boardPt.transform.position).magnitude) + " m from its prompt)");
                yield return Shot("the-board-corner", true, room.TransformPoint(bb.center + new Vector3(-bb.extents.x, 0, 0)));
            }
            var seat = room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Library && i.id == "seat" && !i.occupied);
            if (seat)
            {
                SidInteractable got = null; yield return HoverAt(seat.transform.position, (g, c) => got = g);
                Check(got == seat, "a seat is still clicked as before (" + (got ? got.Prompt : "nothing") + ")");
            }
            if (libraryHandler != null) SidGame.Handlers[SidKind.Library] = libraryHandler; else SidGame.Handlers.Remove(SidKind.Library);
            if (Pl.IsSeated) Pl.Stand();
            game.PlaceAt(new SidSpawn { pos = L(1.75f, 0.05f, 3.6f), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
            yield return new WaitForSecondsRealtime(0.4f);
            foreach (var spot in new[] { L(-1.75f, 0, 3.4f), L(1.75f, 0, -1.6f) })
            {
                yield return ClickAt(spot);
                yield return Until(() => !Pl.Click.Active, 12);
                yield return new WaitForSecondsRealtime(0.2f);
                Check(Flat(Pl.transform.position - spot).magnitude < 0.5f, "a click on the floor walks there (" + room.InverseTransformPoint(spot).ToString("F1") + ": " + F(Flat(Pl.transform.position - spot).magnitude) + " m off)");
            }
            {
                // the door stands in the wall that is not drawn: a click where it is walks to the floor there and does not leave
                var doorAt = view.ExitDoor.transform.position;
                SidInteractable got = view.ExitDoor; yield return HoverAt(doorAt, (g, c) => got = g);
                Check(got != view.ExitDoor, "the door in the open front wall is not clicked through the air (Exit leaves)");
            }
            yield return Shot("walked-about", true);

            // ---- Exit: back on Beacon Avenue, everything as it was
            exit.onClick.Invoke();
            yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(2.5f);
            Check(!Pl.InInterior && !SidRoom.Current && Vector3.Distance(Pl.transform.position, store.outside.position) < 1.5f, "Exit puts you back on Beacon Avenue, at the library's door");
            yield return CheckRestored("after Exit", view, partR, opens, windowViews, turns, clear0, bg0, occ0, room);
            yield return Shot("street-after", true);

            // ---- in again, and out through the door itself
            game.Interact(streetDoor);
            yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(1.0f);
            Check(view.Active && Vector3.Distance(Cam.transform.position, pos1) < 0.01f, "going in again: the same fixed view");
            game.Interact(view.ExitDoor);
            yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(2.5f);
            yield return CheckRestored("after leaving by the door", view, partR, opens, windowViews, turns, clear0, bg0, occ0, room);

            Check(opened.Count == 0, "nothing else opened a link (" + opened.Count + ")");
            Check(errors == 0, "no errors while playing (" + errors + ")");
            Finish();
        }

        IEnumerator CheckRestored(string when, SidLibraryView view, MeshRenderer[] partR, Transform[] opens, Renderer[] windowViews, CanvasGroup[] turns,
            CameraClearFlags clear0, Color bg0, bool occ0, Transform room)
        {
            Check(!view.Active && SidClickMove.Areas == null && Cam.mode == SidCamera.CamMode.Follow && Cam.target == Pl.transform, when + ": the fixed view is off and the camera follows the player");
            float back = Vector3.Distance(Cam.transform.position, Pl.transform.position);
            var vp = Cam.cam.WorldToViewportPoint(Pl.transform.position + Vector3.up);
            Check(back < 14f && vp.z > 0 && vp.x > 0.25f && vp.x < 0.75f && vp.y > 0.1f && vp.y < 0.9f, when + ": the Follow camera is behind the player again (" + F(back) + " m back, the player in the middle of the picture)");
            Check(Mathf.Abs(Cam.cam.fieldOfView - SidPov.Follow.fov) < 1.5f, when + ": the Follow lens is back (" + F(Cam.cam.fieldOfView) + ")");
            var offset = Cam.transform.position - Pl.transform.position;
            Check(Mathf.Abs(Cam.pitch - basePitch) < 3f && Mathf.Abs(Cam.distance - baseDistance) < 0.3f && Mathf.Abs(Mathf.DeltaAngle(Cam.yaw, baseYaw)) < 3f && Vector3.Distance(offset, baseOffset) < 0.8f,
                when + ": the camera is where leaving put it before this view (" + F(Cam.pitch) + " / " + F(basePitch) + " degrees, " + F(Cam.distance) + " / " + F(baseDistance) + " m, " + F(Vector3.Distance(offset, baseOffset)) + " m apart)");
            Check(Cam.cam.clearFlags == clear0 && Cam.cam.backgroundColor == bg0 && Cam.cam.useOcclusionCulling == occ0, when + ": the sky and the town's occlusion are back");
            Check(partR.All(r => r && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On) && opens.All(o => o && !o.gameObject.activeSelf) && windowViews.All(r => !r.forceRenderingOff)
                && !room.GetComponentsInChildren<Renderer>(true).Any(r => r.forceRenderingOff), when + ": the room is whole again (ceiling, front wall, windows, notice board)");
            Check(room.Cast<Transform>().Where(t => t.name == "Ceiling" || t.name == "Wall").All(t => t.gameObject.layer != 2), when + ": the room's collision boxes are on their own layer again");
            Check(turns.All(t => t.alpha > 0.5f && t.blocksRaycasts && t.interactable && !t.gameObject.activeInHierarchy), when + ": the turn arrows are the HUD's again (shown in Town view only)");
            var townView = SidHUD.I.transform.Find(SidLibraryView.TownViewButton);
            Check(townView && townView.gameObject.activeInHierarchy && townView.GetComponent<Button>().interactable && townView.GetComponentInChildren<Text>().text == SidHudView.TownWords, when + ": the \"Town view\" button is back");
            Check(SidHUD.I.transform.Cast<Transform>().Select(c => c.GetComponent<Text>()).Any(t => t && t.text == SidControls.HudHintPointing), when + ": the HUD's own hint line is back");
            Check(view.ExitButton && !view.ExitButton.gameObject.activeInHierarchy && !view.PreviewShown, when + ": the Exit button and the link's card are gone");
            // the camera turns again
            float yaw = Cam.yaw; Cam.Turn(45);
            yield return new WaitForSecondsRealtime(0.8f);
            Check(Mathf.Abs(Mathf.DeltaAngle(yaw, Cam.yaw)) > 30f, when + ": the camera turns again (" + F(Mathf.DeltaAngle(yaw, Cam.yaw)) + " degrees)");
        }
    }
}
