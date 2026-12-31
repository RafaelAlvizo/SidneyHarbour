using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance checks for House 2 (-sidneyHouse2Audit folder, with an isolated -sidneySaveDir):
    /// the Town Planner's Oakville Avenue corner holds House 2 across its two old lots (one plot, its id made from the new
    /// pivot, the old ids renamed for saves), the planner's removals are gone and the house has its own front path and
    /// driveway; House 2 is a buildable two-lot type with its own rooms on two floors and a garage of its own (no door to
    /// the house; its door opens as you come and shuts as you go; inside it the camera looks in from the driveway);
    /// building it gives the empty house (bed, dresser, TV) shown room by room, with E through every inner door and up
    /// and down the stairs; foundations never lie level with the lawn (the porch flicker);
    /// it survives a reload; on an ordinary pair of lots it takes both (the neighbour lot shows no house of its own and
    /// a lot whose neighbour is taken doesn't offer it); and a save on an old lot id moves to the new one.
    /// Writes checks.txt and screenshots to the folder, then quits (exit code 0 = pass).</summary>
    public sealed class SidHouse2Audit : MonoBehaviour
    {
        const string LotId = "R_-26102_-14576", TypeId = "house2", Kit = "cozy_house_13";
        static readonly string[] OldIds = { "R_-25180_-14576", "R_-27000_-14639" };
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
            if (SidSave.Arg("-sidneyHouse2Audit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("House 2 checks").AddComponent<SidHouse2Audit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyHouse2Audit"));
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
            if (!finished) { Check(false, "House 2 tour completes within eight minutes"); Finish(); }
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
            // ---- the Town Planner lot: House 2 across the two old lots
            var lot = Housing ? Housing.Plot(LotId) : null;
            Check(lot != null, "plot " + LotId + " (the Oakville Avenue corner, two old lots in one) is installed" + (lot != null ? " as '" + lot.label + "'" : ""));
            if (lot == null) { Finish(); yield break; }
            Check(OldIds.All(id => Housing.Plot(id) == null), "the two old lots " + string.Join(" and ", OldIds) + " are gone");
            Check(OldIds.All(id => Housing.renamed.Any(r => r.from == id && r.to == LotId)), "saves on the old lot ids move to " + LotId + " (" + Housing.renamed.Count + " renames)");
            var house = lot.existingHouse;
            Check(house && house.name == Kit, "the lot's house is House 2 (" + (house ? house.name : "none") + ")");
            if (house)
            {
                var p = house.transform.position;
                Check(Mathf.Abs(p.x + 261.024f) < 0.02f && Mathf.Abs(p.z + 145.757f) < 0.02f && Mathf.Abs(Mathf.DeltaAngle(house.transform.eulerAngles.y, 180)) < 0.1f && (house.transform.localScale - Vector3.one).sqrMagnitude < 1e-6f,
                    "House 2 stands in the middle of both lots on their front line (-261.02, -145.76), yaw 180 facing Oakville Avenue, unscaled (" + p.ToString("F3") + ", yaw " + house.transform.eulerAngles.y.ToString("F1") + ")");
                Check(house.transform.Find(SidHouseGrounding.ApproachName), "it has its own front path and driveway to the pavement");
            }
            var oldWest = GameObject.Find("Sidney (town)")?.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Storybook buildings")?.Cast<Transform>()
                .FirstOrDefault(t => new Vector2(t.position.x + 270f, t.position.z + 146.392f).magnitude < 0.1f);
            Check(!oldWest, "the old house on the west lot is gone (" + (oldWest ? oldWest.name : "none") + ")");
            Check(Mathf.Abs(lot.center.x + 260.94f) < 0.05f && Mathf.Abs(lot.size.x - 29.69f) < 0.05f && Mathf.Abs(lot.size.y - 13.2f) < 0.01f && Mathf.Abs(lot.yaw - 180) < 0.01f,
                "the plot frame covers both old lots (centre " + lot.center.ToString("F2") + ", size " + lot.size.ToString("F2") + ", yaw " + lot.yaw + ")");
            foreach (var (name, x, z) in new[] { ("flowerbed_long", -247.31f, -149.41f), ("garden_tree", -247.31f, -147.28f), ("mailbox_post", -250.5f, -151.9f), ("street_tree", -255.75f, -150.75f),
                ("hedge", -256.425f, -151.65f), ("mailbox_post", -268.7f, -151.9f) })
                Check(PropsNear(name, x, z) == 0, "removed: " + name + " at (" + x.ToString("F2") + ", " + z.ToString("F2") + ")");
            Check(Housing.AuthoredMailbox(lot) == null, "no old mailbox post is borrowed (the house brings its own when someone lives there)");
            var type = Housing.Type(TypeId);
            Check(type != null && type.prefab && type.prefab.name == Kit && type.interior == TypeId && type.lots == 2 && type.HasDrive,
                "House 2 is a buildable two-lot type with its own interior and a driveway (" + (type != null ? type.label + ", " + type.lots + " lots" : "missing") + ")");
            if (type == null) { Finish(); yield break; }
            Check(lot.types.Contains(TypeId) && lot.Fits(type) && !lot.Pairs(type), "the corner lot offers House 2 on its own ground (" + string.Join("/", lot.types) + ")");
            Check(lot.InteriorFor(TypeId) != null && lot.InteriorFor("cottage") != null, "the lot has House 2's rooms beside the cottage plan (" + string.Join(", ", lot.interiors.Select(i => i.kind)) + ")");
            int online = Housing.plots.Count(p => Housing.OnlinePlot(p));
            Check(online >= 123 && Housing.OnlinePlot(lot), "online towns: " + online + " lots take every one-lot house, the corner included");
            var pairs = Housing.plots.Where(p => !string.IsNullOrEmpty(p.partner) && p.types.Contains(TypeId)).ToList();
            Check(pairs.Count > 0 && pairs.All(p => Housing.Plot(p.partner) != null && p.Site(type).Fits(type) && p.InteriorFor(TypeId) != null),
                pairs.Count + " lots offer House 2 with a neighbour lot, each with House 2's rooms");
            Check(Housing.plots.Where(p => p.types.Contains(TypeId)).All(p => p.Takes(type)), "every lot offering House 2 has the room for it (alone or with its partner)");

            // ---- a new life: House 2 on the corner
            yield return Fresh("House 2 test");
            Check(Playing, "fresh adventure starts");
            if (!Playing) { Finish(); yield break; }
            Check(Housing.Availability(LotId) == SidHousing.PlotAvailability.Available && Housing.TypesFor(lot).Contains(type), "the corner is free to choose and offers House 2");
            Check(Housing.TestClaim(LotId, TypeId), "House 2 is built on the corner");
            var home = Housing.Mine;
            Check(home != null && home.plot == lot && home.type == type && home.model && home.model.name == Kit, "your house is House 2 on the lot");
            if (home == null) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(1);
            Check(lot.InteriorKind == TypeId && lot.frame == lot.InteriorFor(TypeId).frame && lot.frame.gameObject.activeSelf && !lot.InteriorFor("cottage").frame.gameObject.activeSelf,
                "the lot uses House 2's rooms (the cottage plan is switched off)");
            var s = SidSave.State; var h = s.houses[0];
            Check(h.items.Select(p => p.item).OrderBy(x => x).SequenceEqual(new[] { "furn_bed_double", "furn_dresser", SidHomeEssentials.TvItem, SidDoormat.Item }.OrderBy(x => x)) && h.layout == TypeId,
                "House 2 starts empty but for the bed and the dresser (" + string.Join(", ", h.items.Select(p => p.item)) + ")");
            var layout = lot.frame.GetComponent<SidInteriorLayout>();
            Check(layout && layout.houseType == TypeId && layout.roomNames.SequenceEqual(new[] { "Living room", "Kitchen", "Gallery", "Bedroom", "Stitching room", "Upstairs hall" }),
                "House 2's plan: living room, kitchen and gallery downstairs; bedroom, stitching room and hall upstairs; no garage room (" + (layout ? string.Join(", ", layout.roomNames) : "none") + ")");
            Check(lot.frame.Cast<Transform>().Where(t => t.name.StartsWith("Fixtures")).All(t => !t.gameObject.activeSelf)
                && SidSave.State.houses[0].items.Any(p => p.item == SidHomeEssentials.TvItem), "the built-in TV is retired: the home's TV is a piece of furniture (SH-068)");
            var fits = typeof(SidHousing).GetMethod("FitsLayout", BindingFlags.NonPublic | BindingFlags.Static);
            var bad = h.items.Where(p => p.mount != "surface" && !(bool)fits.Invoke(null, new object[] { layout, p, SidCatalog.Get(p.item) })).Select(p => p.item).ToList();
            Check(bad.Count == 0, "the bed and the dresser stand in the bedroom, through no wall and clear of the doors" + (bad.Count > 0 ? ": " + string.Join(", ", bad) : ""));
            var spots = Housing.starter.Where(p => p.interior == TypeId && p.spotOnly).ToList();
            var badSpots = spots.Where(p => !(bool)fits.Invoke(null, new object[] { layout, new SidPlaced { item = p.item, local = true, lx = p.x, ly = p.y, lz = p.z, lyaw = p.yaw, mount = "floor" }, SidCatalog.Get(p.item) })).Select(p => p.item).ToList();
            Check(spots.Count == 4 && badSpots.Count == 0, "the essentials' places (kitchen, stitching room) are free" + (badSpots.Count > 0 ? ": " + string.Join(", ", badSpots) : ""));
            Check(home.door && home.mailbox && home.mailbox.transform.position.y > -5 && lot.Contains(home.mailbox.transform.position, 0.5f), "the house has its front door and a mailbox on the lot");
            Check(home.root.transform.Find("Garden path"), "its front path and driveway are laid");
            yield return Shot("04-your-house2", lot.World(-6f, lot.size.y / 2 + 10f, lot.groundY + 5f), home.root.transform.position + Vector3.up * 3f);

            Check(Housing.TestEnter(), "the front door opens");
            yield return Until(() => Playing && Housing.InsideHouse, 6);
            Check(Housing.InsideHouse && SidHome.HomeHere() == home.ctx && home.ctx.frame == lot.InteriorFor(TypeId).frame, "inside House 2's rooms; decorating applies to them");
            var f = lot.frame; var view = f.GetComponent<SidRoomView>();
            Check(view && view.isActiveAndEnabled && view.Current == 2, "House 2 is shown room by room, starting in the gallery by the front door (" + (view ? view.CurrentName : "no view") + ")");
            if (!view) { Finish(); yield break; }
            ShowsOnly(view, 2);
            yield return Shot("05-gallery");
            var doorAt = f.TransformPoint(new Vector3(2.2f, 1.0f, -7.75f));
            bool shut = Physics.Raycast(doorAt, f.right, out var hit, 1.0f, ~0, QueryTriggerInteraction.Ignore);
            Check(shut && hit.collider.name == "Wall", "no door from the gallery into the garage: the wall is whole (" + (shut ? hit.collider.name : "nothing") + ")");
            Check(!view.doors.Any(d => d && d.Prompt != null && d.Prompt.Contains("Garage")), "no way into the garage from inside the house");
            Check(SidDecor.IsValidAt("furn_plant_small", new Vector3(-4.0f, 0, 3.0f), 0) == "Go into that room to decorate it", "from the gallery the bedroom upstairs can't be decorated");
            yield return Through(view, "Enter · Living room", 0);
            yield return Shot("06-living-room");
            yield return Through(view, "Enter · Kitchen", 1);
            yield return Shot("07-kitchen");
            yield return Through(view, "Enter · Gallery", 2);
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
                bool Blocked() => Physics.BoxCastAll(outside, new Vector3(0.95f, 0.7f, 0.3f), -root.forward, root.rotation, 6f, ~0, QueryTriggerInteraction.Ignore)
                    .Any(hit => !SidHouseGrounding.IsGround(hit.collider) && !(hit.collider is CharacterController) && !hit.collider.GetComponentInParent<SidPlayer>() && !hit.collider.GetComponentInParent<SidVehicle>());
                Vector3 At(float z) => root.TransformPoint(new Vector3(cx, 0.05f, z));
                string Where() => "you at " + root.InverseTransformPoint(SidPlayer.I.transform.position).ToString("F1") + (SidVehicle.Player ? ", car at " + root.InverseTransformPoint(SidVehicle.Player.transform.position).ToString("F1") : "")
                    + ", driving " + (SidVehicle.Driving ? SidVehicle.Driving.name : "none") + ", held by '" + g.HeldBy + "'";
                Check(Blocked(), "shut, nothing gets into the garage");
                SidPlayer.I.Teleport(At(gd.z + 7f), root.eulerAngles.y + 180, null);
                yield return new WaitForSecondsRealtime(1.0f);
                Check(!g.Open, "out on the driveway, 7 m from the door, it stays shut");
                // walking up to it
                SidPlayer.I.Teleport(At(gd.z + 1.8f), root.eulerAngles.y + 180, null);
                yield return new WaitForSecondsRealtime(1.6f);
                var leafBottom = root.InverseTransformPoint(g.leaf.TransformPoint(Vector3.down * 2.2f));
                Check(g.Open && g.Amount > 0.99f && !g.shut.enabled && leafBottom.z < gd.z - 1.5f, "walking up to it, it swings up into the garage by itself (bottom edge " + leafBottom.ToString("F1") + ")");
                Check(!Blocked(), "open, a car-sized box goes 6 m into the garage without touching anything");
                yield return Shot("14-garage-open");
                // in the garage: still open, and the camera looks in from the driveway
                SidPlayer.I.Teleport(At(gd.z - 3.5f), root.eulerAngles.y + 180, null);
                yield return new WaitForSecondsRealtime(2.2f);
                var camAt = root.InverseTransformPoint(SidCamera.I.transform.position);
                var camLook = root.InverseTransformDirection(SidCamera.I.transform.forward);
                Check(g.Open && g.InGarage(SidPlayer.I.transform.position), "in the garage, the door stays open");
                Check(SidCamera.I.GarageView && camAt.z > gd.z + 2f && camAt.y > 2f && camLook.z < -0.8f,
                    "and the camera looks in from the driveway, in front of the door (" + camAt.ToString("F1") + ", looking " + camLook.ToString("F2") + ")");
                Check(!home.root.GetComponentsInChildren<SidInteractable>(true).Any(i => i.isActiveAndEnabled && g.InGarage(i.transform.position)),
                    "there is no door from the garage into the house");
                yield return Shot("08-in-the-garage");
                // walking away: it lets itself down once you have gone, and the camera is back behind you
                SidPlayer.I.Teleport(At(gd.z + 8f), root.eulerAngles.y + 180, null);
                yield return new WaitForSecondsRealtime(2.6f);
                Check(!g.Open && g.Amount < 0.01f && g.shut.enabled && Blocked(), "walking away, it shuts by itself");
                Check(!SidCamera.I.GarageView, "and the camera follows you as usual again");
                // going into the house: it shuts too (you are in your rooms, far from it)
                SidPlayer.I.Teleport(At(gd.z + 1.8f), root.eulerAngles.y + 180, null);
                yield return new WaitForSecondsRealtime(1.6f);
                bool reopened = g.Open;
                Check(Housing.TestEnter(), "the front door opens");
                yield return Until(() => Playing && Housing.InsideHouse, 6);
                yield return new WaitForSecondsRealtime(2.6f);
                Check(reopened && Housing.InsideHouse && !g.Open, "go indoors and the garage shuts behind you");
                Check(Housing.TestExit(), "and back out through the front door");
                yield return Until(() => Playing && !Housing.InsideHouse, 6);
                // driving up to it: the car's remote opens it (no need to get out); parked inside, it shuts after you; a car
                // left half in the doorway keeps it open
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
                    car.transform.SetPositionAndRotation(root.TransformPoint(new Vector3(cx, 0.4f, gd.z - 3.9f)), Quaternion.Euler(0, root.eulerAngles.y + 180, 0));
                    Physics.SyncTransforms();
                    yield return new WaitForSecondsRealtime(2.2f);
                    Check(g.Open && SidCamera.I.GarageView, "driven in, the door stays open and the camera looks in from the driveway (" + Where() + ")");
                    SidVehicle.Driving = before;
                    SidPlayer.I.Teleport(At(gd.z + 12f), root.eulerAngles.y + 180, null);
                    yield return new WaitForSecondsRealtime(2.6f);
                    Check(!g.Open && g.shut.enabled, "the car parked inside and you gone, it shuts (" + Where() + ")");
                    car.transform.SetPositionAndRotation(root.TransformPoint(new Vector3(cx, 0.4f, gd.z - 0.6f)), Quaternion.Euler(0, root.eulerAngles.y + 180, 0));
                    Physics.SyncTransforms();
                    g.Set(true); yield return new WaitForSecondsRealtime(2.6f);
                    Check(g.Open, "a car left half in the doorway keeps it open (it never comes down on the car)");
                    car.transform.SetPositionAndRotation(was.Item1, was.Item2);
                    if (body) body.isKinematic = kinematic;
                    Physics.SyncTransforms();
                    yield return new WaitForSecondsRealtime(2.6f);
                    Check(!g.Open, "and shuts once the car has gone (" + Where() + ")");
                }
            }
            // ---- nothing bare beside the walls: the foundations lie under the main body and the garage only
            var support = SidHouseGrounding.Measure(lot.Site(type), type);
            var corner = new Vector3((type.garageDoor.x + type.garageDoor.y) / 2, -0.1f, -8.3f);      // behind the garage, beside the main body
            Check(support.foundations.Count >= 3 && !support.foundations.Any(b => b.Contains(corner)), "no foundation lies on the lawn behind the garage (" + support.foundations.Count + " foundation boxes)");
            // the porch flicker (2026-11-11): no foundation top level with the lawn, and none bare beside the steps
            float top = support.foundations.Max(b => b.max.y);
            var besideSteps = new Vector3((type.stepsX.y + type.deckX.y) / 2, -0.1f, (type.stepsFront + 1.95f) / 2);
            Check(top <= -0.015f && !support.foundations.Any(b => b.Contains(besideSteps)),
                "foundations stop under the lawn (highest top " + top.ToString("F3") + " m) and none lies beside the porch steps");
            var town = house ? house.transform.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(SidHouseGrounding.SupportName, System.StringComparison.Ordinal)) : null;
            var townTops = town ? town.Cast<Transform>().Where(t => t.name == "Foundation").Select(t => t.localPosition.y + t.localScale.y / 2).ToList() : new List<float>();
            Check(townTops.Count > 0 && townTops.All(y => y <= -0.015f), "the town's House 2 too (" + townTops.Count + " foundations, highest top " + (townTops.Count > 0 ? townTops.Max().ToString("F3") : "-") + ")");

            Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1);
            Game.Continue(); yield return Until(() => Playing); yield return new WaitForSecondsRealtime(1);
            Check(Playing && Housing.Mine != null && Housing.Mine.plot.id == LotId && Housing.Mine.type.id == TypeId && lot.InteriorKind == TypeId && SidSave.State.houses[0].items.Count == 3,
                "after reloading, House 2 and its furniture are still there");

            // ---- a save from before: a house on one of the two old lots moves to the corner's new id
            var migrate = typeof(SidHousing).GetMethod("Migrate", BindingFlags.NonPublic | BindingFlags.Instance);
            var old = new SidState(); old.houses = new List<SidHouse> { new SidHouse { plotId = OldIds[1], type = "primrose", seeded = true, interior = SidHouseInterior.Version } };
            old.activeHome = OldIds[1]; old.neighbors = new List<SidNeighbor>();
            migrate.Invoke(Housing, new object[] { old });
            Check(old.houses.Count == 1 && old.houses[0].plotId == LotId && old.activeHome == LotId, "a save with a house on " + OldIds[1] + " now lives on " + LotId + " (" + (old.houses.Count > 0 ? old.houses[0].plotId : "evicted") + ")");

            // ---- House 2 on an ordinary pair of lots: it takes both
            yield return Fresh("House 2 pair test");
            var pair = pairs.Where(p => p.id != LotId && Housing.Availability(p.id) == SidHousing.PlotAvailability.Available && Housing.PartnerFree(p))
                .OrderByDescending(p => p.pairYard.Any(y => y && y.name.StartsWith("Two-lot divider")) ? 2 : 0).ThenByDescending(p => Housing.Plot(p.partner).existingHouse ? 1 : 0).FirstOrDefault();
            Check(pair != null, "a free pair of lots offers House 2 (" + (pair != null ? pair.id + " + " + pair.partner : "none") + ")");
            if (pair != null)
            {
                var partner = Housing.Plot(pair.partner);
                Check(Housing.TypesFor(pair).Contains(type), "House 2 is in the lot's list while its neighbour is free");
                Check(Housing.TestClaim(pair.id, TypeId), "House 2 is built on " + pair.label + " and " + partner.label);
                var mine = Housing.Mine;
                yield return new WaitForSecondsRealtime(1);
                var site = pair.Site(type);
                Check(mine != null && mine.model && Vector3.Distance(Flat(mine.root.transform.position), Flat(site.HousePosition(type, 0))) < 0.05f && site != pair,
                    "it stands in the middle of both lots (" + (mine != null ? mine.root.transform.position.ToString("F2") : "-") + ")");
                Check(Housing.Availability(partner.id) == SidHousing.PlotAvailability.PlayerHome && Housing.CoveredBy(partner) == pair, "the neighbour lot is part of your house now");
                Check(!(partner.existingHouse && partner.existingHouse.activeSelf) && !SidSave.State.neighbors.Any(n => n.plotId == partner.id) && Housing.StandingRoot(partner.id) == null,
                    "the neighbour lot shows no house or resident of its own");
                Check(pair.pairYard.All(y => !y || !y.activeSelf), "what stood between the two lots makes way (" + string.Join(", ", pair.pairYard.Where(y => y).Select(y => y.name)) + ")");
                var other = Housing.plots.FirstOrDefault(p => (p != pair && p.partner == partner.id) || (p != partner && p.partner == pair.id));
                if (other != null) Check(!Housing.TypesFor(other).Contains(type), "a lot whose neighbour is taken doesn't offer House 2 (" + other.id + ")");
                else Check(!Housing.TypesFor(partner).Contains(type), "the taken lot doesn't offer House 2 itself");
                yield return Shot("12-pair-house2", site.World(-7f, site.size.y / 2 + 11f, site.groundY + 6f), mine != null ? mine.root.transform.position + Vector3.up * 3f : site.World(0, 0));
                // the town's own House 2 on the corner, now that the neighbours have moved in
                Check(house && house.activeSelf, "the corner's House 2 stands for its residents");
                if (house)
                {
                    var hp = house.transform;
                    yield return Shot("01-town-house2-front", hp.TransformPoint(new Vector3(-4f, 5f, 15f)), hp.TransformPoint(new Vector3(0, 3f, 0)));
                    yield return Shot("02-town-house2-three-quarter", hp.TransformPoint(new Vector3(-13f, 9f, 11f)), hp.TransformPoint(new Vector3(0, 2.5f, -3f)));
                    yield return Shot("03-town-house2-back", hp.TransformPoint(new Vector3(5f, 6f, -20f)), hp.TransformPoint(new Vector3(0, 3f, -5f)));
                }
                Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1);
                Game.Continue(); yield return Until(() => Playing); yield return new WaitForSecondsRealtime(1);
                Check(Playing && Housing.Mine != null && Housing.Mine.plot == pair && Housing.CoveredBy(partner) == pair && !(partner.existingHouse && partner.existingHouse.activeSelf),
                    "after reloading, House 2 still takes both lots");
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
