using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The tutorial's practice meadow (SidTutorial): a fenced lawn far from town and high above the sea, so
    /// nothing of the town or the water is within the camera's range while you are in it.  It is built from code when
    /// the tutorial starts and destroyed when it ends; nothing is saved.
    ///
    /// It runs south to north (local +z), one area per part of the tutorial:
    ///  - the start lawn (z 0): three balloons to look at, then three flower arches to walk through;
    ///  - the hedge (z 34): a green spot before it, and a log to hop over in its only gap;
    ///  - the village green (z 45-53): a neighbour, a bench, a mailbox and a flower box to use with E;
    ///  - the little stage (z 64): the emotes;
    ///  - the lane (z 75): a parked car, for driving.
    /// Local coordinates are metres from <see cref="Origin"/>, which carries no rotation.</summary>
    public sealed class SidTutorialWorld
    {
        public static readonly Vector3 Origin = new Vector3(-4000, 600, -4000);
        public const float HalfWidth = 15, BackZ = -11, FrontZ = 81, LogZ = 34;
        // where the player stands at the start of each area (local, on the lawn)
        public static readonly Vector3 StartSpot = new Vector3(0, 0.05f, 0), GateSpot = new Vector3(0, 0.05f, 29),
            GreenSpot = new Vector3(0, 0.05f, 38.5f), StageSpot = new Vector3(0, 0.05f, 59.5f), LaneSpot = new Vector3(0, 0.05f, 69.5f);
        public static readonly Vector3 GatePad = new Vector3(0, 0, 30), StageCentre = new Vector3(0, 0, 64);
        public static readonly Vector3[] ArchSpots = { new Vector3(-4.5f, 0, 7.5f), new Vector3(4, 0, 13.5f), new Vector3(-2.5f, 0, 20) };

        public GameObject Root { get; private set; }
        /// <summary>The log in the hedge's gap (point and click hops over it by itself: SidClickMove.HopOver).</summary>
        public Collider Log { get; private set; }
        public readonly List<Transform> Balloons = new List<Transform>();
        public readonly List<Transform> Arches = new List<Transform>();
        public SidCharacter Neighbour; public string NeighbourName = "Rosie";
        public SidInteractable NeighbourSpot, BenchSeat, Mailbox, FlowerBox, Car;
        public readonly List<Transform> Blooms = new List<Transform>();
        /// <summary>The floating "E" key caps over the things to use on the green, by interactable.</summary>
        public readonly Dictionary<SidInteractable, GameObject> KeyCaps = new Dictionary<SidInteractable, GameObject>();
        public Vector3 CarDoor { get; private set; }

        readonly List<Object> owned = new List<Object>();
        Material grass, lawnEdge, hedge, wood, darkWood, white, stone, bark, road, paint, sign;
        Material[] leaves, blooms;
        Material glow;

        public static Vector3 World(Vector3 local) => Origin + local;
        public static Vector3 Local(Vector3 world) => world - Origin;
        /// <summary>Is a world position inside the meadow's fence (with some room above for jumps)?</summary>
        public static bool Inside(Vector3 world)
        {
            var p = Local(world);
            return Mathf.Abs(p.x) < HalfWidth + 3 && p.z > BackZ - 3 && p.z < FrontZ + 3 && p.y > -8 && p.y < 40;
        }

        public static SidTutorialWorld Build()
        {
            var w = new SidTutorialWorld();
            w.Make();
            return w;
        }

        public void Destroy()
        {
            if (Root) { Root.SetActive(false); Object.Destroy(Root); }
            Root = null;
            foreach (var o in owned) if (o) Object.Destroy(o);
            owned.Clear();
        }

        void Make()
        {
            Root = new GameObject("Tutorial meadow");
            Root.transform.SetPositionAndRotation(Origin, Quaternion.identity);
            MakeMaterials();
            Ground();
            Fence();
            Scenery();
            MakeBalloons();
            MakeArches();
            Hedge();
            Green();
            MakeStage();
            Lane();
            Physics.SyncTransforms();
        }

        // ------------------------------------------------------------ materials
        static Shader litShader, markerShader;
        Material Lit(string name, Color c, float gloss = 0.12f)
        {
            if (!litShader) litShader = Shader.Find("Sidney/Lit") ?? Shader.Find("Standard");
            var m = new Material(litShader) { name = name, color = c };
            if (m.HasProperty("_CozyColor")) m.SetColor("_CozyColor", new Color(c.r, c.g, c.b, 0));
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_WetResponse")) m.SetFloat("_WetResponse", 0);
            owned.Add(m);
            return m;
        }
        Material Unlit(string name, Color c)
        {
            if (!markerShader) markerShader = Shader.Find("Sidney/Marker") ?? Shader.Find("Sprites/Default");
            var m = new Material(markerShader) { name = name, color = c };
            owned.Add(m);
            return m;
        }

        void MakeMaterials()
        {
            // soft, natural greens (Sidney/Lit lifts and saturates colours, so the base is darker than it reads on screen):
            // the mown lawn inside the fence a touch lighter than the meadow around it
            grass = Lit("M_TutGrass", SidUI.Hex("#4C8C42"));
            lawnEdge = Lit("M_TutGrassMown", SidUI.Hex("#589B48"));
            hedge = Lit("M_TutHedge", SidUI.Hex("#4E9A48"));
            wood = Lit("M_TutWood", SidUI.Hex("#C89A6A"));
            darkWood = Lit("M_TutWoodDark", SidUI.Hex("#8A5E3C"));
            bark = Lit("M_TutBark", SidUI.Hex("#8B6A4E"));
            white = Lit("M_TutPaint", SidUI.Hex("#FBF7EE"));
            stone = Lit("M_TutStone", SidUI.Hex("#CFC8BC"));
            road = Lit("M_TutAsphalt", SidUI.Hex("#6B6F75"), 0.2f);
            paint = Lit("M_TutMailbox", SidUI.Hex("#4BA3C3"), 0.3f);
            sign = Lit("M_TutSignBoard", SidUI.Hex("#FFF4DE"));
            leaves = new[] { Lit("M_TutLeafA", SidUI.Hex("#6DB65B")), Lit("M_TutLeafB", SidUI.Hex("#5AA25A")), Lit("M_TutLeafC", SidUI.Hex("#8CC665")) };
            blooms = new[] { Lit("M_TutBloomCoral", SidUI.Coral), Lit("M_TutBloomGold", SidUI.Gold), Lit("M_TutBloomLilac", SidUI.Lilac),
                Lit("M_TutBloomPink", SidUI.Hex("#F59AB0")), Lit("M_TutBloomWhite", SidUI.Hex("#FFFDF5")), Lit("M_TutBloomSky", SidUI.Hex("#8FD0F0")) };
            glow = HighlightMaterial();
        }

        /// <summary>The soft green "lot" glow players see on the house plots in town, for the spots to walk to.</summary>
        Material HighlightMaterial()
        {
            var src = Resources.Load<Material>("Fx/M_PlotHighlight");
            var m = src ? new Material(src) : Unlit("M_TutGlow", new Color(0.3f, 0.92f, 0.7f, 0.35f));
            if (src) { m.name = "M_TutPad"; owned.Add(m); }
            return m;
        }

        // ------------------------------------------------------------ meshes
        static readonly Dictionary<PrimitiveType, Mesh> prims = new Dictionary<PrimitiveType, Mesh>();
        /// <summary>A copy of a built-in primitive with white vertex colours (Sidney/Lit reads vertex colour as paint and AO).</summary>
        static Mesh Prim(PrimitiveType t)
        {
            if (prims.TryGetValue(t, out var m) && m) return m;
            var tmp = GameObject.CreatePrimitive(t);
            m = Object.Instantiate(tmp.GetComponent<MeshFilter>().sharedMesh);
            Object.DestroyImmediate(tmp);
            m.name = "Tutorial " + t;
            var colors = new Color[m.vertexCount];
            for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
            m.colors = colors;
            prims[t] = m;
            return m;
        }

        GameObject Part(PrimitiveType t, string name, Transform parent, Vector3 local, Vector3 scale, Material mat, bool collide, Quaternion? rot = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent ? parent : Root.transform, false);
            go.transform.localPosition = local; go.transform.localRotation = rot ?? Quaternion.identity; go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = Prim(t);
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            if (collide) { var b = Prim(t).bounds; var c = go.AddComponent<BoxCollider>(); c.center = b.center; c.size = b.size; }
            return go;
        }

        Transform Group(string name, Vector3 local, float yaw = 0, Transform parent = null)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent ? parent : Root.transform, false);
            g.localPosition = local; g.localRotation = Quaternion.Euler(0, yaw, 0);
            return g;
        }

        static Collider Wall(Transform parent, Vector3 centre, Vector3 size)
        {
            var go = new GameObject("Wall"); go.transform.SetParent(parent, false); go.transform.localPosition = centre;
            var c = go.AddComponent<BoxCollider>(); c.size = size;
            return c;
        }

        /// <summary>The "lot" pad: a square whose border glows, made the way SidHousing makes its plot surfaces
        /// (uv.x = metres inside the edge, uv2 = position / half-size).</summary>
        public GameObject Pad(string name, Vector3 local, float half)
        {
            var mesh = new Mesh { name = "Tutorial pad" };
            owned.Add(mesh);
            var v = new List<Vector3> { new Vector3(0, 0, 0) };
            var uv = new List<Vector2> { new Vector2(half, 0) };
            var uv2 = new List<Vector2> { Vector2.zero };
            var corners = new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) };
            foreach (var c in corners) { v.Add(new Vector3(c.x * half, 0, c.y * half)); uv.Add(Vector2.zero); uv2.Add(c); }
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetUVs(1, uv2);
            mesh.SetColors(Enumerable.Repeat(Color.white, v.Count).ToList());
            mesh.SetNormals(Enumerable.Repeat(Vector3.up, v.Count).ToList());
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3, 0, 3, 4, 0, 4, 1 }, 0);
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(Root.transform, false); go.transform.localPosition = local + Vector3.up * 0.03f;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = glow;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return go;
        }

        /// <summary>A "go here" marker: the glowing pad and a big arrow bobbing over it.</summary>
        public GameObject Beacon(string name, Vector3 local, float half = 1.4f)
        {
            var pad = Pad(name, local, half);
            var c = WorldCanvas(pad.transform, "Arrow", new Vector3(0, 2.0f, 0), new Vector2(160, 160), 0.0095f);
            var arrow = Resources.Load<Sprite>("UI/icon_arrow");
            var shadow = SidUI.Icon(c.transform, arrow ? arrow : SidUI.Circle, new Color(0.15f, 0.3f, 0.22f, 0.35f), 160);
            ((RectTransform)shadow.transform).At(new Vector2(0.5f, 0.5f), new Vector2(4, -6), new Vector2(160, 160));
            shadow.transform.localRotation = Quaternion.Euler(0, 0, 180);
            var icon = SidUI.Icon(c.transform, arrow ? arrow : SidUI.Circle, SidUI.Hex("#3FCB8E"), 160);
            ((RectTransform)icon.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(160, 160));
            icon.transform.localRotation = Quaternion.Euler(0, 0, 180);           // the arrow points down at the spot
            var bob = c.gameObject.AddComponent<SidTutorialBob>(); bob.billboard = true; bob.height = 0.25f; bob.speed = 2.4f;
            return pad;
        }

        // ------------------------------------------------------------ world-space UI (signs, key caps, arrows)
        public static Canvas WorldCanvas(Transform parent, string name, Vector3 local, Vector2 size, float scale)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local; go.transform.localScale = Vector3.one * scale;
            var c = go.AddComponent<Canvas>(); c.renderMode = RenderMode.WorldSpace;
            var scaler = go.AddComponent<CanvasScaler>(); scaler.dynamicPixelsPerUnit = 3;
            ((RectTransform)go.transform).sizeDelta = size;
            return c;
        }

        static Text WorldText(Transform parent, string text, int size, Font font, Color color, TextAnchor align)
        {
            var t = SidUI.Label(parent, text, size, font, color, align);
            t.fontSize = size;                       // signs keep their size whatever the text-size setting
            ((RectTransform)t.transform).Fill();
            return t;
        }

        /// <summary>A floating key cap ("E") over something you can use.</summary>
        public GameObject KeyCap(Transform parent, Vector3 local, string key = "E")
        {
            var c = WorldCanvas(parent, "Key cap " + key, local, new Vector2(120, 120), 0.0042f);
            var halo = SidUI.Icon(c.transform, SidUI.Circle, new Color(1, 1, 1, 0.55f), 150);
            ((RectTransform)halo.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150, 150));
            var cap = SidUI.Panel(c.transform, SidUI.Sage, SidUI.Round, "Cap");
            ((RectTransform)cap.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(104, 104));
            WorldText(cap.transform, key, 72, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter);
            var bob = c.gameObject.AddComponent<SidTutorialBob>(); bob.billboard = true; bob.height = 0.08f;
            return c.gameObject;
        }

        Transform Sign(string name, Vector3 local, float yaw, string title, string line)
        {
            var g = Group(name, local, yaw);
            Part(PrimitiveType.Cube, "Post L", g, new Vector3(-0.8f, 0.6f, 0), new Vector3(0.1f, 1.2f, 0.1f), darkWood, true);
            Part(PrimitiveType.Cube, "Post R", g, new Vector3(0.8f, 0.6f, 0), new Vector3(0.1f, 1.2f, 0.1f), darkWood, true);
            Part(PrimitiveType.Cube, "Board", g, new Vector3(0, 1.25f, 0), new Vector3(2.0f, 0.85f, 0.08f), wood, false);
            Part(PrimitiveType.Cube, "Face", g, new Vector3(0, 1.25f, -0.045f), new Vector3(1.86f, 0.72f, 0.01f), sign, false);
            // the canvas faces the reader (who looks along the sign's +z)
            var c = WorldCanvas(g, "Text", new Vector3(0, 1.25f, -0.055f), new Vector2(360, 140), 0.005f);
            var col = SidUI.VStack(c.transform, 2, 6, TextAnchor.MiddleCenter); col.Fill();
            var t1 = SidUI.Label(col, title, 38, SidUI.Heavy, SidUI.Hex("#3A9474"), TextAnchor.MiddleCenter); t1.fontSize = 38;
            var t2 = SidUI.Label(col, line, 22, SidUI.Hand, SidUI.Hex("#8A5A3C"), TextAnchor.MiddleCenter); t2.fontSize = 23;
            return g;
        }

        // ------------------------------------------------------------ the land
        void Ground()
        {
            // what you walk on (named Lawn: grass footsteps) ...
            var lawn = new GameObject("Lawn"); lawn.transform.SetParent(Root.transform, false);
            lawn.transform.localPosition = new Vector3(0, -0.5f, (BackZ + FrontZ) / 2);
            lawn.AddComponent<BoxCollider>().size = new Vector3(HalfWidth * 2 + 8, 1, FrontZ - BackZ + 8);
            // ... and the green to the horizon (a big plane, no collider)
            var field = Part(PrimitiveType.Plane, "Meadow", Root.transform, new Vector3(0, 0, 35), new Vector3(70, 1, 70), grass, false);
            field.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // a lighter mown lawn inside the fence, just above the field
            var mown = Part(PrimitiveType.Plane, "Mown lawn", Root.transform, new Vector3(0, 0.012f, 35), new Vector3(HalfWidth * 0.2f, 1, (FrontZ - BackZ) * 0.1f), lawnEdge, false);
            mown.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // soft hills all around, far off in the haze
            var rng = new System.Random(11);
            for (int i = 0; i < 14; i++)
            {
                float a = i / 14f * Mathf.PI * 2 + (float)rng.NextDouble() * 0.3f, d = 170 + (float)rng.NextDouble() * 90;
                var p = new Vector3(Mathf.Sin(a) * d, -10, 35 + Mathf.Cos(a) * d);
                float s = 70 + (float)rng.NextDouble() * 60;
                var hill = Part(PrimitiveType.Sphere, "Hill", Root.transform, p, new Vector3(s, 22 + (float)rng.NextDouble() * 22, s), leaves[i % leaves.Length], false);
                hill.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        void Fence()
        {
            var g = Group("Fence", Vector3.zero);
            void Run(Vector3 a, Vector3 b)
            {
                var d = b - a; int n = Mathf.Max(1, Mathf.RoundToInt(d.magnitude / 2.2f));
                for (int i = 0; i <= n; i++) Part(PrimitiveType.Cube, "Post", g, Vector3.Lerp(a, b, i / (float)n) + Vector3.up * 0.4f, new Vector3(0.1f, 0.8f, 0.1f), white, false);
                var rot = Quaternion.LookRotation(d.normalized);
                foreach (float h in new[] { 0.32f, 0.62f })
                    Part(PrimitiveType.Cube, "Rail", g, (a + b) / 2 + Vector3.up * h, new Vector3(0.05f, 0.07f, d.magnitude), white, false, rot);
            }
            Vector3 bl = new Vector3(-HalfWidth, 0, BackZ), br = new Vector3(HalfWidth, 0, BackZ), fl = new Vector3(-HalfWidth, 0, FrontZ), fr = new Vector3(HalfWidth, 0, FrontZ);
            Run(bl, br); Run(br, fr); Run(fr, fl); Run(fl, bl);
            // invisible walls a little taller than a jump
            float len = FrontZ - BackZ, mid = (FrontZ + BackZ) / 2;
            Wall(g, new Vector3(-HalfWidth, 1.5f, mid), new Vector3(0.4f, 3, len + 1));
            Wall(g, new Vector3(HalfWidth, 1.5f, mid), new Vector3(0.4f, 3, len + 1));
            Wall(g, new Vector3(0, 1.5f, BackZ), new Vector3(HalfWidth * 2 + 1, 3, 0.4f));
            Wall(g, new Vector3(0, 1.5f, FrontZ), new Vector3(HalfWidth * 2 + 1, 3, 0.4f));
        }

        void Tree(Transform parent, Vector3 local, float size, System.Random rng)
        {
            var t = Group("Tree", local, (float)rng.NextDouble() * 360, parent);
            Part(PrimitiveType.Cylinder, "Trunk", t, new Vector3(0, 1.1f * size, 0), new Vector3(0.38f, 1.1f, 0.38f) * size, bark, false);
            int crowns = 2 + rng.Next(2);
            for (int i = 0; i < crowns; i++)
            {
                float s = (2.4f + (float)rng.NextDouble() * 1.2f) * size;
                var off = new Vector3(((float)rng.NextDouble() - 0.5f) * 1.2f, 2.6f + i * 0.9f, ((float)rng.NextDouble() - 0.5f) * 1.2f) * size;
                Part(PrimitiveType.Sphere, "Crown", t, off, Vector3.one * s, leaves[rng.Next(leaves.Length)], false);
            }
        }

        void Flower(Transform parent, Vector3 local, Material bloom, float size = 1)
        {
            Part(PrimitiveType.Cylinder, "Stem", parent, local + new Vector3(0, 0.14f * size, 0), new Vector3(0.03f, 0.14f, 0.03f) * size, leaves[1], false);
            Part(PrimitiveType.Sphere, "Bloom", parent, local + new Vector3(0, 0.3f * size, 0), Vector3.one * 0.17f * size, bloom, false);
        }

        void Scenery()
        {
            var g = Group("Scenery", Vector3.zero);
            var rng = new System.Random(7);
            // trees just outside the fence, and a second row further out
            for (float z = BackZ - 6; z <= FrontZ + 6; z += 7.5f)
                foreach (int side in new[] { -1, 1 })
                {
                    Tree(g, new Vector3(side * (HalfWidth + 4 + (float)rng.NextDouble() * 3), 0, z + (float)rng.NextDouble() * 3), 0.9f + (float)rng.NextDouble() * 0.4f, rng);
                    if (rng.NextDouble() < 0.7) Tree(g, new Vector3(side * (HalfWidth + 13 + (float)rng.NextDouble() * 8), 0, z + (float)rng.NextDouble() * 5), 1.1f + (float)rng.NextDouble() * 0.5f, rng);
                }
            for (float x = -HalfWidth - 6; x <= HalfWidth + 6; x += 7f)
            {
                Tree(g, new Vector3(x + (float)rng.NextDouble() * 2, 0, BackZ - 5 - (float)rng.NextDouble() * 3), 1f + (float)rng.NextDouble() * 0.4f, rng);
                Tree(g, new Vector3(x + (float)rng.NextDouble() * 2, 0, FrontZ + 5 + (float)rng.NextDouble() * 3), 1f + (float)rng.NextDouble() * 0.4f, rng);
            }
            // flowers along the inside of the fence
            for (float z = BackZ + 1; z < FrontZ - 1; z += 1.1f)
                foreach (int side in new[] { -1, 1 })
                    if (rng.NextDouble() < 0.75) Flower(g, new Vector3(side * (HalfWidth - 0.6f - (float)rng.NextDouble() * 0.6f), 0, z), blooms[rng.Next(blooms.Length)], 0.9f + (float)rng.NextDouble() * 0.4f);
            for (float x = -HalfWidth + 1; x < HalfWidth - 1; x += 1.1f)
                if (rng.NextDouble() < 0.75) Flower(g, new Vector3(x, 0, BackZ + 0.7f + (float)rng.NextDouble() * 0.5f), blooms[rng.Next(blooms.Length)], 0.9f + (float)rng.NextDouble() * 0.4f);
            // round bushes here and there
            foreach (var p in new[] { new Vector3(-12, 0, -6), new Vector3(12.5f, 0, 3), new Vector3(-12.5f, 0, 24), new Vector3(12, 0, 40), new Vector3(-12, 0, 62), new Vector3(12.5f, 0, 60) })
                Part(PrimitiveType.Sphere, "Bush", g, p + Vector3.up * 0.45f, new Vector3(1.8f, 1.1f, 1.6f), hedge, true);
            // stepping stones from the arches to the hedge, and from the hedge up the green to the stage
            for (float z = 23; z <= 28.5f; z += 1.25f) Stone(g, new Vector3(Mathf.Sin(z) * 0.25f, 0, z));
            for (float z = 36.5f; z <= 60.5f; z += 1.25f) Stone(g, new Vector3(Mathf.Sin(z * 1.3f) * 0.25f, 0, z));
            // (a sign's face is its -z side: these turn it towards where you'll be standing)
            Sign("Welcome sign", new Vector3(2.6f, 0, 4.2f), 32, "Practice Meadow", "Take your time · there's no rush");
            Sign("Gate sign", new Vector3(-3.6f, 0, 31.5f), -16, "Hop over the log!", "Space to jump");
        }

        void Stone(Transform parent, Vector3 local)
            => Part(PrimitiveType.Cylinder, "Stepping stone", parent, local + Vector3.up * 0.02f, new Vector3(0.85f, 0.025f, 0.7f), stone, false, Quaternion.Euler(0, local.z * 37, 0));

        // ------------------------------------------------------------ step 1: balloons
        void MakeBalloons()
        {
            var spots = new[] { new Vector3(-7.5f, 2.6f, 2.5f), new Vector3(1, 3.0f, -7.5f), new Vector3(7.5f, 2.6f, 2.5f) };
            // plain red, yellow and blue: the guide card names them by colour (left, behind, right of the start)
            var colors = new[] { Lit("M_TutBalloonRed", SidUI.Hex("#E8545A"), 0.5f), Lit("M_TutBalloonYellow", SidUI.Hex("#F5C531"), 0.5f), Lit("M_TutBalloonBlue", SidUI.Hex("#3E9BE0"), 0.5f) };
            for (int i = 0; i < spots.Length; i++)
            {
                var b = Group("Balloon " + (i + 1), spots[i]);
                Part(PrimitiveType.Sphere, "Balloon", b, Vector3.zero, new Vector3(0.95f, 1.1f, 0.95f), colors[i], false);
                Part(PrimitiveType.Sphere, "Shine", b, new Vector3(-0.2f, 0.25f, -0.32f), Vector3.one * 0.18f, white, false);
                Part(PrimitiveType.Cube, "Knot", b, new Vector3(0, -0.58f, 0), new Vector3(0.12f, 0.1f, 0.12f), colors[i], false);
                Part(PrimitiveType.Cylinder, "String", b, new Vector3(0, -1.25f, 0), new Vector3(0.012f, 0.65f, 0.012f), white, false);
                var bob = b.gameObject.AddComponent<SidTutorialBob>(); bob.height = 0.18f; bob.speed = 1.1f;
                Balloons.Add(b);
            }
        }

        // ------------------------------------------------------------ step 3: flower arches
        void MakeArches()
        {
            for (int i = 0; i < ArchSpots.Length; i++)
            {
                var a = Group("Arch " + (i + 1), ArchSpots[i]);
                foreach (int side in new[] { -1, 1 })
                    Part(PrimitiveType.Cylinder, "Post", a, new Vector3(side * 1.05f, 1.15f, 0), new Vector3(0.14f, 1.15f, 0.14f), white, true);
                Part(PrimitiveType.Cube, "Top", a, new Vector3(0, 2.36f, 0), new Vector3(2.4f, 0.14f, 0.24f), white, false);
                for (int k = 0; k < 9; k++)
                {
                    float x = -1.05f + k * 2.1f / 8;
                    Part(PrimitiveType.Sphere, "Rose", a, new Vector3(x, 2.47f + (k % 2) * 0.06f, (k % 3 - 1) * 0.08f), Vector3.one * 0.2f, blooms[(k + i) % 4], false);
                    if (k % 2 == 0) Part(PrimitiveType.Sphere, "Leaf", a, new Vector3(x + 0.1f, 2.4f, 0.1f), Vector3.one * 0.18f, leaves[k % 3], false);
                }
                // the arch's number, on a little round plaque on top
                var c = WorldCanvas(a, "Number", new Vector3(0, 2.95f, 0), new Vector2(100, 100), 0.006f);
                var disc = SidUI.Icon(c.transform, SidUI.Circle, SidUI.Cream, 100); ((RectTransform)disc.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(100, 100));
                WorldText(disc.transform, (i + 1).ToString(), 64, SidUI.Heavy, SidUI.SageDark, TextAnchor.MiddleCenter);
                c.gameObject.AddComponent<SidTutorialBob>().billboard = true;
                Arches.Add(a);
            }
        }

        // ------------------------------------------------------------ steps 4-5: the hedge and the log
        void Hedge()
        {
            var g = Group("Hedge", new Vector3(0, 0, LogZ));
            float gap = 2.2f, run = HalfWidth - gap;
            foreach (int side in new[] { -1, 1 })
            {
                Part(PrimitiveType.Cube, "Hedge", g, new Vector3(side * (gap + run / 2), 0.65f, 0), new Vector3(run, 1.3f, 1.0f), hedge, true);
                for (float x = gap + 0.5f; x < HalfWidth; x += 1.1f)
                    Part(PrimitiveType.Sphere, "Hedge top", g, new Vector3(side * x, 1.3f, 0), new Vector3(1.2f, 0.55f, 1.05f), hedge, false);
                Part(PrimitiveType.Cube, "Gate post", g, new Vector3(side * (gap - 0.1f), 0.75f, 0), new Vector3(0.2f, 1.5f, 0.2f), white, true);
            }
            // the log: a box collider just too tall to step over (the player steps up 0.35 m), easy to jump (about 0.85 m)
            var log = Part(PrimitiveType.Cylinder, "Log", g, new Vector3(0, 0.25f, 0), new Vector3(0.5f, gap, 0.5f), bark, false, Quaternion.Euler(0, 0, 90));
            var col = new GameObject("Log collider"); col.transform.SetParent(g, false); col.transform.localPosition = new Vector3(0, 0.23f, 0);
            var box = col.AddComponent<BoxCollider>(); box.size = new Vector3(gap * 2, 0.46f, 0.5f);
            Log = box;
            foreach (int side in new[] { -1, 1 })
                Part(PrimitiveType.Cylinder, "Log end", g, new Vector3(side * (gap + 0.002f), 0.25f, 0), new Vector3(0.42f, 0.01f, 0.42f), wood, false, Quaternion.Euler(0, 0, 90));
            log.name = "Log";
        }

        // ------------------------------------------------------------ step 6: the village green
        void Green()
        {
            var g = Group("Village green", Vector3.zero);
            MakeNeighbour(g, new Vector3(-6, 0, 45), 90);
            MakeBench(g, new Vector3(6.3f, 0, 45), -90);
            MakeMailbox(g, new Vector3(-6, 0, 53), 90);
            MakeFlowerBox(g, new Vector3(6.2f, 0, 53), -90);
        }

        SidInteractable Use(Transform parent, string id, string label, string verb, Vector3 local, float radius = 2.0f)
        {
            var go = new GameObject("Use " + id); go.transform.SetParent(parent, false); go.transform.localPosition = local;
            var it = go.AddComponent<SidInteractable>();
            it.kind = SidKind.Tutorial; it.id = id; it.label = label; it.verb = verb; it.radius = radius;
            return it;
        }

        void MakeNeighbour(Transform parent, Vector3 local, float yaw)
        {
            var spot = Group("Neighbour", local, yaw, parent);
            var pl = SidPlayer.I;
            var mine = pl ? pl.ModelId : "";
            var pick = SidCharacterCatalog.Wearable.Where(e => e != null && !string.IsNullOrEmpty(e.resource) && e.id != mine)
                .OrderBy(e => e.group == SidCharacterCatalog.Neighbours ? 0 : e.group == SidCharacterCatalog.Townsfolk ? 1 : 2).ThenBy(e => e.id).FirstOrDefault();
            if (pick != null)
            {
                var body = SidCharacterCatalog.Spawn(pick.id, spot, pl ? pl.PlayerController : null, out var error);
                if (body)
                {
                    body.gameObject.SetActive(true);
                    body.Move(0); body.SetGrounded(true);
                    Neighbour = body;
                    if (!string.IsNullOrEmpty(pick.displayName)) NeighbourName = pick.displayName;
                }
                else Debug.LogWarning("tutorial: no neighbour (" + error + ")");
            }
            if (!Neighbour)
            {
                // no characters in this build: a friendly scarecrow stands in
                Part(PrimitiveType.Cylinder, "Pole", spot, new Vector3(0, 0.8f, 0), new Vector3(0.12f, 0.8f, 0.12f), darkWood, true);
                Part(PrimitiveType.Cube, "Arms", spot, new Vector3(0, 1.25f, 0), new Vector3(1.3f, 0.1f, 0.1f), darkWood, false);
                Part(PrimitiveType.Sphere, "Head", spot, new Vector3(0, 1.75f, 0), Vector3.one * 0.45f, sign, false);
                Part(PrimitiveType.Cylinder, "Hat", spot, new Vector3(0, 2.02f, 0), new Vector3(0.6f, 0.04f, 0.6f), blooms[1], false);
                NeighbourName = "Mr Scarecrow";
            }
            else
            {
                var cc = new GameObject("Body"); cc.transform.SetParent(spot, false); cc.transform.localPosition = new Vector3(0, 0.85f, 0);
                var cap = cc.AddComponent<CapsuleCollider>(); cap.height = 1.6f; cap.radius = 0.3f;
            }
            NeighbourSpot = Use(spot, "neighbour", NeighbourName, "Talk to", new Vector3(0, 1.0f, 0.7f), 2.2f);
            KeyCaps[NeighbourSpot] = KeyCap(spot, new Vector3(0, 2.25f, 0));
        }

        void MakeBench(Transform parent, Vector3 local, float yaw)
        {
            var spot = Group("Bench", local, yaw, parent);
            var prefab = SidHome.I ? SidHome.I.Prefab("furn_garden_bench") : null;
            bool made = false;
            if (prefab)
            {
                // the garden bench from the furniture catalogue, without its scripts (they belong to a home)
                var holder = new GameObject("staging"); holder.SetActive(false); holder.transform.SetParent(spot, false);
                var go = Object.Instantiate(prefab, holder.transform, false);
                foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true)) if (c) Object.DestroyImmediate(c);
                foreach (var c in go.GetComponentsInChildren<Component>(true))
                    if (c is Rigidbody || c is UnityEngine.AI.NavMeshObstacle || c is AudioSource) Object.DestroyImmediate(c);
                go.transform.SetParent(spot, false); go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
                Object.Destroy(holder);
                go.SetActive(true);
                made = go.GetComponentsInChildren<Renderer>().Length > 0;
                if (made && go.GetComponentsInChildren<Collider>().Length == 0)
                {
                    var box = go.AddComponent<BoxCollider>(); box.center = new Vector3(0, 0.25f, 0); box.size = new Vector3(1.4f, 0.5f, 0.5f);
                }
                if (!made) Object.Destroy(go);
            }
            if (!made)
            {
                Part(PrimitiveType.Cube, "Seat", spot, new Vector3(0, 0.45f, 0), new Vector3(1.6f, 0.08f, 0.5f), wood, true);
                Part(PrimitiveType.Cube, "Back", spot, new Vector3(0, 0.8f, -0.24f), new Vector3(1.6f, 0.45f, 0.06f), wood, false);
                foreach (int side in new[] { -1, 1 })
                    Part(PrimitiveType.Cube, "Leg", spot, new Vector3(side * 0.7f, 0.22f, 0), new Vector3(0.08f, 0.44f, 0.45f), darkWood, false);
            }
            // a seat as the homes make them (SidHome.Functional): the spot in front, the seat point on the floor
            var it = Use(spot, "bench", "Bench", "Sit", new Vector3(0, 0, 0.35f), 1.6f);
            it.kind = SidKind.Seat;
            var sp = new GameObject("SeatPoint").transform; sp.SetParent(spot, false); sp.localPosition = new Vector3(0, 0, 0.05f); sp.localRotation = Quaternion.identity;
            it.seat = sp; it.seatTop = 0.47f;
            SidSeats.Fit(it);
            BenchSeat = it;
            KeyCaps[it] = KeyCap(spot, new Vector3(0, 1.55f, 0));
        }

        void MakeMailbox(Transform parent, Vector3 local, float yaw)
        {
            var spot = Group("Mailbox", local, yaw, parent);
            Part(PrimitiveType.Cube, "Post", spot, new Vector3(0, 0.55f, 0), new Vector3(0.12f, 1.1f, 0.12f), darkWood, true);
            Part(PrimitiveType.Cube, "Box", spot, new Vector3(0, 1.22f, 0.05f), new Vector3(0.42f, 0.34f, 0.62f), paint, true);
            Part(PrimitiveType.Cylinder, "Roof", spot, new Vector3(0, 1.39f, 0.05f), new Vector3(0.42f, 0.31f, 0.42f), paint, false, Quaternion.Euler(90, 0, 0));
            Part(PrimitiveType.Cube, "Door", spot, new Vector3(0, 1.22f, 0.365f), new Vector3(0.36f, 0.3f, 0.02f), white, false);
            Part(PrimitiveType.Cube, "Flag pole", spot, new Vector3(0.23f, 1.3f, 0.12f), new Vector3(0.03f, 0.3f, 0.03f), darkWood, false);
            Part(PrimitiveType.Cube, "Flag", spot, new Vector3(0.23f, 1.42f, 0.2f), new Vector3(0.02f, 0.12f, 0.16f), blooms[0], false);
            foreach (var p in new[] { new Vector3(-0.5f, 0, 0.2f), new Vector3(0.45f, 0, -0.3f), new Vector3(-0.3f, 0, -0.45f) })
                Flower(spot, p, blooms[Random.Range(0, blooms.Length)]);
            Mailbox = Use(spot, "mailbox", "Mailbox", "Open", new Vector3(0, 1.0f, 0.75f), 1.9f);
            KeyCaps[Mailbox] = KeyCap(spot, new Vector3(0, 2.0f, 0));
        }

        void MakeFlowerBox(Transform parent, Vector3 local, float yaw)
        {
            var spot = Group("Flower box", local, yaw, parent);
            Part(PrimitiveType.Cube, "Box", spot, new Vector3(0, 0.22f, 0), new Vector3(1.8f, 0.44f, 0.7f), wood, true);
            Part(PrimitiveType.Cube, "Soil", spot, new Vector3(0, 0.44f, 0), new Vector3(1.66f, 0.02f, 0.56f), darkWood, false);
            for (int i = 0; i < 7; i++)
            {
                var f = Group("Sweet pea", new Vector3(-0.7f + i * 0.233f, 0.44f, (i % 2 == 0 ? -0.1f : 0.12f)), 0, spot);
                Flower(f, Vector3.zero, blooms[(i + 2) % blooms.Length], 1.2f);
                f.localScale = Vector3.one * 0.45f;           // drooping until they're watered (SidTutorial grows them)
                Blooms.Add(f);
            }
            // a watering can at the foot of the box
            var can = Group("Watering can", new Vector3(0.75f, 0, 0.6f), 30, spot);
            Part(PrimitiveType.Cylinder, "Can", can, new Vector3(0, 0.16f, 0), new Vector3(0.26f, 0.16f, 0.26f), blooms[5], false);
            Part(PrimitiveType.Cylinder, "Spout", can, new Vector3(0.2f, 0.22f, 0), new Vector3(0.04f, 0.14f, 0.04f), blooms[5], false, Quaternion.Euler(0, 0, -55));
            FlowerBox = Use(spot, "flowers", "Flower box", "Water", new Vector3(0, 0.9f, 0.7f), 1.9f);
            KeyCaps[FlowerBox] = KeyCap(spot, new Vector3(0, 1.6f, 0));
        }

        // ------------------------------------------------------------ step 9: the little stage
        void MakeStage()
        {
            var g = Group("Stage", StageCentre);
            var deck = Part(PrimitiveType.Cylinder, "Deck", g, new Vector3(0, 0.07f, 0), new Vector3(5.4f, 0.07f, 5.4f), wood, false);
            var mc = deck.AddComponent<MeshCollider>(); mc.sharedMesh = Prim(PrimitiveType.Cylinder);
            Part(PrimitiveType.Cylinder, "Rim", g, new Vector3(0, 0.035f, 0), new Vector3(5.6f, 0.035f, 5.6f), darkWood, false);
            // low flower pots round the edge (nothing tall: the camera circles you while you dance), the way up left open
            for (int i = 0; i < 10; i++)
            {
                float a = (i + 0.5f) / 10 * Mathf.PI * 2;
                var p = new Vector3(Mathf.Sin(a) * 3.15f, 0, Mathf.Cos(a) * 3.15f);
                if (p.z < -1.5f && Mathf.Abs(p.x) < 2) continue;
                Part(PrimitiveType.Cylinder, "Pot", g, p + Vector3.up * 0.16f, new Vector3(0.36f, 0.16f, 0.36f), stone, false);
                Part(PrimitiveType.Sphere, "Flowers", g, p + Vector3.up * 0.38f, new Vector3(0.42f, 0.3f, 0.42f), blooms[i % blooms.Length], false);
            }
        }

        // ------------------------------------------------------------ step 10: the lane and the car
        void Lane()
        {
            var g = Group("Lane", new Vector3(0, 0, 75));
            Part(PrimitiveType.Cube, "Road", g, new Vector3(0, 0.015f, 0), new Vector3(HalfWidth * 2 - 1, 0.03f, 5), road, false);
            for (float x = -12; x <= 12; x += 3) Part(PrimitiveType.Cube, "Line", g, new Vector3(x, 0.032f, 0), new Vector3(1.4f, 0.005f, 0.15f), white, false);
            foreach (int side in new[] { -1, 1 })
                Part(PrimitiveType.Cube, "Kerb", g, new Vector3(0, 0.05f, side * 2.6f), new Vector3(HalfWidth * 2 - 1, 0.1f, 0.25f), stone, false);
            var car = CloneCar() ?? ToyCar();
            car.transform.SetParent(g, false);
            car.transform.localPosition = new Vector3(3, 0, 0.6f); car.transform.localRotation = Quaternion.Euler(0, -90, 0);
            // its size, for the collider and the driver's door
            var bounds = new Bounds(car.transform.position, Vector3.zero); bool any = false;
            foreach (var r in car.GetComponentsInChildren<Renderer>()) { if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds); }
            var size = car.transform.InverseTransformVector(bounds.size); size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            var centre = car.transform.InverseTransformPoint(bounds.center);
            var box = car.AddComponent<BoxCollider>(); box.center = centre; box.size = size;
            // drivers sit on the left in Canada: the door faces the stage (the car points west)
            var door = car.transform.TransformPoint(centre + new Vector3(-(size.x / 2 + 0.55f), -centre.y + 1.0f, size.z * 0.08f));
            CarDoor = door;
            Car = Use(g, "car", "Car", "Get in", g.InverseTransformPoint(door), 1.8f);
            KeyCaps[Car] = KeyCap(g, g.InverseTransformPoint(door) + Vector3.up * 1.2f);
        }

        /// <summary>A still copy of your own car (just its meshes, so none of its driving scripts run here).</summary>
        GameObject CloneCar()
        {
            var src = SidVehicle.Player;
            if (!src) return null;
            var car = new GameObject("Practice car");
            var lod = src.GetComponentInChildren<LODGroup>(true);
            var first = lod && lod.GetLODs().Length > 0 ? new HashSet<Renderer>(lod.GetLODs()[0].renderers.Where(r => r)) : null;
            var space = Matrix4x4.TRS(src.transform.position, src.transform.rotation, Vector3.one).inverse;
            var block = new MaterialPropertyBlock();
            int n = 0;
            foreach (var r in src.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh || !r.enabled) continue;
                if (first != null && lod.GetLODs().Any(l => l.renderers.Contains(r)) && !first.Contains(r)) continue;
                if (r.sharedMaterials.Any(m => m && m.shader && (m.shader.name.Contains("Halo") || m.shader.name.Contains("Glow") || m.shader.name.Contains("Ghost") || m.shader.name.Contains("Marker")))) continue;
                var go = new GameObject(r.name); go.transform.SetParent(car.transform, false);
                var m4 = space * r.transform.localToWorldMatrix;
                go.transform.localPosition = m4.GetColumn(3); go.transform.localRotation = m4.rotation; go.transform.localScale = m4.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var nr = go.AddComponent<MeshRenderer>(); nr.sharedMaterials = r.sharedMaterials;
                if (r.HasPropertyBlock()) { r.GetPropertyBlock(block); nr.SetPropertyBlock(block); }
                n++;
            }
            if (n > 0) return car;
            Object.Destroy(car);
            return null;
        }

        /// <summary>When there is no car to copy: a little toy car in the town's green.</summary>
        GameObject ToyCar()
        {
            var car = new GameObject("Practice car");
            var body = Lit("M_TutCarPaint", SidUI.Hex("#6CBF8A"), 0.45f);
            var glass = Lit("M_TutCarGlass", SidUI.Hex("#BFE6F5"), 0.6f);
            var tyre = Lit("M_TutTyre", SidUI.Hex("#3B3B40"));
            Part(PrimitiveType.Cube, "Body", car.transform, new Vector3(0, 0.6f, 0), new Vector3(1.7f, 0.6f, 3.6f), body, false);
            Part(PrimitiveType.Cube, "Cabin", car.transform, new Vector3(0, 1.15f, -0.2f), new Vector3(1.5f, 0.55f, 1.9f), glass, false);
            Part(PrimitiveType.Cube, "Roof", car.transform, new Vector3(0, 1.45f, -0.2f), new Vector3(1.55f, 0.08f, 2.0f), body, false);
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                    Part(PrimitiveType.Cylinder, "Wheel", car.transform, new Vector3(x * 0.82f, 0.34f, z * 1.15f), new Vector3(0.62f, 0.12f, 0.62f), tyre, false, Quaternion.Euler(0, 0, 90));
            return car;
        }

        /// <summary>Hide the key cap over something once it has been tried.</summary>
        public void Done(SidInteractable it)
        {
            if (it && KeyCaps.TryGetValue(it, out var cap) && cap) cap.SetActive(false);
        }
    }
}
