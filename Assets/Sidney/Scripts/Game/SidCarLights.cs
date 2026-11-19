using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>Headlights and rear lights of a drivable car (SidVehicle builds them; the player's car, friends' copies
    /// of it online, the car on its way to you after Call car).  The lamps sit on the model's own painted lamps,
    /// measured on roadtrip.fbx: two round headlights and two round tail lamps.  Each lamp has a glowing lens (lit
    /// over the painted glass) and a soft glow seen from in front of it (Sidney/LampHalo, only after dusk), and the
    /// car has one real spot light that lights the road ahead and a faint red light on the road behind.
    /// <para>What is lit comes from <see cref="SidVehicle.LightBits"/>: the machine that drives the car decides
    /// (auto headlights after dusk and in heavy rain, L to switch them, brake lights while slowing or standing with a
    /// driver) and the other machines in an online town follow its bits, so everyone sees the same lights.</para>
    /// <para>Cost: the lenses and glows are a handful of tiny renderers per car; the real lights go to the nearest
    /// few lit cars only (<see cref="RealLightCars"/>), the car we sit in first.</para></summary>
    public sealed class SidCarLights : MonoBehaviour
    {
        public const byte Head = 1, Brake = 2;
        public const string ContainerName = "Car lights";

        /// <summary>Where the lamps are on the road-trip car, in its model's space (x right, y up, z forward): the
        /// centre of the right-hand lens (mirrored for the left) and its radius.  Ray-cast on roadtrip.fbx
        /// (LocalToolData/CarLights/ray.py): the headlight glass bulges forward to z 1.628 at its centre, the
        /// tail lamps to z -1.513.</summary>
        public static readonly Vector3 RoadTripHead = new Vector3(0.58f, 0.767f, 1.628f), RoadTripTail = new Vector3(0.585f, 0.813f, -1.513f);
        public const float RoadTripHeadRadius = 0.115f, RoadTripTailRadius = 0.125f;
        /// <summary>Which way each right-hand lamp's glass faces (its area-weighted normal, LocalToolData/CarLights/normals.py):
        /// the headlights a touch out and up, the tail lamps wrap round the rear corners (17 degrees out, 13 up).</summary>
        public static readonly Vector3 RoadTripHeadNormal = new Vector3(0.087f, 0.108f, 0.99f), RoadTripTailNormal = new Vector3(0.254f, 0.22f, -0.942f);
        /// <summary>The glass domes back about 3 cm towards its rim: each lens is a flattened ellipsoid sunk this far
        /// behind the glass centre (and this deep) so it stands ~6 mm proud of the glass everywhere and its rim
        /// disappears into the painted bezel instead of sticking out past the body's rounded corners.</summary>
        const float HeadSink = 0.049f, HeadDepth = 0.11f, TailSink = 0.034f, TailDepth = 0.08f;

        public static readonly List<SidCarLights> All = new List<SidCarLights>();
        /// <summary>Cars whose real lights may be on at once (the quality setting's lamp budget decides).</summary>
        public static int RealLightCars => SidneyDayCycle.LightBudget <= 16 ? 2 : 4;

        public static readonly Color HeadColor = new Color(1f, 0.94f, 0.82f);
        // the camera renders without HDR and the night grade blooms anything near white: the lenses stay just under
        // full so the bloom softens them instead of doubling their size
        static readonly Color HeadLens = new Color(1f, 0.97f, 0.88f), HeadGlow = new Color(0.92f, 0.88f, 0.76f);
        static readonly Color TailLens = new Color(0.85f, 0.06f, 0.04f), TailGlow = new Color(0.95f, 0.05f, 0.03f);
        static readonly Color HaloHead = new Color(0.55f, 0.5f, 0.42f), HaloTail = new Color(0.6f, 0.06f, 0.03f);
        public const float BeamIntensity = 2.6f, BeamRange = 22f, BeamAngle = 76f, BeamPitch = 9f;

        public SidVehicle Vehicle { get; private set; }
        /// <summary>The lamp glass (right, left) and the model space they were measured in.</summary>
        public Transform[] HeadLenses { get; private set; }
        public Transform[] TailLenses { get; private set; }
        public Transform ModelSpace { get; private set; }
        public bool RoadTrip { get; private set; }
        public Light Beam { get; private set; }
        public Light RearGlow { get; private set; }
        /// <summary>0..1 as the lamps ease on and off (about a tenth of a second).</summary>
        public float HeadLevel => head;
        public float TailLevel => tail;
        public bool BrakeOn => brakeShown;
        public bool RealLights => realAllowed;

        float head, tail; bool brakeShown, realAllowed;
        Renderer[] headRenderers, tailRenderers, headHalos, tailHalos;
        MaterialPropertyBlock block;
        static Material lensMat, headHaloMat, tailHaloMat; static Mesh lensMesh, quadMesh; static bool loaded;
        static readonly int ColorId = Shader.PropertyToID("_Color"), EmissionId = Shader.PropertyToID("_EmissionColor"), NightId = Shader.PropertyToID("_SidneyNight");
        static float rankAt; static int rankFrame = -1;
        static readonly List<SidCarLights> ranked = new List<SidCarLights>();

        /// <summary>A copy of a car (SidNetCars) carries the original's lamps: drop them before the copy measures itself.</summary>
        public static void Strip(Transform car)
        {
            var old = car.Find(ContainerName);
            if (old) { old.SetParent(null, false); DestroyImmediate(old.gameObject); }
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            lensMat = Resources.Load<Material>("Fx/M_CarLamp");
            lensMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            quadMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var halo = Resources.Load<Material>("Fx/M_LampHalo");
            if (halo && halo.shader && halo.shader.isSupported)
            {
                headHaloMat = new Material(halo) { name = "Car headlight glow" };
                headHaloMat.SetColor(ColorId, HaloHead); headHaloMat.SetFloat("_Size", 0.5f); headHaloMat.SetFloat("_Near", 2.5f); headHaloMat.SetFloat("_Grow", 0.012f);
                tailHaloMat = new Material(halo) { name = "Car tail lamp glow" };
                tailHaloMat.SetColor(ColorId, HaloTail); tailHaloMat.SetFloat("_Size", 0.42f); tailHaloMat.SetFloat("_Near", 2.5f); tailHaloMat.SetFloat("_Grow", 0.01f);
            }
        }

        /// <summary>Build the lamps for <paramref name="v"/> (its Awake, after it measured itself).</summary>
        public void Build(SidVehicle v)
        {
            Vehicle = v;
            Load();
            Strip(transform);
            block ??= new MaterialPropertyBlock();
            var root = new GameObject(ContainerName).transform;
            root.SetParent(transform, false);
            root.gameObject.layer = 2;

            // the model's own space: the road-trip car's import root, or the car itself for anything else
            var body = Find(transform, "roadtrip_OriginalMesh");
            RoadTrip = body;
            ModelSpace = body && body.parent ? body.parent : transform;
            Vector3 headAt, tailAt, headN = Vector3.forward, tailN = Vector3.back; float headR, tailR;
            if (RoadTrip) { headAt = RoadTripHead; tailAt = RoadTripTail; headR = RoadTripHeadRadius; tailR = RoadTripTailRadius; headN = RoadTripHeadNormal; tailN = RoadTripTailNormal; }
            else
            {
                // another model: lamps from its measured bounds (a third of the way in from each side, at bumper height)
                var b = SidVehiclePlacement.Measure(transform);
                float y = b.min.y + Mathf.Min(0.75f, b.size.y * 0.4f);
                headAt = new Vector3(b.size.x * 0.32f, y, b.max.z - 0.02f); tailAt = new Vector3(b.size.x * 0.32f, y + 0.05f, b.min.z + 0.02f);
                headR = tailR = 0.11f;
            }

            HeadLenses = new Transform[2]; TailLenses = new Transform[2];
            headRenderers = new Renderer[2]; tailRenderers = new Renderer[2]; headHalos = new Renderer[2]; tailHalos = new Renderer[2];
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? 1 : -1;
                var hp = Local(new Vector3(headAt.x * side, headAt.y, headAt.z));
                var tp = Local(new Vector3(tailAt.x * side, tailAt.y, tailAt.z));
                var hn = LocalDir(new Vector3(headN.x * side, headN.y, headN.z)); var tn = LocalDir(new Vector3(tailN.x * side, tailN.y, tailN.z));
                HeadLenses[i] = Lens(root, (i == 0 ? "Headlight R" : "Headlight L"), hp, Quaternion.LookRotation(hn), headR, HeadSink, HeadDepth, out headRenderers[i]);
                TailLenses[i] = Lens(root, (i == 0 ? "Tail lamp R" : "Tail lamp L"), tp, Quaternion.LookRotation(tn), tailR, TailSink, TailDepth, out tailRenderers[i]);
                headHalos[i] = Halo(HeadLenses[i], headHaloMat);
                tailHalos[i] = Halo(TailLenses[i], tailHaloMat);
            }

            // the beam: one spot between the headlights, tipped down onto the road
            var mid = (HeadLenses[0].localPosition + HeadLenses[1].localPosition) * 0.5f;
            var beam = new GameObject("Headlight beam");
            beam.layer = 2; beam.transform.SetParent(root, false);
            beam.transform.localPosition = mid + new Vector3(0, -0.02f, 0.14f);
            beam.transform.localRotation = Quaternion.Euler(BeamPitch, 0, 0);
            Beam = beam.AddComponent<Light>();
            Beam.type = LightType.Spot; Beam.color = HeadColor; Beam.range = BeamRange; Beam.spotAngle = BeamAngle; Beam.innerSpotAngle = BeamAngle * 0.55f;
            Beam.intensity = 0; Beam.shadows = LightShadows.None; Beam.renderMode = LightRenderMode.ForcePixel; Beam.enabled = false;
            // a faint red wash on the road behind (night only)
            var tmid = (TailLenses[0].localPosition + TailLenses[1].localPosition) * 0.5f;
            var rear = new GameObject("Tail lamp glow");
            rear.layer = 2; rear.transform.SetParent(root, false);
            rear.transform.localPosition = tmid + new Vector3(0, -0.25f, -0.55f);
            RearGlow = rear.AddComponent<Light>();
            RearGlow.type = LightType.Point; RearGlow.color = new Color(1f, 0.16f, 0.1f); RearGlow.range = 3.6f;
            RearGlow.intensity = 0; RearGlow.shadows = LightShadows.None; RearGlow.enabled = false;
            head = tail = 0; brakeShown = false; realAllowed = false;
            Show(0, 0, false, 0);
        }

        Vector3 Local(Vector3 model) => transform.InverseTransformPoint(ModelSpace.TransformPoint(model));
        Vector3 LocalDir(Vector3 model) => transform.InverseTransformDirection(ModelSpace.TransformDirection(model)).normalized;

        /// <summary>The centre of a lamp's glass on the model (the lens itself is sunk behind it).</summary>
        public static Vector3 Glass(Transform lens) { var g = lens ? lens.Find("Glass") : null; return g ? g.position : lens ? lens.position : Vector3.zero; }

        static Transform Find(Transform t, string n) { if (t.name == n) return t; foreach (Transform c in t) { var r = Find(c, n); if (r) return r; } return null; }

        Transform Lens(Transform root, string name, Vector3 local, Quaternion rot, float radius, float sink, float depth, out Renderer renderer)
        {
            var go = new GameObject(name);
            go.layer = 2; go.transform.SetParent(root, false);
            // a flattened dome laid over the painted glass, a few millimetres proud of it, facing the way the glass does
            go.transform.localPosition = local - rot * new Vector3(0, 0, sink);
            go.transform.localRotation = rot;
            // sized from the sphere mesh's own bounds (the built-in "Sphere.fbx" is not the half-metre primitive)
            var size = lensMesh ? lensMesh.bounds.size : Vector3.one;
            go.transform.localScale = new Vector3(radius * 2f / Mathf.Max(size.x, .001f), radius * 2f / Mathf.Max(size.y, .001f), depth / Mathf.Max(size.z, .001f));
            var glass = new GameObject("Glass").transform;
            glass.gameObject.layer = 2; glass.SetParent(go.transform, false); glass.localPosition = new Vector3(0, 0, sink / go.transform.localScale.z);
            go.AddComponent<MeshFilter>().sharedMesh = lensMesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = lensMat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.enabled = false;
            renderer = r;
            return go.transform;
        }

        static Renderer Halo(Transform lens, Material mat)
        {
            if (!mat || !quadMesh) return null;
            var go = new GameObject("Glow");
            var glass = lens.Find("Glass");
            go.layer = 2; go.transform.SetParent(glass ? glass : lens, false);
            // only the culling bounds: the shader sizes and faces the quad (undo the lens's flattening)
            var s = lens.localScale; go.transform.localScale = new Vector3(3f / Mathf.Max(s.x, .01f), 3f / Mathf.Max(s.y, .01f), 3f / Mathf.Max(s.z, .01f));
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.enabled = false;
            return r;
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable()
        {
            All.Remove(this);
            if (Beam) Beam.enabled = false;
            if (RearGlow) RearGlow.enabled = false;
        }

        void LateUpdate()
        {
            if (!Vehicle || HeadLenses == null) return;
            Rank();
            byte bits = Vehicle.LightBits;
            bool headOn = (bits & Head) != 0, brakeOn = (bits & Brake) != 0;
            float dt = Time.deltaTime, k = dt * 9f;
            head = Mathf.MoveTowards(head, headOn ? 1 : 0, k);
            // tail lamps: dim with the headlights, bright while braking
            float tailTarget = brakeOn ? 1f : headOn ? 0.42f : 0f;
            tail = Mathf.MoveTowards(tail, tailTarget, k);
            brakeShown = brakeOn;
            Show(head, tail, brakeOn, dt);
        }

        void Show(float h, float t, bool brake, float dt)
        {
            if (headRenderers == null) return;
            float night = SidneyDayCycle.LampGlow(Shader.GetGlobalFloat(NightId));
            var cam = Camera.main;
            Vector3 eye = cam ? cam.transform.position : transform.position;
            for (int i = 0; i < 2; i++)
            {
                Lamp(headRenderers[i], h, HeadLens, HeadGlow);
                Lamp(tailRenderers[i], t, TailLens, TailGlow * (brake ? 1f : 0.55f));
                Glow(headHalos[i], HeadLenses[i], h * night, HaloHead, eye);
                Glow(tailHalos[i], TailLenses[i], t * night * (brake ? 1f : 0.6f), HaloTail, eye);
            }
            bool real = realAllowed && isActiveAndEnabled;
            // by day the beam is a faint pool (it would wash the sunny road out); after dusk it is the full beam
            float beam = real ? h * BeamIntensity * Mathf.Lerp(0.25f, 1f, night) : 0;
            if (Beam.enabled != beam > 0.01f) Beam.enabled = beam > 0.01f;
            if (Beam.enabled) Beam.intensity = beam;
            // the red wash only shows after dark (by day it would only tint the bumper)
            float rear = real ? t * night * (brake ? 1.3f : 0.6f) : 0;
            if (RearGlow.enabled != rear > 0.01f) RearGlow.enabled = rear > 0.01f;
            if (RearGlow.enabled) RearGlow.intensity = rear;
        }

        void Lamp(Renderer r, float level, Color lens, Color glow)
        {
            bool on = level > 0.01f;
            if (r.enabled != on) r.enabled = on;
            if (!on) return;
            block.Clear();
            block.SetColor(ColorId, lens);
            block.SetColor(EmissionId, glow * Mathf.Lerp(0.35f, 1f, level) * level);
            r.SetPropertyBlock(block);
        }

        /// <summary>The soft glow shows only from in front of the lamp (it would light up a car seen side on or from
        /// behind) and only after dusk (the halo shader multiplies by the lamp glow).</summary>
        void Glow(Renderer r, Transform lens, float level, Color c, Vector3 eye)
        {
            if (!r) return;
            float facing = 0;
            if (level > 0.01f)
            {
                var to = eye - lens.position;
                float d = to.magnitude;
                if (d > 0.01f) facing = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.05f, 0.65f, Vector3.Dot(to / d, lens.forward)));
            }
            float k = level * facing;
            bool on = k > 0.01f;
            if (r.enabled != on) r.enabled = on;
            if (!on) return;
            block.Clear();
            block.SetColor(ColorId, c * k);
            r.SetPropertyBlock(block);
        }

        /// <summary>Twice a second, the nearest lit cars get the real lights: the car we sit in first.</summary>
        static void Rank()
        {
            if (rankFrame == Time.frameCount || Time.unscaledTime < rankAt) return;
            rankFrame = Time.frameCount; rankAt = Time.unscaledTime + 0.4f;
            var cam = Camera.main;
            var eye = cam ? cam.transform.position : Vector3.zero;
            ranked.Clear();
            foreach (var c in All) if (c && c.Vehicle && c.Vehicle.LightBits != 0) ranked.Add(c);
            ranked.Sort((a, b) => Score(a, eye).CompareTo(Score(b, eye)));
            int budget = RealLightCars;
            foreach (var c in All) if (c) c.realAllowed = false;
            for (int i = 0; i < ranked.Count && i < budget; i++)
                if (Score(ranked[i], eye) < 140f * 140f) ranked[i].realAllowed = true;
        }
        static float Score(SidCarLights c, Vector3 eye) => c.Vehicle == SidVehicle.Inside ? -1 : (c.transform.position - eye).sqrMagnitude;

        /// <summary>Audit: where a lens should sit in world space, from the model's lamp layout.</summary>
        public Vector3 ExpectedLens(bool headlight, int i)
        {
            Vector3 m = headlight ? RoadTripHead : RoadTripTail;
            if (i == 1) m.x = -m.x;
            return ModelSpace.TransformPoint(m);
        }
    }
}
