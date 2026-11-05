using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Town Planner developer controls: temporary simulation settings for testing population and gameplay.
    /// None of this is part of a proposal or an export.</summary>
    public sealed partial class SidPlanner
    {
        public const int MaxTraffic = 30;
        List<SidWalker> walkers = new List<SidWalker>();
        public int TownsfolkTotal => walkers.Count;
        public int TownsfolkActive => walkers.Count(w => w && w.gameObject.activeSelf);
        public int TrafficCount => SidTraffic.I ? SidTraffic.I.Cars.Count(c => c) : 0;
        public bool PlayerSpawned { get; private set; } = true;

        void CaptureSimulation()
        {
            walkers = FindObjectsByType<SidWalker>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(w => w).OrderBy(w => w.name).ThenBy(w => w.transform.position.x).ToList();
        }
        IEnumerable<SidWalker> Walkers() => walkers;

        /// <summary>Keep the first n townsfolk out and about (the scene has a fixed set; 0 clears them).</summary>
        public void SetTownsfolk(int n)
        {
            n = Mathf.Clamp(n, 0, walkers.Count);
            for (int i = 0; i < walkers.Count; i++) if (walkers[i] && walkers[i].gameObject.activeSelf != (i < n)) walkers[i].gameObject.SetActive(i < n);
            if (hiddenLayers.Contains(TownsfolkLayer)) ApplyLayer(TownsfolkLayer, true);
        }

        /// <summary>Spawn or clear traffic cars with the game's own spawner (SidTraffic.Spawn), up to MaxTraffic.</summary>
        public void SetTraffic(int n)
        {
            var t = SidTraffic.I; if (!t || t.carPrefabs == null || t.carPrefabs.Length == 0) { Status("This scene has no traffic system.", 3); return; }
            n = Mathf.Clamp(n, 0, MaxTraffic);
            t.Cars.RemoveAll(c => !c);
            while (t.Cars.Count > n)
            {
                var car = t.Cars[t.Cars.Count - 1];
                t.Forget(car); if (car) Destroy(car.gameObject);
            }
            var edges = SidCozyData.Edges.ToList();
            var rng = new System.Random(t.Cars.Count * 7919 + Time.frameCount);
            int tries = 0;
            while (t.Cars.Count < n && edges.Count > 0 && tries++ < 400)
            {
                var (a, b) = edges[rng.Next(edges.Count)];
                if (rng.Next(2) == 0) (a, b) = (b, a);
                try { t.Spawn(t.carPrefabs[rng.Next(t.carPrefabs.Length)], a, b, 0.2f + (float)rng.NextDouble() * 0.6f, rng.Next()); }
                catch (System.Exception e) { Debug.LogException(e); Status("The game's traffic spawner failed: " + e.Message, 6); break; }
            }
            if (t.Cars.Count < n) Status("Only " + t.Cars.Count + " cars fit on clear road right now.", 3);
            if (hiddenLayers.Contains(TrafficLayer)) ApplyLayer(TrafficLayer, true);
        }

        public void SetHour(float h)
        {
            SidSave.State.minutes = Mathf.Clamp(h, 0, 23.99f) * 60;
            if (SidWorld.I && SidWorld.I.weather) SidWorld.I.SetWeatherChoice(SidSave.State.weatherChoice, false, true);
        }
        public void SetWeather(int choice) { if (SidWorld.I && SidWorld.I.weather) SidWorld.I.SetWeatherChoice(choice, false, true); }

        /// <summary>The playable character: spawn it on the ground in front of the camera.</summary>
        public void SpawnPlayer()
        {
            var pl = SidPlayer.I; if (!pl) return;
            Vector3 at;
            var c = cam ? cam.transform : null;
            if (c && Physics.Raycast(c.position, CurrentView == View.Top ? Vector3.down : c.forward, out var hit, 600, ~((1 << 2) | (1 << 4)), QueryTriggerInteraction.Ignore)) at = hit.point + Vector3.up * 0.05f;
            else at = new Vector3(c ? c.position.x : TownCentre.x, 0.3f, c ? c.position.z : TownCentre.z);
            pl.gameObject.SetActive(true);
            pl.Teleport(at, flyYaw);
            foreach (var r in pl.GetComponentsInChildren<Renderer>(true)) SetHidden(r, BitPlayer, false);
            PlayerSpawned = true;
            pl.frozen = CurrentView != View.Character;
            Status("Character placed at " + at.ToString("F1") + ".", 3);
        }

        public void DespawnPlayer()
        {
            var pl = SidPlayer.I; if (!pl) return;
            if (CurrentView == View.Character) EnterPlanning(View.Fly);
            foreach (var r in pl.GetComponentsInChildren<Renderer>(true)) SetHidden(r, BitPlayer, true);
            pl.frozen = true; PlayerSpawned = false;
            var cc = pl.GetComponent<CharacterController>(); if (cc) cc.enabled = false;     // Teleport turns it back on
            Status("Character hidden (despawned). F2 or 'Spawn' brings it back.", 3);
        }
    }
}
