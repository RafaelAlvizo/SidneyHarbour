using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Grace's House on Needle Street (ticket 14J, Dec 2026): the home of Grace Mitchell, the town's dressmaker.  It
    /// is a home you can visit, not buy: the front door ("Visit") and the French doors from the terrace take you into the rooms
    /// below the town (SidneyGraceHouseRooms.cs), "Leave" and "Go out" bring you back; E at the stairs takes you up or down.  Grace
    /// comes home in the evening and is then found in her studio (SidNPC.homeInside).  Lives on the estate's root, which stays active
    /// while its room is switched off, and owns the <see cref="SidKind.Visit"/> points (a short note about what you look at).
    /// Online nothing is special: the rooms are ordinary places below the town and everyone sees everyone in them.</summary>
    [DefaultExecutionOrder(10000)]          // (after the camera has moved this frame: the window camera follows it exactly)
    public class SidGraceHouse : MonoBehaviour
    {
        public static SidGraceHouse I;
        public const string RootName = "Grace's House";
        internal const string Kit = "cozy_grace_0";      // its measures in sidney_buildings_meta.json
        public const string EstateId = "grace";
        public const string StoreId = "grace_house";
        /// <summary>The house's own walls, roofs and windows are on this layer: the window camera looks out through them.</summary>
        public const int ExteriorLayer = 29;
        public SidStore store;
        public Transform building, terrace;
        /// <summary>The painted harbour view in the windows' glass, by day or with the lamps lit from the evening on.</summary>
        public Renderer[] views = new Renderer[0];
        public Material viewDay, viewDusk;
        /// <summary>The views are the town rendered from each window (Sidney/WindowView, blended by the clock), not the painting.</summary>
        public bool baked;
        /// <summary>Each window's patch of sunlight on the floor, and the way the window faces (world).</summary>
        public Renderer[] patches = new Renderer[0];
        public Vector3[] outward = new Vector3[0];
        /// <summary>The light through the windows, and the pendants (dimmed by day).</summary>
        public Light[] daylights = new Light[0], pendants = new Light[0];

        /// <summary>The see-through windows: where each floor of the rooms below the town stands in the house above (add to a point
        /// in the room to get the same point in the house), and the rooms' root (its frame tells the floors apart).</summary>
        public Vector3 groundFloorDelta, upperFloorDelta;
        public Transform roomFrame;
        public float upperFloorX = 40f;

        bool wasInside;
        float lastDaylightHour = -1f;
        float[] daylightBase, pendantBase;
        Camera portal; RenderTexture portalRt;
        static readonly int PortalTexId = Shader.PropertyToID("_SidPortalTex"), PortalOnId = Shader.PropertyToID("_SidPortalOn");
        MaterialPropertyBlock block;
        static readonly int TintId = Shader.PropertyToID("_TintColor"), DuskId = Shader.PropertyToID("_SidViewDusk"), NightId = Shader.PropertyToID("_SidViewNight");

        void OnEnable()
        {
            I = this;
            SidGame.Handlers[SidKind.Visit] = Use;
        }

        void OnDisable()
        {
            if (I == this) I = null;
            if (SidGame.Handlers.TryGetValue(SidKind.Visit, out var h) && h == (System.Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.Visit);
        }

        public bool PlayerInside => store && store.room && SidRoom.Current == store.room;

        /// <summary>Grace is home and inside (SidNPC.homeInside).</summary>
        public static bool OwnerHome => SidNPC.All.Any(n => n && n.castId == EstateId && n.InsideHome);

        void Update()
        {
            bool inside = PlayerInside;
            if (inside && !wasInside)
            {
                SidAudio.Play("chime_soft", 0.25f);
                UpdateWindows(); UpdateDaylight();
                SidHUD.I?.Toast(OwnerHome ? "Grace's House. Grace is in her studio: \"Come in, darling, mind the pins!\"" : "Grace's House. Grace is out, but her door is always open to friends.", SidUI.Gold, 4);
            }
            wasInside = inside;
            if (inside && Time.frameCount % 120 == 0) UpdateWindows();
            // the light follows the clock: a few times a minute of game time, and at once when the clock jumps (sleeping, loading)
            float hNow = SidSave.State != null ? SidSave.State.Hours % 24f : 12f;
            if (inside && (Mathf.Abs(hNow - lastDaylightHour) > 0.05f || Time.frameCount % 30 == 0)) { lastDaylightHour = hNow; UpdateDaylight(); }
            if (!inside) StopPortal();
        }

        // ------------------------------------------------------------ see-through windows
        /// <summary>The windows look out at the town as it is: a second camera stands where your view would be in the house above
        /// (the rooms' frame is the house's own, so it is the same point, raised to the floor you are on), looks the same way, and
        /// sees everything but the house's own walls; each window shows that picture where it lies on the screen (Sidney/WindowView),
        /// so the view moves as you move, with the real sky, weather, light, cars, boats and people.</summary>
        void LateUpdate()
        {
            if (!PlayerInside || !roomFrame || !SidCamera.I || !SidCamera.I.cam || views.Length == 0) { StopPortal(); return; }
            var main = SidCamera.I.cam;
            if (!portal)
            {
                var go = new GameObject("Grace's House window camera"); go.transform.SetParent(transform, false);
                portal = go.AddComponent<Camera>(); portal.enabled = false; portal.allowHDR = false; portal.allowMSAA = false;
                portal.renderingPath = RenderingPath.DeferredShading; portal.clearFlags = CameraClearFlags.Skybox;
            }
            int w = Mathf.Max(64, Screen.width / 2), h = Mathf.Max(64, Screen.height / 2);
            if (!portalRt || portalRt.width != w || portalRt.height != h)
            {
                if (portalRt) { portalRt.Release(); Destroy(portalRt); }
                portalRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "Grace's House windows" };
            }
            // the floor the camera is on: the upper floor lies upperFloorX east of the ground floor in the rooms' frame
            var local = roomFrame.InverseTransformPoint(main.transform.position);
            var delta = local.x > upperFloorX * 0.5f ? upperFloorDelta : groundFloorDelta;
            portal.transform.SetPositionAndRotation(main.transform.position + delta, main.transform.rotation);
            portal.fieldOfView = main.fieldOfView; portal.aspect = main.aspect;
            portal.nearClipPlane = Mathf.Max(0.05f, main.nearClipPlane); portal.farClipPlane = Mathf.Max(800f, main.farClipPlane);
            portal.cullingMask = main.cullingMask & ~(1 << ExteriorLayer) & ~(1 << 5) & ~(1 << 30) & ~(1 << 31);
            portal.targetTexture = portalRt;
            // the outdoor light for this one picture (indoors the sun is off and the ambient is the room's), then the room's again
            float hours = SidSave.State != null ? SidSave.State.Hours % 24f : 12f;
            var world = SidWorld.I; var wx = SidWeather.I;
            if (world && wx)
            {
                var sky = wx.Sky; sky.interior = 0;
                SidneyDayCycle.Apply(hours, world.sun, sky);
                portal.Render();
                SidneyDayCycle.Apply(hours, world.sun, wx.Sky);
            }
            else portal.Render();
            Shader.SetGlobalTexture(PortalTexId, portalRt);
            Shader.SetGlobalFloat(PortalOnId, 1f);
        }

        void StopPortal()
        {
            if (portalRt || Shader.GetGlobalFloat(PortalOnId) > 0f) Shader.SetGlobalFloat(PortalOnId, 0f);
            if (portalRt) { portal.targetTexture = null; portalRt.Release(); Destroy(portalRt); portalRt = null; }
        }

        // ------------------------------------------------------------ the time of day through the windows
        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));
        /// <summary>How much of the golden-hour view and of the night view shows at this hour (dawn borrows the golden one).</summary>
        public static (float dusk, float night) ViewBlend(float h)
        {
            float dusk = h >= 12f ? Smooth(16.5f, 18.6f, h) : 1f - Smooth(6.2f, 8f, h);
            float night = h >= 12f ? Smooth(19.2f, 20.6f, h) : 1f - Smooth(5.2f, 6.4f, h);
            return (dusk, night);
        }
        /// <summary>Daylight 0..1, the sun's direction across the sky (east at 6, south at noon, west at 18) and its height 0..1.</summary>
        public static (float day, Vector3 sun, float height) Sun(float h)
        {
            float day = Smooth(5.6f, 7.6f, h) * (1f - Smooth(18.4f, 20.2f, h));
            float az = (90f + (h - 6f) * 15f) * Mathf.Deg2Rad;
            float height = Mathf.Clamp01(Mathf.Sin(Mathf.Clamp01((h - 6f) / 12f) * Mathf.PI));
            return (day, new Vector3(Mathf.Sin(az), 0, Mathf.Cos(az)), height);
        }

        void UpdateDaylight()
        {
            float h = SidSave.State != null ? SidSave.State.Hours % 24f : 12f;
            var (dusk, night) = ViewBlend(h);
            Shader.SetGlobalFloat(DuskId, baked ? dusk : 0f); Shader.SetGlobalFloat(NightId, baked ? night : 0f);
            var (day, sun, height) = Sun(h);
            // warm and low in the morning and the late afternoon, white round midday
            var tone = Color.Lerp(new Color(1f, 0.72f, 0.45f), new Color(1f, 0.97f, 0.9f), Mathf.Clamp01(height * 1.6f));
            if (daylightBase == null) { daylightBase = daylights.Select(l => l ? l.intensity : 0f).ToArray(); pendantBase = pendants.Select(l => l ? l.intensity : 0f).ToArray(); }
            for (int i = 0; i < daylights.Length; i++) if (daylights[i]) { daylights[i].intensity = daylightBase[i] * day; daylights[i].color = Color.Lerp(new Color(0.95f, 0.96f, 1f), tone, 0.6f); daylights[i].enabled = day > 0.02f; }
            for (int i = 0; i < pendants.Length; i++) if (pendants[i]) pendants[i].intensity = pendantBase[i] * Mathf.Lerp(1f, 0.55f, day);
            if (block == null) block = new MaterialPropertyBlock();
            for (int i = 0; i < patches.Length && i < outward.Length; i++)
            {
                var r = patches[i]; if (!r) continue;
                float facing = Mathf.Clamp01(Vector3.Dot(outward[i].normalized, sun) * 1.15f);
                float k = day * facing * Mathf.Lerp(0.55f, 1f, height);
                r.enabled = k > 0.03f;
                if (!r.enabled) continue;
                var c = tone * (0.42f * k); c.a = 0.5f;
                r.GetPropertyBlock(block); block.SetColor(TintId, c); r.SetPropertyBlock(block);
            }
        }

        /// <summary>The windows by day, or at dusk and after dark (from 6 pm to 6 am): the painted views only (baked views blend by
        /// the clock in their shader).</summary>
        void UpdateWindows()
        {
            if (baked) return;
            float h = SidSave.State != null ? SidSave.State.Hours % 24f : 12f;
            bool dusk = SidneyDayCycle.IsNight(h);
            var m = dusk ? viewDusk : viewDay; if (!m) return;
            foreach (var r in views) if (r && r.sharedMaterial != m) r.sharedMaterial = m;
        }

        /// <summary>E at one of the house's points: what you are looking at.</summary>
        public static void Use(SidInteractable it)
        {
            if (!it) return;
            SidAudio.Play("paper", 0.35f);
            string text;
            switch (it.id)
            {
                case "sewing": text = "Grace's sewing machine, threaded in lavender. A half-finished table runner waits under the foot."; break;
                case "fabrics": text = "Bolts of linen and cotton, folded quilting squares in every colour. Grace teaches classes here."; break;
                case "chalkboard": text = "Tonight's class: \"Spool & Stitch: the running stitch, the French knot and a cup of tea.\""; break;
                case "mannequin": text = "A summer dress pinned on the form: sage cotton with tiny white flowers."; break;
                case "fireplace": text = "The stone fireplace. A sailboat painting hangs over the mantel, hydrangeas either side."; break;
                case "clock": text = "The grandfather clock ticks softly. It was Grace's grandmother's."; break;
                case "kitchen": text = "The kitchen smells of lemon and fresh bread. The garden door is just past the island."; break;
                case "window": text = "The view over the harbour, all the way to Mount Baker."; break;
                case "bed": text = "Grace's bed, made up with a blue quilt she stitched herself."; break;
                case "guest": text = "A guest room, made up and ready, with its own little bathroom."; break;
                case "books": text = "Pattern books, sewing magazines and a well-thumbed copy of 'The Harbour Quilt'."; break;
                default: text = it.label; break;
            }
            SidHUD.I?.Toast(text, SidUI.Gold, 4.5f);
        }
    }
}
