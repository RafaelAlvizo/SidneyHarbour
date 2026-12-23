using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in check of the Sidney Bookstore (SH-077; -sidneyBookstoreAudit &lt;folder&gt; -sidneySaveDir &lt;folder&gt;
    /// -sidneyClickMove), in the real game: nowhere to sit; the counter and its register at the front, parallel to the
    /// camera, beside the exit, its keeper behind it; Thea Dueck's books on both tables name themselves and say where a
    /// click leads, and a click walks up to them and opens her website once (a stand-in takes the address); the register
    /// is reached and used.  Writes checks.txt and pictures and quits with 0 when everything passed.</summary>
    public sealed class SidBookstoreAudit : MonoBehaviour
    {
        const string Flag = "-sidneyBookstoreAudit";
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors; bool finished;
        static SidPlayer Pl => SidPlayer.I;
        static Camera Cam => SidCamera.I.cam;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (SidSave.Arg(Flag) != null) new GameObject("Bookstore checks").AddComponent<SidBookstoreAudit>(); }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg(Flag)); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; SidBookstore.OpenLink = null; }
        void Log(string m, string s, LogType t) { if (t == LogType.Error || t == LogType.Exception) { errors++; Write("ERROR " + m + " " + (s ?? "").Split('\n')[0]); } }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(240); if (!finished) { Check(false, "completes within four minutes"); Finish(); } }
        void Finish()
        {
            if (finished) return; finished = true;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        static IEnumerator Until(Func<bool> p, float s) { float end = Time.realtimeSinceStartup + s; while (!p() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Shot(string name, int larger = 1)
        {
            yield return new WaitForEndOfFrame();
            var image = ScreenCapture.CaptureScreenshotAsTexture(larger);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            Destroy(image);
        }

        IEnumerator Run()
        {
            yield return Until(() => SidGame.I && Pl && SidUI.RootRT, 90);
            yield return new WaitForSecondsRealtime(2);
            var game = SidGame.I;
            game.NewGame("Bookstore check", new SidLook());
            yield return Until(() => game.Started && game.Mode == SidGame.GameMode.Play, 90);
            yield return new WaitForSecondsRealtime(2);
            var opened = new List<string>(); SidBookstore.OpenLink = opened.Add;
            var store = SidStore.Get(SidBookstore.StoreId); var view = SidBookstore.I;
            Check(store && store.room && view, "the Bookstore, with its own view");
            if (!store || !view) { Finish(); yield break; }
            var door = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == store.room && !SidRoom.Of(i.transform));
            game.PlaceAt(new SidSpawn { pos = store.outside.position, yaw = store.outside.eulerAngles.y + 180 });
            yield return new WaitForSecondsRealtime(1);
            game.Interact(door);
            yield return Until(() => Pl.InInterior && view.Active && game.Mode == SidGame.GameMode.Play, 10);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(view.Active, "the shop's fixed view");
            var f = view.Frame; var room = view.Room;
            yield return Shot("1-shop");
            yield return Shot("1-shop-large", 3);

            // ---- no seats, no chairs
            var all = room.GetComponentsInChildren<Transform>(true);
            Check(!room.GetComponentsInChildren<SidInteractable>(true).Any(i => i.seat) && !all.Any(t => t.name.StartsWith("furn_chair") || t.name.StartsWith("furn_armchair")), "nowhere to sit, and no chairs");

            // ---- the counter
            var counter = room.Find("Counter"); var at = f.InverseTransformPoint(counter.position);
            var exit = f.InverseTransformPoint(view.ExitDoor.transform.position);
            var till = room.GetComponentsInChildren<SidInteractable>(true).First(i => i.kind == SidKind.Shop && i.id == store.id);
            var box = counter.GetComponent<BoxCollider>(); var size = f.InverseTransformVector(counter.TransformVector(box.size));
            Check(at.z > view.HalfDepth - 2.6f && at.x > view.HalfWidth - 2.4f && Mathf.Abs(size.z) > Mathf.Abs(size.x) * 3, "the counter is at the front on the left, sideways (" + at.ToString("F2") + ", " + size.ToString("F2") + ", exit " + exit.ToString("F2") + ")");
            var kp = store.keeperSpot ? f.InverseTransformPoint(store.keeperSpot.position) : Vector3.zero;
            var kf = store.keeperSpot ? f.InverseTransformDirection(store.keeperSpot.forward) : Vector3.zero;
            Check(kp.x > at.x + .5f && kp.x < at.x + 1.2f && Mathf.Abs(kp.z - at.z) < .1f && kf.x < -.99f, "its keeper stands behind it, facing the right wall (" + kp.ToString("F2") + ", towards " + kf.ToString("F2") + ")");
            var tp = f.InverseTransformPoint(till.transform.position);
            Check(tp.x < at.x - .5f, "the customer stands in front of it (" + tp.ToString("F2") + ")");
            var daniel = SidNPC.All.FirstOrDefault(p => p && p.person != null && p.person.shop == store.id);
            if (daniel) { SidSave.State.minutes = SidWorld.TourMinutes; daniel.Replan(); yield return new WaitForSecondsRealtime(.6f); }
            Check(daniel && daniel.InsideStore && Vector3.Distance(daniel.transform.position, store.keeperSpot.position) < .2f, "Daniel is at work behind it");
            yield return Shot("1-shop-with-keeper");

            // ---- the books: named, with where a click leads, on both tables
            var books = view.TheaBooks;
            Check(books && view.Displays.Count == 2 && room.Find("Thea Dueck's collection"), "Thea Dueck's collection on two tables");
            var covers = room.Find("Thea Dueck's covers"); var shown = covers ? covers.GetComponent<MeshRenderer>() : null;
            Check(shown && shown.enabled && shown.sharedMaterial && shown.sharedMaterial.mainTexture && covers.GetComponent<MeshFilter>().sharedMesh.vertexCount == 2 * 9 * 4, "her own covers on them: six standing and three lying face up on each table");
            Check(view.Sign && view.Sign.GetComponentInChildren<TextMesh>().text.Replace("\n", " ") == SidBookstore.TheaSignText, "their sign");
            Check(SidBookstore.TheaBooksUrl == "https://www.theadueck.com/books", "the link is the author's own website");
            Check(SidLocationHud.I.Pins.pins.Any(p => p.Shown && p.data.external && p.data.target == books && p.data.choices.Length == 3), "their pin over the tables, with its three links");
            int n = 0;
            foreach (var d in view.Displays)
            {
                foreach (var spot in new[] { Vector3.zero, new Vector3(-.3f, 0, .5f), new Vector3(.3f, 0, .5f), new Vector3(0, .1f, -.5f) })
                {
                    Pl.Click.TestPointer = Cam.WorldToScreenPoint(f.TransformPoint(d.center + spot));
                    yield return null; yield return null; yield return null;
                    Check(Pl.Click.Hover == books && view.PreviewShown, "table " + (n + 1) + ": pointing at " + spot + " names the books and shows where a click leads");
                }
                if (n == 1) yield return Shot("2-pointing");
                Check(opened.Count == 0, "pointing alone opens nothing");
                Pl.Click.TestPress = true;
                yield return null; yield return null;
                Pl.Click.TestPointer = null;
                yield return Until(() => opened.Count > 0, 15);
                yield return new WaitForSecondsRealtime(.6f);
                Check(opened.Count == 1 && opened[0] == SidBookstore.TheaBooksUrl, "table " + (n + 1) + ": a click walks up and opens " + SidBookstore.TheaBooksUrl + ", once (" + opened.Count + ")");
                Check(game.Mode == SidGame.GameMode.Play && !SidWindows.HasOpen, "the game plays on behind the browser");
                opened.Clear(); n++;
                game.PlaceAt(new SidSpawn { pos = store.room.transform ? view.ExitDoor.transform.position + f.TransformDirection(new Vector3(0, -1f, -.8f)) : default, yaw = f.eulerAngles.y + 180, room = store.room, interior = true });
                yield return new WaitForSecondsRealtime(.5f);
            }
            Pl.Click.TestPointer = Cam.WorldToScreenPoint(f.TransformPoint(new Vector3(-1.6f, 0, 0)));
            yield return null; yield return null; yield return null;
            Check(Pl.Click.Hover != books && !view.PreviewShown, "pointing at the floor beside the tables does neither");
            // ---- the floor behind the shop, then the register, on foot
            var back = f.TransformPoint(new Vector3(0, 0, -4.2f));
            Pl.Click.TestPointer = Cam.WorldToScreenPoint(back); yield return null; Pl.Click.TestPress = true; yield return null; yield return null; Pl.Click.TestPointer = null;
            yield return Until(() => !Pl.Click.Active, 14);
            var off = Pl.transform.position - back; off.y = 0;
            Check(off.magnitude < .7f, "you can walk where the counter used to be (" + off.magnitude.ToString("0.0") + " m off)");
            Pl.Click.TestPointer = Cam.WorldToScreenPoint(till.transform.position); yield return null; yield return null; yield return null;
            Check(Pl.Click.Hover == till, "the register is pointed at (" + (Pl.Click.Hover ? Pl.Click.Hover.Prompt : "nothing") + ")");
            var used = new List<SidInteractable>(); SidGame.Handlers[SidKind.Shop] = used.Add;          // (the shop itself keeps opening hours)
            Pl.Click.TestPress = true; yield return null; yield return null; Pl.Click.TestPointer = null;
            yield return Until(() => used.Count > 0, 15);
            SidGame.Handlers.Remove(SidKind.Shop);
            Check(used.Count == 1 && used[0] == till, "and a click on it walks to it and uses it, once");
            yield return Shot("3-register");
            Check(errors == 0, "no errors while playing (" + errors + ")");
            Finish();
        }
    }
}
