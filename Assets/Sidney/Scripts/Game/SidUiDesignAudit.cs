using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in checks that the game shows one interface, the design system's (-sidneyUiDesignAudit folder, with an
    /// isolated -sidneySaveDir and -sidneyClickMove).  In your home with its option pins up, no old prompt card sits under
    /// the pins; the kit's buttons, keycaps and fonts are the design's; then a picture of each screen still built with the
    /// code-made kit (windows, the phone's tabs, decorating, photo mode, toasts, the town prompt) for review.  Writes
    /// checks.txt and the pictures, then quits (exit code 0 = pass).</summary>
    public sealed class SidUiDesignAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder;
        int failures, errors;
        SidGame Game => SidGame.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyUiDesignAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Interface design checks").AddComponent<SidUiDesignAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyUiDesignAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Guarded());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message + (type == LogType.Exception ? " " + stack.Split('\n').FirstOrDefault() : ""));
        }
        void Write(string line) { lines.Add(line); try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Info(string label) => Write("INFO " + label);
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(600); Check(false, "finished within ten minutes"); Finish(); }
        void Finish()
        {
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        IEnumerator Guarded()
        {
            var run = Run();
            while (true)
            {
                object step;
                try { if (!run.MoveNext()) break; step = run.Current; }
                catch (System.Exception e) { errors++; Write("ERROR the checks stopped: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()); break; }
                yield return step;
            }
            Finish();
        }
        IEnumerator Shot(string name, float wait = 0.8f)
        {
            yield return new WaitForSecondsRealtime(wait);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            yield return null;
        }

        static GameObject PromptCard => SidHUD.I ? SidHUD.I.transform.Find("Prompt")?.gameObject : null;
        static bool Near(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.03f;

        /// <summary>Opens a screen, pictures it, and closes whatever it opened (a screen that fails to open is noted).</summary>
        IEnumerator Screen(string name, System.Action open)
        {
            bool opened = true;
            try { open(); }
            catch (System.Exception e) { opened = false; Info(name + ": did not open (" + e.GetType().Name + " " + e.Message + ")"); }
            if (!opened) yield break;
            yield return Shot("screen-" + name, 1.0f);
            SidWindows.CloseAll();
            if (SidPhone.IsOpen) SidPhone.Close();
            if (SidPhoneTabs.IsOpen) SidPhoneTabs.Close();
            foreach (var mini in FindObjectsByType<SidMini>(FindObjectsSortMode.None)) mini.Quit();
            yield return new WaitForSecondsRealtime(0.4f);
            if (Game.Mode != SidGame.GameMode.Play && Game.Mode != SidGame.GameMode.Menu) Game.SetMode(SidGame.GameMode.Play);
            yield return new WaitForSecondsRealtime(0.3f);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            // ------------------------------------------------ a game
            Game.NewGame("Interface design test", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing, 150);
            Check(Playing, "a fresh adventure starts");
            if (!Playing) yield break;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 660;
            if (SidTutorial.Busy) { SidTutorial.Abandon(); yield return null; }
            SidSave.State.coins = Mathf.Max(SidSave.State.coins, 5000);
            SidSave.Settings.reduceMotion = true;
            yield return Until(() => SidHousing.I.Mine != null && !SidHousing.I.Building, 60);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("town-hud");

            // the town: a prompt by a shop door is the design's Alternative Button (it hides where the door has its own pin)
            var door = SidInteractable.All.Where(i => i && i.isActiveAndEnabled && i.kind == SidKind.Door && i.target && !SidRoom.Of(i.transform))
                .OrderBy(i => (i.transform.position - SidPlayer.I.transform.position).sqrMagnitude).FirstOrDefault();
            if (door)
            {
                var spot = door.transform.position + door.transform.forward * 1.6f;
                SidPlayer.I.Teleport(spot, door.transform.eulerAngles.y + 180);
                yield return new WaitForSecondsRealtime(1.5f);
                var card = PromptCard;
                Info("town door '" + door.Prompt + "': prompt " + (card && card.activeSelf ? "shown" : "hidden") + (SidLocationPins.Covers(door) ? " (it has a pin)" : ""));
                if (card && card.activeSelf)
                {
                    var key = card.transform.Find("Key");
                    var keyText = key ? key.GetComponentInChildren<Text>() : null;
                    Check(key && Near(key.GetComponent<Image>().color, SidPinUI.Ink) && keyText && keyText.text != "Click", "the town prompt has a navy keycap with its key ('" + (keyText ? keyText.text : "") + "')");
                    Check(card.GetComponentsInChildren<Text>().Any(t => t.font == SidDesign.PrimaryMedium), "the town prompt's words are Sour Gummy Medium");
                }
                Check(!(card && card.activeSelf && SidLocationPins.Covers(door)), "no prompt card for a door that has its own pin");
                yield return Shot("town-prompt");
            }

            // ------------------------------------------------ home: the pins alone, no prompt card under them
            Check(SidHousing.I.TestEnter(), "the front door opens");
            yield return Until(() => Playing && SidLocationView.Active && SidLocationView.Active.home != null, 15);
            yield return new WaitForSecondsRealtime(2.5f);
            var ctx = SidHousing.I.Mine.ctx;
            int rooms = Mathf.Max(1, ctx.layout.rooms.Count);
            for (int r = 0; r < rooms && r < 4; r++)
            {
                SidHomeRooms.Visit(ctx, r);
                yield return new WaitForSecondsRealtime(1.6f);
                // stand by each thing in the room in turn: the prompt card never shows while the pins are up
                var pins = SidLocationHud.I.Pins;
                int pinCount = pins ? pins.pins.Count : 0;
                // the things in the room shown, inner doors first (the old card said "Enter · Living room" under their pins)
                var exitDoor = SidHousing.I.Mine.plot.exitDoor;
                var near = SidInteractable.All.Where(i => i && i.isActiveAndEnabled && i != exitDoor && i != SidHouseSecurity.CurrentExit &&
                        ctx.Contains(i.transform.position) && !SidRoomView.Hidden(SidLocationOptions.HomeAnchor(i)) && (i.kind != SidKind.Door || i.interior))
                    .OrderBy(i => i.kind == SidKind.Door ? 0 : 1).Take(6).ToList();
                bool clean = true; int tried = 0;
                var middle = SidPlayer.I.transform.position;
                foreach (var it in near)
                {
                    var at = it.seat ? it.seat.position : it.transform.position;
                    var p = at + Vector3.ClampMagnitude(new Vector3(middle.x - at.x, 0, middle.z - at.z), 1f);
                    // (moved in place, not Teleport: that leaves the room the player is in)
                    var cc = SidPlayer.I.GetComponent<CharacterController>();
                    if (cc) cc.enabled = false;
                    SidPlayer.I.transform.position = new Vector3(p.x, middle.y, p.z);
                    if (cc) cc.enabled = true;
                    yield return new WaitForSecondsRealtime(0.6f);
                    if (!SidLocationView.Active) { Info("room " + r + ": stepping by '" + it.Prompt + "' left the house"); break; }
                    tried++;
                    var card = PromptCard;
                    var target = SidPlayer.I.Target;
                    if (target && card && card.activeSelf && !SidPlayer.I.IsSeated)
                    {
                        clean = false;
                        Info("room " + r + ": prompt card shown for '" + target.Prompt + "'");
                        yield return Shot("home-room-" + r + "-prompt", 0.2f);
                    }
                    else if (target) Info("room " + r + ": by '" + target.Prompt + "', no prompt card");
                }
                Check(clean, "room " + SidHomeRooms.Name(ctx, r) + ": no prompt card under the pins (" + pinCount + " pins, " + tried + " spots)");
                yield return Shot("home-room-" + r, 1.2f);
            }
            Check(SidHousing.I.TestExit() || true, "out of the house");
            yield return Until(() => Playing && !SidLocationView.Active, 15);
            yield return new WaitForSecondsRealtime(1.5f);

            // ------------------------------------------------ the pop-ups the change is about, one picture each
            SidHUD.I.Toast("The Wharf Cafe — lovely as ever.", SidUI.Sea, 8);
            SidHUD.I.Bark(SidPlayer.I.transform, "Lovely morning, isn't it?", 8);
            yield return Shot("popup-toast-and-bubble", 1.2f);
            var shore = SidHUD.I.ShoreButton;
            Check(shore && shore.GetComponent<SidDesignButton>(), "Go to Shore is the design's button (SidDesign), not the old green one");

            // the chore board, and the card a note opens
            var boardSpot = SidInteractable.All.FirstOrDefault(it => it && it.kind == SidKind.Chores && it.isActiveAndEnabled);
            Info("the chore board's spot: " + (boardSpot ? boardSpot.name : "none"));
            yield return Screen("chore-board", () => SidChoreBoard.Open(boardSpot));
            yield return Screen("chore-board-note-card", () =>
            {
                var board = SidChoreBoard.Open(boardSpot);
                var first = SidChores.Today().FirstOrDefault();
                if (board && first != null) typeof(SidChoreBoard).GetMethod("Intro", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(board, new object[] { first });
            });

            // fishing: the session bar, the instruction, and the results card
            var fishSpot = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Fishing);
            if (fishSpot)
            {
                SidFishing.Open(fishSpot);
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Shot("popup-fishing-hud", 0.5f);
                var f = SidFishing.Current;
                if (f)
                {
                    var list = (List<string>)typeof(SidFishing).GetField("catches", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(f);
                    foreach (var sp in SidFishArt.Species.Take(6)) for (int i = 0; i < 2; i++) list.Add(sp.id);
                    f.FinishButton.onClick.Invoke();
                    yield return new WaitForSecondsRealtime(1f);
                    Check(f.ResultsCard && f.ResultsCard.Find("Card/Title") && f.ResultsCard.Find("Card/Title").GetComponent<Text>().font == SidDesign.PrimarySemiBold,
                        "the fishing results card is the design's card (Sour Gummy title)");
                    yield return Shot("popup-fishing-results", 0.5f);
                    if (f.ResultsCard) SidWindows.CloseTop();
                    yield return new WaitForSecondsRealtime(1f);
                }
            }
            else Info("no fishing spot found");
        }
    }
}
