using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in pictures of the kerbs at the Beacon Avenue roundabout in the real game (-sidneyRoundaboutShots &lt;dir&gt;):
    /// each corner where the avenue's kerb meets the ring's, from the road and from above, the whole ring, and the street
    /// front of The Star Theater.  Then quits.  The kerbs themselves are measured by SidneyStreetWidth.Check (ST-5).</summary>
    public sealed class SidRoundaboutShots : MonoBehaviour
    {
        readonly List<string> log = new List<string>();
        string folder; int errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyRoundaboutShots") != null) new GameObject("Roundabout shots").AddComponent<SidRoundaboutShots>();
        }

        void Awake()
        {
            folder = SidSave.Arg("-sidneyRoundaboutShots"); Directory.CreateDirectory(folder);
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; log.Add("ERROR " + message); } };
            StartCoroutine(Run());
        }

        IEnumerator Picture(string name, Vector3 from, Vector3 look, float fov)
        {
            SidCamera.I.Shot(from, look, fov);
            SidCamera.I.transform.position = from; SidCamera.I.transform.LookAt(look); SidCamera.I.cam.fieldOfView = fov;
            yield return new WaitForSecondsRealtime(1.2f);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            log.Add("picture " + name);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            SidGame.I.NewGame("Kerb check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            var ring = SidCozyData.Roundabout; ring.y = 0;
            // you stand on the pavement by the theater, out of every picture but its own
            SidPlayer.I.Teleport(ring + new Vector3(-6.4f, 0.3f, 13.4f), 180);
            yield return new WaitForSecondsRealtime(8);          // the welcome messages go
            foreach (var (side, s) in new[] { ("north", 1f), ("south", -1f) })
            {
                var corner = ring + new Vector3(-10, 0, 6.3f * s);
                yield return Picture(side + "-from-road", corner + new Vector3(-2.5f, 3.2f, -7.5f * s), corner, 50);
                yield return Picture(side + "-along-kerb", corner + new Vector3(-8.5f, 2.2f, -2.2f * s), corner + new Vector3(1.5f, 0, 0.6f * s), 45);
                yield return Picture(side + "-above", corner + new Vector3(-0.1f, 9, -0.5f * s), corner, 50);
            }
            yield return Picture("ring-above", ring + new Vector3(-2.1f, 30, 0), ring + new Vector3(-2, 0, 0), 55);
            yield return Picture("ring-east", ring + new Vector3(-7.5f, 7, 0), ring + new Vector3(9, 0, 0), 70);
            // the same view as Reports/Sidney/Theater/01-street-day.png
            var front = new Vector3(-32.4f, 0, 15f);
            yield return Picture("theater-front", front + new Vector3(0, 6, -24), front + Vector3.up * 5.2f, 48);
            log.Add(errors == 0 ? "OK" : "FAILED " + errors + " errors in the log");
            File.WriteAllLines(Path.Combine(folder, "shots.txt"), log);
            Application.Quit(errors == 0 ? 0 : 1);
        }
    }
}
