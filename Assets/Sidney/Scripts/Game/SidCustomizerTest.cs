using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance run for character creation, the closet and appearance sync (Tools/test_customizer_on_d.ps1).
    /// Never touches a player's save: it needs -sidneySaveDir.
    ///   -sidneyCustomizerTest &lt;folder&gt;            one player: creation, the tabs, save failure, gameplay as both
    ///                                              sexes, the closet, leaving and coming back, old and damaged saves.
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
        IEnumerator Solo()
        {
            yield return Wait(2);
            Note("screen " + Screen.width + "x" + Screen.height + ", " + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ")");
            yield return Shot("00-title");
            Check(SidAvatarCatalog.Ready, "the avatar catalog is installed");
            var women = SidAvatarCatalog.Outfits("f"); var men = SidAvatarCatalog.Outfits("m"); var hairF = SidAvatarCatalog.Hairs("f"); var hairM = SidAvatarCatalog.Hairs("m");
            Check(women.Count >= 2 && men.Count >= 2 && hairF.Count >= 2 && hairM.Count >= 1, "outfits and hairstyles for both sexes (" + women.Count + " f, " + men.Count + " m outfits; " + hairF.Count + " f, " + hairM.Count + " m hair)");
            if (!SidAvatarCatalog.Ready || women.Count < 2 || men.Count < 2) { Finish(); yield break; }
            Note("not free arms: " + string.Join(", ", SidAvatarCatalog.Instance.outfits.Where(o => !o.armsFree).Select(o => o.id)) + "; no iris map: " + string.Join(", ", SidAvatarCatalog.Instance.outfits.Where(o => !o.hasIris).Select(o => o.id)));

            // 1. a new player joins a town and creates a character
            Check(!SidSave.HasSave, "starts without a save");
            Game.NewGame("Tester", new SidLook());
            yield return Until(() => Game.Started, 60); yield return Wait(2.5f);
            Check(SidCustomizer.IsOpen && SidCustomizer.Creating, "1. a new life opens character creation");
            Check(Game.Mode == SidGame.GameMode.Window && Cursor.visible && Cursor.lockState == CursorLockMode.None, "creation owns input: window mode, cursor free");
            Check(!SidAppearance.Created(SidSave.State.look), "nothing is marked created yet");
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Body, "creation opens on the first tab");
            yield return Shot("01-create-body");
            Vector3 stood = Player.transform.position;
            SidPlayer.TestInput = new Vector3(0, 0, 1); yield return Wait(1f); SidPlayer.TestInput = Vector3.zero;
            Check((Player.transform.position - stood).magnitude < .05f, "the player cannot walk while creating");
            SidWindows.Escape(); yield return null; yield return null;
            Check(SidCustomizer.IsOpen, "Esc does not abandon creation");

            // 3. options in any order; 4. an outfit keeps everything else
            SidCustomizer.TestTab(SidCustomizer.Tab.Outfit);
            Check(SidCustomizer.TileCount == women.Count, "outfit tab lists every female outfit (" + SidCustomizer.TileCount + ")");
            Check(SidCustomizer.TestChoose(women[1].id) && A(SidCustomizer.Showing).outfit == women[1].id, "choose outfit " + women[1].id);
            yield return Wait(.6f); yield return Shot("02-create-outfit");
            SidCustomizer.TestTab(SidCustomizer.Tab.Skin); Check(SidCustomizer.TestChoose("tan") && A(SidCustomizer.Showing).skin == "tan", "choose skin tan");
            yield return Shot("03-create-skin");
            SidCustomizer.TestTab(SidCustomizer.Tab.Eyes); Check(SidCustomizer.TestChoose("green") && A(SidCustomizer.Showing).eyes == "green", "choose eyes green");
            yield return Shot("04-create-eyes");
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); Check(SidCustomizer.TestChoose(hairF[1].id) && A(SidCustomizer.Showing).hair == hairF[1].id, "choose hair " + hairF[1].id);
            yield return Wait(.4f); yield return Shot("05-create-hair");
            Check(SidCustomizer.SelectedTile == hairF[1].id, "the chosen tile shows as selected");
            var before = A(SidCustomizer.Showing);
            SidCustomizer.TestTab(SidCustomizer.Tab.Outfit); SidCustomizer.TestChoose(women[Mathf.Min(2, women.Count - 1)].id);
            var after = A(SidCustomizer.Showing);
            Check(after.outfit != before.outfit && after.sex == before.sex && after.skin == "tan" && after.eyes == "green" && after.hair == hairF[1].id, "4. a new outfit keeps sex, skin, eyes and hair (" + after + ")");
            SidCustomizer.TestTab(SidCustomizer.Tab.Skin); SidCustomizer.TestChoose("deep");          // back to an earlier tab
            Check(A(SidCustomizer.Showing).skin == "deep" && A(SidCustomizer.Showing).outfit == after.outfit, "3. going back to an earlier option changes only that option");
            yield return Wait(.3f);
            Check(SidCustomizer.PreviewShowing == SidCustomizer.Showing, "the preview shows the chosen character");
            Check(Player.ModelId == SidCustomizer.Showing, "the playable character wears it too");
            var female = A(SidCustomizer.Showing);
            SidCustomizer.TestTab(SidCustomizer.Tab.Body); SidCustomizer.TestChoose("m"); yield return Wait(.5f);
            var male = A(SidCustomizer.Showing);
            Check(male.sex == "m" && male.skin == female.skin && male.eyes == female.eyes && SidAvatarCatalog.Outfit(male.outfit)?.sex == "m" && (male.hair == SidAppearance.NoHair || SidAvatarCatalog.Hair(male.hair)?.sex == "m"),
                "male keeps skin and eyes, takes a male outfit and hairstyle (" + male + ")");
            yield return Shot("06-create-male");
            SidCustomizer.TestChoose("f"); yield return Wait(.5f);
            Check(A(SidCustomizer.Showing).Equals(female), "back to female restores her own hair and outfit");
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); SidCustomizer.TestChoose(SidAppearance.NoHair);
            Check(A(SidCustomizer.Showing).hair == SidAppearance.NoHair && Player.body.GetComponent<SidAvatarBody>() && !Player.body.GetComponent<SidAvatarBody>().Hair, "no hair is a choice");
            SidCustomizer.TestChoose(hairF[0].id);
            female = A(SidCustomizer.Showing);

            // saving fails -> clear feedback, not marked complete
            SidSave.TestFailNextSave = true; SidCustomizer.TestConfirm(); yield return Wait(.3f);
            Check(SidCustomizer.IsOpen && !SidAppearance.Created(SidSave.State.look), "a failed save keeps creation open and unfinished");
            Check(SidCustomizer.StatusText.Contains("couldn't be saved"), "a failed save says so (" + SidCustomizer.StatusText + ")");
            yield return Shot("07-create-save-failed");
            SidCustomizer.TestConfirm(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 5); yield return Wait(.5f);
            Check(!SidCustomizer.IsOpen && Playing, "confirm closes creation and play begins");
            Check(Cursor.lockState == CursorLockMode.Locked, "gameplay input is back: cursor locked");
            var saved = SidSave.PeekSave();
            Check(saved != null && saved.look.created && saved.look.modelId == female.Key, "the created character is on disk (" + (saved != null ? saved.look.modelId : "no save") + ")");
            Check(Player.ModelId == female.Key, "the player wears the created character");

            // 5. both sexes play
            yield return Gameplay("female", "08-play-female");

            // 6. the closet
            SidWindows.Wardrobe(); yield return Wait(1f);
            Check(SidCustomizer.IsOpen && !SidCustomizer.Creating && SidCustomizer.Mode == SidCustomizer.Kind.Closet, "6. the closet opens the same screen");
            Check(!SidWardrobe.IsOpen, "the old character list is not opened");
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Outfit, "the closet opens on outfits");
            Check(SidCustomizer.TileCount == women.Count && women.All(o => SidCustomizer.HasTile(o.id)), "every outfit available to the player is listed");
            Check(SidCustomizer.SelectedTile == female.outfit, "the worn outfit is marked");
            yield return Shot("09-closet-outfits");
            string other = women.First(o => o.id != female.outfit).id;
            SidCustomizer.TestChoose(other); yield return Wait(.6f);
            var closet = A(Player.ModelId);
            Check(closet.outfit == other && closet.skin == female.skin && closet.eyes == female.eyes && closet.hair == female.hair, "an outfit from the closet is worn at once and keeps the rest (" + closet + ")");
            saved = SidSave.PeekSave(); Check(saved != null && saved.look.modelId == closet.Key, "and is saved at once");
            Check(SidCustomizer.SelectedTile == other, "the mark moves to the new outfit");
            SidCustomizer.TestUndo(); yield return Wait(.5f);
            Check(Player.ModelId == female.Key, "undo changes goes back to the look worn on opening");
            SidCustomizer.TestTab(SidCustomizer.Tab.Body); SidCustomizer.TestChoose("m"); yield return Wait(.6f);
            SidCustomizer.TestTab(SidCustomizer.Tab.Hair); if (hairM.Count > 0) SidCustomizer.TestChoose(hairM[0].id);
            yield return Wait(.4f); yield return Shot("10-closet-male");
            male = A(Player.ModelId);
            Check(male.sex == "m", "male chosen in the closet (" + male + ")");
            SidWindows.Escape(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 5); yield return Wait(.4f);
            Check(!SidCustomizer.IsOpen && Playing && Cursor.lockState == CursorLockMode.Locked, "Esc closes the closet and play resumes");
            Check(Player.ModelId == male.Key && SidSave.PeekSave().look.modelId == male.Key, "the closet's choice stays worn and saved after closing");
            yield return Gameplay("male", "11-play-male");

            // 9. leave and come back
            Game.QuitToMenu(); yield return Wait(2f);
            Game.Continue(); yield return Until(() => Playing, 60); yield return Wait(2f);
            Check(Playing && !SidCustomizer.IsOpen, "9. a returning player is not sent through creation again");
            Check(Player.ModelId == male.Key, "9. the saved appearance is restored (" + Player.ModelId + ")");
            yield return Shot("12-rejoined");

            // 2. a profile with no valid created character
            SidSave.State.look.created = false; Game.SaveNow(false);
            Game.QuitToMenu(); yield return Wait(2f);
            Game.Continue(); yield return Until(() => Game.Started, 60); yield return Wait(2.5f);
            Check(SidCustomizer.IsOpen && SidCustomizer.Creating, "2. a save without a finished character opens creation");
            SidCustomizer.TestConfirm(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 5);
            Check(Playing && SidAppearance.Created(SidSave.State.look), "confirming completes it");

            // 10. a save from before character creation keeps its look
            string legacy = SidCharacterCatalog.Wearable.Select(e => e.id).FirstOrDefault(id => id != SidLooks.DefaultModel) ?? SidLooks.DefaultModel;
            SidSave.State.look = new SidLook { modelId = legacy, hero = SidLooks.LegacyAlexIndex };      // as an older build wrote it
            Game.SaveNow(false); Game.QuitToMenu(); yield return Wait(2f);
            Game.Continue(); yield return Until(() => Playing, 60); yield return Wait(2f);
            Check(Playing && !SidCustomizer.IsOpen, "10. an older save plays without character creation");
            Check(Player.ModelId == legacy && SidSave.State.look.created && SidSave.State.look.legacyModel == legacy, "10. it keeps the look it had (" + Player.ModelId + ")");
            SidWindows.Wardrobe(); yield return Wait(1f);
            Check(SidCustomizer.IsOpen && SidCustomizer.HasTile("classic") && SidCustomizer.SelectedTile == "classic", "its closet shows the classic look as worn");
            yield return Shot("13-closet-classic");
            SidCustomizer.TestChoose(women[0].id); yield return Wait(.6f);
            Check(SidAppearance.IsKey(Player.ModelId) && A(Player.ModelId).outfit == women[0].id, "an outfit swaps the classic look for a created character");
            SidCustomizer.TestChoose("classic"); yield return Wait(.6f);
            Check(Player.ModelId == legacy, "and the classic look can be put back on");
            SidCustomizer.TestConfirm(); yield return Until(() => !SidCustomizer.IsOpen && Playing, 5);

            // obsolete references fall back, part by part
            SidSave.State.look.modelId = "av1/f/tan/violet/f_hair_that_was_removed/f_outfit_that_was_removed"; SidSave.State.look.created = true;
            Game.SaveNow(false); Game.QuitToMenu(); yield return Wait(2f);
            Game.Continue(); yield return Until(() => Playing, 60); yield return Wait(2f);
            var repaired = A(Player.ModelId);
            Check(Playing && !SidCustomizer.IsOpen, "a save naming removed parts still plays, without creation");
            Check(SidAppearance.IsKey(Player.ModelId) && repaired.skin == "tan" && repaired.eyes == SidAppearance.DefaultEyes && SidAvatarCatalog.Outfit(repaired.outfit) != null && repaired.sex == "f",
                "the missing parts fall back, the known ones stay (" + Player.ModelId + ")");
            Check(FindObjectsByType<SidPlayer>(FindObjectsSortMode.None).Length == 1, "still exactly one player object");
            Finish();
        }

        /// <summary>The worn body as a gameplay character: a valid humanoid on the one Player root, walking, jogging,
        /// jumping and sitting with the animations, on the ground, hair on its head.</summary>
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
            var worn = body.GetComponent<SidAvatarBody>(); var head = an.GetBoneTransform(HumanBodyBones.Head);
            if (worn && worn.Appearance.hair != SidAppearance.NoHair)
                Check(worn.Hair && worn.Hair.transform.IsChildOf(head) && worn.Hair.GetComponentInChildren<Renderer>() && worn.Hair.GetComponentInChildren<Renderer>().enabled, who + ": the hairstyle is on the head bone");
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
            SidPlayer.TestRun = true; yield return Wait(1.5f);
            float jog = an.GetFloat("Speed");
            SidPlayer.TestInput = Vector3.zero; SidPlayer.TestRun = false; yield return Wait(.8f);
            float moved = (Player.transform.position - from).magnitude;
            Note(who + ": " + ((Time.frameCount - frames) / (Time.realtimeSinceStartup - clock)).ToString("0") + " frames a second");
            Check(moved > 3f && speed > .5f && jog > speed, who + ": walks and jogs (" + moved.ToString("0.0") + " m, animator speed " + speed.ToString("0.0") + " then " + jog.ToString("0.0") + ")");
            Check(fwd > .8f, who + ": faces the way it walks (" + fwd.ToString("0.00") + ")");
            Check(stride > .12f, who + ": the legs stride with the walk animation (feet " + stride.ToString("0.00") + " m apart)");
            if (worn && worn.Hair) Check((worn.Hair.transform.position - head.position).magnitude < .6f, who + ": the hair moved with the head");
            yield return Shot(shot + "-front", true);
            yield return Until(() => !Player.Airborne, 2); yield return Wait(.3f);
            Player.TestJump(); yield return null; yield return null;
            bool air = Player.Airborne; yield return Until(() => !Player.Airborne, 4); yield return Wait(.3f);
            Check(air && !Player.Airborne, who + ": jumps and lands");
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

        // ------------------------------------------------------------ several players
        static string NetKey(int step)
        {
            var f = SidAvatarCatalog.Outfits("f"); var m = SidAvatarCatalog.Outfits("m"); var hf = SidAvatarCatalog.Hairs("f"); var hm = SidAvatarCatalog.Hairs("m");
            switch (step)
            {
                case 1: return new SidAppearance { sex = "f", skin = "fair", eyes = "green", hair = hf[0].id, outfit = f[0].id }.Key;
                case 2: return new SidAppearance { sex = "f", skin = "deep", eyes = "blue", hair = hf[Mathf.Min(2, hf.Count - 1)].id, outfit = f[0].id }.Key;     // same outfit: restyled in place
                case 3: return new SidAppearance { sex = "f", skin = "deep", eyes = "blue", hair = hf[Mathf.Min(2, hf.Count - 1)].id, outfit = f[Mathf.Min(3, f.Count - 1)].id }.Key;
                default: return new SidAppearance { sex = "m", skin = "tan", eyes = "hazel", hair = hm.Count > 0 ? hm[0].id : SidAppearance.NoHair, outfit = m[Mathf.Min(1, m.Count - 1)].id }.Key;   // the visitor
            }
        }
        SidNetPlayer Other(Func<SidNetPlayer, bool> which) => SidNetPlayer.All.FirstOrDefault(p => p && p.IsSpawned && !p.IsOwner && which(p));
        bool Shows(SidNetPlayer p, string key)
        {
            if (!p || p.ModelId != key || !p.Avatar || p.Avatar.castId != key) return false;
            var worn = p.Avatar.GetComponent<SidAvatarBody>(); var a = A(key);
            return worn && worn.Appearance.Equals(a) && (a.hair == SidAppearance.NoHair || worn.Hair);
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
                yield return Wait(5); Check(Player.TestWear(NetKey(2)), "host changes skin, eyes and hair"); yield return Shot("a");
                yield return Wait(8); Check(Player.TestWear(NetKey(3)), "host changes outfit");
                File.WriteAllText(Path.Combine(folder, "host-final.txt"), NetKey(3));
                // stay until the late joiner has come and looked
                yield return Until(() => SidNetPlayer.All.Count(p => p && p.IsSpawned) >= 3, 150); yield return Wait(30);
                Check(FindObjectsByType<SidPlayer>(FindObjectsSortMode.None).Length == 1, "host still has one player object");
            }
            else if (role == "visitor")
            {
                yield return Wait(3); Check(Player.TestWear(NetKey(0)), "visitor wears " + NetKey(0));
                yield return Until(() => Shows(Other(isHost), NetKey(1)), 90);
                Check(Shows(Other(isHost), NetKey(1)), "7. visitor sees the host's character, hair and all (" + (Other(isHost) ? Other(isHost).ModelId : "nobody") + ")");
                var bodyBefore = Other(isHost) ? Other(isHost).Avatar : null;
                yield return Until(() => Shows(Other(isHost), NetKey(2)), 60);
                Check(Shows(Other(isHost), NetKey(2)), "7. visitor sees the host's new skin, eyes and hair");
                Check(bodyBefore && Other(isHost) && Other(isHost).Avatar == bodyBefore, "the avatar was restyled in place (no second body)");
                yield return Shot("a");
                yield return Until(() => Shows(Other(isHost), NetKey(3)), 60);
                Check(Shows(Other(isHost), NetKey(3)), "7. visitor sees the host's new outfit");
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
                var h = Other(isHost); var v = Other(notHost);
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
