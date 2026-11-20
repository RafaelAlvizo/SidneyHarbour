using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A free housing plot out in town: the soft green surface draped over its lawn and the
    /// "Choose this plot" prompt.  The surface is one mesh per plot, built once from ground raycasts the
    /// first time you come near (0.5 m cells, a max filter so it never dips under a kerb or a bump, lifted
    /// 3 cm, drawn with a depth offset), so it costs nothing afterwards.  It fades in within ~45 m and away
    /// once the plot has a house, while you're in a room or a vehicle, and while decorating.  The prompt
    /// waits at the point of the lot nearest you, so it appears as you step up to the lawn from any side.</summary>
    public class SidHousePlotView : MonoBehaviour
    {
        public SidHousePlot plot;
        public SidInteractable prompt;
        /// <summary>The claim window is open on this plot: shown at full strength under the preview.</summary>
        public bool selected;
        MeshRenderer rend; MeshFilter filter; MaterialPropertyBlock block;
        float shown, applied = -1;
        bool built;
        static readonly int FadeId = Shader.PropertyToID("_Fade");
        const float Cell = 0.5f, Skirt = 0.45f, Lift = 0.03f, ShowWithin = 45f, PromptInset = 0.5f, PromptReach = 2.4f;

        public static SidHousePlotView Create(Transform parent, SidHousePlot plot, Material mat)
        {
            var go = new GameObject("Plot " + plot.id);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(new Vector3(plot.center.x, plot.groundY, plot.center.y), plot.Rotation);
            var v = go.AddComponent<SidHousePlotView>(); v.plot = plot;
            v.filter = go.AddComponent<MeshFilter>(); v.rend = go.AddComponent<MeshRenderer>();
            v.rend.sharedMaterial = mat ? mat : new Material(Shader.Find("Sprites/Default")) { color = new Color(0.55f, 0.9f, 0.62f, 0.35f) };
            v.rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; v.rend.receiveShadows = false;
            v.rend.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; v.rend.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            v.rend.enabled = false;
            v.block = new MaterialPropertyBlock();
            var p = new GameObject("Choose this plot"); p.transform.SetParent(go.transform, false); p.transform.localPosition = new Vector3(0, 1f, 0);
            var it = p.AddComponent<SidInteractable>();
            it.kind = SidKind.Plot; it.id = plot.id; it.verb = "Choose this plot"; it.label = plot.label; it.key = "E";
            it.radius = PromptReach;          // moved to the nearest point of the lot every frame you're close (Update)
            it.available = () => v.Claimable;
            v.prompt = it;
            return v;
        }

        bool Free => SidHousing.I && SidHousing.I.IsFree(plot.id);
        bool Claimable
        {
            get
            {
                var pl = SidPlayer.I;
                return Free && !SidHousingClaim.IsOpen && !SidHousing.I.Building && pl && !pl.InVehicle && !pl.RidingIn && !pl.InInterior;
            }
        }

        void Update()
        {
            var pl = SidPlayer.I; var g = SidGame.I;
            float want = 0;
            if (Free && pl && g && g.Started)
            {
                // flat distance from you to the nearest point of the lot
                var l = plot.Local(pl.transform.position);
                float dx = Mathf.Max(0, Mathf.Abs(l.x) - plot.size.x / 2), dz = Mathf.Max(0, Mathf.Abs(l.y) - plot.size.y / 2);
                float near = Mathf.Sqrt(dx * dx + dz * dz);
                if (selected) want = 1;
                // while browsing lots, every free lawn stays softly lit so empty slots are easy to spot
                else if (SidHousingClaim.IsOpen && Free) want = 0.55f;
                else if (!pl.InInterior && !pl.InVehicle && !pl.RidingIn && g.Mode != SidGame.GameMode.Decorate)
                    want = Mathf.Clamp01((ShowWithin - near) / 10f);
                if (near < PromptReach + 1.5f)
                {
                    float hx = plot.size.x / 2 - PromptInset, hz = plot.size.y / 2 - PromptInset;
                    prompt.transform.position = plot.World(Mathf.Clamp(l.x, -hx, hx), Mathf.Clamp(l.y, -hz, hz), pl.transform.position.y + 0.9f);
                }
            }
            shown = Mathf.MoveTowards(shown, want, Time.unscaledDeltaTime * 2.5f);
            if (g && g.Mode == SidGame.GameMode.Photo && !selected) shown = 0;       // a game overlay: never in a photo
            if (shown > 0 && !built) Build();
            bool on = built && shown > 0.002f;
            if (rend.enabled != on) rend.enabled = on;
            if (on && Mathf.Abs(shown - applied) > 0.004f)
            {
                applied = shown;
                rend.GetPropertyBlock(block); block.SetFloat(FadeId, shown * shown * (3 - 2 * shown)); rend.SetPropertyBlock(block);
            }
        }

        /// <summary>Drape the surface over the lawn: one grid over the lot plus a soft skirt, raised onto the
        /// highest ground around each vertex.  uv.x = metres inside the lot edge; uv2 = position relative to the
        /// half-size (the shader takes the angle round the border per pixel, so there is no seam).</summary>
        void Build()
        {
            built = true;
            float sx = plot.size.x / 2, sz = plot.size.y / 2, hx = sx + Skirt, hz = sz + Skirt;
            int nx = Mathf.Max(2, Mathf.CeilToInt(hx * 2 / Cell)), nz = Mathf.Max(2, Mathf.CeilToInt(hz * 2 / Cell));
            int vx = nx + 1, vz = nz + 1, n = vx * vz;
            var ground = new float[n];
            for (int j = 0; j < vz; j++)
                for (int i = 0; i < vx; i++)
                {
                    float x = -hx + i * (2 * hx / nx), z = -hz + j * (2 * hz / nz);
                    ground[j * vx + i] = SidHousing.GroundAt(plot.World(x, z), plot.groundY);
                }
            var verts = new Vector3[n]; var uv = new Vector2[n]; var uv2 = new Vector2[n]; var cols = new Color32[n]; var normals = new Vector3[n];
            for (int j = 0; j < vz; j++)
                for (int i = 0; i < vx; i++)
                {
                    int k = j * vx + i;
                    float x = -hx + i * (2 * hx / nx), z = -hz + j * (2 * hz / nz);
                    float y = float.NegativeInfinity;
                    for (int b = -1; b <= 1; b++)
                        for (int a = -1; a <= 1; a++)
                        {
                            int ii = Mathf.Clamp(i + a, 0, vx - 1), jj = Mathf.Clamp(j + b, 0, vz - 1);
                            y = Mathf.Max(y, ground[jj * vx + ii]);
                        }
                    verts[k] = new Vector3(x, y + Lift - plot.groundY, z);
                    float ax = Mathf.Abs(x), az = Mathf.Abs(z);
                    float inside = Mathf.Min(sx - ax, sz - az);
                    float ox = Mathf.Max(ax - sx, 0), oz = Mathf.Max(az - sz, 0);
                    float d = inside >= 0 ? inside : -Mathf.Sqrt(ox * ox + oz * oz);
                    uv[k] = new Vector2(d, 0); uv2[k] = new Vector2(x / sx, z / sz);
                    bool rim = i == 0 || j == 0 || i == vx - 1 || j == vz - 1;
                    cols[k] = new Color32(255, 255, 255, rim ? (byte)0 : (byte)255);
                    normals[k] = Vector3.up;
                }
            var tris = new int[nx * nz * 6];
            for (int j = 0, t = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    int a = j * vx + i, b = a + 1, c = a + vx, d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }
            var mesh = new Mesh { name = "Plot " + plot.id };
            mesh.vertices = verts; mesh.uv = uv; mesh.uv2 = uv2; mesh.colors32 = cols; mesh.normals = normals; mesh.triangles = tris;
            mesh.RecalculateBounds();
            filter.sharedMesh = mesh;
        }

        void OnDestroy() { if (filter && filter.sharedMesh) Destroy(filter.sharedMesh); }
    }
}
