using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Seagulls wheeling over the harbour: little rounded birds that flap, glide and bank
    /// around lazy loops, with the odd cry.  Built from primitives at start.</summary>
    public class SidGulls : MonoBehaviour
    {
        public Material white, grey, beak;
        public Vector3[] centres;
        public int perFlock = 5;
        class Gull { public Transform t, wl, wr; public Vector3 c; public float r, h, speed, phase, flap, glideUntil, dir; }
        readonly List<Gull> gulls = new List<Gull>();
        float cryAt;

        void Start()
        {
            if (centres == null) return;
            var rng = new System.Random(5);
            foreach (var c in centres)
                for (int i = 0; i < perFlock; i++)
                {
                    var g = new Gull { c = c, r = 14 + (float)rng.NextDouble() * 22, h = c.y + (float)rng.NextDouble() * 8, speed = 6 + (float)rng.NextDouble() * 3,
                                       phase = (float)rng.NextDouble() * 6.28f, flap = (float)rng.NextDouble() * 6.28f, dir = rng.Next(2) == 0 ? 1 : -1 };
                    g.t = Build(out g.wl, out g.wr);
                    gulls.Add(g);
                }
            cryAt = Time.time + 6;
        }

        Transform Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(type); Destroy(go.GetComponent<Collider>());
            go.layer = 2; go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        Transform Build(out Transform wl, out Transform wr)
        {
            var root = new GameObject("Gull").transform; root.SetParent(transform, false);
            Part(root, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.2f, 0.18f, 0.46f), white);
            Part(root, PrimitiveType.Sphere, new Vector3(0, 0.07f, 0.24f), Vector3.one * 0.15f, white);
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.06f, 0.34f), new Vector3(0.035f, 0.035f, 0.1f), beak);
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.01f, -0.27f), new Vector3(0.16f, 0.03f, 0.14f), white);
            Transform Wing(float s)
            {
                var p = new GameObject("Wing").transform; p.SetParent(root, false); p.localPosition = new Vector3(s * 0.08f, 0.04f, 0.02f);
                Part(p, PrimitiveType.Cube, new Vector3(s * 0.33f, 0, 0), new Vector3(0.62f, 0.025f, 0.2f), grey);
                Part(p, PrimitiveType.Cube, new Vector3(s * 0.66f, 0, -0.02f), new Vector3(0.12f, 0.027f, 0.15f), beak == null ? grey : grey);
                return p;
            }
            wl = Wing(-1); wr = Wing(1);
            return root;
        }

        void Update()
        {
            float t = Time.time;
            foreach (var g in gulls)
            {
                float a = g.phase + t * g.speed / g.r * g.dir;
                var pos = g.c + new Vector3(Mathf.Cos(a) * g.r, 0, Mathf.Sin(a) * g.r * 0.7f);
                pos.y = g.h + Mathf.Sin(t * 0.3f + g.phase) * 2.5f;
                var vel = new Vector3(-Mathf.Sin(a) * g.r, 0, Mathf.Cos(a) * g.r * 0.7f) * g.dir;
                g.t.position = pos;
                g.t.rotation = Quaternion.LookRotation(vel) * Quaternion.Euler(0, 0, -25 * g.dir);
                // flap in bursts, glide in between
                if (t > g.glideUntil && Random.value < 0.004f) g.glideUntil = t + 2 + Random.value * 3;
                float w = t < g.glideUntil ? 8 : Mathf.Sin(t * 9 + g.flap) * 32;
                g.wl.localRotation = Quaternion.Euler(0, 0, -w); g.wr.localRotation = Quaternion.Euler(0, 0, w);
            }
            if (t > cryAt && gulls.Count > 0)
            {
                cryAt = t + 26 + Random.value * 28;
                var g = gulls[Random.Range(0, gulls.Count)];
                if (SidPlayer.I && !SidPlayer.I.Indoors && !SidPlayer.I.InInterior && (g.t.position - SidPlayer.I.transform.position).sqrMagnitude < 40 * 40)
                    SidAudio.PlayAt("gull", g.t.position, .22f);
            }
        }
    }
}
