using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in regression run against the built scene and player capsule, with an isolated save.</summary>
    public sealed class SidNavigationAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder;
        int failures, errors;
        SidPlayer Player => SidPlayer.I;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyNavigationAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Navigation regression audit").AddComponent<SidNavigationAudit>();
        }
        void Start()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyNavigationAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception) { errors++; Write("ERROR " + message); } }
        void Write(string text) { lines.Add(text); File.WriteAllLines(Path.Combine(folder, "runtime-checks.txt"), lines); }
        void Check(bool ok, string text) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + text); }
        void Finish() { Write("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors); Application.Quit(failures + errors == 0 ? 0 : 1); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(180); Check(false, "completed within three minutes"); Finish(); }
        void Invoke(string method, params object[] args) => typeof(SidPlayer).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(Player, args);
        void At(Vector3 p) { Player.Teleport(p, 90); Physics.SyncTransforms(); }
        void FloatAt(Vector3 p) { At(p); Invoke("SetSwimming", true); }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            SidGame.I.NewGame("Navigation regression", new SidLook { modelId = SidLooks.DefaultModel });
            float end = Time.realtimeSinceStartup + 30;
            while (!SidGame.I.Started && Time.realtimeSinceStartup < end) yield return null;
            Check(Player && SidGame.I.Started, "game starts");
            if (!Player) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(1);
            Player.enabled = false;
            float sea = SidWorld.I.seaY;
            var area = SidWorld.I.NavigationArea;
            var cc = Player.GetComponent<CharacterController>();
            Check(area.WaterAt(new Vector3(100, sea, 0)), "visible harbour is swimming water");
            Check(!area.WaterAt(new Vector3(-200, sea, 0)), "city has no swimming water");

            At(new Vector3(100, sea + .5f, 0)); Invoke("Update");
            Check(Player.Swimming, "falling into designated water activates swimming");
            for (int i = 0; i < 90; i++) Player.Swim(Vector3.zero, false, false, sea, 1f / 60);
            Check(Player.Swimming && Mathf.Abs(Player.transform.position.y - sea) < .2f, "water entry settles onto the surface instead of hovering");

            FloatAt(new Vector3(100, sea - SidPlayer.SwimDepth, 0));
            for (int i = 0; i < 90; i++) Player.Swim(Vector3.right, false, false, sea, 1f / 60);
            Check(Player.Swimming && Player.transform.position.x > 101 && Mathf.Abs(Player.transform.position.y - sea) < .2f, "free swimming remains on the water surface");
            var stationary = Player.transform.position;
            for (int i = 0; i < 30; i++) Player.Swim(Vector3.zero, false, false, sea, 1f / 60);
            Check(Vector3.ProjectOnPlane(Player.transform.position - stationary, Vector3.up).magnitude < .02f, "releasing movement does not drift into a ledge");

            foreach (var direction in new[] { Vector3.right, Vector3.forward, Vector3.back })
            {
                var start = direction.x > 0 ? new Vector3(area.Bounds.xMax - 2, sea - .08f, 0)
                    : new Vector3(100, sea - .08f, direction.z > 0 ? area.Bounds.yMax - 2 : area.Bounds.yMin + 2);
                FloatAt(start);
                for (int i = 0; i < 120; i++) Player.Swim(direction, true, false, sea, 1f / 60);
                Check(Player.Swimming && area.Contains(Player.transform.position, SidPlayerNavigation.ClearanceRadius + .49f), "swimming respects town limit " + direction);
            }

            // Temporary fixtures are removed before the audit exits; no scene assets are changed.
            var ledge = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ledge.name = "Audit ledge"; ledge.transform.position = new Vector3(103, sea - .2f, 0);
            ledge.transform.localScale = new Vector3(3, 2, 4);
            Physics.SyncTransforms();
            FloatAt(new Vector3(100, sea - .08f, 0));
            for (int i = 0; i < 180; i++) Player.Swim(Vector3.right, false, false, sea, 1f / 60);
            Check(Player.Swimming && Player.transform.position.x < 101.5f && Player.transform.position.y < sea + .05f, "pushing into a ledge never climbs automatically");
            Player.Swim(Vector3.right, false, true, sea, 1f / 60);
            Check(!Player.Swimming && Player.transform.position.y > sea + .7f && Player.Navigation.Clear(Player.transform.position), "Space climbs onto clear dry ledge");

            FloatAt(new Vector3(100, sea - .08f, 0));
            for (int i = 0; i < 90; i++) Player.Swim(Vector3.right, false, false, sea, 1f / 60);
            var ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ceiling.transform.position = new Vector3(103, sea + 2.5f, 0); ceiling.transform.localScale = new Vector3(3, 1f, 4);
            Physics.SyncTransforms();
            Player.Swim(Vector3.right, false, true, sea, 1f / 60);
            Check(Player.Swimming, "Space cannot climb into a blocked standing capsule");
            ceiling.SetActive(false); ledge.SetActive(false); Destroy(ceiling); Destroy(ledge); Physics.SyncTransforms();

            At(new Vector3(-200, sea - .08f, 0)); Invoke("Update");
            Check(!Player.Swimming && Player.transform.position.y > sea, "under-city position recovers onto land without swimming");
            At(new Vector3(100, sea - 4, 0)); Invoke("Update");
            Check(!Player.Swimming && Player.transform.position.y > sea, "submerged invalid position recovers before swimming activates");
            At(new Vector3(area.Bounds.xMax + 3, sea - .08f, 0)); Invoke("Update");
            Check(!Player.Swimming && area.Contains(Player.transform.position), "outside save position recovers inside city limit");
            // Deep indoor rooms remain exempt from outdoor recovery and swimming.
            At(new Vector3(-100, -45, 0)); Player.InInterior = true; Invoke("Update");
            Check(!Player.Swimming && Player.transform.position.y < -40, "interiors below the map remain usable");
            Finish();
        }
    }
}
