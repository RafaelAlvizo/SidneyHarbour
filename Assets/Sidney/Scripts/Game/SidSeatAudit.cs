using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in rendered seat tour (-sidneySeatAudit): the title wall, every kind of bench, chair and sofa, and
    /// the grass. Each sit is photographed and the baked skin is checked against the seat (thighs on the surface, legs
    /// clear of the front edge and the backrest); standing up must leave the player free to walk, and the benches the
    /// garden dressing scattered must be solid. Results in Reports/Sidney/SeatAudit.</summary>
    public sealed class SidSeatAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneySeatAudit")) new GameObject("Seat audit").AddComponent<SidSeatAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "Reports", "Sidney", "SeatAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message); } };
            StartCoroutine(Run());
        }
        void Check(bool ok, string name)
        {
            results.Add((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
        }
        IEnumerator Capture(string name, float delay = 0.4f)
        {
            yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            yield return null;
        }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v.normalized; }
        static void CameraAt(Vector3 pos, Vector3 look, float fov)
        {
            SidCamera.I.Shot(pos, look, fov);
            SidCamera.I.transform.position = pos; SidCamera.I.transform.LookAt(look); SidCamera.I.cam.fieldOfView = fov;
        }
        static string Model(SidInteractable it)
        {
            var mf = it.seat.parent ? it.seat.parent.GetComponentInChildren<MeshFilter>(true) : null;
            return mf && mf.sharedMesh ? mf.sharedMesh.name : "";
        }
        static bool Under(Transform t, string name) { for (; t; t = t.parent) if (t.name == name) return true; return false; }

        /// <summary>How deep the baked body goes into the seat block (below the surface, behind the front edge) and into
        /// the backrest (behind its face, above the surface).</summary>
        static (float sink, int sunk, float lean) Overlap(SidCharacter body, Vector3 sp, Vector3 fwd, float top, float front, float back)
        {
            var right = Vector3.Cross(Vector3.up, fwd);
            float sink = 0, lean = 0; int sunk = 0;
            foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var mesh = new Mesh(); r.BakeMesh(mesh, true);
                var m = Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one);
                foreach (var v in mesh.vertices)
                {
                    var d = m.MultiplyPoint3x4(v) - sp;
                    float along = Vector3.Dot(d, fwd), side = Mathf.Abs(Vector3.Dot(d, right)), below = top - d.y;
                    if (side > 0.3f) continue;
                    if (along < front - 0.005f && along > -(back > 0 ? back : 0.3f) && below > 0 && below < 0.3f) { sink = Mathf.Max(sink, below); if (below > 0.03f) sunk++; }
                    if (back > 0 && along < -back && below < 0 && below > -0.45f) lean = Mathf.Max(lean, -back - along);
                }
                Destroy(mesh);
            }
            return (sink, sunk, lean);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            // ---- the title screen: the hero on the harbour wall
            var stage = SidMenuStage.I;
            if (stage && stage.Shown && stage.seat)
            {
                yield return Capture("00-title", 2);
                var fwd = Flat(stage.seat.forward);
                var o = Overlap(stage.Shown, stage.seat.position, fwd, stage.WallTop, stage.WallFront, -1);
                results.Add($"title wall top {stage.WallTop:F3} front {stage.WallFront:F3}: sink {o.sink:F3} ({o.sunk} verts > 3 cm)");
                Check(stage.WallFront > 0 && o.sink < 0.035f, "title hero sits on the wall, not in it");
            }
            else Check(false, "title stage shows a seated hero");

            var game = SidGame.I;
            game.NewGame("Seat verification", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            SidSave.State.minutes = 13 * 60;
            var player = SidPlayer.I; var cc = player.GetComponent<CharacterController>();

            // ---- the garden dressing's benches: solid now, and sittable where there is room
            var garden = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)
                .Where(mf => mf.sharedMesh && mf.sharedMesh.name == "furn_garden_bench" && Under(mf.transform, "Garden dressing")).ToList();
            int solid = garden.Count(mf => mf.GetComponentsInChildren<Collider>().Any(c => !c.isTrigger));
            int gardenSeats = SidInteractable.All.Count(i => i && i.kind == SidKind.Seat && i.seat && Under(i.transform, "Garden dressing"));
            results.Add("garden-dressing benches " + garden.Count + ", solid " + solid + ", seats " + gardenSeats);
            Check(garden.Count > 0 && solid == garden.Count, "every garden-dressing bench is solid");
            Check(gardenSeats > 0, "garden-dressing benches can be sat on");
            int unfitted = SidInteractable.All.Count(i => i && i.kind == SidKind.Seat && i.seat && i.seatFront <= 0);
            results.Add("seats without a known front edge: " + unfitted + " of " + SidInteractable.All.Count(i => i && i.kind == SidKind.Seat));

            // (seats in closed rooms are inactive until the room loads)
            var seats = UnityEngine.Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(i => i.kind == SidKind.Seat && i.seat && !i.occupied && (i.isActiveAndEnabled || SidRoom.Of(i.transform))).ToList();
            var tour = new List<(string name, SidInteractable seat)>();
            void Pick(string name, Func<SidInteractable, bool> which, Vector3 near)
            {
                var it = seats.Where(which).OrderBy(i => Vector3.Distance(i.seat.position, near)).FirstOrDefault();
                if (it) tour.Add((name, it)); else results.Add("no seat for " + name);
            }
            Pick("street-bench", i => Model(i) == "bench", new Vector3(-20, 0, 10));
            Pick("garden-bench", i => Under(i.transform, "Garden dressing") && i.seat.position.y < 3, Vector3.zero);
            Pick("taxi-bench", i => Model(i) == "taxi_stand", Vector3.zero);
            Pick("picnic-table", i => Model(i) == "picnic_table", Vector3.zero);
            Pick("cafe-chair", i => Model(i).StartsWith("furn_chair") && i.seat.position.y > -1, new Vector3(-118, 0, -10));
            Pick("armchair", i => Model(i).StartsWith("furn_armchair"), Vector3.zero);
            Pick("sofa", i => Model(i).StartsWith("furn_sofa"), Vector3.zero);
            Pick("shop-bench", i => Model(i) == "furn_bench", Vector3.zero);

            foreach (var (name, it) in tour)
            {
                var sp = it.seat; var fwd = Flat(sp.forward); var right = Vector3.Cross(Vector3.up, fwd);
                var room = SidRoom.Of(it.transform);
                // walk up from the open side: in front, or from behind a picnic bench (the table is in front)
                var from = name == "picnic-table" ? -fwd * 0.55f : fwd * 0.75f;
                game.PlaceAt(new SidSpawn { pos = sp.position + from + Vector3.up * 0.05f, yaw = Quaternion.LookRotation(-from).eulerAngles.y, room = room, interior = room });
                yield return new WaitForSecondsRealtime(0.8f);
                var before = player.transform.position;
                player.SitOn(it);
                CameraAt(sp.position + fwd * 2.3f + right * 1.2f + Vector3.up * 0.95f, sp.position + Vector3.up * (it.seatTop + 0.1f), 40);
                yield return Capture("seat-" + name, 3);
                var o = Overlap(player.body, sp.position, fwd, it.seatTop, it.seatFront, it.seatBack);
                results.Add($"{name}: {Model(it)} at {sp.position.ToString("F1")} top {it.seatTop:F3} front {it.seatFront:F3} back {it.seatBack:F3} | sink {o.sink:F3} ({o.sunk} verts > 3 cm) lean {o.lean:F3}");
                Check(player.SeatedOn == it, name + ": seated");
                Check(it.seatFront > 0 && o.sink < 0.035f, name + ": thighs and legs rest on the seat, not in it");
                Check(o.lean < 0.03f, name + ": back clear of the backrest");
                // and from the side, for the eye
                CameraAt(sp.position + right * 2.4f + fwd * 0.3f + Vector3.up * 0.7f, sp.position + Vector3.up * (it.seatTop + 0.1f), 38);
                yield return Capture("seat-" + name + "-side", 0.8f);
                bool floorOk = player.Navigation.Floor(before, sp.position.y, out var approach), open = floorOk && player.Navigation.CanLeave(approach);
                player.Stand();
                var stoodAt = player.transform.position;
                yield return new WaitForSecondsRealtime(0.6f);
                Check(!player.IsSeated && !it.occupied && cc.enabled && player.Navigation.Clear(player.transform.position), name + ": stands up free to walk");
                // (a test spot wedged against a coffee table is rightly traded for the nearest open floor)
                results.Add($"{name}: stood up {Vector3.Distance(stoodAt, before):F2} m from where they sat down, {Vector3.Distance(player.transform.position, stoodAt):F2} m drift after; approach floor {floorOk} open {open} home {SidHomes.Current != null}");
                if (open && player.Navigation.Clear(approach)) Check(Vector3.Distance(player.transform.position, before) < 0.6f, name + ": stands where they sat down from");
                SidCamera.I.mode = SidCamera.CamMode.Follow;
            }

            // ---- walking into a garden bench stops at it
            var bench = tour.FirstOrDefault(t => t.name == "garden-bench").seat;
            if (bench)
            {
                var sp = bench.seat.position; var fwd = Flat(bench.seat.forward);
                game.PlaceAt(new SidSpawn { pos = sp + fwd * 1.3f + Vector3.up * 0.05f, yaw = Quaternion.LookRotation(-fwd).eulerAngles.y });
                yield return new WaitForSecondsRealtime(0.5f);
                for (float t = 0; t < 1.5f; t += Time.deltaTime) { cc.Move((-fwd * 2.3f + Vector3.down) * Time.deltaTime); yield return null; }
                float left = Vector3.Dot(player.transform.position - sp, fwd);
                results.Add("walked into the garden bench: stopped " + left.ToString("F2") + " m ahead of the seat point");
                Check(left > bench.seatFront, "walking into a garden bench is blocked");
            }

            // ---- sitting on the grass
            game.PlaceAt(new SidSpawn { pos = new Vector3(-8, 0.4f, 52), yaw = 0 });
            yield return new WaitForSecondsRealtime(1);
            if (player.SitOnGround())
            {
                CameraAt(player.transform.position + player.transform.forward * 2.4f + player.transform.right * 1.4f + Vector3.up * 0.8f, player.transform.position + Vector3.up * 0.35f, 42);
                yield return Capture("seat-grass", 3);
                float floor = player.transform.position.y;
                var o = Overlap(player.body, player.transform.position - player.transform.forward * 0.3f, player.transform.forward, 0, 0.3f, -1);
                results.Add($"grass: floor {floor:F3} sink {o.sink:F3} ({o.sunk} verts > 3 cm)");
                Check(o.sink < 0.045f, "sitting on the grass rests on it, not in it");
                player.Stand(); yield return new WaitForSecondsRealtime(0.5f);
                Check(!player.IsSeated && cc.enabled, "stands up from the grass");
            }
            else Check(false, "can sit on the grass");

            Check(errors == 0, "runtime has no errors (" + errors + ")");
            results.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit(failures == 0 ? 0 : 1);
        }
    }
}
