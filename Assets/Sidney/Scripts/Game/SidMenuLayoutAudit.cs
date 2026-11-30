using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in UI acceptance checks; requires its own save and report folder.</summary>
    public sealed class SidMenuLayoutAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyMenuLayoutAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Menu layout acceptance audit").AddComponent<SidMenuLayoutAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyMenuLayoutAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log; StartCoroutine(Run());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        { if (type == LogType.Error || type == LogType.Exception) { errors++; lines.Add("ERROR " + message); Flush(); } }
        void Flush() => File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines);
        void Check(bool ok, string label) { lines.Add((ok ? "PASS " : "FAIL ") + Screen.width + "x" + Screen.height + " " + label); if (!ok) failures++; Flush(); }
        Button Find(string label) => SidUI.RootRT.GetComponentsInChildren<Button>().First(b => b.name == "Button " + label || b.GetComponentsInChildren<Text>().Any(t => t.text == label));
        bool Green(Button b) => b && b.colors.normalColor == SidUI.Sage;
        IEnumerator Shot(string name)
        {
            // Allow window resize, transitions and the graphics queue to settle before reading back.
            for (int attempt = 0; attempt < 8; attempt++)
            {
                yield return new WaitForSecondsRealtime(.4f);
                yield return new WaitForEndOfFrame();
                var image = ScreenCapture.CaptureScreenshotAsTexture();
                bool visible = false;
                for (int y = image.height / 4; y < image.height * 3 / 4 && !visible; y += 32)
                    for (int x = image.width / 4; x < image.width * 3 / 4 && !visible; x += 32)
                    { var c = image.GetPixel(x, y); visible = c.r + c.g + c.b > .3f; }
                if (visible)
                {
                    File.WriteAllBytes(Path.Combine(folder, Screen.width + "x" + Screen.height + "-" + name + ".png"), image.EncodeToPNG());
                    Destroy(image); yield break;
                }
                Destroy(image);
            }
            Check(false, "rendered capture available: " + name);
        }        void CheckRow(Button[] buttons, string label)
        {
            var parent = (RectTransform)buttons[0].transform.parent; var points = new Vector3[4];
            var rects = new List<Rect>();
            foreach (var button in buttons)
            {
                var rt = (RectTransform)button.transform; rt.GetWorldCorners(points);
                var a = parent.InverseTransformPoint(points[0]); var b = parent.InverseTransformPoint(points[2]);
                var rect = Rect.MinMaxRect(a.x, a.y, b.x, b.y); rects.Add(rect);
                Check(rect.xMin >= parent.rect.xMin - .5f && rect.xMax <= parent.rect.xMax + .5f, label + " " + button.name + " stays inside its row");
            }
            Check(rects.Max(r => r.width) - rects.Min(r => r.width) < 1, label + " equal button widths");
            Check(rects.Zip(rects.Skip(1), (a, b) => b.xMin - a.xMax >= 9).All(ok => ok), label + " aligned with consistent gaps");
        }
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            foreach (var resolution in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(1024, 768) })
            {
                Screen.SetResolution(resolution.x, resolution.y, false); yield return new WaitForSecondsRealtime(1);
                if (!SidGame.I.Started)
                {
                    SidTitleScreen.Current.Press("settings"); yield return new WaitForSecondsRealtime(.3f);       // the title's buttons are UI Toolkit
                    Canvas.ForceUpdateCanvases();
                    CheckRow(new[] { Find("Gentle"), Find("Balanced"), Find("Beautiful") }, "Title settings graphics");
                    yield return Shot("title-settings"); SidMenu.Back();
                    SidGame.I.NewGame("UI verification", new SidLook { modelId = SidLooks.DefaultModel });
                    yield return new WaitForSecondsRealtime(4);
                }
                SidRoute.End(); SidPhone.Open("map"); yield return new WaitForSecondsRealtime(.4f);
                var whole = Find("Whole town"); var me = Find("Find me"); var goal = Find("Show goal"); var end = Find("End route");
                Check(!end.interactable && end.colors.disabledColor != SidUI.Sage, "End route disabled without route");
                Check(Green(whole) && !Green(me), "Whole town reflects initial overview");
                me.onClick.Invoke(); yield return new WaitForSecondsRealtime(.15f);
                Check(Green(me) && !Green(whole), "Find me becomes green and clears previous view");
                Check(SidUI.RootRT.GetComponentInChildren<SidMapView>().Zoom >= 2.2f, "Find me still focuses player");
                whole.onClick.Invoke(); yield return new WaitForSecondsRealtime(.15f);
                Check(Green(whole) && !Green(me), "Whole town becomes green when clicked");
                Check(Mathf.Abs(SidUI.RootRT.GetComponentInChildren<SidMapView>().Zoom - 1) < .01f, "Whole town still resets zoom");
                if (goal.interactable) { goal.onClick.Invoke(); Check(Green(goal) && !Green(whole), "Show goal becomes green when clicked"); }
                else Check(goal.colors.disabledColor != SidUI.Sage, "unavailable goal stays disabled");
                SidRoute.Start(SidPlayer.I.transform.position + Vector3.right * 70, "UI test route"); yield return new WaitForSecondsRealtime(.3f);
                Check(end.interactable && Green(end), "End route enabled and green with route");
                var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                end.OnPointerEnter(pointer); end.OnPointerDown(pointer); yield return new WaitForSecondsRealtime(.15f);
                Check(end.colors.highlightedColor == SidUI.Sage && end.colors.pressedColor == SidUI.SageDark, "shared green hover and press feedback");
                yield return Shot("map-active-route");
                end.OnPointerUp(pointer); end.onClick.Invoke(); end.OnPointerExit(pointer); yield return new WaitForSecondsRealtime(.2f);
                Check(!SidRoute.Active && !end.interactable && !Green(end), "End route still cancels route then becomes disabled");
                yield return Shot("map-disabled-route");
                SidPhone.Open("settings"); yield return new WaitForSecondsRealtime(.3f); Canvas.ForceUpdateCanvases();
                var quality = new[] { Find("Gentle"), Find("Balanced"), Find("Beautiful") };
                CheckRow(quality, "Phone settings graphics");
                var sliders = SidUI.RootRT.GetComponentsInChildren<Slider>();
                var positions = sliders.Select(sl => ((RectTransform)sl.transform).position.x).ToArray();
                Check(positions.Take(5).Max() - positions.Take(5).Min() < 1, "sound and mouse slider tracks align");
                CheckRow(new[] { Find("Off"), Find("Turns"), Find("North up") }, "Minimap modes");
                for (int i = 0; i < 3; i++) { quality[i].onClick.Invoke(); Check(SidSave.Settings.quality == i && Green(quality[i]) && quality.Where((b, j) => j != i).All(b => !Green(b)), "quality selection updates settings and colors " + i); }
                yield return Shot("phone-settings"); SidPhone.Close(); yield return null;
                SidMenu.ShowPause(); Find("Settings").onClick.Invoke(); yield return new WaitForSecondsRealtime(.3f); Canvas.ForceUpdateCanvases();
                CheckRow(new[] { Find("Gentle"), Find("Balanced"), Find("Beautiful") }, "Modal settings graphics");
                yield return Shot("modal-settings"); SidMenu.Back(); SidMenu.HidePause();
            }
            Check(errors == 0, "zero runtime errors"); lines.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures); Flush(); Application.Quit(failures == 0 ? 0 : 1);
        }
    }
}


