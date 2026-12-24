using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in check of the static POV in locations (SH-034, SH-040), in the real game with point and click
    /// (-sidneyLocationViewAudit [dir] -sidneyClickMove): the ticket's acceptance criteria for the Harbor Arcade and for the
    /// Sidney Harbour Department Store, and no change in every other place you can go into.
    /// * Arcade: entering switches to the fixed view; the camera stays put whatever you do (walk, the turn API, Town
    ///   Overview); the whole room is in the picture and fills the screen; the front wall and ceiling are away and the
    ///   frame is on; no turn arrows, View button or minimap; no bar, only a small Exit in the bottom right corner; a
    ///   machine under the pointer is named by a bubble and clicking it walks you there and opens it; a taken machine
    ///   can't be clicked (and nothing next to it is picked instead); the entrance planks lead out; Exit returns you to Beacon Avenue in the Follow view with the town camera as it was.
    /// * Department store: the same fixed view of the whole sales floor (door wall, ceiling and what hangs from them away);
    ///   only Exit in the corner, and a marker over each of the five sections; a fixture under the pointer lights its
    ///   section's marker and says "Shop · section" by the pointer, and a click on it walks you to the section and opens its
    ///   shop; choosing the pin’s Browse option does the same; closing the shop puts you back in the same view; the aisles stay
    ///   walkable floor; the register can be worked; the entrance planks and Exit lead out to Beacon Avenue.
    /// * Every other place behind a door has its own room view and hides the outdoor controls.
    /// Screenshots and checks.txt go to the folder given (default LocalToolData/LocationView next to the build).</summary>
    public sealed class SidLocationViewAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyLocationViewAudit") && !FindAnyObjectByType<SidLocationViewAudit>())
                new GameObject("Location view audit").AddComponent<SidLocationViewAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyLocationViewAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "LocationView"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message); } };
            StartCoroutine(Guarded());
        }

        IEnumerator Guarded()
        {
            var run = Run();
            while (true)
            {
                object cur;
                try { if (!run.MoveNext()) break; cur = run.Current; }
                catch (Exception e) { Check(false, "the audit ran to the end (" + e.GetType().Name + ": " + e.Message + ")"); break; }
                yield return cur;
            }
            Finish();
        }

        void Check(bool ok, string name)
        {
            results.Add((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
        }
        void Info(string line) { results.Add("INFO " + line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); }

        IEnumerator Capture(string name, float delay = 0.5f)
        {
            yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            yield return null;
        }

        static bool Visible(Button b)
        {
            if (!b || !b.isActiveAndEnabled) return false;
            var rt = (RectTransform)b.transform; var corners = new Vector3[4]; rt.GetWorldCorners(corners);
            var a = RectTransformUtility.WorldToScreenPoint(null, corners[0]); var c = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
            return a.x >= 0 && a.y >= 0 && c.x <= Screen.width && c.y <= Screen.height && (c - a).x > 60;
        }

        static GameObject HudPart(string name)
        {
            var hud = SidHUD.I ? SidHUD.I.transform : null;
            if (!hud) return null;
            foreach (Transform t in hud) if (t.name == name) return t.gameObject;
            return null;
        }
        static bool HudShows(string name) { var g = HudPart(name); return g && g.activeInHierarchy; }

        /// <summary>Point at a world spot (the screen point the camera sees it at), optionally clicking there.</summary>
        static void PointAt(SidPlayer p, Vector3 world, bool press)
        {
            var sp = SidCamera.I.cam.WorldToScreenPoint(world);
            p.Click.TestPointer = new Vector2(sp.x, sp.y);
            p.Click.TestPress = press;
        }
        static Vector3 ColliderTop(GameObject g)
        {
            var b = g.GetComponent<Collider>().bounds;
            return new Vector3(b.center.x, b.max.y - 0.25f, b.center.z);
        }

        IEnumerator WaitFor(Func<bool> done, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < until) yield return null;
        }

        // -sidneyLocationViewAudit <folder> -sidneyClickMove -sidneyPinsOnly
        static bool RoomCamera(SidStore store)
        {
            var view = store.GetComponent<SidFixedRoomView>();
            return SidLocationView.On || (SidCoffeeShopView.I && SidCoffeeShopView.I.Active) ||
                (SidLibraryView.I && SidLibraryView.I.Active) ||
                (view && view.Active && view.ExitDoor && view.ExitButton && view.ExitButton.isActiveAndEnabled &&
                 store.room.GetComponentsInChildren<MeshRenderer>().Any(r => r.name == "Open room (fixed view)"));
        }

        IEnumerator AuditPins()
        {
            var game = SidGame.I;
            var hud = SidLocationHud.I.Pins;
            var doors = SidInteractable.All.Where(i => i && i.kind == SidKind.Door && i.interior && i.target && !SidRoom.Of(i.transform)).ToArray();
            var stores = SidStore.All.Where(s => s && s.room && s.outside).ToArray();
            Check(stores.Length > 0, "town has storefronts");
            Check(!FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Any(f => SidYardClear.IsFence(f.name)), "residential fence meshes and their colliders are gone");
            var life = FindAnyObjectByType<SidNeighbourLife>();
            Check(life && life.ParkVisitors > 0 && life.ParkVisitors <= 4, "park has at most four dedicated visitors (" + (life ? life.ParkVisitors : 0) + ")");
            SidSave.Settings.reduceMotion = true;
            foreach (var store in stores)
            {
                var door = doors.FirstOrDefault(i => i && SidRoom.Of(i.target) == store.room);
                Check(door, store.id + " has an entrance");
                if (!door) continue;
                game.PlaceAt(new SidSpawn { pos = door.target.position, yaw = door.target.eulerAngles.y, room = store.room });
                yield return new WaitForSecondsRealtime(.6f);
                Check(RoomCamera(store) && !SidHUD.I.viewButton.gameObject.activeInHierarchy, store.id + " uses a fixed room camera without Town view");
                var pins = hud.pins;
                int expected = store.id == "library" ? 2 : store.id == "cafe" || store.id == "dealership" ? 4 : 0;
                Check((expected > 0 ? pins.Count == expected : pins.Count > 0) && pins.All(p => p.data.choices.Length > 0),
                    store.id + " has " + pins.Count + " pins, " + pins.Count(p => p.Shown) + " in view");
                if (store.id == "restaurant") Check(pins.Any(p => p.data.target && p.data.target.kind == SidKind.Shop), "the back bar has a menu pin");
                if (store.id == "stitchery") Check(pins.Any(p => p.data.external), "the design display has a website pin");
                if (store.id == "market") Check(pins.Any(p => p.Shown && p.data.title == "Fresh Market · Coming soon"), "market status");
                if (store.id == "books" || store.id == "library" || store.id == "stitchery")
                {
                    var links = new List<string>();
                    var library = SidBookstore.OpenLink;
                    var stitchery = SidStitchery.WebsiteOpener;
                    try
                    {
                        SidBookstore.OpenLink = SidStitchery.WebsiteOpener = links.Add;
                        foreach (var option in pins.Where(p => p.Shown).Select(p => p.data))
                            foreach (var choice in option.choices)
                                if (option.external || choice.label == "Buy Thea’s Books Online") choice.run();
                    }
                    finally { SidBookstore.OpenLink = library; SidStitchery.WebsiteOpener = stitchery; }
                    if (store.id == "books") Check(store.label == "Sidney Bookstore" && links.OrderBy(l => l).SequenceEqual(new[] { SidBookstore.BookshopUrl, SidBookstore.TheaBooksUrl, SidBookstore.AuthorUrl, SidBookstore.PuzzlesUrl }.OrderBy(l => l)) && !store.room.GetComponentsInChildren<SidInteractable>(true).Any(i => i.seat), "bookstore purchase and reader links, no seats");
                    if (store.id == "library") Check(links.Count == 0 && pins.All(p => !p.data.external) && pins.Select(p => p.data.label).OrderBy(l => l).SequenceEqual(new[] { "Join the Mystery Club", "Work as a Librarian" }),
                        "the library has its two actions, the Mystery Club and the librarian's job, and no website link (" + string.Join(", ", pins.Select(p => p.data.label)) + ")");
                    if (store.id == "stitchery") Check(links.Contains("https://victoriasampler.com/") && links.Contains(SidStitchery.CoursesUrl), "Stitchery courses and sampler links");
                }
                if (expected != 0) Check(pins.Count(p => p.data.job) == 1 && pins.All(p => p.Shown), store.id + " has one shift and all pins in view");
                foreach (var pin in pins.Where(p => p.Shown).ToArray())
                {
                    if (store.id == "house" && pin.data.choices.Length == 1)
                    {
                        // (at home a pin with one thing to do does it on the first click, with no card)
                        pin.button.onClick.Invoke();
                        // (the player walks up to it first)
                        yield return WaitFor(() => SidChoreBoard.IsOpen || SidWindows.HasOpen || !game.CanUseGameplayInput, 12);
                        yield return new WaitForSecondsRealtime(.6f);
                        Check(hud.Selected == null && !hud.Sheet && (SidChoreBoard.IsOpen || SidWindows.HasOpen || !game.CanUseGameplayInput), store.id + " opens " + pin.data.title + " straight away");
                        if (SidChoreBoard.IsOpen) SidChoreBoard.Current.Quit(); else SidWindows.Escape();
                        yield return WaitFor(() => game.CanUseGameplayInput, 5);
                        Check(game.CanUseGameplayInput, "dismissed " + pin.data.title);
                        continue;
                    }
                    pin.button.onClick.Invoke();
                    yield return null;
                    Check(hud.Selected == pin && hud.Sheet && hud.Sheet.GetComponentsInChildren<Button>().Length == pin.data.choices.Length + 1 &&
                        pins.All(p => p == pin || !p.button.interactable), store.id + " opens " + pin.data.title);
                    if (!hud.Sheet) continue;
                    if (store.id == "books" && pin.data.external)
                    {
                        string opened = null;
                        var old = SidBookstore.OpenLink;
                        try { SidBookstore.OpenLink = url => opened = url; hud.Sheet.GetComponentInChildren<Button>().onClick.Invoke(); }
                        finally { SidBookstore.OpenLink = old; }
                        Check(opened == SidBookstore.TheaBooksUrl, "author link uses the bookstore URL");
                    }
                    else if (store.id == "library" && pin.data.job)
                    {
                        hud.Sheet.GetComponentInChildren<Button>().onClick.Invoke();
                        yield return new WaitForSecondsRealtime(.8f);
                        Check(SidJobs.Current == SidJob.Cashier && SidJobCashier.I.CurrentVenue?.id == "library" &&
                            SidJobs.Goal().title.StartsWith("Librarian"), "start a librarian shift at Sidney Library");
                        SidJobs.Stop();
                    }
                    else SidWindows.Escape();
                    yield return null;
                    Check(hud.Selected == null && !hud.Sheet, "dismissed " + pin.data.title);
                }
                game.PlaceAt(new SidSpawn { pos = store.outside.position, yaw = store.outside.eulerAngles.y });
                yield return null;
            }
            var fish = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Shop && i.id == "fishmarket");
            if (fish)
            {
                game.PlaceAt(new SidSpawn { pos = fish.transform.position + Vector3.back * 3 });
                yield return new WaitForSecondsRealtime(.6f);
                Check(hud.pins.Any(p => p.data.target == fish), "the open-air fish market has a pin");
            }
            var housing = SidHousing.I;
            if (housing && housing.Mine == null) housing.TestClaim(housing.PlotIds.First(), "");
            bool entered = housing && housing.TestEnter();
            Check(entered, "enter a home for the phone checks");
            if (entered)
            {
                yield return WaitFor(() => SidLocationView.Active && SidLocationView.Active.home != null && game.Mode == SidGame.GameMode.Play, 10);
                yield return new WaitForSecondsRealtime(.5f);
                Check(!hud.pins.Any(p => p.data.label == "Home Options") && SidLocationHud.I.Actions.Count == 3, "rooms in an owned house have home actions (the corner buttons, no pin)");
                Check(!SidHUD.I.viewButton.gameObject.activeInHierarchy, "no Town view in the house");
                var mine = housing.Mine;
                var candidate = housing.types.FirstOrDefault(t => t != null && t.prefab && !housing.OwnsDesign(t) &&
                    mine.plot.types.Contains(t.id) && mine.plot.Takes(t) && !mine.plot.Pairs(t));
                Check(candidate != null && !housing.CanUseDesign(candidate), "unowned models cannot be applied");
                if (candidate == null) yield break;
                SidSave.State.ownedHouseDesigns.Add(candidate.id);
                int coins = SidSave.State.coins;
                SidPhone.Open();
                yield return new WaitForSecondsRealtime(.6f);
                Check(SidPhoneKit.Tex("img-house") && SidPhoneScreen.Press("app:my-house"), "My House opens from the phone");
                yield return null;
                var catalogue = FindAnyObjectByType<SidHouseCatalogue>();
                Button Action(string label) => catalogue ? catalogue.GetComponentsInChildren<Button>()
                    .FirstOrDefault(b => b.GetComponentInChildren<Text>() && b.GetComponentInChildren<Text>().text.StartsWith(label)) : null;
                var tile = Action(candidate.label + "\n");
                Check(tile, "a second owned model appears");
                if (!tile) yield break;
                tile.onClick.Invoke();
                var use = Action("Use this house");
                Check(use && use.interactable, "the owned model fits");
                if (!use) yield break;
                use.onClick.Invoke();
                yield return WaitFor(() => !housing.Building, 12);
                var rebuilt = housing.Mine;
                Check(rebuilt.type == candidate && SidSave.State.coins == coins && !SidRoom.Current, "phone switches homes without charging again and returns outside");
                var box = rebuilt.mailbox.pointerModel;
                Check(box && Mathf.Abs(Mathf.Abs(rebuilt.root.transform.InverseTransformPoint(box.position).x - candidate.doorLocal.x) - 1.05f) < .02f &&
                    Vector3.Distance(box.position + Vector3.up, rebuilt.mailbox.transform.position) < .02f, "post and prompt follow the new front door");
            }
        }

        // -sidneyDriveChecks exercises the live street graph, storefronts and parking controller.
        IEnumerator AuditDriving()
        {
            yield return WaitFor(() => SidGame.I.CanUseGameplayInput && SidTownOverview.Blocked() == null, 6);
            yield return CheckCrosswalks();
            var view = SidHUD.I.viewButton;
            var caption = view.GetComponentInChildren<Text>();
            Check(view.targetGraphic && view.targetGraphic.name == "Face" && caption.text == SidHudView.TownWords,
                "Town View is the HUD tile");
            view.onClick.Invoke();
            yield return WaitFor(() => SidTownOverview.Active && caption.text == SidHudView.BackWords, 4);
            Check(SidTownOverview.Active && caption.text == SidHudView.BackWords, "switch to Back to me");
            view.onClick.Invoke();
            yield return WaitFor(() => !SidTownOverview.Active, 5);
            yield return WaitFor(() => caption.text == SidHudView.TownWords, 3);
            Check(!SidTownOverview.Active && caption.text == SidHudView.TownWords, "return to player");

            var car = SidVehicle.Player;
            car.Enter();
            yield return null;
            var around = GameObject.Find("Drive around")?.GetComponent<Button>();
            if (around) around.onClick.Invoke();
            else if (SidWindows.HasOpen) SidWindows.CloseTop();
            yield return null;
            Check(SidVehicle.Driving == car, "driver entered");
            Check(SidHUD.I.GetComponentsInChildren<Text>().Any(t => t.text == "Click on the street to drive"), "Drive around prompt");
            var mode = HudPart("Driving mode");
            Check(mode && mode.activeInHierarchy && mode.GetComponentInChildren<Text>().text.StartsWith("Manual") &&
                !mode.GetComponent<CanvasGroup>().blocksRaycasts, "manual mode leaves street clicks available");

            var stops = SidDriveMenu.Places().Where(p => p.Available).ToList();
            Check(stops.Any(p => p.DriveStop == SidCozyData.Get("wharf").stand && p.position != p.DriveStop),
                "pedestrian Fish Market uses the wharf drop-off");
            Check(stops.Count > 0, "destinations available");
            Check(stops.Any(s => s.label == "Sidney Bookstore") && stops.Any(s => s.label == "Sidney Library") &&
                stops.Any(s => s.label == "Fresh Market · Coming soon"), "distinct bookstore, library and market stops");
            foreach (var stop in stops)
            {
                bool planned = stop.StartDrive(car);
                float walk = Vector3.Distance(stop.DriveStop, SidCarCall.Destination);
                Check(planned && walk < 24.1f, $"{stop.label} {stop.DriveStop:F1} to {SidCarCall.Destination:F1}, walk {walk:F1}m " +
                    (planned ? "" : SidCarCall.Debug));
                SidCarCall.Manual(car);
            }

            Check(SidCarCall.DriveTo(car, SidBank.I.store.DoorPosition, true), "guided bank trip can park and exit");
            SidCarCall.Manual(car);
            SidTrafficCar npc = null;
            foreach (var edge in SidCozyData.Edges)
            {
                if (Vector3.Distance(SidCozyData.Nodes[edge.a], SidCozyData.Nodes[edge.b]) < 75) continue;
                npc = SidTraffic.I.Spawn(SidTownCar.Prefab(0), edge.a, edge.b, .30f, 44);
                if (npc) break;
            }
            Check(npc, "spawn an NPC in a clear lane");
            if (npc)
            {
                var barrier = new GameObject("NPC obstruction");
                var forward = npc.transform.forward;
                barrier.transform.position = npc.transform.position + forward * 10 + Vector3.up;
                barrier.AddComponent<BoxCollider>();
                Physics.SyncTransforms();
                float until = Time.time + 14, furthest = float.NegativeInfinity;
                while (Time.time < until)
                {
                    float location = Vector3.Dot(npc.transform.position, forward);
                    furthest = Mathf.Max(furthest, location);
                    if (furthest - location > .5f) break;
                    yield return null;
                }
                Check(Time.time < until, "NPC backs away from obstruction " + npc.BlockedBy);
                Destroy(barrier);
                yield return new WaitForSeconds(4);
                Check(Vector3.Dot(npc.transform.position, forward) > furthest + 1, "NPC resumes the route");
                Destroy(npc.gameObject);
                yield return null;
            }

            // Exercise an actual menu trip from a nearby lane after checking the full list.
            bool drove = false;
            foreach (var stop in stops.Where(p => p.door && p.label != "My home"))
            {
                if (!stop.StartDrive(car)) continue;
                var bay = SidCarCall.Destination;
                SidCarCall.Manual(car);
                var candidate = SidVehiclePlacement.Bays(car.transform, car.Footprint, bay, 1, visiting: true)
                    .OrderBy(b => (bay-b.pos).sqrMagnitude).FirstOrDefault();
                if (candidate.u == null || candidate.s < 29) continue;
                float length = Vector3.Distance(SidCozyData.Nodes[candidate.u], SidCozyData.Nodes[candidate.v]);
                var lane = SidTraffic.I.LanePosition(candidate.u, candidate.v, (candidate.s-12)/length);
                if (!SidVehiclePlacement.TryPose(car.transform, car.Footprint, lane, candidate.yaw, out var at, out var rot)) continue;
                car.transform.SetPositionAndRotation(at, rot); Physics.SyncTransforms();
                if (car.ObstacleAhead(14) || !stop.StartDrive(car)) continue;
                if (SidCarCall.PathLength > 20) { SidCarCall.Manual(car); continue; }
                float until = Time.time + 16;
                while (SidCarCall.Active && Time.time < until) yield return null;
                drove = SidCarCall.Outcome == "arrived" && (car.transform.position-stop.position).magnitude < 24.1f;
                Info(stop.label + " arrival " + SidCarCall.Outcome + " " + SidCarCall.Debug);
                SidCarCall.Manual(car);
                break;
            }
            Check(drove, "drive to a selected entrance and park");

            // Put the car on an empty stretch and temporarily block its nose.
            foreach (var edge in SidCozyData.Edges)
            {
                var a = SidCozyData.Nodes[edge.a]; var b = SidCozyData.Nodes[edge.b];
                if (Vector3.Distance(a,b) < 75) continue;
                var lane = SidTraffic.I.LanePosition(edge.a, edge.b, .45f);
                float yaw = Quaternion.LookRotation(b-a).eulerAngles.y;
                if (!SidVehiclePlacement.TryPose(car.transform, car.Footprint, lane, yaw, out var at, out var rot)) continue;
                car.transform.SetPositionAndRotation(at, rot); Physics.SyncTransforms();
                if (car.ObstacleAhead(14) || car.ObstacleBehind(20) || !SidCarCall.DriveTo(car, at, true)) continue;
                Check(SidCarCall.PathLength < 28, $"local parking path {SidCarCall.PathLength:F1}m from {at:F1}");
                var blocker = new GameObject("Temporary traffic obstruction");
                blocker.transform.position = at + car.transform.forward * 2.8f + Vector3.up;
                blocker.AddComponent<BoxCollider>();
                Physics.SyncTransforms();
                float start = Time.time;
                while (SidCarCall.Active && car.Speed >= -.2f && Time.time - start < 6) yield return null;
                Check(car.Speed < -.2f, "autodrive backs up when blocked " + SidCarCall.Debug);
                Destroy(blocker);
                while (SidCarCall.Active && Time.time - start < 20) yield return null;
                Check(!SidVehicle.Driving && SidCarCall.Outcome == "arrived" && Vector3.Distance(at, car.transform.position) < 27.1f &&
                    SidVehiclePlacement.LegalParking(car.transform, car.Footprint), "park and exit locally " + SidCarCall.Debug);
                yield break;
            }
            Check(false, "found a street for parking checks");
        }

        IEnumerator CheckCrosswalks()
        {
            var graph = SidTraffic.I.Adj;
            var samples = new List<Vector3>();
            int unsafeLegs = 0;
            foreach (var junction in graph.Where(j => j.Value.Count >= 3))
            foreach (var next in junction.Value)
            {
                var centre = SidCozyData.Nodes[junction.Key];
                var road = (SidCozyData.Nodes[next] - centre).normalized;
                var across = Vector3.Cross(Vector3.up, road);
                float start = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(junction.Key, road, graph));
                var mid = centre + road * (start + SidTraffic.CrosswalkWidth / 2);
                samples.Add(mid);
                if (SidSignal.WaitAtKerb(mid, across) || !SidSignal.CrosswalkExit(mid, across, out var exit) ||
                    SidSignal.OnCrosswalk(exit) || Vector3.Dot(exit - mid, across) <= SidTraffic.HalfWidth(junction.Key, next)) unsafeLegs++;
            }
            Check(samples.Count > 0 && unsafeLegs == 0, $"crossing exits for {samples.Count} town junction legs, {unsafeLegs} unsafe");
            var eye = SidCamera.I.transform.position;
            foreach (bool distant in new[] { false, true })
            {
                var walker = SidWalker.All.FirstOrDefault(w => w && w.Idle && w.areaRadius <= 0);
                bool placed = false;
                if (walker)
                {
                    foreach (var mid in samples.OrderBy(p => (p - eye).sqrMagnitude * (distant ? -1 : 1)))
                    {
                        if (!UnityEngine.AI.NavMesh.SamplePosition(mid, out var hit, .5f, walker.agent.areaMask) ||
                            !walker.agent.Warp(hit.position)) continue;
                        placed = true;
                        walker.agent.ResetPath();
                        walker.WaveBack(SidPlayer.I.transform);
                        Check(!walker.Idle && SidSignal.OnCrosswalk(walker.transform.position), "no idle activity on crossing " + mid);
                        float until = Time.time + 12;
                        while (Time.time < until && SidSignal.OnCrosswalk(walker.transform.position)) yield return null;
                        Check(!SidSignal.OnCrosswalk(walker.transform.position), $"walker clears {mid}, now at {walker.transform.position}, awake {walker.isActiveAndEnabled}");
                        break;
                    }
                }
                if (!placed) Check(false, "found a walker and navigable crossing");
            }
        }

        // Opt in to actual end-to-end trips, including a blocked departure and the
        // Fish Market's final walk. Keep the ordinary planning audit fast.
        IEnumerator AllDrives()
        {
            var car = SidVehicle.Player;
            yield return new WaitForSeconds(.5f);
            if (!SidVehicle.Driving) car.Enter();
            if (SidWindows.HasOpen) SidWindows.CloseTop();
            yield return null;
            var stops = SidDriveMenu.Places().Where(p => p.Available).OrderBy(p => p.position != p.DriveStop)
                .ThenBy(p => p.position.x).ToList();
            var mode = HudPart("Driving mode");
            Check(stops.Count > 0 && mode && SidVehicle.Driving == car, "ready for all destination drives");
            if (!mode || stops.Count == 0) yield break;
            var track = mode.transform.Find("Bar/Fill") as RectTransform;
            float previousStep = Time.captureDeltaTime;
            Time.captureDeltaTime = .08f;
            try
            {
                var distant = stops.Where(s => s.position == s.DriveStop && s != stops[0])
                    .OrderByDescending(s => (s.DriveStop - car.transform.position).sqrMagnitude).First();
                var blockers = new GameObject("Blocked departure");
                foreach (float direction in new[] { -1f, 1f })
                {
                    var wall = blockers.AddComponent<BoxCollider>();
                    wall.center = car.transform.position + car.transform.forward * (direction * 2.8f) + Vector3.up;
                    wall.size = new Vector3(1.2f, 2, 1.2f);
                }
                Physics.SyncTransforms();
                distant.StartDrive(car);
                float limit = Time.time + 30;
                while (SidCarCall.Active && Time.time < limit) yield return null;
                Check(SidCarCall.Outcome == "arrived" && Vector3.Distance(distant.DriveStop, car.transform.position) < 24.1f &&
                    SidVehiclePlacement.LegalParking(car.transform, car.Footprint), "blocked departure recovered at " + distant.label + " " + SidCarCall.Debug);
                Destroy(blockers);
                yield return null;
                foreach (var stop in stops)
                {
                    bool started = stop.StartDrive(car);
                    float start = Time.time, last = 0;
                    bool backwards = false, shown = false;
                    while (SidCarCall.Active && Time.time - start < 605)
                    {
                        float progress = SidCarCall.Progress;
                        backwards |= progress < last;
                        last = progress;
                        if (!shown && track && track.gameObject.activeInHierarchy && track.anchorMax.x > 0 &&
                            mode.GetComponentInChildren<Text>().text.StartsWith("Automatic  ·  " + stop.label)) shown = true;
                        yield return null;
                    }
                    float walk = Vector3.Distance(car.transform.position, stop.DriveStop);
                    Check(started && SidCarCall.Outcome == "arrived" && walk < 24.1f && !car.Autopilot && !backwards && shown && last > .9f &&
                        SidCarCall.HeldJunction == null && SidVehiclePlacement.LegalParking(car.transform, car.Footprint),
                        $"{stop.label} reached in {Time.time - start:F1}s, walk {walk:F1}m, progress {last:P0}, visible {shown}, {SidCarCall.Debug}");
                    if (SidCarCall.Active) { SidCarCall.Cancel(); yield break; }
                }
                // Fill every visitor bay near a distant entrance, leaving the
                // pavement free. The driver must still arrive at the door.
                yield return new WaitForSeconds(1);
                if (!SidVehicle.Driving) car.Enter();
                if (SidWindows.HasOpen) SidWindows.CloseTop();
                var full = stops.First();
                var lot = new GameObject("Occupied curb");
                foreach (var bay in SidVehiclePlacement.Bays(car.transform, car.Footprint, full.DriveStop, 24, visiting: true))
                {
                    var obstacle = lot.AddComponent<BoxCollider>();
                    obstacle.center = bay.pos + Vector3.up * .7f;
                    obstacle.size = new Vector3(1, 1.4f, 1);
                }
                Physics.SyncTransforms();
                Check(full.StartDrive(car), "a full block still accepts a destination");
                SidCarCall.Manual(car);
                yield return new WaitForSeconds(1.5f);
                Check(SidVehicle.Driving == car && !car.Autopilot && SidCarCall.Outcome == "cancelled" &&
                    Vector3.Distance(SidPlayer.I.transform.position, full.position) > 24, "manual control cancels assisted travel");
                full.StartDrive(car);
                limit = Time.time + 5;
                while (SidCarCall.Active && Time.time < limit) yield return null;
                Check(SidCarCall.Outcome == "arrived" && !SidVehicle.Driving && !car.Autopilot &&
                    Vector3.Distance(SidPlayer.I.transform.position, full.position) < 4,
                    "doorstep drop-off with every curb occupied, " + SidCarCall.Debug);
                Destroy(lot);
                yield return new WaitForSeconds(.5f);
            }
            finally { Time.captureDeltaTime = previousStep; }
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I;
            game.NewGame("View check", new SidLook());
            yield return new WaitForSecondsRealtime(7);
            var player = SidPlayer.I; var cam = SidCamera.I;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            Check(SidPov.Click, "point and click play (-sidneyClickMove)");
            // (the arrival glide hands over to Follow; wait for it)
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && !SidTownOverview.Active, 15);

            var ground = FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)
                .Where(m => m.name.StartsWith("Ground_") && m.sharedMesh && m.sharedMesh.isReadable).ToArray();
            bool PicketTop(Vector3 p) => p.x < -30 && Mathf.Abs(p.y - 1.239f) < .0002f && Mathf.Abs(p.z) > 87;
            Check(ground.Length > 0 && ground.All(m => !m.sharedMesh.vertices.Any(v => PicketTop(m.transform.TransformPoint(v)))),
                $"no picket tops baked into {ground.Length} ground meshes");
            var args = Environment.GetCommandLineArgs();
            if (args.Contains("-sidneyDriveChecks"))
            {
                // Give navigation and braking the same simulation step on slow
                // batch machines as in the end-to-end driving checks.
                float previousStep = Time.captureDeltaTime;
                Time.captureDeltaTime = .08f;
                try { yield return AuditDriving(); }
                finally { Time.captureDeltaTime = previousStep; }
            }
            if (args.Contains("-sidneyAllDrives")) yield return AllDrives();
            if (args.Contains("-sidneyPinsOnly")) yield return AuditPins();
            if (args.Contains("-sidneyDriveChecks") || args.Contains("-sidneyAllDrives") || args.Contains("-sidneyPinsOnly")) yield break;
            var store = SidStore.Get("arcade");
            var room = store ? store.room : null;
            var view = room ? room.GetComponent<SidLocationView>() : null;
            Check(view, "the Harbor Arcade's room has a fixed view (SidLocationView)");
            if (!view) yield break;
            Check(view.exit && view.exit.kind == SidKind.Door && view.exit.target == store.outside, "its way out is the door back to Beacon Avenue");
            Check(view.cutaway.Length == 2 && view.cutaway.All(r => r) && view.frame.Length == 1 && view.frame[0], "it knows its door wall, ceiling and diorama frame (" + view.cutaway.Length + ", " + view.frame.Length + ")");
            Check(view.actions.Length == 0, "no action buttons: the machines themselves are clicked (" + view.actions.Length + ")");
            var machines = room.GetComponentsInChildren<SidInteractable>(true).Where(i => i && i.kind == SidKind.Arcade).ToList();      // (the room is off until you go in)
            int proxies = room.GetComponentsInChildren<SidClickProxy>(true).Count(p => p.use && p.use.kind == SidKind.Arcade);
            Check(machines.Count == 20 && proxies == 40, "every cabinet and stool is clickable itself (" + machines.Count + " machines, " + proxies + " clickable objects)");
            Check(!SidLocationView.On, "out on the street there is no fixed view");
            var clearBefore = cam.cam.clearFlags; var bgBefore = cam.cam.backgroundColor;

            // ---------------------------------------------------------------- in through the street door
            player.Teleport(store.outside.position, store.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            var door = player.Target;
            Check(door && door.kind == SidKind.Door && SidRoom.Of(door.target) == room, "at the arcade's street door, the prompt is its door (" + (door ? door.Prompt : "none") + ")");
            if (door) game.Interact(door);
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && player.InInterior, 6);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(player.InInterior && SidRoom.Current == room, "entering puts you inside the arcade");
            Check(SidLocationView.Active == view && cam.mode == SidCamera.CamMode.Follow, "entering switches to the arcade's fixed view");
            var pose = (cam.transform.position, cam.transform.rotation);
            var fwd = cam.transform.forward;
            float down = Mathf.Asin(-fwd.y) * Mathf.Rad2Deg;
            float facing = Mathf.Abs(Mathf.DeltaAngle(Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, Vector3.up)).eulerAngles.y, room.transform.eulerAngles.y + 180));
            Check(Mathf.Abs(down - view.pitch) < 0.5f && facing < 0.5f, "the camera looks into the room from the door side, " + down.ToString("F1") + " degrees down (off the room's axis by " + facing.ToString("F2") + ")");
            Check(!view.Contains(cam.transform.position, 0) && cam.transform.position.y > room.transform.position.y + view.height, "the camera stands outside the room, above its walls (" + cam.transform.position.ToString("F1") + ")");
            Check(view.cutaway.All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) && view.frame.All(r => r.enabled),
                "the door wall and ceiling are taken away (shadows only) and the diorama frame is on");
            Check(cam.cam.clearFlags == CameraClearFlags.SolidColor, "behind the room: the view's dark backdrop");
            // the whole room in the picture, filling the screen
            var corners = view.FrameCorners().Select(p => cam.cam.WorldToViewportPoint(p)).ToList();
            float x0 = corners.Min(p => p.x), x1 = corners.Max(p => p.x), y0 = corners.Min(p => p.y), y1 = corners.Max(p => p.y);
            var safe = SidLocationView.Safe;
            Check(corners.All(p => p.z > 0) && x0 >= safe.xMin - 0.005f && x1 <= safe.xMax + 0.005f && y0 >= safe.yMin - 0.005f && y1 <= safe.yMax + 0.005f,
                "every corner of the room and its frame is in the picture (x " + x0.ToString("F3") + ".." + x1.ToString("F3") + ", y " + y0.ToString("F3") + ".." + y1.ToString("F3") + ")");
            Check((x1 - x0) / safe.width > 0.96f || (y1 - y0) / safe.height > 0.96f, "the room fills the picture (" + ((x1 - x0) / safe.width).ToString("P0") + " of its width, " + ((y1 - y0) / safe.height).ToString("P0") + " of its height)");
            var pv = cam.cam.WorldToViewportPoint(player.transform.position + Vector3.up);
            Check(pv.z > 0 && pv.x > 0.05f && pv.x < 0.95f && pv.y > 0.12f && pv.y < 0.95f, "you are in the picture, standing inside the door (" + pv.ToString("F2") + ")");
            // the interface
            var hud = SidLocationHud.I;
            Check(hud && Visible(hud.ExitButton), "its Exit button is on screen");
            Check(hud && hud.Actions.Count == 0, "and nothing else: no bar, no action buttons (" + (hud ? hud.Actions.Count : -1) + ")");
            if (hud && hud.Dock)
            {
                var c = new Vector3[4]; hud.Dock.GetWorldCorners(c);
                float w = (c[2].x - c[0].x) / Screen.width, ht = (c[2].y - c[0].y) / Screen.height;
                Check(c[0].x / Screen.width > 0.8f && c[2].y / Screen.height < 0.12f && w < 0.12f && ht < 0.08f,
                    "Exit is small and tucked in the bottom right corner, over the room (" + (w * 100).ToString("F0") + "% x " + (ht * 100).ToString("F0") + "% of the screen, from x " + (c[0].x / Screen.width).ToString("F2") + ")");
            }
            Check(!HudShows("View controls"), "no turn arrows or View button (the view can't be turned or swapped)");
            Check(!HudShows("Minimap"), "the minimap is put away (the room fills the screen)");
            Check(SidPhoneScreen.HudShowing, "the quest card and clock stay (the phone HUD, SH-051)");
            yield return Capture("01-arcade-fixed-view", 0.8f);

            // ---------------------------------------------------------------- the camera stays put
            cam.Turn(90); cam.TurnHeld(30);
            bool overview = SidTownOverview.Enter();
            yield return new WaitForSecondsRealtime(1.2f);
            Check(!overview && !SidTownOverview.Active, "Town Overview can't be opened from inside");
            Check(Vector3.Distance(cam.transform.position, pose.Item1) < 0.001f && Quaternion.Angle(cam.transform.rotation, pose.Item2) < 0.01f, "turning the view (the HUD's turn API) leaves the camera where it is");
            // walk with a click on the floor: you move, the camera does not
            var spot = room.transform.TransformPoint(new Vector3(0, 0, 0.3f));
            var from = player.transform.position;
            PointAt(player, spot, true);
            yield return WaitFor(() => Vector3.ProjectOnPlane(player.transform.position - spot, Vector3.up).magnitude < 0.4f, 8);
            Check(Vector3.ProjectOnPlane(player.transform.position - spot, Vector3.up).magnitude < 0.4f, "a click on the floor walks you there (from " + from.ToString("F1") + " to " + player.transform.position.ToString("F1") + ")");
            Check(Vector3.Distance(cam.transform.position, pose.Item1) < 0.001f && Quaternion.Angle(cam.transform.rotation, pose.Item2) < 0.01f, "walking about, the camera stays where it is");
            Check(SidLocationView.Active == view, "the view stays on while you walk");
            yield return Capture("02-walked-in", 0.2f);

            // ---------------------------------------------------------------- a machine under the pointer, then a click on it
            var m = machines.OrderBy(x => Vector3.Distance(x.transform.position, room.transform.TransformPoint(new Vector3(3.25f, 0, -1.5f)))).First();
            var cab = room.GetComponentsInChildren<SidClickProxy>(true).First(p => p.use == m && p.anchor).gameObject;
            PointAt(player, ColliderTop(cab), false);
            yield return null; yield return null; yield return new WaitForSecondsRealtime(0.4f);
            Check(player.Click.Hover == m, "pointing at a cabinet picks its machine (" + (player.Click.Hover ? player.Click.Hover.name : "nothing") + ", wanted " + m.name + ")");
            Check(hud && hud.BubbleShown && hud.BubbleText == "Play" && hud.BubbleFor == m, "a bubble over it says Play (" + (hud ? hud.BubbleText : "") + ")");
            yield return Capture("03-hover-machine", 0.1f);
            PointAt(player, ColliderTop(cab), true);
            yield return WaitFor(() => SidArcadeMachine.IsOpen, 12);
            Check(SidArcadeMachine.IsOpen && player.SeatedOn == m, "clicking the cabinet walks you to it, sits you down and opens its screen");
            Check(hud && !hud.Dock.gameObject.activeInHierarchy, "Exit steps aside while the machine's screen is up");
            yield return Capture("04-machine-open", 0.4f);
            if (SidArcadeMachine.Current) SidArcadeMachine.Current.TestExit();
            player.Click.TestPointer = null;
            yield return new WaitForSecondsRealtime(0.5f);
            Check(!player.IsSeated && game.Mode == SidGame.GameMode.Play && SidLocationView.Active == view, "Exit on the machine stands you up, back in the fixed view");
            Check(Vector3.Distance(cam.transform.position, pose.Item1) < 0.001f, "the camera is exactly where it was");
            Check(hud && hud.Dock.gameObject.activeInHierarchy, "Exit is back");

            // ---------------------------------------------------------------- a machine somebody is on
            var taken = machines.First(x => x != m && Vector3.Distance(x.transform.position, m.transform.position) > 1.5f);
            taken.occupied = true;
            var takenCab = room.GetComponentsInChildren<SidClickProxy>(true).First(p => p.use == taken && p.anchor).gameObject;
            PointAt(player, ColliderTop(takenCab), false);
            yield return null; yield return null; yield return new WaitForSecondsRealtime(0.2f);
            Check(player.Click.Hover == null, "a machine somebody is playing can't be picked, and nothing next to it is picked instead (" + (player.Click.Hover ? player.Click.Hover.name : "nothing") + ")");
            taken.occupied = false;
            player.Click.TestPointer = null;

            // ---------------------------------------------------------------- the entrance planks lead out
            var entrance = view.transform.TransformPoint(view.entranceCentre);
            PointAt(player, entrance, false);
            yield return null; yield return null; yield return new WaitForSecondsRealtime(0.3f);
            Check(player.Click.Hover == view.exit && hud.BubbleShown && hud.BubbleText == "Leave", "pointing at the entrance planks offers the way out (" + (hud ? hud.BubbleText : "") + ")");
            yield return Capture("05-hover-entrance", 0.1f);
            // the floor just inside the door is floor, not the door
            PointAt(player, room.transform.TransformPoint(new Vector3(0, 0, view.halfDepth - 1.4f)), false);
            yield return null; yield return null;
            Check(player.Click.Hover == null, "the floor just inside the door is walkable floor, not the door (" + (player.Click.Hover ? player.Click.Hover.Prompt : "nothing") + ")");
            player.Click.TestPointer = null;

            // ---------------------------------------------------------------- Exit
            var exitButton = hud ? hud.ExitButton : null;
            if (exitButton) exitButton.onClick.Invoke();
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && !player.InInterior, 6);
            yield return new WaitForSecondsRealtime(0.8f);
            Check(!player.InInterior && !SidRoom.Current && Vector3.Distance(player.transform.position, store.outside.position) < 1.5f, "Exit takes you out to the arcade's door on Beacon Avenue (" + player.transform.position.ToString("F1") + ")");
            Check(!SidLocationView.On && cam.mode == SidCamera.CamMode.Follow && Vector3.Distance(cam.transform.position, player.transform.position) < 16f, "back outside, the Follow camera is with you again (" + Vector3.Distance(cam.transform.position, player.transform.position).ToString("F1") + " m)");
            Check(cam.cam.clearFlags == clearBefore && cam.cam.backgroundColor == bgBefore, "the town camera's sky is back as it was");
            Check(view.cutaway.All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On) && view.frame.All(r => !r.enabled), "the room is put back as built (walls and ceiling drawn, frame off)");
            Check(HudShows("View controls") && HudShows("Minimap") && !(hud && hud.Dock && hud.Dock.gameObject.activeInHierarchy), "the turn arrows, View button and minimap are back; Exit is gone");
            yield return Capture("06-back-on-beacon-avenue", 0.6f);

            // in again, and out over the entrance planks
            player.Teleport(store.outside.position, store.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            if (player.Target) game.Interact(player.Target);
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && player.InInterior, 6);
            yield return new WaitForSecondsRealtime(0.5f);
            Check(SidLocationView.Active == view && Vector3.Distance(cam.transform.position, pose.Item1) < 0.01f, "going in again gives the same fixed view");
            PointAt(player, entrance, true);
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && !player.InInterior, 10);
            player.Click.TestPointer = null;
            yield return new WaitForSecondsRealtime(0.8f);
            Check(!player.InInterior && !SidLocationView.On, "clicking the entrance planks walks you out to the street");

            // ---------------------------------------------------------------- the department store (SH-040)
            if (!Environment.GetCommandLineArgs().Contains("-locviewSkipDept")) yield return DeptStore(game, player, cam);

            // ---------------------------------------------------------------- every other place behind a door
            var others = SidStore.All.Where(s => s && s.room && s.outside && s.id != "arcade").GroupBy(s => s.room).Select(g => g.First()).OrderBy(s => s.label, StringComparer.Ordinal).ToList();
            Info(others.Count + " other places behind doors: " + string.Join(", ", others.Select(s => s.label)));
            int k = 0;
            foreach (var s in others)
            {
                k++;
                var inDoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == s.room && !SidRoom.Of(i.transform));
                if (!inDoor) { Info(s.label + ": no street door found (skipped)"); continue; }
                if (s.room.GetComponent<SidLocationView>()) { Info(s.label + ": has a fixed view of its own"); continue; }
                game.Interact(inDoor);
                yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && SidRoom.Current == s.room, 6);
                yield return new WaitForSecondsRealtime(0.8f);
                bool inside = SidRoom.Current == s.room;
                Check(inside && RoomCamera(s) && !SidHUD.I.viewButton.gameObject.activeInHierarchy, s.label + " has a fixed view and no outdoor controls");
                if (k <= 8) yield return Capture(string.Format("2{0:00}-{1}", k, new string(s.label.Where(char.IsLetterOrDigit).ToArray())), 0.2f);
                var outDoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == s.outside && SidRoom.Of(i.transform) == s.room);
                if (outDoor) game.Interact(outDoor);
                else { var home = (SidGame.HomeSpawn != null ? SidGame.HomeSpawn() : null) ?? game.TownStart(); game.PlaceAt(home); }
                yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && !player.InInterior, 6);
                yield return new WaitForSecondsRealtime(0.3f);
            }
        }

        static Rect ScreenRect(RectTransform rt)
        {
            var c = new Vector3[4]; rt.GetWorldCorners(c);
            return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y);
        }

        /// <summary>The Sidney Harbour Department Store's fixed view (SH-040): framing, the locked camera, Exit, the five
        /// sections' markers and clickable fixtures, the shops they open, the way out.  Starts and ends on the street.</summary>
        IEnumerator DeptStore(SidGame game, SidPlayer player, SidCamera cam)
        {
            const string N = "Department store: ";
            var store = SidStore.Get(SidDepartmentStore.StoreId);
            var room = store ? store.room : null;
            var view = room ? room.GetComponent<SidLocationView>() : null;
            Check(view, N + "its room has a fixed view (SidLocationView)");
            if (!view) yield break;
            Check(view.exit && view.exit.kind == SidKind.Door && view.exit.target == store.outside, N + "its way out is the door back to Beacon Avenue");
            Check(view.cutaway.Length > 2 && view.cutaway.All(r => r) && view.frame.Length >= 1 && view.frame.All(r => r),
                N + "it knows its door wall, its ceiling, what hangs from them, and its diorama frame (" + view.cutaway.Length + ", " + view.frame.Length + ")");
            Check(view.actions.Length == 0, N + "no action buttons: the sections themselves are clicked (" + view.actions.Length + ")");
            var sections = SidDeptCatalog.Sections.ToList();
            var points = room.GetComponentsInChildren<SidInteractable>(true).Where(i => i && i.kind == SidKind.DepartmentStore).ToList();
            Check(view.markers.Length == 5 && view.markerPoints.Length == 5 && sections.All(s => view.markers.Count(m => m && m.id == s.id) == 1),
                N + "each of the five sections wears a marker (" + string.Join(", ", view.markers.Select(m => m ? m.id : "none")) + ")");
            var proxies = room.GetComponentsInChildren<SidClickProxy>(true).Where(p => p.use && p.use.kind == SidKind.DepartmentStore).ToList();
            Check(sections.All(s => proxies.Count(p => p.use.id == s.id) >= 3),
                N + "the things that stand in a section are clickable themselves (" + string.Join(", ", sections.Select(s => s.id + " " + proxies.Count(p => p.use.id == s.id))) + ")");
            Check(!SidLocationView.On, N + "out on the street there is no fixed view");
            var clearBefore = cam.cam.clearFlags; var bgBefore = cam.cam.backgroundColor;

            // ---- in through the street door
            player.Teleport(store.outside.position, store.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            var door = player.Target;
            Check(door && door.kind == SidKind.Door && SidRoom.Of(door.target) == room, N + "at its street door, the prompt is its door (" + (door ? door.Prompt : "none") + ")");
            if (door) game.Interact(door);
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && player.InInterior, 6);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(player.InInterior && SidRoom.Current == room, N + "entering puts you inside");
            Check(SidLocationView.Active == view && cam.mode == SidCamera.CamMode.Follow, N + "entering switches to its fixed view");
            if (SidLocationView.Active != view) yield break;
            var pose = (cam.transform.position, cam.transform.rotation);
            bool Still() => Vector3.Distance(cam.transform.position, pose.Item1) < 0.001f && Quaternion.Angle(cam.transform.rotation, pose.Item2) < 0.01f;
            var fwd = cam.transform.forward;
            float down = Mathf.Asin(-fwd.y) * Mathf.Rad2Deg;
            float facing = Mathf.Abs(Mathf.DeltaAngle(Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, Vector3.up)).eulerAngles.y, room.transform.eulerAngles.y + 180));
            Check(Mathf.Abs(down - view.pitch) < 0.5f && facing < 0.5f, N + "the camera looks into the room from the door side, " + down.ToString("F1") + " degrees down (off the room's axis by " + facing.ToString("F2") + ")");
            Check(!view.Contains(cam.transform.position, 0) && cam.transform.position.y > room.transform.position.y + view.height, N + "the camera stands outside the room, above its walls (" + cam.transform.position.ToString("F1") + ")");
            Check(view.cutaway.All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) && view.frame.All(r => r.enabled),
                N + "the door wall, the ceiling and what hangs from them are taken away (shadows only) and the diorama frame is on");
            Check(cam.cam.clearFlags == CameraClearFlags.SolidColor, N + "behind the room: the view's dark backdrop");
            var corners = view.FrameCorners().Select(p => cam.cam.WorldToViewportPoint(p)).ToList();
            float x0 = corners.Min(p => p.x), x1 = corners.Max(p => p.x), y0 = corners.Min(p => p.y), y1 = corners.Max(p => p.y);
            var safe = SidLocationView.Safe;
            Check(corners.All(p => p.z > 0) && x0 >= safe.xMin - 0.005f && x1 <= safe.xMax + 0.005f && y0 >= safe.yMin - 0.005f && y1 <= safe.yMax + 0.005f,
                N + "every corner of the room and its frame is in the picture (x " + x0.ToString("F3") + ".." + x1.ToString("F3") + ", y " + y0.ToString("F3") + ".." + y1.ToString("F3") + ")");
            Check((x1 - x0) / safe.width > 0.96f || (y1 - y0) / safe.height > 0.96f, N + "the room fills the picture (" + ((x1 - x0) / safe.width).ToString("P0") + " of its width, " + ((y1 - y0) / safe.height).ToString("P0") + " of its height)");
            var pv = cam.cam.WorldToViewportPoint(player.transform.position + Vector3.up);
            Check(pv.z > 0 && pv.x > 0.05f && pv.x < 0.95f && pv.y > 0.08f && pv.y < 0.95f, N + "you are in the picture, standing inside the door (" + pv.ToString("F2") + ")");
            Check(player.Target == null, N + "you arrive clear of the door's own prompt (" + (player.Target ? player.Target.Prompt : "none") + ")");

            // ---- the interface: Exit in the corner, a marker over each section, nothing else
            var hud = SidLocationHud.I;
            Check(hud && Visible(hud.ExitButton), N + "its Exit button is on screen");
            Check(hud && hud.Actions.Count == 0, N + "no bar and no action buttons (" + (hud ? hud.Actions.Count : -1) + ")");
            if (!hud) yield break;
            yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            var marks = hud.Pins.pins.Where(m => m.data.target && m.data.target.kind == SidKind.DepartmentStore).ToList();
            Check(marks.Count == 5 && marks.All(m => m.Shown) && sections.All(s => marks.Count(m => m.data.target.id == s.id && m.data.title == s.name) == 1),
                N + "one pin for every section");
            var rects = marks.Select(m => ScreenRect(m.rt)).ToList(); var dockRect = ScreenRect(hud.Dock);
            Check(rects.All(r => r.xMin >= 0 && r.yMin >= 0 && r.xMax <= Screen.width && r.yMax <= Screen.height), N + "every marker is wholly on the screen");
            bool apart = true;
            for (int i = 0; i < rects.Count; i++) { if (rects[i].Overlaps(dockRect)) apart = false; for (int j = i + 1; j < rects.Count; j++) if (rects[i].Overlaps(rects[j])) apart = false; }
            Check(apart, N + "the markers stand clear of one another and of Exit");
            float covered = rects.Sum(r => r.width * r.height) / (Screen.width * (float)Screen.height);
            Check(covered < 0.05f, N + "the markers are small: together " + covered.ToString("P1") + " of the screen");
            Check(marks.All(m => { var z = SidDepartmentStore.I.Zones.FirstOrDefault(q => q.section == m.data.target.id); var w = m.data.point; return z && z.Contains(new Vector3(w.x, z.transform.position.y + 0.5f, w.z)); }),
                N + "each marker floats over its own section's floor");
            Check(!HudShows("View controls"), N + "no turn arrows or View button");
            Check(!HudShows("Minimap"), N + "the minimap is put away");
            Check(SidPhoneScreen.HudShowing, N + "the quest card and clock stay (the phone HUD, SH-051)");
            yield return Capture("11-department-store-arriving", 0.6f);
            yield return Capture("12-department-store-fixed-view", 4.0f);          // (once the note with its name has gone)

            // ---- the camera stays put
            cam.Turn(90); cam.TurnHeld(30);
            bool overview = SidTownOverview.Enter();
            yield return new WaitForSecondsRealtime(1.2f);
            Check(!overview && !SidTownOverview.Active, N + "Town Overview can't be opened from inside");
            Check(Still(), N + "turning the view leaves the camera where it is");
            // the aisle at a section's shop point is floor: nothing is picked there, and a click walks you to it
            var grocery = points.First(p => p.id == SidDeptCatalog.Grocery);
            var spot = new Vector3(grocery.transform.position.x, room.transform.position.y, grocery.transform.position.z);
            PointAt(player, spot, false);
            yield return null; yield return null;
            Check(player.Click.Hover == null, N + "the aisle in front of a section is walkable floor, not a button (" + (player.Click.Hover ? player.Click.Hover.Prompt : "nothing") + ")");
            var from = player.transform.position;
            PointAt(player, spot, true);
            yield return WaitFor(() => Vector3.ProjectOnPlane(player.transform.position - spot, Vector3.up).magnitude < 0.5f, 12);
            player.Click.TestPointer = null;
            Check(Vector3.ProjectOnPlane(player.transform.position - spot, Vector3.up).magnitude < 0.5f && !SidDeptShop.IsOpen, N + "a click on the floor walks you there, and opens nothing (from " + from.ToString("F1") + " to " + player.transform.position.ToString("F1") + ")");
            Check(Still() && SidLocationView.Active == view, N + "walking about, the camera stays where it is");

            // ---- a fixture under the pointer: its section's marker lights up, "Shop · section" by the pointer; a click opens that shop
            // (for each section, a fixture whose top is in plain view from the camera)
            var seen = new Dictionary<string, GameObject>();
            foreach (var s in sections)
            {
                var pt = points.First(p => p.id == s.id);
                foreach (var px in proxies.Where(p => p.use == pt).OrderByDescending(p => p.GetComponent<Collider>().bounds.size.x * p.GetComponent<Collider>().bounds.size.z))
                {
                    PointAt(player, ColliderTop(px.gameObject), false);
                    yield return null; yield return null;
                    if (player.Click.Hover != pt) continue;
                    seen[s.id] = px.gameObject; break;
                }
                yield return new WaitForSecondsRealtime(0.25f);
                var mk = marks.FirstOrDefault(m => m.data.target == pt);
                Check(seen.ContainsKey(s.id) && mk != null && mk.hover && marks.Count(m => m.hover) == 1 && hud.BubbleShown && hud.BubbleFor == pt && hud.BubbleText == SidDepartmentStore.ShopVerb + " \u00b7 " + s.name,
                    N + s.name + ": pointing at something in it (" + (seen.TryGetValue(s.id, out var g0) ? g0.name : "nothing found") + ") lights its marker and says \"" + hud.BubbleText + "\"");
                if (s.id == SidDeptCatalog.Furniture) yield return Capture("13-hover-furniture", 0.15f);
            }
            player.Click.TestPointer = new Vector2(-4000, -4000);          // (off the screen: null would read the real mouse, wherever it rests)
            yield return null; yield return null; yield return new WaitForSecondsRealtime(0.4f);
            Check(marks.All(m => !m.hover) && !hud.BubbleShown, N + "with the pointer away, no marker is lit and the bubble is gone");
            player.Click.TestPointer = null;

            IEnumerator Shut(SidDeptSection s, string how)
            {
                var shop = SidDeptShop.Current;
                Check(SidDeptShop.IsOpen && shop.Section == s && game.Mode == SidGame.GameMode.Window, N + s.name + ": " + how + " walks you there and opens its shop, and only that one (" + (shop ? shop.Section.name : "none") + ")");
                Check(!hud.Dock.gameObject.activeInHierarchy && marks.All(m => !m.Shown), N + s.name + ": Exit and the markers step aside while the shop is up");
                if (s.id == SidDeptCatalog.Furniture) yield return Capture("14-furniture-shop", 0.4f);
                if (shop) shop.Close();
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.4f);
                Check(!SidDeptShop.IsOpen && game.Mode == SidGame.GameMode.Play && SidLocationView.Active == view && Still(), N + s.name + ": closing the shop puts you back in the same fixed view");
                Check(hud.Dock.gameObject.activeInHierarchy && marks.All(m => m.Shown), N + s.name + ": Exit and the markers are back");
                var pvn = cam.cam.WorldToViewportPoint(player.transform.position + Vector3.up * 0.6f);
                Check(pvn.x > 0.02f && pvn.x < 0.98f && pvn.y > 0.02f && pvn.y < 0.98f, N + s.name + ": you stand in the picture, by the section (" + pvn.ToString("F2") + ")");
            }

            // furniture: by a click on a piece of furniture
            var furn = sections.First(q => q.id == SidDeptCatalog.Furniture);
            if (seen.TryGetValue(furn.id, out var sofa))
            {
                PointAt(player, ColliderTop(sofa), true);
                yield return WaitFor(() => SidDeptShop.IsOpen, 30);
                player.Click.TestPointer = null;
                yield return Shut(furn, "a click on " + sofa.name);
            }
            // the others: by a click on their marker
            foreach (var s in sections.Where(q => q.id != SidDeptCatalog.Furniture))
            {
                var mk = marks.First(m => m.data.target.id == s.id);
                yield return WaitFor(() => mk.button.interactable, 3);
                Check(mk.button.interactable, N + s.name + ": its pin can be clicked");
                mk.button.onClick.Invoke();
                yield return new WaitForSecondsRealtime(.4f);
                Check(hud.Pins.Selected == mk && hud.Pins.Sheet && marks.All(m => m == mk || !m.button.interactable), N + "only the chosen section stays active");
                if (hud.Pins.Sheet) hud.Pins.Sheet.GetComponentInChildren<Button>().onClick.Invoke();
                yield return null;
                Check(player.Click.Using == mk.data.target || SidDeptShop.IsOpen, N + s.name + ": a click on its marker sets you walking to it");
                if (s.id == SidDeptCatalog.Gardening) yield return Capture("15-walking-to-gardening", 1.2f);
                yield return WaitFor(() => SidDeptShop.IsOpen, 40);
                yield return Shut(s, "a click on its marker");
            }
            yield return Capture("16-after-shopping", 0.3f);

            // ---- the register by the door (the cashier job)
            var till = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Job && i.id == "cashier:start:" + SidDepartmentStore.StoreId && i.isActiveAndEnabled && i.Available);
            if (till)
            {
                PointAt(player, till.transform.position, false);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.3f);
                Check(player.Click.Hover == till && hud.BubbleShown && hud.BubbleFor == till, N + "the register by the door can be pointed at and worked (\"" + hud.BubbleText + "\")");
                yield return Capture("17-hover-register", 0.1f);
                player.Click.TestPointer = null;
            }
            else Info(N + "no register job point in the room right now (not checked)");

            // ---- the entrance planks lead out
            var entrance = view.transform.TransformPoint(view.entranceCentre);
            PointAt(player, entrance, false);
            yield return null; yield return null; yield return new WaitForSecondsRealtime(0.3f);
            Check(player.Click.Hover == view.exit && hud.BubbleShown && hud.BubbleText == "Leave", N + "pointing at the entrance planks offers the way out (" + hud.BubbleText + ")");
            yield return Capture("18-hover-entrance", 0.1f);
            PointAt(player, room.transform.TransformPoint(new Vector3(0, 0, view.halfDepth - 1.4f)), false);
            yield return null; yield return null;
            Check(player.Click.Hover == null, N + "the floor just inside the door is walkable floor, not the door (" + (player.Click.Hover ? player.Click.Hover.Prompt : "nothing") + ")");
            player.Click.TestPointer = null;

            // ---- Exit
            hud.ExitButton.onClick.Invoke();
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && !player.InInterior, 6);
            yield return new WaitForSecondsRealtime(0.8f);
            Check(!player.InInterior && !SidRoom.Current && Vector3.Distance(player.transform.position, store.outside.position) < 1.5f, N + "Exit takes you out to its door on Beacon Avenue (" + player.transform.position.ToString("F1") + ")");
            Check(!SidLocationView.On && cam.mode == SidCamera.CamMode.Follow && Vector3.Distance(cam.transform.position, player.transform.position) < 16f, N + "back outside, the Follow camera is with you again (" + Vector3.Distance(cam.transform.position, player.transform.position).ToString("F1") + " m)");
            Check(cam.cam.clearFlags == clearBefore && cam.cam.backgroundColor == bgBefore, N + "the town camera's sky is back as it was");
            Check(view.cutaway.All(r => r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) && view.frame.All(r => !r.enabled), N + "the room is put back as built (walls, ceiling, lamps and signs drawn, frame off)");
            Check(HudShows("View controls") && HudShows("Minimap") && !(hud.Dock && hud.Dock.gameObject.activeInHierarchy) && hud.Pins.pins.All(m => !m.data.target || m.data.target.kind != SidKind.DepartmentStore), N + "the turn arrows, View button and minimap are back; Exit and the markers are gone");
            yield return Capture("19-back-on-beacon-avenue", 0.6f);

            // in again, and out over the entrance planks
            player.Teleport(store.outside.position, store.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            if (player.Target) game.Interact(player.Target);
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && player.InInterior, 6);
            yield return new WaitForSecondsRealtime(0.5f);
            Check(SidLocationView.Active == view && Vector3.Distance(cam.transform.position, pose.Item1) < 0.01f, N + "going in again gives the same fixed view");
            PointAt(player, entrance, true);
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && !player.InInterior, 10);
            player.Click.TestPointer = null;
            yield return new WaitForSecondsRealtime(0.8f);
            Check(!player.InInterior && !SidLocationView.On, N + "clicking the entrance planks walks you out to the street");
        }

        void Finish()
        {
            Check(errors == 0, "runtime has no errors (" + errors + ")");
            results.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
#else
            Application.Quit(failures == 0 ? 0 : 1);
#endif
        }
    }
}
