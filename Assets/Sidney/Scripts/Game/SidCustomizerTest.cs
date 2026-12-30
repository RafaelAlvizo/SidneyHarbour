using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance run for the character screen (its Character tab and its colour tabs), the closet and
    /// appearance sync (Tools/test_customizer_on_d.ps1).  Never touches a player's save: it needs -sidneySaveDir.
    ///   -sidneyCustomizerTest &lt;folder&gt;            one player: the characters, hair / beard / skin / eye colours, save failure,
    ///                                              gameplay, the closet, leaving and coming back, old and damaged saves.
    ///   -sidneyCustomizerNet host|visitor|late      with the usual -sidneyOnlineHostLan / -sidneyOnlineJoinLan flags:
    ///                                              what each player sees the others wearing, live and when joining late.
    /// Results: checks.txt (PASS / FAIL lines) and screenshots in the folder.</summary>
    public sealed class SidCustomizerTest : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder, role; int failures; float t0;
        SidGame Game => SidGame.I; SidPlayer Player => SidPlayer.I;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyCustomizerTest") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Customizer acceptance test").AddComponent<SidCustomizerTest>();
        }

        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyCustomizerTest")); Directory.CreateDirectory(folder);
            role = SidSave.Arg("-sidneyCustomizerNet");
            Application.logMessageReceived += Log; t0 = Time.realtimeSinceStartup;
            StartCoroutine(role == null ? Solo() : Net());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        {
            if (type != LogType.Exception && !(type == LogType.Error && !message.StartsWith("save failed: simulated"))) return;
            lines.Add("ERROR " + message + " | " + (trace ?? "").Split('\n').FirstOrDefault()); failures++; Flush();
        }
        string ChecksFile => Path.Combine(folder, (role ?? "solo") + "-checks.txt");
        void Flush() { try { File.WriteAllLines(ChecksFile, lines); } catch { } }
        void Check(bool ok, string label) { lines.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; Flush(); }
        void Note(string text) { lines.Add("NOTE " + (Time.realtimeSinceStartup - t0).ToString("0.0") + "s " + text); Flush(); }
        IEnumerator Until(Func<bool> done, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;
        /// <summary>A picture of the game with its interface, rendered by the game camera into a texture (the canvas is put
        /// in front of that camera for the moment).  Unlike a screen capture this also works when the window is hidden
        /// behind a locked or sleeping desktop.  <paramref name="front"/>: film the player from the front.</summary>
        IEnumerator Shot(string name, bool front = false)
        {
            if (System.Environment.GetCommandLineArgs().Contains("-sidneyCustomizerSkipShots")) yield break;
            yield return new WaitForSecondsRealtime(.5f);
            var sc = SidCamera.I; var cam = sc ? sc.cam : Camera.main; var canvas = SidUI.RootRT ? SidUI.RootRT.GetComponentInParent<Canvas>() : null;
            if (!cam || !canvas) { Note("no camera for " + name); yield break; }
            yield return new WaitForEndOfFrame();
            // the preview studio films into its own texture; make sure that is fresh even when nothing is being presented
            var studio = FindAnyObjectByType<SidAvatarStage>(); if (studio) studio.GetComponent<Camera>().Render();
            Vector3 camPos = cam.transform.position; Quaternion camRot = cam.transform.rotation; float fov = cam.fieldOfView;
            if (front && Player)
            {
                var p = Player.transform; cam.transform.position = p.position + p.forward * 3.0f + p.right * .8f + Vector3.up * 1.1f;
                cam.transform.LookAt(p.position + Vector3.up * .72f); cam.fieldOfView = 36;
            }
            var rt = RenderTexture.GetTemporary(1600, 900, 24, RenderTextureFormat.ARGB32);
            var mode = canvas.renderMode; var wc = canvas.worldCamera; float plane = canvas.planeDistance; var target = cam.targetTexture;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = cam.nearClipPlane + .05f;
            cam.targetTexture = rt; Canvas.ForceUpdateCanvases(); cam.Render();
            var active = RenderTexture.active; RenderTexture.active = rt;
            var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); image.Apply();
            RenderTexture.active = active; cam.targetTexture = target; cam.transform.SetPositionAndRotation(camPos, camRot); cam.fieldOfView = fov;
            canvas.renderMode = mode; canvas.worldCamera = wc; canvas.planeDistance = plane;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(folder, (role ?? "solo") + "-" + name + ".png"), image.EncodeToPNG()); Destroy(image);
        }
        void Finish() { lines.Add("DONE failures=" + failures); Flush(); Application.Quit(failures > 0 ? 1 : 0); }

        static SidAppearance A(string key) { SidAppearance.TryParse(key, out var a); return a; }

        // ------------------------------------------------------------ one player
        /// <summary>A colour the shader was handed for the worn body (alpha = strength: 0 is the paint as it is).</summary>
        static Color Painted(SidCharacter body, string property)
        {
            var r = body ? body.GetComponentInChildren<SkinnedMeshRenderer>() : null; if (!r) return Color.clear;
            var b = new MaterialPropertyBlock(); r.GetPropertyBlock(b); return b.GetColor(property);
        }
        static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) < .01f && Mathf.Abs(a.g - b.g) < .01f && Mathf.Abs(a.b - b.b) < .01f;

        IEnumerator Solo()
        {
            yield return Wait(2);
            Note("screen " + Screen.width + "x" + Screen.height + ", " + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ")");
            yield return Shot("00-title");
            Check(SidAvatarCatalog.Ready, "the character catalog is installed");
            var cast = SidAvatarCatalog.Characters;
            Check(cast.Count >= 1, "at least one playable character (" + string.Join(", ", cast.Select(c => c.id)) + ")");
            if (!SidAvatarCatalog.Ready) { Finish(); yield break; }
            var first = cast[0];
            Note("no hair colour: " + string.Join(", ", cast.Where(c => !c.hasHair).Select(c => c.id)) + "; no eye colour: " + string.Join(", ", cast.Where(c => !c.hasIris).Select(c => c.id)));
            Check(first.hasHair && first.hasSkin && first.hasIris, first.id + " can change hair, skin and eye colour");

            // 1. a new player joins a town: the character selector
            Check(!SidSave.HasSave, "starts without a save");
            Game.NewGame("Tester", new SidLook());
            yield return Until(() => Game.Started, 60); yield return Wait(2.5f);
            Check(SidCustomizer.IsOpen && SidCustomizer.Creating, "1. a new life opens the character screen");
            Check(Game.Mode == SidGame.GameMode.Window && Cursor.visible && Cursor.lockState == CursorLockMode.None, "it owns input: window mode, cursor free");
            Check(!SidAppearance.Created(SidSave.State.look), "nothing is marked created yet");
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Character, "it opens on the Character tab");
            Check(SidCustomizer.TileCount == cast.Count && cast.All(c => SidCustomizer.HasTile(c.id)), "the selector lists every character (" + SidCustomizer.TileCount + ")");
            yield return Shot("01-select-character");
            Vector3 stood = Player.transform.position;
            SidPlayer.TestInput = new Vector3(0, 0, 1); yield return Wait(1f); SidPlayer.TestInput = Vector3.zero;
            Check((Player.transform.position - stood).magnitude < .05f, "the player cannot walk while choosing");
            SidWindows.Escape(); yield return null; yield return null;
            Check(SidCustomizer.IsOpen, "Esc does not abandon creation");
            Check(SidCustomizer.TestChoose(first.id) && A(SidCustomizer.Showing).character == first.id && SidCustomizer.SelectedTile == first.id, "choose " + first.id + ": shown and marked");
            Check(SidCustomizer.PreviewShowing == SidCustomizer.Showing && Player.ModelId == SidCustomizer.Showing, "the preview and the playable character are that character");

            // 2. the chosen character's colour tabs
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); yield return Wait(.4f);
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Hair, "2. the Hair tab opens on the chosen character");
            Check(SidCustomizer.TileCount == SidAppearance.Hairs.Length + 1 && SidCustomizer.SelectedTile == SidAppearance.Natural, "hair colours are listed, the original one marked (" + SidCustomizer.TileCount + ")");
            Check(Painted(Player.body, "_HairColor").a == 0 && Painted(Player.body, "_SkinColor").a == 0 && Painted(Player.body, "_EyeColor").a == 0, "as chosen, the character is exactly as painted");
            yield return Shot("02-edit-original");
            Check(SidCustomizer.TestChoose("blonde") && A(SidCustomizer.Showing).hair == "blonde", "choose hair blonde");
            var c = Painted(Player.body, "_HairColor");
            Check(c.a == 1 && Same(c, SidAppearance.Hair("blonde").color), "the body's hair takes that colour");
            yield return Wait(.3f); yield return Shot("03-edit-hair");
            if (first.hasBeard)
            {
                Check(A(SidCustomizer.Showing).beard == SidAppearance.Natural && Painted(Player.body, "_BeardColor").a == 0, "the hair colour leaves the beard as it is");
                SidCustomizer.TestTab(SidCustomizer.Tab.Beard);
                Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Beard && SidCustomizer.TileCount == SidAppearance.Hairs.Length + 1, "beard colours are listed for a character with a beard (" + SidCustomizer.TileCount + ")");
                Check(SidCustomizer.TestChoose("ginger") && A(SidCustomizer.Showing).beard == "ginger" && A(SidCustomizer.Showing).hair == "blonde", "choose beard ginger: the hair stays blonde");
                c = Painted(Player.body, "_BeardColor"); Check(c.a == 1 && Same(c, SidAppearance.Beard("ginger").color), "the body's beard takes that colour");
                yield return Wait(.3f); yield return Shot("03b-edit-beard");
            }
            else { SidCustomizer.TestTab(SidCustomizer.Tab.Beard); Check(SidCustomizer.OpenTab != SidCustomizer.Tab.Beard, "no beard tab for a character without a beard"); }
            SidCustomizer.TestTab(SidCustomizer.Tab.Skin);
            Check(SidCustomizer.TileCount == SidAppearance.Skins.Length + 1, "skin colours are listed (" + SidCustomizer.TileCount + ")");
            Check(SidCustomizer.TestChoose("tan") && A(SidCustomizer.Showing).skin == "tan", "choose skin tan");
            c = Painted(Player.body, "_SkinColor"); Check(c.a == 1 && Same(c, SidAppearance.Skin("tan").color), "the body's skin takes that colour");
            yield return Wait(.3f); yield return Shot("04-edit-skin");
            SidCustomizer.TestTab(SidCustomizer.Tab.Eyes);
            Check(SidCustomizer.TileCount == SidAppearance.Eyes.Length + 1, "eye colours are listed (" + SidCustomizer.TileCount + ")");
            Check(SidCustomizer.TestChoose("green") && A(SidCustomizer.Showing).eyes == "green", "choose eyes green");
            c = Painted(Player.body, "_EyeColor"); Check(c.a == 1 && Same(c, SidAppearance.Eye("green").color), "the body's eyes take that colour");
            Check(SidCustomizer.SelectedTile == "green", "the chosen tile shows as selected");
            yield return Wait(.3f); yield return Shot("05-edit-eyes");
            var bodyBefore = Player.body;
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); SidCustomizer.TestChoose("black");          // back to an earlier tab
            var mixed = A(SidCustomizer.Showing);
            Check(mixed.hair == "black" && mixed.skin == "tan" && mixed.eyes == "green" && mixed.character == first.id, "3. going back to an earlier colour changes only that colour (" + mixed + ")");
            Check(Player.body == bodyBefore, "colours change on the same body (no second body)");
            SidCustomizer.TestTab(SidCustomizer.Tab.Skin); SidCustomizer.TestChoose(SidAppearance.Natural);
            Check(A(SidCustomizer.Showing).skin == SidAppearance.Natural && Painted(Player.body, "_SkinColor").a == 0, "\"Original\" puts the painted colour back");
            SidCustomizer.TestChoose("deep"); SidCustomizer.TestTab(SidCustomizer.Tab.Hair); SidCustomizer.TestChoose("pink");
            yield return Wait(.3f); yield return Shot("06-edit-all-three");
            Check(SidCustomizer.PreviewShowing == SidCustomizer.Showing, "the preview shows the chosen character");
            Check(Player.ModelId == SidCustomizer.Showing, "the playable character wears it too");
            // back to the characters and on again: nothing is lost
            SidCustomizer.TestTab(SidCustomizer.Tab.Character); yield return Wait(.3f);
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Character && SidCustomizer.SelectedTile == first.id, "the Character tab comes back with the character still marked");
            if (cast.Count > 1)
            {
                SidCustomizer.TestChoose(cast[1].id); yield return Wait(.6f);
                var other = A(SidCustomizer.Showing);
                Check(other.character == cast[1].id && other.hair == "pink" && other.skin == "deep" && other.eyes == "green", "another character keeps the chosen colours (" + other + ")");
                yield return Shot("06b-second-character");
                SidCustomizer.TestChoose(first.id); yield return Wait(.6f);
            }
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); yield return Wait(.3f);
            var mine = A(SidCustomizer.Showing);
            Check(mine.character == first.id && mine.hair == "pink" && mine.skin == "deep" && mine.eyes == "green", "the colours are still there after visiting the Character tab (" + mine + ")");
            Check(SidSave.PeekSave() == null || SidSave.PeekSave().look == null || SidSave.PeekSave().look.modelId != mine.Key, "nothing is saved until Done");

            // saving fails -> clear feedback, not marked complete
            SidSave.TestFailNextSave = true; SidCustomizer.TestConfirm(); yield return Wait(.3f);
            Check(SidCustomizer.IsOpen && !SidAppearance.Created(SidSave.State.look), "a failed save keeps creation open and unfinished");
            Check(SidCustomizer.StatusText.Contains("couldn't be saved"), "a failed save says so (" + SidCustomizer.StatusText + ")");
            yield return Shot("07-create-save-failed");
            SidCustomizer.TestConfirm(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 5); yield return Wait(.5f);
            Check(!SidCustomizer.IsOpen && Playing, "Done closes the screen and play begins");
            if (Application.isBatchMode) Note("cursor lock cannot be checked in batch mode without a focused game window");
            else Check(Cursor.lockState == CursorLockMode.Locked, "gameplay input is back: cursor locked");
            var saved = SidSave.PeekSave();
            Check(saved != null && saved.look.created && saved.look.modelId == mine.Key, "the character is on disk (" + (saved != null ? saved.look.modelId : "no save") + ")");
            Check(Player.ModelId == mine.Key, "the player wears the character");

            // 5. the character plays
            if (!System.Environment.GetCommandLineArgs().Contains("-sidneyCustomizerSkipGameplay")) yield return Gameplay(first.id, "08-play");

            // 6. the closet
            SidWindows.Wardrobe(); yield return Wait(1f);
            Check(SidCustomizer.IsOpen && !SidCustomizer.Creating && SidCustomizer.Mode == SidCustomizer.Kind.Closet, "6. the closet opens the same screen");
            Check(!SidWardrobe.IsOpen, "the old character list is not opened");
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Outfit && SidCustomizer.SelectedTile == first.id, "the closet opens on the worn character's outfits, the worn one marked");
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair);
            Check(SidCustomizer.SelectedTile == "pink", "its Hair tab marks the worn colour");
            yield return Shot("09-closet");
            SidCustomizer.TestChoose("silver"); yield return Wait(.5f);
            var closet = A(Player.ModelId);
            Check(closet.hair == "silver" && closet.skin == mine.skin && closet.eyes == mine.eyes && closet.character == mine.character, "a colour from the closet is worn at once and keeps the rest (" + closet + ")");
            saved = SidSave.PeekSave(); Check(saved != null && saved.look.modelId == mine.Key, "but it is not saved until Done");
            Check(SidCustomizer.SelectedTile == "silver", "the mark moves to the new colour");
            SidCustomizer.TestUndo(); yield return Wait(.5f);
            Check(Player.ModelId == mine.Key && SidSave.PeekSave().look.modelId == mine.Key, "undo changes goes back to the look worn on opening");
            var outfit = SidAvatarCatalog.Outfits(first.id).Last();
            SidCustomizer.TestTab(SidCustomizer.Tab.Outfit); SidCustomizer.TestChoose(outfit.id);
            SidCustomizer.TestTab(SidCustomizer.Tab.Eyes); SidCustomizer.TestChoose("blue");
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); SidCustomizer.TestChoose("ginger");
            yield return Wait(.4f); yield return Shot("10-closet-changed");
            var changed = A(Player.ModelId);
            Check(changed.character == outfit.id && changed.eyes == "blue" && changed.hair == "ginger" && changed.skin == mine.skin, "outfit, hair and eyes changed in the closet (" + changed + ")");
            SidWindows.Escape(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 5); yield return Wait(.4f);
            Check(!SidCustomizer.IsOpen && Playing && (Application.isBatchMode || Cursor.lockState == CursorLockMode.Locked), "Esc closes the closet and play resumes");
            Check(Player.ModelId == mine.Key && SidSave.PeekSave().look.modelId == mine.Key, "leaving the closet without Done keeps the look you came in");
            SidWindows.Wardrobe(); yield return Wait(1f);
            SidCustomizer.TestTab(SidCustomizer.Tab.Outfit); SidCustomizer.TestChoose(outfit.id);
            SidCustomizer.TestTab(SidCustomizer.Tab.Eyes); SidCustomizer.TestChoose("blue");
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); SidCustomizer.TestChoose("ginger");
            yield return Wait(.4f);
            SidCustomizer.TestConfirm(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 5); yield return Wait(.4f);
            Check(!SidCustomizer.IsOpen && Playing, "Done closes the closet");
            Check(Player.ModelId == changed.Key && SidSave.PeekSave().look.modelId == changed.Key, "Done saves the closet's choice: worn and on disk");
            yield return Shot("11-play-recoloured", true);

            // 9. leave and come back
            Game.QuitToMenu(); yield return Wait(2f);
            Game.Continue(); yield return Until(() => Playing, 60); yield return Wait(2f);
            Check(Playing && !SidCustomizer.IsOpen, "9. a returning player is not sent through creation again");
            Check(Player.ModelId == changed.Key, "9. the saved appearance is restored (" + Player.ModelId + ")");
            c = Painted(Player.body, "_HairColor"); Check(c.a == 1 && Same(c, SidAppearance.Hair("ginger").color), "9. with its colours on the body");
            yield return Shot("12-rejoined", true);
            if (System.Environment.GetCommandLineArgs().Contains("-sidneyCustomizerStopAfterRestore")) { Finish(); yield break; }

            // a profile with no finished character
            SidSave.State.look.created = false; Game.SaveNow(false);
            Game.QuitToMenu(); yield return Wait(2f);
            Game.Continue(); yield return Until(() => Game.Started, 60); yield return Wait(2.5f);
            Check(SidCustomizer.IsOpen && SidCustomizer.Creating && SidCustomizer.OpenTab == SidCustomizer.Tab.Character, "a save without a finished character opens character creation");
            SidCustomizer.TestConfirm(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 5);
            Check(Playing && SidAppearance.Created(SidSave.State.look), "confirming completes it");
            if (!System.Environment.GetCommandLineArgs().Contains("-sidneyCustomizerSkipGameplay")) yield return Gameplay(outfit.id, "12b-play-outfit");

            // 10. a save from before character creation keeps its look
            string legacy = SidCharacterCatalog.Wearable.Select(e => e.id).FirstOrDefault(id => id != SidLooks.DefaultModel) ?? SidLooks.DefaultModel;
            SidSave.State.look = new SidLook { modelId = legacy, hero = SidLooks.LegacyAlexIndex };      // as an older build wrote it
            Game.SaveNow(false); Game.QuitToMenu(); yield return Wait(2f);
            Game.Continue(); yield return Until(() => Playing, 60); yield return Wait(2f);
            Check(Playing && !SidCustomizer.IsOpen, "10. an older save plays without character creation");
            Check(Player.ModelId == legacy && SidSave.State.look.created && SidSave.State.look.legacyModel == legacy, "10. it keeps the look it had (" + Player.ModelId + ")");
            SidWindows.Wardrobe(); yield return Wait(1f);
            Check(SidCustomizer.IsOpen && SidCustomizer.OpenTab == SidCustomizer.Tab.Character && SidCustomizer.HasTile("classic") && SidCustomizer.SelectedTile == "classic", "its closet opens on the Character tab with the classic look worn");
            Check(!SidCustomizer.HasTab(SidCustomizer.Tab.Hair) && !SidCustomizer.HasTab(SidCustomizer.Tab.Skin), "the classic look has no colours to change");
            yield return Shot("13-closet-classic");
            SidCustomizer.TestChoose(first.id); yield return Wait(.6f);
            Check(SidAppearance.IsKey(Player.ModelId) && A(Player.ModelId).character == first.id, "a character swaps the classic look for one of the new ones");
            SidCustomizer.TestChoose("classic"); yield return Wait(.6f);
            Check(Player.ModelId == legacy, "and the classic look can be put back on");
            SidCustomizer.TestConfirm(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 5);
            Check(!SidCustomizer.IsOpen && Playing && Player.ModelId == legacy, "Done closes the closet in the classic look");

            // a character made of the first version's outfits and wigs becomes the default character, colours kept
            SidSave.State.look.modelId = "av1/f/tan/green/f_auburn_cascade/f_mila"; SidSave.State.look.created = true; SidSave.State.look.appearanceVersion = 1;
            Game.SaveNow(false); Game.QuitToMenu(); yield return Wait(2f);
            Game.Continue(); yield return Until(() => Playing, 60); yield return Wait(2f);
            var moved = A(Player.ModelId);
            Check(Playing && !SidCustomizer.IsOpen, "a save from the outfit-and-wig version still plays, without creation");
            Check(Player.ModelId.StartsWith("av2/") && moved.character == first.id && moved.skin == "tan" && moved.eyes == "green" && moved.hair == SidAppearance.Natural,
                "it becomes the default character and keeps its skin and eye colour (" + Player.ModelId + ")");

            // obsolete references fall back, part by part
            SidSave.State.look.modelId = "av2/a_character_that_was_removed/tan/a_colour_that_was_removed/blonde"; SidSave.State.look.created = true;
            Game.SaveNow(false); Game.QuitToMenu(); yield return Wait(2f);
            Game.Continue(); yield return Until(() => Playing, 60); yield return Wait(2f);
            var repaired = A(Player.ModelId);
            Check(Playing && !SidCustomizer.IsOpen, "a save naming a removed character still plays, without creation");
            Check(repaired.character == first.id && repaired.skin == "tan" && repaired.eyes == SidAppearance.Natural && repaired.hair == "blonde" && repaired.beard == "blonde",
                "the missing parts fall back, the known ones stay (" + Player.ModelId + ")");
            Check(FindObjectsByType<SidPlayer>(FindObjectsSortMode.None).Length == 1, "still exactly one player object");
            Finish();
        }

        /// <summary>The worn body as a gameplay character: a valid humanoid on the one Player root, walking, jogging,
        /// jumping and sitting with the animations, on the ground.</summary>
        IEnumerator Gameplay(string who, string shot)
        {
            var body = Player.body; var an = body ? body.animator : null;
            Check(body && an && an.avatar && an.avatar.isValid && an.isHuman && an.runtimeAnimatorController == Player.PlayerController, who + ": valid humanoid with the player's controller");
            Check(FindObjectsByType<SidPlayer>(FindObjectsSortMode.None).Length == 1 && Player.GetComponentsInChildren<SidCharacter>(false).Count(c => c.transform.parent == Player.transform) == 1, who + ": one player, one active body");
            Check(SidCamera.I && SidCamera.I.target == Player.transform && Player.GetComponent<CharacterController>().enabled, who + ": camera follows and collisions are on");
            if (!body || !an) yield break;
            // the player's animator stops posing bones while no camera shows it, and a hidden window on a locked or
            // sleeping desktop shows nothing: keep it posing for these checks (put back at the end)
            var culling = an.cullingMode; an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            yield return Wait(.6f);
            // measured on the posed mesh itself (the renderer's bounds are a fixed box)
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var baked = new Mesh(); skin.BakeMesh(baked, true); var m = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                foreach (var v in baked.vertices) { float y = m.MultiplyPoint3x4(v).y; low = Mathf.Min(low, y); high = Mathf.Max(high, y); }
                Destroy(baked);
            }
            float feet = low - Player.transform.position.y, height = high - low;
            Note(who + ": mode " + Game.Mode + ", input ok " + Game.CanUseGameplayInput + ", frozen " + Player.frozen + ", swimming " + Player.Swimming + ", seated " + Player.IsSeated + ", vehicle " + (Player.InVehicle != null) + ", at " + Player.transform.position.ToString("0.0") + ", time scale " + Time.timeScale);
            Check(Mathf.Abs(feet) < .15f && height > 1.1f && height < 1.8f, who + ": stands on the ground at a sensible size (feet " + feet.ToString("0.00") + " m, height " + height.ToString("0.00") + " m)");
            Check(body.GetComponent<SidAvatarBody>() && body.GetComponentsInChildren<SkinnedMeshRenderer>().Length == 1 && body.GetComponentInChildren<SkinnedMeshRenderer>().bones.Length >= 20,
                who + ": one skinned mesh on the full skeleton, hair and all (" + body.GetComponentInChildren<SkinnedMeshRenderer>().bones.Length + " bones)");
            // out of the corner by the lot first (the new life starts facing its wall), then along the street
            int frames = Time.frameCount; float clock = Time.realtimeSinceStartup;
            SidPlayer.TestInput = new Vector3(0, 0, -1); yield return Wait(1.6f);
            Vector3 from = Player.transform.position;
            SidPlayer.TestInput = new Vector3(1, 0, 0); float stride = 0;
            var lf = an.GetBoneTransform(HumanBodyBones.LeftFoot); var rf = an.GetBoneTransform(HumanBodyBones.RightFoot);
            for (float t = 0; t < 2f; t += Time.unscaledDeltaTime) { stride = Mathf.Max(stride, Mathf.Abs(Vector3.Dot(lf.position - rf.position, body.transform.forward))); yield return null; }
            float speed = an.GetFloat("Speed"); Vector3 walked = Player.transform.position - from;
            float fwd = walked.magnitude > .2f ? Vector3.Dot(body.transform.forward, walked.normalized) : 0;
            yield return Shot(shot + "-walk");
            // (the fastest it got: a parked car in the way must not read as "cannot jog")
            SidPlayer.TestRun = true; float jog = 0;
            for (float t = 0; t < 1.5f; t += Time.unscaledDeltaTime) { jog = Mathf.Max(jog, an.GetFloat("Speed")); yield return null; }
            SidPlayer.TestInput = Vector3.zero; SidPlayer.TestRun = false; yield return Wait(.8f);
            float moved = (Player.transform.position - from).magnitude;
            Note(who + ": " + ((Time.frameCount - frames) / (Time.realtimeSinceStartup - clock)).ToString("0") + " frames a second");
            Check(moved > 3f && speed > .5f && jog > speed, who + ": walks and jogs (" + moved.ToString("0.0") + " m, animator speed " + speed.ToString("0.0") + " then " + jog.ToString("0.0") + ")");
            Check(fwd > .8f, who + ": faces the way it walks (" + fwd.ToString("0.00") + ")");
            Check(stride > .12f, who + ": the legs stride with the walk animation (feet " + stride.ToString("0.00") + " m apart)");
            yield return Shot(shot + "-front", true);
            yield return Until(() => !Player.Airborne, 2); yield return Wait(.3f);
            yield return JumpProbe(who, an, shot + "-jump", false);
            yield return Wait(.6f);
            yield return JumpProbe(who, an, shot + "-jumpwalk", true);
            float rest = Mathf.Max(an.GetBoneTransform(HumanBodyBones.RightHand).position.y, an.GetBoneTransform(HumanBodyBones.LeftHand).position.y);
            yield return Wait(1f);
            Player.PlayEmote(1); float reach = 0; bool gesture = false;        // slot 1: the wave
            for (float t = 0; t < 2.2f; t += Time.unscaledDeltaTime)
            {
                for (int layer = 0; layer < an.layerCount; layer++) gesture |= an.GetCurrentAnimatorStateInfo(layer).IsTag("Gesture") || an.GetNextAnimatorStateInfo(layer).IsTag("Gesture");
                reach = Mathf.Max(reach, Mathf.Max(an.GetBoneTransform(HumanBodyBones.RightHand).position.y, an.GetBoneTransform(HumanBodyBones.LeftHand).position.y) - rest);
                yield return null;
            }
            yield return Shot(shot + "-wave", true);
            Check(gesture && reach > 0.1f, who + ": the wave gesture plays and lifts a hand (" + reach.ToString("0.00") + " m)");
            yield return Wait(1.5f);
            bool sat = Player.SitOnGround(); yield return Wait(1.2f);
            Check(sat && Player.IsSeated && body.Sitting, who + ": sits down");
            yield return Shot(shot + "-sit", true);
            Player.Stand(); yield return Wait(.8f);
            Check(!Player.IsSeated, who + ": stands up again");
            if (an) an.cullingMode = culling;
        }

        /// <summary>One jump, watched frame by frame: the animator's state, how the arms and legs are held, how long each
        /// frame took, and pictures along the way.  A body that drops out of its animation shows the pose its skeleton
        /// was bound in (arms straight out, legs straight down) for a moment: that must never happen, and no frame may
        /// stall.  The frames are written to &lt;shot&gt;.txt.</summary>
        IEnumerator JumpProbe(string who, Animator an, string shot, bool walking)
        {
            Func<HumanBodyBones, HumanBodyBones, Vector3> dir = (a, b) => (an.GetBoneTransform(b).position - an.GetBoneTransform(a).position).normalized;
            var rows = new List<string>(); var frameTimes = new List<float>();
            for (int i = 0; i < 20; i++) { frameTimes.Add(Time.unscaledDeltaTime); yield return null; }
            float usual = frameTimes.OrderBy(t => t).ElementAt(frameTimes.Count / 2);
            if (walking) { SidPlayer.TestInput = new Vector3(-1, 0, 0); yield return Wait(.5f); }        // (back along the street it walked)
            float y0 = Player.transform.position.y, t0j = Time.realtimeSinceStartup, worst = 0, top = 0; int bind = 0, frames = 0, pictures = 0; bool air = false, landed = false;
            string states = ""; string last = "";
            Player.TestJump();
            while (Time.realtimeSinceStartup - t0j < 2.2f)
            {
                if (System.Environment.GetCommandLineArgs().Contains("-sidneyCustomizerSkipShots")) yield return null;
                else yield return new WaitForEndOfFrame();
                float t = Time.realtimeSinceStartup - t0j; frames++;
                var st = an.GetCurrentAnimatorStateInfo(0);
                string name = st.IsName("JumpStart") ? "JumpStart" : st.IsName("JumpLoop") ? "JumpLoop" : st.IsName("JumpLand") ? "JumpLand" : st.IsName("Locomotion") ? "Locomotion" : "other";
                if (name != last) { states += (states.Length > 0 ? " > " : "") + name; last = name; }
                Vector3 up = Player.transform.up, fwd = Player.transform.forward, right = Player.transform.right;
                Vector3 la = dir(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm), ra = dir(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm);
                Vector3 lt = dir(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg), rt = dir(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg);
                Vector3 torso = dir(HumanBodyBones.Hips, HumanBodyBones.Head);
                // the bind pose: both arms straight out to the sides, both thighs straight down, the torso upright
                bool bound = Vector3.Dot(la, -right) > .96f && Vector3.Dot(ra, right) > .96f && Vector3.Dot(lt, -up) > .985f && Vector3.Dot(rt, -up) > .985f && Vector3.Dot(torso, up) > .99f;
                if (bound) bind++;
                if (Player.Airborne) air = true; else if (air) landed = true;
                top = Mathf.Max(top, Player.transform.position.y - y0);
                if (t > .05f) worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                rows.Add(t.ToString("0.000") + " dt " + (Time.unscaledDeltaTime * 1000).ToString("0") + " ms  " + name.PadRight(10) + (an.IsInTransition(0) ? " >" : "  ") + " t " + st.normalizedTime.ToString("0.00")
                    + "  air " + (Player.Airborne ? 1 : 0) + " y " + (Player.transform.position.y - y0).ToString("0.00") + "  arm out L " + Vector3.Dot(la, -right).ToString("0.00") + " R " + Vector3.Dot(ra, right).ToString("0.00")
                    + "  thigh down L " + Vector3.Dot(lt, -up).ToString("0.00") + " R " + Vector3.Dot(rt, -up).ToString("0.00") + "  torso up " + Vector3.Dot(torso, up).ToString("0.00") + (bound ? "  BIND POSE" : ""));
                if (pictures < 7 && t >= pictures * .16f) { Picture(shot + "-" + pictures); pictures++; }
            }
            SidPlayer.TestInput = Vector3.zero;
            File.WriteAllLines(Path.Combine(folder, (role ?? "solo") + "-" + shot + ".txt"), rows);
            Note(who + (walking ? " walking jump: " : " standing jump: ") + states + "; " + frames + " frames, usual " + (usual * 1000).ToString("0") + " ms, longest " + (worst * 1000).ToString("0") + " ms, rose " + top.ToString("0.00") + " m");
            Check(air && landed && top > .25f, who + (walking ? ": jumps while walking and lands" : ": jumps and lands") + " (" + top.ToString("0.00") + " m)");
            Check(states.Contains("JumpStart") && states.EndsWith("Locomotion"), who + ": the jump plays its take-off and comes back to standing (" + states + ")");
            // the landing must start when the feet touch, not after the take-off clip has run out
            float touched = -1, landing = -1;
            foreach (var row in rows)
            {
                float at = float.Parse(row.Substring(0, 5), System.Globalization.CultureInfo.InvariantCulture);
                if (touched < 0 && at > .2f && row.Contains("air 0")) touched = at;
                if (landing < 0 && touched >= 0 && (row.Contains("JumpLand") || row.Contains("Locomotion"))) landing = at;
            }
            Check(touched > 0 && landing >= 0 && landing - touched < .15f, who + ": lands the moment the feet touch (" + (landing - touched).ToString("0.00") + " s after touching down)");
            Check(bind == 0, who + ": never shows the bind pose during the jump (" + bind + " frames)");
            Check(worst < Mathf.Max(.12f, usual * 4), who + ": no frame stalls during the jump (longest " + (worst * 1000).ToString("0") + " ms, usual " + (usual * 1000).ToString("0") + " ms)");
            yield return Until(() => !Player.Airborne, 3);
        }

        /// <summary>A picture of the player from the front, taken at once (no interface): for series through a movement.</summary>
        void Picture(string name)
        {
            if (System.Environment.GetCommandLineArgs().Contains("-sidneyCustomizerSkipShots")) return;
            var sc = SidCamera.I; var cam = sc ? sc.cam : Camera.main; if (!cam || !Player) return;
            Vector3 camPos = cam.transform.position; Quaternion camRot = cam.transform.rotation; float fov = cam.fieldOfView; var target = cam.targetTexture;
            var p = Player.transform; cam.transform.position = p.position + p.forward * 3.4f + p.right * 1.0f + Vector3.up * 1.0f;
            cam.transform.LookAt(p.position + Vector3.up * .8f); cam.fieldOfView = 34;
            var rt = RenderTexture.GetTemporary(640, 640, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render();
            var active = RenderTexture.active; RenderTexture.active = rt;
            var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); image.Apply();
            RenderTexture.active = active; cam.targetTexture = target; cam.transform.SetPositionAndRotation(camPos, camRot); cam.fieldOfView = fov;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(folder, (role ?? "solo") + "-" + name + ".png"), image.EncodeToPNG()); Destroy(image);
        }

        // ------------------------------------------------------------ several players
        static string NetKey(int step)
        {
            var cast = SidAvatarCatalog.Characters; string a = cast[0].id, b = cast[cast.Count > 1 ? 1 : 0].id;
            switch (step)
            {
                case 1: return new SidAppearance { character = a, skin = "fair", eyes = "green", hair = "blonde", beard = "blonde" }.Key;
                case 2: return new SidAppearance { character = a, skin = "deep", eyes = "blue", hair = "pink", beard = "black" }.Key;                     // same character: recoloured in place
                case 3: return new SidAppearance { character = SidAvatarCatalog.Outfits(b).Last().id, skin = "deep", eyes = "blue", hair = "silver", beard = "silver" }.Key;     // (another character when there is one, in another outfit)
                default: return new SidAppearance { character = a, skin = "tan", eyes = "hazel", hair = SidAppearance.Natural, beard = SidAppearance.Natural }.Key;     // the visitor
            }
        }
        SidNetPlayer Other(Func<SidNetPlayer, bool> which) => SidNetPlayer.All.FirstOrDefault(p => p && p.IsSpawned && !p.IsOwner && which(p));
        bool Shows(SidNetPlayer p, string key)
        {
            if (!p || p.ModelId != key || !p.Avatar || p.Avatar.castId != key) return false;
            var worn = p.Avatar.GetComponent<SidAvatarBody>(); var a = A(key);
            if (!worn || !worn.Appearance.Equals(a)) return false;
            // and the colours are really on that body
            var hair = SidAppearance.Hair(a.hair); var c = Painted(p.Avatar, "_HairColor");
            return hair == null ? c.a == 0 : c.a == 1 && Same(c, hair.color);
        }

        IEnumerator Net()
        {
            yield return Until(() => Playing && SidNetPlayer.Local, 150);
            Check(Playing && SidNetPlayer.Local, role + ": in town online");
            if (!Playing || !SidNetPlayer.Local || !SidAvatarCatalog.Ready) { Finish(); yield break; }
            Func<SidNetPlayer, bool> isHost = p => p.OwnerClientId == Unity.Netcode.NetworkManager.ServerClientId, notHost = p => !isHost(p);
            if (role == "host")
            {
                yield return Until(() => Other(notHost), 120); yield return Wait(4);
                Check(Player.TestWear(NetKey(1)), "host wears " + NetKey(1));
                yield return Until(() => Shows(Other(notHost), NetKey(0)), 60);
                Check(Shows(Other(notHost), NetKey(0)), "7. host sees the visitor's character (" + (Other(notHost) ? Other(notHost).ModelId : "nobody") + ")");
                yield return Wait(5); Check(Player.TestWear(NetKey(2)), "host changes hair, skin and eye colour"); yield return Shot("a");
                yield return Wait(8); Check(Player.TestWear(NetKey(3)), "host changes again");
                File.WriteAllText(Path.Combine(folder, "host-final.txt"), NetKey(3));
                // stay until the late joiner has come and looked
                yield return Until(() => SidNetPlayer.All.Count(p => p && p.IsSpawned) >= 3, 150); yield return Wait(30);
                Check(FindObjectsByType<SidPlayer>(FindObjectsSortMode.None).Length == 1, "host still has one player object");
            }
            else if (role == "visitor")
            {
                yield return Wait(3); Check(Player.TestWear(NetKey(0)), "visitor wears " + NetKey(0));
                yield return Until(() => Shows(Other(isHost), NetKey(1)), 90);
                Check(Shows(Other(isHost), NetKey(1)), "7. visitor sees the host's character and its colours (" + (Other(isHost) ? Other(isHost).ModelId : "nobody") + ")");
                var bodyBefore = Other(isHost) ? Other(isHost).Avatar : null;
                yield return Until(() => Shows(Other(isHost), NetKey(2)), 60);
                Check(Shows(Other(isHost), NetKey(2)), "7. visitor sees the host's new hair, skin and eye colour");
                Check(bodyBefore && Other(isHost) && Other(isHost).Avatar == bodyBefore, "the avatar was recoloured in place (no second body)");
                yield return Shot("a");
                yield return Until(() => Shows(Other(isHost), NetKey(3)), 60);
                Check(Shows(Other(isHost), NetKey(3)), "7. visitor sees the host's next change");
                var host = Other(isHost);
                Check(host && host.GetComponentsInChildren<SidCharacter>(true).Length == 1, "the host has exactly one avatar body here");
                yield return Shot("b");
                yield return Until(() => SidNetPlayer.All.Count(p => p && p.IsSpawned) >= 3, 150); yield return Wait(24);
            }
            else
            {
                // the late joiner: the first thing it sees of each player must already be what they wear now
                var seen = new Dictionary<ulong, List<string>>(); float end = Time.realtimeSinceStartup + 10; bool hostShown = false, visitorShown = false;
                while (Time.realtimeSinceStartup < end)
                {
                    foreach (var p in SidNetPlayer.All) if (p && p.IsSpawned && !p.IsOwner && p.Avatar)
                    {
                        if (!seen.TryGetValue(p.OwnerClientId, out var l)) seen[p.OwnerClientId] = l = new List<string>();
                        if (l.Count == 0 || l[l.Count - 1] != p.Avatar.castId) l.Add(p.Avatar.castId);
                    }
                    hostShown |= Shows(Other(isHost), NetKey(3)); visitorShown |= Shows(Other(notHost), NetKey(0));
                    yield return null;
                }
                Note("seen: " + string.Join(" | ", seen.Select(k => k.Key + ": " + string.Join(" -> ", k.Value))));
                Check(hostShown && seen.Count > 0 && seen.Values.All(l => l.Count == 1), "8. a late joiner sees the host's current look straight away, and never an earlier one");
                Check(visitorShown, "8. a late joiner sees the visitor's current look straight away");
                Check(seen.Count == 2, "the late joiner saw both other players (" + seen.Count + ")");
                yield return Shot("a");
            }
            Finish();
        }
    }
}
