using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance audit of the phone and the new HUD (SH-051, SidPhoneScreen) in the real game:
    /// -sidneyPhoneAudit &lt;folder&gt; -sidneySaveDir &lt;dir&gt; (folders without spaces; LocalToolData/phone-run.ps1 runs it).
    /// It starts a new game and walks every screen the way the player does: the HUD (quest card, clock, Phone button, minimap),
    /// P opening the phone, each app (Call My Car, Wallet, Inventory and its tabs, Friends, Friend Request, Add Friends empty /
    /// results / sent), the banners, Back / Home / Close / Esc, and the HUD coming back.  The real game first, then the prototype's
    /// people (SidPhoneScreen.Demo) for the screens that need friends and a full bag.  Writes checks.txt and a PNG of every screen.
    /// With -sidneyPhoneAuditHelp only Help and the tutorial it starts are looked at.  -sidneyPhoneAuditMedia says where Help's
    /// pictures should have come from: storage, kept, local (the editor's Media/) or none (the stand-ins show).</summary>
    public sealed class SidPhoneAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyPhoneAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Phone audit").AddComponent<SidPhoneAudit>();
        }

        void Awake()
        {
            try { folder = Path.GetFullPath(SidSave.Arg("-sidneyPhoneAudit")); Directory.CreateDirectory(folder); }
            catch (Exception e) { Debug.LogError("phone audit: " + e.Message); Application.Quit(2); return; }
            DontDestroyOnLoad(gameObject);
            Application.logMessageReceived += Log; StartCoroutine(Guard());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) { errors++; lines.Add("ERROR " + message); Flush(); }
            else if (type == LogType.Warning && (message.Contains("UIElements") || message.Contains("UI Toolkit") || message.Contains("USS") || message.Contains("UXML") || message.Contains("phone") || message.Contains("font")))
                lines.Add("WARN " + message);
        }
        void Flush() { try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { lines.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; Flush(); }
        void Info(string text) { lines.Add("INFO " + text); Flush(); }

        IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(Sequence());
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

        static IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        IEnumerator Until(Func<bool> done, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Rest() { yield return Frames(2); yield return Until(() => SidPhoneScreen.Settled, 4); yield return Wait(0.25f); }
        static string F(float v) => v.ToString("0.#");
        static string F(Rect r) => F(r.xMin) + "," + F(r.yMin) + " " + F(r.width) + "x" + F(r.height);
        /// <summary>In a built player: the screen itself, as the player sees it (the pictures above draw the uGUI HUD through the camera's grading).</summary>
        IEnumerator ScreenShot(string name)
        {
            if (Application.isEditor || Application.isBatchMode) yield break;
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(folder, name + "-screen.png"), tex.EncodeToPNG()); } catch (Exception e) { Info("could not save " + name + ": " + e.Message); }
            Destroy(tex);
        }
        static Rect R(string name) { var e = SidPhoneScreen.Element(name); return e == null ? new Rect(-9999, -9999, 0, 0) : e.worldBound; }
        static bool Shown(string name)
        {
            var e = SidPhoneScreen.Element(name);
            if (e == null) return false;
            for (var p = e; p != null; p = p.parent)
                if (p.resolvedStyle.display == DisplayStyle.None || p.resolvedStyle.visibility == Visibility.Hidden || p.resolvedStyle.opacity < 0.05f) return false;
            return true;
        }
        static Rect Panel { get { var s = SidPhoneScreen.Stage; return s == null ? Rect.zero : s.worldBound; } }
        static bool Inside(Rect r, float slack = 1) { var p = Panel; return r.width > 0 && r.xMin >= p.xMin - slack && r.yMin >= p.yMin - slack && r.xMax <= p.xMax + slack && r.yMax <= p.yMax + slack; }
        bool Press(string id) { bool ok = SidPhoneScreen.Press(id); if (!ok) Info("no control \"" + id + "\" right now"); return ok; }
        static string State => SidPhoneScreen.State;
        static string Txt(string name) => SidPhoneScreen.TextOf(name) ?? "(none)";

        /// <summary>A 1920 x 1080 picture of this document and, with <paramref name="town"/>, the game and its uGUI HUD behind it.  Batch
        /// mode draws no screen (ScreenCapture never returns), so the camera and the panel each draw into a texture and the two are
        /// laid over each other here, in linear light as the game does.</summary>
        IEnumerator Shot(string name, bool town = false)
        {
            yield return Wait(0.2f);
            var stage = SidPhoneScreen.Stage;
            var settings = stage != null && stage.panel is IRuntimePanel runtime ? runtime.panelSettings : null;
            if (!settings || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { Info(name + ": no picture (the panel cannot be drawn here)"); yield break; }
            const int W = 1920, H = 1080;
            Color32[] back = null;
            var cam = SidCamera.I ? SidCamera.I.cam : null;
            if (town && cam)
            {
                var world = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
                var canvas = SidHUD.I ? SidHUD.I.GetComponentInParent<Canvas>() : null; if (canvas) canvas = canvas.rootCanvas;
                var mode = canvas ? canvas.renderMode : RenderMode.ScreenSpaceOverlay; float far = cam.farClipPlane;
                cam.targetTexture = world; cam.farClipPlane = 200;
                if (canvas) { canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 1; yield return null; Canvas.ForceUpdateCanvases(); yield return null; }
                try { cam.Render(); back = Pixels(world); }
                finally { cam.targetTexture = null; cam.farClipPlane = far; if (canvas) { canvas.renderMode = mode; canvas.worldCamera = null; } }
                world.Release(); Destroy(world);
            }
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            bool clear = settings.clearColor; var ground = settings.colorClearValue;
            settings.targetTexture = rt; settings.clearColor = true; settings.colorClearValue = back != null ? Color.clear : new Color(0.78f, 0.72f, 0.60f, 1);
            yield return null; yield return null; yield return Wait(0.3f);
            var px = Pixels(rt);
            settings.targetTexture = null; settings.clearColor = clear; settings.colorClearValue = ground;
            if (back != null)
            {
                var lin = new float[256]; for (int i = 0; i < 256; i++) lin[i] = Mathf.GammaToLinearSpace(i / 255f);
                byte Over(byte top, byte under, float a) => (byte)Mathf.Clamp(Mathf.RoundToInt(255 * Mathf.LinearToGammaSpace(lin[top] + lin[under] * (1 - a))), 0, 255);
                for (int i = 0; i < px.Length; i++)
                {
                    var p = px[i]; if (p.a == 255) continue;
                    float a = p.a / 255f; var b = back[i];
                    px[i] = a <= 0 ? b : new Color32(Over(p.r, b.r, a), Over(p.g, b.g, a), Over(p.b, b.b, a), 255);
                }
            }
            for (int i = 0; i < px.Length; i++) px[i].a = 255;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false); tex.SetPixels32(px); tex.Apply();
            try { File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG()); } catch (Exception e) { Info("could not save " + name + ": " + e.Message); }
            Destroy(tex);
            yield return null; yield return null;
            rt.Release(); Destroy(rt);
        }
        static Color32[] Pixels(RenderTexture rt)
        {
            var keep = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply();
            RenderTexture.active = keep;
            var px = t.GetPixels32(); Destroy(t);
            return px;
        }

        float frameMs;
        IEnumerator Measure(int frames)
        {
            float start = Time.realtimeSinceStartup;
            for (int i = 0; i < frames; i++) yield return null;
            frameMs = (Time.realtimeSinceStartup - start) * 1000f / frames;
        }

        // ------------------------------------------------------------ run
        IEnumerator Run()
        {
            yield return Wait(5f);
            Info("window " + Screen.width + "x" + Screen.height);
            if (SidGame.I) SidGame.I.NewGame("Phone check", new SidLook());
            yield return Wait(7f);
            yield return Until(() => SidGame.I && SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play && SidPlayer.I && !SidTutorial.Active, 120);
            var g = SidGame.I;
            Check(g && g.Started && g.Mode == SidGame.GameMode.Play, "the game is running in town");
            if (!g || !g.Started) yield break;
            Check(SidPhoneScreen.I && SidPhoneScreen.Stage != null, "the phone and HUD surface is up (SidPhoneScreen)");
            if (!SidPhoneScreen.I) yield break;
            yield return Wait(3f);
            Info("panel " + F(Panel));
            if (Environment.GetCommandLineArgs().Contains("-sidneyPhoneAuditHelp")) { yield return Help(g); yield break; }

            // ---- the new HUD
            var s = SidSave.State;
            Check(SidPhoneScreen.HudShowing && Shown("Clock"), "the HUD and the clock show in town");
            Check(SidPhoneScreen.ButtonShowing && Shown("Phone button") && Shown("Menu button"), "the Menu and Phone buttons show in town");
            Check(Txt("Clock text") == s.Clock.ToUpperInvariant(), "the clock says the time (" + Txt("Clock text") + ")");
            Check(Shown("Quest") && Txt("Quest text").Length > 3 && Txt("Quest kind").EndsWith(":"), "the Quest button names what to do next (" + Txt("Quest kind") + " " + Txt("Quest text") + ")");
            var quest = R("Quest"); var clock = R("Clock"); var toggle = R("Phone button"); var menu = R("Menu button");
            // the design's places and sizes (1920 x 1080: 80 from the sides, 40 from the top and bottom, 82 square, 24 apart)
            var full = Panel;
            Check(Near(menu, 80, 40, 82, 82) && Near(quest, 186, 40, 82, 82), "Menu and Quest stand where the design has them (" + F(menu) + "; " + F(quest) + ")");
            Check(Near(toggle, full.width - 162, full.height - 122, 82, 82), "and so does Phone (" + F(toggle) + ")");
            Check(Mathf.Abs(clock.xMax - (full.width - 80)) < 1.5f && Mathf.Abs(clock.yMin - 40) < 1.5f && Mathf.Abs(clock.height - 60) < 1.5f, "and the clock (" + F(clock) + ")");
            Check(SidPhoneScreen.TakesPointer("Quest") && SidPhoneScreen.TakesPointer("Menu button") && SidPhoneScreen.TakesPointer("Phone button"), "the pointer finds the three buttons");
            Info("quest button " + F(quest) + ", clock " + F(clock) + ", Phone button " + F(toggle));
            Check(Inside(quest) && quest.xMin < Panel.center.x && quest.yMin < Panel.center.y, "the Quest button sits top left");
            Check(Inside(clock) && clock.xMin > Panel.center.x && clock.yMin < Panel.center.y, "the clock sits top right");
            Check(Inside(toggle) && toggle.xMin > Panel.center.x && toggle.yMin > Panel.center.y, "the Phone button sits bottom right");
            var hud = SidHUD.I;
            Check(hud && hud.MinimapRect && hud.MinimapRect.gameObject.activeInHierarchy, "the minimap shows bottom left");
            Check(hud && hud.transform.Find("Clock") == null && hud.transform.Find("Coins") == null && hud.transform.Find("Goal") == null,
                "the old clock and goal card are gone, and no coin count is on the HUD");
            var viewRect = hud && hud.viewButton ? (RectTransform)hud.viewButton.transform : null;
            Check(!SidPov.Click || viewRect && viewRect.gameObject.activeInHierarchy && Mathf.Abs(viewRect.anchoredPosition.x + 186) < 1 && Mathf.Abs(viewRect.anchoredPosition.y - 40) < 1 && viewRect.sizeDelta == new Vector2(82, 82),
                "Town View is the tile left of Phone" + (viewRect ? " (" + viewRect.anchoredPosition + " " + viewRect.sizeDelta + ")" : ""));
            // what the new HUD costs: the same frames with the whole surface switched off and on, three times over (the town is noisy)
            yield return Until(() => SidPhoneScreen.Animating == 0, 8);       // (a busy machine runs the springs in short steps)
            Check(SidPhoneScreen.Animating == 0, "at rest nothing on the HUD animates (" + SidPhoneScreen.Animating + ")");
            float on = 0, off = 0;
            long heap = GC.GetTotalMemory(false);
            for (int round = 0; round < 3; round++)
            {
                SidPhoneScreen.Stage.style.display = DisplayStyle.None;
                yield return Frames(5); yield return Measure(100); off += frameMs;
                SidPhoneScreen.Stage.style.display = StyleKeyword.Null;
                yield return Frames(5); yield return Measure(100); on += frameMs;
            }
            on /= 3; off /= 3;
            Info("frame time with the HUD " + F(on) + " ms, without it " + F(off) + " ms (three rounds of 100 frames); managed heap " + ((GC.GetTotalMemory(false) - heap) / 1024) + " KB later");
            Check(on <= off * 1.08f + 1.5f, "the HUD costs next to nothing per frame");
            float hudMs = on;
            yield return Shot("00-hud", true); yield return ScreenShot("00-hud");
            SidPhoneScreen.TestHoverQuest(true); yield return Wait(0.8f);
            float words = R("Quest pill").width;
            Check(Mathf.Abs(words - 348) < 3 || words > 348 && Inside(R("Quest pill")), "pointing at Quest unrolls what to do next (" + F(R("Quest pill")) + ")");
            yield return Shot("00-hud-quest-hover", true); yield return ScreenShot("00-hud-quest-hover");
            SidPhoneScreen.TestHoverQuest(false); yield return Wait(0.6f);
            Check(R("Quest pill").width < 47, "and it rolls up again (" + F(R("Quest pill").width) + ")");
            SidPhoneScreen.TestNewQuest(true); yield return Wait(0.8f);
            Check(R("Quest pill").width > 340 && SidPhoneScreen.Element("Quest kind").resolvedStyle.display == DisplayStyle.None, "something new to do unrolls by itself, without its kind (" + F(R("Quest pill")) + ")");
            yield return ScreenShot("00-hud-quest-new");
            SidPhoneScreen.TestNewQuest(false); yield return Wait(0.6f);
            Check(R("Quest pill").width < 47, "and rolls up");

            // ---- Menu
            SidPhoneScreen.TestClick("Menu button"); yield return Wait(0.8f);
            Check(g.Mode == SidGame.GameMode.Paused && !SidPhoneScreen.HudShowing, "Menu opens the pause menu (" + g.Mode + ")");
            SidWindows.Escape(); yield return Until(() => g.Mode == SidGame.GameMode.Play, 6); yield return Wait(0.8f);
            Check(g.Mode == SidGame.GameMode.Play && SidPhoneScreen.HudShowing, "Esc returns from it and the HUD comes back");

            yield return Quests(g);

            // ---- P opens the phone (SidGame calls SidPhone.Open())
            SidPhone.Open();
            yield return Rest();
            Check(State == "home" && g.Mode == SidGame.GameMode.Phone, "P opens the phone on its home screen (" + State + ", " + g.Mode + ")");
            Check(!SidPhoneScreen.HudShowing && !SidPhoneScreen.ButtonShowing, "the whole HUD steps aside");
            Check(SidPhoneScreen.PCloses, "P would close the phone again");
            // SH-079: no cards stand beside the phone (the welcome card and the card about the P key are gone)
            Check(SidPhoneScreen.Element("Phone welcome") == null && SidPhoneScreen.Element("Phone key tip") == null && !Press("tips:gotit") && !Press("tips:never"),
                "no welcome card and no P-key card beside the phone");
            Check(Shown("Phone") && Inside(R("Phone")), "the phone is on screen (" + F(R("Phone")) + ")");
            Check(!g.CanUseGameplayInput, "gameplay input is blocked while the phone is up");
            yield return Wait(1f); yield return Measure(150); float phoneMs = frameMs;
            yield return Measure(150);
            Info("frame time with the phone up and still: " + F(phoneMs) + " / " + F(frameMs) + " ms (HUD " + F(hudMs) + ", none " + F(off) + ")");
            Check(SidPhoneScreen.Animating == 0, "the phone comes to rest (" + SidPhoneScreen.Animating + " animating)");
            yield return Shot("01-phone-home", true);

            // ---- the design's eight apps, in its order; Quests is on the HUD and Add Friends on the Friends page now
            var order = new[] { "store", "inventory", "call-my-car", "friends", "wallet", "my-house", "my-profile", "help" };
            var grid = SidPhoneScreen.Element("Apps");
            Check(grid != null && grid.Children().Select(c => c.name).SequenceEqual(order.Select(o => "App " + o)), "the phone has the design's eight apps in order");
            Check(!Press("app:quests") && !Press("app:add-friends"), "Quests and Add Friends are not apps any more");
            Press("app:store"); yield return Wait(0.6f);
            Check(State == "home" && Txt("Banner title") == "Shops are in town", "Store says where the shops are (" + Txt("Banner title") + ")");

            // ---- Call My Car (the real game)
            Press("app:call-my-car"); yield return Rest(); yield return Wait(0.6f);
            Check(State == "app:car", "Call My Car opens (" + State + ")");
            Check(SidPhoneScreen.CornerShowing && Shown("Button Corner Close"), "inside an app Close stands in the corner");
            Info("car place line: " + Txt("Car place") + "; problem: " + (SidCarCall.Problem() ?? "none"));
            yield return Shot("03-car");
            Press("car:notnow"); yield return Rest();
            Check(State == "home", "Not Now goes back home");

            // ---- Wallet (the real game)
            Press("app:wallet"); yield return Rest(); yield return Wait(1.6f);
            Check(State == "app:wallet", "Wallet opens");
            Check(Txt("Wallet amount") == "$" + s.coins.ToString("N0"), "the balance is the player's coins (" + Txt("Wallet amount") + " vs " + s.coins.ToString("N0") + ")");
            yield return Shot("04-wallet");
            Press("home"); yield return Rest();
            Check(State == "home", "Back closes the app");
            Check(!SidPhoneScreen.CornerShowing, "and the corner button goes with it");

            // ---- Inventory (the real game: the starting bag)
            Press("app:inventory"); yield return Wait(0.3f);
            Check(State == "page:inventory", "Inventory opens its page");
            yield return Rest(); yield return Wait(0.5f);
            Check(Shown("Inventory page") && Inside(R("Inventory page")), "the inventory page fills the screen (" + F(R("Inventory page")) + ")");
            yield return Shot("05-inventory-real");
            Press("inventory:back"); yield return Rest(); yield return Wait(0.3f);
            Check(State == "home", "Back returns to the phone (" + State + ")");

            // ---- Friends (the real game: no account offline, so a note)
            Press("app:friends"); yield return Rest(); yield return Wait(0.5f);
            Check(State == "page:friends", "Friends opens its page");
            Info("friends note: " + Txt("Friends empty text"));
            yield return Shot("06-friends-real");
            Press("friends:close"); yield return Rest(); yield return Wait(0.3f);
            Check(State == "closed" && g.Mode == SidGame.GameMode.Play, "Close goes back to the game (" + State + ", " + g.Mode + ")");
            yield return Wait(0.8f);
            Check(SidPhoneScreen.HudShowing, "the HUD comes back");

            // ---- Esc closes, the Phone button opens and closes
            Press("toggle"); yield return Rest();
            Check(State == "home", "the Phone button opens the phone");
            yield return Frames(2);
            Check(SidWindows.Escape() && State == "closed", "Esc closes the phone");
            yield return Rest(); yield return Wait(0.6f);
            Check(g.Mode == SidGame.GameMode.Play, "and the game carries on");
            SidPhoneScreen.TestClick("Phone button"); yield return Rest(); yield return Wait(0.6f);
            Check(State == "home", "a real click on the Phone button opens it");
            Press("home"); yield return Rest(); yield return Wait(0.4f);
            Check(State == "closed" && g.Mode == SidGame.GameMode.Play, "Close Phone closes it");
            yield return Help(g);
            SidPhone.Open("inventory"); yield return Rest();
            Check(State == "page:inventory", "I opens the inventory page straight away");
            yield return Frames(2); SidWindows.Escape(); yield return Rest(); yield return Wait(0.4f);
            Check(State == "closed", "Esc closes the inventory page");

            yield return MyHouse(g);

            // ---- the designed screens with the prototype's people and bag
            SidPhoneScreen.Demo = true;
            yield return Wait(0.3f);

            SidPhone.Open(); yield return Rest();
            Press("app:call-my-car"); yield return Rest(); yield return Wait(0.6f);
            Check(Txt("Car place").Contains("Harbour Market"), "Call My Car says where you are (" + Txt("Car place") + ")");
            yield return Shot("10-car-demo", true);
            Press("car:summon"); yield return Wait(0.5f);
            yield return Shot("11-car-driving");
            yield return Until(() => State == "closed", 4);
            Check(State == "closed", "Summon drives the car off and closes the phone");
            yield return Wait(1.6f);
            Check(Txt("Banner title") == "Your car has arrived!", "the car-arrived banner shows on the HUD (" + Txt("Banner title") + ")");
            yield return Shot("12-car-arrived", true);
            yield return Wait(6f);

            SidPhone.Open(); yield return Rest();
            Press("app:wallet"); yield return Rest(); yield return Wait(1.8f);
            Check(Txt("Wallet amount") == "$" + 23280.ToString("N0"), "the wallet counts up to the design's balance (" + Txt("Wallet amount") + ")");
            yield return Shot("13-wallet-demo", true);
            Press("wallet:send"); yield return Wait(0.6f);
            Check(State == "closed" && SidAtm.IsOpen, "Send opens the bank (remote)");
            yield return Shot("14-wallet-send-atm");
            SidAtm.CloseCurrent(); yield return Wait(0.6f);

            SidPhone.Open(); yield return Rest();
            Press("app:inventory"); yield return Rest(); yield return Wait(0.8f);
            Check(Txt("Item name").Length > 0, "the first item is chosen and described (" + Txt("Item name") + ")");
            yield return Shot("15-inventory-all");
            Press("inv:slot:2"); yield return Wait(0.8f);
            Info("slot 2: " + Txt("Item name") + " / " + Txt("Item category") + " " + Txt("Item count") + " / " + Txt("Item value"));
            yield return Shot("16-inventory-slot");
            foreach (var tab in new[] { "food", "yarn", "furniture", "decor" })
            {
                Check(Press("inv:tab:" + tab), "the " + tab + " tab");
                yield return Wait(0.9f);
                yield return Shot("17-inventory-" + tab);
            }
            Info("actions note: " + Txt("Item note"));
            Press("inventory:close"); yield return Rest(); yield return Wait(0.3f);
            Check(State == "closed", "Close leaves the inventory for the game");

            SidPhone.Open("friends"); yield return Rest(); yield return Wait(0.8f);
            Check(State == "page:friends", "Friends opens");
            Check(Txt("Online count") == "5", "Online Friends counts five (" + Txt("Online count") + Txt("Friend total") + ")");
            yield return Shot("20-friends");
            Press("friends:wave:0"); yield return Wait(0.9f);
            Check((Txt("Banner title") ?? "").StartsWith("You waved"), "Wave says so (" + Txt("Banner title") + ")");
            yield return Shot("21-friends-wave");
            Press("friends:sort"); yield return Wait(0.6f);
            Press("friends:tab:requests"); yield return Wait(1.0f);
            yield return Shot("22-requests");
            Press("req:accept:0"); yield return Wait(0.8f);
            yield return Shot("23-requests-accepted");
            Press("friends:tab:friends"); yield return Wait(1.0f);

            Press("friends:add"); yield return Wait(1.0f);
            Check(State == "add-friends" && Shown("Add Friends"), "Add Friends opens over the page");
            Check(Shown("Add Friends empty"), "before a search it shows the empty state");
            Check(SidPhoneScreen.CanBlur, "the blur behind it is in this build");
            Info("Add Friends card " + F(R("Add Friends")));
            yield return Shot("30-add-friends-empty");
            SidPhoneScreen.TypeSearch("zzqx"); yield return Wait(1.2f);
            Check(Shown("Add Friends empty") && Txt("Add Friends note").StartsWith("We haven"), "a name nobody has says so (" + Txt("Add Friends note") + ")");
            yield return Shot("30-add-friends-none");
            SidPhoneScreen.TypeSearch("go"); yield return Wait(1.2f);
            Check(!Shown("Add Friends empty"), "a search lists similar names");
            yield return Shot("31-add-friends-results");
            Press("addf:send:0"); yield return Wait(1.0f);
            Check(Txt("Banner title") == "Friend request sent successfully!", "sending shows the green banner (" + Txt("Banner title") + ")");
            yield return Shot("32-add-friends-sent");
            yield return Frames(2); SidWindows.Escape(); yield return Wait(0.8f);
            Check(State == "page:friends", "Esc closes Add Friends first (" + State + ")");
            yield return Frames(2); SidWindows.Escape(); yield return Rest(); yield return Wait(0.4f);
            Check(State == "closed" && g.Mode == SidGame.GameMode.Play, "then Esc closes the page");

            // ---- a click on the minimap opens the Map screen, as M does
            yield return Wait(0.8f);
            var mapButton = SidHUD.I && SidHUD.I.MinimapRect ? SidHUD.I.MinimapRect.GetComponent<UnityEngine.UI.Button>() : null;
            Check(mapButton && mapButton.gameObject.activeInHierarchy && mapButton.interactable, "the minimap can be clicked");
            if (mapButton)
            {
                var data = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left };
                UnityEngine.EventSystems.ExecuteEvents.Execute(mapButton.gameObject, data, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
            }
            yield return Until(() => SidMapScreen.IsOpen, 5); yield return Wait(1f);
            Check(SidMapScreen.IsOpen && g.Mode == SidGame.GameMode.Window, "clicking the minimap opens the Map screen");
            yield return Shot("40-minimap-click-map");
            yield return Frames(2); SidWindows.Escape();
            yield return Until(() => !SidMapScreen.IsOpen && g.Mode == SidGame.GameMode.Play, 8); yield return Wait(0.5f);       // (the map plays its closing motion)
            Check(!SidMapScreen.IsOpen && g.Mode == SidGame.GameMode.Play, "Esc closes it back to the game");
            SidPhone.Open(); yield return Rest();
            if (mapButton) mapButton.onClick.Invoke();
            yield return Wait(0.3f);
            Check(!SidMapScreen.IsOpen && State == "home", "with the phone up the minimap is put away and does nothing");
            SidPhone.Close(); yield return Rest(); yield return Wait(0.5f);

            SidPhoneScreen.Demo = false;
            yield return Wait(1f);
            Check(SidPhoneScreen.HudShowing && SidPhoneScreen.ButtonShowing, "the HUD is back at the end");
            yield return Shot("50-hud-end", true);
            if (SidPov.Click && !Application.isBatchMode) yield return TownViewButton(g);
        }

        /// <summary>Help: its two buttons, the controls window, and the tutorial played from the phone (out in town and indoors),
        /// which gives the player back their own game.</summary>
        IEnumerator Help(SidGame g)
        {
            var hs = SidHousing.I; var pl = SidPlayer.I;
            if (hs.Mine == null) { hs.TestClaim(hs.PlotIds.First(), ""); yield return Until(() => hs.Mine != null && !hs.Building, 15); yield return Wait(1f); }
            SidPhone.Open(); yield return Rest();
            var app = R("App help"); var first = R("App store");
            SidPhoneScreen.TestClick("App help"); yield return Rest(); yield return Wait(0.6f);
            Check(State == "app:help" && !SidWindows.HasOpen, "Help opens inside the phone (" + State + ")");
            foreach (var n in new[] { "Help controls", "Help tutorial" }) Check(Shown(n) && Inside(R(n)) && Mathf.Abs(R(n).width - app.width) < 1, n + " is on screen, as wide as an app (" + F(R(n)) + ")");
            Check(Mathf.Abs(R("Help controls").xMin - first.xMin) < 1 && Mathf.Abs(R("Help tutorial").xMin - R("App inventory").xMin) < 8, "on the apps' own columns");
            Check(SidPhoneScreen.Element("Help controls").Q<Label>().text == "Command controls" && SidPhoneScreen.Element("Help tutorial").Q<Label>().text == "Play game tutorial", "Command controls and Play game tutorial");
            yield return Until(() => !SidPhoneScreen.HelpItems.Any(i => SidMedia.Waiting(i.picture)), 25);
            string want = SidSave.Arg("-sidneyPhoneAuditMedia");
            foreach (var item in SidPhoneScreen.HelpItems)
            {
                string from = SidMedia.From(item.picture) ?? "none";
                var shown = SidPhoneScreen.Element("Help " + item.id).Q(className: "app__art-pic").resolvedStyle.backgroundImage.texture;
                Check(shown && (want == null || from == want) && (from == "none") == (shown.name == "img-" + item.standIn), "a picture for " + item.id + " (" + from + ": " + (shown ? shown.name : "nothing") + ")");
            }
            yield return Shot("08-help", true);
            Press("home"); yield return Rest();
            Check(State == "home" && !SidPhoneScreen.Press("help:controls"), "Back returns to the apps");
            Press("app:help"); yield return Rest(); yield return Wait(0.6f);
            SidPhoneScreen.TestClick("Help controls"); yield return Wait(0.6f);
            Check(State == "closed" && SidWindows.HasOpen, "Command controls opens the controls window");
            SidWindows.CloseTop(); yield return Wait(0.8f);
            Check(g.Mode == SidGame.GameMode.Play && SidPhoneScreen.HudShowing, "and closing it gives the town back (" + g.Mode + ")");

            // in the car the tutorial has to wait, and the phone says why
            var car = SidVehicle.Player;
            if (car && SidVehicle.Available)
            {
                car.ParkAtHome(true); yield return Wait(0.5f);
                car.Enter(); yield return Wait(0.6f);
                if (SidWindows.HasOpen) SidWindows.CloseAll();
                yield return Until(() => g.Mode == SidGame.GameMode.Play, 4);
                SidPhone.Open("home"); yield return Rest(); Press("app:help"); yield return Rest();
                Press("help:tutorial"); yield return Wait(0.6f);
                Check(pl.InVehicle && State == "app:help" && !SidSlideTour.Busy && Txt("Banner title") == "The tutorial has to wait", "in the car the tutorial waits (" + Txt("Banner text") + ")");
                yield return Shot("08-help-car");
                SidPhone.Close(); yield return Rest();
                if (pl.InVehicle) { var v = pl.InVehicle; SidVehicle.Abandon(v); pl.ExitVehicle(pl.transform.position, 0); }
                g.PlaceAt(g.TownStart()); yield return Wait(0.8f);
            }
            else Info("no car: the note about it was not looked at");

            // out in town, to the last slide
            yield return Tour(g, "in town", new[] { SidSlideTour.Stop.Avatar, SidSlideTour.Stop.Atms, SidSlideTour.Stop.Barista, SidSlideTour.Stop.Realty, SidSlideTour.Stop.Chores,
                SidSlideTour.Stop.Bedroom, SidSlideTour.Stop.Map, SidSlideTour.Stop.Quests, SidSlideTour.Stop.Phone, SidSlideTour.Stop.Drive, SidSlideTour.Stop.Goodbye });
            // at home, skipped from another building
            var ctx = hs.Mine?.ctx;
            if (ctx != null)
            {
                var e = ctx.entrance; e.room = ctx.room; e.interior = true;
                g.PlaceAt(e); yield return Wait(1.5f);
                yield return Tour(g, "at home", new[] { SidSlideTour.Stop.Bank });
                g.PlaceAt(g.TownStart()); yield return Wait(1f);
            }
            SidPhone.Open(); yield return Rest();
            Check(State == "home", "the phone opens again afterwards (" + State + ")");
            SidPhone.Close(); yield return Rest(); yield return Wait(0.6f);
        }

        IEnumerator Tour(SidGame g, string where, SidSlideTour.Stop[] stops)
        {
            var pl = SidPlayer.I; var s = SidSave.State; var car = SidVehicle.Player;
            var pos = pl.transform.position; float yaw = pl.transform.eulerAngles.y; var room = SidRoom.Current; bool inside = pl.InInterior;
            string look = pl.ModelId, flags = string.Join(",", s.flags), bag = string.Join(",", s.inventory.Select(i => i.id + i.count));
            int coins = s.coins; float minutes = s.minutes; var carAt = car ? car.transform.position : Vector3.zero;
            SidPhone.Open(); yield return Rest(); Press("app:help"); yield return Rest(); yield return Wait(0.6f);
            SidPhoneScreen.TestClick("Help tutorial");
            yield return Until(() => SidSlideTour.Staged, 15);
            Check(SidSlideTour.Locked && SidSlideTour.Index == 0 && SidSlideTour.Line == 0 && State == "closed", where + ": Play game tutorial opens the first slide (" + SidSlideTour.Index + ")");
            SidSlideTour.NextButton.onClick.Invoke(); yield return Until(() => SidSlideTour.Staged, 15);
            Check(SidSlideTour.Index == 1, where + ": Continue goes on to the second");
            foreach (var stop in stops)
            {
                SidSlideTour.TestShow(stop); yield return Frames(2); yield return Until(() => SidSlideTour.Staged, 20); yield return Wait(0.4f);
                Check(SidSlideTour.Staged && SidSlideTour.Slides[SidSlideTour.Index].stop == stop, where + ": " + stop + " is up");
            }
            if (stops[stops.Length - 1] == SidSlideTour.Stop.Goodbye) { Check(SidSlideTour.NextText == "Finish Tutorial", where + ": the last slide finishes"); SidSlideTour.NextButton.onClick.Invoke(); }
            else SidSlideTour.SkipButton.onClick.Invoke();
            yield return Wait(1.5f);
            Check(g.Started && g.Mode == SidGame.GameMode.Play && !SidSlideTour.Busy && !pl.frozen, where + ": the game goes on, not the title screen (" + g.Mode + ")");
            Check(Vector3.Distance(pl.transform.position, pos) < .5f && SidRoom.Current == room && pl.InInterior == inside, where + ": the player is where they were (" + pos + " > " + pl.transform.position + ", " + (SidRoom.Current ? SidRoom.Current.name : "outdoors") + ")");
            Check(Mathf.Abs(Mathf.DeltaAngle(pl.transform.eulerAngles.y, yaw)) < 5, where + ": facing the same way (" + F(yaw) + " > " + F(pl.transform.eulerAngles.y) + ")");
            Check(!car || Vector3.Distance(car.transform.position, carAt) < .5f, where + ": the car is where it was");
            Check(pl.ModelId == look && s == SidSave.State && s.coins == coins && string.Join(",", s.flags) == flags && string.Join(",", s.inventory.Select(i => i.id + i.count)) == bag, where + ": the look, coins, bag and progress are the same (" + string.Join(",", s.flags.Except(flags.Split(','))) + ")");
            Check(Mathf.Abs(s.minutes - minutes) < 30, where + ": and the clock (" + F(minutes) + " > " + F(s.minutes) + ")");
            yield return Wait(0.8f);
            Check(SidPhoneScreen.HudShowing && Shown("Phone button"), where + ": the HUD is back");
            yield return Shot("09-after-tutorial-" + where.Replace(' ', '-'), true);
        }

        /// <summary>Town View's tile and its "Back to Me ESC" pill, with real pointer events: the white face rests on its edge, rises
        /// under the pointer, sinks when pressed, and a click goes back.</summary>
        /// <summary>My House (SH-087): the houses you own, choosing one, and where to buy another.</summary>
        IEnumerator MyHouse(SidGame g)
        {
            var hs = SidHousing.I;
            if (hs.Mine == null) { hs.TestClaim(hs.PlotIds.First(), ""); yield return Until(() => hs.Mine != null && !hs.Building, 15); yield return Wait(1f); }
            Check(hs.Mine != null, "a home to manage");
            if (hs.Mine == null) yield break;
            var had = SidSave.State.ownedHouseDesigns.ToList();
            SidPhone.Open(); yield return Rest();
            Press("app:my-house"); yield return Rest(); yield return Wait(0.8f);
            Check(State == "app:house" && !SidWindows.HasOpen, "My House opens in the phone (" + State + ")");
            string first = hs.Owned.type;
            Check(SidPhoneScreen.Element("House " + first) != null && Txt("House tag " + first) == "Current home", "your home is listed as the current one (" + Txt("House tag " + first) + ")");
            Check(Txt("House use text") == "Your Current Home", "its button says it is your home (" + Txt("House use text") + ")");
            Check(Txt("New house title") == "Want a new house?" && Txt("New house text").Contains("Buy one at Harbour Homes Realty"), "a new house: the phone says to buy it at the real estate place (" + Txt("New house text") + ")");
            foreach (var n in new[] { "House list", "Button Use House", "New house card", "Button Realty Directions" }) Check(Shown(n) && Inside(R(n)), n + " is on screen (" + F(R(n)) + ")");
            Check(R("House list").yMax <= R("Button Use House").yMin + 1 && R("Button Use House").yMax <= R("New house card").yMin + 1, "nothing overlaps");
            yield return Shot("20-my-house-one");
            var other = hs.types.FirstOrDefault(t => t != null && t.prefab && !hs.OwnsDesign(t) && hs.Mine.plot.types.Contains(t.id) && hs.Mine.plot.Takes(t) && !hs.Mine.plot.Pairs(t));
            Check(other != null && !Press("house:pick:" + other.id), "a house you have not bought is not offered" + (other != null ? " (" + other.label + ")" : ""));
            if (other != null)
            {
                // bought at the realty: the list takes it in by itself
                SidSave.State.ownedHouseDesigns.Add(other.id); int coins = SidSave.State.coins;
                yield return Wait(1f);
                Check(Txt("House tag " + other.id) == "Owned", "a house just bought joins the list (" + Txt("House tag " + other.id) + ")");
                Press("house:pick:" + other.id); yield return Wait(0.3f);
                Check(Txt("House use text") == "Use This House", "choosing it offers it (" + Txt("House use text") + ")");
                yield return Shot("21-my-house-two");
                Press("house:use"); yield return Wait(0.6f);
                Check(State == "closed", "using it puts the phone away");
                yield return Until(() => !hs.Building && hs.Mine != null && hs.Mine.type == other, 20);
                Check(hs.Mine != null && hs.Mine.type == other && hs.Owned.type == other.id && SidSave.State.coins == coins, "the chosen house stands on your lot, and costs nothing again (" + hs.Owned.type + ")");
                yield return Wait(1f);
                SidPhone.Open("house"); yield return Rest(); yield return Wait(0.8f);
                Check(State == "app:house" && Txt("House tag " + other.id) == "Current home" && Txt("House tag " + first) == "Owned", "the phone shows it as your home now, the first one still yours");
                yield return Shot("22-my-house-switched");
            }
            Check(Press("house:realty"), "Get Directions"); yield return Rest(); yield return Wait(0.6f);
            var realty = SidStore.Get("realestate");
            Check(SidRoute.Active && SidRoute.Destination.HasValue && realty && Vector3.Distance(SidRoute.Destination.Value, realty.DoorPosition) < 1f, "directions lead to Harbour Homes Realty's door");
            Check(State == "closed" || State == "home" || State.StartsWith("app:"), "(phone after directions: " + State + ")");
            SidRoute.End(); SidSave.State.ownedHouseDesigns.Clear(); SidSave.State.ownedHouseDesigns.AddRange(had.Union(new[] { hs.Owned.type }));
            if (State != "closed") SidPhone.Close();
            yield return Rest(); yield return Wait(0.6f);
        }

        IEnumerator TownViewButton(SidGame g)
        {
            var view = SidHUD.I.viewButton; var go = view.gameObject;
            var events = UnityEngine.EventSystems.EventSystem.current;
            var pointer = new UnityEngine.EventSystems.PointerEventData(events) { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left };
            void Send<T>(UnityEngine.EventSystems.ExecuteEvents.EventFunction<T> what) where T : UnityEngine.EventSystems.IEventSystemHandler
                => UnityEngine.EventSystems.ExecuteEvents.Execute(go, pointer, what);
            Send(UnityEngine.EventSystems.ExecuteEvents.pointerEnterHandler); yield return Wait(0.8f);
            yield return ScreenShot("51-town-view-tile-hover");
            Send(UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
            yield return Until(() => SidTownOverview.Active, 6); yield return Wait(3f);
            Check(SidTownOverview.Active && g.Mode == SidGame.GameMode.Overview, "the Town View tile opens Town view");
            Send(UnityEngine.EventSystems.ExecuteEvents.pointerExitHandler); yield return Wait(0.8f);
            var face = (RectTransform)go.transform.Find("Back/Pill face"); var lip = (RectTransform)go.transform.Find("Back/Pill lip");
            // how far the face stands over its edge, and the edge over the screen's bottom, in the design's pixels
            var a = new Vector3[4]; var b = new Vector3[4];
            float scale = face.lossyScale.y;
            float Rise() { face.GetWorldCorners(a); lip.GetWorldCorners(b); return (a[0].y - b[0].y) / scale; }
            float rest = Rise();
            Check(Mathf.Abs(rest) < 0.6f && Mathf.Abs(a[1].y - b[1].y) / scale < 0.6f && Mathf.Abs(b[0].y / scale - 40) < 1, "\"Back to Me\" rests on its edge, 40 px from the bottom (" + F(rest) + ", " + F(b[0].y / scale) + ")");
            yield return ScreenShot("52-back-to-me");
            Send(UnityEngine.EventSystems.ExecuteEvents.pointerEnterHandler); yield return Wait(0.8f);
            Check(Mathf.Abs(Rise() - 4) < 0.6f, "it rises 4 px under the pointer (" + F(Rise()) + ")");
            yield return ScreenShot("53-back-to-me-hover");
            Send(UnityEngine.EventSystems.ExecuteEvents.pointerDownHandler); yield return Wait(0.8f);
            Check(Mathf.Abs(Rise() - 2) < 0.6f, "and sinks to 2 when pressed (" + F(Rise()) + ")");
            yield return ScreenShot("54-back-to-me-pressed");
            Send(UnityEngine.EventSystems.ExecuteEvents.pointerUpHandler); Send(UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
            yield return Until(() => !SidTownOverview.Active && g.Mode == SidGame.GameMode.Play, 8);
            Check(!SidTownOverview.Active && g.Mode == SidGame.GameMode.Play, "a click on it goes back to you");
            yield return Wait(1f);
            view.onClick.Invoke(); yield return Until(() => SidTownOverview.Active, 6); yield return Wait(2f);
            SidWindows.Escape(); yield return Until(() => !SidTownOverview.Active && g.Mode == SidGame.GameMode.Play, 8);
            Check(!SidTownOverview.Active && g.Mode == SidGame.GameMode.Play, "and so does Esc");
        }

        /// <summary>A place in the design's pixels, to one pixel of the window (the panel snaps to those: 3 of the design's in a 640 px window).</summary>
        static bool Near(Rect r, float x, float y, float w, float h)
        {
            float t = 0.5f + Mathf.Max(1, Panel.width / Mathf.Max(1, Screen.width));
            return Mathf.Abs(r.xMin - x) < t && Mathf.Abs(r.yMin - y) < t && Mathf.Abs(r.width - w) < t && Mathf.Abs(r.height - h) < t;
        }

        /// <summary>The Quests window: opened by the HUD's button, its two lists, claiming (once), the day's reset, and where Go leads.</summary>
        IEnumerator Quests(SidGame g)
        {
            var s = SidSave.State;
            Check(SidPhoneScreen.TestClick("Quest"), "click Quest");
            yield return Rest(); yield return Wait(0.6f);
            Check(State == "quests" && g.Mode == SidGame.GameMode.Phone && !Shown("Phone"), "Quest opens the Quests window without the phone (" + State + ", " + g.Mode + ")");
            Check(!SidPhoneScreen.HudShowing && SidPhoneScreen.CornerShowing && SidPauseBlur.Active && !SidPhoneScreen.PCloses, "the HUD is away, the town is blurred, Close ESC is in the corner, and P leaves it alone");
            if (State != "quests") yield break;
            Check(Near(R("Quests"), Panel.width / 2 - 600, Panel.height / 2 - 462, 1200, 924), "the card is the design's (" + F(R("Quests")) + ")");
            Press("quests:tab:home"); yield return Wait(0.6f);
            var chores = SidChores.Today();
            Check(SidPhoneScreen.QuestList == "home" && SidPhoneScreen.QuestRows == chores.Count && Titles().SequenceEqual(chores.Select(c => c.title)), "Home Tasks are today's chores (" + string.Join(", ", Titles()) + ")");
            Check(chores.All(c => SidPhoneScreen.TakesPointer("Quest button " + c.id)), "each one's button takes the pointer");
            yield return Shot("02-quests-home", true);
            var first = chores.FirstOrDefault(c => !SidChores.IsDone(c.id));
            if (first != null)
            {
                int had = s.coins; SidChores.MarkDone(first.id); int paid = s.coins - had; yield return Wait(0.9f);
                Check(paid == first.coins && Txt("Quests bonus count") == SidChores.DoneCount + "/" + chores.Count, "a chore done counts at once (" + Txt("Quests bonus count") + ") and has paid its " + first.coins + " coins");
                int before = s.coins; Press("quests:act:" + first.id); yield return Wait(0.2f);
                Check(s.coins == before && State == "quests", "a chore's row never pays again");
            }
            Check(SidPhoneScreen.TestClick("quest-tab-town"), "click Town Tasks"); yield return Wait(0.8f);
            Check(SidPhoneScreen.QuestList == "town" && SidPhoneScreen.QuestRows == SidTasks.Town.Length && Titles().SequenceEqual(SidTasks.Town.Select(t => t.title)), "Town Tasks lists its five (" + string.Join("; ", Titles()) + ")");
            Check(Txt("Quests reset").StartsWith("Daily Reset in "), Txt("Quests reset"));

            // progress and claiming
            SidTasks.Count(SidTasks.Bank); SidTasks.Count(SidTasks.Bank);
            SidTasks.Count(SidTasks.Arcade, "a"); SidTasks.Count(SidTasks.Arcade, "a"); SidTasks.Count(SidTasks.Summon);
            yield return Wait(0.8f);
            var rows = SidTasks.TownRows();
            Check(rows.First(r => r.id == SidTasks.Bank).stage == SidTasks.Stage.Ready && rows.First(r => r.id == SidTasks.Arcade).progress == 1 && rows.First(r => r.id == SidTasks.Summon).progress == 1, "progress counts, and the same minigame counts once");
            yield return Shot("02-quests-town", true);
            int coins = s.coins;
            Check(SidPhoneScreen.TestClick("Quest button " + SidTasks.Bank), "click Claim"); yield return Wait(0.3f);
            Check(s.coins == coins + 15, "Claim pays the task's coins (" + (s.coins - coins) + ")");
            Press("quests:act:" + SidTasks.Bank); yield return Wait(0.2f);
            Check(s.coins == coins + 15 && SidTasks.Claim(SidTasks.Bank) == 0, "and pays once");
            SidTasks.Count(SidTasks.Arcade, "b"); yield return Wait(0.7f);
            SidTasks.TestNewDay(); s.townTaskDay = s.day; yield return Wait(0.7f);
            rows = SidTasks.TownRows();
            Check(rows.Count == 6 && rows[0].id == "kept:arcade" && rows[0].stage == SidTasks.Stage.Ready && rows.Skip(1).All(r => r.progress == 0 && r.stage == SidTasks.Stage.Open), "after the reset the unclaimed reward waits and the list is new");
            coins = s.coins; Press("quests:act:kept:arcade"); yield return Wait(0.7f);
            Check(s.coins == coins + 30 && SidPhoneScreen.QuestRows == 5, "the waiting reward is paid and its row goes");
            foreach (var t in SidTasks.Town) for (int i = 0; i < t.goal; i++) if (t.id == SidTasks.Drive) s.townTasks.Find(x => x.id == t.id).progress = t.goal; else SidTasks.Count(t.id, t.id == SidTasks.Arcade ? "g" + i : null);
            yield return Wait(0.8f);
            coins = s.coins;
            Check(SidTasks.BonusReady && Txt("Quests bonus count") == "5/5" && Press("quests:bonus") && s.coins == coins + SidTasks.TownBonus && SidTasks.ClaimBonus() == 0, "all five done: the bonus is paid, once");
            yield return Wait(0.8f);
            yield return Shot("02-quests-town-done", true);
            SidTasks.TestNewDay(); s.townTaskDay = s.day; s.townRewards.Clear(); yield return Wait(0.6f);

            // ways out, and Go
            yield return Frames(2); SidWindows.Escape(); yield return Rest(); yield return Wait(0.4f);
            Check(State == "closed" && g.Mode == SidGame.GameMode.Play && !SidPauseBlur.Active && !Shown("Quests"), "Esc closes the window and the town is sharp again");
            foreach (var way in new[] { "quests:close", "corner" })
            {
                Press("quest"); yield return Rest(); yield return Wait(0.4f);
                Press(way); yield return Rest(); yield return Wait(0.4f);
                Check(State == "closed" && g.Mode == SidGame.GameMode.Play, "\"" + way + "\" closes it");
            }
            Press("quest"); yield return Rest(); Press("quests:tab:town"); yield return Wait(0.5f);
            Press("quests:act:" + SidTasks.Bank); yield return Wait(0.8f);
            Check(State == "closed" && SidRoute.Destination.HasValue && SidRoute.Label == "Harbour Bank", "Go to the bank marks the way (" + SidRoute.Label + ")");
            Check(Txt("Quest kind") == "Story Quest:" || Txt("Quest text") == SidTasks.Town[0].title, "and the HUD names that task (" + Txt("Quest text") + ")");
            SidRoute.End();
            Press("quest"); yield return Rest(); Press("quests:tab:town"); yield return Wait(0.5f);
            Press("quests:act:" + SidTasks.Summon); yield return Rest(); yield return Wait(0.4f);
            Check(State == "app:car" && Shown("Phone") && !SidPhoneScreen.QuestsOpen, "Go on the car's task opens Call My Car (" + State + ")");
            SidPhone.Close(); yield return Rest(); yield return Wait(0.6f);
            Check(State == "closed" && g.Mode == SidGame.GameMode.Play, "and closes to the town");
        }
        static List<string> Titles() => SidPhoneScreen.Element("Quests rows").Query<Label>(className: "qrow__title").ToList().Select(l => l.text).ToList();

        void Finish()
        {
            Check(errors == 0, "zero runtime errors");
            lines.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures); Flush();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
#else
            Application.Quit(failures == 0 ? 0 : 1);
#endif
        }

        IEnumerator Sequence() { yield return Run(); Finish(); }
    }
}
