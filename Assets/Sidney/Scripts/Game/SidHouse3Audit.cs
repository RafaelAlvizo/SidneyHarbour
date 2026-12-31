using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance checks for House 3 (-sidneyHouse3Audit folder, with an isolated -sidneySaveDir): the Town
    /// Planner's Bevan Avenue 288 lot holds House 3 on its own pivot (-288.20, -144.99), yaw 180, its plot id unchanged
    /// (R_-28820_-14499) and its frame measured again round the wider house between the old garden fences; the planner's
    /// removals and the hedge across the driveway are gone and the house has its own front path and driveway; House 3 is a
    /// buildable two-lot type with its own rooms on two floors (curved stairs, French doors) and a garage of its own; building
    /// it gives the empty house (bed, dresser, TV) shown room by room, with E through every inner door and up and down the
    /// stairs; foundations never lie level with the lawn; it survives a reload; House 2 next door is untouched; on an
    /// ordinary pair of lots it takes both.  Writes checks.txt and screenshots to the folder, then quits (0 = pass).</summary>
    public sealed class SidHouse3Audit : MonoBehaviour
    {
        const string LotId = "R_-28820_-14499", TypeId = "house3", Kit = "cozy_house_14";
        const string House2Lot = "R_-26102_-14576";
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
            if (SidSave.Arg("-sidneyHouse3Audit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("House 3 checks").AddComponent<SidHouse3Audit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyHouse3Audit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message + (type == LogType.Exception ? " " + stack.Split('\n').FirstOrDefault() : ""));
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
            yield return new WaitForSecondsRealtime(480);
            if (!finished) { Check(false, "House 3 tour completes within eight minutes"); Finish(); }
        }
        void Finish()
        {
            if (finished) return;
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
            SidSave.State.coins += 80000;                 // (House 3, 77,000 coins, costs more than a new life's welcome deed covers)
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
        /// <summary>Town props of this name standing within r of a point (the planner's removals must be gone).</summary>
        static int PropsNear(string name, float x, float z, float r = 0.8f)
        {
            var props = GameObject.Find("Sidney (town)")?.transform.Find("Props");
            if (!props) return 0;
            return props.Cast<Transform>().Count(t => t.gameObject.activeInHierarchy && t.name == name && new Vector2(t.position.x - x, t.position.z - z).magnitude < r);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            // ---- the Town Planner lot: House 3 on Bevan Avenue 288's own pivot, the plot id unchanged
            var lot = Housing ? Housing.Plot(LotId) : null;
            Check(lot != null, "plot " + LotId + " is installed, its id unchanged" + (lot != null ? " ('" + lot.label + "')" : ""));
            if (lot == null) { Finish(); yield break; }
            Check(!Housing.renamed.Any(r => r.from == LotId || r.to == LotId), "no save is moved: the lot keeps its id (" + Housing.renamed.Count + " renames, all House 2's)");
            var house = lot.existingHouse;
            Check(house && house.name == Kit, "the lot's house is House 3 (" + (house ? house.name : "none") + ")");
            if (house)
            {
                var p = house.transform.position;
                Check(Mathf.Abs(p.x + 288.20f) < 0.02f && Mathf.Abs(p.z + 144.99f) < 0.02f && Mathf.Abs(Mathf.DeltaAngle(house.transform.eulerAngles.y, 180)) < 0.1f && (house.transform.localScale - Vector3.one).sqrMagnitude < 1e-6f,
                    "House 3's front wall centre stands on the pivot (-288.20, -144.99), yaw 180, facing south, unscaled (" + p.ToString("F3") + ", yaw " + house.transform.eulerAngles.y.ToString("F1") + ")");
                Check(house.transform.Find(SidHouseGrounding.ApproachName), "it has its own front path and driveway to the pavement");
                var back = house.transform.TransformPoint(new Vector3(0, 0, -8.5f));
                Check(back.z > p.z + 8.4f, "its body runs north from the front wall (back wall at z " + back.z.ToString("F2") + ")");
            }
            var story = GameObject.Find("Sidney (town)")?.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Storybook buildings");
            var onPivot = story ? story.Cast<Transform>().Where(t => new Vector2(t.position.x + 288.2f, t.position.z + 144.99f).magnitude < 0.1f).Select(t => t.name).ToList() : new List<string>();
            Check(onPivot.Count == 1 && onPivot[0] == Kit, "the old house (cozy_house_2) is gone; only House 3 stands there (" + string.Join(", ", onPivot) + ")");
            float west = lot.center.x - lot.size.x / 2, east = lot.center.x + lot.size.x / 2;
            Check(Mathf.Abs(lot.center.x + 288.20f) < 0.05f && lot.size.x > 15.76f && west > -297.0f && east < -279.0f && Mathf.Abs(lot.size.y - 13.2f) < 0.01f && Mathf.Abs(lot.yaw - 180) < 0.01f,
                "the plot frame is measured round the wider house, between the old garden fences at x -297.0 and -279.0 (x " + west.ToString("F2") + ".." + east.ToString("F2") + ", size " + lot.size.ToString("F2") + ", yaw " + lot.yaw + ")");
            foreach (var (name, x, z) in new[] { ("flowerbed_long", -283.26f, -145.18f), ("flowerbed_long", -293.51f, -145.27f), ("shrub", -285.82f, -148.85f), ("shrub", -292.52f, -148.25f),
                ("garden_tree", -283.03f, -148.50f), ("mailbox_post", -286.9f, -151.9f), ("street_tree", -291.3f, -150.75f), ("hedge", -283.575f, -151.65f) })
                Check(PropsNear(name, x, z) == 0, "removed: " + name + " at (" + x.ToString("F2") + ", " + z.ToString("F2") + ")");
            Check(Housing.AuthoredMailbox(lot) == null, "no old mailbox post is borrowed (the house brings its own when someone lives there)");
            var two = Housing.Plot(House2Lot);
            Check(two != null && two.existingHouse && two.existingHouse.name == "cozy_house_13" && Mathf.Abs(two.size.x - 29.69f) < 0.05f,
                "House 2 next door is untouched (" + (two != null ? two.id + ", " + two.size.ToString("F2") : "missing") + ")");
            var type = Housing.Type(TypeId);
            Check(type != null && type.prefab && type.prefab.name == Kit && type.interior == TypeId && type.lots == 2 && type.HasDrive && type.HasGarage && type.hasBackDoor,
                "House 3 is a buildable two-lot type with its own interior, a garage, a driveway and a back door (" + (type != null ? type.label + ", " + type.lots + " lots, " + type.price + " coins" : "missing") + ")");
            if (type == null) { Finish(); yield break; }
            Check(lot.types.Contains(TypeId) && lot.Fits(type) && !lot.Pairs(type), "Bevan Avenue 288 offers House 3 on its own ground (" + string.Join("/", lot.types) + ")");
            Check(lot.InteriorFor(TypeId) != null && lot.InteriorFor("cottage") != null, "the lot has House 3's rooms beside the cottage plan (" + string.Join(", ", lot.interiors.Select(i => i.kind)) + ")");
            int online = Housing.plots.Count(p => Housing.OnlinePlot(p));
            Check(online >= 123 && Housing.OnlinePlot(lot), "online towns: " + online + " lots take every one-lot house, this one included");
            var pairs = Housing.plots.Where(p => !string.IsNullOrEmpty(p.partner) && p.types.Contains(TypeId)).ToList();
            Check(pairs.Count > 0 && pairs.All(p => Housing.Plot(p.partner) != null && p.Site(type).Fits(type) && p.InteriorFor(TypeId) != null),
                pairs.Count + " lots offer House 3 with a neighbour lot, each with House 3's rooms");
            Check(Housing.plots.Where(p => p.types.Contains(TypeId)).All(p => p.Takes(type) && p.InteriorFor(TypeId) != null), "every lot offering House 3 has the room for it and its rooms");
            Check(Housing.plots.Where(p => p.InteriorFor(TypeId) != null).All(p => p.types.Contains(TypeId)), "no lot carries House 3's rooms without offering it");

            // ---- a new life: House 3 on Bevan Avenue 288
            yield return Fresh("House 3 test");
            Check(Playing, "fresh adventure starts");
            if (!Playing) { Finish(); yield break; }
            Check(Housing.Availability(LotId) == SidHousing.PlotAvailability.Available && Housing.TypesFor(lot).Contains(type), "the lot is free to choose and offers House 3");
            Check(Housing.TestClaim(LotId, TypeId), "House 3 is built on the lot");
            var home = Housing.Mine;
            Check(home != null && home.plot == lot && home.type == type && home.model && home.model.name == Kit, "your house is House 3 on the lot");
            if (home == null) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(1);
            var hp0 = home.root.transform.position;
            Check(Mathf.Abs(hp0.x + 288.20f) < 0.05f && Mathf.Abs(Mathf.DeltaAngle(home.root.transform.eulerAngles.y, 180)) < 0.1f, "it stands centred on the lot, facing south (" + hp0.ToString("F2") + ")");
            Check(lot.InteriorKind == TypeId && lot.frame == lot.InteriorFor(TypeId).frame && lot.frame.gameObject.activeSelf && !lot.InteriorFor("cottage").frame.gameObject.activeSelf,
                "the lot uses House 3's rooms (the cottage plan is switched off)");
            var s = SidSave.State; var h = s.houses[0];
            Check(h.items.Select(p => p.item).OrderBy(x => x).SequenceEqual(new[] { "furn_bed_double", "furn_dresser", SidHomeEssentials.TvItem, SidDoormat.Item }.OrderBy(x => x)) && h.layout == TypeId,
                "House 3 starts empty but for the bed and the dresser (" + string.Join(", ", h.items.Select(p => p.item)) + ")");
            var layout = lot.frame.GetComponent<SidInteriorLayout>();
            Check(layout && layout.houseType == TypeId && layout.roomNames.SequenceEqual(new[] { "Living room", "Kitchen", "Gallery", "Bedroom", "Stitching room", "Upstairs hall" }),
                "House 3's plan: living room, kitchen and gallery downstairs; bedroom, stitching room and hall upstairs; no garage room (" + (layout ? string.Join(", ", layout.roomNames) : "none") + ")");
            Check(lot.frame.Cast<Transform>().Where(t => t.name.StartsWith("Fixtures")).All(t => !t.gameObject.activeSelf)
                && SidSave.State.houses[0].items.Any(p => p.item == SidHomeEssentials.TvItem), "the built-in TV is retired: the home's TV is a piece of furniture (SH-068)");
            Check(layout && layout.overhead.Count == 6, "six drum pendants hang from the ceilings (" + (layout ? layout.overhead.Count : 0) + ")");
            var fits = typeof(SidHousing).GetMethod("FitsLayout", BindingFlags.NonPublic | BindingFlags.Static);
            var bad = h.items.Where(p => p.mount != "surface" && !(bool)fits.Invoke(null, new object[] { layout, p, SidCatalog.Get(p.item) })).Select(p => p.item).ToList();
            Check(bad.Count == 0, "the bed and the dresser stand in the bedroom, through no wall and clear of the doors" + (bad.Count > 0 ? ": " + string.Join(", ", bad) : ""));
            var spots = Housing.starter.Where(p => p.interior == TypeId && p.spotOnly).ToList();
            var badSpots = spots.Where(p => !(bool)fits.Invoke(null, new object[] { layout, new SidPlaced { item = p.item, local = true, lx = p.x, ly = p.y, lz = p.z, lyaw = p.yaw, mount = "floor" }, SidCatalog.Get(p.item) })).Select(p => p.item).ToList();
            Check(spots.Count == 4 && badSpots.Count == 0, "the essentials' places (kitchen, stitching room) are free" + (badSpots.Count > 0 ? ": " + string.Join(", ", badSpots) : ""));
            Check(home.door && home.mailbox && home.mailbox.transform.position.y > -5 && lot.Contains(home.mailbox.transform.position, 0.5f), "the house has its front door and a mailbox on the lot");
            Check(home.root.transform.Find("Garden path"), "its front path and driveway are laid");
            yield return Shot("04-your-house3", lot.World(-7f, lot.size.y / 2 + 11f, lot.groundY + 5.5f), home.root.transform.position + Vector3.up * 3f);

            Check(Housing.TestEnter(), "the front door opens");
            yield return Until(() => Playing && Housing.InsideHouse, 6);
            Check(Housing.InsideHouse && SidHome.HomeHere() == home.ctx && home.ctx.frame == lot.InteriorFor(TypeId).frame, "inside House 3's rooms; decorating applies to them");
            var f = lot.frame; var view = f.GetComponent<SidRoomView>();
            Check(view && view.isActiveAndEnabled && view.Current == 2, "House 3 is shown room by room, starting in the gallery by the front door (" + (view ? view.CurrentName : "no view") + ")");
            if (!view) { Finish(); yield break; }
            ShowsOnly(view, 2);
            yield return Shot("05-gallery");
            var doorAt = f.TransformPoint(new Vector3(2.8f, 1.0f, -7.75f));
            bool shut = Physics.Raycast(doorAt, f.right, out var hit, 1.0f, ~0, QueryTriggerInteraction.Ignore);
            Check(shut && hit.collider.name == "Wall", "no door from the gallery into the garage: the wall is whole (" + (shut ? hit.collider.name : "nothing") + ")");
            Check(!view.doors.Any(d => d && d.Prompt != null && d.Prompt.Contains("Garage")), "no way into the garage from inside the house");
            Check(SidDecor.IsValidAt("furn_plant_small", new Vector3(-1.0f, 0, 2.6f), 0) == "Go into that room to decorate it", "from the gallery the bedroom upstairs can't be decorated");
            yield return Through(view, "Enter · Living room", 0);
            yield return Shot("06-living-room");
            yield return Through(view, "Enter · Kitchen", 1);
            yield return Shot("07-kitchen");
            yield return Through(view, "Enter · Gallery", 2);
            yield return Shot("05b-gallery-stairs", f.TransformPoint(new Vector3(-0.6f, 1.6f, -7.6f)), f.TransformPoint(new Vector3(2.0f, 1.2f, -2.0f)));
            yield return Through(view, "Go upstairs", 5);
            yield return Shot("09-upstairs-hall");
            yield return Through(view, "Enter · Bedroom", 3);
            var bedUid = h.items.First(p => p.item == "furn_bed_double").uid;
            Check(Visible(bedUid), "the bed shows in the bedroom");
            yield return Shot("10-bedroom");
            yield return Through(view, "Enter · Stitching room", 4);
            Check(!Visible(bedUid), "and not from the stitching room");
            yield return Shot("11-stitching-room");
            yield return Through(view, "Enter · Bedroom", 3);
            yield return Through(view, "Enter · Upstairs hall", 5);
            yield return Through(view, "Go downstairs", 2);
            Check(Housing.TestExit(), "and back out through the front door");
            yield return Until(() => Playing && !Housing.InsideHouse, 6);
            Check(!Housing.InsideHouse && SidPlayer.I && lot.Contains(SidPlayer.I.transform.position, 3f), "out on the front path");

            // ---- the back door (French doors): in from the lawn behind the house; from inside it leads out into the garden
            var root = home.root.transform;
            Check(home.backDoor && home.backDoor.Prompt == "Enter house", "the back door has its E prompt outside (" + (home.backDoor ? home.backDoor.Prompt : "none") + ")");
            Check(Housing.TestEnterBack(), "the back door opens");
            yield return Until(() => Playing && Housing.InsideHouse, 6);
            Check(Housing.InsideHouse && view.Current == 2 && f.InverseTransformPoint(SidPlayer.I.transform.position).z > -2.6f,
                "in through the back door: in the gallery by the French doors (" + view.CurrentName + ")");
            yield return Shot("13-gallery-from-the-back-door");
            Check(Housing.TestExitBack(), "and out through the back door");
            yield return Until(() => Playing && SidHomeGarden.InGarden, 6);
            Check(SidHomeGarden.InGarden && SidHomeGarden.Current == SidHomeGarden.Own && SidHomeGarden.Own.type == type,
                "the back door leads out into the house's garden (" + (SidHomeGarden.Current != null ? SidHomeGarden.Current.Label : "none") + ")");
            SidGame.I.Interact(SidHomeGarden.Own.space.door);
            yield return Until(() => Playing && Housing.InsideHouse, 6);
            Check(Housing.InsideHouse && view.Current == 2, "and back in from the garden, by the French doors (" + view.CurrentName + ")");
            Check(Housing.TestExit(), "out through the front door again");
            yield return Until(() => Playing && !Housing.InsideHouse, 6);

            // ---- the garage, a room of its own off the driveway: no prompts, its door opens as you come up to it and shuts
            //      once you have gone; inside, the camera looks in from the driveway; a car fits in through it
            var g = home.garage;
            Check(g && g.Operable && g.shut && g.shut.enabled && !g.Open, "the garage door is shut while you are away (" + (g ? (g.Open ? "open" : "shut") : "no garage door") + ")");
            Check(!home.root.GetComponentsInChildren<SidInteractable>(true).Any(i => i.kind == SidKind.Garage), "it has no E prompt: it works by itself");
            if (g)
            {
                var gd = type.garageDoor; float cx = (gd.x + gd.y) / 2;
                var outside = root.TransformPoint(new Vector3(cx, 0.95f, gd.z + 2.5f));
                bool Blocked() => Physics.BoxCastAll(outside, new Vector3(0.95f, 0.7f, 0.3f), -root.forward, root.rotation, 5.6f, ~0, QueryTriggerInteraction.Ignore)
                    .Any(bh => !SidHouseGrounding.IsGround(bh.collider) && !(bh.collider is CharacterController) && !bh.collider.GetComponentInParent<SidPlayer>() && !bh.collider.GetComponentInParent<SidVehicle>());
                Vector3 At(float z) => root.TransformPoint(new Vector3(cx, 0.05f, z));
                string Where() => "you at " + root.InverseTransformPoint(SidPlayer.I.transform.position).ToString("F1") + (SidVehicle.Player ? ", car at " + root.InverseTransformPoint(SidVehicle.Player.transform.position).ToString("F1") : "")
                    + ", driving " + (SidVehicle.Driving ? SidVehicle.Driving.name : "none") + ", held by '" + g.HeldBy + "'";
                Check(Blocked(), "shut, nothing gets into the garage");
                SidPlayer.I.Teleport(At(gd.z + 7f), root.eulerAngles.y + 180, null);
                yield return new WaitForSecondsRealtime(1.0f);
                Check(!g.Open, "out on the driveway, 7 m from the door, it stays shut");
                SidPlayer.I.Teleport(At(gd.z + 1.8f), root.eulerAngles.y + 180, null);
                yield return new WaitForSecondsRealtime(1.6f);
                var leafBottom = root.InverseTransformPoint(g.leaf.TransformPoint(Vector3.down * 2.2f));
                Check(g.Open && g.Amount > 0.99f && !g.shut.enabled && leafBottom.z < gd.z - 1.5f, "walking up to it, it swings up into the garage by itself (bottom edge " + leafBottom.ToString("F1") + ")");
                Check(!Blocked(), "open, a car-sized box goes 5.6 m into the garage without touching anything");
                yield return Shot("14-garage-open");
                SidPlayer.I.Teleport(At(gd.z - 3.3f), root.eulerAngles.y + 180, null);
                yield return new WaitForSecondsRealtime(2.2f);
                var camAt = root.InverseTransformPoint(SidCamera.I.transform.position);
                var camLook = root.InverseTransformDirection(SidCamera.I.transform.forward);
                Check(g.Open && g.InGarage(SidPlayer.I.transform.position), "in the garage, the door stays open");
                Check(SidCamera.I.GarageView && camAt.z > gd.z + 2f && camAt.y > 2f && camLook.z < -0.8f,
                    "and the camera looks in from the driveway, in front of the door (" + camAt.ToString("F1") + ", looking " + camLook.ToString("F2") + ")");
                Check(!home.root.GetComponentsInChildren<SidInteractable>(true).Any(i => i.isActiveAndEnabled && g.InGarage(i.transform.position)),
                    "there is no door from the garage into the house");
                yield return Shot("08-in-the-garage");
                SidPlayer.I.Teleport(At(gd.z + 8f), root.eulerAngles.y + 180, null);
                yield return new WaitForSecondsRealtime(2.6f);
                Check(!g.Open && g.Amount < 0.01f && g.shut.enabled && Blocked(), "walking away, it shuts by itself");
                Check(!SidCamera.I.GarageView, "and the camera follows you as usual again");
                var car = SidVehicle.Player;
                if (car)
                {
                    SidPlayer.I.Teleport(At(gd.z + 12f), root.eulerAngles.y + 180, null);
                    var was = (car.transform.position, car.transform.rotation);
                    var body = car.GetComponent<Rigidbody>(); bool kinematic = body && body.isKinematic; if (body) body.isKinematic = true;
                    car.transform.SetPositionAndRotation(root.TransformPoint(new Vector3(cx, 0.4f, gd.z + 4.5f)), Quaternion.Euler(0, root.eulerAngles.y + 180, 0));
                    var before = SidVehicle.Driving; SidVehicle.Driving = car;
                    yield return new WaitForSecondsRealtime(0.5f);
                    Check(g.Open, "driving up the driveway opens the garage by itself");
                    car.transform.SetPositionAndRotation(root.TransformPoint(new Vector3(cx, 0.4f, gd.z - 3.6f)), Quaternion.Euler(0, root.eulerAngles.y + 180, 0));
                    Physics.SyncTransforms();
                    yield return new WaitForSecondsRealtime(2.2f);
                    Check(g.Open && SidCamera.I.GarageView, "driven in, the door stays open and the camera looks in from the driveway (" + Where() + ")");
                    SidVehicle.Driving = before;
                    SidPlayer.I.Teleport(At(gd.z + 12f), root.eulerAngles.y + 180, null);
                    yield return new WaitForSecondsRealtime(2.6f);
                    Check(!g.Open && g.shut.enabled, "the car parked inside and you gone, it shuts (" + Where() + ")");
                    car.transform.SetPositionAndRotation(was.Item1, was.Item2);
                    if (body) body.isKinematic = kinematic;
                    Physics.SyncTransforms();
                    yield return new WaitForSecondsRealtime(1.0f);
                }
            }
            // ---- nothing bare beside the walls: the foundations lie under the main body and the garage only
            var support = SidHouseGrounding.Measure(lot.Site(type), type);
            var corner = new Vector3((type.garageDoor.x + type.garageDoor.y) / 2, -0.1f, -8.0f);      // behind the garage, beside the main body
            Check(support.foundations.Count >= 3 && !support.foundations.Any(b => b.Contains(corner)), "no foundation lies on the lawn behind the garage (" + support.foundations.Count + " foundation boxes)");
            float top = support.foundations.Max(b => b.max.y);
            var besideSteps = new Vector3((type.stepsX.y + type.deckX.y) / 2, -0.1f, (type.stepsFront + 1.95f) / 2);
            Check(top <= -0.015f && !support.foundations.Any(b => b.Contains(besideSteps)),
                "foundations stop under the lawn (highest top " + top.ToString("F3") + " m) and none lies beside the porch steps");
            var town = house ? house.transform.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(SidHouseGrounding.SupportName, System.StringComparison.Ordinal)) : null;
            var townTops = town ? town.Cast<Transform>().Where(t => t.name == "Foundation").Select(t => t.localPosition.y + t.localScale.y / 2).ToList() : new List<float>();
            Check(townTops.Count > 0 && townTops.All(y => y <= -0.015f), "the town's House 3 too (" + townTops.Count + " foundations, highest top " + (townTops.Count > 0 ? townTops.Max().ToString("F3") : "-") + ")");

            Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1);
            Game.Continue(); yield return Until(() => Playing); yield return new WaitForSecondsRealtime(1);
            Check(Playing && Housing.Mine != null && Housing.Mine.plot.id == LotId && Housing.Mine.type.id == TypeId && lot.InteriorKind == TypeId && SidSave.State.houses[0].items.Count == 3,
                "after reloading, House 3 and its furniture are still there");

            // ---- a save from before: a house on this lot stays on it (its id did not change)
            var migrate = typeof(SidHousing).GetMethod("Migrate", BindingFlags.NonPublic | BindingFlags.Instance);
            var old = new SidState(); old.houses = new List<SidHouse> { new SidHouse { plotId = LotId, type = "primrose", seeded = true, interior = SidHouseInterior.Version } };
            old.activeHome = LotId; old.neighbors = new List<SidNeighbor>();
            migrate.Invoke(Housing, new object[] { old });
            Check(old.houses.Count == 1 && old.houses[0].plotId == LotId && old.activeHome == LotId, "a save with a house on " + LotId + " still lives there (" + (old.houses.Count > 0 ? old.houses[0].plotId : "evicted") + ")");

            // ---- House 3 on an ordinary pair of lots: it takes both
            yield return Fresh("House 3 pair test");
            var pair = pairs.Where(p => p.id != LotId && Housing.Availability(p.id) == SidHousing.PlotAvailability.Available && Housing.PartnerFree(p))
                .OrderByDescending(p => p.pairYard.Any(y => y && y.name.StartsWith("Two-lot divider")) ? 2 : 0).ThenByDescending(p => Housing.Plot(p.partner).existingHouse ? 1 : 0).FirstOrDefault();
            Check(pair != null, "a free pair of lots offers House 3 (" + (pair != null ? pair.id + " + " + pair.partner : "none") + ")");
            if (pair != null)
            {
                var partner = Housing.Plot(pair.partner);
                Check(Housing.TypesFor(pair).Contains(type), "House 3 is in the lot's list while its neighbour is free");
                Check(Housing.TestClaim(pair.id, TypeId), "House 3 is built on " + pair.label + " and " + partner.label);
                var mine = Housing.Mine;
                yield return new WaitForSecondsRealtime(1);
                var site = pair.Site(type);
                Check(mine != null && mine.model && Vector3.Distance(Flat(mine.root.transform.position), Flat(site.HousePosition(type, 0))) < 0.05f && site != pair,
                    "it stands in the middle of both lots (" + (mine != null ? mine.root.transform.position.ToString("F2") : "-") + ")");
                Check(Housing.Availability(partner.id) == SidHousing.PlotAvailability.PlayerHome && Housing.CoveredBy(partner) == pair, "the neighbour lot is part of your house now");
                Check(!(partner.existingHouse && partner.existingHouse.activeSelf) && !SidSave.State.neighbors.Any(n => n.plotId == partner.id) && Housing.StandingRoot(partner.id) == null,
                    "the neighbour lot shows no house or resident of its own");
                Check(pair.pairYard.All(y => !y || !y.activeSelf), "what stood between the two lots makes way (" + string.Join(", ", pair.pairYard.Where(y => y).Select(y => y.name)) + ")");
                yield return Shot("12-pair-house3", site.World(-7f, site.size.y / 2 + 11f, site.groundY + 6f), mine != null ? mine.root.transform.position + Vector3.up * 3f : site.World(0, 0));
                // the town's own House 3 on Bevan Avenue 288, now that the neighbours have moved in
                Check(house && house.activeSelf, "Bevan Avenue 288's House 3 stands for its residents");
                if (house)
                {
                    var hp = house.transform;
                    yield return Shot("01-town-house3-front", hp.TransformPoint(new Vector3(0f, 4.5f, 16f)), hp.TransformPoint(new Vector3(0, 3.2f, 0)));
                    yield return Shot("02-town-house3-three-quarter", hp.TransformPoint(new Vector3(-14f, 9f, 12f)), hp.TransformPoint(new Vector3(0, 2.5f, -3f)));
                    yield return Shot("03-town-house3-back", hp.TransformPoint(new Vector3(4f, 6f, -21f)), hp.TransformPoint(new Vector3(0, 3f, -5f)));
                    yield return Shot("03b-town-house3-street", hp.TransformPoint(new Vector3(9f, 11f, 22f)), hp.TransformPoint(new Vector3(-4f, 1.5f, -2f)));
                }
                Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1);
                Game.Continue(); yield return Until(() => Playing); yield return new WaitForSecondsRealtime(1);
                Check(Playing && Housing.Mine != null && Housing.Mine.plot == pair && Housing.CoveredBy(partner) == pair && !(partner.existingHouse && partner.existingHouse.activeSelf),
                    "after reloading, House 3 still takes both lots");
            }

            Check(errors == 0, "no Unity errors or exceptions");
            Finish();
        }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        /// <summary>Only the room shown is drawn and lit, and nothing in another room offers its E prompt.</summary>
        void ShowsOnly(SidRoomView view, int room)
        {
            int bit = 1 << room, wrong = 0;
            for (int i = 0; i < view.renderers.Count; i++) if (view.renderers[i] && view.renderers[i].forceRenderingOff == ((view.masks[i] & bit) != 0)) wrong++;
            for (int i = 0; i < view.lights.Count; i++) if (view.lights[i] && view.lights[i].enabled != ((view.lightMasks[i] & bit) != 0)) wrong++;
            int drawn = view.renderers.Count(r => r && !r.forceRenderingOff);
            Check(wrong == 0 && drawn < view.renderers.Count, "only the " + view.CurrentName.ToLowerInvariant() + " is drawn and lit (" + drawn + " of " + view.renderers.Count + " meshes)");
            var usable = view.GetComponentsInChildren<SidInteractable>(true).Where(i => i.isActiveAndEnabled && view.Inside(i.transform.position, out var l) && view.RoomAt(l) != room).ToList();
            var leaks = usable.Where(i => !SidRoomView.Hidden(i.transform.position)).Select(i => i.Prompt).ToList();
            Check(leaks.Count == 0, "nothing in the other rooms can be used from here (" + usable.Count + " prompts there" + (leaks.Count > 0 ? "; usable: " + string.Join(", ", leaks) : "") + ")");
        }
        static bool Visible(string uid)
        {
            var piece = SidHome.Pieces.FirstOrDefault(p => p && p.uid == uid);
            return piece && piece.GetComponentsInChildren<Renderer>().Any(r => r.enabled && !r.forceRenderingOff);
        }
        /// <summary>Walk up to the door (or the stairs) with this prompt, check it, press E and land in that room.</summary>
        IEnumerator Through(SidRoomView view, string prompt, int room)
        {
            int from = view.Current;
            var door = view.doors.FirstOrDefault(d => d && d.Prompt == prompt && d.Available);
            Check(door && view.doors.Count(d => d && d.Prompt == prompt && d.Available) == 1, "from the " + view.CurrentName.ToLowerInvariant() + ": '" + prompt + "'");
            if (!door) yield break;
            var pl = SidPlayer.I;
            var stand = door.transform.position; stand.y = view.transform.position.y + 0.05f;
            var toward = door.target.position - stand; toward.y = 0;
            pl.Teleport(stand - toward.normalized * 0.45f, Quaternion.LookRotation(toward).eulerAngles.y, SidRoom.Current);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(pl.Target == door, "its E prompt shows (" + (pl.Target ? pl.Target.Prompt : "none") + ")");
            Game.Interact(door);
            yield return Until(() => Playing && view.Current == room, 6);
            yield return new WaitForSecondsRealtime(0.8f);
            Check(view.Current == room && view.Current != from && Housing.InsideHouse, "E takes you into the " + view.layout.roomNames[room].ToLowerInvariant() + " (" + view.CurrentName + ")");
            ShowsOnly(view, room);
        }
    }
}
