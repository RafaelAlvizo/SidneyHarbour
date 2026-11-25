using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A lantern or lamp placed in a garden gives real light after dusk: a warm pool on the lawn round it, eased in
    /// and out with the evening.  SidHomeGarden adds one to every lighting piece in a garden (RefreshPlanters' pass) and
    /// decides which few are drawn per pixel (the ones nearest the camera; the rest still light, more coarsely).</summary>
    public class SidGardenLight : MonoBehaviour
    {
        public static readonly List<SidGardenLight> All = new List<SidGardenLight>();
        public Light source;
        float current;
        /// <summary>How bright at full night, and how far the pool reaches (a tall lamp further than a candle lantern).</summary>
        float peak = 2.1f;
        public static readonly Color Warm = new Color(1f, 0.8f, 0.56f);

        /// <summary>Does this piece give light in a garden?</summary>
        public static bool IsLight(SidItem it)
        {
            if (it == null) return false;
            if (it.group == "lighting") return true;
            string id = it.id ?? "";
            return id.Contains("lantern") || id.Contains("lamp") || id.Contains("torch") || id.Contains("string_light");
        }

        public static void Attach(SidFurniture f)
        {
            if (!f || f.GetComponent<SidGardenLight>()) return;
            var g = f.gameObject.AddComponent<SidGardenLight>();
            var b = f.bounds;
            float h = Mathf.Max(0.25f, b.max.y);
            var lg = new GameObject("Garden piece light"); lg.transform.SetParent(f.transform, false);
            // at the flame / bulb (about three quarters up a lantern); bounds are metres, whatever the model's scale
            lg.transform.position = f.transform.position + f.transform.rotation * new Vector3(b.center.x, Mathf.Clamp(h * 0.75f, 0.2f, 2.6f), b.center.z);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point; l.color = Warm; l.shadows = LightShadows.None;
            l.range = Mathf.Clamp(3.2f + h * 2.6f, 4.5f, 9f);
            l.intensity = 0; l.enabled = false;
            g.peak = h < 0.9f ? 1.9f : 2.3f;
            g.source = l;
        }

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); if (source) source.enabled = false; current = 0; }

        void Update()
        {
            if (!source) return;
            float night = Shader.GetGlobalFloat("_SidneyNight");
            float want = peak * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.2f, 0.65f, night));
            current = Mathf.MoveTowards(current, want, Time.unscaledDeltaTime * 1.5f);
            bool on = current > 0.01f;
            if (source.enabled != on) source.enabled = on;
            if (on) source.intensity = current;
        }

        /// <summary>The garden's lamps nearest the camera are drawn per pixel (smooth pools on the lawn); a garden full of
        /// lanterns stays affordable because the rest fall back to Unity's cheaper lighting.</summary>
        public static void Budget(int pixel)
        {
            if (All.Count == 0) return;
            var cam = SidCamera.I ? SidCamera.I.cam : Camera.main;
            if (!cam) return;
            var at = cam.transform.position;
            All.Sort((a, b) => (a.transform.position - at).sqrMagnitude.CompareTo((b.transform.position - at).sqrMagnitude));
            for (int i = 0; i < All.Count; i++)
            {
                var l = All[i].source; if (!l) continue;
                var mode = i < pixel ? LightRenderMode.ForcePixel : LightRenderMode.Auto;
                if (l.renderMode != mode) l.renderMode = mode;
            }
        }
    }
}
