using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Automated tour of the built game (-sidneyShots): drives menus, the town,
    /// conversations, windows and minigames, saving screenshots and a log, then quits.</summary>
    public class SidShots : MonoBehaviour
    {
        string dir; readonly List<string> log = new List<string>(); int errors;
        float fpsAcc; int fpsN;

        public static void Boot()
        {
            if (!System.Environment.GetCommandLineArgs().Contains("-sidneyShots")) return;
            new GameObject("Shots").AddComponent<SidShots>();
        }

        void Awake()
        {
            dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "..", "..", "Reports", "Sidney", "play");
            Directory.CreateDirectory(dir);
            Application.logMessageReceived += (c, st, t) => { if (t == LogType.Error || t == LogType.Exception) { errors++; if (errors < 40) log.Add("ERR " + c + " | " + st.Split('\n').FirstOrDefault()); } };
            StartCoroutine(System.Environment.GetCommandLineArgs().Contains("-sidneySurvey") ? Survey() : Run());
        }
        void Update() { fpsAcc += Time.unscaledDeltaTime; fpsN++; }

        IEnumerator Shot(string name, float wait = 2.5f)
        {
            yield return new WaitForSecondsRealtime(wait);
            fpsAcc = 0; fpsN = 0;
            yield return new WaitForSecondsRealtime(0.6f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            log.Add(name + " fps " + (fpsN / Mathf.Max(0.01f, fpsAcc)).ToString("0"));
            yield return null;
        }

        static bool OnRoad(Vector3 p)
        {
            p.y = 0;
            foreach (var (a, b) in SidCozyData.Edges)
            {
                var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b]; var d = pb - pa;
                float u = Mathf.Clamp01(Vector3.Dot(p - pa, d) / d.sqrMagnitude);
                float along = u * d.magnitude, L = d.magnitude;
                if (Vector3.Distance(p, pa + d * u) > SidTraffic.HalfWidth(a, b) - 0.6f) continue;
                // allow the crossings and junction boxes near the ends
                if (along < 12f || along > L - 12f) continue;
                return true;
            }
            return false;
        }

        /// <summary>-sidneySurvey: elevated views over every block and the waterfront, for a visual check.</summary>
        IEnumerator Survey()
        {
            yield return new WaitForSecondsRealtime(3);
            var g = SidGame.I;
            g.NewGame("Survey", new SidLook());
            yield return new WaitForSecondsRealtime(4);
            SidSave.State.minutes = 13 * 60;
            int k = 0;
            float[] xs = { -340, -270, -200, -130, -65 }; float[] zs = { 120, 40, -40, -120 };
            foreach (var z in zs)
                foreach (var x in xs)
                {
                    SidPlayer.I.Teleport(new Vector3(x, 0.3f, z), 0);
                    SidCamera.I.Shot(new Vector3(x - 22, 24, z - 26), new Vector3(x + 6, 0, z + 6), 55);
                    SidCamera.I.transform.position = new Vector3(x - 22, 24, z - 26);
                    SidSave.State.minutes = 13 * 60;
                    yield return Shot("s" + (k++).ToString("00") + "_" + x + "_" + z, 2.2f);
                }
            foreach (var (pos, look) in new[] { (new Vector3(-30, 6, -40), new Vector3(10, 0, -10)), (new Vector3(-30, 6, 60), new Vector3(20, 0, 40)), (new Vector3(-40, 5, 150), new Vector3(10, 0, 180)),
                                                 (new Vector3(-60, 3, -10), new Vector3(-20, 1, 0)), (new Vector3(-20, 30, -200), new Vector3(150, 0, -100)), (new Vector3(-200, 60, -300), new Vector3(-120, 0, 0)) })
            {
                SidPlayer.I.Teleport(look + Vector3.up * 0.3f, 0);
                SidCamera.I.Shot(pos, look, 55); SidCamera.I.transform.position = pos;
                yield return Shot("s" + (k++).ToString("00") + "_view", 2.5f);
            }
            File.WriteAllLines(Path.Combine(dir, "survey-log.txt"), log);
            yield return new WaitForSecondsRealtime(1);
            Application.Quit();
        }

        void Teleport(Vector3 p, float yaw, float hour)
        {
            SidPlayer.I.Teleport(p, yaw); SidCamera.I.yaw = yaw; SidCamera.I.pitch = 10;
            SidSave.State.minutes = hour * 60;
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(3);
            yield return Shot("01-title", 6);
            SidMenu.ShowCreator();
            yield return Shot("01b-select", 4);
            var g = SidGame.I; var w = SidWorld.I;
            g.NewGame("Alex", new SidLook());
            yield return Shot("02-arrival", 5);
            SidSave.State.SetFlag("read_letter");
            // Beacon Avenue, late morning
            Teleport(new Vector3(-150, 0.2f, 9.5f), 90, 11.2f);
            yield return Shot("03-beacon", 4);
            Teleport(new Vector3(-60, 0.2f, -9.5f), 70, 11.4f);
            yield return Shot("04-beacon-roundabout", 3);
            // the cozy town from above, then traffic on Beacon Avenue
            SidCamera.I.Shot(new Vector3(-150, 70, -60), new Vector3(-120, 0, 20), 55);
            yield return Shot("04b-town-aerial", 4);
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            Teleport(new Vector3(-165 + 9, 0.2f, -11), 300, 11.6f);
            yield return Shot("04c-traffic", 4);
            // the taxi stand window, then a real taxi: called, arrives at the kerb, drives us, drops us off
            SidTravel.Open("beacon");
            yield return Shot("04d-taxi", 2);
            SidWindows.CloseAll();
            var beacon = SidCozyData.Get("beacon");
            Teleport(beacon.stand + Vector3.up * 0.1f, beacon.yaw, 11.8f);
            yield return new WaitForSecondsRealtime(1f);
            float t0 = Time.realtimeSinceStartup;
            SidTaxi.Request("park");
            yield return Shot("04d2-taxi-coming", 3);
            while (SidTaxi.Car && !SidTaxi.Waiting && Time.realtimeSinceStartup - t0 < 90) yield return null;
            log.Add("taxi arrived " + SidTaxi.Waiting + " after " + (Time.realtimeSinceStartup - t0).ToString("0") + "s at " + (SidTaxi.Car ? SidTaxi.Car.position.ToString() : "-") + " player " + SidPlayer.I.transform.position);
            if (SidTaxi.Car) { var c = SidTaxi.Car; SidCamera.I.yaw = Quaternion.LookRotation(c.position - SidPlayer.I.transform.position).eulerAngles.y; SidCamera.I.pitch = 10; }
            yield return Shot("04e-taxi-arrives", 1.5f);
            SidTaxi.Board();
            yield return Shot("04f-taxi-ride", 5);
            SidTaxi.TestHurry = true;
            t0 = Time.realtimeSinceStartup;
            while (SidTaxi.Riding && Time.realtimeSinceStartup - t0 < 120) yield return null;
            SidTaxi.TestHurry = false; Time.timeScale = 1;
            log.Add("taxi ride ended after " + (Time.realtimeSinceStartup - t0).ToString("0") + "s (x3), player at " + SidPlayer.I.transform.position + " park stand " + SidCozyData.Get("park").stand);
            yield return Shot("04g-taxi-dropoff", 1.5f);
            // your car waits at the cottage (and shows on the minimap)
            if (SidVehicle.Available)
            {
                var car = SidVehicle.Player;
                Teleport(car.transform.position - car.transform.right * 2.6f - car.transform.forward * 3f, car.transform.eulerAngles.y + 25, 12.0f);
                yield return Shot("04h-car-home", 2);
                car.Enter();
                car.TestDrive(0.8f, 0f, 6f);
                yield return Shot("04i-driving", 5.5f);
                car.TestDrive(0, 0, 0);
                yield return new WaitForSecondsRealtime(2.5f);
                // a cute bump: a townsperson steps out in front of the car
                var walker = SidWalker.All.FirstOrDefault(x => x && x.agent && x.isActiveAndEnabled);
                if (walker)
                {
                    walker.agent.enabled = false;
                    car.transform.SetPositionAndRotation(new Vector3(-292, 0.3f, -2.6f), Quaternion.Euler(0, 90, 0));      // an open lane on Beacon Avenue
                    yield return new WaitForSecondsRealtime(0.3f);
                    walker.transform.position = car.transform.position + car.transform.forward * 9f;
                    walker.transform.rotation = Quaternion.LookRotation(-car.transform.forward);
                    car.TestDrive(1f, 0f, 3f);
                    float tb = Time.realtimeSinceStartup;
                    while (!walker.Knocked && Time.realtimeSinceStartup - tb < 4) yield return null;
                    log.Add("bump: walker knocked " + walker.Knocked + " car speed " + car.Speed.ToString("0.0"));
                    SidCamera.I.yaw = car.transform.eulerAngles.y + 35;
                    yield return Shot("04j-bump", 0.25f);
                    car.TestDrive(0, 0, 0);
                    yield return new WaitForSecondsRealtime(3.5f);
                    log.Add("walker back up " + !walker.Knocked);
                }
                car.Exit();
                yield return null; yield return null; yield return null;
                log.Add("drove to " + car.transform.position + " (car E-exit works: " + (SidVehicle.Driving == null) + ", still out 3 frames later: " + (SidVehicle.Driving == null && !SidPlayer.I.InVehicle) + ")");
            }
            // the round roundabout from above, then the new storybook streets
            SidCamera.I.Shot(new Vector3(-48, 22, -26), new Vector3(-26, 0, 0), 50);
            SidSave.State.minutes = 17.5f * 60;
            yield return Shot("04m-roundabout-aerial", 3);
            SidCamera.I.Shot(new Vector3(-150, 34, -150), new Vector3(-120, 0, -100), 55);
            SidSave.State.minutes = 15f * 60;
            yield return Shot("04n-houses-aerial", 3);
            SidCamera.I.Shot(new Vector3(-200, 18, -30), new Vector3(-170, 2, 0), 55);
            yield return Shot("04o-downtown", 3);
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            {
                int onRoad = 0, benches = 0;
                foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                    if (t.name == "bench" || t.name == "furn_garden_bench") { benches++; if (OnRoad(t.position)) onRoad++; }
                log.Add("benches " + benches + ", standing on a road " + onRoad);
            }
            // traffic lights and townsfolk at a junction on Beacon Avenue
            {
                SidCamera.I.Shot(new Vector3(-150, 9, -22), new Vector3(-165, 0, 0), 50);
                SidSave.State.minutes = 13 * 60;
                yield return Shot("04k-signals", 3);
                int stopped = SidTraffic.I ? SidTraffic.I.Cars.Count(c => c && c.Speed < 0.2f) : 0;
                log.Add("signals " + SidSignal.At.Count + ", cars stopped now " + stopped + "/" + (SidTraffic.I ? SidTraffic.I.Cars.Count : 0));
                int onRoad = 0;
                foreach (var w2 in SidWalker.All) if (w2 && OnRoad(w2.transform.position)) onRoad++;
                log.Add("walkers standing on a road (not a crossing): " + onRoad + "/" + SidWalker.All.Count);
                SidCamera.I.mode = SidCamera.CamMode.Follow;
            }
            // first person on Beacon Avenue
            Teleport(new Vector3(-150, 0.2f, 9.5f), 100, 16.5f);
            SidCamera.I.SetFirstPerson(true);
            yield return Shot("04p-first-person", 2.5f);
            log.Add("first person active " + SidCamera.I.FirstPersonActive + " cam " + SidCamera.I.transform.position);
            SidCamera.I.SetFirstPerson(false);
            // swimming in the bay off the cove, then the boats
            Teleport(new Vector3(34, 0.5f, -42), 90, 17.8f);
            yield return new WaitForSecondsRealtime(2.5f);
            SidCamera.I.yaw = 250; SidCamera.I.pitch = 12;
            yield return Shot("04q-swimming", 1.5f);
            log.Add("swimming " + SidPlayer.I.Swimming + " at " + SidPlayer.I.transform.position + " (sea " + SidWorld.I.seaY + ")");
            SidCamera.I.Shot(new Vector3(-10, 14, -30), new Vector3(140, 0, -60), 55);
            yield return Shot("04r-boats", 3);
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            log.Add("boats sailing " + FindObjectsByType<SidSailing>(FindObjectsSortMode.None).Length);
            // jumping
            {
                var hp = SidCozyData.Get("plaza");
                Teleport(hp.stand + Vector3.up * 0.1f, 200, 14f);
                yield return new WaitForSecondsRealtime(1.2f);
                SidPlayer.I.TestJump();
                yield return Shot("04l-jump", 0.12f);
            }
            // a conversation
            var nora = SidNPC.All.FirstOrDefault(n => n.person.id == "nora");
            if (nora)
            {
                Teleport(nora.transform.position + nora.transform.forward * 1.6f, nora.transform.eulerAngles.y + 180, SidSave.State.Hours);
                yield return new WaitForSecondsRealtime(1);
                SidDialogue.Open(nora);
                yield return Shot("05-dialogue", 3);
                var cm = SidCamera.I; var pl = SidPlayer.I.transform;
                log.Add("dialogue cam " + cm.mode + " partner " + (cm.talkPartner ? cm.talkPartner.name : "-") + " cam " + cm.transform.position + " player " + pl.position
                        + " nora " + nora.transform.position + " noraFwd " + nora.transform.forward + " timeScale " + Time.timeScale);
                SidDialogue.Close();
            }
            // shop window + noticeboard + phone map
            SidWindows.Shop("supplies", SidNPC.All.FirstOrDefault(n => n.person.id == "maggie"));
            yield return Shot("06-shop", 2);
            SidWindows.CloseAll();
            SidWindows.Noticeboard();
            yield return Shot("07-noticeboard", 2);
            SidWindows.CloseAll();
            SidPhone.Open("map");
            yield return Shot("08-phone-map", 2);
            // directions: pick a place (as a right-click would), start the route from its card, follow it on the minimap
            var bakery = SidStore.Get("cafe");
            var atlas = FindAnyObjectByType<SidMapView>();
            if (bakery && atlas && atlas.onMark != null)
            {
                SidTaxi.Cancel();                       // on foot: the walking route, not the cab's streets
                atlas.onMark(bakery.DoorPosition);
                yield return Shot("08b-phone-place-card", 1.5f);
                var start = GameObject.Find("Button Start route");
                if (start) start.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                yield return Shot("08c-route-minimap", 2);
                var plan = SidRoute.Current;
                log.Add("route active " + SidRoute.Active + " mode " + (plan != null ? plan.mode.ToString() : "-") + " points " + (plan != null ? plan.points.Count : 0) +
                    " left " + SidRoute.Remaining.ToString("0") + " m, step: " + SidRoute.NextStep(SidPlayer.I.transform.eulerAngles.y));
                var drive = SidRoute.Make(SidPlayer.I.transform.position, bakery.DoorPosition, SidRoute.Mode.Drive);
                log.Add("street route points " + drive.points.Count + " length " + drive.Length.ToString("0") + " m; taxi stop for the marina " + SidTravel.Stop(SidCozyData.Get("marina").stand, "Marina").stand);
                SidPhone.Open("map");
                yield return Shot("08d-phone-route", 2);
                SidRoute.End();
                // a taxi to a place picked on the map (not a taxi stand)
                var view = FindAnyObjectByType<SidMapView>();
                var marina = SidCozyData.Get("marina");
                if (view && marina != null)
                {
                    view.onMark(marina.stand + new Vector3(6, 0, 4));
                    yield return new WaitForSecondsRealtime(0.5f);
                    var taxiHere = GameObject.Find("Button Taxi here");
                    if (taxiHere) taxiHere.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                    yield return Shot("08e-taxi-to-place", 2);
                    log.Add("taxi to a picked place: coming " + SidTaxi.Coming + ", route " + SidRoute.Active + " (" + (SidRoute.Current != null ? SidRoute.Current.mode.ToString() : "-") + "), step: " + SidRoute.NextStep(SidPlayer.I.transform.eulerAngles.y));
                    SidTaxi.Cancel(); SidRoute.End();
                }
                if (SidPhone.IsOpen) SidPhone.Close();
            }
            else SidPhone.Close();
            SidPhone.Open("friends");
            yield return Shot("09-phone-friends", 2);
            SidPhone.Close();
            // home interior + decorating (with the starter cottage gone, a house on its old lot)
            if (w.HasCottage) Teleport(w.homeInside, w.homeYaw + 180, 16.5f);
            else if (SidHousing.I && (SidHousing.I.Owned != null || SidHousing.I.TestClaim("P8", null)) && SidHousing.I.HouseContext != null)
            {
                g.PlaceAt(SidHousing.I.HouseContext.entrance); SidSave.State.minutes = 16.5f * 60;
            }
            yield return Shot("10-home-cutaway", 3);
            SidSave.State.Add("furn_armchair_mustard", 1); SidSave.State.Add("furn_plant_tall", 1);
            SidHome.Enter();
            yield return Shot("11-decorate", 3);
            SidHome.TestView(2);
            yield return Shot("11b-decorate-view", 2);
            SidHome.Exit();
            // minigames
            SidSave.State.Add("fabric_sea", 2); SidSave.State.Add("fabric_navy", 2); SidSave.State.Add("thread", 2);
            SidQuilt.Open();
            yield return Shot("12-quilt", 2);
            if (SidMini.Active) SidMini.Active.Quit();
            SidCafe.Open();
            yield return Shot("13-cafe", 9);
            if (SidMini.Active) SidMini.Active.Quit();
            SidFlowers.Open();
            yield return Shot("14-florist", 2);
            if (SidMini.Active) SidMini.Active.Quit();
            var spot = SidInteractable.All.FirstOrDefault(i => i.kind == SidKind.Fishing);
            if (spot)
            {
                Teleport(spot.transform.position - Vector3.right * 0.5f, 90, 18.6f);
                yield return new WaitForSecondsRealtime(1);
                SidFishing.Open(spot);
                yield return Shot("15-fishing", 3);
                var f = FindAnyObjectByType<SidFishing>(); if (f) f.Quit();
                g.Resume();
            }
            // evening on the promenade and the park, then night on Beacon
            Teleport(new Vector3(-16, 0.4f, 20), 20, 19.4f);
            yield return Shot("16-park-evening", 5);
            Teleport(new Vector3(-80, 0.2f, 9.5f), 90, 22.3f);
            yield return Shot("17-beacon-night", 4);
            Teleport(new Vector3(-118, 0.2f, -86), 200, 13.0f);
            yield return Shot("18-bevan-day", 4);
            // the player from the front (pose / clothing check) and a neighbour out and about
            Teleport(new Vector3(-60, 0.2f, -9.5f), 70, 10.5f);
            yield return new WaitForSecondsRealtime(1.5f);
            SidCamera.I.yaw = SidPlayer.I.transform.eulerAngles.y + 160; SidCamera.I.pitch = 6;
            yield return Shot("19-player-front", 2);
            // Update 2.0: a wardrobe look on the same player root (front and back), then Alex again
            var look = SidCharacterCatalog.Wearable.FirstOrDefault(e => e.id != SidLooks.DefaultModel);
            if (look != null && SidPlayer.I.SetModel(look.id, false))
            {
                yield return Shot("19b-wardrobe-front", 2);
                SidCamera.I.yaw = SidPlayer.I.transform.eulerAngles.y + 20; SidCamera.I.pitch = 10;
                yield return Shot("19c-wardrobe-back", 1.5f);
            }
            SidPlayer.I.SetModel(SidLooks.DefaultModel, false);
            var out_ = SidNPC.All.Where(n => !n.atHome).OrderBy(n => n.agent && n.agent.isOnNavMesh ? 0 : 1).FirstOrDefault();
            if (out_)
            {
                var np = out_.transform.position;
                Teleport(np - out_.transform.forward * 3.5f + out_.transform.right * 1.2f, out_.transform.eulerAngles.y, SidSave.State.Hours);
                yield return new WaitForSecondsRealtime(0.5f);
                SidCamera.I.yaw = Quaternion.LookRotation(np - SidPlayer.I.transform.position).eulerAngles.y + 25; SidCamera.I.pitch = 8;
                yield return Shot("20-neighbour", 3);
                log.Add("neighbour " + out_.person.id + " moving " + (out_.agent && out_.agent.enabled ? out_.agent.velocity.magnitude.ToString("0.00") : "-"));
            }
            // v0.9: sitting on a bench, dancing with notes, townsfolk at night, a new shop, a lobby and a roof garden
            var bench = SidInteractable.All.Where(i => i && i.kind == SidKind.Seat && i.label == "Bench" && !i.occupied && i.seat).OrderBy(i => Vector3.Distance(i.transform.position, new Vector3(-20, 0, 10))).FirstOrDefault();
            if (bench)
            {
                Teleport(bench.transform.position + bench.seat.forward * 0.6f, bench.seat.eulerAngles.y + 180, 15f);
                yield return new WaitForSecondsRealtime(0.6f);
                SidPlayer.I.SitOn(bench);
                SidCamera.I.yaw = bench.seat.eulerAngles.y + 140; SidCamera.I.pitch = 8;
                yield return Shot("21-sit-bench", 3);
                SidPlayer.I.Stand();
            }
            var chair = SidInteractable.All.Where(i => i && i.kind == SidKind.Seat && i.label == "Cafe chair" && !i.occupied && i.seat).FirstOrDefault();
            if (chair)
            {
                Teleport(chair.transform.position + chair.seat.forward * 0.6f, chair.seat.eulerAngles.y + 180, 11f);
                yield return new WaitForSecondsRealtime(0.6f);
                SidPlayer.I.SitOn(chair);
                SidCamera.I.yaw = chair.seat.eulerAngles.y + 120; SidCamera.I.pitch = 12;
                yield return Shot("21b-sit-chair", 3);
                SidPlayer.I.Stand();
            }
            Teleport(new Vector3(-14, 0.3f, 52), 200, 14f);
            yield return new WaitForSecondsRealtime(0.5f);
            SidPlayer.I.body.Dance(true);
            SidCamera.I.yaw = SidPlayer.I.transform.eulerAngles.y + 160; SidCamera.I.pitch = 8;
            yield return Shot("22-dance-notes", 3);
            SidPlayer.I.body.Dance(false);
            Teleport(new Vector3(0, 0.3f, 44), 160, 13.5f);
            yield return Shot("23-park-life", 8);
            log.Add("walkers sitting on the grass / benches " + SidWalker.All.Count(w => w.body && w.body.Sitting) + ", dancing " + SidWalker.All.Count(w => w.body && w.body.Dancing) + ", snacking " + SidWalker.All.Count(w => w.body && w.body.Eating));
            Teleport(new Vector3(-80, 0.2f, 9.5f), 90, 22.6f);
            yield return Shot("24-beacon-night-people", 6);
            log.Add("walkers out at night " + SidWalker.All.Count(w => w.Visible) + "/" + SidWalker.All.Count);
            foreach (var (label, shot) in new[] { ("Golden Lantern Kitchen", "25-golden-lantern"), ("Harbour Homes Realty", "26-realty"), ("Saanich Motors", "27-motors") })
            {
                var door = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.label == label);
                if (!door) { log.Add("missing door " + label); continue; }
                Teleport(door.transform.position + Vector3.down * 0.9f + (door.target ? Vector3.zero : Vector3.zero), 0, 13f);
                g.Interact(door);
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Shot(shot, 2.5f);
                log.Add(shot + " inside " + SidPlayer.I.InInterior + " at " + SidPlayer.I.transform.position);
            }
            var lobbyDoor = SidInteractable.All.Where(i => i && i.kind == SidKind.Door && i.label == "Seaview Apartments").OrderBy(i => Vector3.Distance(i.transform.position, new Vector3(-60, 0, 0))).FirstOrDefault();
            if (lobbyDoor)
            {
                Teleport(lobbyDoor.transform.position + Vector3.down * 0.9f, 0, 16f);
                g.Interact(lobbyDoor);
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Shot("28-lobby", 2.5f);
                var lift = SidInteractable.All.Where(i => i && i.kind == SidKind.Door && i.label == "Lift to the roof garden").OrderBy(i => Vector3.Distance(i.transform.position, SidPlayer.I.transform.position)).FirstOrDefault();
                if (lift)
                {
                    g.Interact(lift);
                    yield return new WaitForSecondsRealtime(1.5f);
                    SidCamera.I.pitch = 18;
                    yield return Shot("29-roof-garden", 4);
                    log.Add("roof at " + SidPlayer.I.transform.position + " interior " + SidPlayer.I.InInterior + " swimming " + SidPlayer.I.Swimming);
                }
            }
            // v0.10: street life, rain (heavy, then light) with umbrellas, a shop door with its badge, going into a shop
            Teleport(new Vector3(-20, 0.2f, 6), 260, 14f);
            yield return new WaitForSecondsRealtime(20);
            yield return Shot("30-street-life", 1);
            log.Add("street life near you: chatting " + SidWalker.All.Count(x => x.Chatting) + ", dancing " + SidWalker.All.Count(x => x.DancingNow) + ", snacking " + SidWalker.All.Count(x => x.Snacking) + ", awake " + SidWalker.All.Count);
            var wld = SidWorld.I;
            wld.showers.Clear(); wld.showers.Add((13.5f, 15f, 0.95f)); wld.rain = 0.95f;
            Teleport(new Vector3(-80, 0.2f, 9.5f), 90, 14f);
            yield return Shot("31-rain-heavy", 4);
            log.Add("heavy rain " + wld.rain.ToString("0.00") + ", umbrellas up " + SidWalker.All.Count(x => x.body && x.body.UmbrellaUp) + "/" + SidWalker.All.Count(x => x.Visible));
            var brolly = SidWalker.All.Where(x => x.body && x.body.UmbrellaUp && !x.Chatting && !x.DancingNow && !x.Snacking).OrderBy(x => (x.transform.position - SidPlayer.I.transform.position).sqrMagnitude).FirstOrDefault();
            if (brolly)
            {
                var bp = brolly.transform.position; var bf = brolly.transform.forward;
                Teleport(bp + bf * 4f + brolly.transform.right * 1.5f, Quaternion.LookRotation(-bf).eulerAngles.y, 14f);
                SidCamera.I.yaw = Quaternion.LookRotation(bp - (bp + bf * 6f)).eulerAngles.y; SidCamera.I.pitch = 8;
                yield return Shot("31b-umbrella", 1.2f);
            }
            wld.showers.Clear(); wld.showers.Add((13.5f, 15f, 0.35f)); wld.rain = 0.35f;
            Teleport(new Vector3(-60, 0.2f, -9.5f), 70, 14.2f);
            yield return Shot("32-rain-light", 4);
            wld.showers.Clear(); wld.rain = 0;
            var thread = SidStore.Get("supplies");
            if (thread && thread.outside)
            {
                var o = thread.outside;
                Teleport(o.position + o.forward * 3f, o.eulerAngles.y + 180, 13f);
                SidCamera.I.pitch = 6;
                yield return Shot("33-shop-door", 3);
                var entrance = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.label == thread.label);
                if (entrance)
                {
                    g.Interact(entrance);
                    yield return new WaitForSecondsRealtime(1.6f);
                    yield return Shot("34-inside-shop", 2.5f);
                    var keeper = SidNPC.All.FirstOrDefault(n => n.person.shop == "supplies");
                    log.Add("inside " + thread.label + " room loaded " + (SidRoom.Current ? SidRoom.Current.name : "-") + ", keeper " + (keeper ? keeper.person.id + " inside " + keeper.InsideStore : "-"));
                }
            }
            log.Add("stores on the map " + SidStore.All.Count + " (shops " + SidStore.All.Count(x => x.kind == SidStore.Kind.Shop) + ")");
            int onMesh = SidNPC.All.Count(n => n.agent && n.agent.isOnNavMesh), moving = SidNPC.All.Count(n => n.agent && n.agent.enabled && n.agent.velocity.sqrMagnitude > 0.05f);
            log.Add("navmesh triangles " + SidNavMesh.Triangles() + ", agents on mesh " + onMesh + "/" + SidNPC.All.Count + ", moving " + moving);
            log.Add("errors " + errors);
            log.Add("npcs " + SidNPC.All.Count + " interactables " + SidInteractable.All.Count + " traffic " + (SidTraffic.I ? SidTraffic.I.Cars.Count : 0) + " walkers " + SidWalker.All.Count);
            File.WriteAllLines(Path.Combine(dir, "play-log.txt"), log);
            yield return new WaitForSecondsRealtime(1);
            Application.Quit();
        }
    }
}
