using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Repeatable, opt-in six-view town comparison. Requires an isolated save directory.</summary>
    public sealed class SidTownBaseline : MonoBehaviour
    {
        [Serializable] public class View
        {
            public string id; public Vector3 position, look; public float fov = 55;
            public View(string name, Vector3 p, Vector3 target) { id = name; position = p; look = target; }
        }
        [Serializable] public class Manifest
        {
            public string stage, capturedUtc; public int width = 1600, height = 900, seed = 1979;
            public float minutes = 780; public string weather = "Sunny";
            public View[] views;
        }
        // Do not change these between before and after. Street-level and elevated views
        // cover both sides of town, including the preserved commercial street.
        public static readonly View[] Views = {
            new View("01-beacon", new Vector3(-150, 3.2f, 9.5f), new Vector3(-110, 2, 9.5f)),
            new View("02-residential-south", new Vector3(-158, 13, -72), new Vector3(-130, 1, -103)),
            new View("03-residential-north", new Vector3(-285, 15, 79), new Vector3(-260, 1, 112)),
            new View("04-marina", new Vector3(-10, 8, 147), new Vector3(45, -1, 178)),
            new View("05-shoreline", new Vector3(-26, 7, -50), new Vector3(12, -1, -99)),
            new View("06-shell-park", new Vector3(8, 4.5f, 48), new Vector3(-4, 2, 30))
        };
        string folder; int errors;
        readonly List<string> lines = new List<string>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Seed()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyTownBaseline")) UnityEngine.Random.InitState(1979);
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyTownBaseline"))
                new GameObject("Fixed town comparison").AddComponent<SidTownBaseline>();
        }
        void Awake()
        {
            string stage = SidSave.Arg("-sidneyBaselineStage") == "after" ? "after" : "before";
            folder = Path.Combine(SidSave.ReportsDir, "TownOverhaul", stage);
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += LogError;
            if (string.IsNullOrEmpty(SidSave.Arg("-sidneySaveDir")))
            { Debug.LogError("Town capture requires -sidneySaveDir; refusing to touch a normal save."); Application.Quit(2); return; }
            File.WriteAllText(Path.Combine(folder, "cameras.json"), JsonUtility.ToJson(new Manifest {
                stage = stage, capturedUtc = DateTime.UtcNow.ToString("o"), views = Views
            }, true));
            StartCoroutine(Run());
        }
        void OnDestroy() { Application.logMessageReceived -= LogError; }
        void LogError(string m, string s, LogType t)
        {
            if (t != LogType.Error && t != LogType.Exception) return;
            errors++; lines.Add("ERROR " + m + " " + s);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines);
        }
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            SidGame.I.NewGame("Town review", new SidLook { modelId = SidLooks.DefaultModel });
            float deadline = Time.realtimeSinceStartup + 40;
            while ((!SidGame.I.Started || SidGame.I.Mode != SidGame.GameMode.Play) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!SidGame.I.Started) { lines.Add("FAIL new game did not start"); Finish(1); yield break; }
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 780;
            SidSave.State.SetFlag("read_letter");
            if (SidWeather.I) SidWeather.I.TestSetWeather(1, true);
            yield return new WaitForSecondsRealtime(2);
            if (SidSave.Arg("-sidneyBaselineStage") == "after" && SidHousing.I && SidHousing.I.Ready)
            {
                var id = SidHousing.I.PlotIds.FirstOrDefault(SidHousing.I.IsFree);
                if (id == null || !SidHousing.I.TestClaim(id, "")) { lines.Add("FAIL comparison home could not be selected"); Finish(1); yield break; }
                yield return new WaitForSecondsRealtime(2);
                lines.Add("INFO populated comparison neighborhood from plot " + id);
            }
            // Keep the view unobstructed by the avatar/HUD; preserve normal world rendering.
            SidUI.Root.gameObject.SetActive(false);
            foreach (var view in Views)
            {
                SidPlayer.I.Teleport(new Vector3(view.position.x, .35f, view.position.z), 0);
                SidCamera.I.Shot(view.position, view.look, view.fov);
                SidCamera.I.transform.SetPositionAndRotation(view.position, Quaternion.LookRotation(view.look - view.position));
                SidCamera.I.cam.fieldOfView = view.fov;
                yield return new WaitForSecondsRealtime(1.5f);
                foreach (var r in SidPlayer.I.GetComponentsInChildren<Renderer>()) r.forceRenderingOff = true;
                Capture(view.id);
                lines.Add("PASS captured " + view.id + " " + view.position.ToString("F2"));
            }
            // Bounds expose accidental giant props and make placement review reproducible.
            var inventory = new List<string> { "name\tx\ty\tz\tsizeX\tsizeY\tsizeZ" };
            foreach (var t in SidEnvSweep.Buildings())
            {
                var rs = t.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                inventory.Add(t.name + "\t" + b.center.x + "\t" + b.center.y + "\t" + b.center.z + "\t" + b.size.x + "\t" + b.size.y + "\t" + b.size.z);
            }
            File.WriteAllLines(Path.Combine(folder, "building-bounds.tsv"), inventory);
            Finish(errors == 0 ? 0 : 1);
        }
        void Capture(string name)
        {
            var cam = SidCamera.I.cam; var previous = cam.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(1600, 900, 24, RenderTextureFormat.ARGB32);
            var texture = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            try
            {
                cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
                texture.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); texture.Apply();
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), texture.EncodeToPNG());
            }
            finally { cam.targetTexture = previous; RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt); Destroy(texture); }
        }
        void Finish(int code)
        {
            lines.Add("RESULT " + (code == 0 ? "PASS" : "FAIL") + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); Application.Quit(code);
        }
    }
}
