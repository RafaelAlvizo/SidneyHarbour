using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in check of The Harbour Lights' fixed view (-sidneyRestaurantViewAudit &lt;folder&gt; -sidneySaveDir &lt;folder&gt;
    /// -sidneyClickMove; folders without spaces), in the real game.  First how leaving the room left the camera
    /// before this view (the view switched off); then, with it on: going in through the street door puts the camera in
    /// its fixed place with the whole room in the picture; it cannot be turned, zoomed or moved; the room is shown
    /// open; the HUD shows Exit in its corner and no camera buttons; clicks on the floor still walk there (also where the
    /// pointer crosses the hidden door) and the room's things are clicked as before; Exit goes back to the street, and the
    /// camera, the HUD, the room and its collision are as they were; the same again leaving by the door.  Morning Tide
    /// keeps its own view meanwhile.  Writes checks.txt and pictures (drawn into a 1600 x 900 texture, so it runs in
    /// batch mode too) and quits with 0 when everything passed.</summary>
    public sealed class SidRestaurantViewAudit : MonoBehaviour
    {
        const string Flag = "-sidneyRestaurantViewAudit";
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors, shot; bool finished;
        RenderTexture screen;
        float basePitch, baseDistance, baseYaw; Vector3 baseOffset;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg(Flag) != null && !FindAnyObjectByType<SidRestaurantViewAudit>())
                new GameObject("Harbour Lights view checks").AddComponent<SidRestaurantViewAudit>();
        }

        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg(Flag)); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; SidPlayer.TestInput = Vector3.zero; }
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

        /// <summary>The picture the camera draws now (without the HUD, or with it: the canvas drawn by the camera for one frame).</summary>
        IEnumerator Shot(string name, bool hud = false)
        {
            yield return new WaitForSecondsRealtime(0.3f);
            var canvas = hud && SidHUD.I ? SidHUD.I.GetComponentInParent<Canvas>() : null;
            if (canvas) canvas = canvas.rootCanvas;
            RenderMode mode = RenderMode.ScreenSpaceOverlay;
            // (the camera draws into the texture only for this picture: in batch mode nothing else draws the town)
            Cam.cam.targetTexture = screen;
            if (canvas) { mode = canvas.renderMode; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = Cam.cam; canvas.planeDistance = 1f; yield return null; Canvas.ForceUpdateCanvases(); yield return null; }
            var view = SidRestaurantView.I;
            if (view && view.Active) { view.Pose(Cam.cam.aspect, out var eye, out var rot); Cam.transform.SetPositionAndRotation(eye, rot); }
            Cam.cam.Render();
            var keep = RenderTexture.active; RenderTexture.active = screen;
            var tex = new Texture2D(screen.width, screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, screen.width, screen.height), 0, 0); tex.Apply();
            RenderTexture.active = keep;
            File.WriteAllBytes(Path.Combine(folder, (++shot).ToString("00") + "-" + name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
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

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            SidGame.I.NewGame("Harbour Lights view check", new SidLook());
            yield return new WaitForSecondsRealtime(7);
            yield return Until(() => SidGame.I.Mode == SidGame.GameMode.Play, 30);
            var game = SidGame.I; var world = SidWorld.I;
            world.clockRunning = false; SidSave.State.minutes = 14 * 60;
            screen = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { name = "Harbour Lights view check" };

            Check(SidPov.Click, "point and click play (the way players play)");
            var store = SidStore.Get(SidRestaurant.StoreId);
            var view = SidRestaurantView.I;
            Check(store && store.room && store.outside && view && view.Store == store && store.label == SidRestaurant.VenueName, "The Harbour Lights has its room, its street door and its fixed view");
            if (!store || !view) { Finish(); yield break; }
            var room = store.room.transform;
            var frame = view.Frame;      // (the room's own frame: the middle of its floor, +z towards the door)
            Vector3 L(float x, float y, float z) => frame.TransformPoint(new Vector3(x, y, z));
            var hudRoot = SidHUD.I.transform;
            var streetDoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == store.room && !SidRoom.Of(i.transform));
            Check(streetDoor && view.ExitDoor, "the street door into the restaurant, and the room's door back out");
            if (!streetDoor || !view.ExitDoor) { Finish(); yield break; }
            var turns = new[] { "View controls/Button Turn left", "View controls/Button Turn right" }.Select(n => hudRoot.Find(n)).Where(t => t).Select(t => t.GetComponent<CanvasGroup>()).ToArray();
            var townView = hudRoot.Find("View controls/Button View");

            // ---- how the camera was before this view: in and out with the view switched off (what leaving must give back)
            view.enabled = false;
            game.PlaceAt(new SidSpawn { pos = store.outside.position, yaw = store.outside.eulerAngles.y + 180 });
            yield return new WaitForSecondsRealtime(1.0f);
            game.Interact(streetDoor);
            yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(1.0f);
            Check(Pl.InInterior && SidRoom.Current == store.room && !view.Active && Vector3.Distance(Cam.transform.position, Pl.transform.position) < 8f, "with the view switched off the restaurant has the Follow camera, as before");
            game.Interact(view.ExitDoor);
            yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(2.5f);
            basePitch = Cam.pitch; baseDistance = Cam.distance; baseOffset = Cam.transform.position - Pl.transform.position; baseYaw = Cam.yaw;
            Info("leaving before this view: camera " + F(baseOffset.magnitude) + " m from the player, looking down " + F(basePitch) + " degrees");
            view.enabled = true;
            yield return null; yield return null;
            int buttonsBefore = hudRoot.GetComponentsInChildren<Button>(true).Length;

            // ---- on the street, the Follow camera as it is everywhere
            game.PlaceAt(new SidSpawn { pos = store.outside.position, yaw = store.outside.eulerAngles.y + 180 });
            yield return new WaitForSecondsRealtime(1.5f);
            var clear0 = Cam.cam.clearFlags; var bg0 = Cam.cam.backgroundColor; bool occ0 = Cam.cam.useOcclusionCulling;
            Check(!view.Active && Cam.mode == SidCamera.CamMode.Follow && SidClickMove.Areas == null, "on the street the camera is the Follow camera (no fixed view)");
            Check(turns.Length == 2 && turns.All(t => t.alpha > 0.5f && t.blocksRaycasts) && townView && townView.gameObject.activeInHierarchy, "on the street the HUD's turn arrows and Town view are there");

            // ---- in through the street door
            game.Interact(streetDoor);
            yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(Pl.InInterior && SidRoom.Current == store.room && view.Active, "going in turns the fixed view on");
            view.Pose(Cam.cam.aspect, out var eye, out var rot);
            Check(Vector3.Distance(Cam.transform.position, eye) < 0.01f && Quaternion.Angle(Cam.transform.rotation, rot) < 0.05f && Mathf.Abs(Cam.cam.fieldOfView - view.Fov) < 0.01f,
                "the camera stands in its fixed place (" + frame.InverseTransformPoint(Cam.transform.position).ToString("F2") + " in the room, looking down " + F(view.Pitch) + " degrees, lens " + F(Cam.cam.fieldOfView) + ")");
            Check(Cam.mode == SidCamera.CamMode.Follow, "the Follow orbit waits behind it (camera mode still Follow)");
            float hw = view.HalfWidth, hd = view.HalfDepth, h = view.Height;
            Check(Mathf.Abs(hw - 9) < 0.05f && Mathf.Abs(hd - 6.75f) < 0.05f && Mathf.Abs(h - 4.4f) < 0.05f, "the view reads the room's size from the room (" + F(hw * 2) + " x " + F(hd * 2) + " x " + F(h) + " m)");
            bool InPicture(Vector3 w, float edge = 0f) { var v = Cam.cam.WorldToViewportPoint(w); return v.z > 0 && v.x >= edge && v.x <= 1 - edge && v.y >= edge && v.y <= 1 - edge; }
            var corners = new List<Vector3>();
            foreach (float x in new[] { -hw, hw }) foreach (float z in new[] { -hd, hd }) foreach (float y in new[] { 0f, h }) corners.Add(L(x, y, z));
            Check(corners.All(c => InPicture(c)), "the whole room is in the picture (floor, side walls, back wall)");
            Check(InPicture(Pl.transform.position + Vector3.up * 0.8f, 0.03f), "the player is in the picture at the door");
            var shell = room.Find("Restaurant shell");
            var shellR = shell ? shell.GetComponent<MeshRenderer>() : null;
            var open = shell ? shell.Find("Open room (fixed view)") : null;
            var shadows0 = UnityEngine.Rendering.ShadowCastingMode.On;
            Check(shellR && open && open.gameObject.activeInHierarchy && shellR.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly,
                "the room is shown open: no ceiling and no front wall between the camera and the room");
            Check(Cam.cam.clearFlags == CameraClearFlags.SolidColor, "a dark backdrop lies round the room");
            yield return Shot("fixed-view");
            yield return Shot("fixed-view-with-hud", true);

            // ---- the camera cannot be moved
            var pos1 = Cam.transform.position; var rot1 = Cam.transform.rotation; float yaw1 = Cam.yaw, pitch1 = Cam.pitch, dist1 = Cam.distance, zoom1 = SidSave.Settings.viewZoom;
            Cam.Turn(90);
            for (int i = 0; i < 12; i++) yield return null;
            Check(Vector3.Distance(Cam.transform.position, pos1) < 0.001f && Quaternion.Angle(Cam.transform.rotation, rot1) < 0.01f, "asking the camera to turn does nothing");
            var stood = Pl.transform.position;
            // (up the entrance runner first; sideways if something stands in the way)
            bool up = true;
            SidPlayer.TestInput = new Vector3(0, 0, 1);
            yield return Until(() => Flat(Pl.transform.position - stood).magnitude > 1.0f, 4);
            if (Flat(Pl.transform.position - stood).magnitude < 0.8f)
            {
                up = false; stood = Pl.transform.position;
                SidPlayer.TestInput = new Vector3(1, 0, 0);
                yield return Until(() => Flat(Pl.transform.position - stood).magnitude > 1.0f, 4);
            }
            SidPlayer.TestInput = Vector3.zero;
            yield return null;
            float walked = Flat(Pl.transform.position - stood).magnitude;
            Check(walked > 0.8f && Vector3.Distance(Cam.transform.position, pos1) < 0.001f && Quaternion.Angle(Cam.transform.rotation, rot1) < 0.01f,
                "walking about (" + F(walked) + " m with the keys) does not move the camera");
            var was = Cam.cam.WorldToViewportPoint(stood); var now = Cam.cam.WorldToViewportPoint(Pl.transform.position);
            Check(up ? now.y > was.y + 0.02f : now.x > was.x + 0.02f, up ? "the up key walks up the picture (into the room)" : "the right key walks to the right of the picture");
            Check(Mathf.Abs(Cam.yaw - yaw1) < 0.01f && Mathf.Abs(Cam.pitch - pitch1) < 0.01f && Mathf.Abs(Cam.distance - dist1) < 0.01f && Mathf.Abs(SidSave.Settings.viewZoom - zoom1) < 0.0001f,
                "the Follow orbit is untouched meanwhile (heading, angle, distance, zoom)");

            // ---- the HUD: Exit in its corner, no camera buttons, nothing else new
            Check(turns.All(t => t.alpha < 0.01f && !t.blocksRaycasts && !t.interactable) && townView && !townView.gameObject.activeInHierarchy, "the HUD's turn arrows and Town view step aside (nothing to turn, no town to look over)");
            var hints = hudRoot.Cast<Transform>().Select(c => c.GetComponent<Text>()).Where(t => t).Select(t => t.text).ToList();
            Check(hints.Contains(view.Hint) && !hints.Any(t => t.Contains("turns the view")), "the HUD's hint line speaks of this room (no turning or zooming the view)");
            var exit = view.ExitButton;
            var exitRect = exit ? (RectTransform)exit.transform : null;
            Check(exit && exit.gameObject.activeInHierarchy && exit.interactable && exit.GetComponentInChildren<Text>().text == "Exit", "an Exit button is on the HUD");
            Check(exitRect && exitRect.anchorMin == new Vector2(1, 0) && exitRect.anchorMax == new Vector2(1, 0) && Mathf.Abs(exitRect.anchoredPosition.x + 28) < 0.5f && Mathf.Abs(exitRect.anchoredPosition.y - 24) < 0.5f
                && Mathf.Abs(exitRect.rect.width - 166) < 0.5f && Mathf.Abs(exitRect.rect.height - 56) < 0.5f, "Exit stands in the bottom right corner (166 x 56), as in Morning Tide");
            int buttonsNow = hudRoot.GetComponentsInChildren<Button>(true).Length;
            Check(buttonsNow == buttonsBefore + 1, "Exit is the only button added (" + buttonsBefore + " HUD buttons before, " + buttonsNow + " now)");
            var cafe = SidCoffeeShopView.I;
            Check(!cafe || (!cafe.Active && (!cafe.ExitButton || !cafe.ExitButton.gameObject.activeInHierarchy)), "Morning Tide's own view is not on in here");

            // ---- the room plays as before: the floor (also where the pointer crosses the hidden door), the things in it
            var free = new List<Vector3>();
            for (float gz = hd - 2.2f; gz > -hd + 1.5f && free.Count < 4; gz -= 1.7f)
                foreach (float gx in new[] { 0f, -2.4f, 2.4f, -4.8f, 4.8f })
                {
                    if (free.Count >= 4) break;
                    // (free to stand on, in plain view of the camera, and with nothing to use under the pointer there:
                    // a click beside a thing's prompt uses that thing, here as everywhere)
                    if (Physics.CheckCapsule(L(gx, 0.45f, gz), L(gx, 1.3f, gz), 0.4f, SidClickPath.Mask, QueryTriggerInteraction.Ignore)
                        || Physics.Linecast(Cam.transform.position, L(gx, 0.06f, gz), SidClickPath.Mask, QueryTriggerInteraction.Ignore)) continue;
                    Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(L(gx, 0, gz));
                    yield return null; yield return null;
                    bool empty = !Pl.Click.Hover; Pl.Click.TestPointer = null;
                    if (empty) free.Add(new Vector3(gx, 0, gz));
                }
            Check(free.Count >= 2, "open floor to click on (" + free.Count + " spots)");
            foreach (var cand in free.Take(3))
            {
                var spot = L(cand.x, 0, cand.z);
                yield return ClickAt(spot);
                yield return Until(() => !Pl.Click.Active, 14);
                yield return new WaitForSecondsRealtime(0.2f);
                Check(Pl.InInterior && Flat(Pl.transform.position - spot).magnitude < 0.6f, "a click on the floor walks there (" + cand.ToString("F1") + ": " + F(Flat(Pl.transform.position - spot).magnitude) + " m off, still in the room)");
            }
            // the bar, a seat, the dance floor, the instruments: each still under the pointer where its prompt stands
            var things = store.room.GetComponentsInChildren<SidInteractable>(true).Where(i => i.isActiveAndEnabled && !i.occupied && i.Available && i.kind != SidKind.Door).ToList();
            int named = 0, tried = 0;
            foreach (var kindOf in things.GroupBy(i => i.kind + ":" + i.id).Select(g => g.First()).Take(6))
            {
                Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(kindOf.transform.position);
                yield return null; yield return null;
                tried++; if (Pl.Click.Hover) named++;
                Pl.Click.TestPointer = null;
            }
            Check(tried >= 3 && named == tried, "the things in the room are still clicked as before (" + named + " of " + tried + " kinds named under the pointer: "
                + string.Join(", ", things.GroupBy(i => i.kind + ":" + i.id).Select(g => g.First().Prompt).Take(6)) + ")");
            yield return Shot("walked-about", true);

            // ---- Exit: back on the street, everything as it was
            exit.onClick.Invoke();
            yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(2.5f);
            Check(!Pl.InInterior && !SidRoom.Current && Vector3.Distance(Pl.transform.position, store.outside.position) < 1.5f, "Exit puts you back on the street, at The Harbour Lights' door");
            yield return CheckRestored("after Exit", view, shellR, shadows0, open, turns, townView, clear0, bg0, occ0, room);
            yield return Shot("street-after");

            // ---- in again, and out through the door itself
            game.Interact(streetDoor);
            yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(1.0f);
            Check(view.Active && Vector3.Distance(Cam.transform.position, pos1) < 0.01f, "going in again: the same fixed view");
            game.Interact(view.ExitDoor);
            yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(2.5f);
            yield return CheckRestored("after leaving by the door", view, shellR, shadows0, open, turns, townView, clear0, bg0, occ0, room);

            // ---- Morning Tide keeps its own fixed view
            var coffee = SidStore.Get(SidCoffeeShop.StoreId);
            var coffeeDoor = coffee ? SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == coffee.room && !SidRoom.Of(i.transform)) : null;
            if (cafe && coffeeDoor)
            {
                game.PlaceAt(new SidSpawn { pos = coffee.outside.position, yaw = coffee.outside.eulerAngles.y + 180 });
                yield return new WaitForSecondsRealtime(1.0f);
                game.Interact(coffeeDoor);
                yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
                yield return new WaitForSecondsRealtime(1.0f);
                cafe.Pose(Cam.cam.aspect, out var cafeEye, out _);
                Check(cafe.Active && !view.Active && Vector3.Distance(Cam.transform.position, cafeEye) < 0.01f && cafe.ExitButton && cafe.ExitButton.gameObject.activeInHierarchy && ReferenceEquals(SidClickMove.Areas, cafe),
                    "Morning Tide Coffee House still has its own fixed view, Exit button and click areas");
                cafe.ExitButton.onClick.Invoke();
                yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
                yield return new WaitForSecondsRealtime(1.0f);
                Check(!Pl.InInterior && !cafe.Active && SidClickMove.Areas == null, "and its Exit still leaves");
            }
            else Info("Morning Tide's view was not tried");

            Check(errors == 0, "no errors while playing (" + errors + ")");
            Finish();
        }

        IEnumerator CheckRestored(string when, SidRestaurantView view, MeshRenderer shellR, UnityEngine.Rendering.ShadowCastingMode shadows, Transform open, CanvasGroup[] turns, Transform townView,
            CameraClearFlags clear0, Color bg0, bool occ0, Transform room)
        {
            Check(!view.Active && SidClickMove.Areas == null && Cam.mode == SidCamera.CamMode.Follow && Cam.target == Pl.transform, when + ": the fixed view is off and the camera follows the player");
            var offset = Cam.transform.position - Pl.transform.position;
            Check(Mathf.Abs(Cam.pitch - basePitch) < 3f && Mathf.Abs(Cam.distance - baseDistance) < 0.3f && Mathf.Abs(Mathf.DeltaAngle(Cam.yaw, baseYaw)) < 3f && Vector3.Distance(offset, baseOffset) < 0.8f,
                when + ": the camera is where leaving put it before this view (" + F(Cam.pitch) + " / " + F(basePitch) + " degrees, " + F(Cam.distance) + " / " + F(baseDistance) + " m, " + F(Vector3.Distance(offset, baseOffset)) + " m apart)");
            Check(Mathf.Abs(Cam.cam.fieldOfView - SidPov.Follow.fov) < 1.5f, when + ": the Follow lens is back (" + F(Cam.cam.fieldOfView) + ")");
            Check(Cam.cam.clearFlags == clear0 && Cam.cam.backgroundColor == bg0 && Cam.cam.useOcclusionCulling == occ0, when + ": the sky and the town's occlusion are back");
            Check(shellR && shellR.shadowCastingMode == shadows && open && !open.gameObject.activeSelf, when + ": the room is whole again (ceiling and front wall)");
            Check(room.Cast<Transform>().Where(t => t.name == "Ceiling" || t.name == "Wall").All(t => t.gameObject.layer != 2), when + ": the room's collision boxes are on their own layer again");
            Check(turns.All(t => t.alpha > 0.5f && t.blocksRaycasts && t.interactable) && townView && townView.gameObject.activeInHierarchy, when + ": the HUD's turn arrows and Town view are back");
            Check(SidHUD.I.transform.Cast<Transform>().Select(c => c.GetComponent<Text>()).Any(t => t && t.text == SidControls.HudHintPointing), when + ": the HUD's own hint line is back");
            Check(view.ExitButton && !view.ExitButton.gameObject.activeInHierarchy, when + ": the Exit button is gone");
            float yaw = Cam.yaw; Cam.Turn(45);
            yield return Until(() => Mathf.Abs(Mathf.DeltaAngle(yaw, Cam.yaw)) > 44f, 8);       // (it glides there, frame by frame)
            Check(Mathf.Abs(Mathf.DeltaAngle(yaw, Cam.yaw)) > 30f, when + ": the camera turns again (" + F(Mathf.DeltaAngle(yaw, Cam.yaw)) + " degrees)");
        }
    }
}
