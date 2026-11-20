using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Boat driving at the wharf: Hal's chat unlocks it once, one boat floats beside the dock, it boards, drives,
    /// bumps to a stop at the shore (never on land), lets the player out, remembers where it was left, and a friend's copy follows.</summary>
    public sealed class SidPlayerBoatAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyPlayerBoatAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Player boat audit").AddComponent<SidPlayerBoatAudit>();
        }
        void Start()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyPlayerBoatAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type) { if (type == LogType.Error || type == LogType.Exception) { errors++; Write("ERROR " + message); } }
        void Write(string message) { lines.Add(message); File.WriteAllLines(Path.Combine(folder, "runtime-checks.txt"), lines); }
        void Check(bool ok, string message) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + message); }
        void Finish()
        {
            Write("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures + errors == 0 ? 0 : 1);
#else
            Application.Quit(failures + errors == 0 ? 0 : 1);
#endif
        }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(300); Check(false, "completed within five minutes"); Finish(); }
        static int Boats() => FindObjectsByType<SidPlayerBoat>(FindObjectsSortMode.None).Count(b => !b.Remote);

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            SidGame.I.NewGame("Boat driver", new SidLook { modelId = SidLooks.DefaultModel });
            float end = Time.realtimeSinceStartup + 30;
            while (!SidGame.I.Started && Time.realtimeSinceStartup < end) yield return null;
            var player = SidPlayer.I;
            Check(player && SidGame.I.Started, "game starts");
            if (!player) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(2);
            Check(!SidSave.State.boatDriving && !SidPlayerBoat.Mine && Boats() == 0, "a new player has no boat driving and no boat");

            // Hal's chat: open it if he is at work, close it, and the boat is unlocked; otherwise the same unlock call
            var hal = SidNPC.All.FirstOrDefault(n => n.person != null && n.person.id == "hal");
            Check(hal != null, "Hal the fisherman is in town");
            if (hal && SidDialogue.HasServices(hal)) { SidDialogue.Open(hal); yield return null; Check(SidDialogue.IsOpen, "Hal's dialogue opens"); SidDialogue.Close(); }
            else { Write("NOTE Hal is not at his counter now: calling the unlock that the end of his chat makes"); SidPlayerBoat.Unlock(); }
            yield return new WaitForSecondsRealtime(3);
            Check(SidSave.State.boatDriving && SidPlayerBoat.Unlocked, "finishing the chat unlocks boat driving");
            var boat = SidPlayerBoat.Mine;
            Check(boat && Boats() == 1, "exactly one boat floats after the unlock");
            if (!boat) { Finish(); yield break; }
            Write("boat moored at " + boat.transform.position.ToString("F1") + " heading " + boat.Heading.ToString("F0"));
            Check(boat.OnOpenWater, "the moored boat floats on open water, clear of docks and other solids");
            Check(boat.DockInReach, "the boat is moored where someone on the dock can step aboard");
            SidPlayerBoat.Unlock();
            yield return new WaitForSecondsRealtime(3);
            Check(Boats() == 1, "talking to Hal again does not make a second boat");
            SidGame.I.SaveNow(false);
            Check(SidSave.State.boatDriving && SidSave.State.hasBoat && Vector3.Distance(SidSave.State.boatPos, boat.transform.position) < 0.5f, "the unlock and the boat's place are in the save");

            // aboard
            player.Teleport(boat.HelmSeat.position + Vector3.up * 0.1f, 90); Physics.SyncTransforms();
            yield return new WaitForSecondsRealtime(0.3f);
            boat.Use();
            Check(player.Aboard == boat && boat.IsDriven, "E at the helm puts the player at the wheel");
            var start = boat.transform.position;
            boat.TestDrive(1, 0, 5f); yield return new WaitForSecondsRealtime(5.3f);
            Check(Vector3.Distance(start, boat.transform.position) > 6f, "throttle drives the boat (moved " + Vector3.Distance(start, boat.transform.position).ToString("F1") + " m, speed " + boat.Speed.ToString("F1") + ", now at " + boat.transform.position.ToString("F1") + ")");
            boat.TestDrive(-1, 0, 4f); yield return new WaitForSecondsRealtime(4.3f);        // back off whatever she nosed into
            float h0 = boat.Heading; boat.TestDrive(0.6f, 1, 3f); yield return new WaitForSecondsRealtime(3.3f);
            Check(Mathf.Abs(Mathf.DeltaAngle(h0, boat.Heading)) > 15f, "steering turns the boat (" + Mathf.DeltaAngle(h0, boat.Heading).ToString("F0") + " degrees)");
            boat.TestDrive(-1, 0, 4f); yield return new WaitForSecondsRealtime(4.3f);
            boat.TestDrive(0, 0, 0.1f);
            Check(Vector3.Distance(player.transform.position, boat.HelmSeat.position) < 0.1f, "the captain rides at the helm");

            // every direction, hard against whatever is there: the hull must always float on open water
            bool wet = true; int samples = 0;
            for (int leg = 0; leg < 8 && wet; leg++)
            {
                boat.TestDrive(1, leg % 2 == 0 ? 1 : -1, 1.2f); yield return new WaitForSecondsRealtime(1.2f);
                float until = Time.realtimeSinceStartup + 10f;
                boat.TestDrive(1, 0, 10f);
                while (Time.realtimeSinceStartup < until) { samples++; wet &= boat.OnOpenWater; yield return null; }
            }
            Check(wet, "driving in all directions for " + samples + " frames never put the hull on land, a dock or a solid");

            // head for the shore: straight west until she stops
            for (int i = 0; i < 60 && Mathf.Abs(Mathf.DeltaAngle(boat.Heading, 270)) > 12f; i++) { boat.TestDrive(0.5f, Mathf.Sign(Mathf.DeltaAngle(boat.Heading, 270)), 0.5f); yield return new WaitForSecondsRealtime(0.5f); }
            wet = true; float shoreEnd = Time.realtimeSinceStartup + 45f; Vector3 last = boat.transform.position; float still = 0;
            boat.TestDrive(1, 0, 45f);
            while (Time.realtimeSinceStartup < shoreEnd)
            {
                if (wet && !boat.OnOpenWater) Write("shore run: not on open water at " + boat.transform.position.ToString("F1") + " heading " + boat.Heading.ToString("F0") + ": " + boat.Blocker());
                wet &= boat.OnOpenWater;
                still = (boat.transform.position - last).sqrMagnitude < 0.0004f ? still + Time.deltaTime : 0; last = boat.transform.position;
                if (still > 3f) break;
                yield return null;
            }
            Write("boat stopped at " + boat.transform.position.ToString("F1") + " heading " + boat.Heading.ToString("F0"));
            Check(wet, "held full throttle at the shore, the boat stops on the water and never reaches land");
            boat.TestDrive(0, 0, 0.1f);
            yield return new WaitForSecondsRealtime(3f);

            // out
            boat.TestLeave();
            Check(!player.Aboard && !boat.IsDriven, "E climbs out of the boat");
            Write("player stepped out at " + player.transform.position.ToString("F1") + ", swimming " + player.Swimming + ", boat at " + boat.transform.position.ToString("F1"));
            yield return new WaitForSecondsRealtime(1f);
            SidGame.I.SaveNow(false);
            Check(Vector3.Distance(SidSave.State.boatPos, boat.transform.position) < 0.5f, "where the boat was left is saved");
            var pos = boat.transform.position;
            Destroy(boat.gameObject); yield return new WaitForSecondsRealtime(4f);
            Check(SidPlayerBoat.Mine && Boats() == 1 && Vector3.Distance(SidPlayerBoat.Mine.transform.position, pos) < 0.5f, "after a reload the one boat is back where it was left");

            // a friend's copy follows the pose their machine sends and never doubles ours
            var copy = SidPlayerBoat.CreateCopy("Friend", pos + new Vector3(0, 0, 30), Quaternion.Euler(0, 40, 0));
            Check(copy && copy.Remote && copy.HelmSeat, "a friend's boat copy is built with a helm seat");
            if (copy)
            {
                copy.Follow(pos + new Vector3(0, 0, 36), Quaternion.Euler(0, 90, 0), 4f, true);
                yield return new WaitForSecondsRealtime(1f);
                Check(Vector3.Distance(copy.transform.position, pos + new Vector3(0, 0, 36)) < 0.3f, "the copy glides to the pose the owner publishes (off by " + Vector3.Distance(copy.transform.position, pos + new Vector3(0, 0, 36)).ToString("F2") + ")");
                Check(Boats() == 1, "a friend's copy does not count as a second boat of ours");
                Destroy(copy.gameObject);
            }
            Finish();
        }
    }
}
