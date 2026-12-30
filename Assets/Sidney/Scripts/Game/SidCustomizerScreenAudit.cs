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
    /// each of the six tabs at 1920 x 1080 for Tools/compare_character.py; it checks where the panel, the tabs, the tiles and the
    /// buttons sit against the frames, the tabs and the keys, that every choice is worn at once and saved only by Done (a failed save
    /// included), and the closet: the same screen, Undo changes, leaving without Done, and Done.  It also checks that the dressing
    /// room is the game's own sharp picture, and that the tiles of every tab stand in straight rows and columns at the window's own
    /// size and at seven others.  With -sidneyOnlineHostLan it does all of that while hosting a town (the multiplayer game) instead of
    /// starting a solo one.  Writes checks.txt and the PNGs.</summary>
    public sealed class SidCustomizerScreenAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        RenderTexture mainRt;
        Texture2D lastShot;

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
            if (lastShot) Destroy(lastShot);
            lastShot = tex;
        }

        /// <summary>How much fine detail a part of the last picture has: the mean step in brightness from one pixel to the next
        /// (0-255).  The sharp dressing room measures about 2.1 left of the character and 1.0 right of it; out of focus, 0.3 and 0.1.</summary>
        float Detail(int x0, int y0, int x1, int y1)
        {
            if (!lastShot) return -1;
            double sum = 0; int n = 0;
            for (int y = y0; y < y1; y += 2)
                for (int x = x0; x < x1; x++)
                {
                    var a = lastShot.GetPixel(x, lastShot.height - 1 - y); var b = lastShot.GetPixel(x + 1, lastShot.height - 1 - y);
                    sum += Mathf.Abs((a.r - b.r) * 0.299f + (a.g - b.g) * 0.587f + (a.b - b.b) * 0.114f); n++;
                }
            return n == 0 ? -1 : (float)(sum / n * 255.0);
        }

        /// <summary>Do the tiles of the open tab stand in straight rows and columns: <paramref name="columns"/> to a row, all the same
        /// size, each under the one above it, the same distance apart?  (Within a screen pixel: positions are set on whole pixels.)</summary>
        bool GridAligned(int columns, out string what)
        {
            var grid = S ? S.Element("cc-grid") : null;
            var tiles = grid != null ? grid.Query<Button>().ToList() : new List<Button>();
            what = tiles.Count + " tiles";
            if (tiles.Count == 0) return false;
            var whole = S.Root.worldBound;
            float pixel = whole.height > 1 ? whole.height / (mainRt ? mainRt.height : Screen.height) : 1;      // one screen pixel, in panel units
            float tol = Mathf.Max(0.75f, pixel * 1.1f);
            var first = tiles[0].worldBound;
            int inFirstRow = tiles.Count(t => Mathf.Abs(t.worldBound.yMin - first.yMin) <= tol);
            if (inFirstRow != Mathf.Min(columns, tiles.Count)) { what = inFirstRow + " tiles in the first row, not " + Mathf.Min(columns, tiles.Count); return false; }
            float stepX = tiles.Count > 1 ? tiles[1].worldBound.xMin - first.xMin : 0, stepY = tiles.Count > columns ? tiles[columns].worldBound.yMin - first.yMin : 0;
            for (int i = 0; i < tiles.Count; i++)
            {
                var r = tiles[i].worldBound; int col = i % columns, line = i / columns;
                bool ok = Mathf.Abs(r.xMin - (first.xMin + col * stepX)) <= tol * 2 && Mathf.Abs(r.xMin - tiles[col].worldBound.xMin) <= tol
                    && Mathf.Abs(r.yMin - (first.yMin + line * stepY)) <= tol * 2 && Mathf.Abs(r.yMin - tiles[i - col].worldBound.yMin) <= tol
                    && Mathf.Abs(r.width - first.width) <= tol && Mathf.Abs(r.height - first.height) <= tol;
                if (!ok) { what = "tile " + i + " (" + tiles[i].name + ") is at " + F(r) + "; the first is at " + F(first) + ", steps " + stepX.ToString("0.#") + " and " + stepY.ToString("0.#"); return false; }
            }
            if (first.xMin < whole.xMin || tiles[Mathf.Min(columns, tiles.Count) - 1].worldBound.xMax > S.Element("cc-panel-face").worldBound.xMax) { what = "the row leaves the panel"; return false; }
            what = tiles.Count + " tiles, " + columns + " to a row, " + first.width.ToString("0.#") + " x " + first.height.ToString("0.#") + ", " + stepX.ToString("0.#") + " and " + stepY.ToString("0.#") + " apart";
            return true;
        }
        /// <summary>Open each colour tab the character has and check its tiles; then the characters.</summary>
        IEnumerator CheckGrids(string label, bool characters)
        {
            foreach (var t in new[] { SidCustomizer.Tab.Outfit, SidCustomizer.Tab.Hair, SidCustomizer.Tab.Beard, SidCustomizer.Tab.Eyes, SidCustomizer.Tab.Skin })
            {
                if (!SidCustomizer.HasTab(t)) continue;
                SidCustomizer.TestTab(t); yield return null; yield return null;
                if (SidCustomizer.TileCount == 0) continue;                 // (a part this character has no map for)
                bool ok = GridAligned(t == SidCustomizer.Tab.Outfit ? Mathf.Clamp(SidCustomizer.TileCount, 3, 5) : 5, out var what);
                Check(ok, label + ": the " + t + " tiles are in line (" + what + ")");
            }
            if (!characters) yield break;
            SidCustomizer.TestTab(SidCustomizer.Tab.Character); yield return null; yield return null;
            int columns = Mathf.Clamp(SidCustomizer.TileCount, 4, 5);
            bool cards = GridAligned(columns, out var which);
            Check(cards, label + ": the character cards are in line (" + which + ")");
        }

        // ------------------------------------------------------------ run
        IEnumerator Run()
        {
            yield return Wait(5f);
            Info("window " + Screen.width + "x" + Screen.height + ", graphics " + SystemInfo.graphicsDeviceType);
            Check(SidAvatarCatalog.Ready, "the character catalog is installed");
            if (!SidAvatarCatalog.Ready || !Game) yield break;
            var cast = SidAvatarCatalog.Characters; var first = cast[0];
            // the multiplayer game: the town this copy hosts (SidOnline starts it from -sidneyOnlineHostLan); otherwise a solo one
            bool online = Environment.GetCommandLineArgs().Contains("-sidneyOnlineHostLan");
            if (!online) Game.NewGame("Look check", new SidLook());
            yield return Until(() => Game.Started, online ? 240 : 120);
            if (online) Check(Game.Started && SidOnline.InSession, "multiplayer: this copy is hosting a town");
            else Check(Game.Started && !SidOnline.InSession, "single player: a solo game");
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
            // ---- at the window's own size, as a player has it: every tab's tiles in straight rows and columns
            yield return Wait(1f);
            yield return CheckGrids("window " + Screen.width + "x" + Screen.height, true);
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
            // ---- the dressing room: the game's own picture, sharp, where the design has it
            var room = S.Element("cc-bg");
            var picture = room != null ? room.resolvedStyle.backgroundImage.texture : null;
            Check(picture && picture.name == "background_costumization", "the dressing room is the game's own picture (" + (picture ? picture.name + " " + picture.width + "x" + picture.height : "none") + ")");
            Expect("cc-bg", "the dressing room", -388, 0, 1920, 1080.6f, 2f);
            if (CanRender && lastShot)
            {
                float left = Detail(10, 180, 290, 960), right = Detail(740, 60, 930, 960);
                Check(left > 1.2f && right > 0.5f, "the dressing room is sharp either side of the character (detail " + left.ToString("0.00") + " left, " + right.ToString("0.00") + " right; out of focus it was 0.30 and 0.07)");
            }
            Check(Shown("cc-info") && (S.Element("cc-info-text") as Label).text.Contains(first.name), "the note under the characters names the chosen one");
            Expect("cc-panel-face", "the panel", 951.5f, 39.5f, 929, 1001);
            Expect("cc-look-face", "the \"Your look\" card", 39.5f, 39.5f, 240, 105, 3f);
            Check((S.Element("cc-look-name") as Label).text == first.name, "\"Your look\" names the character (" + (S.Element("cc-look-name") as Label).text + ")");
            // SH-079: no key caps on the screen (Q / E beside the tabs, A / D on the turn buttons); the keys still work
            Check(S.Element("cc-key-prev") == null && S.Element("cc-key-next") == null && S.Root.Query<Label>().ToList().All(l => !new[] { "Q", "E", "A", "D" }.Contains(l.text)),
                "no keyboard keys are drawn on the screen");
            if (first.hasBeard)
            {
                // (six tabs across the panel's 860 px, 7 apart)
                Expect("cc-tab-character", "the Character tab", 986, 74, 137.5f, 88);
                Expect("cc-tab-outfit", "the Outfit tab", 1130.5f, 74, 137.5f, 88);
                Expect("cc-tab-hair", "the Hair tab", 1275, 74, 137.5f, 88);
                Expect("cc-tab-skin", "the Skin tab", 1708.5f, 74, 137.5f, 88);
            }
            Expect("cc-turn-left", "Turn left", 357.5f, 988, 126, 48, 4f);
            Expect("cc-turn-right", "Turn right", 499.5f, 988, 142, 48, 4f);
            Expect("cc-undo", "Undo changes", 1473.5f, 948.5f, 222, 52);
            Expect("cc-done", "Done", 1710.5f, 948.5f, 135, 52, 4f);
            float card = cast.Count <= 4 ? 202.25f : 158.4f;
            Expect("cc-choice-" + first.id, "the first character card", 986, 292.5f, card, 365);
            var infoBox = S.Element("cc-info").worldBound; float infoY = 295.5f + 383 * Mathf.Ceil(SidCustomizer.TileCount / (float)Mathf.Clamp(SidCustomizer.TileCount, 4, 5));
            Check(Mathf.Abs(infoBox.xMin - 986) <= 1.5f && Mathf.Abs(infoBox.yMin - infoY) <= 2f && Mathf.Abs(infoBox.width - 860) <= 1.5f, "the note sits under the cards (" + F(infoBox) + " vs 986," + infoY + " 860x88)");
            Check(!Shown("cc-look-so-far") && S.Root.Query<Label>().ToList().All(l => !(l.text ?? "").Contains("look so far")), "there is no \"Your look so far\" section");

            yield return Outfits(cast);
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
            yield return CheckGrids("1920x1080", true);
            SidCustomizer.TestTab(SidCustomizer.Tab.Skin);

            // ---- Q and E walk the tabs and stop at the ends
            SidCustomizer.TestStepTab(1); Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Skin, "E on the last tab stays there");
            SidCustomizer.TestStepTab(-1); Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Eyes, "Q: the tab before");
            for (int i = 0; i < 7; i++) SidCustomizer.TestStepTab(-1);
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Character, "Q all the way: Character, and it stays there");
            SidCustomizer.TestStepTab(1); Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Outfit, "E: Outfit");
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
                yield return CheckGrids("1920x1080, " + cast[1].id, false);
                SidCustomizer.TestTab(SidCustomizer.Tab.Character);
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
            var worn = SidAvatarCatalog.Outfits(first.id).Last();
            SidCustomizer.TestTab(SidCustomizer.Tab.Outfit); Check(SidCustomizer.TestChoose(worn.id), "choose the outfit to start in (" + worn.outfit + ")"); yield return Wait(0.6f);
            var mine = A(SidCustomizer.Showing);
            Check(mine.character == worn.id && mine.hair == "ginger" && mine.eyes == "blue", "it is worn in the chosen colours (" + mine + ")");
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
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Outfit && SidCustomizer.SelectedTile == worn.id, "it opens on the worn character's outfits, the worn one marked (" + SidCustomizer.SelectedTile + ")");
            yield return Target(1920, 1080);
            yield return Shot("closet");
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair);
            Check(SidCustomizer.SelectedTile == "ginger", "its Hair tab marks the worn colour");
            Check(SidCustomizer.TestChoose("silver") && A(Player.ModelId).hair == "silver", "a colour from the closet is worn at once");
            Check(SavedModel() == mine.Key, "but it is not saved");
            SidCustomizer.TestUndo(); yield return Wait(0.4f);
            Check(Player.ModelId == mine.Key && !SidCustomizer.CanUndo, "Undo changes goes back to the look worn on opening");
            SidCustomizer.TestTab(SidCustomizer.Tab.Outfit); SidCustomizer.TestChoose(first.id); yield return Wait(0.6f);
            Check(A(Player.ModelId).character == first.id && SavedModel() == mine.Key, "another outfit from the closet is worn at once, and not saved");
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); SidCustomizer.TestChoose("pink"); yield return Wait(0.3f);
            SidWindows.Escape(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 10); yield return Wait(0.4f);
            Check(!SidCustomizer.IsOpen && Playing, "Esc closes the closet and play resumes");
            Check(Player.ModelId == mine.Key && SavedModel() == mine.Key, "leaving without Done keeps the look you came in (" + Player.ModelId + ")");
            SidWindows.Wardrobe(); yield return Until(() => S != null && S.Ready, 10); yield return Wait(0.6f);
            if (S == null) { Check(false, "the closet opens again"); yield break; }
            SidCustomizer.TestTab(SidCustomizer.Tab.Outfit); SidCustomizer.TestChoose(SidAvatarCatalog.Outfits(first.id)[1].id);
            SidCustomizer.TestTab(SidCustomizer.Tab.Skin); SidCustomizer.TestChoose("deep");
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); SidCustomizer.TestChoose("pink");
            var changed = A(SidCustomizer.Showing);

            // ---- other window shapes: the design is whole, the panel on the right, the character clear of it
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1024, 768), new Vector2Int(1366, 768), new Vector2Int(1600, 900), new Vector2Int(1917, 992), new Vector2Int(2560, 1080), new Vector2Int(1920, 1200) })
            {
                if (!CanRender) break;
                yield return Target(size.x, size.y);
                string label = size.x + "x" + size.y;
                var whole = S.Root.worldBound; var panel = S.Element("cc-panel-face").worldBound; var pv = S.Element("cc-preview").worldBound; var sc = S.Element("cc-scene").worldBound;
                Check(panel.xMin >= 0 && panel.xMax <= whole.width + 0.5f && panel.yMin >= 0 && panel.yMax <= whole.height + 0.5f && Mathf.Abs(whole.width - panel.xMax - 39.5f) <= 1.5f,
                    label + ": the panel is whole, 39.5 from the right (" + F(panel) + " in " + whole.width.ToString("0") + "x" + whole.height.ToString("0") + ")");
                Check(sc.xMin <= 0.5f && sc.yMin <= 0.5f && sc.xMax >= whole.width - 0.5f && sc.yMax >= whole.height - 0.5f, label + ": the dressing room covers the screen (" + F(sc) + ")");
                Check(pv.center.x < panel.xMin, label + ": the character stands left of the panel (" + pv.center.x.ToString("0") + " < " + panel.xMin.ToString("0") + ")");
                yield return CheckGrids(label, true);
                SidCustomizer.TestTab(SidCustomizer.Tab.Hair);
                yield return Shot("closet-" + label);
            }
            yield return Target(1920, 1080);

            SidCustomizer.TestConfirm(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 10); yield return Wait(0.6f);
            Check(!SidCustomizer.IsOpen && Playing, "Done closes the closet");
            Check(Player.ModelId == changed.Key && SavedModel() == changed.Key, "and saves its choice: worn and on disk (" + Player.ModelId + ")");
            Info("errors logged: " + errors);
        }

        /// <summary>Every character's outfits: listed by name with a picture, each worn at once on the preview and the player in the chosen
        /// colours, the character still the same one; and a character looked at again comes back in the outfit it had.</summary>
        IEnumerator Outfits(List<SidAvatarCatalog.CharacterEntry> cast)
        {
            string start = SidCustomizer.Showing; var look = A(start);
            foreach (var c in cast)
            {
                SidCustomizer.TestTab(SidCustomizer.Tab.Character); SidCustomizer.TestChoose(c.id); yield return null;
                var outfits = SidAvatarCatalog.Outfits(c.id);
                Check(outfits.Count == 3 && outfits[0] == c && outfits.Select(o => o.outfit).Distinct().Count() == 3 && outfits.All(o => !string.IsNullOrEmpty(o.outfit)),
                    c.name + " has three outfits (" + string.Join(", ", outfits.Select(o => o.outfit)) + ")");
                SidCustomizer.TestTab(SidCustomizer.Tab.Outfit);
                Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Outfit && SidCustomizer.TileCount == outfits.Count && outfits.All(o => SidCustomizer.HasTile(o.id)) && SidCustomizer.SelectedTile == c.id,
                    c.name + ": the Outfit tab lists them, the worn one marked");
                foreach (var o in Enumerable.Reverse(outfits))
                {
                    Check(o.thumb != null && Resources.Load<Texture2D>(o.thumb), o.outfit + " has a picture");
                    bool chosen = SidCustomizer.TestChoose(o.id); yield return Wait(0.3f);
                    var now = A(SidCustomizer.Showing); var body = Player.body;
                    Check(chosen && now.character == o.id && SidCustomizer.SelectedTile == o.id && SidCustomizer.PreviewShowing == now.Key && Player.ModelId == now.Key && body && body.animator && body.animator.isHuman,
                        c.name + " wears " + o.outfit + " on the preview and in the game (" + SidCustomizer.StatusText + ")");
                    Check(now.hair == look.hair && now.beard == look.beard && now.skin == look.skin && now.eyes == look.eyes && (S.Element("cc-look-name") as Label).text == c.name, "...in the chosen colours, still " + c.name);
                    Check(Shown("cc-tab-skin") == o.hasSkin && SidCustomizer.HasTab(SidCustomizer.Tab.Skin) == o.hasSkin && Shown("cc-tab-hair") == o.hasHair && Shown("cc-tab-eyes") == o.hasIris && Shown("cc-tab-beard") == o.hasBeard,
                        "...with a tab for each part that can be changed, and no other (skin " + (o.hasSkin ? "yes" : "no") + ", beard " + (o.hasBeard ? "yes" : "no") + ")");
                    yield return Shot("outfit-" + o.id);
                }
                SidCustomizer.TestChoose(outfits[1].id);
                SidCustomizer.TestTab(SidCustomizer.Tab.Character);
                Check(SidCustomizer.SelectedTile == c.id, c.name + " is still the marked character in another outfit");
                SidCustomizer.TestChoose(cast[cast[0] == c ? 1 : 0].id); SidCustomizer.TestChoose(c.id);
                Check(A(SidCustomizer.Showing).character == outfits[1].id, c.name + " comes back in the outfit they had");
                SidCustomizer.TestTab(SidCustomizer.Tab.Outfit); SidCustomizer.TestChoose(c.id);
            }
            SidCustomizer.TestTab(SidCustomizer.Tab.Character); SidCustomizer.TestChoose(look.character); yield return Wait(0.4f);
            Check(SidCustomizer.Showing == start, "back to the look before the outfits");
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
