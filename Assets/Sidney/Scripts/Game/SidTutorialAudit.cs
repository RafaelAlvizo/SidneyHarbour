using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine.UI;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Play through the guided tour, including skip and replay.</summary>
    public sealed class SidTutorialAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors, shot; bool finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyTutorialAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Tutorial checks").AddComponent<SidTutorialAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyTutorialAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; SidPlayer.TestInput = Vector3.zero; SidPlayer.TestRun = false; }
        void Log(string m, string s, LogType t) { if (t == LogType.Error || t == LogType.Exception) { errors++; Write("ERROR " + m + " " + s.Split('\n')[0]); } }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(420); if (!finished) { Check(false, "completes within seven minutes (stuck at step " + Step + ")"); Finish(); } }
        void Finish()
        {
            if (finished) return; finished = true;
            SidPlayer.TestInput = Vector3.zero; SidPlayer.TestRun = false;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }

        static SidTutorial.Step Step => SidTutorial.I ? SidTutorial.I.Current : (SidTutorial.Step)(-1);
        IEnumerator Until(System.Func<bool> p, float s = 30) { float end = Time.realtimeSinceStartup + s; while (!p() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(.6f);
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var camera = SidCamera.I.cam;
            var canvas = SidUI.RootRT.GetComponent<Canvas>();
            var mode = canvas.renderMode;
            var previous = canvas.worldCamera;
            var active = RenderTexture.active;
            var dest = camera.targetTexture;
            float plane = canvas.planeDistance;
            var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 24);
            var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = rt;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = camera.nearClipPlane + .05f;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(folder, (++shot).ToString("00") + "-" + name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = dest; RenderTexture.active = active;
                canvas.renderMode = mode; canvas.worldCamera = previous; canvas.planeDistance = plane;
                RenderTexture.ReleaseTemporary(rt); Destroy(image);
            }
            yield return null;
        }

        void Press(Button b, string label)
        {
            bool ok = b && b.isActiveAndEnabled && b.interactable;
            Check(ok, label);
            if (ok) b.onClick.Invoke();
        }

        Button Find(string label) => SidUI.RootRT.GetComponentsInChildren<Button>()
            .FirstOrDefault(b => b.GetComponentInChildren<Text>()?.text == label);

        IEnumerator At(SidTutorial.Step step, float limit = 12)
        {
            yield return Until(() => SidTutorial.Active && Step == step, limit);
            yield return null; yield return null;
            Check(SidTutorial.Active && Step == step, "Reached " + step + " (now " + Step + ", " + SidGame.I.Mode + ")");
            if (Step != step) Finish();
        }

        IEnumerator Run()
        {
            yield return Until(() => SidGame.I && SidPlayer.I && SidUI.RootRT, 60);
            yield return new WaitForSecondsRealtime(2);
            Check(SidTitleScreen.Current != null && SidTitleScreen.Current.Visible("tutorial"), "Play tutorial on title screen");
            SidTutorial.StartFromTitle();
            yield return At(SidTutorial.Step.Welcome, 90);
            if (finished) yield break;
            var tour = SidTutorial.I;
            var house = SidHousing.I.Mine;
            Check(!SidStore.Get("police") && !Resources.Load<GameObject>("Harbour/patrol"), "Removed station and patrol assets");
            yield return Shot("welcome");
            Press(tour.StartButton, "Show me my home");
            yield return At(SidTutorial.Step.Home);
            yield return Shot("house");
            Press(tour.TargetButton, "Enter home");
            yield return At(SidTutorial.Step.Decorate);
            if (finished) yield break;
            Check(SidLocationView.On && SidLocationView.Active.home == house.ctx, "Home has location POV");
            Write("Home " + house.type.id + " rooms " + house.ctx.layout.rooms.Count);
            yield return Shot("decorate");
            Button Action(string id) => SidLocationHud.I.Actions.FirstOrDefault(a => a.action.id == id).button;
            Check(!SidLocationHud.I.ExitButton.interactable, "No early exit");
            Press(Action(SidHomeRooms.Decor),"Decorate");
            yield return Until(() => SidDecor.Active, 3);
            yield return new WaitForSecondsRealtime(.5f);
            Check(SidDecor.Active, "Decorating");
            SidHome.Exit();
            yield return At(SidTutorial.Step.Avatar);
            Press(Action(SidHomeRooms.Avatar), "Open closet");
            yield return new WaitForSecondsRealtime(.6f);
            Check(SidCustomizer.IsOpen, "Changing avatar");
            SidWindows.CloseTop();
            yield return At(SidTutorial.Step.Rooms);
            if (finished) yield break;
            int first = SidHomeRooms.Current(house.ctx);
            for (int j=1; j<=Mathf.Max(1,house.ctx.layout.rooms.Count); j++)
            {
                var n = (first + j) % Mathf.Max(1,house.ctx.layout.rooms.Count);
                Press(Action(SidHomeRooms.Rooms),"Open room picker");
                yield return new WaitForSecondsRealtime(.3f);
                var label = SidHomeRooms.Name(house.ctx,n) + (n == SidHomeRooms.Current(house.ctx) ? "  ·  Here" : "");
                Press(Find(label), label);
                yield return new WaitForSecondsRealtime(.3f);
                Check(SidLocationView.On && SidHomeRooms.Current(house.ctx) == n, "Room " + n);
                yield return Shot("room-" + n);
            }
            yield return At(SidTutorial.Step.LeaveHome);
            Press(SidLocationHud.I.ExitButton, "Exit home");
            yield return At(SidTutorial.Step.Car);
            if (finished) yield break;
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("car");
            Press(tour.TargetButton, "Enter car");
            yield return At(SidTutorial.Step.Choose, 16);
            if (finished) yield break;
            Check(!Find("Drive around"), "Manual option hidden");
            yield return Shot("destinations");
            SidWindows.CloseTop(); yield return null; yield return null;
            Press(tour.TargetButton, "Reopen driving menu");
            yield return null;
            Press(Find("Choose a destination"),"Choose a destination");
            yield return null;
            Press(Find("Sidney Harbour Bank"),"Bank");
            yield return null;
            Write("Bank " + SidBank.I.store.DoorPosition + " destination " + SidCarCall.Destination + " route " + SidCarCall.Outcome + " " + SidCarCall.Debug);
            if (Step == SidTutorial.Step.Ride)
            {
                yield return Shot("ride");
                Check(!Find("Get out of the car") && !Find("Park"), "No manual driving controls on guided trip");
                Press(SidHUD.I.cinemaButton,"Cinematic");
                yield return new WaitForSecondsRealtime(.5f);
                Check(SidCamera.CinematicActive, "Cinematic during ride");
                Time.timeScale = 2;
                float last = Time.time;
                while (Step == SidTutorial.Step.Ride && !finished)
                {
                    if (Time.time-last > 6)
                    {
                        Write(SidCarCall.Debug); last = Time.time;
                        var car = SidVehicle.Driving;
                        if (car && car.Speed < .1f && SidTraffic.I)
                            foreach (var traffic in SidTraffic.I.Cars.Where(t => t && (t.transform.position - car.transform.position).sqrMagnitude < 30*30))
                                Write("  " + traffic.Describe());
                    }
                    yield return null;
                }
                Time.timeScale = 1;
            }
            Check(Step == SidTutorial.Step.Bank && !SidVehicle.Inside, "Parked and exited at bank " + SidCarCall.Outcome + " " + SidCarCall.Debug);
            // Keep exercising the indoor and Town view steps after a route failure. The failure above still fails this run.
            if (Step != SidTutorial.Step.Bank)
            {
                if (!tour.ParkNearBank()) { Finish(); yield break; }
            }
            yield return new WaitForSecondsRealtime(1.25f);
            yield return Shot("bank");
            Press(tour.TargetButton, "Enter bank");
            yield return At(SidTutorial.Step.Atm);
            if (finished) yield break;
            yield return Shot("atm");
            Press(tour.TargetButton, "Open ATM");
            yield return new WaitForSecondsRealtime(.5f);
            if (!SidAtm.IsOpen) { Check(false,"ATM did not open"); Finish(); yield break; }
            var bonus = SidBankAccount.TodaysBonus;
            var balance = SidSave.State.coins;
            if (bonus.ready)
            {
                Press(SidAtm.Current.DoneButton,"Close before claiming");
                yield return At(SidTutorial.Step.Atm);
                Press(tour.TargetButton,"Reopen ATM");
                yield return new WaitForSecondsRealtime(.5f);
                Press(SidAtm.Current.CollectButton, "Collect daily reward");
                yield return new WaitForSecondsRealtime(.4f);
            }
            Check(!SidBankAccount.TodaysBonus.ready && SidSave.State.coins == balance + (bonus.ready ? bonus.coins : 0), "Daily reward credited once");
            Press(SidAtm.Current.DoneButton,"ATM Done");
            yield return At(SidTutorial.Step.LeaveBank);
            Press(tour.TargetButton, "Exit bank");
            yield return At(SidTutorial.Step.Town);
            Press(SidHUD.I.viewButton,"Town view");
            yield return At(SidTutorial.Step.HomePin);
            yield return new WaitForSecondsRealtime(2.2f);
            SidTownOverview.TestPan = Vector2.right * 4;
            SidTownOverview.TestZoom = .3f;
            yield return null; yield return null;
            SidTownOverview.TestPan = Vector2.zero; SidTownOverview.TestZoom = 0;
            yield return Shot("town");
            Press(tour.TargetButton, "Select home in Town view");
            yield return At(SidTutorial.Step.Teleport);
            yield return Shot("teleport");
            Check(SidTownOverview.TestButton(SidTownOverview.TeleportHome), "Teleport to front door");
            yield return Until(() => !SidTutorial.Active && !SidTownOverview.Busy, 5);
            Check(!SidTutorial.Active && SidSave.State.Flag(SidTutorial.DoneFlag) &&
                Vector3.Distance(SidPlayer.I.transform.position, house.outside.position) < 2, "Completed at home");
            SidTutorial.BeginAfterArrival(false);
            yield return At(SidTutorial.Step.Welcome);
            SidTutorial.Leave();
            Check(!SidTutorial.Active && SidGame.I.Mode == SidGame.GameMode.Play, "Skipping releases controls");
            yield return null;
            yield return ExitActions();
            Finish();
        }

        IEnumerator ExitActions()
        {
            Check(SidHousing.I.TestEnter(), "Enter home in free play");
            yield return Until(() => SidLocationView.On && SidGame.I.Mode == SidGame.GameMode.Play, 8);
            yield return Shot("house-actions");
            var homeExit = Find("Exit house");
            var labels = SidUI.RootRT.GetComponentsInChildren<Text>();
            Check(homeExit && homeExit == SidLocationHud.I.ExitButton && homeExit.transform.parent == SidLocationHud.I.Dock &&
                labels.Count(t => t.text == "Exit house") == 1 && !labels.Any(t => t.text == "Change house settings"),
                "One Exit house action in the room controls and no settings prompt");
            Press(homeExit, "Exit house");
            yield return Until(() => !SidPlayer.I.InInterior && SidGame.I.Mode == SidGame.GameMode.Play, 8);
            Check(!SidPlayer.I.InInterior && !SidLocationView.On, "Back outside");
            yield return null;
            SidVehicle.Player.Enter();
            yield return null;
            Press(Find("Drive around"), "Drive around in free play");
            yield return new WaitForSecondsRealtime(.3f);
            SidVehicle.Player.TestDrive(.45f, 0, 1);
            yield return Shot("driving-actions");
            var leave = Find("Get out of the car");
            var destinations = Find("Destinations");
            var park = Find("Park");
            Check(leave && destinations && park && leave.transform.parent == destinations.transform.parent &&
                leave.transform.parent == park.transform.parent && Mathf.Abs(leave.transform.position.y - destinations.transform.position.y) < 1 &&
                SidUI.RootRT.GetComponentsInChildren<Text>().Count(t => t.text.StartsWith("Get out of the car")) == 1,
                "One car exit beside Destinations and Park");
            Press(leave, "Get out of the car");
            yield return null; yield return null;
            Check(!SidVehicle.Inside && !SidPlayer.I.InVehicle && !Find("Get out of the car"), "Driver back on foot");
            SidVehicle.Player.Board(1);
            yield return null; yield return null;
            Check(!Find("Destinations") && !Find("Park"), "Passenger has no driving actions");
            Press(Find("Get out of the car"), "Passenger exit");
            Check(!SidVehicle.Inside && !SidPlayer.I.InVehicle, "Passenger back on foot");
        }
    }
}
