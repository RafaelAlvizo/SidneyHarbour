using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance audit of the UI Toolkit Map screen (-sidneyMapScreenAudit &lt;folder&gt; -sidneySaveDir &lt;dir&gt;; the folders must
    /// have no spaces in their path).
    /// <para><b>Standalone</b> (add -sidneyMapStandalone, run with SidneyHarbor.Editor.SidTitleScreenRunner.Run): the panel alone in an empty scene.
    /// The town is stood in for (SidMapScreen's *Override hooks) with the places exactly where the approved prototype pins them, so the pictures
    /// can be compared with the prototype's (Tools/compare_map.py).  Writes checks.txt and PNGs: the open map, the hover states, the pop-up, the
    /// arrival toast, the opening motion, the layout against the design's numbers, colours, panning, zooming, hover sync, fast travel, the other
    /// players' markers and the layout at other window shapes.</para>
    /// <para><b>In the game</b> (run with SidTitleScreenRunner.RunInGame; it starts a new game itself): M opens the real screen in town; the pins are at the
    /// real shop doors, the red marker is the player, Confirm really moves the player to the doorstep, the HUD steps aside and comes back, and
    /// the phone's own Map tab still works.</para></summary>
    public sealed class SidMapScreenAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        RenderTexture mainRt;
        readonly Dictionary<string, int> calls = new Dictionary<string, int>();
        void Count(string name) { calls.TryGetValue(name, out var n); calls[name] = n + 1; }
        int Calls(string name) { calls.TryGetValue(name, out var n); return n; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyMapScreenAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Map screen audit").AddComponent<SidMapScreenAudit>();
        }

        void Awake()
        {
            try { folder = Path.GetFullPath(SidSave.Arg("-sidneyMapScreenAudit")); Directory.CreateDirectory(folder); }
            catch (Exception e) { Debug.LogError("map audit: " + e.Message); Application.Quit(2); return; }
            DontDestroyOnLoad(gameObject);
            Application.logMessageReceived += Log; StartCoroutine(Guard());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) { errors++; lines.Add("ERROR " + message); Flush(); }
            else if (type == LogType.Warning && (message.Contains("UIElements") || message.Contains("UI Toolkit") || message.Contains("USS") || message.Contains("UXML") || message.Contains("theme") || message.Contains("font") || message.Contains("line-height")))
                lines.Add("WARN " + message);
        }
        void Flush() { try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { lines.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; Flush(); }
        void Info(string text) { lines.Add("INFO " + text); Flush(); }

        /// <summary>A throw inside the run must not leave the editor in Play Mode with no result.</summary>
        IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(Run());
            while (stack.Count > 0)
            {
                var top = stack.Peek(); bool more; object current = null;
                try { more = top.MoveNext(); if (more) current = top.Current; }
                catch (Exception e) { errors++; failures++; lines.Add("FAIL the audit threw: " + e); Flush(); Finish(); yield break; }
                if (!more) { stack.Pop(); continue; }
                if (current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return current;
            }
        }

        static SidMapScreen S => SidMapScreen.Current;
        static bool CanRender => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
        static bool Near(Color c, int r, int g, int b, float tol = 0.02f) => Mathf.Abs(c.r - r / 255f) < tol && Mathf.Abs(c.g - g / 255f) < tol && Mathf.Abs(c.b - b / 255f) < tol;
        static string Rgb(Color c) => Mathf.RoundToInt(c.r * 255) + "," + Mathf.RoundToInt(c.g * 255) + "," + Mathf.RoundToInt(c.b * 255);
        IEnumerator Until(Func<bool> done, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
        static string F(float v) => v.ToString("0.#");
        static string F(Rect r) => F(r.xMin) + "," + F(r.yMin) + " " + F(r.width) + "x" + F(r.height);

        // ------------------------------------------------------------ the town of the approved prototype (src/data.ts: pixel positions on map.png)
        static readonly (string id, float x, float y)[] Proto =
        {
            ("home", 813, 891), ("arcade", 604, 1000), ("bank", 660, 1178), ("dept", 990, 1172), ("book", 900, 1006),
            ("library", 1574, 506), ("coffee", 1643, 660), ("stitchery", 1230, 1000), ("market", 1283, 1176), ("realty", 1550, 1000),
        };
        /// <summary>The world point drawn at a pixel of map.png (the inverse of SidMapScreen.ToMap).</summary>
        static Vector3 WorldOfImage(float px, float py)
        {
            var w = SidMapMarkers.World; float u = px / 2682f, v = 1f - (py - 6.8f) / 2346f;
            return new Vector3(w.xMin + u * w.width, 0, w.yMin + v * w.height);
        }
        static Vector3 ProtoWorld(string id) { var p = Proto.First(x => x.id == id); return WorldOfImage(p.x, p.y); }

        readonly Dictionary<string, Vector3?> town = new Dictionary<string, Vector3?>();
        Vector3? me; string blocked; string travelled;
        readonly List<(string name, Vector3 at, bool interior)> others = new List<(string, Vector3, bool)>();

        void Standin()
        {
            foreach (var p in Proto) town[p.id] = ProtoWorld(p.id);
            me = ProtoWorld("home");
            SidMapScreen.PlaceOverride = id => town.TryGetValue(id, out var at) ? at : null;
            SidMapScreen.PlayerOverride = () => me;
            SidMapScreen.PeersOverride = () => others;
            SidMapScreen.BlockedOverride = () => blocked;
            SidMapScreen.TravelOverride = id => { travelled = id; Count("travel"); };
        }

        // ------------------------------------------------------------ finding things (at 1920 x 1080 the panel's pixels are the design's)
        Rect R(string name) { var e = S.Element(name); return e == null ? new Rect(-9999, -9999, 0, 0) : e.worldBound; }
        Rect R(VisualElement e) => e == null ? new Rect(-9999, -9999, 0, 0) : e.worldBound;
        VisualElement Q(string name, string cls) => S.Element(name)?.Q(className: cls);
        void Expect(Rect r, string what, float x, float y, float w, float h, float tol = 1.5f)
        {
            bool ok = Mathf.Abs(r.xMin - x) <= tol && Mathf.Abs(r.yMin - y) <= tol && Mathf.Abs(r.width - w) <= tol && Mathf.Abs(r.height - h) <= tol;
            Check(ok, what + " sits where the design has it (" + F(r) + " vs " + x + "," + y + " " + w + "x" + h + ")");
        }
        bool Has(string name, string cls) { var e = S.Element(name); return e != null && e.ClassListContains(cls); }
        bool Press(string name) => SidMapScreen.Press(S.Element(name));
        bool Escape() { var hooks = SidGame.EscapeHandlers; for (int i = hooks.Count - 1; i >= 0; i--) if (hooks[i] != null && hooks[i]()) return true; return false; }

        // real pointer and wheel events on the map view, in panel pixels
        void Pointer(EventType type, Vector2 panel, Vector2 delta = default)
        {
            var view = S.Element("mp-viewport");
            var sys = new Event { type = type, mousePosition = panel, button = 0, delta = delta, clickCount = 1 };
            EventBase e = type == EventType.MouseDown ? PointerDownEvent.GetPooled(sys) : type == EventType.MouseUp ? (EventBase)PointerUpEvent.GetPooled(sys)
                : type == EventType.ScrollWheel ? (EventBase)WheelEvent.GetPooled(sys) : PointerMoveEvent.GetPooled(sys);
            using (e) { e.target = view; view.SendEvent(e); }
        }
        Vector2 ViewToPanel(Vector2 inView) { var v = R("mp-viewport"); return new Vector2(v.xMin + inView.x, v.yMin + inView.y); }

        // ------------------------------------------------------------ run
        IEnumerator Run()
        {
            bool standalone = Environment.GetCommandLineArgs().Contains("-sidneyMapStandalone");
            if (standalone) yield return RunStandalone(); else yield return RunInGame();
            Check(errors == 0, "zero runtime errors");
            Finish();
        }

        GameObject host;
        IEnumerator Reopen()
        {
            if (S != null) { Destroy(S.gameObject); yield return null; yield return null; }
            SidMapScreen.Create(host.transform, () => Count("close"));
            yield return Until(() => S != null && S.Ready, 30);
            S.SettleForAudit();
            yield return Wait(1.6f);                                             // the chrome's staggered arrival
        }

        IEnumerator RunStandalone()
        {
            Standin();
            var cam = new GameObject("Audit camera").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.80f, 0.70f, 0.80f);
            host = new GameObject("Audit host");
            SidMapScreen.Create(host.transform, () => Count("close"));
            yield return Until(() => S != null && S.Ready, 30);
            Check(S != null && S.Ready, "the UI Toolkit Map screen is up");
            if (S == null || !S.Ready) { Info("diagnosis: " + (S == null ? "SidMapScreen.Current is null" : S.Diagnose())); yield break; }
            if (CanRender)
            {
                mainRt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { name = "map audit main" };
                var s0 = SidMapScreen.PanelSettingsForAudit; s0.targetTexture = mainRt; s0.clearColor = true; s0.colorClearValue = new Color(0.80f, 0.70f, 0.80f, 1);
                yield return null; yield return null;
            }
            Info("window " + Screen.width + "x" + Screen.height + ", graphics " + SystemInfo.graphicsDeviceType);
            yield return Until(() => Mathf.Abs(S.Root.worldBound.width - 1920f) < 1f, 5);
            Check(Mathf.Abs(S.Root.worldBound.width - 1920f) < 1f && Mathf.Abs(S.Root.worldBound.height - 1080f) < 1f, "at 1920 x 1080 the panel is the design's frame (" + F(S.Root.worldBound) + ")");

            // two poses of the opening (pinned: batch mode may draw too few frames to catch the motion)
            S.SetHudRectForAudit(new Rect(1620, 36, 260, 260), 130);
            S.PoseForAudit(0f, 0f, false); yield return Wait(0.4f);
            yield return Shot("motion-0-hud");
            Expect(R("mp-frame"), "closed, the frame is the HUD minimap's circle", 1620, 36, 260, 260);
            S.PoseForAudit(0.45f, 0.55f, false); yield return null; yield return null;
            yield return Shot("motion-1-opening");
            S.PoseForAudit(0.9f, 1f, true); yield return Wait(1.2f);
            yield return Shot("motion-2-opening");
            S.SettleForAudit();
            yield return Wait(1.8f);

            yield return AuditFrames();
            if (Environment.GetCommandLineArgs().Contains("-sidneyMapRenderOnly")) yield break;
            yield return AuditLayout();
            yield return AuditColours();
            yield return AuditHover();
            yield return AuditCamera();
            yield return AuditTravel();
            yield return AuditTown();
            yield return AuditOpenClose();
            yield return AuditResolutions();
        }

        // ------------------------------------------------------------ the prototype's frames, as rendered
        IEnumerator AuditFrames()
        {
            yield return Shot("open");
            S.HoverForAudit("coffee", true); yield return Wait(1.8f);
            yield return Shot("hover-coffee");
            S.HoverForAudit("home", true); yield return Wait(1.8f);
            yield return Shot("hover-home");
            S.HoverForAudit("dept", true); yield return Wait(1.8f);
            S.AskForAudit("dept"); yield return Wait(1.0f);
            yield return Shot("modal");
            Info("modal: " + F(R("mp-modal")) + ", thumb " + F(R("mp-modal-thumb")) + ", title " + F(R("mp-modal-title")) + ", cancel " + F(R("modal-cancel")) + ", confirm " + F(R("modal-confirm")));
            Expect(R("mp-modal"), "the pop-up", 690, 280.5f, 540, 495, 2.5f);
            Expect(R("mp-modal-thumb"), "its building", 875, 328.5f, 170, 170, 2.5f);
            Expect(R("modal-cancel"), "Maybe Later", 776, 698.5f, 168, 53, 2.5f);
            Expect(R("modal-confirm"), "Confirm", 976, 698.5f, 168, 53, 2.5f);
            Check(S.TextOf("mp-modal-title") == "You are about to be teleported to the Department Store", "the pop-up names the place as a sentence (\"" + S.TextOf("mp-modal-title") + "\")");
            S.CancelTravel(); yield return Wait(0.4f);
            S.HoverForAudit(null, false); S.RecentreForAudit(); yield return Wait(0.6f);

            var toast = SidMapToast.Show("You arrived at the Department Store");
            yield return Until(() => toast && toast.Element != null, 5); yield return Wait(1.0f);
            yield return Shot("toast");
            if (toast && toast.Element != null)
            {
                Expect(toast.Element.worldBound, "the arrival toast", 743.5f, 48, 433, 48, 6f);
                Check(Near(toast.Element.resolvedStyle.backgroundColor, 237, 245, 230) && Near(toast.Element.resolvedStyle.borderTopColor, 71, 152, 0), "...in the success colours (pale green, green outline)");
                toast.PoseForAudit(0.99f); yield return Wait(0.3f);
                Check(!toast, "the toast removes itself when its time is up");
            }
            else Check(false, "the arrival toast was built");
        }

        // ------------------------------------------------------------ where things are (the prototype's own geometry at 1920 x 1080)
        IEnumerator AuditLayout()
        {
            S.HoverForAudit(null, false); S.RecentreForAudit(); yield return Wait(0.4f);
            Expect(R("mp-frame"), "the map frame", 420, 105, 1080, 870);
            Expect(R("mp-viewport"), "the map view", 432, 117, 1056, 846);
            Expect(R("mp-title-plaque"), "the title plaque", 739.8f, 125, 440.4f, 64, 6f);
            Check(Mathf.Abs(R("mp-title-plaque").center.x - 960f) < 1f && Mathf.Abs(R("mp-title-plaque").yMin - 125f) < 1f, "the plaque is centred on the frame, 20 px from its top");
            Check(S.TextOf("mp-title-text") == "Sidney Harbour Map", "it reads \"Sidney Harbour Map\"");
            Expect(R("zoom-in"), "Zoom in", 1409, 737, 53, 53);
            Expect(R("zoom-out"), "Zoom out", 1409, 802, 53, 53);
            Expect(R("locate-me"), "Locate me", 1409, 883, 53, 53);
            Expect(R("close-surface"), "Close", 1637, 991, 145.9f, 56, 5f);
            Check(Mathf.Abs(R("close-surface").center.x - 1710f) < 1.5f && Mathf.Abs(R("close-surface").yMin - 991f) < 1.5f, "Close is centred in the right gutter, 29 px from the bottom");
            Expect(R("close-keycap"), "its ESC keycap", 1723, 999, 51.9f, 40, 5f);
            Expect(R("mp-rule"), "the dashed rule under My Home", 102, 381, 216, 4);
            float[] leftTops = { 245, 425, 549, 673, 797 }, rightTops = { 241, 365, 489, 613, 737 };
            string[] left = { "home", "arcade", "bank", "dept", "book" }, right = { "library", "coffee", "stitchery", "market", "realty" };
            for (int i = 0; i < 5; i++)
            {
                Expect(R("loc-" + left[i]), "list: " + left[i], 68.5f, leftTops[i], 283, 100);
                Expect(R(Q("loc-" + left[i], "mp-loc__depth")), "  its pill", 129.5f, leftTops[i] + 24, 222, 64);
                Expect(R("loc-" + left[i] + "-thumb"), "  its building", 68.5f, leftTops[i], 100, 100);
                Expect(R("loc-" + right[i]), "list: " + right[i], 1559.5f, rightTops[i], 301, 100);
                Expect(R(Q("loc-" + right[i], "mp-loc__depth")), "  its pill", 1638.5f, rightTops[i] + 24, 222, 64);
            }
            // the labels are centred on their pills
            foreach (var id in left.Concat(right))
            {
                var name = S.Element("loc-" + id + "-name") as Label; var pill = R(Q("loc-" + id, "mp-loc__surface"));
                var m = name.MeasureTextSize(name.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                Check(Mathf.Abs(R(name).center.x - pill.center.x) < 1f && Mathf.Abs(R(name).center.y - pill.center.y) < 1.5f && m.x < pill.width - 24, "\"" + name.text + "\" is centred on its pill and fits (" + F(m.x) + " px of " + F(pill.width) + ")");
            }
            string[] labels = { "My Home", "Arcade", "Bank", "Dept. Store", "Sidney Bookstore", "Sidney Library", "Coffee House", "The Stitchery", "Fresh Market", "Homes Realty" };
            Check(left.Concat(right).Select(id => S.TextOf("loc-" + id + "-name")).SequenceEqual(labels), "the ten places read as in the design, in its order");

            // pins: the prototype has them at these centres with the player at home (the home pin is replaced by the red marker)
            var view = R("mp-viewport");
            (string id, float x, float y)[] pins = { ("arcade", 803.3f, 609), ("bank", 845.3f, 721.5f), ("dept", 1092.8f, 717.8f), ("book", 1025.3f, 612.8f), ("stitchery", 1272.8f, 609), ("market", 1312.5f, 720.8f), ("library", 1530.8f, 296.3f), ("coffee", 1582.5f, 393.8f), ("realty", 1512.8f, 609) };
            foreach (var p in pins)
            {
                var c = R("pin-" + p.id + "-disc").center;
                Check(Mathf.Abs(c.x - p.x) < 1.5f && Mathf.Abs(c.y - p.y) < 1.5f, "pin " + p.id + " is on its building (" + F(c.x) + "," + F(c.y) + " vs " + p.x + "," + p.y + ")");
            }
            Expect(R("pin-arcade-disc"), "a pin is a 76 px disc", 765.3f, 571, 76, 76);
            var marker = S.Element("mp-player").Q(className: "mp-player__art").worldBound;
            Expect(marker, "the red marker stands on My Home", 936, 483, 48, 62);
            Check(Has("pin-home", "is-current") && S.Element("pin-home-disc").resolvedStyle.opacity < 0.01f, "where the player is, the marker stands in for the pin");
            Check(S.CurrentPlace == "home" && Has("loc-home", "is-current"), "the list knows the player is at My Home");
            yield break;
        }

        // ------------------------------------------------------------ colours (the package's variables)
        IEnumerator AuditColours()
        {
            Color C(string name, string cls) => (cls == null ? S.Element(name) : Q(name, cls)).resolvedStyle.backgroundColor;
            Check(Near(S.Element("mp-backdrop").resolvedStyle.backgroundColor, 136, 180, 235), "backdrop blue (" + Rgb(S.Element("mp-backdrop").resolvedStyle.backgroundColor) + ")");
            Check(Near(C("mp-frame-face", null), 254, 247, 238) && Near(C("mp-frame-depth", null), 45, 67, 97), "frame: cream face, navy depth");
            Check(Near(C("mp-title-face", null), 46, 113, 94) && Near(S.Element("mp-title-face").resolvedStyle.borderTopColor, 255, 255, 255) && Near(S.Element("mp-title-text").resolvedStyle.color, 255, 255, 255), "plaque: green face, white outline, white words");
            Check(Near(C("loc-bank", "mp-loc__surface"), 254, 247, 238) && Near(C("loc-bank", "mp-loc__depth"), 45, 67, 97) && Near(S.Element("loc-bank-name").resolvedStyle.color, 45, 67, 97), "list pill: cream face, navy depth and words");
            Check(Near(C("pin-bank-disc", null), 36, 54, 78) && Near(S.Element("pin-bank-disc").resolvedStyle.borderTopColor, 255, 255, 255), "pin: dark navy disc, white rim");
            Check(Near(C("zoom-in", "mp-ibtn__surface"), 254, 247, 238) && Near(Q("zoom-in", "mp-ibtn__surface").resolvedStyle.borderTopColor, 45, 67, 97), "zoom buttons: cream face, navy outline");
            Check(Near(C("close-surface", null), 255, 255, 255) && Near(C("close-keycap", null), 45, 67, 97), "Close: white face, navy keycap");
            Check(Near(C("mp-modal-card", null), 254, 247, 238) && Near(S.Element("mp-modal").Q(className: "mp-modal__depth").resolvedStyle.backgroundColor, 239, 172, 79), "pop-up: cream card, amber depth");
            Check(Near(C("modal-confirm", "mp-cbtn__surface"), 24, 109, 217) && Near(C("modal-cancel", "mp-cbtn__surface"), 254, 247, 238), "Confirm is blue, Maybe Later cream");
            Check(S.Element("loc-bank-name").resolvedStyle.unityFontDefinition.fontAsset != null || S.Element("loc-bank-name").resolvedStyle.unityFontDefinition.font != null, "the list is set in its own font (Sour Gummy)");
            yield break;
        }

        // ------------------------------------------------------------ hover: list and pins together
        IEnumerator AuditHover()
        {
            S.HoverForAudit(null, false); S.RecentreForAudit(); yield return Wait(0.5f);
            var before = S.CameraCentre;
            S.HoverForAudit("coffee", true); yield return Wait(1.6f);
            Check(Has("loc-coffee", "is-active") && Has("pin-coffee", "is-active") && S.HoverPlace == "coffee", "hovering Coffee House in the list lights its pin too");
            Check(Near(Q("loc-coffee", "mp-loc__surface").resolvedStyle.backgroundColor, 24, 109, 217) && Near(S.Element("pin-coffee-disc").resolvedStyle.backgroundColor, 24, 109, 217), "both turn blue");
            Check(S.TextOf("loc-coffee-go") == "Teleport" && S.Element("loc-coffee-name").resolvedStyle.opacity < 0.05f && Q("loc-coffee", "mp-loc__go").resolvedStyle.opacity > 0.95f, "the name rolls out and \"Teleport\" rolls in");
            Check(Mathf.Abs(S.Element("pin-coffee-disc").worldBound.width - 76f * 1.18f) < 1.5f, "the pin grows to 118 % (" + F(S.Element("pin-coffee-disc").worldBound.width) + " px)");
            Check(S.Element("pin-coffee-label").resolvedStyle.opacity > 0.95f && S.TextOf("pin-coffee-label") == "Coffee House", "its name appears under the pin");
            Check((S.CameraCentre - before).magnitude > 100f, "the map pans toward the pin (" + F((S.CameraCentre - before).magnitude) + " map units)");
            var pin = S.Element("pin-coffee-disc").worldBound.center; var view = R("mp-viewport");
            Check(view.Contains(pin), "the hovered pin is inside the map view");
            int active = S.Places.Count(p => Has("loc-" + p.id, "is-active"));
            Check(active == 1, "only one place is highlighted at a time (" + active + ")");

            // the place the player is at
            S.HoverForAudit("home", true); yield return Wait(1.2f);
            Check(S.TextOf("loc-home-go") == "You’re here" && Near(Q("loc-home", "mp-loc__surface").resolvedStyle.backgroundColor, 254, 247, 238), "My Home answers \"You're here\" and keeps its resting fill");
            S.AskForAudit("home"); yield return null;
            Check(!S.ModalOpen, "clicking the place you are at does nothing");

            // from the map: a real pointer over a pin lights the list, and the map stays put
            S.HoverForAudit(null, false); S.RecentreForAudit(); yield return Wait(0.5f);
            before = S.CameraCentre;
            var bank = S.PinInView("bank");
            Pointer(EventType.MouseMove, ViewToPanel(bank)); yield return Wait(0.6f);
            Check(S.HoverPlace == "bank" && Has("loc-bank", "is-active") && Has("pin-bank", "is-active"), "the pointer over the Bank's pin lights the Bank in the list (hover: " + (S.HoverPlace ?? "none") + ")");
            Check((S.CameraCentre - before).magnitude < 0.5f, "a pin under the pointer does not slide away from it");
            Pointer(EventType.MouseMove, ViewToPanel(bank + new Vector2(0, 120))); yield return Wait(0.3f);
            Check(S.HoverPlace == null && !Has("loc-bank", "is-active"), "moving off the pin clears the highlight");
            yield return Shot("state-rest");
        }

        // ------------------------------------------------------------ panning and zooming
        IEnumerator AuditCamera()
        {
            S.HoverForAudit(null, false); S.RecentreForAudit(); yield return Wait(0.4f);
            Check(Mathf.Abs(S.Zoom - 0.75f) < 0.001f, "the map opens at the design's scale (" + S.Zoom.ToString("0.00") + ")");
            Check(Mathf.Abs(S.MinZoom - 846f / 1980f) < 0.002f, "zoomed all the way out the whole town fills the panel (" + S.MinZoom.ToString("0.000") + ")");

            // the buttons: x1.3 a press, about the middle of the view
            var mid = S.CameraCentre;
            Check(Press("zoom-in"), "Zoom in can be pressed"); yield return Wait(0.9f);
            Check(Mathf.Abs(S.Zoom - 0.975f) < 0.01f && (S.CameraCentre - mid).magnitude < 1f, "Zoom in: 0.75 -> 0.975, about the centre (" + S.Zoom.ToString("0.000") + ")");
            Press("zoom-in"); yield return Wait(0.2f); Press("zoom-in"); yield return Wait(0.9f);
            Check(Mathf.Abs(S.Zoom - 1.6f) < 0.01f, "it stops at the largest scale, 1.6 (" + S.Zoom.ToString("0.000") + ")");
            Check(!S.Element("zoom-in").enabledSelf && S.Element("zoom-out").enabledSelf, "...where Zoom in is switched off");
            yield return Shot("zoom-max");
            for (int i = 0; i < 7; i++) { Press("zoom-out"); yield return Wait(0.15f); }
            yield return Wait(0.9f);
            Check(Mathf.Abs(S.Zoom - S.MinZoom) < 0.005f && !S.Element("zoom-out").enabledSelf && S.Element("zoom-in").enabledSelf, "Zoom out stops at the whole town, where it is switched off (" + S.Zoom.ToString("0.000") + ")");
            yield return Shot("zoom-min");
            var world = S.Element("mp-world").worldBound; var view = R("mp-viewport");
            Check(world.xMin <= view.xMin + 0.5f && world.xMax >= view.xMax - 0.5f && world.yMin <= view.yMin + 0.5f && world.yMax >= view.yMax - 0.5f, "the map never leaves a gap inside its frame (" + F(world) + ")");
            var pinOut = S.Element("pin-bank-disc").worldBound;
            Check(Mathf.Abs(pinOut.width - 76f) < 1f, "pins keep their size while the map scales under them (" + F(pinOut.width) + " px)");

            // the wheel zooms about the pointer
            S.RecentreForAudit(); yield return Wait(0.3f);
            var at = new Vector2(300, 250); var under = S.CameraCentre + (at - new Vector2(528, 423)) / S.Zoom;
            Pointer(EventType.ScrollWheel, ViewToPanel(at), new Vector2(0, -3)); yield return Wait(0.9f);
            var after = S.CameraCentre + (at - new Vector2(528, 423)) / S.Zoom;
            Check(S.Zoom > 0.85f, "a wheel notch up zooms in (" + S.Zoom.ToString("0.000") + ")");
            Check((after - under).magnitude < 2f, "...keeping the map point under the pointer where it is (moved " + F((after - under).magnitude) + " map units)");
            Pointer(EventType.ScrollWheel, ViewToPanel(at), new Vector2(0, 3)); yield return Wait(0.9f);
            Check(Mathf.Abs(S.Zoom - 0.75f) < 0.02f, "a notch down zooms back out (" + S.Zoom.ToString("0.000") + ")");

            // dragging: real pointer events
            S.RecentreForAudit(); yield return Wait(0.3f);
            var start = S.CameraCentre; var grab = new Vector2(520, 420);
            Pointer(EventType.MouseDown, ViewToPanel(grab)); yield return null;
            Pointer(EventType.MouseMove, ViewToPanel(grab + new Vector2(-20, 0))); yield return null;
            Pointer(EventType.MouseMove, ViewToPanel(grab + new Vector2(-170, -60))); yield return null;
            yield return Wait(0.2f);
            Pointer(EventType.MouseUp, ViewToPanel(grab + new Vector2(-170, -60))); yield return Wait(0.3f);
            var moved = S.CameraCentre - start;
            Check(Mathf.Abs(moved.x - 150f / 0.75f) < 4f && Mathf.Abs(moved.y - 60f / 0.75f) < 4f, "dragging moves the map with the pointer (" + F(moved.x) + "," + F(moved.y) + " map units for 150,60 px)");
            Check(!S.ModalOpen, "a drag does not click what it ends on");

            // a throw glides on and comes to rest; the edges stop it
            S.RecentreForAudit(); yield return Wait(0.2f);
            start = S.CameraCentre;
            S.DragForAudit(new Vector2(-60, 0), true); yield return Wait(0.15f);
            float early = (S.CameraCentre - start).magnitude; yield return Wait(1.5f);
            float late = (S.CameraCentre - start).magnitude; yield return Wait(0.5f);
            Check(late > early + 20f && Mathf.Abs((S.CameraCentre - start).magnitude - late) < 3f, "a throw glides on and comes to rest (" + F(early) + " -> " + F(late) + " map units)");
            S.DragForAudit(new Vector2(99999, 99999), false); yield return null;
            Check(Mathf.Abs(S.CameraCentre.x - 528f / 0.75f) < 1f && Mathf.Abs(S.CameraCentre.y - 423f / 0.75f) < 1f, "the view stops at the map's edge (" + F(S.CameraCentre.x) + "," + F(S.CameraCentre.y) + ")");

            // Locate Me
            Check(Press("locate-me"), "Locate me can be pressed"); yield return Wait(1.6f);
            var marker = S.Element("mp-player").Q(className: "mp-player__art").worldBound; view = R("mp-viewport");
            Check(Mathf.Abs(marker.center.x - view.center.x) < 3f && Mathf.Abs(marker.yMax - 5f - view.center.y) < 3f, "Locate me brings your marker to the middle (" + F(marker.center.x - view.center.x) + "," + F(marker.yMax - 5f - view.center.y) + " px off)");
        }

        // ------------------------------------------------------------ fast travel
        IEnumerator AuditTravel()
        {
            S.HoverForAudit(null, false); S.RecentreForAudit(); yield return Wait(0.4f);
            // a real click on a pin
            var at = S.PinInView("market");
            Pointer(EventType.MouseDown, ViewToPanel(at)); yield return null;
            Pointer(EventType.MouseUp, ViewToPanel(at)); yield return Wait(0.8f);
            Check(S.ModalOpen && S.ModalPlace == "market" && S.TextOf("mp-modal-title") == "You are about to be teleported to the Fresh Market", "clicking a pin asks before travelling (\"" + S.TextOf("mp-modal-title") + "\")");
            Check(S.TextOf("mp-modal-note") == "Coming soon", "Fresh Market shows its status");
            Check(S.Element("mp-modal").resolvedStyle.opacity > 0.95f && S.Element("mp-scrim").resolvedStyle.opacity > 0.95f && Has("mp-root", "is-modal"), "the pop-up is up and the map is shaded");
            Check(S.Element("mp-modal-thumb").resolvedStyle.backgroundImage.texture == Resources.Load<Texture2D>("UI/Map/place-market"), "it shows the Fresh Market's building");
            Check(!S.Places.Any(p => Has("loc-" + p.id, "is-active")), "nothing stays highlighted behind the pop-up");
            Check(Escape() && !S.ModalOpen && S.State == SidMapScreen.Phase.Open, "Esc cancels the pop-up and leaves the map open");
            yield return Wait(0.4f);
            Check(S.Element("mp-modal").resolvedStyle.display == DisplayStyle.None && Calls("travel") == 0, "cancelled: the pop-up is gone and nobody travelled");

            // from the list; Maybe Later
            Check(Press("loc-bank"), "a place in the list can be pressed"); yield return Wait(0.7f);
            Check(S.ModalOpen && S.ModalPlace == "bank", "pressing the Bank asks about the Bank");
            Check(Press("modal-cancel") && !S.ModalOpen, "Maybe Later cancels"); yield return Wait(0.4f);

            // can't travel right now: the pop-up says why and Confirm is off
            blocked = "Step out first, then travel.";
            Press("loc-bank"); yield return Wait(0.7f);
            Check(S.ModalOpen && S.TextOf("mp-modal-note") == blocked && S.Element("mp-modal-note").resolvedStyle.display != DisplayStyle.None && !S.Element("modal-confirm").enabledSelf, "when you can't travel the pop-up says why and Confirm is switched off");
            yield return Shot("state-blocked");
            S.ConfirmTravel(); yield return null;
            Check(Calls("travel") == 0 && S.ModalOpen, "...and confirming does nothing");
            blocked = null; S.CancelTravel(); yield return Wait(0.4f);

            // Confirm: the map closes, then you travel
            Press("loc-dept"); yield return Wait(0.7f);
            int closes = Calls("close");
            Check(Press("modal-confirm"), "Confirm can be pressed");
            Check(!S.ModalOpen && S.State == SidMapScreen.Phase.Closing && Calls("travel") == 0, "Confirm closes the map first");
            yield return Until(() => Calls("travel") > 0, 6);
            Check(Calls("close") == closes + 1 && Calls("travel") == 1 && travelled == "dept", "once it has closed, the close action runs once and the trip is to the Department Store (" + travelled + ")");
            me = town["dept"]; yield return Reopen();
            Check(S.CurrentPlace == "dept" && Has("loc-dept", "is-current") && S.TextOf("loc-dept-go") == "You’re here", "reopened after the trip: you are at the Department Store");
            var marker = S.Element("mp-player").Q(className: "mp-player__art").worldBound; var door = ViewToPanel(S.MapInView(SidMapScreen.ToMap(town["dept"].Value)));
            Check(Mathf.Abs(marker.center.x - door.x) < 1.5f && Mathf.Abs(marker.yMax - 5f - door.y) < 1.5f, "the red marker's tip is on the Department Store");
            Check(!Has("loc-home", "is-current") && S.Element("pin-home-disc").resolvedStyle.opacity > 0.95f, "My Home is a place to travel to again");
            yield return Shot("state-after-travel");
            me = town["home"]; yield return Wait(0.2f);
        }

        // ------------------------------------------------------------ the town changes under it: you, the others, the places
        IEnumerator AuditTown()
        {
            S.HoverForAudit(null, false); S.RecentreForAudit(); yield return Wait(0.4f);
            // you walk: the marker follows
            var walk = WorldOfImage(1100, 1096);
            me = walk; yield return null; yield return null;
            var marker = S.Element("mp-player").Q(className: "mp-player__art").worldBound; var want = ViewToPanel(S.MapInView(SidMapScreen.ToMap(walk)));
            Check(Mathf.Abs(marker.center.x - want.x) < 1.5f && Mathf.Abs(marker.yMax - 5f - want.y) < 1.5f, "the red marker follows the player (" + F(marker.center.x - want.x) + "," + F(marker.yMax - 5f - want.y) + " px off)");
            Check(S.CurrentPlace == null && !S.Places.Any(p => Has("loc-" + p.id, "is-current")), "out on the street no place says \"You're here\"");

            // the game's own rectangle: the corners of the town are the corners of the picture
            var w = SidMapMarkers.World;
            var a = SidMapScreen.ToMap(new Vector3(w.xMin, 0, w.yMax)); var b = SidMapScreen.ToMap(new Vector3(w.xMax, 0, w.yMin));
            Check(Mathf.Abs(a.x) < 1f && Mathf.Abs(a.y) < 12f && Mathf.Abs(b.x - 2682f) < 1f && Mathf.Abs(b.y - 1980f) < 12f, "the picture covers the same town rectangle as the other maps (" + F(a.x) + "," + F(a.y) + " to " + F(b.x) + "," + F(b.y) + ")");
            // Beacon Avenue and First Street cross where the picture draws that crossing
            var cross = SidMapScreen.ToMap(new Vector3(-95, 0, 0));
            Check(Mathf.Abs(cross.x - 1362.5f) < 4f && Mathf.Abs(cross.y - 1096f * 1980f / 2346f) < 4f, "Beacon Avenue x First Street is on the picture's crossing (" + F(cross.x) + "," + F(cross.y) + ")");

            // the other players in town
            others.Add(("Marina", WorldOfImage(1000, 1096), false)); others.Add(("Tobias", WorldOfImage(1230, 1010), true));
            yield return null; yield return Wait(0.3f);
            Check(S.PeerCount == 2, "every other player has a marker (" + S.PeerCount + ")");
            var names = S.Element("mp-peers").Query<Label>().ToList().Select(l => l.text).OrderBy(x => x).ToArray();
            Check(names.SequenceEqual(new[] { "Marina", "Tobias (indoors)" }), "...with their names (" + string.Join(", ", names) + ")");
            var peer = S.Element("mp-peers").Q(className: "mp-peer__disc").worldBound; want = ViewToPanel(S.MapInView(SidMapScreen.ToMap(others[0].at)));
            Check(Mathf.Abs(peer.center.x - want.x) < 1.5f && Mathf.Abs(peer.center.y - want.y) < 1.5f, "...where they are");
            others[0] = ("Marina", WorldOfImage(1040, 1096), false); yield return null; yield return null;
            peer = S.Element("mp-peers").Q(className: "mp-peer__disc").worldBound; want = ViewToPanel(S.MapInView(SidMapScreen.ToMap(others[0].at)));
            Check(Mathf.Abs(peer.center.x - want.x) < 1.5f, "...and they move as the players do");
            yield return Shot("state-players");
            others.RemoveAt(1); yield return null; yield return null;
            Check(S.PeerCount == 1, "a player who leaves loses their marker");
            others.Clear(); yield return null; yield return null;

            // a place that is not in town
            town["realty"] = null; yield return Wait(1.3f);
            Check(Has("loc-realty", "is-closed") && S.Element("pin-realty").resolvedStyle.display == DisplayStyle.None, "a place that isn't in town has no pin and is marked in the list");
            S.HoverForAudit("realty", true); yield return Wait(0.6f);
            Check(S.TextOf("loc-realty-go") == "Not open" && Near(Q("loc-realty", "mp-loc__surface").resolvedStyle.backgroundColor, 254, 247, 238), "...it answers \"Not open\"");
            Press("loc-realty"); yield return Wait(0.3f);
            Check(!S.ModalOpen && S.Element("mp-note").resolvedStyle.opacity > 0.9f && S.TextOf("mp-note-text").Contains("Homes Realty"), "pressing it explains instead of asking (\"" + S.TextOf("mp-note-text") + "\")");
            yield return Shot("state-closed-place");
            S.HoverForAudit(null, false);
            town["home"] = null; yield return Wait(1.3f);
            S.HoverForAudit("home", true); yield return Wait(0.5f);
            Check(S.TextOf("loc-home-go") == "No home yet", "before you have a home, My Home says so");
            S.HoverForAudit(null, false);
            town["realty"] = ProtoWorld("realty"); town["home"] = ProtoWorld("home"); yield return Wait(1.3f);
            Check(!Has("loc-realty", "is-closed") && S.Element("pin-realty").resolvedStyle.display != DisplayStyle.None, "back in town, it is a place to travel to again");

            // doors that share a block: their pins step apart instead of covering each other
            town["coffee"] = WorldOfImage(1300, 1150); town["library"] = WorldOfImage(1345, 1150); town["bank"] = WorldOfImage(1322, 1040);
            yield return Wait(1.3f);
            float d1 = (S.PinInView("coffee") - S.PinInView("library")).magnitude, d2 = (S.PinInView("bank") - S.PinInView("library")).magnitude, d3 = (S.PinInView("bank") - S.PinInView("coffee")).magnitude, d4 = (S.PinInView("market") - S.PinInView("coffee")).magnitude;
            Check(d1 >= 76f && d2 >= 76f && d3 >= 76f && d4 >= 76f, "pins of neighbouring doors do not cover each other (" + F(d1) + ", " + F(d2) + ", " + F(d3) + ", " + F(d4) + " px apart)");
            float drift = (S.PinInView("coffee") - S.MapInView(SidMapScreen.ToMap(town["coffee"].Value))).magnitude;
            Check(drift < 60f, "...and stay by their own door (" + F(drift) + " px)");
            yield return Shot("state-neighbours");
            foreach (var p in Proto) town[p.id] = ProtoWorld(p.id);
            me = town["home"]; yield return Wait(1.3f);
        }

        // ------------------------------------------------------------ opening and closing
        IEnumerator AuditOpenClose()
        {
            yield return Reopen();
            Check(S.State == SidMapScreen.Phase.Open && Has("mp-root", "is-open"), "the map is open");
            Check(S.Element("close-button").resolvedStyle.opacity > 0.95f && S.Element("loc-home").resolvedStyle.opacity > 0.95f && S.Element("mp-title").resolvedStyle.opacity > 0.95f, "its title, lists and Close have arrived");
            int closes = Calls("close");
            Check(Press("close-button") && S.State == SidMapScreen.Phase.Closing, "Close starts the closing motion");
            yield return Wait(0.25f);
            Check(S.Element("loc-home").resolvedStyle.opacity < 0.2f, "the lists leave at once");
            yield return Until(() => Calls("close") > closes, 6);
            Check(Calls("close") == closes + 1 && S.State == SidMapScreen.Phase.Hud, "then the close action runs, once");
            Expect(R("mp-frame"), "closed, the frame is back in the HUD's corner", 1920 - 40 - 260, 36, 260, 260, 2f);
            Check(S.Element("mp-backdrop").resolvedStyle.display == DisplayStyle.None, "and the backdrop is gone");

            yield return Reopen();
            closes = Calls("close");
            Check(Escape() && S.State == SidMapScreen.Phase.Closing, "Esc closes the map");
            yield return Until(() => Calls("close") > closes, 6);
            Check(Calls("close") == closes + 1 && Calls("travel") == 1, "...without travelling anywhere");
            yield return Reopen();
        }

        // ------------------------------------------------------------ other window shapes
        IEnumerator AuditResolutions()
        {
            if (!CanRender) { Info("resolutions: skipped (no graphics device)"); yield break; }
            var settings = SidMapScreen.PanelSettingsForAudit;
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1366, 768), new Vector2Int(1600, 900), new Vector2Int(2560, 1440), new Vector2Int(3840, 2160), new Vector2Int(1920, 1200), new Vector2Int(1280, 800), new Vector2Int(2560, 1080), new Vector2Int(3440, 1440), new Vector2Int(1024, 768), new Vector2Int(1280, 1024), new Vector2Int(800, 600) })
            {
                string label = size.x + "x" + size.y;
                var rt = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32) { name = "map audit " + label };
                settings.targetTexture = rt; settings.clearColor = true; settings.colorClearValue = new Color(0.80f, 0.70f, 0.80f, 1);
                yield return null; yield return null; yield return Wait(0.4f);
                S.SettleForAudit(); S.RecentreForAudit(); yield return null; yield return null;
                var root = S.Root.worldBound; var frame = R("mp-frame");
                float k = size.x / root.width, px = Mathf.Max(1f, 1.3f / k);            // (one screen pixel, in design pixels: edges snap to the pixel grid)
                Check(root.width >= SidMapScreen.MinWidth - 0.5f && root.height >= SidMapScreen.DesignHeight - 0.5f, label + ": the panel has room for the frame and both lists (" + F(root.width) + "x" + F(root.height) + " design px, scale " + k.ToString("0.00") + ")");
                Check(Mathf.Abs(frame.width - 1080f) < px && Mathf.Abs(frame.height - 870f) < px && Mathf.Abs(frame.center.x - root.center.x) < px && Mathf.Abs(frame.center.y - root.center.y) < px, label + ": the frame keeps its shape, in the middle (" + F(frame) + ")");
                bool inside = true, clear = true;
                var names = S.Places.Select(p => "loc-" + p.id).Concat(new[] { "close-button", "mp-rule" }).ToList();
                foreach (var name in names)
                {
                    var r = R(name);
                    if (r.xMin < root.xMin - 0.5f || r.xMax > root.xMax + 0.5f || r.yMin < root.yMin - 0.5f || r.yMax > root.yMax + 0.5f) { inside = false; Info(label + ": " + name + " is off screen (" + F(r) + ")"); }
                    if (r.Overlaps(new Rect(frame.xMin - 4, frame.yMin, frame.width + 8, frame.height + 4))) { clear = false; Info(label + ": " + name + " runs onto the map (" + F(r) + ")"); }
                }
                Check(inside, label + ": both lists, the rule and Close are on screen");
                Check(clear, label + ": nothing in the gutters touches the map frame");
                bool apart = true;
                for (int i = 0; i < names.Count; i++) for (int j = i + 1; j < names.Count; j++) if (R(names[i]).Overlaps(R(names[j]))) { apart = false; Info(label + ": " + names[i] + " overlaps " + names[j]); }
                Check(apart, label + ": no two controls overlap");
                foreach (var name in new[] { "mp-title-plaque", "zoom-in", "zoom-out", "locate-me" })
                {
                    var r = R(name);
                    if (r.xMin < frame.xMin || r.xMax > frame.xMax || r.yMin < frame.yMin || r.yMax > frame.yMax) { inside = false; Info(label + ": " + name + " leaves the frame"); }
                }
                Check(inside, label + ": the plaque and the three map buttons stay inside the frame");
                var thumb = R("loc-bank-thumb");
                Check(Mathf.Abs(thumb.width - thumb.height) < px, label + ": pictures keep their proportions (" + F(thumb.width) + " x " + F(thumb.height) + ")");
                bool fits = true;
                foreach (var t in S.Root.Query<TextElement>().ToList())
                {
                    if (string.IsNullOrEmpty(t.text) || t.resolvedStyle.display == DisplayStyle.None || t.name == "mp-modal-title" || t.name == "mp-modal-note" || t is Button) continue;
                    var m = t.MeasureTextSize(t.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                    if (m.x > t.contentRect.width + 1.5f && t.contentRect.width > 0) { fits = false; Info(label + ": \"" + t.text + "\" is " + F(m.x) + " px in a " + F(t.contentRect.width) + " px box"); }
                }
                Check(fits, label + ": every text fits its box");
                if (size.x != 1920 || size.y != 1080) yield return SaveTexture(rt, "resolution-" + label);
                // with the pop-up up
                S.AskForAudit("dept"); yield return null; yield return null; yield return Wait(0.8f);
                var modal = R("mp-modal");
                Check(modal.xMin >= root.xMin && modal.xMax <= root.xMax && modal.yMin >= root.yMin && modal.yMax <= root.yMax && Mathf.Abs(modal.center.x - root.center.x) < 1f, label + ": the pop-up is in the middle of the screen");
                if (size.x == 1024 || size.x == 3440) yield return SaveTexture(rt, "resolution-" + label + "-modal");
                S.CancelTravel(); yield return Wait(0.3f);
                settings.targetTexture = mainRt;
                rt.Release(); Destroy(rt);
                yield return null;
            }
        }

        // ------------------------------------------------------------ in the game: the real town
        IEnumerator RunInGame()
        {
            yield return Wait(5f);
            if (SidGame.I) SidGame.I.NewGame("Map check", new SidLook());
            yield return Wait(7f);
            yield return Until(() => SidGame.I && SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play && SidPlayer.I, 120);
            var g = SidGame.I;
            Check(g && g.Started && g.Mode == SidGame.GameMode.Play, "the game is running in town");
            if (!g || !g.Started) yield break;
            yield return Wait(3f);
            foreach (var st in SidStore.All.Where(x => x)) Info("store " + st.id + " (" + st.kind + ") \"" + st.label + "\" door " + st.DoorPosition.ToString("F1") + (st.outside ? "" : " (no outside spot)"));
            var start = SidPlayer.I.transform.position;
            Info("player at " + start.ToString("F1") + ", home door " + (SidMapMarkers.HomeDoor().HasValue ? SidMapMarkers.HomeDoor().Value.ToString("F1") : "none"));

            SidMapScreen.Open();
            yield return Until(() => S != null && S.Ready, 30);
            Check(S != null && S.Ready, "M opens the Map screen in town");
            if (S == null || !S.Ready) yield break;
            Check(g.Mode == SidGame.GameMode.Window && SidWindows.HasOpen && SidWindows.IsTop(S.gameObject), "it is the top window (mode " + g.Mode + ")");
            Check(SidHUD.I && SidHUD.I.MinimapRect && !SidHUD.I.MinimapRect.gameObject.activeInHierarchy, "the HUD steps aside while it is open");
            if (CanRender)
            {
                mainRt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { name = "map audit main" };
                var s0 = SidMapScreen.PanelSettingsForAudit; s0.targetTexture = mainRt; s0.clearColor = true; s0.colorClearValue = new Color(0.80f, 0.70f, 0.80f, 1);
                yield return null; yield return null;
            }
            yield return Until(() => S.State == SidMapScreen.Phase.Open, 8);
            Check(S.State == SidMapScreen.Phase.Open, "the opening motion finishes by itself");
            yield return Wait(2f);
            yield return Shot("game-open");

            // every place of the design is a real place in town, pinned at its street door
            foreach (var p in S.Places)
            {
                if (p.landmark.HasValue)
                {
                    Check(p.available && Vector3.Distance(p.pinWorld,p.landmark.Value) < .1f, p.label + " is pinned at the activity");
                    Check(p.map.x > 0 && p.map.x < SidMapScreen.MapWidth && p.map.y > 0 && p.map.y < SidMapScreen.MapHeight, "  on the picture");
                    continue;
                }
                var store = p.store == null ? null : SidStore.Get(p.store);
                var door = p.store == null ? SidMapMarkers.HomeDoor() : store ? store.DoorPosition : (Vector3?)null;
                if (p.store != null) Check(store && p.available, p.label + " is the town's \"" + (store ? store.label : "?") + "\" (" + p.store + ")");
                else Info("My Home: " + (p.available ? "at " + p.world.ToString("F1") : "no home yet"));
                if (!door.HasValue || !p.available) continue;
                Check((p.world - door.Value).magnitude < 0.1f, "  its street door is " + door.Value.ToString("F1"));
                float inFromDoor = (p.pinWorld - door.Value).magnitude;
                var entrance = store ? SidTownOverview.Doorstep(store) : null;
                var facing = entrance == null ? Vector3.zero : entrance.faces - door.Value;
                facing.y = 0;
                bool inset = facing.sqrMagnitude > .04f ? Vector3.Dot((p.pinWorld-door.Value).normalized,facing.normalized) > .99f && inFromDoor > 4f && inFromDoor < 12f : inFromDoor < .1f;
                Check(store ? inset : inFromDoor > 4f && inFromDoor < 12f, "  its pin is on the building, " + F(inFromDoor) + " m in from the door (" + p.pinWorld.ToString("F1") + " -> map " + F(p.map.x) + "," + F(p.map.y) + ")");
                Check(p.map.x > 0 && p.map.x < SidMapScreen.MapWidth && p.map.y > 0 && p.map.y < SidMapScreen.MapHeight, "  which is on the picture");
            }
            var me = SidMapMarkers.LocalMapPoint();
            Check(me.HasValue && (S.PlayerOnMap - SidMapScreen.ToMap(me.Value)).magnitude < 0.5f, "the red marker is the player, by the same rule as the HUD minimap and the phone map");
            Check(S.PeerCount == SidPlayerIdentity.Players.Count(x => x != null && !x.Local && x.HasPosition && !x.Hidden), "one marker per other player in the session (" + S.PeerCount + ")");

            // hover and the pop-up, here
            S.HoverForAudit("bank", true); yield return Wait(1.6f);
            yield return Shot("game-hover-bank");
            Check(S.Element("loc-bank").ClassListContains("is-active") && S.Element("pin-bank").ClassListContains("is-active"), "hovering the Bank lights its pin");
            S.AskForAudit("bank"); yield return Wait(1f);
            Check(S.ModalOpen && S.TextOf("mp-modal-title") == "You are about to be teleported to the Bank", "the pop-up asks about the Bank");
            Check(S.Element("modal-confirm").enabledSelf, "you can travel from where you stand (" + (S.TextOf("mp-modal-note") ?? "") + ")");
            yield return Shot("game-modal-bank");
            Check(SidWindows.Escape() && !S.ModalOpen && S != null && g.Mode == SidGame.GameMode.Window, "Esc (the game's own route) cancels the pop-up only");
            yield return Wait(0.5f);

            // Confirm really takes the player to the Bank's doorstep
            S.AskForAudit("bank"); yield return Wait(0.8f);
            var bank = SidStore.Get("bank");
            Check(SidMapScreen.Press(S.Element("modal-confirm")), "Confirm can be pressed");
            yield return Until(() => S == null, 8);
            Check(S == null, "the map closes");
            yield return Until(() => g.Mode == SidGame.GameMode.Play && bank && (SidPlayer.I.transform.position - bank.DoorPosition).magnitude < 3f, 10);
            var now = SidPlayer.I.transform.position;
            Check(bank && (now - bank.DoorPosition).magnitude < 3f, "the player is at the Bank's doorstep (" + now.ToString("F1") + ", door " + (bank ? bank.DoorPosition.ToString("F1") : "?") + ")");
            Check(g.Mode == SidGame.GameMode.Play && !SidWindows.HasOpen, "and the game is back in play");
            yield return Until(() => SidMapToast.Current && SidMapToast.Current.Element != null, 6);
            Check(SidMapToast.Current && SidMapToast.Current.Text == "You arrived at the Bank", "the arrival note says \"You arrived at the Bank\"");
            yield return Wait(0.8f);
            yield return Shot("game-arrived");
            Check(SidHUD.I.MinimapRect.gameObject.activeInHierarchy || !SidSave.Settings.showMinimap, "the HUD is back");

            // reopened there: you are at the Bank
            yield return Wait(1f);
            SidMapScreen.Open();
            yield return Until(() => S != null && S.Ready && S.State == SidMapScreen.Phase.Open, 12);
            yield return Wait(1.8f);
            Check(S != null && S.CurrentPlace == "bank" && S.TextOf("loc-bank-go") == "You’re here", "reopened: the Bank says \"You're here\"");
            yield return Shot("game-at-bank");
            // doors on one block: no pin covers another
            float nearest = float.MaxValue; string pair = "";
            var live = S.Places.Where(p => p.available && p.id != S.CurrentPlace).ToList();
            for (int i = 0; i < live.Count; i++) for (int j = i + 1; j < live.Count; j++)
            {
                float d = (S.PinInView(live[i].id) - S.PinInView(live[j].id)).magnitude;
                if (d < nearest) { nearest = d; pair = live[i].id + " / " + live[j].id; }
            }
            Check(nearest >= 76f, "no pin covers another on Beacon Avenue (closest: " + pair + ", " + F(nearest) + " px)");

            // M and Esc close it; the phone's map is still there
            Check(SidWindows.Escape(), "Esc is taken by the map");
            yield return Until(() => S == null, 8);
            Check(S == null && g.Mode == SidGame.GameMode.Play, "Esc closes the map and play resumes (mode " + g.Mode + ")");
            yield return Wait(0.5f);
            SidPhone.Open("map"); yield return Wait(1.5f);
            Check(SidPhone.IsOpen && g.Mode == SidGame.GameMode.Phone, "the phone's own Map tab (directions, routes, legend) still opens");
            SidPhone.Close(); yield return Wait(0.5f);
            Check(g.Mode == SidGame.GameMode.Play, "and closes back to play");
        }

        // ------------------------------------------------------------ pictures
        IEnumerator Shot(string name)
        {
            if (!CanRender || mainRt == null) yield break;
            yield return Wait(0.3f);
            yield return null; yield return null;
            Save(mainRt, name + "-1920x1080");
        }
        IEnumerator SaveTexture(RenderTexture rt, string name) { yield return null; yield return null; Save(rt, name); }
        void Save(RenderTexture rt, string name)
        {
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = old;
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
        }

        void Finish()
        {
            lines.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures); Flush();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
#else
            Application.Quit(failures == 0 ? 0 : 1);
#endif
        }
    }
}
