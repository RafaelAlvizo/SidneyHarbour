using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance audit of the phone and the new HUD (SH-051, SidPhoneScreen) in the real game:
    /// -sidneyPhoneAudit &lt;folder&gt; -sidneySaveDir &lt;dir&gt; (folders without spaces; LocalToolData/phone-run.ps1 runs it).
    /// It starts a new game and walks every screen the way the player does: the HUD (quest card, clock, Phone button, minimap),
    /// P opening the phone, each app (Call My Car, Wallet, Inventory and its tabs, Friends, Friend Request, Add Friends empty /
    /// results / sent), the banners, Back / Home / Close / Esc, and the HUD coming back.  The real game first, then the prototype's
    /// people (SidPhoneScreen.Demo) for the screens that need friends and a full bag.  Writes checks.txt and a PNG of every screen.</summary>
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

        IEnumerator Shot(string name)
        {
            yield return Wait(0.2f);
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG()); } catch (Exception e) { Info("could not save " + name + ": " + e.Message); }
            Destroy(tex);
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

            // ---- the new HUD
            var s = SidSave.State;
            Check(SidPhoneScreen.HudShowing && Shown("Clock"), "the HUD and the clock show in town");
            Check(SidPhoneScreen.ButtonShowing && Shown("Phone toggle"), "the Phone button shows in town");
            Check(Txt("Clock text") == s.Clock.ToUpperInvariant(), "the clock says the time (" + Txt("Clock text") + ")");
            Check(Txt("Quest text").Length > 0 ? Shown("Quest") : !Shown("Quest"), "the quest card says what to do, or steps away when there is nothing (" + Txt("Quest text") + ")");
            var quest = R("Quest"); var clock = R("Clock"); var toggle = R("Phone toggle");
            Info("quest card " + F(quest) + ", clock " + F(clock) + ", Phone button " + F(toggle));
            Check(Inside(quest) && quest.xMin < Panel.center.x && quest.yMin < Panel.center.y, "the quest card sits top left");
            Check(Inside(clock) && clock.xMin > Panel.center.x && clock.yMin < Panel.center.y, "the clock sits top right");
            Check(Inside(toggle) && toggle.xMin > Panel.center.x && toggle.yMin > Panel.center.y, "the Phone button sits bottom right");
            var hud = SidHUD.I;
            Check(hud && hud.MinimapRect && hud.MinimapRect.gameObject.activeInHierarchy, "the minimap shows bottom left");
            Check(hud && hud.transform.Find("Clock") == null && hud.transform.Find("Coins") == null && hud.transform.Find("Goal") == null,
                "the old clock, coins and goal card are gone");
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
            yield return Shot("00-hud");

            // ---- P opens the phone (SidGame calls SidPhone.Open())
            SidPhone.Open();
            yield return Rest();
            Check(State == "home" && g.Mode == SidGame.GameMode.Phone, "P opens the phone on its home screen (" + State + ", " + g.Mode + ")");
            Check(!SidPhoneScreen.HudShowing && SidPhoneScreen.ButtonShowing, "the quest card and clock step aside; the button stays");
            Check(Shown("Phone") && Inside(R("Phone")), "the phone is on screen (" + F(R("Phone")) + ")");
            Check(!g.CanUseGameplayInput, "gameplay input is blocked while the phone is up");
            yield return Wait(1f); yield return Measure(150); float phoneMs = frameMs;
            yield return Measure(150);
            Info("frame time with the phone up and still: " + F(phoneMs) + " / " + F(frameMs) + " ms (HUD " + F(hudMs) + ", none " + F(off) + ")");
            Check(SidPhoneScreen.Animating == 0, "the phone comes to rest (" + SidPhoneScreen.Animating + " animating)");
            yield return Shot("01-phone-home");

            // ---- Quests and Store are hidden for now: My House starts the third row
            Check(SidPhoneScreen.Element("App quests") == null && SidPhoneScreen.Element("App store") == null && !Press("app:store") && !Press("app:quests"),
                "Quests and Store are not on the phone (hidden for now)");
            Check(SidPhoneScreen.Element("App inventory") != null && SidPhoneScreen.Element("App my-profile") != null &&
                  SidPhoneScreen.Element("App my-house") != null && SidPhoneKit.Tex("img-house"), "the phone includes My House and its artwork");

            // ---- Call My Car (the real game)
            Press("app:call-my-car"); yield return Rest(); yield return Wait(0.6f);
            Check(State == "app:car", "Call My Car opens (" + State + ")");
            Info("car place line: " + Txt("Car place") + "; problem: " + (SidCarCall.Problem() ?? "none"));
            yield return Shot("03-car");
            Press("car:notnow"); yield return Rest();
            Check(State == "home", "Not Now goes back home");

            // ---- Wallet (the real game)
            Press("app:wallet"); yield return Rest(); yield return Wait(1.6f);
            Check(State == "app:wallet", "Wallet opens");
            Check(Txt("Wallet amount") == s.coins.ToString("N0"), "the balance is the player's coins (" + Txt("Wallet amount") + " vs " + s.coins.ToString("N0") + ")");
            yield return Shot("04-wallet");
            Press("home"); yield return Rest();
            Check(State == "home", "Home closes the app");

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
            Info("friends note: " + Txt("Friends empty"));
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
            Press("toggle"); yield return Rest(); Press("toggle"); yield return Rest(); yield return Wait(0.4f);
            Check(State == "closed" && g.Mode == SidGame.GameMode.Play, "the Close button closes it");
            SidPhone.Open("inventory"); yield return Rest();
            Check(State == "page:inventory", "I opens the inventory page straight away");
            yield return Frames(2); SidWindows.Escape(); yield return Rest(); yield return Wait(0.4f);
            Check(State == "closed", "Esc closes the inventory page");

            // ---- the designed screens with the prototype's people and bag
            SidPhoneScreen.Demo = true;
            yield return Wait(0.3f);

            SidPhone.Open(); yield return Rest();
            Press("app:call-my-car"); yield return Rest(); yield return Wait(0.6f);
            Check(Txt("Car place").Contains("Harbour Market"), "Call My Car says where you are (" + Txt("Car place") + ")");
            yield return Shot("10-car-demo");
            Press("car:summon"); yield return Wait(0.5f);
            yield return Shot("11-car-driving");
            yield return Until(() => State == "closed", 4);
            Check(State == "closed", "Summon drives the car off and closes the phone");
            yield return Wait(1.6f);
            Check(Txt("Banner title") == "Your car has arrived!", "the car-arrived banner shows on the HUD (" + Txt("Banner title") + ")");
            yield return Shot("12-car-arrived");
            yield return Wait(6f);

            SidPhone.Open(); yield return Rest();
            Press("app:wallet"); yield return Rest(); yield return Wait(1.8f);
            Check(Txt("Wallet amount") == 23280.ToString("N0"), "the wallet counts up to the design's balance (" + Txt("Wallet amount") + ")");
            yield return Shot("13-wallet-demo");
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
            Info("Add Friends card " + F(R("Add Friends")));
            yield return Shot("30-add-friends-empty");
            SidPhoneScreen.TypeSearch("Gojo-sa"); yield return Wait(1.2f);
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
            yield return Shot("50-hud-end");
        }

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
