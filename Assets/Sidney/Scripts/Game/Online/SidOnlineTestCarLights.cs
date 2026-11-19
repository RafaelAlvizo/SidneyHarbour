using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The car lights routines of the online test (Tools/test_online_on_d.ps1 -Scenario carlights): at night the
    /// host drives its own car; the visitor watches the host's car in its own town and sees the headlights come on, the
    /// brake lamps when the host brakes, the headlights switched off and on again with L, and the car go dark when the
    /// host gets out.  Then the visitor drives its own car (lit) and the host sees that.  Each step waits for the other
    /// game, with a time limit; the host holds every state for several seconds.</summary>
    public partial class SidOnlineTest
    {
        static bool Lit(SidVehicle v, byte bit) => v && (v.LightBits & bit) != 0;

        /// <summary>The lamps a car shows here sit on its model (a copy's lamps too).</summary>
        static float LampOffset(SidVehicle v)
        {
            var l = v ? v.Lights : null; if (!l || l.HeadLenses == null) return 99;
            float w = 0;
            for (int k = 0; k < 2; k++) { w = Mathf.Max(w, Vector3.Distance(SidCarLights.Glass(l.HeadLenses[k]), l.ExpectedLens(true, k))); w = Mathf.Max(w, Vector3.Distance(SidCarLights.Glass(l.TailLenses[k]), l.ExpectedLens(false, k))); }
            return w;
        }

        IEnumerator ShootLights(string tag, SidVehicle car, bool front)
        {
            var cam = SidCamera.I;
            if (cam && car)
            {
                var t = car.transform;
                var pos = t.position + (front ? t.forward * 6.5f : -t.forward * 6.5f) + t.right * 1.8f + Vector3.up * 1.8f;
                cam.Shot(pos, t.position + Vector3.up * 0.8f, 55); cam.transform.position = pos; cam.transform.LookAt(t.position + Vector3.up * 0.8f);
            }
            yield return new WaitForSecondsRealtime(0.5f);
            yield return new WaitForEndOfFrame();
            // the camera rendered straight into a texture (the test windows are hidden: a screen grab can come out black)
            if (cam)
            {
                var c = cam.cam; var previous = c.targetTexture; var active = RenderTexture.active;
                var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
                c.targetTexture = rt; c.Render(); RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                File.WriteAllBytes(Path.Combine(dir, role + "_" + tag + ".png"), tex.EncodeToPNG());
                Destroy(tex); c.targetTexture = previous; RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            }
            Event("screenshot " + role + "_" + tag + ".png");
            yield return new WaitForSecondsRealtime(0.3f);
            if (cam) { cam.mode = SidCamera.CamMode.Follow; cam.target = SidVehicle.Inside ? SidVehicle.Inside.transform : SidPlayer.I.transform; cam.Snap(); }
        }

        // ------------------------------------------------------------ the host drives at night
        IEnumerator LightHostRoutine()
        {
            float give = Time.unscaledTime + 120;
            while (SidNetPlayer.All.Count(p => p && !p.IsOwner && p.Visible) < 1 && Time.unscaledTime < give) yield return null;
            t0 = Time.unscaledTime;
            Event("visitor in town: car lights routine starts");
            SidSave.State.minutes = 22 * 60;                      // the town clock takes it to the visitor
            if (SidWorld.I) SidWorld.I.clockRunning = false;
            yield return ClaimHome(null);
            var car = SidVehicle.Player;
            if (!SidVehicle.Available) yield break;
            var visitor = SidNetPlayer.All.FirstOrDefault(p => p && !p.IsOwner);
            yield return Until(() => visitor && SidNetCars.VehicleOf(visitor.OwnerClientId), 60);
            Check(waited, "the visitor's car stands in our town");
            yield return new WaitForSecondsRealtime(4);           // the visitor finds our parked car dark
            Check(car.LightBits == 0, "our parked car is dark");

            StandBy(car, -1); yield return new WaitForSecondsRealtime(1);
            SidNetCars.Request(car, true);
            yield return Until(() => SidVehicle.Driving == car, 10);
            Check(waited, "we drive our car");
            yield return new WaitForSecondsRealtime(1.5f);
            Check(Lit(car, SidCarLights.Head), "at night our headlights come on by themselves");
            Event("standing with the lights on");
            yield return new WaitForSecondsRealtime(5);
            car.TestDrive(1, 0, 3.5f); Event("driving");
            yield return new WaitForSecondsRealtime(3.0f);
            Check(!Lit(car, SidCarLights.Brake) && Lit(car, SidCarLights.Head), "driving: headlights on, no brake lamps");
            yield return new WaitForSecondsRealtime(0.4f);
            float before = car.Speed;
            car.TestDrive(-1, 0, 0.9f); Event("braking from " + before.ToString("0.0") + " m/s");
            yield return Until(() => Lit(car, SidCarLights.Brake) && car.Speed > 0.3f, 1.5f);
            Check(waited && before > 2, "braking while moving lights our brake lamps (" + before.ToString("0.0") + " m/s)");
            yield return new WaitForSecondsRealtime(4.5f);
            car.TestDrive(0, 0, 0);
            car.ToggleHeadlights(); Event("headlights off (L)");
            Check(!Lit(car, SidCarLights.Head), "L switches our headlights off");
            yield return new WaitForSecondsRealtime(6);
            car.ToggleHeadlights(); Event("headlights on (L)");
            yield return new WaitForSecondsRealtime(6);
            car.Exit(); yield return null;
            Check(!SidVehicle.Driving, "we got out");
            Event("out of the car");
            yield return new WaitForSecondsRealtime(1);
            Check(car.LightBits == 0, "our car went dark when we got out");

            // the visitor drives its own car now: we see its lights
            var theirs = visitor ? SidNetCars.VehicleOf(visitor.OwnerClientId) : null;
            yield return Until(() => theirs && theirs.Following && Lit(theirs, SidCarLights.Head) && theirs.Lights.HeadLevel > 0.99f, 60);
            Check(waited, "the visitor's car shows its headlights here while they drive");
            Check(LampOffset(theirs) < 0.005f, "its lamps sit on its model here (" + (LampOffset(theirs) * 1000).ToString("0.0") + " mm)");
            yield return ShootLights("visitor_car_lit_front", theirs, true);
            yield return Until(() => theirs && theirs.LightBits == 0, 60);
            Check(waited, "and goes dark here when they get out");
            float until = Time.unscaledTime + 40;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        // ------------------------------------------------------------ the visitor watches, then drives
        IEnumerator LightGuestRoutine()
        {
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Visible, 60);
            yield return new WaitForSecondsRealtime(3);
            var host = SidNetPlayer.Host;
            if (!host) { Check(false, "the host is here"); yield break; }
            ulong hostId = host.OwnerClientId;
            yield return ClaimHome(host.transform.position);
            yield return Until(() => SidNetCars.VehicleOf(hostId), 60);
            var car = SidNetCars.VehicleOf(hostId);
            Check(car, "the host's car stands in our town");
            if (!car) yield break;
            yield return Until(() => SidSave.State.minutes % 1440 >= 21 * 60 || SidSave.State.minutes % 1440 < 4 * 60, 30);
            Check(waited, "the town clock says night here too (" + (SidSave.State.minutes % 1440 / 60f).ToString("0.0") + " h)");
            Check(car.LightBits == 0 && car.Lights && car.Lights.HeadLevel < 0.01f, "the host's parked car is dark");
            Check(LampOffset(car) < 0.005f, "the copy's lamps sit on its model (" + (LampOffset(car) * 1000).ToString("0.0") + " mm)");

            yield return Until(() => SidNetCars.DriverOf(hostId) == host && Lit(car, SidCarLights.Head) && car.Lights.HeadLevel > 0.99f, 60);
            Check(waited, "the host's headlights come on here when they drive at night");
            yield return ShootLights("host_car_lit_front", car, true);
            yield return Until(() => Lit(car, SidCarLights.Head) && !Lit(car, SidCarLights.Brake) && car.Speed > 1, 20);
            Check(waited, "driving: headlights on and no brake lamps here");
            yield return Until(() => Lit(car, SidCarLights.Brake) && car.Lights.BrakeOn, 20);
            Check(waited, "the host's brake lamps light here when they brake");
            yield return ShootLights("host_car_braking_rear", car, false);
            yield return Until(() => SidNetCars.DriverOf(hostId) == host && !Lit(car, SidCarLights.Head), 30);
            bool sawOff = waited;
            yield return new WaitForSecondsRealtime(0.5f);
            Check(sawOff && !Lit(car, SidCarLights.Head) && car.Lights.HeadLevel < 0.01f && !car.Lights.Beam.enabled, "the host switched the headlights off: off here too");
            yield return Until(() => Lit(car, SidCarLights.Head), 20);
            Check(waited, "and on again here");
            Check(LampOffset(car) < 0.005f, "the lamps stayed on the model while it drove (" + (LampOffset(car) * 1000).ToString("0.0") + " mm)");
            yield return Until(() => !SidNetCars.DriverOf(hostId) && car.LightBits == 0, 30);
            Check(waited, "the host got out: their car is dark here");

            // our own car at night: the host sees it lit
            var mine = SidVehicle.Player;
            if (!mine) yield break;
            StandBy(mine, -1); yield return new WaitForSecondsRealtime(1);
            SidNetCars.Request(mine, true);
            yield return Until(() => SidVehicle.Driving == mine, 10);
            Check(waited && Lit(mine, SidCarLights.Head), "we drive our own car with the headlights on");
            mine.TestDrive(1, 0, 2f);
            yield return new WaitForSecondsRealtime(9);
            mine.TestDrive(-1, 0, 1f);
            yield return Until(() => Mathf.Abs(mine.Speed) < 0.5f, 6);
            mine.Exit(); yield return null;
            Check(!SidVehicle.Driving && mine.LightBits == 0, "we got out: our car is dark");
            yield return new WaitForSecondsRealtime(6);
        }
    }
}
