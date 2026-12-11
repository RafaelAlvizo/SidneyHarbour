using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace SidneyHarbor.Game
{
    // Only scene instances referenced here receive the pilot finishes.
    [DisallowMultipleComponent]
    public sealed class SidCoastalPilot : MonoBehaviour
    {
        [Serializable]
        public struct Finish
        {
            public Transform root;
            public Material original, replacement;
        }

        public Finish[] finishes = Array.Empty<Finish>();
        public PostProcessProfile grade;
        [Range(0, 1)] public float gradeWeight = 1;
        [Header("Exterior corridor (world XZ)")]
        public Transform storefront;
        public Vector2 pier = new Vector2(22, -78);
        [UnityEngine.Min(0)] public float radius = 26, feather = 18;
        [Header("Last light")]
        public Color sunlight = new Color(1, .83f, .7f);
        public Color skyFill = new Color(.83f, .81f, .94f);
        public Color sideFill = new Color(.92f, .81f, .82f);
        public Color groundBounce = new Color(.64f, .60f, .68f);
        public Color horizon = new Color(1, .76f, .65f), upperSky = new Color(.63f, .66f, .87f);
        public Color cloud = new Color(1, .77f, .81f);
        [Range(0, 1)] public float rainReflection = .46f;
        [Range(0, 1)] public float calmWater = 1;

        readonly Dictionary<Renderer, Material[]> originals = new Dictionary<Renderer, Material[]>();
        PostProcessVolume volume;
        static readonly int Mix = Shader.PropertyToID("_SidCoastalWater");
        static readonly int Dusk = Shader.PropertyToID("_SidCoastalDusk");
        static readonly int Film = Shader.PropertyToID("_SidCoastalFilm");
        static readonly int Horizon = Shader.PropertyToID("_SidCoastalHorizon");
        static readonly int Upper = Shader.PropertyToID("_SidCoastalUpper");
        static readonly int Cloud = Shader.PropertyToID("_SidCoastalCloud");

        void OnEnable()
        {
            foreach (var finish in finishes) ApplyFinish(finish);
            // The existing weather and night grades have higher priorities (50 and 49).
            if (!volume)
            {
                var go = new GameObject("Coastal pilot grade");
                go.transform.SetParent(transform, false);
                volume = go.AddComponent<PostProcessVolume>();
                volume.isGlobal = true;
                volume.priority = 40;
            }
            volume.sharedProfile = grade;
            volume.weight = 0;
            volume.enabled = true;
        }

        void ApplyFinish(Finish finish)
        {
            if (!finish.root || !finish.original || !finish.replacement) return;
            foreach (var r in finish.root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var slots = r.sharedMaterials;
                if (Array.IndexOf(slots, finish.original) < 0) continue;
                if (!originals.ContainsKey(r)) originals.Add(r, (Material[])slots.Clone());
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i] == finish.original) slots[i] = finish.replacement;
                r.sharedMaterials = slots;
            }
        }

        // At startup the vehicle factory replaces each authored parked car with a drivable
        // instance, choosing its own paint variant. Follow just the selected parking space.
        internal void FollowParkedCar(Transform source, Transform instance)
        {
            for (int i = 0; i < finishes.Length; i++)
            {
                var finish = finishes[i];
                if (finish.root != source || !finish.original) continue;
                foreach (var r in instance.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var paint = Array.Find(r.sharedMaterials, m => m && m.shader == finish.original.shader
                        && m.mainTexture == finish.original.mainTexture);
                    if (!paint) continue;
                    finishes[i] = new Finish { root = instance, original = paint, replacement = finish.replacement };
                    if (isActiveAndEnabled) ApplyFinish(finishes[i]);
                    break;
                }
            }
        }

        void OnDisable()
        {
            foreach (var pair in originals)
                if (pair.Key) pair.Key.sharedMaterials = pair.Value;
            originals.Clear();
            if (volume) volume.enabled = false;
            Shader.SetGlobalFloat(Mix, 0);
            Shader.SetGlobalFloat(Dusk, 0);
            Shader.SetGlobalFloat(Film, 0);
        }

        public void Apply(float hour, Light sun, SidneyDayCycle.Sky weather)
        {
            var camera = SidCamera.I;
            float weight = 0;
            if (camera && storefront && weather.interior < .5f && camera.transform.position.y > -10)
            {
                Vector3 pos = camera.transform.position;
                Vector2 shop = new Vector2(storefront.position.x, storefront.position.z);
                Vector2 p = new Vector2(pos.x, pos.z) - shop;
                Vector2 span = pier - shop;
                float along = Mathf.Clamp01(Vector2.Dot(p, span) / Mathf.Max(.001f, span.sqrMagnitude));
                float distance = (p - along * span).magnitude;
                weight = 1 - Mathf.SmoothStep(0, 1, (distance - radius) / Mathf.Max(.1f, feather));
            }
            // The sky keeps a short afterglow when the clock turns on the night lamps.
            float dusk = weight * Mathf.SmoothStep(0, 1, (hour - 15.7f) / 1.4f)
                * (1 - Mathf.SmoothStep(0, 1, (hour - SidneyDayCycle.Sunset) / .6f)) * (1 - weather.overcast * .85f);
            if (volume) volume.weight = weight * gradeWeight;
            Shader.SetGlobalFloat(Mix, weight * calmWater);
            Shader.SetGlobalFloat(Dusk, dusk);
            Shader.SetGlobalFloat(Film, weight * rainReflection);
            Shader.SetGlobalColor(Horizon, horizon.linear);
            Shader.SetGlobalColor(Upper, upperSky.linear);
            Shader.SetGlobalColor(Cloud, cloud.linear);
            if (dusk <= 0) return;
            if (sun && hour < SidneyDayCycle.Sunset) sun.color = Color.Lerp(sun.color, sunlight, dusk);
            RenderSettings.ambientSkyColor = Color.Lerp(RenderSettings.ambientSkyColor, skyFill, dusk);
            RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientEquatorColor, sideFill, dusk);
            RenderSettings.ambientGroundColor = Color.Lerp(RenderSettings.ambientGroundColor, groundBounce, dusk);
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, horizon, dusk * .65f);
        }
    }
}
