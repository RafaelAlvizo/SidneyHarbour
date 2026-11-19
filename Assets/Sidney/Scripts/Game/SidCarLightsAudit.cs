using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in car lights check (-sidneyCarLightsAudit [dir]) in the real player: the player's road-trip car by
    /// day and at night, parked, standing, driving, turning and braking.  Checks that every lamp sits on the model's
    /// painted lamp (and stays there while the car moves and turns), that the headlights come on by themselves after
    /// dusk and with L, that they light the road ahead (the same view with and without them), that the rear lamps glow
    /// red with the headlights and brighter when braking, that a parked car is dark, that copies of the car (friends'
    /// cars online) bring one set of lamps each, and that only the nearest few lit cars get real lights.  With
    /// -sidneyUncapped it also times frames with the lights on and off.  checks.txt, metrics.txt and PNGs (rendered
    /// without the HUD) go to the folder given (default LocalToolData/CarLightsAudit next to the build).</summary>
    public sealed class SidCarLightsAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>(), metrics = new List<string>();
        string folder;
        int failures, errors;
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyCarLightsAudit") && !FindAnyObjectByType<SidCarLightsAudit>())
                new GameObject("Car lights audit").AddComponent<SidCarLightsAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyCarLightsAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "CarLightsAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message); } };
            StartCoroutine(Run());
        }

        void Check(bool ok, string name) { results.Add((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; Flush(); }
        void Metric(string line) { metrics.Add(line); Flush(); }
        void Flush() { File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); File.WriteAllLines(Path.Combine(folder, "metrics.txt"), metrics); }
        static string F(float v, string f = "0.000") => v.ToString(f, Ci);
        void SetHour(float h) { SidSave.State.minutes = h * 60; }
        static bool Has(SidVehicle v, byte bit) => (v.LightBits & bit) != 0;

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            SidGame.I.NewGame("Car lights check", new SidLook());
            yield return new WaitForSecondsRealtime(7);
            var world = SidWorld.I; world.clockRunning = false; world.SetWeatherChoice(1);
            if (SidHUD.I) SidHUD.I.gameObject.SetActive(false);
            var housing = SidHousing.I;
            var plot = housing ? housing.NearestFreePlot(new Vector3(-114, 0, -94)) : null;
            Check(plot != null && housing.TestClaim(plot.id, ""), "claimed a home, so we have a car (" + (plot != null ? plot.id : "none") + ")");
            float until = Time.unscaledTime + 20;
            while (!(SidVehicle.Available && !SidVehiclePlacement.Waiting(SidVehicle.Player.transform)) && Time.unscaledTime < until) yield return null;
            var car = SidVehicle.Player;
            Check(SidVehicle.Available, "our car is parked at the new home");
            if (!SidVehicle.Available) { Done(); yield break; }
            var L = car.Lights;

            // ---- the lamps and where they sit on the model
            Check(L && L.RoadTrip, "the car has its lights, laid out for the road-trip model");
            if (!L) { Done(); yield break; }
            Check(L.HeadLenses.Length == 2 && L.TailLenses.Length == 2 && L.Beam && L.Beam.type == LightType.Spot && L.RearGlow, "two headlights, two rear lamps, a spot light for the road and a red rear glow");
            Check(car.GetComponentsInChildren<Transform>(true).Count(t => t.name == SidCarLights.ContainerName) == 1, "exactly one set of lamps on the car");
            float worst = 0;
            for (int k = 0; k < 2; k++)
            {
                worst = Mathf.Max(worst, Vector3.Distance(SidCarLights.Glass(L.HeadLenses[k]), L.ExpectedLens(true, k)));
                worst = Mathf.Max(worst, Vector3.Distance(SidCarLights.Glass(L.TailLenses[k]), L.ExpectedLens(false, k)));
            }
            Metric("lens offset from the model's painted lamps: worst " + F(worst * 1000, "0.0") + " mm");
            float Diameter(Transform lens) => lens.GetComponent<MeshFilter>().sharedMesh.bounds.size.x * lens.lossyScale.x;
            float hd = Diameter(L.HeadLenses[0]), td = Diameter(L.TailLenses[0]);
            Metric("lens diameters: headlights " + F(hd, "0.000") + " m (glass " + F(SidCarLights.RoadTripHeadRadius * 2, "0.000") + "), rear lamps " + F(td, "0.000") + " m (glass " + F(SidCarLights.RoadTripTailRadius * 2, "0.000") + ")");
            Check(Mathf.Abs(hd - SidCarLights.RoadTripHeadRadius * 2) < 0.01f && Mathf.Abs(td - SidCarLights.RoadTripTailRadius * 2) < 0.01f, "each lens is the size of the painted glass");
            Check(worst < 0.005f, "every lens sits on the model's painted lamp (worst " + F(worst * 1000, "0.0") + " mm)");
            var hl = car.transform.InverseTransformPoint(SidCarLights.Glass(L.HeadLenses[0])); var hr = car.transform.InverseTransformPoint(SidCarLights.Glass(L.HeadLenses[1]));
            var tl = car.transform.InverseTransformPoint(SidCarLights.Glass(L.TailLenses[0])); var tr = car.transform.InverseTransformPoint(SidCarLights.Glass(L.TailLenses[1]));
            Metric("headlights at car-local " + V(hl) + " / " + V(hr) + ", rear lamps at " + V(tl) + " / " + V(tr) + ", half length " + F(car.halfExtents.z, "0.00"));
            Check(hl.z > car.halfExtents.z * 0.85f && hr.z > car.halfExtents.z * 0.85f && Mathf.Abs(hl.x + hr.x) < 0.01f && Mathf.Abs(hl.y - hr.y) < 0.01f, "the headlights are at the front, level and either side of the centre");
            Check(tl.z < -car.halfExtents.z * 0.8f && tr.z < -car.halfExtents.z * 0.8f && Mathf.Abs(tl.x + tr.x) < 0.01f && Mathf.Abs(tl.y - tr.y) < 0.01f, "the rear lamps are at the back, level and either side of the centre");
            Check(Vector3.Dot(L.HeadLenses[0].forward, car.transform.forward) > 0.98f && Vector3.Dot(L.TailLenses[0].forward, car.transform.forward) < -0.9f, "headlights face forward, rear lamps face backward (following the glass)");

            // ---- parked, at night: dark
            SetHour(22f); yield return new WaitForSecondsRealtime(1.5f);
            Check(car.LightBits == 0 && L.HeadLevel == 0 && L.TailLevel == 0 && !L.Beam.enabled && !L.RearGlow.enabled, "a parked car at night is dark");
            yield return Capture("night-parked", car, Side(car), car.transform.position + Vector3.up * 0.8f);

            // ---- by day, at the wheel: no headlights, the brake lamps while standing
            SetHour(13f); yield return new WaitForSecondsRealtime(1.0f);
            if (SidHUD.I) SidHUD.I.gameObject.SetActive(true);       // (getting in shows a toast)
            car.Enter(); yield return null;
            if (SidHUD.I) SidHUD.I.gameObject.SetActive(false);
            yield return new WaitForSecondsRealtime(1.0f);
            Check(SidVehicle.Driving == car, "we sit at the wheel");
            Check(car.Headlights == SidVehicle.HeadMode.Auto && !Has(car, SidCarLights.Head) && L.HeadLevel < 0.01f && !L.Beam.enabled, "by day the headlights stay off by themselves");
            Check(Has(car, SidCarLights.Brake) && L.TailLevel > 0.95f, "standing with a driver, the brake lamps are on");
            yield return Capture("day-rear-standing", car, Behind(car), car.transform.position + Vector3.up * 0.8f);
            car.ToggleHeadlights(); yield return new WaitForSecondsRealtime(0.5f);
            Check(Has(car, SidCarLights.Head) && L.HeadLevel > 0.99f && L.Beam.enabled, "L switches the headlights on by day");
            yield return Capture("day-front-headlights", car, Front(car), car.transform.position + Vector3.up * 0.8f);
            car.ToggleHeadlights(); yield return new WaitForSecondsRealtime(0.5f);
            Check(!Has(car, SidCarLights.Head) && L.HeadLevel < 0.01f && !L.Beam.enabled, "and L switches them off again");

            // ---- dusk and night: on by themselves
            car.SetHeadlights(SidVehicle.HeadMode.Auto);
            SetHour(20.6f); yield return new WaitForSecondsRealtime(1.5f);
            Metric("dusk 20:36 lamp glow " + F(SidneyDayCycle.LampGlow(Shader.GetGlobalFloat("_SidneyNight")), "0.00") + ", headlights " + (Has(car, SidCarLights.Head) ? "on" : "off"));
            SetHour(22f); yield return new WaitForSecondsRealtime(1.5f);
            Check(Has(car, SidCarLights.Head) && L.HeadLevel > 0.99f, "at night the headlights come on by themselves");
            Check(L.Beam.enabled && L.Beam.intensity > 2f && L.Beam.range >= 20f && L.Beam.shadows == LightShadows.None, "the headlight beam is a real light (intensity " + F(L.Beam.intensity, "0.0") + ", range " + F(L.Beam.range, "0") + " m, no shadows)");
            var bf = L.Beam.transform.forward; float pitch = Mathf.Asin(-bf.y) * Mathf.Rad2Deg;
            Check(Vector3.Dot(Vector3.ProjectOnPlane(bf, car.transform.up).normalized, car.transform.forward) > 0.99f && pitch > 4 && pitch < 15, "the beam points ahead along the car, tipped " + F(pitch, "0.0") + "° onto the road");
            Check(car.transform.InverseTransformPoint(L.Beam.transform.position).z > hl.z, "the beam starts at the front of the car");
            Check(L.TailLevel > 0.95f && L.RearGlow.enabled, "the rear lamps glow red at night (standing: brake lamps)");

            // the road ahead with and without the headlights, from the same camera
            var eyeA = car.transform.position - car.transform.forward * 3.5f + Vector3.up * 4.2f; var lookA = car.transform.position + car.transform.forward * 10f;
            float on = 0, off = 0;
            yield return Capture("night-road-ahead-lit", car, eyeA, lookA, v => on = v);
            car.SetHeadlights(SidVehicle.HeadMode.Off); yield return new WaitForSecondsRealtime(0.6f);
            yield return Capture("night-road-ahead-unlit", car, eyeA, lookA, v => off = v);
            car.SetHeadlights(SidVehicle.HeadMode.Auto); yield return new WaitForSecondsRealtime(0.6f);
            Metric("road ahead brightness: headlights on " + F(on) + ", off " + F(off) + " (+" + F(off > 0 ? (on / off - 1) * 100 : 0, "0") + "%)");
            Check(on > off * 1.2f && on - off > 0.03f, "the headlights light the road in front of the car (" + F(off) + " -> " + F(on) + ")");
            yield return Capture("night-front", car, Front(car), car.transform.position + Vector3.up * 0.8f);
            yield return Capture("night-rear-standing", car, Behind(car), car.transform.position + Vector3.up * 0.8f);
            // the driver's own first-person view (C): the lit road ahead
            Follow(car); SidCamera.I.firstPerson = true; SidCamera.I.pitch = 4;
            yield return new WaitForSecondsRealtime(1.2f);
            yield return CaptureNow("night-first-person");
            SidCamera.I.firstPerson = false; Follow(car);

            // ---- driving and turning: the lamps stay on the model, the beam stays ahead
            Follow(car);
            var model0 = new Vector3[4];
            for (int k = 0; k < 2; k++) { model0[k] = L.ModelSpace.InverseTransformPoint(L.HeadLenses[k].position); model0[k + 2] = L.ModelSpace.InverseTransformPoint(L.TailLenses[k].position); }
            float drift = 0, beamOff = 0, moved = 0, turned = 0; var start = car.transform.position; float yaw0 = car.transform.eulerAngles.y;
            bool headAll = true;
            IEnumerator Drive(float throttle, float steer, float seconds)
            {
                car.TestDrive(throttle, steer, seconds);
                float end = Time.time + seconds;
                while (Time.time < end)
                {
                    yield return new WaitForEndOfFrame();
                    for (int k = 0; k < 2; k++)
                    {
                        drift = Mathf.Max(drift, (L.ModelSpace.InverseTransformPoint(L.HeadLenses[k].position) - model0[k]).magnitude);
                        drift = Mathf.Max(drift, (L.ModelSpace.InverseTransformPoint(L.TailLenses[k].position) - model0[k + 2]).magnitude);
                    }
                    beamOff = Mathf.Max(beamOff, Vector3.Angle(Vector3.ProjectOnPlane(L.Beam.transform.forward, car.transform.up), car.transform.forward));
                    headAll &= Has(car, SidCarLights.Head);
                    moved = Mathf.Max(moved, (car.transform.position - start).magnitude);
                    turned = Mathf.Max(turned, Mathf.Abs(Mathf.DeltaAngle(yaw0, car.transform.eulerAngles.y)));
                }
            }
            yield return Drive(1, 0, 2.2f);
            Check(!Has(car, SidCarLights.Brake) || car.Speed < 1, "no brake lamps while accelerating (" + F(car.Speed, "0.0") + " m/s)");
            Check(L.TailLevel < 0.6f && L.TailLevel > 0.3f, "while driving at night the rear lamps glow dimly (" + F(L.TailLevel, "0.00") + ")");
            yield return CaptureNow("night-driving-chase");
            yield return null;                                     // (the capture made a long frame: start braking on a normal one)
            float speedBefore = car.Speed;
            car.TestDrive(-1, 0, 1.0f);
            for (int f = 0; f < 3; f++) yield return null;
            Check(speedBefore > 2 && car.Speed < speedBefore && car.Speed > 0.5f && Has(car, SidCarLights.Brake) && L.BrakeOn, "braking while moving lights the brake lamps (" + F(speedBefore, "0.0") + " -> " + F(car.Speed, "0.0") + " m/s)");
            yield return CaptureNow("night-braking");
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Drive(1, 0.7f, 2.0f);
            yield return CaptureNow("night-turning");
            car.TestDrive(-1, 0, 0.6f);
            until = Time.unscaledTime + 4;
            while (Mathf.Abs(car.Speed) > 0.3f && Time.unscaledTime < until) yield return null;
            car.TestDrive(0, 0, 0);
            Metric("drove " + F(moved, "0.0") + " m, turned " + F(turned, "0") + "°; lamps moved on the model by at most " + F(drift * 1000, "0.0") + " mm; beam off the car's heading by at most " + F(beamOff, "0.0") + "°");
            Check(moved > 8 && turned > 15, "the car drove (" + F(moved, "0.0") + " m) and turned (" + F(turned, "0") + "°)");
            Check(drift < 0.03f, "the lamps stay on the model while driving and turning (" + F(drift * 1000, "0.0") + " mm)");
            Check(beamOff < 2f, "the beam follows the car's heading (" + F(beamOff, "0.0") + "°)");
            Check(headAll, "the headlights stayed on the whole drive");

            // ---- frame time with the lights and without (-sidneyUncapped)
            if (Environment.GetCommandLineArgs().Contains("-sidneyUncapped"))
            {
                // on and off in turns (four of each), so a slow drift of the frame rate doesn't count as the lights' cost
                var withL = new List<float>(); var without = new List<float>();
                Follow(car);
                yield return new WaitForSecondsRealtime(1f);
                for (int round = 0; round < 4; round++)
                {
                    car.SetHeadlights(SidVehicle.HeadMode.Auto); yield return new WaitForSecondsRealtime(0.5f); yield return Frames(withL);
                    car.SetHeadlights(SidVehicle.HeadMode.Off); yield return new WaitForSecondsRealtime(0.5f); yield return Frames(without);
                }
                car.SetHeadlights(SidVehicle.HeadMode.Auto);
                float a = Median(withL), b = Median(without);
                Metric("frame time in the car at night (median of 4 x 1.5 s each): lights on " + F(a, "0.00") + " ms, off " + F(b, "0.00") + " ms (" + F((a / b - 1) * 100, "0.0") + "%)");
                Check(a - b < Mathf.Max(1f, b * 0.05f), "the car lights cost little (" + F(a - b, "0.00") + " ms a frame)");
            }

            // ---- out of the car: dark again
            car.Exit(); yield return new WaitForSecondsRealtime(0.8f);
            Check(SidVehicle.Driving != car && car.LightBits == 0 && L.HeadLevel < 0.01f && L.TailLevel < 0.01f && !L.Beam.enabled, "getting out leaves the car dark");

            // ---- friends' cars: copies of ours bring one set of lamps each; only the nearest lit cars get real lights
            var copies = new List<SidVehicle>();
            for (int n = 0; n < 6; n++)
            {
                var holder = new GameObject("Car staging"); holder.SetActive(false);
                var go = Instantiate(car.gameObject, holder.transform, false);
                foreach (Transform t in go.transform) if (t.name.StartsWith("Seat ")) for (int c = t.childCount - 1; c >= 0; c--) DestroyImmediate(t.GetChild(c).gameObject);
                var v = go.GetComponent<SidVehicle>(); v.MakeRemote(9000 + (ulong)n);
                go.name = "Audit copy " + n;
                go.transform.SetParent(car.transform.parent, false);
                var at = car.transform.position + car.transform.forward * (8f + n * 6f) + car.transform.right * (n % 2 == 0 ? 0 : -3.2f);
                go.transform.SetPositionAndRotation(at, car.transform.rotation);
                go.SetActive(true); Destroy(holder);
                v.Follow(true, at, car.transform.rotation, 0, 0, true, SidCarLights.Head);
                copies.Add(v);
            }
            yield return new WaitForSecondsRealtime(1.2f);
            Check(copies.All(c => c.GetComponentsInChildren<Transform>(true).Count(t => t.name == SidCarLights.ContainerName) == 1 && c.Lights && c.Lights.HeadLenses[0]), "each copied car has exactly one set of lamps");
            float copyWorst = copies.Max(c => Mathf.Max(Vector3.Distance(SidCarLights.Glass(c.Lights.HeadLenses[0]), c.Lights.ExpectedLens(true, 0)), Vector3.Distance(SidCarLights.Glass(c.Lights.TailLenses[1]), c.Lights.ExpectedLens(false, 1))));
            Check(copyWorst < 0.005f, "a copy's lamps sit on its own model (" + F(copyWorst * 1000, "0.0") + " mm)");
            Check(copies.All(c => c.LightBits == SidCarLights.Head && c.Lights.HeadLevel > 0.99f), "a car driven elsewhere shows the lights its driver sends");
            int real = SidCarLights.All.Count(c => c && c.Beam && c.Beam.enabled);
            Check(real > 0 && real <= SidCarLights.RealLightCars, "only the nearest lit cars get real lights (" + real + " of " + copies.Count + ", budget " + SidCarLights.RealLightCars + ")");
            yield return Capture("night-street-of-cars", car, car.transform.position - car.transform.forward * 4f + car.transform.right * 3f + Vector3.up * 3.2f, car.transform.position + car.transform.forward * 30f);
            foreach (var c in copies) Destroy(c.gameObject);
            yield return null;

            Done();
        }

        void Done()
        {
            Check(errors == 0, "no errors or exceptions in the player log (" + errors + ")");
            results.Add("DONE failures " + failures);
            Flush();
            StartCoroutine(Quit());
        }
        IEnumerator Quit() { yield return new WaitForSecondsRealtime(0.5f); Application.Quit(); }

        static string V(Vector3 v) => "(" + F(v.x, "0.000") + ", " + F(v.y, "0.000") + ", " + F(v.z, "0.000") + ")";
        static Vector3 Front(SidVehicle c) => c.transform.position + c.transform.forward * 6.5f + c.transform.right * 1.6f + Vector3.up * 1.6f;
        static Vector3 Behind(SidVehicle c) => c.transform.position - c.transform.forward * 6.5f - c.transform.right * 1.6f + Vector3.up * 1.7f;
        static Vector3 Side(SidVehicle c) => c.transform.position + c.transform.right * 5.5f + c.transform.forward * 2f + Vector3.up * 2f;

        static void Follow(SidVehicle car)
        {
            var cam = SidCamera.I; if (!cam) return;
            cam.mode = SidCamera.CamMode.Follow; cam.target = car.transform; cam.distance = 7f; cam.yaw = car.transform.eulerAngles.y; cam.pitch = 14; cam.Snap();
        }

        IEnumerator Frames(List<float> ms)
        {
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 1.5f) { yield return null; ms.Add(Time.unscaledDeltaTime * 1000f); }
        }
        static float Median(List<float> l) { var s = l.OrderBy(x => x).ToList(); return s.Count == 0 ? 0 : s[s.Count / 2]; }

        /// <summary>A still from a fixed camera (then back to following the car).</summary>
        IEnumerator Capture(string name, SidVehicle car, Vector3 pos, Vector3 look, Action<float> road = null, float fov = 55)
        {
            var cam = SidCamera.I;
            cam.Shot(pos, look, fov);
            cam.transform.position = pos; cam.transform.LookAt(look); cam.cam.fieldOfView = fov;
            yield return new WaitForSecondsRealtime(0.6f);
            cam.transform.position = pos; cam.transform.LookAt(look); cam.cam.fieldOfView = fov;
            float v = Render(name);
            road?.Invoke(v);
            if (SidVehicle.Inside == car) Follow(car); else { cam.mode = SidCamera.CamMode.Follow; cam.target = SidPlayer.I.transform; cam.Snap(); }
        }

        /// <summary>A still from wherever the camera is (following the car as it drives).</summary>
        IEnumerator CaptureNow(string name) { yield return new WaitForEndOfFrame(); Render(name); }

        /// <summary>Renders the game camera into a PNG (no HUD, same post-processing); returns the mean brightness of
        /// the lower middle of the frame (the road ahead in the "road ahead" views).</summary>
        float Render(string name)
        {
            var cam = SidCamera.I.cam; var previous = cam.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var t = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG());
            double sum = 0; int n = 0;
            for (int y = (int)(t.height * 0.08f); y < t.height * 0.5f; y += 3)
                for (int x = (int)(t.width * 0.3f); x < t.width * 0.7f; x += 3) { var c = t.GetPixel(x, y); sum += 0.299f * c.r + 0.587f * c.g + 0.114f * c.b; n++; }
            Destroy(t);
            cam.targetTexture = previous; RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            float mean = n > 0 ? (float)(sum / n) : 0;
            Metric("view " + name + ": road-region brightness " + F(mean) + ", real car lights on " + SidCarLights.All.Count(c => c && c.Beam && c.Beam.enabled));
            return mean;
        }
    }
}
