using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UButton = UnityEngine.UI.Button;

namespace SidneyHarbor.Game
{
    /// <summary>Plays the title screen's Play Tutorial through (SidSlideTour, Docs/SH-072.md) in a test player with its own
    /// save folder: every slide's place and screen, a picture of each, Summer's three buttons, Previous slide, Finish
    /// Tutorial and Skip Tutorial back to the title screen with Play Tutorial focused, and that nothing was saved.
    /// Run with -sidneySlideTourAudit &lt;folder&gt; -sidneySaveDir &lt;folder&gt; (Tools/test_slide_tour.ps1 does it).</summary>
    public sealed class SidSlideTourAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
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

        IEnumerator Slide(int i)
        {
            yield return Until(() => SidSlideTour.Index == i && SidSlideTour.Staged, 25);
            yield return new WaitForSecondsRealtime(i == 16 ? 5f : i == 14 || i == 15 ? 2.2f : 1.6f);
            var s = SidSlideTour.Slides[i];
            string n = "slide " + (i + 1) + " (" + s.title + ")";
            Check(SidSlideTour.Index == i && SidSlideTour.Staged, n + ": on screen");
            Check(SidSlideTour.TitleText == s.title, n + ": title");
            Check(Shown(SidSlideTour.SkipButton), n + ": Skip Tutorial shown");
            Check(Shown(SidSlideTour.PreviousButton) == (i > 0), n + ": Previous slide " + (i > 0 ? "shown" : "hidden"));
            Check(SidSlideTour.NextText == (i == SidSlideTour.Count - 1 ? "Finish Tutorial" : "Continue"), n + ": " + SidSlideTour.NextText);
            if (i > 0)
            {
                var skip = (RectTransform)SidSlideTour.SkipButton.transform; var prev = (RectTransform)SidSlideTour.PreviousButton.transform;
                Check(prev.position.x > skip.position.x, n + ": Previous slide is to the right of Skip Tutorial");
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
            Check(SidSlideTour.Slides[i].pins ? !SidSlideTour.HidesPins && SidSlideTour.PinsSeen() : SidSlideTour.HidesPins && !SidSlideTour.PinsSeen(),
                n + (SidSlideTour.Slides[i].pins ? ": the blue markers show" : ": no blue markers"));
            if (SidSlideTour.Slides[i].pop == SidSlideTour.Pop.Wall)
            {
                var c = new Vector3[4]; SidSlideTour.CardRect.GetWorldCorners(c);
                Check(c[0].y > Screen.height * .43f, n + ": the pop-up is up on the wall, over the counter's things");
            }
            else if (SidSlideTour.Slides[i].pop != SidSlideTour.Pop.Centre && SidSlideTour.Slides[i].pop != SidSlideTour.Pop.Welcome)   // (the welcome keeps the first design, across the middle)
            {
                var c = new Vector3[4]; SidSlideTour.CardRect.GetWorldCorners(c);
                var middle = new Vector2(Screen.width * .5f, Screen.height * .5f);
                Check(!new Rect(c[0].x, c[0].y, c[2].x - c[0].x, c[2].y - c[0].y).Contains(middle) && (SidSlideTour.Slides[i].pop == SidSlideTour.Pop.Column || c[2].y < Screen.height * .62f),
                    n + ": the pop-up keeps clear of the middle of the screen");
                if (i == 14)        // the Map: the pop-up stays low, under its locations and the red you-are-here pin
                    Check(c[2].y < Screen.height * .45f, n + ": the pop-up sits at the bottom, clear of the Map's locations");
            }
            var pl = SidPlayer.I; var room = SidRoom.Current;
            switch (i)
            {
                case 1: Check(SidCustomizer.IsOpen, n + ": the character screen is open"); break;
                case 2: Check(SidTownOverview.Active, n + ": Town view"); break;
                case 3: Check(room && room == SidStore.Get(SidBank.StoreId)?.room, n + ": inside the bank"); break;
                case 4:
                    Check(room && room == SidStore.Get(SidBank.StoreId)?.room && SidCamera.I.mode == SidCamera.CamMode.Shot, n + ": the camera on the bank's ATMs");
                    Check(SidSlideTour.CardRect && Mathf.Abs(SidSlideTour.CardRect.anchorMin.x - .5f) < .01f && SidSlideTour.SummerRect && Mathf.Abs(SidSlideTour.SummerRect.anchorMin.x - .5f) < .01f,
                        n + ": Summer in the middle, in front of the ATMs, the pop-up centred");
                    Check(SidSlideTour.HidesPins && !GameObject.Find("Location pins"), n + ": no blue location pins");
                    Check(AtmsWhole(), n + ": both ATMs whole, above the pop-up");
                    break;
                case 5: Check(room && room == SidStore.Get(SidLibrary.StoreId)?.room, n + ": inside the Library"); break;
                case 6: Check(room && room == SidStore.Get(SidCoffeeShop.StoreId)?.room, n + ": inside Morning Tide Coffee"); break;
                case 7: Check(SidCoffeeBar.IsOpen && SidJobs.Current != SidJob.Cashier, n + ": the coffee bar screen, without a shift"); break;
                case 8: Check(SidTownOverview.Active && SidTownOverview.HomeBoost > 2, n + ": Town view over the house, its pin made big"); break;
                case 9: Check(!pl.InInterior && SidHousing.I && SidHousing.I.Mine?.outside && Vector3.Distance(pl.transform.position, SidHousing.I.Mine.outside.position) < 3, n + ": at the doorstep"); break;
                case 10: case 13: Check(SidHousing.I && SidHousing.I.InsideHouse, n + ": inside the house"); break;
                case 12:
                    Check(SidHousing.I && SidHousing.I.InsideHouse, n + ": inside the house");
                    Check(SidSlideTour.KitchenFacing() > .7f, n + ": the kitchen from the front (facing " + SidSlideTour.KitchenFacing().ToString("0.00") + ")");
                    break;
                case 11: Check(SidChoreBoard.IsOpen, n + ": the Today’s chores board"); break;
                case 14: Check(SidMapScreen.IsOpen, n + ": the Map"); break;
                case 15: Check(SidPhone.IsOpen, n + ": the Phone"); break;
                case 16: Check(pl.InVehicle && SidCarCall.DrivingRoute(SidVehicle.Driving), n + ": driving on its own to Beacon Avenue"); break;
                case 17: Check(SidTownOverview.Active, n + ": Town view, the whole town"); break;
            }
            yield return Shot("slide-" + (i + 1).ToString("00"));
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sidneySlideTourDump") >= 0) Dump(i);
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
            Check(SidSlideTour.Count == 18, "18 slides");
            yield return Shot("00-title");

            // ---- round one: every slide, Previous slide once, then Finish Tutorial
            Check(title != null && title.Press("tutorial"), "press Play Tutorial");
            yield return Until(() => SidSlideTour.Locked && SidSlideTour.Index == 0, 120);
            Check(SidSlideTour.Index == 0, "Play Tutorial opens slide 1");
            for (int i = 0; i < SidSlideTour.Count; i++)
            {
                yield return Slide(i);
                if (finished) yield break;
                if (i < SidSlideTour.Count - 1) Press(SidSlideTour.NextButton, "Continue on slide " + (i + 1));
            }
            Press(SidSlideTour.PreviousButton, "Previous slide on slide 18");
            yield return Until(() => SidSlideTour.Index == 16 && SidSlideTour.Staged, 20);
            Check(SidSlideTour.Index == 16, "Previous slide goes back one slide (18 → 17)");
            yield return new WaitForSecondsRealtime(2);
            Press(SidSlideTour.NextButton, "Continue on slide 17");
            yield return Until(() => SidSlideTour.Index == 17 && SidSlideTour.Staged, 20);
            Press(SidSlideTour.NextButton, "Finish Tutorial");
            yield return Back("Finish Tutorial");
            Check(SidSave.HasSave == hadSave && SidVehicle.Driving == null, "nothing was saved and the car was left behind");

            // ---- round two: slide 1 again, then Skip Tutorial from slide 3
            yield return new WaitForSecondsRealtime(1.5f);
            title = SidTitleScreen.Current;
            Check(title != null && title.Press("tutorial"), "press Play Tutorial again");
            yield return Until(() => SidSlideTour.Locked && SidSlideTour.Index == 0 && SidSlideTour.Staged, 120);
            Check(SidSlideTour.Index == 0, "Play Tutorial opens slide 1 every time");
            Press(SidSlideTour.NextButton, "Continue");
            yield return Until(() => SidSlideTour.Index == 1 && SidSlideTour.Staged, 20);
            Press(SidSlideTour.NextButton, "Continue");
            yield return Until(() => SidSlideTour.Index == 2 && SidSlideTour.Staged, 20);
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
            Check(!SidCustomizer.IsOpen && !SidMapScreen.IsOpen && !SidPhone.IsOpen && !SidChoreBoard.IsOpen && !SidCoffeeBar.IsOpen && !SidTownOverview.Active && !SidPlayer.I.frozen,
                how + ": nothing of the tutorial is left open");
            yield return Shot("back-" + how.Replace(' ', '-').ToLowerInvariant(), 1f);
        }
    }
}
