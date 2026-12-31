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
    /// buildable type with its own rooms and no back door; building it there gives the House 1 interior (empty but for
    /// the bed, the dresser and the TV; front door in and out, a mailbox), shown room by room: E at a shut inner door
    /// takes you into the kitchen or the bedroom and only that room is drawn.  It survives a reload, and furniture laid
    /// out in a cottage is refitted.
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
            Check(lot.interiors.Count >= 2 && lot.InteriorFor("cottage") != null && lot.InteriorFor(TypeId) != null, "the lot has the cottage plan and House 1's (and House 2's where it pairs with a neighbour) (" + string.Join(", ", lot.interiors.Select(i => i.kind)) + ")");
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
            // (SH-068: every home starts with the bed, the wardrobe and the TV only)
            var starter = Housing.starter.Count(p => p.interior == TypeId && !p.spotOnly && !string.IsNullOrEmpty(SidCatalog.Get(p.item)?.essential)) + 2;      // (and the TV and the doormat)
            Check(h.items.Count == starter && h.layout == TypeId, "House 1's essentials are in (" + h.items.Count + " of " + starter + ", layout '" + h.layout + "')");
            Check(h.items.Select(p => p.item).OrderBy(x => x).SequenceEqual(new[] { "furn_bed_double", "furn_dresser", SidHomeEssentials.TvItem, SidDoormat.Item }.OrderBy(x => x)),
                "House 1 starts empty but for the bed, the dresser and the TV (" + string.Join(", ", h.items.Select(p => p.item)) + ")");
            var layout = lot.frame.GetComponent<SidInteriorLayout>();
Check(lot.frame.Cast<Transform>().Where(t => t.name.StartsWith("Fixtures")).All(t => !t.gameObject.activeSelf)
                && SidSave.State.houses[0].items.Any(p => p.item == SidHomeEssentials.TvItem), "the built-in TV is retired: the home's TV is a piece of furniture (SH-068)");
            // ---- no back door: none in the rooms' back wall, no deck or step behind the house
            float backZ = layout.size.y / 2;
            var backDoors = layout.walls.Where(w => Mathf.Abs(w.a.y - backZ) < 0.05f && Mathf.Abs(w.b.y - backZ) < 0.05f && w.openings.Any(o => o.door)).ToList();
            Check(backDoors.Count == 0 && layout.walls.Sum(w => w.openings.Count(o => o.door)) == 5, "no back door: the only doors are the front door and the two inner doors (each seen from both sides)");
            Check(type.colliders.All(b => b.min.z >= type.bodyMin.z - 0.1f) && type.boundsMin.z > -8.5f,
                "no back deck or step: nothing solid behind the walls (model back " + type.boundsMin.z.ToString("F2") + " m)");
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
            var view = f.GetComponent<SidRoomView>();
            Check(view && view.isActiveAndEnabled && view.Current == 0, "House 1 is shown room by room, starting in the living room (" + (view ? view.CurrentName : "no view") + ")");
            if (!view) { Finish(); yield break; }
            Check(!f.Find("Garden"), "no garden round the walls: the room stands on its plinth over its own ground");
            ShowsOnly(view, 0);
            yield return new WaitForSecondsRealtime(1.0f);
            Fills(view);
            yield return Shot("03-living-room");
            yield return Shot("04-front-wall", f.TransformPoint(new Vector3(0.3f, 1.6f, 0.2f)), f.TransformPoint(new Vector3(0, 1.2f, -4.6f)));
            // the inner doors are shut: walking into one stops at it
            var doorAt = f.TransformPoint(new Vector3(-2.65f, 1.0f, 0.5f));
            bool shut = Physics.Raycast(doorAt, f.forward, out var hit, 1.0f, ~0, QueryTriggerInteraction.Ignore);
            Check(shut && hit.collider.name == "Door", "the kitchen door is shut (" + (shut ? hit.collider.name : "nothing") + " in the doorway)");
            // decorating stays in the room you are in
            Check(SidDecor.IsValidAt("furn_plant_small", new Vector3(-4.6f, 0, 4.0f), 0) == "Go into that room to decorate it", "from the living room the kitchen can't be decorated");
            Check(SidDecor.IsValidAt("furn_plant_small", new Vector3(-4.6f, 0, -4.0f), 0) == null, "the living room can");
            yield return Through(view, "Kitchen", 1);
            yield return Shot("05-kitchen");
            yield return Through(view, "Living room", 0);
            yield return Through(view, "Bedroom", 2);
            var bedUid = h.items.First(p => p.item == "furn_bed_double").uid;
            Check(Visible(bedUid), "the bed shows in the bedroom");
            yield return Shot("06-bedroom");
            yield return Through(view, "Living room", 0);
            Check(!Visible(bedUid), "and not from the living room");
            yield return OtherRoomsOutOfReach(view, h);
            yield return WallThingsCutAway(view);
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
            var badEssential = cottage.items.Where(p => !string.IsNullOrEmpty(SidCatalog.Get(p.item)?.essential) && !(bool)fits.Invoke(null, new object[] { layout, p, SidCatalog.Get(p.item) })).Select(p => p.item).ToList();
            Check(badEssential.Count == 0, "its essentials stand in House 1's rooms (the spot-only places, for those House 1 doesn't start with)" + (badEssential.Count > 0 ? ": " + string.Join(", ", badEssential) : ""));
            foreach (var need in new[] { "bed", "stove", "sink", "fridge", "sewing" })
                Check(cottage.items.Any(p => SidCatalog.Get(p.item)?.essential == need), "the refitted home keeps its " + need);

            Check(errors == 0, "no Unity errors or exceptions");
            Finish();
        }

        /// <summary>Only the room shown is drawn and lit: every renderer and light of the plan, by its rooms, and the
        /// furniture by where it stands.</summary>
        void ShowsOnly(SidRoomView view, int room)
        {
            int bit = 1 << room, wrong = 0;
            for (int i = 0; i < view.renderers.Count; i++) if (view.renderers[i] && view.renderers[i].forceRenderingOff == ((view.masks[i] & bit) != 0)) wrong++;
            for (int i = 0; i < view.lights.Count; i++) if (view.lights[i] && view.lights[i].enabled != ((view.lightMasks[i] & bit) != 0)) wrong++;
            int drawn = view.renderers.Count(r => r && !r.forceRenderingOff);
            Check(wrong == 0 && drawn < view.renderers.Count, "only the " + view.CurrentName.ToLowerInvariant() + " is drawn and lit (" + drawn + " of " + view.renderers.Count + " meshes)");
            var others = SidHome.Pieces.Where(p => p && p.home == Housing.Mine.ctx && view.RoomAt(view.transform.InverseTransformPoint(p.transform.position)) != room).ToList();
            Check(others.All(p => p.GetComponentsInChildren<Renderer>().All(r => r.forceRenderingOff)), "furniture of the other rooms is not drawn (" + others.Count + " pieces)");
            // what hangs on the walls at run time (the chore board) goes with its room too
            var hung = view.GetComponentsInChildren<SidRoomFixture>(true).ToList();
            var wrongHung = hung.Where(x => x.GetComponentsInChildren<Renderer>().Any(r => r.forceRenderingOff != (view.RoomAt(view.transform.InverseTransformPoint(x.ProbeWorld)) != room))).Select(x => x.name).ToList();
            Check(hung.Count > 0 && wrongHung.Count == 0, "the chore board is drawn only with its own room (" + hung.Count + " hung" + (wrongHung.Count > 0 ? "; wrong: " + string.Join(", ", wrongHung) : "") + ")");
            // and nothing in another room offers its E prompt
            var usable = view.GetComponentsInChildren<SidInteractable>(true).Where(i => i.isActiveAndEnabled && view.Inside(i.transform.position, out var l) && view.RoomAt(l) != room).ToList();
            var leaks = usable.Where(i => !SidRoomView.Hidden(i.transform.position)).Select(i => i.Prompt).ToList();
            Check(leaks.Count == 0, "nothing in the other rooms can be used from here (" + usable.Count + " prompts there" + (leaks.Count > 0 ? "; usable: " + string.Join(", ", leaks) : "") + ")");
        }

        /// <summary>Standing in the living room right against the partition, the bedroom's dresser is within reach of
        /// its E prompt, but it is in another room: no prompt.</summary>
        IEnumerator OtherRoomsOutOfReach(SidRoomView view, SidHouse h)
        {
            var uid = h.items.FirstOrDefault(p => p.item == "furn_dresser")?.uid;
            var dresser = SidHome.Pieces.FirstOrDefault(p => p && p.uid == uid);
            var use = dresser ? dresser.GetComponentsInChildren<SidInteractable>().FirstOrDefault(i => i.kind == SidKind.Wardrobe) : null;
            Check(use, "the bedroom has its dresser (" + (use ? use.Prompt : "none") + ")");
            if (!use) yield break;
            var l = view.transform.InverseTransformPoint(use.transform.position);
            var stand = view.transform.TransformPoint(new Vector3(l.x, 0.05f, view.layout.rooms[0].yMax - 0.3f));
            var pl = SidPlayer.I;
            pl.Teleport(stand, view.transform.eulerAngles.y, SidRoom.Current);
            yield return new WaitForSecondsRealtime(0.6f);
            var d = use.transform.position - pl.transform.position; d.y *= 0.5f;
            Check(view.Current == 0 && d.magnitude < use.radius && pl.Target != use && SidRoomView.Hidden(use.transform.position),
                "from the living room, " + d.magnitude.ToString("F2") + " m from it through the wall, the dresser can't be used (prompt: " + (pl.Target ? pl.Target.Prompt : "none") + ")");
            yield return Shot("07-living-by-the-bedroom-wall");
        }

        /// <summary>Things on a wall vanish with it when the dollhouse view cuts that wall away: the light switches by the
        /// front door, and a picture hung on the front wall.</summary>
        IEnumerator WallThingsCutAway(SidRoomView view)
        {
            var hd = view.layout.size.y / 2;
            string pic = null;
            foreach (var x in new[] { -1.8f, 1.8f, -4.8f, 4.8f, -2.2f, 2.2f })
                if ((pic = SidDecor.TestPlace("furn_wall_art_2", new Vector3(x, 0, -hd + 0.05f), 0, "wall")) != null) break;
            Check(pic != null, "a picture hangs on the living room's front wall" + (pic == null ? " (" + SidDecor.LastTestError + ")" : ""));
            var piece = SidHome.Pieces.FirstOrDefault(p => p && p.uid == pic);
            var front = view.renderers.FirstOrDefault(r => r && r.name == "Wall Front · Living room");
            var switches = view.renderers.FirstOrDefault(r => r && r.name.StartsWith("Light switches"));
            Check(front && switches && view.layout.wallRenderers.Contains(switches), "the light switches are part of the front wall (" + (switches ? switches.name : "none") + ")");
            var pl = SidPlayer.I; var cam = SidCamera.I;
            pl.Teleport(view.transform.TransformPoint(new Vector3(0, 0.05f, -1.6f)), view.transform.eulerAngles.y, SidRoom.Current);
            foreach (var behind in new[] { true, false })
            {
                cam.yaw = view.transform.eulerAngles.y + (behind ? 0 : 180);       // facing the back wall: the camera is out past the front wall
                yield return new WaitForSecondsRealtime(1.2f);
                bool wallGone = front && front.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                bool switchesGone = switches && switches.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                bool picGone = piece && piece.GetComponentsInChildren<Renderer>().All(r => r.forceRenderingOff);
                Check(wallGone == behind && switchesGone == behind && picGone == behind,
                    (behind ? "looking in past the front wall, it is cut away and so are its switches and picture" : "looking at the front wall, it is drawn with its switches and picture")
                    + " (wall " + (wallGone ? "cut" : "drawn") + ", switches " + (switchesGone ? "cut" : "drawn") + ", picture " + (picGone ? "hidden" : "drawn") + ")");
                yield return Shot(behind ? "08-front-wall-cut-away" : "09-front-wall-drawn");
            }
            if (pic != null) Check(SidDecor.TestStore(pic), "the picture is put away again");
        }
        static bool Visible(string uid)
        {
            var piece = SidHome.Pieces.FirstOrDefault(p => p && p.uid == uid);
            return piece && piece.GetComponentsInChildren<Renderer>().Any(r => r.enabled && !r.forceRenderingOff);
        }
        /// <summary>Walk up to the door into a room, check its E prompt, press it and land in that room.</summary>
        IEnumerator Through(SidRoomView view, string label, int room)
        {
            int from = view.Current;
            var door = view.doors.FirstOrDefault(d => d && d.label == label && d.Available);
            Check(door && view.doors.Count(d => d && d.label == label && d.Available) == 1, "from the " + view.CurrentName.ToLowerInvariant() + ", one door into the " + label.ToLowerInvariant());
            if (!door) yield break;
            var pl = SidPlayer.I;
            var stand = door.transform.position; stand.y = view.transform.position.y + 0.05f;
            var toward = door.target.position - stand; toward.y = 0;
            pl.Teleport(stand - toward.normalized * 0.45f, Quaternion.LookRotation(toward).eulerAngles.y, SidRoom.Current);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(pl.Target == door && door.Prompt == "Enter · " + label, "E prompt at the door reads '" + (pl.Target ? pl.Target.Prompt : "none") + "'");
            Game.Interact(door);
            yield return Until(() => Playing && view.Current == room, 6);
            yield return new WaitForSecondsRealtime(0.8f);
            Check(view.Current == room && view.Current != from && Housing.InsideHouse, "E takes you into the " + label.ToLowerInvariant() + " (" + view.CurrentName + ")");
            ShowsOnly(view, room);
            Fills(view);
        }
        /// <summary>The room is framed close up: its own pastel ground is drawn, its whole floor is on screen, and the
        /// room (floor and wall tops) spans most of the screen (a small room is not a little box in the middle).</summary>
        void Fills(SidRoomView view)
        {
            string name = view.CurrentName;
            var ground = view.renderers.FirstOrDefault(g => g && g.name == "Backdrop " + name);
            Check(ground && !ground.forceRenderingOff, "the " + name.ToLowerInvariant() + " stands over its own coloured ground");
            var cam = SidCamera.I.cam; var r = view.CurrentRect;
            float x0 = 1, x1 = 0, y0 = 1, y1 = 0; bool floorIn = true;
            foreach (var y in new[] { 0f, view.layout.ceiling })
                foreach (var x in new[] { r.xMin, r.xMax }) foreach (var z in new[] { r.yMin, r.yMax })
                {
                    var v = cam.WorldToViewportPoint(view.transform.TransformPoint(new Vector3(x, y, z)));
                    if (y == 0) floorIn &= v.z > 0 && v.x > -0.03f && v.x < 1.03f && v.y > -0.03f && v.y < 1.03f;
                    if (v.z <= 0) continue;
                    x0 = Mathf.Min(x0, Mathf.Clamp01(v.x)); x1 = Mathf.Max(x1, Mathf.Clamp01(v.x)); y0 = Mathf.Min(y0, Mathf.Clamp01(v.y)); y1 = Mathf.Max(y1, Mathf.Clamp01(v.y));
                }
            bool big = r.width > 6.6f || r.height > 6.6f;     // the living room: the view follows you through it
            Check((floorIn || big) && x1 - x0 >= 0.75f && y1 - y0 >= 0.75f, "the " + name.ToLowerInvariant() + " fills the view (room spans " + ((x1 - x0) * 100).ToString("F0") + "% x " + ((y1 - y0) * 100).ToString("F0") + "% of the screen" + (floorIn ? ", its whole floor in view" : "") + ")");
        }
    }
}
