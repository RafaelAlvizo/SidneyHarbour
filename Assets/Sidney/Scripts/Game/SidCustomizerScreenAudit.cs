using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance audit of the character screen (SH-052, SidCustomizer) in the real game:
    /// -sidneyCustomizerAudit &lt;folder&gt; -sidneySaveDir &lt;dir&gt; -sidneyRequireCharacter (folders without spaces), run in the town scene
    /// (SidTitleScreenRunner.RunInGame, see Docs/CHARACTER_CREATION.md).  It starts a new life, so the screen opens as character
    /// creation, puts on the look the approved design frames show (the first character with black hair and a platinum beard) and draws
    /// each of the five tabs at 1920 x 1080 for Tools/compare_character.py; it checks where the panel, the tabs, the tiles and the
    /// buttons sit against the frames, the tabs and the keys, that every choice is worn at once and saved only by Done (a failed save
    /// included), and the closet: the same screen, Undo changes, leaving without Done, and Done.  Writes checks.txt and the PNGs.</summary>
    public sealed class SidCustomizerScreenAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        RenderTexture mainRt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyCustomizerAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Character screen audit").AddComponent<SidCustomizerScreenAudit>();
        }

        void Awake()
        {
            try { folder = Path.GetFullPath(SidSave.Arg("-sidneyCustomizerAudit")); Directory.CreateDirectory(folder); }
            catch (Exception e) { Debug.LogError("character screen audit: " + e.Message); Application.Quit(2); return; }
            DontDestroyOnLoad(gameObject);
            Application.logMessageReceived += Log; StartCoroutine(Guard());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        {
            if (type == LogType.Error && message.StartsWith("save failed: simulated")) return;         // (the failed save this audit asks for)
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) { errors++; failures++; lines.Add("ERROR " + message + " | " + (trace ?? "").Split('\n').FirstOrDefault()); Flush(); }
            else if (type == LogType.Warning && (message.Contains("UIElements") || message.Contains("UI Toolkit") || message.Contains("USS") || message.Contains("UXML") || message.Contains("theme") || message.Contains("font") || message.Contains("character screen")))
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
                catch (Exception e) { failures++; lines.Add("FAIL the audit threw: " + e); Flush(); Finish(); yield break; }
                if (!more) { stack.Pop(); continue; }
                if (current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return current;
            }
            Finish();
        }

        static SidCustomizer S => SidCustomizer.Current;
        static SidGame Game => SidGame.I;
        static SidPlayer Player => SidPlayer.I;
        static bool CanRender => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
        static bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;
        static IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
        IEnumerator Until(Func<bool> done, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        static SidAppearance A(string key) { SidAppearance.TryParse(key, out var a); return a; }
        static string F(Rect r) => r.xMin.ToString("0.#") + "," + r.yMin.ToString("0.#") + " " + r.width.ToString("0.#") + "x" + r.height.ToString("0.#");
        static string SavedModel() { var s = SidSave.PeekSave(); return s != null && s.look != null ? s.look.modelId : null; }

        void Expect(string name, string what, float x, float y, float w, float h, float tol = 1.5f)
        {
            var e = S ? S.Element(name) : null;
            if (e == null) { Check(false, what + " exists (" + name + ")"); return; }
            var r = e.worldBound;
            bool ok = Mathf.Abs(r.xMin - x) <= tol && Mathf.Abs(r.yMin - y) <= tol && Mathf.Abs(r.width - w) <= tol && Mathf.Abs(r.height - h) <= tol;
            Check(ok, what + " sits where the design has it (" + F(r) + " vs " + x + "," + y + " " + w + "x" + h + ")");
        }
        bool Shown(string name)
        {
            var e = S ? S.Element(name) : null;
            for (var p = e; p != null; p = p.parent) if (p.resolvedStyle.display == DisplayStyle.None) return false;
            return e != null;
        }

        // ------------------------------------------------------------ pictures: the panel drawn into a texture (a screen capture never
        // completes in batch mode), with the preview studio's picture fresh
        IEnumerator Target(int width, int height)
        {
            if (!CanRender) yield break;
            var settings = SidCustomizer.PanelSettingsForAudit;
            var old = mainRt;
            mainRt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "character screen audit " + width + "x" + height };
            settings.targetTexture = mainRt; settings.clearColor = true; settings.colorClearValue = new Color(0.8f, 0.7f, 0.8f, 1);
            if (old) { old.Release(); Destroy(old); }
            yield return null; yield return null; yield return Wait(0.3f);
        }
        IEnumerator Shot(string name)
        {
            if (!CanRender || mainRt == null) yield break;
            yield return Wait(0.45f);
            var stage = S ? S.StageForAudit : null;
            if (stage) stage.GetComponent<Camera>().Render();
            yield return null; yield return null;
            var active = RenderTexture.active; RenderTexture.active = mainRt;
            var tex = new Texture2D(mainRt.width, mainRt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, mainRt.width, mainRt.height), 0, 0); tex.Apply();
            RenderTexture.active = active;
            try { File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG()); } catch (Exception e) { Info("could not save " + name + ": " + e.Message); }
            Destroy(tex);
        }

        // ------------------------------------------------------------ run
        IEnumerator Run()
        {
            yield return Wait(5f);
            Info("window " + Screen.width + "x" + Screen.height + ", graphics " + SystemInfo.graphicsDeviceType);
            Check(SidAvatarCatalog.Ready, "the character catalog is installed");
            if (!SidAvatarCatalog.Ready || !Game) yield break;
            var cast = SidAvatarCatalog.Characters; var first = cast[0];
            Game.NewGame("Look check", new SidLook());
            yield return Until(() => Game.Started, 120);
            yield return Until(() => S != null && S.Ready, 30);
            Check(S != null && S.Ready && SidCustomizer.Creating, "a new life opens the UI Toolkit character screen as creation");
            if (S == null || !S.Ready) yield break;
            Check(Game.Mode == SidGame.GameMode.Window, "it owns input: window mode");
            Check(S.gameObject.name == "Customizer" && S.transform.parent == SidUI.RootRT, "it is the \"Customizer\" window under the interface root");
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Character, "creation opens on the Character tab");
            Check(SidCustomizer.TileCount == cast.Count && cast.All(c => SidCustomizer.HasTile(c.id)), "every playable character has a tile (" + SidCustomizer.TileCount + ")");
            Check(SidCustomizer.SelectedTile == first.id && A(SidCustomizer.Showing).character == first.id, "the first character is chosen to start with");
            Check(!SidCustomizer.CanUndo && !(S.Element("cc-undo")?.enabledSelf ?? true), "nothing to undo yet: Undo changes is switched off");
            Check(!SidAppearance.Created(SidSave.State.look), "nothing is marked created yet");
            yield return Target(1920, 1080);
            yield return Wait(2f);

            // ---- the frames: the first character with black hair and a platinum beard, one picture a tab
            Check(SidCustomizer.TestChoose(first.id), "choose " + first.id);
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair);
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Hair && SidCustomizer.TileCount == SidAppearance.Hairs.Length + 1 && SidCustomizer.SelectedTile == SidAppearance.Natural,
                "Hair lists the original colour and every hair colour, the original marked (" + SidCustomizer.TileCount + ")");
            Check(SidCustomizer.TestChoose("black") && A(SidCustomizer.Showing).hair == "black" && SidCustomizer.SelectedTile == "black", "choose black hair: shown and marked");
            Check(SidCustomizer.PreviewShowing == SidCustomizer.Showing && Player.ModelId == SidCustomizer.Showing, "the preview and the playable character wear it at once");
            Check(SidCustomizer.CanUndo && (S.Element("cc-undo")?.enabledSelf ?? false), "Undo changes is switched on");
            if (first.hasBeard)
            {
                SidCustomizer.TestTab(SidCustomizer.Tab.Beard);
                Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Beard && SidCustomizer.TileCount == SidAppearance.Hairs.Length + 1, "Beard lists the same colours for a character with a beard");
                Check(SidCustomizer.TestChoose("platinum") && A(SidCustomizer.Showing).beard == "platinum" && A(SidCustomizer.Showing).hair == "black", "choose a platinum beard: the hair stays black");
            }
            else Check(!SidCustomizer.HasTab(SidCustomizer.Tab.Beard) && !Shown("cc-tab-beard"), "no Beard tab for a character without a beard");

            SidCustomizer.TestTab(SidCustomizer.Tab.Character); yield return Shot("character");
            Check(Shown("cc-info") && (S.Element("cc-info-text") as Label).text.Contains(first.name), "the note under the characters names the chosen one");
            Expect("cc-panel-face", "the panel", 951.5f, 39.5f, 929, 1001);
            Expect("cc-look-face", "the \"Your look\" card", 39.5f, 39.5f, 240, 105, 3f);
            Check((S.Element("cc-look-name") as Label).text == first.name, "\"Your look\" names the character (" + (S.Element("cc-look-name") as Label).text + ")");
            Expect("cc-key-prev", "the Q key cap", 986, 98, 40, 40);
            Expect("cc-key-next", "the E key cap", 1806, 98, 40, 40);
            if (first.hasBeard)
            {
                Expect("cc-tab-character", "the Character tab", 1042, 74, 144, 88);
                Expect("cc-tab-hair", "the Hair tab", 1193, 74, 144, 88);
                Expect("cc-tab-skin", "the Skin tab", 1646, 74, 144, 88);
            }
            Expect("cc-turn-left", "Turn left", 313, 988, 171, 48, 4f);
            Expect("cc-turn-right", "Turn right", 500, 988, 187, 48, 4f);
            Expect("cc-undo", "Undo changes", 1473.5f, 948.5f, 222, 52);
            Expect("cc-done", "Done", 1710.5f, 948.5f, 135, 52, 4f);
            float card = cast.Count <= 4 ? 202.25f : 158.4f;
            Expect("cc-choice-" + first.id, "the first character card", 986, 292.5f, card, 365);
            var infoBox = S.Element("cc-info").worldBound;
            Check(Mathf.Abs(infoBox.xMin - 986) <= 1.5f && Mathf.Abs(infoBox.yMin - 678.5f) <= 2f && Mathf.Abs(infoBox.width - 860) <= 1.5f, "the note sits under the cards (" + F(infoBox) + " vs 986,678.5 860x88)");
            Check(!Shown("cc-look-so-far") && S.Root.Query<Label>().ToList().All(l => !(l.text ?? "").Contains("look so far")), "there is no \"Your look so far\" section");

            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); yield return Shot("hair");
            Expect("cc-choice-" + SidAppearance.Natural, "the first colour tile", 986, 292.5f, 158.4f, 202);
            Expect("cc-choice-black", "the second colour tile", 1161.4f, 292.5f, 158.4f, 202);
            Check((S.Element("cc-title") as Label).text == "Hair colour", "the tab's name is its title");
            Check(!Shown("cc-info"), "the characters' note is only on the Character tab");
            if (first.hasBeard) { SidCustomizer.TestTab(SidCustomizer.Tab.Beard); yield return Shot("beard"); }
            SidCustomizer.TestTab(SidCustomizer.Tab.Eyes); yield return Shot("eyes");
            Check(SidCustomizer.TileCount == SidAppearance.Eyes.Length + 1 && SidCustomizer.SelectedTile == SidAppearance.Natural, "Eyes lists the original colour and every eye colour (" + SidCustomizer.TileCount + ")");
            SidCustomizer.TestTab(SidCustomizer.Tab.Skin); yield return Shot("skin");
            Check(SidCustomizer.TileCount == SidAppearance.Skins.Length + 1 && SidCustomizer.SelectedTile == SidAppearance.Natural, "Skin lists the original colour and every skin tone (" + SidCustomizer.TileCount + ")");

            // ---- Q and E walk the tabs and stop at the ends
            SidCustomizer.TestStepTab(1); Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Skin, "E on the last tab stays there");
            SidCustomizer.TestStepTab(-1); Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Eyes, "Q: the tab before");
            for (int i = 0; i < 6; i++) SidCustomizer.TestStepTab(-1);
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Character, "Q all the way: Character, and it stays there");
            SidCustomizer.TestStepTab(1); Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Hair, "E: Hair");

            // ---- colours, another character, undo
            SidCustomizer.TestTab(SidCustomizer.Tab.Skin);
            Check(SidCustomizer.TestChoose("tan") && A(SidCustomizer.Showing).skin == "tan", "choose a tan skin");
            SidCustomizer.TestTab(SidCustomizer.Tab.Eyes);
            Check(SidCustomizer.TestChoose("green") && A(SidCustomizer.Showing).eyes == "green" && A(SidCustomizer.Showing).hair == "black", "choose green eyes: the other colours stay");
            if (cast.Count > 1)
            {
                SidCustomizer.TestTab(SidCustomizer.Tab.Character);
                Check(SidCustomizer.TestChoose(cast[1].id), "choose " + cast[1].id); yield return Wait(0.6f);
                var other = A(SidCustomizer.Showing);
                Check(other.character == cast[1].id && other.hair == "black" && other.skin == "tan" && other.eyes == "green", "another character keeps the chosen colours (" + other + ")");
                Check(cast[1].hasBeard || (!SidCustomizer.HasTab(SidCustomizer.Tab.Beard) && !Shown("cc-tab-beard")), "a character without a beard has no Beard tab");
                yield return Shot("second-character");
                SidCustomizer.TestChoose(first.id); yield return Wait(0.6f);
            }
            SidCustomizer.TestUndo(); yield return Wait(0.4f);
            var back = A(SidCustomizer.Showing);
            Check(back.character == first.id && back.hair == SidAppearance.Natural && back.skin == SidAppearance.Natural && back.eyes == SidAppearance.Natural && !SidCustomizer.CanUndo, "Undo changes goes back to how the screen opened (" + back + ")");
            Check(Player.ModelId == SidCustomizer.Showing && SidCustomizer.PreviewShowing == SidCustomizer.Showing, "on the preview and the playable character too");

            // ---- Esc does not abandon a character; a failed save says so; Done saves
            SidWindows.Escape(); yield return null; yield return null;
            Check(SidCustomizer.IsOpen, "Esc does not abandon creation");
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); SidCustomizer.TestChoose("ginger");
            SidCustomizer.TestTab(SidCustomizer.Tab.Eyes); SidCustomizer.TestChoose("blue");
            var mine = A(SidCustomizer.Showing);
            Check(SavedModel() != mine.Key && !SidAppearance.Created(SidSave.State.look), "nothing is saved until Done (on disk: " + (SavedModel() ?? "no save") + ")");
            SidSave.TestFailNextSave = true; SidCustomizer.TestConfirm(); yield return Wait(0.4f);
            Check(SidCustomizer.IsOpen && !SidAppearance.Created(SidSave.State.look), "a failed save keeps creation open and unfinished");
            Check(SidCustomizer.StatusText.Contains("couldn't be saved"), "a failed save says so (" + SidCustomizer.StatusText + ")");
            yield return Shot("save-failed");
            SidCustomizer.TestConfirm(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 10); yield return Wait(0.6f);
            Check(!SidCustomizer.IsOpen && Playing, "Done closes the screen and play begins");
            var saved = SidSave.PeekSave();
            Check(saved != null && saved.look.created && saved.look.modelId == mine.Key, "the character is on disk (" + (saved != null ? saved.look.modelId : "no save") + ")");
            Check(Player.ModelId == mine.Key, "the player wears the character (" + Player.ModelId + ")");

            // ---- the closet: the same screen, on the worn colours; nothing is saved without Done
            SidWindows.Wardrobe(); yield return Until(() => S != null && S.Ready, 10); yield return Wait(0.6f);
            Check(SidCustomizer.IsOpen && !SidCustomizer.Creating && SidCustomizer.Mode == SidCustomizer.Kind.Closet, "the closet opens the same screen");
            if (S == null) yield break;
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Hair && SidCustomizer.SelectedTile == "ginger", "it opens on the worn character's hair colour, the worn one marked");
            yield return Target(1920, 1080);
            yield return Shot("closet");
            Check(SidCustomizer.TestChoose("silver") && A(Player.ModelId).hair == "silver", "a colour from the closet is worn at once");
            Check(SavedModel() == mine.Key, "but it is not saved");
            SidCustomizer.TestUndo(); yield return Wait(0.4f);
            Check(Player.ModelId == mine.Key && !SidCustomizer.CanUndo, "Undo changes goes back to the look worn on opening");
            SidCustomizer.TestChoose("pink"); yield return Wait(0.3f);
            SidWindows.Escape(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 10); yield return Wait(0.4f);
            Check(!SidCustomizer.IsOpen && Playing, "Esc closes the closet and play resumes");
            Check(Player.ModelId == mine.Key && SavedModel() == mine.Key, "leaving without Done keeps the look you came in (" + Player.ModelId + ")");
            SidWindows.Wardrobe(); yield return Until(() => S != null && S.Ready, 10); yield return Wait(0.6f);
            if (S == null) { Check(false, "the closet opens again"); yield break; }
            SidCustomizer.TestTab(SidCustomizer.Tab.Skin); SidCustomizer.TestChoose("deep");
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); SidCustomizer.TestChoose("pink");
            var changed = A(SidCustomizer.Showing);

            // ---- other window shapes: the design is whole, the panel on the right, the character clear of it
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1024, 768), new Vector2Int(1366, 768), new Vector2Int(2560, 1080), new Vector2Int(1920, 1200) })
            {
                if (!CanRender) break;
                yield return Target(size.x, size.y);
                string label = size.x + "x" + size.y;
                var whole = S.Root.worldBound; var panel = S.Element("cc-panel-face").worldBound; var pv = S.Element("cc-preview").worldBound; var sc = S.Element("cc-scene").worldBound;
                Check(panel.xMin >= 0 && panel.xMax <= whole.width + 0.5f && panel.yMin >= 0 && panel.yMax <= whole.height + 0.5f && Mathf.Abs(whole.width - panel.xMax - 39.5f) <= 1.5f,
                    label + ": the panel is whole, 39.5 from the right (" + F(panel) + " in " + whole.width.ToString("0") + "x" + whole.height.ToString("0") + ")");
                Check(sc.xMin <= 0.5f && sc.yMin <= 0.5f && sc.xMax >= whole.width - 0.5f && sc.yMax >= whole.height - 0.5f, label + ": the dressing room covers the screen (" + F(sc) + ")");
                Check(pv.center.x < panel.xMin, label + ": the character stands left of the panel (" + pv.center.x.ToString("0") + " < " + panel.xMin.ToString("0") + ")");
                yield return Shot("closet-" + label);
            }
            yield return Target(1920, 1080);

            SidCustomizer.TestConfirm(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 10); yield return Wait(0.6f);
            Check(!SidCustomizer.IsOpen && Playing, "Done closes the closet");
            Check(Player.ModelId == changed.Key && SavedModel() == changed.Key, "and saves its choice: worn and on disk (" + Player.ModelId + ")");
            Info("errors logged: " + errors);
        }

        void Finish()
        {
            lines.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures); Flush();
            var settings = SidCustomizer.PanelSettingsForAudit; if (settings) settings.targetTexture = null;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
#else
            Application.Quit(failures == 0 ? 0 : 1);
#endif
        }
    }
}
