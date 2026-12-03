using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Tests real boat geometry, swimming contact, boarding and moving support with an isolated save.</summary>
    public sealed class SidBoatNavigationAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        SidPlayer Player => SidPlayer.I;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyBoatAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Boat navigation audit").AddComponent<SidBoatNavigationAudit>();
        }
        void Start()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyBoatAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception) { errors++; Write("ERROR " + message); } }
        void Write(string message) { lines.Add(message); File.WriteAllLines(Path.Combine(folder, "runtime-checks.txt"), lines); }
        void Check(bool ok, string message) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + message); }
        void Finish() { Write("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors); Application.Quit(failures + errors == 0 ? 0 : 1); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(180); Check(false, "completed within three minutes"); Finish(); }
        void Invoke(string method, params object[] args) => typeof(SidPlayer).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(Player, args);
        void FloatAt(Vector3 p) { Player.Teleport(p, 90); Invoke("SetSwimming", true); Physics.SyncTransforms(); }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            SidGame.I.NewGame("Boat navigation", new SidLook { modelId = SidLooks.DefaultModel });
            float end = Time.realtimeSinceStartup + 30;
            while (!SidGame.I.Started && Time.realtimeSinceStartup < end) yield return null;
            Check(Player && SidGame.I.Started, "game starts");
            if (!Player) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(1);
            Player.enabled = false;
            var boats = SidBoat.All.ToArray();
            int expected = FindObjectsByType<SidSailing>(FindObjectsSortMode.None).Length + FindObjectsByType<HarborFloat>(FindObjectsSortMode.None).Length;
            Check(boats.Length == expected && expected > 30, "all " + expected + " floating and sailing boats have solid collision");
            Check(boats.All(b => b.GetComponentsInChildren<MeshCollider>().Any(c => c.enabled && !c.isTrigger && c.sharedMesh && c.gameObject.layer == 0)), "boat surfaces collide on the player layer");
            var imported = boats.FirstOrDefault(b => b.GetComponent<HarborFloat>() && b.GetComponentsInChildren<MeshFilter>().Any(m => m.name.StartsWith("harborboat")));
            var mooredSail = boats.FirstOrDefault(b => b.GetComponent<HarborFloat>() && !b.GetComponentsInChildren<MeshFilter>().Any(m => m.name.StartsWith("harborboat")));
            var movingSail = boats.FirstOrDefault(b => b.GetComponent<SidSailing>() && b.name.StartsWith("boat_sail"));
            // (the moored sailboats lay in the Port Sidney Marina, which is open water since ticket 14J: tested where any are left)
            Check(imported && movingSail, "fishing boats and sailing boats are available" + (mooredSail ? ", and moored sailboats" : " (no moored sailboats: the marina is gone)"));
            foreach (var source in new[] { imported, mooredSail, movingSail })
                if (source) TestBoat(source);
            Finish();
        }

        void TestBoat(SidBoat source)
        {
            float sea = SidWorld.I.seaY;
            var origin = new Vector3(110, sea, 0);
            var boat = Instantiate(source.gameObject, origin, Quaternion.identity).GetComponent<SidBoat>();
            foreach (var motion in boat.GetComponents<SidSailing>()) motion.enabled = false;
            foreach (var motion in boat.GetComponents<HarborFloat>()) motion.enabled = false;
            Physics.SyncTransforms();
            var renderers = boat.GetComponentsInChildren<MeshRenderer>();
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            bool contacted = false, boarded = false; Vector3 contact = origin;
            for (int sample = 1; sample < 10 && !boarded; sample++)
            {
                float z = Mathf.Lerp(bounds.min.z, bounds.max.z, sample / 10f);
                var hits = Physics.RaycastAll(new Vector3(bounds.min.x - 3, sea + .15f, z), Vector3.right,
                    bounds.size.x + 6, ~0, QueryTriggerInteraction.Ignore).Where(h => h.collider.GetComponentInParent<SidBoat>() == boat)
                    .OrderBy(h => h.distance).ToArray();
                if (hits.Length == 0) continue;
                var side = hits[0];
                FloatAt(new Vector3(side.point.x - .55f, sea - .08f, z));
                for (int i = 0; i < 65; i++) Player.Swim(Vector3.right, false, false, sea, 1f / 60);
                bool stopped = Player.Swimming && Player.transform.position.x < side.point.x + .15f;
                contacted |= stopped;
                if (!stopped) continue;
                contact = Player.transform.position;
                Player.Swim(Vector3.right, false, true, sea, 1f / 60);
                boarded = !Player.Swimming && Player.Navigation.Clear(Player.transform.position);
            }
            Check(contacted, source.name + ": swimming bumps into the real hull without automatic boarding");
            Check(boarded, source.name + ": Space boards a clear deck or roof");
            if (boarded)
            {
                Invoke("Update");
                float groundedAt = (float)typeof(SidPlayer).GetField("lastGrounded", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Player);
                Check(Mathf.Abs(groundedAt - Time.time) < .01f, source.name + ": moving deck counts as ground for the Space jump");
                var local = boat.transform.InverseTransformPoint(Player.transform.position);
                boat.transform.SetPositionAndRotation(origin + new Vector3(.45f, .12f, 0), Quaternion.Euler(0, 3, 0));
                Physics.SyncTransforms(); Invoke("CarryByBoat");
                var expected = boat.transform.TransformPoint(local);
                Check(Vector3.Distance(expected, Player.transform.position) < .15f && Player.Navigation.Clear(Player.transform.position, .09f), source.name + ": deck carries the player through translation, bobbing and rotation (error=" + Vector3.Distance(expected, Player.transform.position).ToString("F3") + ")");
                Check(boat.GetComponentsInChildren<Collider>().All(c => !Physics.GetIgnoreCollision(Player.GetComponent<CharacterController>(), c)), source.name + ": hull collision is restored after carrying");
                var beforeJump = Player.transform.position;
                Player.TestJump(); boat.transform.position += Vector3.right * .4f; Physics.SyncTransforms(); Invoke("CarryByBoat");
                Check((Player.transform.position - beforeJump).magnitude < .02f, source.name + ": jumping releases moving-deck support");
            }
            if (contacted)
            {
                boat.transform.SetPositionAndRotation(origin, Quaternion.identity); Physics.SyncTransforms();
                FloatAt(contact); var start = Player.transform.position;
                for (int i = 0; i < 60; i++)
                {
                    boat.transform.position += Vector3.left * .06f; Physics.SyncTransforms();
                    Player.Swim(Vector3.zero, false, false, sea, 1f / 60);
                }
                Check(Player.Swimming && Vector3.ProjectOnPlane(Player.transform.position - start, Vector3.up).magnitude > .35f
                    && Player.Navigation.Clear(Player.transform.position, .09f), source.name + ": a moving hull pushes a stationary swimmer instead of passing through (travel=" + (Player.transform.position - start).ToString("F3") + ")");
            }
            boat.gameObject.SetActive(false); Destroy(boat.gameObject); Physics.SyncTransforms();
        }
    }
}
