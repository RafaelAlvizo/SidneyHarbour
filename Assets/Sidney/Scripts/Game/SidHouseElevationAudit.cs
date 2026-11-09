using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in terrain/access regression with an isolated save directory.</summary>
    public sealed class SidHouseElevationAudit : MonoBehaviour
    {
        string folder; int failures, errors;
        readonly List<string> lines = new List<string>();
        SidGame Game => SidGame.I;
        SidHousing Housing => SidHousing.I;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyHouseElevationAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Residential elevation acceptance").AddComponent<SidHouseElevationAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyHouseElevationAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log; StartCoroutine(Run());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception) { errors++; Write("ERROR " + message); } }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Until(Func<bool> predicate, float seconds = 20)
        { float end = Time.realtimeSinceStartup + seconds; while (!predicate() && Time.realtimeSinceStartup < end) yield return null; }
        string Items() => string.Join(";", Housing.Mine.ctx.items.Select(p => p.item + ":" + p.LocalPos.ToString("F4") + ":" + p.lyaw).OrderBy(s => s, StringComparer.Ordinal));

        IEnumerator WalkPorch()
        {
            var h = Housing.Mine; var player = SidPlayer.I; var root = h.root.transform;
            var start = root.TransformPoint(new Vector3(h.type.StepsCentreX, 0, h.type.stepsFront + .9f));
            start.y = SidHousing.GroundAt(start, h.plot.groundY) + .05f;
            player.Teleport(start, h.plot.yaw + 180); yield return null;
            var target = root.TransformPoint(new Vector3(h.type.StepsCentreX, h.type.deckTop, .6f));
            bool enabled = player.enabled; player.enabled = false;
            float end = Time.realtimeSinceStartup + 8;
            try
            {
                while (Time.realtimeSinceStartup < end)
                {
                    var delta = target - player.transform.position; delta.y = 0;
                    if (delta.magnitude < .1f) break;
                    float dt = Mathf.Min(Time.unscaledDeltaTime, .04f);
                    player.Navigation.MoveBody(delta.normalized * Mathf.Min(delta.magnitude, 2f * dt) + Vector3.down * 3f * dt);
                    yield return null;
                }
                Check(Vector2.Distance(new Vector2(target.x, target.z), new Vector2(player.transform.position.x, player.transform.position.z)) < .2f,
                    "player capsule walks from the lawn onto the porch: " + h.plot.id + "/" + h.type.id);
                Check(Mathf.Abs(player.transform.position.y - target.y) < .16f, "porch collision supports the player at the visible deck height");
            }
            finally { player.enabled = enabled; }
        }

        public static IEnumerator Capture(string output, string name, Transform house)
        {
            Directory.CreateDirectory(output);
            var rig = SidCamera.I; var cam = rig.cam; bool enabled = rig.enabled;
            var pos = cam.transform.position; var rot = cam.transform.rotation; float fov = cam.fieldOfView;
            var previous = cam.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(1280, 800, 24, RenderTextureFormat.ARGB32); Texture2D image = null;
            try
            {
                rig.enabled = false;
                var look = house.position + Vector3.up * .8f;
                var at = house.position + house.forward * 7 + house.right * 4 + Vector3.up * 3;
                cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at)); cam.fieldOfView = 55;
                yield return null; cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
                image = new Texture2D(1280, 800, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0); image.Apply();
                File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = previous; RenderTexture.active = active; cam.transform.SetPositionAndRotation(pos, rot); cam.fieldOfView = fov; rig.enabled = enabled;
                RenderTexture.ReleaseTemporary(rt); if (image) Destroy(image);
            }
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            var ids = new[] { "R_-36760_-13000", "R_-13000_-17426", "P1", "R_-20900_-20860" };
            var types = new[] { "primrose", "sagebrook", "rosehip", "primrose" };
            for (int i = 0; i < ids.Length; i++)
            {
                if (Game.Started) { Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1); }
                Game.NewGame("Elevation " + i, new SidLook { modelId = SidLooks.DefaultModel });
                yield return Until(() => Game.Started && Game.Mode == SidGame.GameMode.Play);
                SidWorld.I.clockRunning = false; SidSave.State.minutes = 660;
                Check(Housing.TestClaim(ids[i], types[i]), "claim the requested plot and model: " + ids[i] + "/" + types[i]);
                yield return Until(() => Housing.Mine != null && !Housing.Building);
                if (Housing.Mine == null) { failures++; break; }
                var h = Housing.Mine; var support = SidHouseGrounding.Measure(h.plot, h.type);
                Check(Housing.plots.Count == 142 && Mathf.Abs(h.root.transform.position.y - support.baseY) < .005f, "house uses the approved plot and complete-footprint elevation");
                Check(support.fits && support.missing == 0, "foundation and approach fit the existing plot and have terrain support");
                yield return WalkPorch(); yield return Capture(folder, "built-" + ids[i] + "-" + types[i], h.root.transform);
                if (i == 2)
                {
                    var authored = Housing.Plot("R_-20900_-20860").existingHouse;
                    Check(authored && Mathf.Abs(authored.transform.position.y - .15f) < .03f, "the formerly floating authored cottage stands on the lawn");
                    if (authored) yield return Capture(folder, "authored-grounded", authored.transform);
                }
                Check(Housing.TestEnter(), "use the real house entrance"); yield return Until(() => Housing.InsideHouse && Game.Mode == SidGame.GameMode.Play);
                Check(Housing.InsideHouse, "player reaches the house interior");
                Check(Mathf.Abs(SidPlayer.I.transform.position.y - h.plot.frame.position.y) < .2f, "interior floor supports the arriving player");
                string items = Items(); float floor = h.plot.frame.position.y, baseY = h.root.transform.position.y;
                Check(Housing.TestExit(), "use the real house exit"); yield return Until(() => !Housing.InsideHouse && Game.Mode == SidGame.GameMode.Play);
                Check(!Housing.InsideHouse && SidPlayer.I.transform.position.y > -2, "player exits onto accessible outdoor ground");
                Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1); Game.Continue();
                yield return Until(() => Game.Started && Game.Mode == SidGame.GameMode.Play && Housing.Mine != null);
                Check(Housing.Mine != null && Mathf.Abs(Housing.Mine.root.transform.position.y - baseY) < .005f, "saved house keeps its correct elevation");
                Check(Housing.Mine != null && Mathf.Abs(Housing.Mine.plot.frame.position.y - floor) < .001f && Items() == items, "interior floor and saved furniture remain unchanged");
            }
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
    }
}
