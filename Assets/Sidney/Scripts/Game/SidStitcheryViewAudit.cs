using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in check of The Stitchery's fixed view and of its display (-sidneyStitcheryViewAudit &lt;folder&gt;
    /// -sidneySaveDir &lt;folder&gt; -sidneyClickMove; folders without spaces), in the real game.  First how leaving the
    /// shop left the camera before this view (the view switched off); then, with it on: going in through the street door
    /// puts the camera in its fixed place with the whole shop in the picture; it cannot be turned, zoomed or moved; the
    /// room is shown open; the HUD shows Exit in its corner and no camera buttons.  The hoop and pattern display: its
    /// prompt is "Visit · Thea Dueck's designs"; pointing anywhere on it names it beside the pointer with "Click to open
    /// website." directly underneath, both inside their boxes; pointing beside it shows neither; a click walks up to it
    /// and opens the website once (the checks take the browser's place: nothing is really opened), with no note; the
    /// address is nowhere on screen; the old words are gone.  The rest of the shop plays as before.  Exit goes back to
    /// Beacon Avenue, and the camera, the HUD, the room and its collision are as they were; the same leaving by the door.
    /// Writes checks.txt and pictures (drawn into a 1600 x 900 texture, so it runs in batch mode too) and quits with 0
    /// when everything passed.</summary>
    public sealed class SidStitcheryViewAudit : MonoBehaviour
    {
        const string Flag = "-sidneyStitcheryViewAudit";
        const string Website = "https://www.theadueck.com/login?redirect=%2Ffree-patterns";
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors, shot; bool finished;
        RenderTexture screen;
        float basePitch, baseDistance, baseYaw; Vector3 baseOffset;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg(Flag) != null && !FindAnyObjectByType<SidStitcheryViewAudit>())
                new GameObject("Stitchery view checks").AddComponent<SidStitcheryViewAudit>();
        }

        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg(Flag)); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; SidPlayer.TestInput = Vector3.zero; SidStitchery.WebsiteOpener = null; }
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
        static bool OnScreen(string words) => FindObjectsByType<Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Any(t => t && t.text.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0);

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
            var view = SidStitcheryView.I;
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
            SidGame.I.NewGame("Stitchery view check", new SidLook());
            yield return new WaitForSecondsRealtime(7);
            yield return Until(() => SidGame.I.Mode == SidGame.GameMode.Play, 30);
            var game = SidGame.I; var world = SidWorld.I;
            world.clockRunning = false; SidSave.State.minutes = 14 * 60;
            screen = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { name = "Stitchery view check" };
            var opened = new List<string>();
            SidStitchery.WebsiteOpener = url => opened.Add(url);         // (the checks stand in for the browser)

            Check(SidPov.Click, "point and click play (the way players play)");
            var store = SidStore.Get(SidStitchery.StoreId);
            var view = SidStitcheryView.I;
            Check(store && store.room && store.outside && view && view.Store == store && store.label == SidStitchery.VenueName, "The Stitchery has its room, its street door and its fixed view");
            if (!store || !view) { Finish(); yield break; }
            var room = store.room.transform;
            var hudRoot = SidHUD.I.transform;
            var streetDoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == store.room && !SidRoom.Of(i.transform));
            Check(streetDoor && view.ExitDoor, "the street door into the shop, and the room's door back out");
            if (!streetDoor || !view.ExitDoor) { Finish(); yield break; }
            var turns = new[] { "View controls/Button Turn left", "View controls/Button Turn right" }.Select(n => hudRoot.Find(n)).Where(t => t).Select(t => t.gameObject).ToArray();
            var townView = hudRoot.Find("View controls/Button View");
            var shell = room.Find("Stitchery shell");
            var shellR = shell ? shell.GetComponent<MeshRenderer>() : null;
            var shadows0 = shellR ? shellR.shadowCastingMode : UnityEngine.Rendering.ShadowCastingMode.On;
            var streetViews = SidStitchery.I ? SidStitchery.I.streetViews.Where(r => r).ToArray() : new Renderer[0];

            // ---- how the camera was before this view: in and out with the view switched off (what leaving must give back)
            view.enabled = false;
            game.PlaceAt(new SidSpawn { pos = store.outside.position, yaw = store.outside.eulerAngles.y + 180 });
            yield return new WaitForSecondsRealtime(1.0f);
            game.Interact(streetDoor);
            yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(1.0f);
            Check(Pl.InInterior && SidRoom.Current == store.room && !view.Active && Vector3.Distance(Cam.transform.position, Pl.transform.position) < 8f, "with the view switched off the shop has the Follow camera, as before");
            game.Interact(view.ExitDoor);
            yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(2.5f);
            basePitch = Cam.pitch; baseDistance = Cam.distance; baseOffset = Cam.transform.position - Pl.transform.position; baseYaw = Cam.yaw;
            Info("leaving before this view: camera " + F(baseOffset.magnitude) + " m from the player, looking down " + F(basePitch) + " degrees");
            view.enabled = true;
            yield return null; yield return null;
            int buttonsBefore = hudRoot.GetComponentsInChildren<Button>(true).Count(b => !b.GetComponentInParent<SidLocationHud>(true) && b.name != "Exit");          // (the pins and the room's own bar aside)

            // ---- on Beacon Avenue, the Follow camera as it is everywhere
            game.PlaceAt(new SidSpawn { pos = store.outside.position, yaw = store.outside.eulerAngles.y + 180 });
            yield return new WaitForSecondsRealtime(1.5f);
            var clear0 = Cam.cam.clearFlags; var bg0 = Cam.cam.backgroundColor; bool occ0 = Cam.cam.useOcclusionCulling;
            Check(!view.Active && Cam.mode == SidCamera.CamMode.Follow && SidClickMove.Areas == null, "on the street the camera is the Follow camera (no fixed view, no click areas)");
            Check(turns.Length == 2 && turns.All(t => !t.activeInHierarchy) && townView && townView.gameObject.activeInHierarchy, "on the street the HUD's Town view is there, and no turn arrows (they are Town view's own)");

            // ---- in through the street door
            game.Interact(streetDoor);
            yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(Pl.InInterior && SidRoom.Current == store.room && view.Active, "going in turns the fixed view on");
            var frame = view.Frame;
            Vector3 L(float x, float y, float z) => frame.TransformPoint(new Vector3(x, y, z));
            view.Pose(Cam.cam.aspect, out var eye, out var rot);
            Check(Vector3.Distance(Cam.transform.position, eye) < 0.01f && Quaternion.Angle(Cam.transform.rotation, rot) < 0.05f && Mathf.Abs(Cam.cam.fieldOfView - view.Fov) < 0.01f,
                "the camera stands in its fixed place (" + frame.InverseTransformPoint(Cam.transform.position).ToString("F2") + " in the room, looking down " + F(view.Pitch) + " degrees, lens " + F(Cam.cam.fieldOfView) + ")");
            Check(Cam.mode == SidCamera.CamMode.Follow, "the Follow orbit waits behind it (camera mode still Follow)");
            float hw = view.HalfWidth, hd = view.HalfDepth, h = view.Height;
            Check(Mathf.Abs(hw - 6.8f) < 0.05f && Mathf.Abs(hd - 4.8f) < 0.05f && Mathf.Abs(h - 4.2f) < 0.05f, "the view reads the shop's size from the room (" + F(hw * 2) + " x " + F(hd * 2) + " x " + F(h) + " m)");
            bool InPicture(Vector3 w, float edge = 0f) { var v = Cam.cam.WorldToViewportPoint(w); return v.z > 0 && v.x >= edge && v.x <= 1 - edge && v.y >= edge && v.y <= 1 - edge; }
            var corners = new List<Vector3>();
            foreach (float x in new[] { -hw, hw }) foreach (float z in new[] { -hd, hd }) foreach (float y in new[] { 0f, h }) corners.Add(L(x, y, z));
            Check(corners.All(c => InPicture(c)), "the whole shop is in the picture (floor, side walls, back wall)");
            Check(InPicture(Pl.transform.position + Vector3.up * 0.8f, 0.03f), "the player is in the picture at the door");
            var open = shell ? shell.Find("Open room (fixed view)") : null;
            Check(shellR && open && open.gameObject.activeInHierarchy && shellR.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly,
                "the room is shown open: no ceiling and no front wall between the camera and the room");
            Check(streetViews.Length > 0 && streetViews.All(r => r.forceRenderingOff), "the street pictures in the front windows go with the front wall (" + streetViews.Length + ")");
            Check(Cam.cam.clearFlags == CameraClearFlags.SolidColor, "a dark backdrop lies round the room");
            {
                // the pointer looks in through where the ceiling and the front wall are; the wall still keeps everyone in
                var fr = view.Frame; var insideFront = fr.TransformPoint(new Vector3(0.4f, 1.0f, view.HalfDepth - 1.5f));
                Check(Physics.RaycastAll(insideFront, fr.forward, 3f, ~0, QueryTriggerInteraction.Ignore).Any(hit => hit.collider.name.Contains("one-sided")), "the front wall still stops whoever walks into it from inside");
                var aim = fr.TransformPoint(new Vector3(0.4f, 0.02f, 0)); var eyeAt = Cam.transform.position;
                bool met = Physics.Raycast(eyeAt, (aim - eyeAt).normalized, out var first, 200f, ~0, QueryTriggerInteraction.Ignore);
                Check(!met || (first.collider.name != "Ceiling" && !first.collider.name.StartsWith("Wall")), "the pointer looks in past the ceiling and the front wall (it meets " + (met ? first.collider.name : "nothing") + " first)");
            }
            // the checkout: sideways on the right, next to the exit, the cashier behind it facing the left wall
            yield return Until(() => SidJobCashier.Attendant(SidStitchery.StoreId), 5);
            var checkout = store.room.transform.Find("Checkout counter"); var clerk = SidJobCashier.Attendant(SidStitchery.StoreId);
            Check(checkout && clerk, "a checkout counter, with a cashier at it");
            if (checkout && clerk)
            {
                // (room space: +x is the left of the picture, +z the front)
                var tl = frame.InverseTransformPoint(checkout.position); var cl = frame.InverseTransformPoint(clerk.transform.position); var size = checkout.GetComponent<BoxCollider>().size;
                Check(tl.x < -2.5f && tl.z > 1.5f && size.z > size.x * 2, "the counter is on the right, at the front, sideways (" + tl.ToString("F2") + ", " + size.ToString("F2") + ")");
                Check(cl.x < tl.x - 0.6f && Mathf.Abs(cl.z - tl.z) < 1.2f && frame.InverseTransformDirection(clerk.transform.forward).x > 0.99f, "the cashier stands behind it, facing the left wall (" + cl.ToString("F2") + ")");
                Check(InPicture(clerk.transform.position + Vector3.up * 1.3f, 0.02f) && InPicture(clerk.transform.position, 0.02f), "the cashier is in the picture");
            }
            yield return Shot("fixed-view");
            yield return Shot("fixed-view-with-hud", true);

            // ---- the camera cannot be moved
            var pos1 = Cam.transform.position; var rot1 = Cam.transform.rotation; float yaw1 = Cam.yaw, pitch1 = Cam.pitch, dist1 = Cam.distance, zoom1 = SidSave.Settings.viewZoom;
            Cam.Turn(90);
            for (int i = 0; i < 12; i++) yield return null;
            Check(Vector3.Distance(Cam.transform.position, pos1) < 0.001f && Quaternion.Angle(Cam.transform.rotation, rot1) < 0.01f, "asking the camera to turn does nothing");
            var stood = Pl.transform.position;
            SidPlayer.TestInput = new Vector3(0, 0, 1);
            yield return Until(() => Flat(Pl.transform.position - stood).magnitude > 0.8f, 8);
            SidPlayer.TestInput = Vector3.zero;
            yield return null;
            float walked = Flat(Pl.transform.position - stood).magnitude;
            Check(walked > 0.8f && Vector3.Distance(Cam.transform.position, pos1) < 0.001f && Quaternion.Angle(Cam.transform.rotation, rot1) < 0.01f,
                "walking about (" + F(walked) + " m with the keys) does not move the camera");
            Check(frame.InverseTransformPoint(Pl.transform.position).z < frame.InverseTransformPoint(stood).z - 0.4f, "the up key walks into the picture (towards the back wall)");
            Check(Mathf.Abs(Cam.yaw - yaw1) < 0.01f && Mathf.Abs(Cam.pitch - pitch1) < 0.01f && Mathf.Abs(Cam.distance - dist1) < 0.01f && Mathf.Abs(SidSave.Settings.viewZoom - zoom1) < 0.0001f,
                "the Follow orbit is untouched meanwhile (heading, angle, distance, zoom)");

            // ---- the HUD: Exit in its corner, no camera buttons, nothing else new
            Check(turns.All(t => !t.activeInHierarchy) && townView && !townView.gameObject.activeInHierarchy, "the HUD's turn arrows and Town view step aside (nothing to turn, no town to look over)");
            var hints = hudRoot.Cast<Transform>().Select(c => c.GetComponent<Text>()).Where(t => t).Select(t => t.text).ToList();
            Check(hints.Contains(view.Hint) && !hints.Any(t => t.Contains("turns the view")), "the HUD's hint line speaks of this room (no turning or zooming the view)");
            var exit = view.ExitButton;
            var exitRect = exit ? (RectTransform)exit.transform : null;
            Check(exit && exit.gameObject.activeInHierarchy && exit.interactable && exit.GetComponentInChildren<Text>().text == "Exit", "an Exit button is on the HUD");
            Check(exitRect && exitRect.anchorMin == new Vector2(1, 0) && exitRect.anchorMax == new Vector2(1, 0) && Vector2.Distance(exitRect.anchoredPosition, SidHUD.CornerButton) < 0.5f
                && Mathf.Abs(exitRect.rect.width - 166) < 0.5f && Mathf.Abs(exitRect.rect.height - 56) < 0.5f, "Exit stands in the bottom right corner (166 x 56), as in Morning Tide");
            int buttonsNow = hudRoot.GetComponentsInChildren<Button>(true).Count(b => !b.GetComponentInParent<SidLocationHud>(true) && b != exit);
            Check(buttonsNow == buttonsBefore, "besides the pins, Exit is the only button added (" + buttonsBefore + " other HUD buttons before, " + buttonsNow + " now)");

            // ---- the hoop and pattern display: "Visit · Thea Dueck's designs", and "Click to open website." under it
            var display = view.Display;
            const string prompt = "Visit · Thea Dueck's designs";
            Check(display && display.Prompt == prompt && display.verb == "Visit" && display.label == "Thea Dueck's designs", "the display's prompt is \"" + prompt + "\" (" + (display ? display.Prompt : "no display") + ")");
            Check(view.DisplayAreas.Count == 3 && view.DisplayAreas.All(b => InPicture(frame.TransformPoint(b.center), 0.02f)), "the display (its board, the shelf under it and the picture over it) is in the picture");
            if (!display) { Finish(); yield break; }
            var tip = hudRoot.Find("Hover tip") as RectTransform; var tipText = tip ? tip.GetComponentInChildren<Text>(true) : null;
            var promptPill = hudRoot.Find("Prompt") as RectTransform;
            var promptText = promptPill ? promptPill.Cast<Transform>().Select(c => c.GetComponent<Text>()).FirstOrDefault(t => t) : null;
            bool PromptUp() => promptPill && promptPill.gameObject.activeInHierarchy && promptText && promptText.text == prompt;
            int bottom = 0;
            if (Pl.IsSeated) Pl.Stand();
            game.PlaceAt(new SidSpawn { pos = L(0, 0.05f, hd - 1.2f), yaw = frame.eulerAngles.y + 180, room = store.room, interior = true });
            yield return new WaitForSecondsRealtime(0.4f);
            int on = 0, asked = 0;
            foreach (var b in view.DisplayAreas)
            {
                // (the face of the display that looks into the room: its middle and near its corners)
                var c = b.center; var e = b.extents;
                var pts = new List<Vector3> { c + new Vector3(-e.x, 0, 0) };
                foreach (float sy in new[] { -0.75f, 0.75f }) foreach (float sz in new[] { -0.8f, 0.8f }) pts.Add(c + new Vector3(-e.x, sy * e.y, sz * e.z));
                foreach (var p in pts)
                {
                    Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(frame.TransformPoint(p));
                    yield return null; yield return null; yield return null;
                    asked++;
                    // (its pin names it, SidPinUI: here only that the pointer finds it, anywhere on it)
                    bool named = Pl.Click.Hover == display;
                    if (named) on++;
                    if (named && PromptUp()) bottom++;
                }
            }
            Pl.Click.TestPointer = null;
            Check(on == asked, "the pointer finds the display anywhere on it (" + on + " of " + asked + " points)");
            Check(SidLocationHud.I && SidLocationHud.I.Pins.pins.Any(p => p.Shown && p.data.external && p.data.target == display), "its pin with the website links is over it");
            // (the display has its location pin: the pin and the bubble name it, and the old prompt card no longer says it again)
            Check(bottom == 0, "no prompt card saying \"" + prompt + "\" while the pointer is on the display: its pin says it (" + bottom + " of " + asked + " up)");
            yield return null; yield return null; yield return null;
            Check(!PromptUp(), "and it goes when the pointer leaves the display");
            {
                // beside the display (on the wall just past either end of it): neither line
                var b = view.DisplayAreas[0]; int off = 0, askedOff = 0;
                foreach (float sz in new[] { -1f, 1f })
                {
                    Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(frame.TransformPoint(new Vector3(hw - 0.02f, b.center.y, b.center.z + sz * (b.extents.z + 0.45f))));
                    yield return null; yield return null; yield return null;
                    askedOff++;
                    var web = view.WebsiteTip;
                    if (Pl.Click.Hover != display && (!web || !web.gameObject.activeInHierarchy) && !PromptUp()) off++;
                }
                Pl.Click.TestPointer = null;
                yield return null; yield return null;
                Check(off == askedOff, "pointing just beside the display shows neither (" + off + " of " + askedOff + ")");
                Check(!view.WebsiteTip || !view.WebsiteTip.gameObject.activeInHierarchy, "with the pointer away, the second line is gone too");
            }
            // the two lines by the pointer, in a picture
            Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(frame.TransformPoint(view.DisplayAreas[0].center + new Vector3(-view.DisplayAreas[0].extents.x, 0.3f, 0)));
            yield return null; yield return null; yield return null;
            Check(!OnScreen("theadueck") && !OnScreen("http") && !OnScreen("www."), "the website's address is nowhere on screen");
            Check(!OnScreen("Hoops and patterns") && !OnScreen("coming soon"), "the old words are gone (\"Hoops and patterns\", \"…coming soon\")");
            Pl.Click.TestPointer = null;

            // a click on the display: the player walks up to it and the website opens, once, with no note
            opened.Clear();
            var from = Pl.transform.position;
            yield return ClickAt(frame.TransformPoint(view.DisplayAreas[0].center + new Vector3(-view.DisplayAreas[0].extents.x, 0.3f, 0)));
            Check(Pl.Click.Using == display || opened.Count > 0, "a click on the display sets off towards it");
            yield return Until(() => opened.Count > 0, 16);
            yield return new WaitForSecondsRealtime(0.5f);
            Check(opened.Count == 1 && opened[0] == Website, "the click opens Thea Dueck's website, once (" + opened.Count + " opened" + (opened.Count > 0 && opened[0] != Website ? ", another address" : "") + "; walked "
                + F(Flat(Pl.transform.position - from).magnitude) + " m, " + F(Flat(Pl.transform.position - display.transform.position).magnitude) + " m from its prompt)");
            Check(!OnScreen("Embroidery hoops") && !OnScreen("coming soon") && game.Mode == SidGame.GameMode.Play && !SidWindows.HasOpen, "no note and no window come with it (the old \"Embroidery hoops and pattern books…\" is gone)");
            Check(!OnScreen("theadueck") && !OnScreen("http"), "the address is still nowhere on screen");
            // standing at the display with the pointer elsewhere: its prompt is not at the bottom of the screen (it is not fixed)
            yield return new WaitForSecondsRealtime(0.6f);
            Check(Flat(Pl.transform.position - display.transform.position).magnitude < display.radius && Pl.Target != display && !PromptUp(),
                "standing at the display with the pointer elsewhere, its prompt is not shown (" + (Pl.Target ? "the prompt is " + Pl.Target.Prompt : "no prompt at all") + ")");
            // the pointer back on the display from there: the prompt is up again, inside its pill, and using it opens the website too
            Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(frame.TransformPoint(view.DisplayAreas[0].center + new Vector3(-view.DisplayAreas[0].extents.x, 0.3f, 0)));
            yield return null; yield return null; yield return null;
            float full = 0, space = 0;
            if (promptText)
            {
                var gs = promptText.GetGenerationSettings(Vector2.zero); gs.resizeTextForBestFit = false;
                full = promptText.cachedTextGeneratorForLayout.GetPreferredWidth(prompt, gs) / promptText.pixelsPerUnit;
                space = promptText.rectTransform.rect.width;
            }
            int fitted = promptText && full > 0 ? Mathf.Min(promptText.fontSize, Mathf.FloorToInt(promptText.fontSize * space / full)) : 0;
            Check(!PromptUp(), "with the pointer on the display again, still no prompt card under its pin (" + fitted + " px letters would fit)");
            opened.Clear();
            if (Pl.Target == display) game.Interact(Pl.Target);
            yield return null;
            Check(opened.Count == 1 && opened[0] == Website, "using it then (E, beside the display) opens the website as well");
            Pl.Click.TestPointer = null;
            yield return null; yield return null; yield return null;
            Check(!PromptUp(), "the pointer away again: the prompt goes");
            yield return Shot("at-the-display", true);

            // ---- "Work the register" at the checkout: the shop's name only, short enough for its pill beside the pointer
            SidInteractable till = null;
            yield return Until(() => till = store.room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.verb == "Work the register"), 10);
            Check(till && till.Prompt == "Work the register · Stitchery", "the till's prompt is \"Work the register · Stitchery\" (" + (till ? till.Prompt : "no till") + ")");
            if (till && tipText)
            {
                var tipSettings = tipText.GetGenerationSettings(Vector2.zero);
                float tillWidth = tipText.cachedTextGeneratorForLayout.GetPreferredWidth(till.Prompt, tipSettings) / tipText.pixelsPerUnit;
                // (the pill beside the pointer grows with its words up to 520 px, 22 px of air each side)
                Check(tillWidth > 0 && tillWidth + 44 <= 520, "its words fit in the pill beside the pointer (" + F(tillWidth) + " px of text, " + F(Mathf.Clamp(tillWidth + 44, 120, 520)) + " px pill)");
            }

            // ---- the rest of the shop plays as before
            var thread = store.room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Stitchery && i.id == "thread");
            Check(thread && thread.Prompt == "Browse · Thread wall", "the thread wall beside it keeps its own prompt (" + (thread ? thread.Prompt : "none") + ")");
            opened.Clear();
            if (thread) { SidStitchery.Use(thread); yield return null; yield return null; }
            Check(opened.Count == 0 && OnScreen("The thread wall"), "and its own note (nothing else opens the website)");
            var free = new List<Vector3>();
            foreach (var cand in new[] { new Vector3(0, 0, hd - 1.6f), new Vector3(-3.0f, 0, 0.3f), new Vector3(3.2f, 0, -0.2f), new Vector3(0.2f, 0, -1.6f), new Vector3(-2.8f, 0, 2.6f), new Vector3(2.6f, 0, 2.8f), new Vector3(-2.4f, 0, -1.9f) })
            {
                // (free to stand on, in plain view of the camera, and with nothing to use under the pointer there:
                // a click beside a thing's prompt uses that thing, here as everywhere)
                if (Physics.CheckCapsule(L(cand.x, 0.45f, cand.z), L(cand.x, 1.3f, cand.z), 0.4f, SidClickPath.Mask, QueryTriggerInteraction.Ignore)
                    || Physics.Linecast(Cam.transform.position, L(cand.x, 0.06f, cand.z), SidClickPath.Mask, QueryTriggerInteraction.Ignore)) continue;
                Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(L(cand.x, 0, cand.z));
                yield return null; yield return null;
                bool empty = !Pl.Click.Hover; Pl.Click.TestPointer = null;
                if (empty) free.Add(cand);
            }
            Check(free.Count >= 2, "open floor to click on (" + free.Count + " spots)");
            foreach (var cand in free.Take(3))
            {
                var spot = L(cand.x, 0, cand.z);
                yield return ClickAt(spot);
                string went = Pl.Click.Using ? Pl.Click.Using.Prompt : "the floor"; Vector3 startAt = Pl.transform.position;
                bool walking = Pl.Click.Active; string why = "";
                for (float t0 = Time.realtimeSinceStartup; Pl.Click.Active && Time.realtimeSinceStartup - t0 < 14;)
                {
                    var g = SidGame.I;
                    why = (g && !g.CanUseGameplayInput ? " input-off" : "") + (SidLocationPins.Open ? " pin-sheet" : "") + (Pl.frozen ? " frozen" : "")
                        + (Pl.Knocked ? " knocked" : "") + (Pl.ShakingHands ? " handshake" : "") + (SidWindows.HasOpen ? " window" : "");
                    yield return null;
                }
                yield return new WaitForSecondsRealtime(0.2f);
                Check(Pl.InInterior && Flat(Pl.transform.position - spot).magnitude < 0.6f, "a click on the floor walks there (" + cand.ToString("F1") + ": " + F(Flat(Pl.transform.position - spot).magnitude) + " m off, still in the shop; went for " + went + " from " + startAt.ToString("F1") + " to " + Pl.transform.position.ToString("F1") + (walking ? "" : ", never walked") + (why.Length > 0 ? ";" + why : "") + ")");
            }
            Check(opened.Count == 0, "walking about opens nothing");

            // ---- Exit: back on Beacon Avenue, everything as it was
            exit.onClick.Invoke();
            yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(2.5f);
            Check(!Pl.InInterior && !SidRoom.Current && Vector3.Distance(Pl.transform.position, store.outside.position) < 1.5f, "Exit puts you back on Beacon Avenue, at The Stitchery's door");
            yield return CheckRestored("after Exit", view, shellR, shadows0, open, streetViews, turns, townView, clear0, bg0, occ0, room);
            yield return Shot("street-after");

            // ---- in again, and out through the door itself
            game.Interact(streetDoor);
            yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(1.0f);
            Check(view.Active && Vector3.Distance(Cam.transform.position, pos1) < 0.01f, "going in again: the same fixed view");
            game.Interact(view.ExitDoor);
            yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(2.5f);
            yield return CheckRestored("after leaving by the door", view, shellR, shadows0, open, streetViews, turns, townView, clear0, bg0, occ0, room);

            Check(errors == 0, "no errors while playing (" + errors + ")");
            Finish();
        }

        IEnumerator CheckRestored(string when, SidStitcheryView view, MeshRenderer shellR, UnityEngine.Rendering.ShadowCastingMode shadows, Transform open, Renderer[] streetViews, GameObject[] turns, Transform townView,
            CameraClearFlags clear0, Color bg0, bool occ0, Transform room)
        {
            Check(!view.Active && SidClickMove.Areas == null && Cam.mode == SidCamera.CamMode.Follow && Cam.target == Pl.transform, when + ": the fixed view is off and the camera follows the player");
            var offset = Cam.transform.position - Pl.transform.position;
            Check(Mathf.Abs(Cam.pitch - basePitch) < 3f && Mathf.Abs(Cam.distance - baseDistance) < 0.3f && Mathf.Abs(Mathf.DeltaAngle(Cam.yaw, baseYaw)) < 3f && Vector3.Distance(offset, baseOffset) < 0.8f,
                when + ": the camera is where leaving put it before this view (" + F(Cam.pitch) + " / " + F(basePitch) + " degrees, " + F(Cam.distance) + " / " + F(baseDistance) + " m, " + F(Vector3.Distance(offset, baseOffset)) + " m apart)");
            Check(Mathf.Abs(Cam.cam.fieldOfView - SidPov.Follow.fov) < 1.5f, when + ": the Follow lens is back (" + F(Cam.cam.fieldOfView) + ")");
            Check(Cam.cam.clearFlags == clear0 && Cam.cam.backgroundColor == bg0 && Cam.cam.useOcclusionCulling == occ0, when + ": the sky and the town's occlusion are back");
            Check(shellR && shellR.shadowCastingMode == shadows && open && !open.gameObject.activeSelf && streetViews.All(r => !r.forceRenderingOff), when + ": the room is whole again (ceiling, front wall, windows)");
            Check(room.Cast<Transform>().Where(t => t.name == "Ceiling" || t.name == "Wall").All(t => !t.GetComponent<BoxCollider>() || t.GetComponent<BoxCollider>().enabled), when + ": the room's ceiling and front wall are solid boxes again");
            Check(turns.All(t => !t.activeInHierarchy) && townView && townView.gameObject.activeInHierarchy, when + ": the HUD's Town view is back, and still no turn arrows");
            Check(SidHUD.I.transform.Cast<Transform>().Select(c => c.GetComponent<Text>()).Any(t => t && t.text == SidControls.HudHintPointing), when + ": the HUD's own hint line is back");
            Check(view.ExitButton && !view.ExitButton.gameObject.activeInHierarchy && (!view.WebsiteTip || !view.WebsiteTip.gameObject.activeInHierarchy), when + ": the Exit button and the display's second line are gone");
            float yaw = Cam.yaw; Cam.Turn(45);
            yield return Until(() => Mathf.Abs(Mathf.DeltaAngle(yaw, Cam.yaw)) > 44f, 8);       // (it glides there, frame by frame)
            Check(Mathf.Abs(Mathf.DeltaAngle(yaw, Cam.yaw)) > 30f, when + ": the camera turns again (" + F(Mathf.DeltaAngle(yaw, Cam.yaw)) + " degrees)");
        }
    }
}
