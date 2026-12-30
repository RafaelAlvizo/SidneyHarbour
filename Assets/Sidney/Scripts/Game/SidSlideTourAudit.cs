using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UButton = UnityEngine.UI.Button;

namespace SidneyHarbor.Game
{
    /// <summary>Plays the title screen's Play Tutorial through (SidSlideTour, Docs/SH-077.md) in a test player with its own
    /// save folder: every slide's place and screen, a picture of each, each of Summer's dialogues (three lines at most, or the whole message in one box), her three buttons, Previous, Finish
    /// Tutorial and Skip Tutorial back to the title screen with Play Tutorial focused, and that nothing was saved.
    /// Run with -sidneySlideTourAudit &lt;folder&gt; -sidneySaveDir &lt;folder&gt; (Tools/test_slide_tour.ps1 does it).
    /// With -sidneySlideTourHouse &lt;house type&gt; the visit is to that kind of house, and only the stops that differ from
    /// house to house are looked at (the town, the doorstep, the living room, the kitchen and the bedroom).</summary>
    public sealed class SidSlideTourAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        /// <summary>The kind of house the checks ask for (null: the starter home).</summary>
        internal static string House => SidSave.Arg("-sidneySlideTourAudit") != null ? SidSave.Arg("-sidneySlideTourHouse") : null;
        /// <summary>The house checks visit as a player who has chosen a character (it is kept); the full run as one who has not.</summary>
        const string ChosenCharacter = "autumn_charm";
        internal static SidLook StartLook() => House != null ? new SidLook { modelId = SidAppearance.Of(ChosenCharacter).Key, created = true } : new SidLook();
        string folder; int failures, errors; bool finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneySlideTourAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Tutorial slide checks").AddComponent<SidSlideTourAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneySlideTourAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string m, string s, LogType t) { if (t == LogType.Error || t == LogType.Exception) { errors++; Write("ERROR " + m + " " + (s ?? "").Split('\n')[0]); } }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(600); if (!finished) { Check(false, "completes within ten minutes (stuck on slide " + (SidSlideTour.Index + 1) + ")"); Finish(); } }
        void Finish()
        {
            if (finished) return; finished = true;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        IEnumerator Until(System.Func<bool> p, float s = 30) { float end = Time.realtimeSinceStartup + s; while (!p() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Shot(string name, float wait = .4f)
        {
            yield return new WaitForSecondsRealtime(wait);
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            yield return new WaitForEndOfFrame();
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            Destroy(image);
            yield return null;
        }
        void Press(UButton b, string label)
        {
            bool ok = b && b.isActiveAndEnabled && b.interactable;
            Check(ok, "press " + label);
            if (ok) b.onClick.Invoke();
        }
        static bool Shown(UButton b) => b && b.isActiveAndEnabled;
        static bool Selected(UButton b) => b && EventSystem.current && EventSystem.current.currentSelectedGameObject == b.gameObject;

        /// <summary>The shop's counter stands sideways at the front, on the side of the picture it should be, with someone
        /// behind it who faces across the shop; both whole on the screen and clear of the box.</summary>
        void Cashier(string n, string storeId, string counterName, bool right)
        {
            var store = SidStore.Get(storeId); var room = store ? store.room : null; var cam = SidCamera.I.cam;
            var counter = room ? room.transform.Find(counterName) : null; var who = SidSlideTour.Keeper(storeId);
            Check(counter, n + ": its counter"); Check(who, n + ": someone behind the counter");
            if (!counter || !who) return;
            var box = SidSlideTour.BoxOnScreen();
            Vector2 At(Vector3 w) => cam.WorldToScreenPoint(w);
            bool Clear(Vector3 w) { var p = At(w); return p.x > 0 && p.y > 0 && p.x < Screen.width && p.y < Screen.height && !box.Contains(p); }
            float side = right ? 1 : -1; var c = At(counter.position); var k = At(who.position);
            Check((c.x - Screen.width * .5f) * side > Screen.width * .1f, n + ": the counter is on the " + (right ? "right" : "left") + " (" + c + ")");
            Check((k.x - c.x) * side > 20, n + ": the cashier stands behind it, by the " + (right ? "right" : "left") + " wall (" + k + ")");
            var ahead = cam.transform.InverseTransformDirection(who.forward);
            Check(ahead.x * side < -.9f, n + ": facing the " + (right ? "left" : "right") + " wall");
            var b = counter.GetComponent<BoxCollider>();
            Check(SidBookstore.Corners(counter, new Bounds(b.center, b.size)).All(Clear) && Clear(who.position + Vector3.up * 1.2f) && Clear(who.position + Vector3.up * .3f), n + ": counter and cashier in full view, clear of the box");
        }

        IEnumerator Slide(int i)
        {
            yield return Until(() => SidSlideTour.Index == i && SidSlideTour.Staged, 25);
            var s = SidSlideTour.Slides[i]; var stop = s.stop;
            yield return new WaitForSecondsRealtime(stop == SidSlideTour.Stop.Drive ? 5f : stop == SidSlideTour.Stop.Map || stop == SidSlideTour.Stop.Phone || stop == SidSlideTour.Stop.Quests || stop == SidSlideTour.Stop.PhoneButton || stop == SidSlideTour.Stop.MapButton || stop == SidSlideTour.Stop.QuestButton ? 2.2f : 1.6f);
            string n = "slide " + (i + 1) + " (" + stop + ")";
            Check(SidSlideTour.Index == i && SidSlideTour.Staged && (int)stop == i, n + ": on screen, in its place in the order");
            Check(SidSlideTour.Line == 0 && SidSlideTour.WordsText == SidSlideTour.Words(s, 0), n + ": its first dialogue");
            Check(SidSlideTour.CardPlain, n + ": the box is plain #FEF7EE");
            Check(!FindObjectsByType<UnityEngine.UI.Text>(FindObjectsSortMode.None).Any(t => System.Text.RegularExpressions.Regex.IsMatch(t.text, @"^\d+ of " + SidSlideTour.Count + "$")), n + ": no slide counter");
            Check(Shown(SidSlideTour.SkipButton), n + ": Skip Tutorial shown");
            Check(Shown(SidSlideTour.PreviousButton) == (i > 0), n + ": Previous " + (i > 0 ? "shown" : "hidden"));
            Check(SidSlideTour.NextText == (i == SidSlideTour.Count - 1 && s.speech.Length == 1 ? "Finish Tutorial" : "Continue"), n + ": " + SidSlideTour.NextText);
            if (i > 0)
            {
                var skip = (RectTransform)SidSlideTour.SkipButton.transform; var prev = (RectTransform)SidSlideTour.PreviousButton.transform;
                Check(prev.position.x > skip.position.x, n + ": Previous is to the right of Skip Tutorial");
            }
            Check(Selected(SidSlideTour.NextButton) || Selected(SidSlideTour.PreviousButton) || Selected(SidSlideTour.SkipButton), n + ": the tutorial has the keyboard");
            Check(SidPlayer.I.frozen && SidSlideTour.Locked, n + ": the game's own input is held");
            string pressable = SidSlideTour.VisiblePressable();
            Check(pressable == null, n + ": none of the game's own buttons show but the ones Summer names" + (pressable != null ? " (" + pressable + " does)" : ""));
            if (SidSlideTour.Slides[i].shows != null)
            {
                var missing = SidSlideTour.MissingNamed();
                Check(missing.Count == 0, n + ": the buttons Summer names show (" + string.Join(", ", SidSlideTour.Slides[i].shows) + ")" + (missing.Count > 0 ? ": missing " + string.Join(", ", missing) : ""));
            }
            if (SidSlideTour.Slides[i].home) Check(SidSlideTour.HomePinSeen(), n + ": the red Your house pin shows");
            // (SH-088: a house comes without a kitchen, so on the kitchen slide the markers are on but there is nothing to mark yet)
            bool nothingToMark = SidSlideTour.Slides[i].stop == SidSlideTour.Stop.Kitchen && SidSlideTour.KitchenBare();
            Check(SidSlideTour.Slides[i].pins ? !SidSlideTour.HidesPins && (SidSlideTour.PinsSeen() || nothingToMark) : SidSlideTour.HidesPins && !SidSlideTour.PinsSeen(),
                n + (SidSlideTour.Slides[i].pins ? ": the blue markers show" : ": no blue markers"));
            var box = SidSlideTour.BoxOnScreen();
            Check(box.xMin >= 0 && box.yMin >= 0 && box.xMax <= Screen.width && box.yMax <= Screen.height + 1, n + ": the whole box, Summer's head too, is on screen (" + box + ")");
            if (s.pop == SidSlideTour.Pop.Wall) Check(box.yMin > Screen.height * .43f, n + ": the box is up on the wall, over the counter's things");
            else if (s.pop != SidSlideTour.Pop.Welcome) Check(!box.Contains(new Vector2(Screen.width * .5f, Screen.height * .5f)) && box.height < Screen.height * (s.whole ? .5f : .36f), n + ": the box is low and clear of the middle of the screen");
            // SH-085: the whole message in one box; a pin drawn in it; what Summer points out
            if (s.whole) Check(s.speech.Length == 1 && SidSlideTour.Slides[i].speech[0].Contains("\n"), n + ": one box with the slide's whole message");
            if (new[] { SidSlideTour.Stop.Welcome, SidSlideTour.Stop.Town, SidSlideTour.Stop.Atms, SidSlideTour.Stop.Bookstore, SidSlideTour.Stop.Phone }.Contains(stop) != s.whole) Check(false, n + ": only the welcome, Town view, the ATMs, the Bookstore and the Phone say everything in one box");
            var summer = SidSlideTour.SummerRect; var card = SidSlideTour.CardRect;
            if (summer && card)
            {
                var sw = new Vector3[4]; var cw = new Vector3[4]; summer.GetWorldCorners(sw); card.GetWorldCorners(cw);
                Check(sw[1].y >= cw[1].y - 1 || s.pop == SidSlideTour.Pop.Narrow, n + ": Summer's head stands over the top of the box (" + (sw[1].y - cw[1].y).ToString("0") + " px)");
            }
            var sample = SidSlideTour.PinSample;
            Check((sample != null) == s.pinSample, n + (s.pinSample ? ": a Town view pin is drawn in the box" : ": no pin drawn in the box"));
            if (sample)
            {
                var pw = new Vector3[4]; var ww = new Vector3[4]; var cw = new Vector3[4];
                sample.GetWorldCorners(pw); SidSlideTour.WordsRect.GetWorldCorners(ww); card.GetWorldCorners(cw);
                Check(pw[0].x >= ww[2].x && pw[2].x <= cw[2].x && pw[0].y >= cw[0].y && pw[2].y <= cw[2].y && sample.GetComponentInChildren<UnityEngine.UI.Image>(), n + ": the pin stands beside her words, inside the box");
            }
            var ring = SidSlideTour.MarkOnScreen();
            Check(ring.HasValue == (s.mark != null), n + (s.mark != null ? ": a ring marks " + s.markName : ": no ring"));
            if (ring.HasValue)
            {
                var want = s.mark();
                Check(want.HasValue && ring.Value.Contains(want.Value.center) && ring.Value.width >= want.Value.width, n + ": the ring is round " + s.markName + " (" + ring + " round " + want + ")");
                Check(SidSlideTour.MarkName == s.markName, n + ": named \"" + SidSlideTour.MarkName + "\"");
                Check(!box.Overlaps(ring.Value) && ring.Value.xMin >= 0 && ring.Value.yMin >= 0 && ring.Value.xMax <= Screen.width && ring.Value.yMax <= Screen.height, n + ": the ring is on screen, clear of the box");
            }
            if (s.keep != null)
            {
                var keep = SidSlideTour.KeepOnScreen();
                float most = keep.Count == 0 ? 1 : keep.Max(k => SidSlideTour.Overlap(box, k) / Mathf.Max(1, k.width * k.height));
                bool inView = keep.Count > 0 && keep.All(k => k.xMin > -2 && k.yMin > -2 && k.xMax < Screen.width + 2 && k.yMax < Screen.height + 2);
                Check(keep.Count > 0 && most < .02f, n + ": the box covers none of what it is to keep in view (" + keep.Count + " things, " + (most * 100).ToString("0") + "% at most)");
                Check(inView, n + ": all of them are on screen (" + string.Join(" ", keep) + ")");
            }
            var pl = SidPlayer.I; var room = SidRoom.Current;
            string wanted = SidAppearance.Of(House != null ? ChosenCharacter : "woodland_wanderer").Key;
            Check(pl.ModelId == wanted, n + (House != null ? ": the player's own character is kept" : ": without a character of their own, the player is the Woodland Wanderer") + " (" + pl.ModelId + ")");
            bool In(string store) => room && room == SidStore.Get(store)?.room;
            // (the slides out in front of the house: the street view from behind the player, not from over the porch looking down)
            if (stop == SidSlideTour.Stop.MapButton || stop == SidSlideTour.Stop.QuestButton || stop == SidSlideTour.Stop.PhoneButton || stop == SidSlideTour.Stop.Doorstep)
            {
                var cam = SidCamera.I.transform; float down = Mathf.DeltaAngle(0, cam.eulerAngles.x), aside = Mathf.Abs(Mathf.DeltaAngle(cam.eulerAngles.y, pl.transform.eulerAngles.y));
                Check(down < 45 && aside < 60, n + ": the view is from behind the player, towards the house (" + down.ToString("0") + " degrees down, " + aside.ToString("0") + " aside)");
            }
            switch (stop)
            {
                case SidSlideTour.Stop.Avatar:
                {
                    Check(SidCustomizer.IsOpen, n + ": the character screen is open");
                    var cast = SidAvatarCatalog.Characters.Select(c => c.id).ToList();
                    Check(!SidCustomizer.HasTile("classic") && SidCustomizer.TileCount == cast.Count && cast.All(SidCustomizer.HasTile), n + ": every character and no classic look (" + SidCustomizer.TileCount + " tiles)");
                    Check(SidCustomizer.SelectedTile == (House != null ? ChosenCharacter : "woodland_wanderer") && SidCustomizer.PreviewShowing == wanted, n + ": " + SidCustomizer.SelectedTile + " is the one chosen, and shown");
                    var first = SidCustomizer.WholeTiles();
                    Check(first.Contains(cast[0]), n + ": the list starts on its first row (" + string.Join(", ", first) + ")");
                    yield return Shot("slide-02-top", 0);
                    yield return Until(() => SidCustomizer.WholeTiles().Contains(cast[cast.Count - 1]), 15);
                    yield return new WaitForSecondsRealtime(.5f);
                    var then = SidCustomizer.WholeTiles();
                    Check(cast.All(c => first.Contains(c) || then.Contains(c)), n + ": it moves down by itself until every character has been in view (then " + string.Join(", ", then) + ")");
                    break;
                }
                case SidSlideTour.Stop.Town:
                {
                    Check(SidTownOverview.Active, n + ": Town view");
                    var (seen, covered, size) = SidSlideTour.TownPinsSeen();
                    Check(seen >= 8 && covered == 0 && size >= 40, n + ": its pins show, large (" + seen + " on screen, " + covered + " under the box, " + size.ToString("0") + " px)");
                    Check(!SidSlideTour.HomePinSeen(), n + ": without the player's own house pin");
                    Check(SidTownOverview.PinOnScreen(SidBank.StoreId).HasValue && s.speech[0].Contains("first stop is the **Bank**"), n + ": the Bank's pin is on screen as Summer names it");
                    Check(!s.speech[0].Contains("Drag to pan") && s.speech[0].Contains("hold down the left mouse button and move your mouse"), n + ": moving the view is said in plain words (no \"Drag to pan\")");
                    Check(!SidTownOverview.Pins.Any(p => p && p.Find("Pin tag") is Transform tag && tag.gameObject.activeInHierarchy), n + ": only the pins, no names under them");
                    // (the same place and heading whoever plays: worked out from the town, not the player's house)
                    var cam = SidCamera.I.transform; SidCozyData.Load();
                    Write("INFO " + n + ": the camera is " + (cam.position - SidCozyData.Roundabout).ToString("F1") + " from the roundabout, heading " + cam.eulerAngles.ToString("F1"));
                    Check(Mathf.Abs(SidSave.State.minutes - SidWorld.TourMinutes) < 1 && SidWorld.I.WeatherChoice == 1, n + ": the same sunny morning for everyone");
                    break;
                }
                case SidSlideTour.Stop.Bank: Check(In(SidBank.StoreId), n + ": inside the bank"); Check(s.speech[0].StartsWith("**Welcome to the bank!**"), n + ": opens with the welcome"); break;
                case SidSlideTour.Stop.Atms:
                    Check(In(SidBank.StoreId) && SidCamera.I.mode == SidCamera.CamMode.Shot, n + ": the camera on the bank's ATMs");
                    Check(SidSlideTour.HidesPins && !GameObject.Find("Location pins"), n + ": no blue location pins");
                    Check(AtmsWhole(), n + ": both ATMs whole, above the box");
                    break;
                case SidSlideTour.Stop.Bookstore: Check(s.speech.Length == 1 && !s.speech[0].Contains("register") && s.speech[0].EndsWith("I always leave here with something to read!"), n + ": one dialogue, without the cash register"); Cashier(n, SidBookstore.StoreId, "Counter", false); Check(In(SidBookstore.StoreId) && SidBookstore.I && SidBookstore.I.Active, n + ": inside the Bookstore"); Check(SidCamera.I.cam.clearFlags == CameraClearFlags.SolidColor && SidCamera.I.cam.backgroundColor.maxColorComponent < .1f, n + ": on the dark backdrop of the other shops"); break;
                case SidSlideTour.Stop.Arcade:
                    Check(In("arcade"), n + ": inside the Arcade");
                    Check(s.speech.Length == 1 && s.speech[0].Contains("Go and explore!") && !s.speech[0].Contains("Thread Rush") && !s.speech[0].Contains("Find the Differences"), n + ": \"Go and explore!\", without the two games");
                    break;
                case SidSlideTour.Stop.Theater:
                {
                    Check(In(SidTheater.StoreId) && SidTheater.I && SidTheater.I.PlayerInside, n + ": inside the Star Theater");
                    Check(s.speech.Length == 1 && s.speech[0].Contains("New releases are coming soon!"), n + ": one dialogue, with the new releases");
                    var screen = SidTheater.I ? SidTheater.I.screen : null; var summerBox = SidSlideTour.BoxOnScreen();
                    Check(screen && SidBookstore.Corners(screen.transform, screen.localBounds).All(c =>
                    {
                        var p = SidCamera.I.cam.WorldToScreenPoint(c);
                        return p.z > 0 && p.x > 0 && p.y > 0 && p.x < Screen.width && p.y < Screen.height && !summerBox.Contains((Vector2)p);
                    }), n + ": the whole screen is in view, clear of the box");
                    break;
                }
                case SidSlideTour.Stop.Stitchery:
                {
                    Check(In(SidStitchery.StoreId), n + ": inside The Stitchery"); Cashier(n, SidStitchery.StoreId, "Checkout counter", true);
                    // SH-085: the two links of the shop, as their blue markers show them under the pointer
                    var pins = SidLocationHud.I && SidLocationHud.I.Pins ? SidLocationHud.I.Pins.pins.Where(p => p.Shown && p.group.alpha > .5f).ToList() : new List<SidPinUI.Pin>();
                    var names = pins.Select(p => p.data.label).OrderBy(l => l).ToList();
                    Check(pins.Count == 2 && pins.All(p => p.data.external) && pins.Any(p => p.data.target.id == SidStitchery.DesignsPoint) && pins.Any(p => p.data.target.id == "craft"),
                        n + ": only the markers of Thea Dueck's designs and the workshop table show (" + string.Join(", ", names) + ")");
                    Check(pins.All(p => p.data.choices.Any(c => c.label == "The Victoria Sampler")) && pins.Any(p => p.data.choices.Any(c => c.label == "Thea’s Free Patterns")), n + ": they lead to her free patterns and The Victoria Sampler");
                    var w = new Vector3[4];
                    bool open = true, clear = true;
                    foreach (var p in pins)
                    {
                        p.rt.GetWorldCorners(w); var r = Rect.MinMaxRect(w[0].x, w[0].y, w[2].x, w[2].y);
                        if (p.rt.sizeDelta.x < 120) open = false;
                        if (box.Overlaps(r) || r.xMin < 0 || r.xMax > Screen.width || r.yMax > Screen.height) clear = false;
                    }
                    Check(open, n + ": the markers are open, their names in view (" + string.Join(", ", pins.Select(p => p.rt.sizeDelta.x.ToString("0"))) + " wide)");
                    Check(clear, n + ": the markers are on screen, clear of the box");
                    // ...and The Victoria Sampler, a link inside both, as a marker of its own under each
                    var links = SidLocationHud.I.Pins.Links.Where(l => l.Shown && l.group.alpha > .5f).ToList();
                    Check(links.Count == 2 && links.All(l => l.data.label == "The Victoria Sampler" && l.rt.sizeDelta.x >= 120), n + ": The Victoria Sampler shows as a marker under both (" + links.Count + ": " + string.Join(", ", links.Select(l => l.data.label + " " + l.rt.sizeDelta.x.ToString("0"))) + ")");
                    bool under = links.Count == 2, linksClear = true;
                    foreach (var l in links)
                    {
                        l.rt.GetWorldCorners(w); var r = Rect.MinMaxRect(w[0].x, w[0].y, w[2].x, w[2].y);
                        if (!pins.Any(p => Mathf.Abs(p.rt.position.x - l.rt.position.x) < 2 && p.rt.position.y > l.rt.position.y && p.rt.position.y - l.rt.position.y < 60 * Screen.height / 1080f)) under = false;
                        if (box.Overlaps(r) || r.xMin < 0 || r.xMax > Screen.width || r.yMin < 0) linksClear = false;
                    }
                    Check(under, n + ": each right under its marker");
                    Check(linksClear, n + ": on screen, clear of the box");
                    break;
                }
                case SidSlideTour.Stop.Coffee: Check(In(SidCoffeeShop.StoreId), n + ": inside Morning Tide Coffee"); Check(s.speech[1].Contains("a job as a barista to earn coins"), n + ": \"to earn coins\""); break;
                case SidSlideTour.Stop.Barista: Check(SidCoffeeBar.IsOpen && SidJobs.Current != SidJob.Cashier, n + ": the coffee bar screen, without a shift"); break;
                case SidSlideTour.Stop.Realty:
                {
                    Check(In(SidHouseCatalogue.StoreId), n + ": inside Harbour Homes Realty");
                    Check(SidSlideTour.Slides[i + 1].stop == SidSlideTour.Stop.FindHome, n + ": right before the slide that finds the house");
                    Check(s.speech.Length == 1 && s.speech[0].Contains("**Explore Homes**") && s.speech[0].Contains("earn more coins"), n + ": one dialogue, with the marker's name and earning more coins");
                    var menu = SidHouseCatalogue.PreviewCard; var pin = SidSlideTour.HomesPinOnScreen();
                    Check(menu, n + ": the house catalogue is up"); Check(pin.HasValue, n + ": the Explore Homes marker shows");
                    if (!menu || !pin.HasValue) break;
                    var shownPins = SidLocationHud.I.Pins.pins.Where(p => p.Shown && p.group.alpha > .5f).ToList();
                    Check(shownPins.Count == 1 && shownPins[0].data.label == "Explore Homes" && shownPins[0].rt.sizeDelta.x >= 120, n + ": only that marker, open, its name in view (" + string.Join(", ", shownPins.Select(p => p.data.label)) + ")");
                    var mw = new Vector3[4]; menu.GetWorldCorners(mw); var m = Rect.MinMaxRect(mw[0].x, mw[0].y, mw[2].x, mw[2].y);
                    Check(m.xMin >= 0 && m.yMin >= 0 && m.xMax <= Screen.width && m.yMax <= Screen.height, n + ": the whole catalogue is on screen (" + m + ")");
                    Check(!m.Overlaps(box), n + ": Summer's box covers none of it (" + box + ")");
                    Check(ring.HasValue && !m.Overlaps(ring.Value) && !m.Overlaps(pin.Value), n + ": the marker and its frame stand clear of it (" + pin + ")");
                    var tiles = menu.GetComponentsInChildren<UButton>().Select(b => b.GetComponentInChildren<UnityEngine.UI.Text>()).Where(t => t).Select(t => t.text).ToList();
                    Check(tiles.Any(t => t.Contains(" coins")) && tiles.Any(t => t.Contains("Owned") || t.Contains("Current home")), n + ": it lists the player's house and houses for sale (" + tiles.Count + " buttons)");
                    break;
                }
                case SidSlideTour.Stop.FindHome: Check(SidTownOverview.Active && SidTownOverview.HomeBoost > 2, n + ": Town view over the house, its pin made big"); break;
                case SidSlideTour.Stop.Doorstep: Check(!pl.InInterior && SidHousing.I && SidHousing.I.Mine?.outside && Vector3.Distance(pl.transform.position, SidHousing.I.Mine.outside.position) < 3, n + ": at the doorstep"); break;
                case SidSlideTour.Stop.Living: case SidSlideTour.Stop.Bedroom:
                    Check(SidHousing.I && SidHousing.I.InsideHouse, n + ": inside the house");
                    if (stop == SidSlideTour.Stop.Living) Check(s.speech[1].Contains("**Chore board** hangs on the wall") && !string.Concat(s.speech).Contains("front door"), n + ": the chore board is on the wall (not \"near the front door\")");
                    break;
                case SidSlideTour.Stop.Kitchen:
                    Check(SidHousing.I && SidHousing.I.InsideHouse, n + ": inside the house");
                    if (SidSlideTour.KitchenBare()) Check(SidSlideTour.WordsText.Contains("Department Store") && !SidSlideTour.WordsText.Contains("sink</b> at") && !SidSlideTour.WordsText.Contains("Wash dishes"), n + ": no kitchen in this house yet, and Summer says where to get one");
                    else Check(SidSlideTour.WordsText.Contains("Wash dishes") && SidSlideTour.KitchenFacing() > .7f, n + ": the kitchen from the front (facing " + SidSlideTour.KitchenFacing().ToString("0.00") + ")");
                    break;
                case SidSlideTour.Stop.Chores: Check(s.speech[s.speech.Length - 1].EndsWith("to earn more coins."), n + ": ends \"to earn more coins\""); Check(SidChoreBoard.IsOpen, n + ": the Today’s chores board"); break;
                case SidSlideTour.Stop.MapButton:
                {
                    Check(!pl.InInterior && !SidMapScreen.IsOpen && SidGame.I.Mode == SidGame.GameMode.Play, n + ": outside, the Map still closed");
                    var at = SidHUD.MinimapOnScreen();
                    Check(at.HasValue && at.Value.center.x < Screen.width * .25f && at.Value.center.y < Screen.height * .35f, n + ": the minimap shows in the bottom left corner (" + at + ")");
                    Check(at.HasValue && !box.Overlaps(at.Value), n + ": clear of the box");
                    Check(new[] { "Menu button", SidPhoneScreen.QuestTileName, "Clock", SidPhoneScreen.PhoneTileName }.All(name => !SidPhoneScreen.OnScreen(name).HasValue || SidPhoneScreen.Element(name)?.resolvedStyle.visibility == UnityEngine.UIElements.Visibility.Hidden), n + ": the rest of the HUD stays away");
                    Check(i == (int)SidSlideTour.Stop.Map - 1, n + ": right before the Map");
                    break;
                }
                case SidSlideTour.Stop.Map:
                    Check(SidMapScreen.IsOpen, n + ": the Map");
                    Check(SidSlideTour.Slides[i - 1].stop == SidSlideTour.Stop.MapButton, n + ": after the slide that shows where it is opened from");
                    break;
                case SidSlideTour.Stop.QuestButton:
                {
                    Check(!pl.InInterior && !SidPhone.IsOpen && SidGame.I.Mode == SidGame.GameMode.Play, n + ": outside, the Quests window still closed");
                    var tile = SidPhoneScreen.Element(SidPhoneScreen.QuestTileName); var at = SidPhoneScreen.OnScreen(SidPhoneScreen.QuestTileName);
                    Check(tile != null && tile.resolvedStyle.visibility == UnityEngine.UIElements.Visibility.Visible && at.HasValue, n + ": the HUD's Quest button shows");
                    Check(at.HasValue && at.Value.center.x < Screen.width * .25f && at.Value.center.y > Screen.height * .75f, n + ": in the top left corner (" + at + ")");
                    Check(new[] { "Menu button", "Clock", SidPhoneScreen.PhoneTileName }.All(name => SidPhoneScreen.Element(name)?.resolvedStyle.visibility == UnityEngine.UIElements.Visibility.Hidden), n + ": the rest of the HUD stays away");
                    Check(!SidHUD.MinimapOnScreen().HasValue, n + ": no minimap");
                    Check(i == (int)SidSlideTour.Stop.Quests - 1, n + ": right before the Quests window");
                    break;
                }
                case SidSlideTour.Stop.Quests:
                    Check(SidPhoneScreen.QuestsOpen && SidPhoneScreen.State == "quests" && SidPhoneScreen.QuestRows > 0, n + ": the Quests window, with its tasks (" + SidPhoneScreen.QuestRows + " in " + SidPhoneScreen.QuestList + ")");
                    Check(i > (int)SidSlideTour.Stop.Map && SidSlideTour.Slides[i - 1].stop == SidSlideTour.Stop.QuestButton && i == (int)SidSlideTour.Stop.PhoneButton - 1, n + ": after the Map and the slide that shows its button, before the Phone");
                    Check(SidPhoneScreen.Element("Button Close Quests")?.resolvedStyle.visibility == UnityEngine.UIElements.Visibility.Hidden, n + ": the window's own X is put away");
                    break;
                case SidSlideTour.Stop.PhoneButton:
                {
                    Check(!pl.InInterior && !SidPhone.IsOpen && SidGame.I.Mode == SidGame.GameMode.Play, n + ": outside, the Phone still closed");
                    var tile = SidPhoneScreen.Element(SidPhoneScreen.PhoneTileName); var at = SidPhoneScreen.OnScreen(SidPhoneScreen.PhoneTileName);
                    Check(tile != null && tile.resolvedStyle.visibility == UnityEngine.UIElements.Visibility.Visible && at.HasValue, n + ": the HUD's Phone button shows");
                    Check(at.HasValue && at.Value.center.x > Screen.width * .8f && at.Value.center.y < Screen.height * .2f, n + ": in the bottom right corner (" + at + ")");
                    Check(new[] { "Menu button", "Quest", "Clock" }.All(name => SidPhoneScreen.Element(name)?.resolvedStyle.visibility == UnityEngine.UIElements.Visibility.Hidden), n + ": the rest of the HUD stays away");
                    Check(!SidHUD.MinimapOnScreen().HasValue, n + ": no minimap");
                    break;
                }
                case SidSlideTour.Stop.Phone:
                    Check(SidPhone.IsOpen && SidPhoneScreen.State == "home", n + ": the Phone"); Check(SidSlideTour.PhoneCloseSeen(), n + ": its Close button shows");
                    Check(SidSlideTour.Slides[i - 1].stop == SidSlideTour.Stop.PhoneButton, n + ": after the slide that shows where its button is");
                    break;
                case SidSlideTour.Stop.Drive: Check(pl.InVehicle && SidCarCall.DrivingRoute(SidVehicle.Driving), n + ": driving on its own to Beacon Avenue"); break;
                case SidSlideTour.Stop.Goodbye: Check(SidTownOverview.Active, n + ": Town view, the whole town"); break;
            }
            yield return Shot("slide-" + (i + 1).ToString("00"));
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sidneySlideTourDump") >= 0) Dump(i);
            // ---- the rest of what she says here, one dialogue at a time, the place as it is
            for (int k = 0; k < s.speech.Length; k++)
            {
                if (k > 0)
                {
                    Press(SidSlideTour.NextButton, "Continue to dialogue " + (k + 1) + " of slide " + (i + 1));
                    yield return null; yield return null;
                    Check(SidSlideTour.Index == i && SidSlideTour.Line == k && SidSlideTour.WordsText == SidSlideTour.Words(s, k), n + ": dialogue " + (k + 1));
                    Check(SidSlideTour.NextText == (i == SidSlideTour.Count - 1 && k == s.speech.Length - 1 ? "Finish Tutorial" : "Continue"), n + ": " + SidSlideTour.NextText);
                    yield return Shot("slide-" + (i + 1).ToString("00") + "-" + (k + 1), .3f);
                }
                // (a slide that says everything in one box takes the lines it needs)
                Check(SidSlideTour.LinesShown > 0 && (s.whole ? SidSlideTour.LinesShown > SidSlideTour.MaxLines : SidSlideTour.LinesShown <= SidSlideTour.MaxLines), n + ": dialogue " + (k + 1) + " takes " + SidSlideTour.LinesShown + " lines");
            }
        }

        /// <summary>Every corner of the bank's ATMs is on screen, above the top of Summer's card.</summary>
        static bool AtmsWhole()
        {
            var cam = SidCamera.I ? SidCamera.I.cam : null; var card = SidSlideTour.CardRect;
            if (!cam || !card) return false;
            var corners = new Vector3[4]; card.GetWorldCorners(corners);
            float cardTop = corners[1].y / Screen.height;          // (an overlay canvas: world is screen pixels)
            var room = SidStore.Get(SidBank.StoreId)?.room;
            int n = 0;
            foreach (Component root in new Component[] { SidBank.I, room })
                if (root)
                    foreach (var col in root.GetComponentsInChildren<Collider>())
                        if (col.name == "ATM")
                        {
                            var b = col.bounds; n++;
                            for (int k = 0; k < 8; k++)
                            {
                                var p = cam.WorldToViewportPoint(new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z));
                                if (p.z <= 0 || p.x < 0 || p.x > 1 || p.y > 1 || p.y < cardTop - .01f) return false;
                            }
                        }
            return n >= 2;
        }

        /// <summary>(-sidneySlideTourDump) Everything drawn on the slide, uGUI and UI Toolkit, with its place on screen.</summary>
        void Dump(int i)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas || !canvas.isActiveAndEnabled) continue;
                sb.AppendLine("CANVAS " + canvas.name + " order " + canvas.sortingOrder);
                Walk(canvas.transform, 1, sb);
            }
            foreach (var doc in Object.FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsSortMode.None))
            {
                if (!doc.isActiveAndEnabled || doc.rootVisualElement == null) continue;
                sb.AppendLine("DOC " + doc.name + " order " + doc.sortingOrder);
                Walk(doc.rootVisualElement, 1, sb);
            }
            File.WriteAllText(Path.Combine(folder, "dump-" + (i + 1).ToString("00") + ".txt"), sb.ToString());
        }
        static void Walk(Transform t, int depth, System.Text.StringBuilder sb)
        {
            foreach (Transform c in t)
            {
                if (!c.gameObject.activeInHierarchy) continue;
                var rt = c as RectTransform; string where = "";
                if (rt) { var w = new Vector3[4]; rt.GetWorldCorners(w); where = " [" + (int)w[0].x + "," + (int)w[0].y + " " + (int)(w[2].x - w[0].x) + "x" + (int)(w[2].y - w[0].y) + "]"; }
                var cg = c.GetComponent<CanvasGroup>();
                string kind = c.GetComponent<UnityEngine.UI.Selectable>() ? " BUTTON" : "";
                var text = c.GetComponent<UnityEngine.UI.Text>();
                sb.Append(' ', depth * 2).Append(c.name).Append(kind).Append(where).Append(cg && cg.alpha < .01f ? " (alpha0)" : "")
                    .Append(text ? " \"" + text.text.Replace("\n", " ") + "\"" : "").AppendLine();
                if (depth < 6) Walk(c, depth + 1, sb);
            }
        }
        static void Walk(UnityEngine.UIElements.VisualElement e, int depth, System.Text.StringBuilder sb)
        {
            foreach (var c in e.Children())
            {
                if (c.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None || c.resolvedStyle.visibility == UnityEngine.UIElements.Visibility.Hidden) continue;
                var b = c.worldBound;
                if (b.width < 1 && b.height < 1 && c.childCount == 0) continue;
                string label = c is UnityEngine.UIElements.TextElement te ? " \"" + te.text + "\"" : "";
                sb.Append(' ', depth * 2).Append(c.GetType().Name).Append(" #").Append(c.name).Append(" .").Append(string.Join(".", c.GetClasses()))
                    .Append(" [" + (int)b.x + "," + (int)b.y + " " + (int)b.width + "x" + (int)b.height + "]").Append(label).AppendLine();
                if (depth < 9) Walk(c, depth + 1, sb);
            }
        }

        IEnumerator Run()
        {
            yield return Until(() => SidGame.I && SidPlayer.I && SidUI.RootRT && SidTitleScreen.Current != null && SidTitleScreen.Current.Ready, 60);
            yield return new WaitForSecondsRealtime(2);
            var title = SidTitleScreen.Current;
            Check(title != null && title.Visible("tutorial") && title.TextOf("tutorial") == "Play Tutorial", "Play Tutorial on the title screen");
            bool hadSave = SidSave.HasSave;
            Check(SidSlideTour.Count == 26, "26 slides");
            yield return Shot("00-title");

            // ---- round one: every slide, Previous slide once, then Finish Tutorial
            Check(title != null && title.Press("tutorial"), "press Play Tutorial");
            yield return Until(() => SidSlideTour.Locked && SidSlideTour.Index == 0, 120);
            Check(SidSlideTour.Index == 0, "Play Tutorial opens slide 1");
            if (House != null)
            {
                yield return Until(() => SidSlideTour.Staged, 30);
                Check(SidHousing.I.Mine != null && SidHousing.I.Mine.type.id == House, "the visit is to a " + House + " (" + SidHousing.I.Mine?.type.id + ")");
                foreach (var at in new[] { SidSlideTour.Stop.Avatar, SidSlideTour.Stop.Town, SidSlideTour.Stop.FindHome, SidSlideTour.Stop.Doorstep, SidSlideTour.Stop.Living, SidSlideTour.Stop.Kitchen, SidSlideTour.Stop.Bedroom })
                {
                    SidSlideTour.TestShow(at); yield return null;
                    yield return Slide((int)at);
                }
                Press(SidSlideTour.SkipButton, "Skip Tutorial");
                yield return Back("Skip Tutorial");
                Finish(); yield break;
            }
            for (int i = 0; i < SidSlideTour.Count; i++)
            {
                yield return Slide(i);
                if (finished) yield break;
                if (i < SidSlideTour.Count - 1) Press(SidSlideTour.NextButton, "Continue on slide " + (i + 1));
            }
            int end = SidSlideTour.Count - 1, talk = SidSlideTour.Slides[end - 1].speech.Length;
            Press(SidSlideTour.PreviousButton, "Previous on the last slide");
            yield return Until(() => SidSlideTour.Index == end - 1 && SidSlideTour.Staged, 20);
            Check(SidSlideTour.Index == end - 1 && SidSlideTour.Line == talk - 1, "Previous goes back to the last dialogue of the slide before");
            yield return new WaitForSecondsRealtime(2);
            Press(SidSlideTour.PreviousButton, "Previous again");
            yield return null;
            Check(SidSlideTour.Index == end - 1 && SidSlideTour.Line == talk - 2 && SidSlideTour.Staged, "and then through that slide's dialogues, its place as it is");
            Press(SidSlideTour.NextButton, "Continue"); yield return null;
            Press(SidSlideTour.NextButton, "Continue");
            yield return Until(() => SidSlideTour.Index == end && SidSlideTour.Staged, 20);
            while (SidSlideTour.NextText != "Finish Tutorial" && SidSlideTour.Index == end) { Press(SidSlideTour.NextButton, "Continue"); yield return null; }
            Press(SidSlideTour.NextButton, "Finish Tutorial");
            yield return Back("Finish Tutorial");
            Check(SidSave.HasSave == hadSave && SidVehicle.Driving == null, "nothing was saved and the car was left behind");

            // ---- round two: slide 1 again, then Skip Tutorial from slide 3
            yield return new WaitForSecondsRealtime(1.5f);
            title = SidTitleScreen.Current;
            Check(title != null && title.Press("tutorial"), "press Play Tutorial again");
            yield return Until(() => SidSlideTour.Locked && SidSlideTour.Index == 0 && SidSlideTour.Staged, 120);
            Check(SidSlideTour.Index == 0, "Play Tutorial opens slide 1 every time");
            for (int press = 0; press < 12 && SidSlideTour.Index < 2; press++)
            {
                Press(SidSlideTour.NextButton, "Continue");
                yield return null;
                yield return Until(() => SidSlideTour.Staged, 20);
            }
            Check(SidSlideTour.Index == 2, "on slide 3 again");
            yield return new WaitForSecondsRealtime(1);
            Press(SidSlideTour.SkipButton, "Skip Tutorial on slide 3");
            yield return Back("Skip Tutorial");
            Finish();
        }

        IEnumerator Back(string how)
        {
            yield return Until(() => !SidSlideTour.Locked && SidTitleScreen.Current != null && SidGame.I.Mode == SidGame.GameMode.Menu, 20);
            Check(!SidSlideTour.Locked && !SidSlideTour.Busy && SidTitleScreen.Current != null && SidGame.I.Mode == SidGame.GameMode.Menu && !SidGame.I.Started,
                how + " returns straight to the title screen");
            yield return Until(() => SidTitleScreen.Current != null && SidTitleScreen.Current.FocusedName == "tutorial", 6);
            Check(SidTitleScreen.Current != null && SidTitleScreen.Current.FocusedName == "tutorial", how + ": Play Tutorial has the keyboard on the title screen");
            Check(!SidCustomizer.IsOpen && !SidMapScreen.IsOpen && !SidPhone.IsOpen && !SidChoreBoard.IsOpen && !SidCoffeeBar.IsOpen && !SidHouseCatalogue.PreviewCard && SidFixedRoomView.Aside == 0 && !SidTownOverview.Active && !SidPlayer.I.frozen,
                how + ": nothing of the tutorial is left open");
            string own = House != null ? SidAppearance.Of(ChosenCharacter).Key : SidLooks.DefaultModel;
            Check(SidPlayer.I.ModelId == own && SidSave.Settings.modelId == own, how + ": the player's own look is back, and nothing else was saved (" + SidPlayer.I.ModelId + ", " + SidSave.Settings.modelId + ")");
            yield return Shot("back-" + how.Replace(' ', '-').ToLowerInvariant(), 1f);
        }
    }
}
