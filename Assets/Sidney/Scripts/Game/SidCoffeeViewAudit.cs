using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in check of the coffee shop's fixed view (-sidneyCoffeeViewAudit &lt;folder&gt; -sidneySaveDir &lt;folder&gt;
    /// -sidneyClickMove; folders without spaces), in the real game: going in through the street door puts the camera in
    /// its fixed place with the whole room in the picture; it cannot be turned, zoomed or moved; the room is shown open;
    /// the register, the pastry display and the menu board each answer a click on themselves with their own action
    /// (Order Coffee, Look Pastry Case, Read Menu) and nothing beside them does; a click on the floor still walks there
    /// and a seat can still be clicked; the Exit button goes back to Beacon Avenue and the Follow camera, the HUD, the
    /// room and the collision are as they were.  Writes checks.txt and pictures (drawn into a 1600 x 900 texture, so it
    /// runs in batch mode too) and quits with 0 when everything passed.</summary>
    public sealed class SidCoffeeViewAudit : MonoBehaviour
    {
        const string Flag = "-sidneyCoffeeViewAudit";
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors, shot; bool finished;
        RenderTexture screen;
        float basePitch, baseDistance, baseYaw; Vector3 baseOffset;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg(Flag) != null && !FindAnyObjectByType<SidCoffeeViewAudit>())
                new GameObject("Coffee shop view checks").AddComponent<SidCoffeeViewAudit>();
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
            var view = SidCoffeeShopView.I;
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
        /// <summary>What the pointer would use at a spot in the world.</summary>
        IEnumerator HoverAt(Vector3 world, Action<SidInteractable> got)
        {
            Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(world);
            yield return null; yield return null;
            got(Pl.Click.Hover);
            Pl.Click.TestPointer = null;
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            SidGame.I.NewGame("Coffee view check", new SidLook());
            yield return new WaitForSecondsRealtime(7);
            yield return Until(() => SidGame.I.Mode == SidGame.GameMode.Play, 30);
            var game = SidGame.I; var world = SidWorld.I;
            world.clockRunning = false; SidSave.State.minutes = 14 * 60;
            screen = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { name = "Coffee view check" };
            Info("window " + Screen.width + " x " + Screen.height + ", camera " + Cam.cam.pixelWidth + " x " + Cam.cam.pixelHeight);

            Check(SidPov.Click, "point and click play (the way players play)");
            var store = SidStore.Get(SidCoffeeShop.StoreId);
            var view = SidCoffeeShopView.I;
            Check(store && store.room && store.outside && view, "Morning Tide Coffee House has its room, its street door and its fixed view");
            if (!store || !view) { Finish(); yield break; }
            var room = store.room.transform;
            Vector3 L(float x, float y, float z) => room.TransformPoint(new Vector3(x, y, z));
            var hudRoot = SidHUD.I.transform;
            var streetDoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == store.room && !SidRoom.Of(i.transform));
            Check(streetDoor && view.ExitDoor, "the street door into the coffee shop, and the room's door back out");
            if (!streetDoor || !view.ExitDoor) { Finish(); yield break; }

            // ---- how the camera was before this view: in and out with the view switched off (what leaving must give back)
            view.enabled = false;
            game.PlaceAt(new SidSpawn { pos = store.outside.position, yaw = store.outside.eulerAngles.y + 180 });
            yield return new WaitForSecondsRealtime(1.0f);
            game.Interact(streetDoor);
            yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(1.0f);
            Check(Pl.InInterior && !view.Active && Vector3.Distance(Cam.transform.position, Pl.transform.position) < 8f, "with the view switched off the coffee shop has the Follow camera, as before");
            game.Interact(view.ExitDoor);
            yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(2.5f);
            basePitch = Cam.pitch; baseDistance = Cam.distance; baseOffset = Cam.transform.position - Pl.transform.position; baseYaw = Cam.yaw;
            Info("leaving before this view: camera " + F(baseOffset.magnitude) + " m from the player, looking down " + F(basePitch) + " degrees");
            view.enabled = true;
            yield return null; yield return null;
            int buttonsBefore = hudRoot.GetComponentsInChildren<Button>(true).Length;
            var turns = new[] { "View controls/Button Turn left", "View controls/Button Turn right" }.Select(n => hudRoot.Find(n)).Where(t => t).Select(t => t.gameObject).ToArray();

            // ---- on Beacon Avenue, the Follow camera as it is everywhere
            game.PlaceAt(new SidSpawn { pos = store.outside.position, yaw = store.outside.eulerAngles.y + 180 });
            yield return new WaitForSecondsRealtime(1.5f);
            var clear0 = Cam.cam.clearFlags; var bg0 = Cam.cam.backgroundColor; bool occ0 = Cam.cam.useOcclusionCulling;
            float pitch0 = Cam.pitch, dist0 = Cam.distance;
            Check(!view.Active && Cam.mode == SidCamera.CamMode.Follow && SidClickMove.Areas == null, "on the street the camera is the Follow camera (no fixed view, no click areas)");
            Check(turns.Length == 2 && turns.All(t => t.activeInHierarchy), "on the street the HUD's turn arrows are there");

            // ---- in through the street door
            game.Interact(streetDoor);
            yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(Pl.InInterior && SidRoom.Current == store.room && view.Active, "going in turns the fixed view on");
            view.Pose(Cam.cam.aspect, out var eye, out var rot);
            Check(Vector3.Distance(Cam.transform.position, eye) < 0.01f && Quaternion.Angle(Cam.transform.rotation, rot) < 0.05f && Mathf.Abs(Cam.cam.fieldOfView - SidCoffeeShopView.Fov) < 0.01f,
                "the camera stands in its fixed place (" + room.InverseTransformPoint(Cam.transform.position).ToString("F2") + " in the room, looking down " + F(SidCoffeeShopView.Pitch) + " degrees, lens " + F(Cam.cam.fieldOfView) + ")");
            Check(Cam.mode == SidCamera.CamMode.Follow, "the Follow orbit waits behind it (camera mode still Follow)");
            float hw = SidCoffeeShopView.HalfWidth, hd = SidCoffeeShopView.HalfDepth, h = SidCoffeeShopView.Height;
            bool InPicture(Vector3 w, float edge = 0f) { var v = Cam.cam.WorldToViewportPoint(w); return v.z > 0 && v.x >= edge && v.x <= 1 - edge && v.y >= edge && v.y <= 1 - edge; }
            var corners = new List<Vector3>();
            foreach (float x in new[] { -hw, hw }) foreach (float z in new[] { -hd, hd }) foreach (float y in new[] { 0f, h }) corners.Add(L(x, y, z));
            Check(corners.All(c => InPicture(c)), "the whole room is in the picture (floor, side walls, back wall)");
            Check(InPicture(Pl.transform.position + Vector3.up * 0.8f, 0.03f), "the player is in the picture at the door");
            Check(view.Areas.Count == 4 && view.Areas.All(a => a.use && InPicture(room.TransformPoint(a.box.center), 0.03f)), "the register, the pastry display and the menu board are in the picture (" + view.Areas.Count + " areas)");
            var shell = room.Find("Coffee shop shell");
            var shellR = shell ? shell.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name != "Open room (fixed view)") : null;
            var open = shell ? shell.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Open room (fixed view)") : null;
            Check(shellR && open && open.gameObject.activeInHierarchy && shellR.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly,
                "the room is shown open: no ceiling and no front wall between the camera and the room");
            var windowViews = room.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Window view").ToArray();
            Check(windowViews.Length == 2 && windowViews.All(r => r.forceRenderingOff), "the street pictures behind the front windows go with the front wall");
            Check(Cam.cam.clearFlags == CameraClearFlags.SolidColor, "a dark backdrop lies round the room");
            {
                // the pointer looks in through where the ceiling and the front wall are; the wall still keeps everyone in
                var fr = store.room.transform; var insideFront = fr.TransformPoint(new Vector3(0.4f, 1.0f, SidCoffeeShopView.HalfDepth - 1.5f));
                Check(Physics.RaycastAll(insideFront, fr.forward, 3f, ~0, QueryTriggerInteraction.Ignore).Any(hit => hit.collider.name.Contains("one-sided")), "the front wall still stops whoever walks into it from inside");
                var aim = fr.TransformPoint(new Vector3(0.4f, 0.02f, 0)); var eyeAt = Cam.transform.position;
                bool met = Physics.Raycast(eyeAt, (aim - eyeAt).normalized, out var first, 200f, ~0, QueryTriggerInteraction.Ignore);
                Check(!met || (first.collider.name != "Ceiling" && !first.collider.name.StartsWith("Wall")), "the pointer looks in past the ceiling and the front wall (it meets " + (met ? first.collider.name : "nothing") + " first)");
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
            yield return new WaitForSecondsRealtime(1.2f);
            SidPlayer.TestInput = new Vector3(1, 0, 0);
            yield return new WaitForSecondsRealtime(0.8f);
            SidPlayer.TestInput = Vector3.zero;
            yield return null;
            float walked = Flat(Pl.transform.position - stood).magnitude;
            Check(walked > 1.0f && Vector3.Distance(Cam.transform.position, pos1) < 0.001f && Quaternion.Angle(Cam.transform.rotation, rot1) < 0.01f,
                "walking about (" + F(walked) + " m with the keys) does not move the camera");
            Check(room.InverseTransformPoint(Pl.transform.position).z < room.InverseTransformPoint(stood).z - 0.5f, "the up key walks into the picture (towards the counter)");
            Check(Mathf.Abs(Cam.yaw - yaw1) < 0.01f && Mathf.Abs(Cam.pitch - pitch1) < 0.01f && Mathf.Abs(Cam.distance - dist1) < 0.01f && Mathf.Abs(SidSave.Settings.viewZoom - zoom1) < 0.0001f,
                "the Follow orbit is untouched meanwhile (heading, angle, distance, zoom)");
            Check(turns.All(t => !t.activeInHierarchy), "the HUD's turn arrows step aside (nothing to turn)");
            var hints = hudRoot.Cast<Transform>().Select(c => c.GetComponent<Text>()).Where(t => t).Select(t => t.text).ToList();
            Check(hints.Contains(SidCoffeeShopView.Hint) && !hints.Any(t => t.Contains("turns the view")), "the HUD's hint line speaks of this room (no turning or zooming the view)");

            // ---- the Exit button, and no other new button
            var exit = view.ExitButton;
            var exitRect = exit ? (RectTransform)exit.transform : null;
            bool exitOnScreen = false;
            if (exitRect)
            {
                var cs = new Vector3[4]; exitRect.GetWorldCorners(cs); var hc = new Vector3[4]; ((RectTransform)hudRoot).GetWorldCorners(hc);
                exitOnScreen = cs.All(c => c.x >= hc[0].x - 0.5f && c.x <= hc[2].x + 0.5f && c.y >= hc[0].y - 0.5f && c.y <= hc[2].y + 0.5f);
            }
            Check(exit && exit.gameObject.activeInHierarchy && exit.interactable && exit.GetComponentInChildren<Text>().text == "Exit" && exitOnScreen, "an Exit button is on the HUD, on screen");
            var townView = hudRoot.Find("View controls/Button View");
            Check(townView && !townView.gameObject.activeInHierarchy, "the HUD's Town view button is not shown in the coffee shop");
            Check(exitRect && exitRect.anchorMin == new Vector2(1, 0) && exitRect.anchorMax == new Vector2(1, 0) && Mathf.Abs(exitRect.anchoredPosition.x + 28) < 0.5f && Mathf.Abs(exitRect.anchoredPosition.y - 24) < 0.5f
                && Mathf.Abs(exitRect.rect.width - 166) < 0.5f && Mathf.Abs(exitRect.rect.height - 56) < 0.5f,
                "Exit stands in the bottom right corner, where Town view stands in town, its size unchanged (" + (exitRect ? F(exitRect.rect.width) + " x " + F(exitRect.rect.height) + " at " + exitRect.anchoredPosition.ToString("F0") : "none") + ")");
            int buttonsNow = hudRoot.GetComponentsInChildren<Button>(true).Length;
            Check(buttonsNow == buttonsBefore + 1, "Exit is the only button added (" + buttonsBefore + " HUD buttons before, " + buttonsNow + " now): no buttons for the three actions");

            // ---- the three things: each answers a click on itself, with its own action
            var used = new List<SidInteractable>();
            SidGame.Handlers.TryGetValue(SidKind.CoffeeShop, out var coffeeHandler);
            bool hadShop = SidGame.Handlers.TryGetValue(SidKind.Shop, out var shopHandler);
            SidGame.Handlers[SidKind.CoffeeShop] = it => { used.Add(it); coffeeHandler?.Invoke(it); };
            SidGame.Handlers[SidKind.Shop] = it => used.Add(it);          // (the real counter is tried below)
            var byAction = view.Areas.GroupBy(a => a.action).ToList();
            Check(byAction.Count == 3 && byAction.Select(g => g.First().use).Distinct().Count() == 3,
                "three actions, each with its own thing: " + string.Join(", ", byAction.Select(g => g.Key + " = " + g.First().use.Prompt)));
            foreach (var group in byAction)
            {
                var target = group.First().use;
                // pointing: the middle and the corners of every area name this thing; just beside it they do not
                int on = 0, asked = 0, off = 0, askedOff = 0;
                foreach (var a in group)
                {
                    var c = a.box.center; var e = a.box.extents;
                    var inside = new List<Vector3> { c };
                    foreach (float sx in new[] { -0.8f, 0.8f }) foreach (float sy in new[] { -0.8f, 0.8f }) inside.Add(c + new Vector3(sx * e.x, sy * e.y, e.z));
                    foreach (var p in inside)
                    {
                        SidInteractable got = null; yield return HoverAt(room.TransformPoint(p), g => got = g);
                        asked++; if (got == target) on++;
                    }
                }
                {
                    // (a hand's width outside the thing, left and right, at the height of its middle)
                    var a = group.First(); var c = a.box.center; var e = a.box.extents;
                    foreach (float sx in new[] { -1f, 1f })
                    {
                        SidInteractable got = null; yield return HoverAt(room.TransformPoint(c + new Vector3(sx * (e.x + 0.22f), 0, e.z)), g => got = g);
                        askedOff++; if (got != target) off++;
                    }
                }
                Check(on == asked, group.Key + ": pointing anywhere on the thing names it (" + on + " of " + asked + " points: \"" + target.Prompt + "\")");
                Check(off == askedOff, group.Key + ": pointing just beside it does not (" + off + " of " + askedOff + ")");
                // clicking: from the middle of the room, the player walks up and the thing's own action runs, once
                if (Pl.IsSeated) Pl.Stand();
                game.PlaceAt(new SidSpawn { pos = L(0, 0.05f, 1.6f), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
                yield return new WaitForSecondsRealtime(0.4f);
                used.Clear();
                var from = Pl.transform.position;
                yield return ClickAt(room.TransformPoint(group.First().box.center));
                Check(Pl.Click.Using == target || used.Contains(target), group.Key + ": a click on the thing sets off towards it");
                yield return Until(() => used.Count > 0, 14);
                yield return new WaitForSecondsRealtime(0.3f);
                float gone = Flat(Pl.transform.position - from).magnitude, near = Flat(Pl.transform.position - target.transform.position).magnitude;
                Check(used.Count == 1 && used[0] == target, group.Key + ": the click triggers this action and only this one (" + used.Count + " triggered"
                    + (used.Count > 0 ? ": " + string.Join(", ", used.Select(u => u ? u.Prompt : "?")) : "") + "; walked " + F(gone) + " m, " + F(near) + " m from it)");
                if (game.Mode != SidGame.GameMode.Play) { SidWindows.CloseAll(); yield return null; yield return null; }
            }
            if (coffeeHandler != null) SidGame.Handlers[SidKind.CoffeeShop] = coffeeHandler; else SidGame.Handlers.Remove(SidKind.CoffeeShop);
            if (hadShop) SidGame.Handlers[SidKind.Shop] = shopHandler; else SidGame.Handlers.Remove(SidKind.Shop);

            // ---- "Work the register" beside the counter: the shop's name only, and its words inside the pill by the pointer
            {
                SidInteractable till = null;
                yield return Until(() => till = store.room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.verb == "Work the register"), 10);
                Check(till && till.Prompt == "Work the register · Morning Tide", "the till's prompt is \"Work the register · Morning Tide\" (" + (till ? till.Prompt : "no till") + ")");
                var tip = hudRoot.Find("Hover tip") as RectTransform; var tipText = tip ? tip.GetComponentInChildren<Text>(true) : null;
                if (till && tip && tipText)
                {
                    if (Pl.IsSeated) Pl.Stand();
                    game.PlaceAt(new SidSpawn { pos = L(0, 0.05f, 1.6f), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
                    yield return new WaitForSecondsRealtime(0.4f);
                    bool shown = false;
                    foreach (float up in new[] { 0f, -0.4f, 0.4f, -0.8f })
                    {
                        Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(till.transform.position + Vector3.up * up);
                        yield return null; yield return null; yield return null;
                        shown = Pl.Click.Hover == till && tip.gameObject.activeInHierarchy && tipText.text == till.Prompt;
                        if (shown) break;
                    }
                    Check(shown, "pointing at the till shows its prompt beside the pointer");
                    if (shown)
                    {
                        // (the label fills the pill less 6 px each side)
                        float room4 = tip.rect.width - 12, need = tipText.preferredWidth;
                        Check(need <= room4 - 20 && tipText.preferredHeight <= tip.rect.height && tip.rect.width < 520,
                            "its words are inside the pill, with air each side (" + F(need) + " px of text in a " + F(tip.rect.width) + " px pill)");
                    }
                    Pl.Click.TestPointer = null;
                    // standing at it: the prompt at the bottom of the screen
                    game.PlaceAt(new SidSpawn { pos = new Vector3(till.transform.position.x, room.position.y + 0.05f, till.transform.position.z), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
                    yield return new WaitForSecondsRealtime(0.5f);
                    var prompt = hudRoot.Find("Prompt") as RectTransform; var promptText = prompt ? prompt.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.text == till.Prompt) : null;
                    float full = 0, space = 0;
                    if (promptText)
                    {
                        // (at its full size, before any shrinking to fit)
                        var gs = promptText.GetGenerationSettings(Vector2.zero); gs.resizeTextForBestFit = false;
                        full = promptText.cachedTextGeneratorForLayout.GetPreferredWidth(promptText.text, gs) / promptText.pixelsPerUnit;
                        space = promptText.rectTransform.rect.width;
                    }
                    // (the prompt steps its letters down to fit, never under its smallest size: the words must fit by then)
                    int fitted = promptText && full > 0 ? Mathf.Min(promptText.fontSize, Mathf.FloorToInt(promptText.fontSize * space / full)) : 0;
                    Check(Pl.Target == till && promptText && fitted >= promptText.resizeTextMinSize + 4,
                        "standing at the till, the prompt at the bottom shows the same words inside its pill (" + fitted + " px letters of " + (promptText ? promptText.fontSize : 0) + ": " + F(full) + " px of text at full size, " + F(space) + " px of room)");
                }
            }

            // ---- where the three areas are, drawn over the picture
            {
                var boxes = new List<GameObject>();
                var tints = new Dictionary<string, Color> { { SidCoffeeShopView.OrderCoffee, new Color(0.15f, 0.35f, 1f, 0.45f) }, { SidCoffeeShopView.LookPastryCase, new Color(1f, 0.15f, 0.15f, 0.35f) }, { SidCoffeeShopView.ReadMenu, new Color(0.1f, 0.9f, 0.2f, 0.35f) } };
                foreach (var a in view.Areas)
                {
                    var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>());
                    g.transform.SetParent(room, false); g.transform.localPosition = a.box.center; g.transform.localRotation = Quaternion.identity; g.transform.localScale = a.box.size;
                    var m = new Material(Shader.Find("Sprites/Default")) { color = tints[a.action] };
                    g.GetComponent<Renderer>().sharedMaterial = m;
                    boxes.Add(g);
                }
                yield return Shot("click-areas");
                foreach (var g in boxes) Destroy(g);
                yield return null;
            }

            // ---- Order Coffee for real: the coffee shop's own counter (open while Rosa is at work behind it)
            var order = view.Areas.First(a => a.action == SidCoffeeShopView.OrderCoffee).use;
            float until = Time.realtimeSinceStartup + 60;
            SidNPC rosa = null;
            while (Time.realtimeSinceStartup < until)
            {
                rosa = SidNPC.All.FirstOrDefault(n => n && n.person.shop == SidCoffeeShop.StoreId);
                if (rosa && !rosa.atHome && Vector3.Distance(rosa.transform.position, order.transform.position) < 3) break;
                yield return new WaitForSecondsRealtime(0.5f);
            }
            bool rosaIn = rosa && !rosa.atHome && Vector3.Distance(rosa.transform.position, order.transform.position) < 12;
            Info("Rosa " + (rosaIn ? "is at work behind the counter" : "has not come in yet") + (rosa ? " (" + F(Vector3.Distance(rosa.transform.position, order.transform.position)) + " m from the register)" : ""));
            game.PlaceAt(new SidSpawn { pos = L(0, 0.05f, 1.6f), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
            yield return new WaitForSecondsRealtime(0.4f);
            yield return ClickAt(room.TransformPoint(view.Areas.First(a => a.action == SidCoffeeShopView.OrderCoffee).box.center));
            bool Closed() => FindObjectsByType<Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Any(t => t && t.text.Contains("is closed right now"));
            yield return Until(() => SidWindows.HasOpen || Closed(), 14);
            if (rosaIn)
            {
                Check(SidWindows.HasOpen && game.Mode == SidGame.GameMode.Window, "Order Coffee: a click on the register opens the coffee shop's menu");
                Check(view.Active && Vector3.Distance(Cam.transform.position, pos1) < 0.001f, "the camera stays in its place behind the menu");
                yield return Shot("order-coffee", true);
            }
            else Check(Closed() || SidWindows.HasOpen, "Order Coffee: a click on the register reaches the coffee shop's own counter (closed until Rosa is at work: the counter's rule, as before)");
            if (SidWindows.HasOpen) { SidWindows.CloseAll(); yield return null; yield return null; }

            // ---- the rest of the room plays as before: the floor, a seat
            if (Pl.IsSeated) Pl.Stand();
            game.PlaceAt(new SidSpawn { pos = L(0, 0.05f, 1.6f), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
            yield return new WaitForSecondsRealtime(0.4f);
            foreach (var spot in new[] { L(-0.3f, 0, 3.4f), L(0.2f, 0, -1.6f) })
            {
                yield return ClickAt(spot);
                yield return Until(() => !Pl.Click.Active, 10);
                yield return new WaitForSecondsRealtime(0.2f);
                Check(Flat(Pl.transform.position - spot).magnitude < 0.5f, "a click on the floor walks there (" + room.InverseTransformPoint(spot).ToString("F1") + ": " + F(Flat(Pl.transform.position - spot).magnitude) + " m off)");
            }
            var seat = store.room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.CoffeeShop && i.id == "seat" && !i.occupied && i.label == "Armchair");
            if (seat)
            {
                SidInteractable got = null; yield return HoverAt(seat.transform.position, g => got = g);
                Check(got == seat, "a seat is still clicked as before (" + (got ? got.Prompt : "nothing") + ")");
            }
            yield return Shot("walked-about");

            // ---- Exit: back on Beacon Avenue, everything as it was
            Check(view.ExitDoor, "the room's door back to the street");
            exit.onClick.Invoke();
            yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(2.5f);
            Check(!Pl.InInterior && !SidRoom.Current && Vector3.Distance(Pl.transform.position, store.outside.position) < 1.5f, "Exit puts you back on Beacon Avenue, at the coffee shop's door");
            yield return CheckRestored("after Exit", view, store, shellR, open, windowViews, turns, clear0, bg0, occ0, pitch0, dist0, room);
            yield return Shot("street-after");

            // ---- in again, and out through the door itself
            if (streetDoor) game.Interact(streetDoor);
            yield return Until(() => Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(1.0f);
            Check(view.Active && Vector3.Distance(Cam.transform.position, pos1) < 0.01f, "going in again: the same fixed view");
            var door = view.ExitDoor;
            if (door) game.Interact(door);
            yield return Until(() => !Pl.InInterior && game.Mode == SidGame.GameMode.Play, 6);
            yield return new WaitForSecondsRealtime(2.5f);
            yield return CheckRestored("after leaving by the door", view, store, shellR, open, windowViews, turns, clear0, bg0, occ0, pitch0, dist0, room);

            Check(errors == 0, "no errors while playing (" + errors + ")");
            Finish();
        }

        IEnumerator CheckRestored(string when, SidCoffeeShopView view, SidStore store, MeshRenderer shellR, Transform open, Renderer[] windowViews, GameObject[] turns,
            CameraClearFlags clear0, Color bg0, bool occ0, float pitch0, float dist0, Transform room)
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
            Check(shellR && shellR.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.TwoSided && open && !open.gameObject.activeSelf && windowViews.All(r => !r.forceRenderingOff), when + ": the room is whole again (ceiling, front wall, windows)");
            Check(room.Cast<Transform>().Where(t => t.name == "Ceiling" || t.name == "Wall").All(t => !t.GetComponent<BoxCollider>() || t.GetComponent<BoxCollider>().enabled), when + ": the room's ceiling and front wall are solid boxes again");
            Check(turns.All(t => t.activeInHierarchy), when + ": the HUD's turn arrows are back");
            var townView = SidHUD.I.transform.Find("View controls/Button View");
            Check(townView && townView.gameObject.activeInHierarchy, when + ": the HUD's Town view button is back");
            Check(SidHUD.I.transform.Cast<Transform>().Select(c => c.GetComponent<Text>()).Any(t => t && t.text == SidControls.HudHintPointing), when + ": the HUD's own hint line is back");
            Check(view.ExitButton && !view.ExitButton.gameObject.activeInHierarchy, when + ": the Exit button is gone");
            // the camera turns again
            float yaw = Cam.yaw; Cam.Turn(45);
            yield return Until(() => Mathf.Abs(Mathf.DeltaAngle(yaw, Cam.yaw)) > 44f, 8);       // (it glides there, frame by frame)
            Check(Mathf.Abs(Mathf.DeltaAngle(yaw, Cam.yaw)) > 30f, when + ": the camera turns again (" + F(Mathf.DeltaAngle(yaw, Cam.yaw)) + " degrees)");
        }
    }
}
