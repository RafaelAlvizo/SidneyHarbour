using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The little studio behind the customisation screen's preview: a copy of the playable character (built by
    /// the same code as the player's body and online avatars) standing far above the town on a layer of its own, filmed
    /// by this camera into a texture the screen shows over its background.  Its light is its own: while this camera
    /// renders, the town's sun, fog and time-of-day ambient are switched off, so the preview looks the same at noon,
    /// at night and in the rain.</summary>
    [RequireComponent(typeof(Camera))]
    public class SidAvatarStage : MonoBehaviour
    {
        public const int Layer = 30;                       // unused by the town (0, 2, 4, 8, 9 and 20 are)
        public RenderTexture Texture { get; private set; }
        public SidCharacter Body { get; private set; }
        /// <summary>The model id on show (a created character's key made valid, or a catalog id).</summary>
        public string Showing => Body ? Body.castId : null;
        public string LastError { get; private set; }
        public float Yaw { get => yaw; set { yaw = value; if (spot) spot.localRotation = Quaternion.Euler(0, yaw, 0); } }

        Camera cam; Transform spot; Light key, fill; float yaw;
        // what the town had while we borrow the render settings
        bool fog; UnityEngine.Rendering.AmbientMode ambientMode; Color ambient; readonly System.Collections.Generic.List<Light> dimmed = new System.Collections.Generic.List<Light>();
        Light[] suns = new Light[0]; float sunsAt = -10;

        public static SidAvatarStage Create()
        {
            var root = new GameObject("Avatar stage");
            root.transform.position = new Vector3(0, 600, 0);
            var go = new GameObject("Avatar stage camera", typeof(Camera));
            go.transform.SetParent(root.transform, false);
            var s = go.AddComponent<SidAvatarStage>();
            s.Build(root.transform);
            return s;
        }

        void Build(Transform root)
        {
            cam = GetComponent<Camera>();
            Texture = new RenderTexture(720, 980, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "Avatar preview" };
            cam.targetTexture = Texture; cam.cullingMask = 1 << Layer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.fieldOfView = 20; cam.nearClipPlane = 0.3f; cam.farClipPlane = 20; cam.allowHDR = false; cam.allowMSAA = true; cam.depth = -50;
            cam.useOcclusionCulling = false;
            transform.localPosition = new Vector3(0, 0.92f, 5.35f); transform.localRotation = Quaternion.Euler(1.2f, 180, 0);
            spot = new GameObject("Spot").transform; spot.SetParent(root, false); Yaw = 0;
            key = MakeLight(root, "Key", new Vector3(38, 205, 0), 1.0f, new Color(1f, 0.97f, 0.92f));
            fill = MakeLight(root, "Fill", new Vector3(18, 120, 0), 0.42f, new Color(0.9f, 0.93f, 1f));
        }
        static Light MakeLight(Transform root, string name, Vector3 euler, float intensity, Color c)
        {
            var l = new GameObject(name).AddComponent<Light>(); l.transform.SetParent(root, false);
            l.type = LightType.Directional; l.transform.localRotation = Quaternion.Euler(euler); l.intensity = intensity; l.color = c;
            l.cullingMask = 1 << Layer; l.shadows = LightShadows.None;
            return l;
        }

        /// <summary>Put a look on the stage.  A created character changing only skin, eyes or hair keeps its body.
        /// False (and the previous body stays) when the look cannot be built; LastError says why.</summary>
        public bool Show(string modelId)
        {
            LastError = null;
            if (string.IsNullOrEmpty(modelId)) modelId = SidLooks.DefaultModel;
            if (Body && Body.castId == modelId) return true;
            if (Body && SidAppearance.IsKey(modelId))
            {
                var worn = Body.GetComponent<SidAvatarBody>();
                if (worn && worn.Restyle(modelId)) return true;
            }
            var pl = SidPlayer.I; var controller = pl ? pl.PlayerController : null;
            SidCharacter next = SidCharacterCatalog.Spawn(modelId, spot, controller, out var why);
            if (!next && pl && pl.heroes != null)
            {
                // a look built into the Player root (Alex): a plain copy of it, as online avatars use
                foreach (var h in pl.heroes) if (h && h.castId == modelId)
                {
                    var holder = new GameObject("Stage staging"); holder.SetActive(false);
                    var go = Instantiate(h.gameObject, holder.transform, false);
                    SidCharacterCatalog.Strip(go);
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { r.enabled = true; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; }
                    next = go.GetComponent<SidCharacter>();
                    if (next) { next.castId = modelId; next.npc = false; next.lookTarget = null; next.lookWeight = 0; if (next.animator) { next.animator.applyRootMotion = false; if (controller) next.animator.runtimeAnimatorController = controller; } go.SetActive(false); go.transform.SetParent(spot, false); }
                    Destroy(holder);
                }
            }
            if (!next) { LastError = why ?? ("'" + modelId + "' cannot be shown"); return false; }
            if (Body) { Body.gameObject.SetActive(false); Destroy(Body.gameObject); }
            Body = next;
            var t = next.transform; t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one;
            SetLayer(t, Layer);
            if (next.animator) { next.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; next.animator.updateMode = AnimatorUpdateMode.UnscaledTime; }
            foreach (var skin in next.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.updateWhenOffscreen = true;
            next.gameObject.SetActive(true);
            next.Move(0); next.SetGrounded(true);
            return true;
        }
        static void SetLayer(Transform t, int layer) { t.gameObject.layer = layer; for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer); }

        /// <summary>Hair and other parts added after Show (a restyle) must be on the stage's layer too.</summary>
        void LateUpdate() { if (Body && Body.transform.childCount > 0) SetLayer(Body.transform, Layer); }

        void OnPreCull()
        {
            if (borrowed) Restore();
            borrowed = true;
            fog = RenderSettings.fog; ambientMode = RenderSettings.ambientMode; ambient = RenderSettings.ambientLight;
            RenderSettings.fog = false; RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.56f, 0.54f, 0.52f);
            if (Time.unscaledTime - sunsAt > 2f) { suns = Light.GetLights(LightType.Directional, Layer); sunsAt = Time.unscaledTime; }
            dimmed.Clear();
            foreach (var l in suns) if (l && l != key && l != fill && l.enabled) { l.enabled = false; dimmed.Add(l); }
        }
        void OnPostRender() => Restore();
        void Restore()
        {
            foreach (var l in dimmed) if (l) l.enabled = true;
            dimmed.Clear();
            if (!borrowed) return;
            borrowed = false;
            RenderSettings.fog = fog; RenderSettings.ambientMode = ambientMode; RenderSettings.ambientLight = ambient;
        }
        bool borrowed;

        public void Dispose()
        {
            Restore();
            if (cam) cam.targetTexture = null;
            if (Texture) { Texture.Release(); Destroy(Texture); }
            if (transform.parent) Destroy(transform.parent.gameObject); else Destroy(gameObject);
        }
    }
}
