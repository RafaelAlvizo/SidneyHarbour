using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance checks for House 1 on Bevan Avenue 270 (-sidneyHouse1Audit folder, with an isolated
    /// -sidneySaveDir): the Town Planner lot keeps its plot id, pivot and yaw with House 1 standing on it; House 1 is a
    /// buildable type with its own rooms; building it there gives the House 1 interior (starter furniture, essentials,
    /// front door in and out, a mailbox), survives a reload, and furniture laid out in a cottage is refitted.
    /// Writes checks.txt and screenshots to the folder, then quits (exit code 0 = pass).</summary>
    public sealed class SidHouse1Audit : MonoBehaviour
    {
        const string LotId = "R_-27000_-9537", TypeId = "house1", Kit = "cozy_house_12";
        readonly List<string> lines = new List<string>();
        string folder;
        int failures, errors;
        bool finished;
        SidGame Game => SidGame.I;
        SidHousing Housing => SidHousing.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyHouse1Audit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("House 1 checks").AddComponent<SidHouse1Audit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyHouse1Audit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message);
        }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(360);
            if (!finished) { Check(false, "House 1 tour completes within six minutes"); Finish(); }
        }
        void Finish()
        {
            finished = true;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        IEnumerator Fresh(string name)
        {
            if (Game.Started) { Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1); }
            Game.NewGame(name, new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing);
            if (!Playing) yield break;
            SidWorld.I.clockRunning = false;
            SidSave.State.minutes = 660;
            yield return new WaitForSecondsRealtime(1);
        }
        IEnumerator Shot(string name, Vector3? from = null, Vector3? at = null)
        {
            var cam = SidCamera.I.cam;
            if (from.HasValue) { SidCamera.I.Shot(from.Value, at.Value, 55); yield return new WaitForSecondsRealtime(1.2f); }
            else yield return new WaitForSecondsRealtime(0.8f);
            var previous = cam.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var t = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply();
            cam.targetTexture = previous; RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG()); Destroy(t);
            if (from.HasValue) { SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.Snap(); }
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            var lot = Housing ? Housing.Plot(LotId) : null;
            Check(lot != null, "plot " + LotId + " (Bevan Avenue · 270) is installed");
            if (lot == null) { Finish(); yield break; }
            var house = lot.existingHouse;
            Check(house && house.name == Kit, "the lot's house is House 1 (" + (house ? house.name : "none") + ")");
            if (house)
            {
                var p = house.transform.position;
                Check(Mathf.Abs(p.x + 270f) < 0.01f && Mathf.Abs(p.z + 95.368f) < 0.01f && Mathf.Abs(Mathf.DeltaAngle(house.transform.eulerAngles.y, 0)) < 0.1f && (house.transform.localScale - Vector3.one).sqrMagnitude < 1e-6f,
                    "House 1 stands on the original pivot (-270.00, -95.37), yaw 0, unscaled (" + p.ToString("F3") + ", yaw " + house.transform.eulerAngles.y.ToString("F1") + ")");
            }
            Check(Mathf.Abs(lot.center.x + 270f) < 0.01f && Mathf.Abs(lot.center.y + 97.948f) < 0.01f && Mathf.Abs(lot.yaw) < 0.01f && Mathf.Abs(lot.size.x - 11.4f) < 0.01f && Mathf.Abs(lot.size.y - 13.2f) < 0.01f,
                "the plot frame is unchanged (centre " + lot.center.ToString("F3") + ", size " + lot.size.ToString("F2") + ", yaw " + lot.yaw + ")");
            Check(lot.existingYard.All(g => g) && !lot.existingYard.Any(g => g.name.StartsWith("flowerbed")), "the planner's flowerbeds are gone from the yard");
            Check(Housing.AuthoredMailbox(lot) == null, "the planner's mailbox post is gone (the house brings its own when someone lives there)");
            var type = Housing.Type(TypeId);
            Check(type != null && type.prefab && type.prefab.name == Kit && type.interior == TypeId, "House 1 is a buildable type with its own interior (" + (type != null ? type.label + ", " + type.interior : "missing") + ")");
            Check(lot.types.Contains(TypeId) && type != null && lot.Fits(type), "Bevan Avenue · 270 offers House 1 (" + string.Join("/", lot.types) + ")");
            Check(lot.interiors.Count == 2 && lot.InteriorFor("cottage") != null && lot.InteriorFor(TypeId) != null, "the lot has both interior plans (" + string.Join(", ", lot.interiors.Select(i => i.kind)) + ")");
            int online = Housing.plots.Count(p => Housing.OnlinePlot(p));
            Check(online >= 124 && Housing.OnlinePlot(lot), "online towns keep every lot that takes all the houses (" + online + "), this one included");
            Check(Housing.plots.All(p => p.types.All(id => Housing.Type(id) != null)), "every offered house type exists");

            // ---- a new life: build House 1 on the lot
            yield return Fresh("House 1 test");
            Check(Playing, "fresh adventure starts");
            if (!Playing) { Finish(); yield break; }
            Check(Housing.Availability(LotId) == SidHousing.PlotAvailability.Available, "the lot is free to choose (" + Housing.Availability(LotId) + ")");
            Check(Housing.TestClaim(LotId, TypeId), "House 1 is built on Bevan Avenue · 270");
            var home = Housing.Mine;
            Check(home != null && home.plot == lot && home.type == type && home.model && home.model.name == Kit, "your house is House 1 on the lot");
            if (home == null) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(1);
            Check(lot.InteriorKind == TypeId && lot.frame == lot.InteriorFor(TypeId).frame && lot.frame.gameObject.activeSelf && !lot.InteriorFor("cottage").frame.gameObject.activeSelf,
                "the lot uses House 1's rooms (the cottage plan is switched off)");
            var s = SidSave.State; var h = s.houses[0];
            var starter = Housing.starter.Count(p => p.interior == TypeId);
            Check(h.items.Count == starter && starter > 0 && h.layout == TypeId, "House 1's starter furniture is in (" + h.items.Count + " of " + starter + ", layout '" + h.layout + "')");
            foreach (var need in new[] { "bed", "stove", "sink", "fridge", "sewing" })
                Check(h.items.Any(p => SidCatalog.Get(p.item)?.essential == need), "the home has its " + need);
            var layout = lot.frame.GetComponent<SidInteriorLayout>();
            Check(layout && layout.houseType == TypeId && layout.roomNames.SequenceEqual(new[] { "Living room", "Kitchen", "Bedroom" }), "House 1's plan: living room, kitchen, bedroom");
            var fits = typeof(SidHousing).GetMethod("FitsLayout", BindingFlags.NonPublic | BindingFlags.Static);
            var bad = h.items.Where(p => p.mount != "surface" && !(bool)fits.Invoke(null, new object[] { layout, p, SidCatalog.Get(p.item) })).Select(p => p.item).ToList();
            Check(bad.Count == 0, "every starter piece stands in a room, through no wall and clear of the doors" + (bad.Count > 0 ? ": " + string.Join(", ", bad) : ""));
            Check(home.door && home.mailbox && home.mailbox.transform.position.y > -5 && lot.Contains(home.mailbox.transform.position, 0.5f), "the house has its front door and a mailbox on the lot");
            Check(home.door && Vector3.Distance(home.door.transform.position, lot.World(0, 0)) < lot.size.y, "the front door faces Bevan Avenue");
            var front = lot.World(-7f, lot.size.y / 2 + 9f, lot.groundY + 4.5f);
            yield return Shot("01-house1-front", front, lot.World(0, 0, lot.groundY + 2f));
            yield return Shot("02-house1-back", lot.World(6f, -lot.size.y / 2 - 9f, lot.groundY + 5f), lot.World(0, -3f, lot.groundY + 2f));

            Check(Housing.TestEnter(), "the front door opens");
            yield return Until(() => Playing && Housing.InsideHouse, 6);
            Check(Housing.InsideHouse && SidHome.HomeHere() == home.ctx && home.ctx.frame == lot.InteriorFor(TypeId).frame, "inside House 1's rooms; decorating applies to them");
            Check(SidHome.PieceCount == h.items.Count, "every piece of furniture stands in the rooms (" + SidHome.PieceCount + ")");
            var f = lot.frame;
            yield return Shot("03-living-room", f.TransformPoint(new Vector3(-4.6f, 1.6f, -4.2f)), f.TransformPoint(new Vector3(3.0f, 0.9f, -1.6f)));
            yield return Shot("04-front-wall", f.TransformPoint(new Vector3(0.3f, 1.6f, 0.2f)), f.TransformPoint(new Vector3(0, 1.2f, -4.6f)));
            yield return Shot("05-kitchen", f.TransformPoint(new Vector3(-1.9f, 1.6f, 1.2f)), f.TransformPoint(new Vector3(-4.0f, 1.2f, 4.6f)));
            yield return Shot("06-bedroom", f.TransformPoint(new Vector3(-1.2f, 1.6f, 1.3f)), f.TransformPoint(new Vector3(2.4f, 1.0f, 4.6f)));
            Check(Housing.TestExit(), "and back out");
            yield return Until(() => Playing && !Housing.InsideHouse, 6);
            Check(!Housing.InsideHouse && SidPlayer.I && lot.Contains(SidPlayer.I.transform.position, 3f), "out on the front path");

            Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1);
            Game.Continue(); yield return Until(() => Playing); yield return new WaitForSecondsRealtime(1);
            Check(Playing && Housing.Mine != null && Housing.Mine.plot.id == LotId && Housing.Mine.type.id == TypeId && lot.InteriorKind == TypeId && SidSave.State.houses[0].items.Count == starter,
                "after reloading, House 1 and its furniture are still there");

            // ---- furniture arranged in a cottage, brought into House 1: what no longer fits goes to the bag, essentials move
            var cottage = new SidHouse { plotId = LotId, type = "primrose", seeded = true, interior = SidHouseInterior.Version };
            foreach (var p in Housing.starter.Where(p => string.IsNullOrEmpty(p.interior)))
                cottage.items.Add(new SidPlaced { uid = System.Guid.NewGuid().ToString("N"), item = p.item, local = true, lx = p.x, ly = p.y, lz = p.z, lyaw = p.yaw, mount = string.IsNullOrEmpty(p.mount) ? "floor" : p.mount });
            int before = cottage.items.Count, bagBefore = SidSave.State.inventory.Sum(i => i.count);
            typeof(SidHousing).GetMethod("Refit", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(Housing, new object[] { cottage, lot, TypeId });
            int bagged = SidSave.State.inventory.Sum(i => i.count) - bagBefore;
            var stillBad = cottage.items.Where(p => p.mount != "surface" && string.IsNullOrEmpty(SidCatalog.Get(p.item)?.essential) && !(bool)fits.Invoke(null, new object[] { layout, p, SidCatalog.Get(p.item) })).Select(p => p.item).ToList();
            Check(stillBad.Count == 0 && cottage.items.Count + bagged == before, "a cottage's furniture refits into House 1 (" + cottage.items.Count + " kept, " + bagged + " to the bag)" + (stillBad.Count > 0 ? ": " + string.Join(", ", stillBad) : ""));
            foreach (var need in new[] { "bed", "stove", "sink", "fridge", "sewing" })
                Check(cottage.items.Any(p => SidCatalog.Get(p.item)?.essential == need), "the refitted home keeps its " + need);

            Check(errors == 0, "no Unity errors or exceptions");
            Finish();
        }
    }
}
