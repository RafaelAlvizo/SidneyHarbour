using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Grace's House (ticket 14J): what you see through each window, and the daylight that comes in.
    ///
    /// Views: every window is rendered from where it really is on the house's facade, looking out the way it faces, over the town
    /// as it stands. Front windows face Needle Street, and rear windows overlook the garden and sea.
    /// Three times of day (13:00, golden hour 18:30, night 22:00) and a mask (R = open water, G = sky) per
    /// window, made by rays from the same camera: the shader Sidney/WindowView blends the three by the clock and gives the water a
    /// slow ripple and glints, the sky soft drifting light and now and then a bird.  The views need a graphics device: without one
    /// (a -nographics run) the painted view stays and the log says so.
    ///
    /// Daylight: a soft patch of sunlight on the floor in front of each window (an additive card), and the window lights;
    /// SidGraceHouse moves them with the sun (east windows in the morning, the back ones round midday, the west ones in the
    /// afternoon, warm at golden hour, none at night) and dims the pendants by day.</summary>
    public static partial class SidneyPolish
    {
        const string GhViewDir = "Assets/Sidney/GraceHouse/Views";
        static readonly List<(int floor, GhSide side, GhOpen open, Renderer card, Renderer patch, bool frosted)> ghWindows = new List<(int, GhSide, GhOpen, Renderer, Renderer, bool)>();
        static Material ghPatchMat;

        /// <summary>The soft sunlight patch's material (additive, a gradient that fades into the room).</summary>
        static Material GhPatchMaterial()
        {
            if (ghPatchMat) return ghPatchMat;
            Directory.CreateDirectory("Assets/Sidney/GraceHouse/Textures"); Directory.CreateDirectory("Assets/Sidney/GraceHouse/Materials");
            string tp = "Assets/Sidney/GraceHouse/Textures/T_GraceSunPatch.png";
            const int W = 64, Hh = 128;
            var px = new Color32[W * Hh];
            for (int y = 0; y < Hh; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (W - 1f), v = y / (Hh - 1f);
                    float a = Mathf.Pow(1f - v, 1.6f) * Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) * 6f);
                    // the window's mullions as faint bars in the light
                    if (Mathf.Abs(Mathf.Repeat(u * 3f, 1f) - 0.5f) > 0.47f) a *= 0.55f;
                    byte b = (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255);
                    px[y * W + x] = new Color32(b, b, b, b);
                }
            var tex = new Texture2D(W, Hh, TextureFormat.RGBA32, false); tex.SetPixels32(px); tex.Apply();
            File.WriteAllBytes(tp, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(tp, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(tp) as TextureImporter; if (imp) { imp.wrapMode = TextureWrapMode.Clamp; imp.mipmapEnabled = true; imp.SaveAndReimport(); }
            string mp = "Assets/Sidney/GraceHouse/Materials/M_GraceSunPatch.mat";
            var sh = Shader.Find("Legacy Shaders/Particles/Additive");
            ghPatchMat = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (!ghPatchMat) { ghPatchMat = new Material(sh); AssetDatabase.CreateAsset(ghPatchMat, mp); }
            ghPatchMat.shader = sh; ghPatchMat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(tp)); ghPatchMat.SetColor("_TintColor", new Color(0.5f, 0.45f, 0.35f, 0.5f));
            EditorUtility.SetDirty(ghPatchMat);
            return ghPatchMat;
        }

        /// <summary>The floor patch of a window: from the wall into the room, as wide as the window (deeper for a tall one).</summary>
        static Renderer GhSunPatch(Transform parent, Matrix4x4 F, GhSide side, GhOpen o)
        {
            float face = side.at + side.n * GhExtInset, w = o.s1 - o.s0, cs = (o.s0 + o.s1) / 2;
            float depth = Mathf.Clamp(o.y1 * 0.9f, 1.2f, 3.0f);
            var inward = side.alongX ? new Vector3(0, 0, side.n) : new Vector3(side.n, 0, 0);
            var at = side.alongX ? new Vector3(cs, 0.025f, face) : new Vector3(face, 0.025f, cs);
            var c = F.MultiplyPoint3x4(at + inward * (depth / 2 + 0.05f));
            var r = Card(parent, "Sun patch", c, Vector3.up, F.rotation * inward, w * 1.1f, depth, GhPatchMaterial());
            r.enabled = false;            // SidGraceHouse lights it while the sun is on that side
            return r;
        }

        /// <summary>Render every window's view of the town and give it its own material.  ground = the house's pivot height.</summary>
        internal static void GhRefreshViews(SidGraceHouse house)
        {
            var g = GhLoad();
            ghWindows.Clear();
            var rooms = GhPlan();
            for (int floor = 0; floor <= 1; floor++)
                foreach (var (side, opening, frosted) in GhFacadeWindows(floor, rooms.Where(r => r.floor == floor).ToList()))
                {
                    int i = ghWindows.Count;
                    ghWindows.Add((floor, side, opening, house.views[i], house.patches[i], frosted));
                }
            GhBakeViews(g, house.building.position.y);
        }

        static void GhBakeViews(GhData g, float ground)
        {
            if (ghWindows.Count == 0) return;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) { GhLog.Add("REVIEW window views NOT rendered (no graphics device): the painted view stays; run the install with -Graphics"); return; }
            var shader = Shader.Find("Sidney/WindowView");
            if (!shader) { GhLog.Add("REVIEW window views: shader Sidney/WindowView missing"); return; }
            Directory.CreateDirectory(GhViewDir); AssetDatabase.Refresh();
            var camGo = new GameObject("Grace view camera"); var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 1200f; cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = false; cam.renderingPath = RenderingPath.DeferredShading;
            // the house's own glass and the rooms below must not show; the camera stands just outside each window
            float seaY = (SidneyTownBuilder.Layout ?? SidneyTownBuilder.LoadLayout()).F("seaY", -1.7f);
            bool fog = RenderSettings.fog;
            var times = new[] { ("day", 13f), ("dusk", 18.6f), ("night", 22f) };
            // the time of day on the saved scene (the town's sun and lamps, as the game sets them)
            var sunLight = RenderSettings.sun ? RenderSettings.sun : Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            var lamps = Object.FindObjectsByType<SidneyHarbor.SidneyLamp>(FindObjectsSortMode.None);
            void SetTime(float hours, Vector3 at) { float nightK = SidneyHarbor.SidneyDayCycle.Apply(hours, sunLight, 0.35f); SidneyHarbor.SidneyDayCycle.UpdateLamps(lamps, nightK, at); }
            int made = 0;
            try
            {
                for (int i = 0; i < ghWindows.Count; i++)
                {
                    var (floor, side, o, card, patch, frosted) = ghWindows[i];
                    if (!card) continue;
                    float w = o.s1 - o.s0, h = o.y1 - o.y0, cs = (o.s0 + o.s1) / 2;
                    float y = ground + g.floor + (floor == 1 ? 3.0f : 0f) + (o.y0 + o.y1) / 2 + 0.1f;
                    var outward = side.alongX ? new Vector3(0, 0, -side.n) : new Vector3(-side.n, 0, 0);
                    var local = side.alongX ? new Vector3(cs, 0, side.at) : new Vector3(side.at, 0, cs);
                    var pos = new Vector3(g.pivot.x, y, g.pivot.y) + g.Rot * (local + outward * 0.55f);
                    var dir = g.Rot * outward;
                    // the view a person 1.7 m inside the room would have through this opening (a wide one is limited to 100 degrees)
                    float vfov = Mathf.Clamp(2f * Mathf.Atan(h / 2f / 1.7f) * Mathf.Rad2Deg, 28f, 75f);
                    float hfov = Mathf.Clamp(2f * Mathf.Atan(w / 2f / 1.7f) * Mathf.Rad2Deg, 24f, 100f);
                    float aspect = Mathf.Tan(hfov / 2 * Mathf.Deg2Rad) / Mathf.Tan(vfov / 2 * Mathf.Deg2Rad);
                    int W = aspect >= 1f ? 768 : Mathf.Clamp(Mathf.RoundToInt(512 * aspect), 128, 512), H = aspect >= 1f ? Mathf.Clamp(Mathf.RoundToInt(768 / aspect), 160, 512) : 512;
                    cam.transform.position = pos; cam.transform.rotation = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(floor == 0 ? 2f : 6f, 0, 0);
                    cam.fieldOfView = vfov; cam.aspect = (float)W / H;
                    string name = "f" + floor + "_" + (side.alongX ? (side.n < 0 ? "front" : "back") : (side.n < 0 ? "east" : "west")) + "_" + i;
                    var texs = new Texture2D[3];
                    for (int k = 0; k < 3; k++)
                    {
                        SetTime(times[k].Item2, pos);
                        texs[k] = GhRender(cam, W, H, GhViewDir + "/" + name + "_" + times[k].Item1 + ".png", k == 2);
                    }
                    var mask = GhMask(cam, Mathf.Max(32, W / 4), Mathf.Max(32, H / 4), seaY, GhViewDir + "/" + name + "_mask.png");
                    string path = GhViewDir + "/M_GraceView_" + name + ".mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (!mat) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
                    mat.SetTexture("_DayTex", texs[0]); mat.SetTexture("_DuskTex", texs[1]); mat.SetTexture("_NightTex", texs[2]); mat.SetTexture("_MaskTex", mask);
                    mat.SetFloat("_Seed", (i * 1.618f) % 6.28f); mat.SetFloat("_Bright", floor == 0 ? 1.02f : 1.05f); mat.SetFloat("_Frost", frosted ? 1f : 0f);
                    EditorUtility.SetDirty(mat);
                    card.sharedMaterial = mat;
                    made++;
                }
            }
            finally
            {
                SetTime(13f, Vector3.zero);
                RenderSettings.fog = fog;
                Object.DestroyImmediate(camGo);
            }
            AssetDatabase.SaveAssets();
            GhLog.Add("window views: " + made + " windows rendered from where they stand (day, golden hour, night) with a water and sky mask");
        }

        static Texture2D GhRender(Camera cam, int W, int H, string path, bool night = false)
        {
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            if (night)
            {
                // the game's night grade (a cool, moonlit blue) that a camera without post-processing does not get; lit windows
                // and lamps keep their warm glow
                var px = tex.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    Color c = px[i]; float glow = Mathf.Clamp01((Mathf.Max(c.r, c.g) - 0.72f) * 4f) * Mathf.Clamp01((c.r - c.b) * 3f);
                    var graded = new Color(c.r * 0.34f, c.g * 0.38f, c.b * 0.56f + 0.02f);
                    px[i] = Color.Lerp(graded, c, glow);
                }
                tex.SetPixels32(px); tex.Apply();
            }
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp) { imp.wrapMode = TextureWrapMode.Clamp; imp.mipmapEnabled = true; imp.maxTextureSize = 1024; imp.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>R = open water (the ray reaches the sea's surface before anything solid), G = sky (it meets nothing going up).</summary>
        static Texture2D GhMask(Camera cam, int W, int H, float seaY, string path)
        {
            var px = new Color32[W * H];
            int mask = ~((1 << 2) | (1 << 8));            // (ignore raycast, the shore's walls)
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var ray = cam.ViewportPointToRay(new Vector3((x + 0.5f) / W, (y + 0.5f) / H, 0));
                    bool hit = Physics.Raycast(ray, out var h, 1500f, mask, QueryTriggerInteraction.Ignore);
                    bool water = false, sky = false;
                    if (ray.direction.y < -0.0005f)
                    {
                        float tp = (seaY - ray.origin.y) / ray.direction.y;
                        water = !hit || h.distance > tp - 0.3f || h.collider.gameObject.layer == 4;
                    }
                    else sky = !hit;
                    px[y * W + x] = new Color32((byte)(water ? 255 : 0), (byte)(sky ? 255 : 0), 0, 255);
                }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false); tex.SetPixels32(px); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp) { imp.sRGBTexture = false; imp.wrapMode = TextureWrapMode.Clamp; imp.mipmapEnabled = false; imp.textureCompression = TextureImporterCompression.Uncompressed; imp.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
