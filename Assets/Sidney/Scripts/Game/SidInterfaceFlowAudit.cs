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
    /// <summary>Opt-in player acceptance checks; never runs against a player's normal save.</summary>
    public sealed class SidInterfaceFlowAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        SidGame Game => SidGame.I;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyInterfaceFlowAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Interface flow acceptance audit").AddComponent<SidInterfaceFlowAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyInterfaceFlowAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log; StartCoroutine(Run());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        { if (type == LogType.Error || type == LogType.Exception) { errors++; lines.Add("ERROR " + message); Flush(); Application.Quit(1); } }
        void Flush() => File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines);
        void Check(bool ok, string label)
        { lines.Add((ok ? "PASS " : "FAIL ") + Screen.width + "x" + Screen.height + " " + label); if (!ok) failures++; Flush(); }
        bool Visible(GameObject go) => go && go.activeInHierarchy && go.GetComponentsInParent<CanvasGroup>().All(g => g.alpha > .01f);
        GameObject Surface(string name) => SidUI.RootRT.Cast<Transform>().Select(t => t.gameObject).LastOrDefault(g => g.name == name && Visible(g));
        Button Find(string label) => SidUI.RootRT.GetComponentsInChildren<Button>().First(b => Visible(b.gameObject) &&
            (b.name == "Button " + label || b.GetComponentsInChildren<Text>().Any(t => t.text == label)));
        bool TextVisible(string value) => SidUI.RootRT.GetComponentsInChildren<Text>().Any(t => Visible(t.gameObject) && t.text == value);
        void CheckMap(string context)
        {
            Canvas.ForceUpdateCanvases();
            Check(Game.Mode == SidGame.GameMode.Phone && Surface("Phone"), context + ": phone owns mode");
            Check(!Surface("Main menu") && !Surface("Modal Paused") && !TextVisible("Make yourself at home"), context + ": no title, pause or actions behind map");
            Check(SidUI.RootRT.GetComponentsInChildren<SidMapView>().Count(m => Visible(m.gameObject)) == 1, context + ": exactly one visible map");
            var body = (RectTransform)Surface("Phone").transform.Find("Body"); var points = new Vector3[4]; body.GetWorldCorners(points);
            Check(points.All(p => p.x >= -1 && p.x <= Screen.width + 1 && p.y >= -1 && p.y <= Screen.height + 1), context + ": map fits screen");
        }
        // Unity excludes newly created graphics from raycasts until the canvas has rendered them.
        void CheckMapInput(string context)
        {
            var button = Find("Whole town"); var results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = ((RectTransform)button.transform).TransformPoint(((RectTransform)button.transform).rect.center) }, results);
            bool receives = results.Count > 0 && results[0].gameObject.transform.IsChildOf(button.transform);
            Check(receives, context + ": map receives pointer input");
            if (!receives) { lines.Add("RAYCAST " + string.Join(", ", results.Take(5).Select(r => r.gameObject.name + " under " + r.gameObject.transform.parent.name))); Flush(); }
        }
        IEnumerator Shot(string name)
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                yield return new WaitForSecondsRealtime(.4f); yield return new WaitForEndOfFrame();
                var image = ScreenCapture.CaptureScreenshotAsTexture(); bool visible = false;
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
            Check(false, "rendered capture: " + name);
        }
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            foreach (var resolution in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(1024, 768) })
            {
                Screen.SetResolution(resolution.x, resolution.y, false); yield return new WaitForSecondsRealtime(1);
                SidPhone.Open("map");
                Check(!SidPhone.IsOpen && Game.Mode == SidGame.GameMode.Menu, "map cannot open over title before a game starts");
                SidTitleScreen.Current.Press("settings");          // the title's buttons are UI Toolkit
                Check(Surface("Modal Settings") && !Surface("Main menu"), "title settings exclusively visible");
                SidMenu.Back(); Check(Surface("Main menu") && !Surface("Modal Settings"), "settings closes synchronously back to title");
                SidOnline.ShowPlay();
                Check(Game.Mode == SidGame.GameMode.Window && !Surface("Main menu"), "Play Together hides title and owns input");
                yield return new WaitForSecondsRealtime(2.5f);
                Check(SidPlayTogetherScreen.Current && !SidPlayTogetherScreen.Current.Has("join-code"), "Play Together asks for no code or address");
                yield return Shot("online-lobby");
                SidWindows.CloseTop(); Check(Game.Mode == SidGame.GameMode.Menu && Surface("Main menu"), "Play Together returns to title");
                SidNet.ShowLobby(); Find("Close").onClick.Invoke();
                Check(Game.Mode == SidGame.GameMode.Menu && !SidWindows.HasOpen, "classic lobby cross restores title mode");
                // Play Together's towns need Unity's online services; a same-network town (still there for tests) starts this offline
                SidOnline.ShowPlay(); SidOnline.TestHostLan(SidOnline.DefaultPort, "127.0.0.1");
                yield return new WaitForSecondsRealtime(4);
                Check(Game.Started && Game.Mode == SidGame.GameMode.Play && !Surface("Main menu"), "game begins without menu remnants");
                Check(SidOnline.InSession && !SidWindows.HasOpen, "hosting from title enters town without leaving session or retaining lobby");
                SidPhone.Open("actions"); Check(TextVisible("Make yourself at home"), "actions opens normally");
                Find("Map").onClick.Invoke(); CheckMap("Actions to map, same frame");
                for (int i = 0; i < 12; i++) { Find("Actions").onClick.Invoke(); Find("Map").onClick.Invoke(); }
                CheckMap("Repeated rapid tab changes");
                yield return Shot("map-after-actions");
                CheckMapInput("Rendered map after actions");
                var position = SidPlayer.I.transform.position;
                yield return new WaitForSecondsRealtime(.2f);
                Check(Game.ClockShouldRun && Vector3.Distance(position, SidPlayer.I.transform.position) < .2f, "map keeps world clock running and stops player movement");
                SidWindows.Controls();
                Check(SidPhone.IsOpen && !Surface("Phone") && Game.Mode == SidGame.GameMode.Window, "controls suspends phone without discarding it");
                var controls = Surface("Modal Controls");
                SidWindows.Letter("Acceptance letter", "Test only", "Audit", null);
                Check(!Visible(controls) && Surface("Letter"), "nested window exclusively visible");
                yield return Shot("nested-window");
                SidWindows.CloseTop(); Check(Visible(controls) && !Surface("Letter"), "closing top window immediately restores previous window");
                SidWindows.CloseTop(); CheckMap("Modal back to map");
                yield return new WaitForEndOfFrame(); CheckMapInput("Rendered map after modal");
                // External UI callers may switch mode before registering their root.
                Game.SetMode(SidGame.GameMode.Window);
                SidUI.Modal("External acceptance", out var external, onClose: SidWindows.CloseTop); SidWindows.Track(external);
                SidPhone.Open("actions"); Check(!Surface("Phone"), "phone shortcuts cannot replace modal input");
                SidWindows.CloseTop(); CheckMap("External modal back to map");
                yield return new WaitForEndOfFrame(); CheckMapInput("Rendered map after external modal");
                Check(SidOnline.InSession, "map and modal transitions preserve online session");
                SidPhone.Close(); Check(!Surface("Phone") && !SidPhone.IsOpen && Game.Mode == SidGame.GameMode.Play, "phone closes synchronously");
                yield return null;
                Check(Game.CanUseGameplayInput && Cursor.lockState == CursorLockMode.Locked && Time.timeScale == 1, "gameplay input and cursor restored");
                SidMenu.ShowPause(); SidMenu.ShowPause(); SidPhone.Open("map");
                Check(Game.Mode == SidGame.GameMode.Paused && !SidPhone.IsOpen && SidUI.RootRT.Cast<Transform>().Count(t => t.name == "Modal Paused" && Visible(t.gameObject)) == 1, "pause cannot duplicate or be covered by map shortcut");
                SidPauseScreen.Press("settings");
                Check(Surface("Modal Settings") && !Surface("Modal Paused"), "pause settings exclusively visible");
                yield return Shot("pause-settings");
                SidMenu.Back(); Check(Surface("Modal Paused") && Time.timeScale == 0, "settings returns to pause without unpausing");
                SidWindows.Controls(); Check(!Surface("Modal Paused"), "controls hides underlying pause");
                SidWindows.CloseTop(); Check(Game.Mode == SidGame.GameMode.Paused && Surface("Modal Paused") && Time.timeScale == 0, "controls returns to paused state");
                SidMenu.HidePause();
                yield return null;
                SidPhone.Open("actions"); Find("Change look").onClick.Invoke();
                Check(SidCustomizer.IsOpen && !SidPhone.IsOpen && Game.Mode == SidGame.GameMode.Window, "actions outfit opens the closet");
                SidWindows.CloseTop(); yield return null;
                Check(!SidCustomizer.IsOpen && Game.Mode == SidGame.GameMode.Play, "closing the closet restores gameplay");
                var npc = SidNPC.All.FirstOrDefault(n => n && !n.atHome);
                if (npc)
                {
                    SidDialogue.Open(npc); SidPhone.Open("map");
                    Check(SidDialogue.IsOpen && !SidPhone.IsOpen, "map cannot replace an active conversation");
                    Game.SetMode(SidGame.GameMode.Play); Check(!SidDialogue.IsOpen, "mode departure removes stale conversation");
                    SidWindows.Controls(); SidDialogue.Open(npc);
                    Check(!SidWindows.HasOpen && !Surface("Modal Controls") && SidDialogue.IsOpen, "conversation takeover removes obsolete modal");
                    SidDialogue.Close();
                }
                SidPhone.Open("map"); Game.SetMode(SidGame.GameMode.Cutscene);
                Check(!SidPhone.IsOpen && !Surface("Phone"), "cutscene takeover removes map immediately");
                Game.SetMode(SidGame.GameMode.Play); SidPhone.Open("map"); SidWindows.Controls();
                Game.QuitToMenu();
                Check(!SidPhone.IsOpen && !SidWindows.HasOpen && !Game.Started && Surface("Main menu") && Time.timeScale == 1, "return to title removes map and modal without restoring obsolete mode");
                Check(!SidOnline.InSession, "returning to title still leaves online session");
                yield return Shot("clean-title");
                Game.Continue(); yield return new WaitForSecondsRealtime(4);
                SidPhone.Open("map"); CheckMap("Continue after return to title");
                yield return Shot("map-after-continue");
                CheckMapInput("Rendered map after continue");
                yield return null;
                Check(SidWindows.Escape() && !SidPhone.IsOpen && Game.Mode == SidGame.GameMode.Play, "Escape closes map in one step");
                yield return null;
                SidMenu.ShowPause(); Game.QuitToMenu();
                Check(Game.Mode == SidGame.GameMode.Menu && Time.timeScale == 1 && !Surface("Modal Paused"), "title transition from pause cannot leave game frozen");
            }
            Check(errors == 0, "zero runtime errors"); lines.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures); Flush();
            Application.Quit(failures == 0 ? 0 : 1);
        }
    }
}
