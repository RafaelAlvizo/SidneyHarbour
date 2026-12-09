using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Builds the playable Sidney scene: town, player, neighbours, interactables,
    /// furnished shops, navmesh, portraits / icons / map, and the Windows player.</summary>
    public static class SidneyGameBuilder
    {
        const string ScenePath = "Assets/Sidney/Scenes/Sidney.unity";
        static readonly Rect MapWorld = SidMapMarkers.World;      // the area both in-game maps place their markers on
        static List<string> log = new List<string>();
        static GameObject Prop(string id) => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sidney/Props/" + id + ".fbx");

        [MenuItem("Sidney Harbor/Build game (scene + player)")]
        public static void BuildAll() { Build(true); }
        [MenuItem("Sidney Harbor/Build game scene only")]
        public static void SceneOnly() { Build(false); }
        [MenuItem("Sidney Harbor/Rebuild town (keep character assets)")]
        public static void TownOnly()
        {
            log.Clear();
            Directory.CreateDirectory("Reports/Sidney");
            try { BuildScene(); log.Add("OK"); }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/game-build.txt", log);
        }
        /// <summary>Package the already-built scene in a fresh editor session (less memory than doing it after the scene build).</summary>
        [MenuItem("Sidney Harbor/Build Windows player only")]
        public static void PlayerOnly()
        {
            log.Clear();
            bool branchPlayer = Application.isBatchMode && Environment.GetCommandLineArgs().Contains("-sidneyBranchBuild");
            if (branchPlayer) BranchPlayerTestResources.RememberMissingFiles();
            if (Application.isBatchMode)
            {
                // Release any restored editor scene before the build loads its own copy.
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorUtility.UnloadUnusedAssetsImmediate();
                GC.Collect();
            }
            bool ok = false;
            try { BuildPlayer(); log.Add("OK"); ok = true; }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            string report = branchPlayer
                ? "LocalToolData/Global/player-build.txt" : "Reports/Sidney/player-build.txt";
            Directory.CreateDirectory(Path.GetDirectoryName(report));
            File.WriteAllLines(report, log);
            if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
        }

        /// <summary>The public release (Tools/release.ps1): the same game as PlayerOnly, compiled with SIDNEY_RELEASE
        /// (saves in the player's Windows profile, development switches refused) into its own clean folder,
        /// Builds/Release/windows, which never holds anyone's saves or sign-in.  Never a development player.</summary>
        public static void Release()
        {
            log.Clear();
            if (Application.isBatchMode)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorUtility.UnloadUnusedAssetsImmediate();
                GC.Collect();
            }
            bool ok = false;
            // Itch.cmd numbers each release itself (SIDNEY_RELEASE_VERSION), so publishing never needs a commit.
            // The project's own version is put back afterwards.
            string projectVersion = PlayerSettings.bundleVersion;
            string wanted = Environment.GetEnvironmentVariable("SIDNEY_RELEASE_VERSION");
            try
            {
                if (!string.IsNullOrEmpty(wanted))
                {
                    if (!Version.TryParse(wanted, out _)) throw new Exception("SIDNEY_RELEASE_VERSION is not a version: " + wanted);
                    PlayerSettings.bundleVersion = wanted;
                }
                BuildPlayer(true); log.Add("version " + PlayerSettings.bundleVersion); log.Add("OK"); ok = true;
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            finally { PlayerSettings.bundleVersion = projectVersion; }
            Directory.CreateDirectory("Builds/Release"); File.WriteAllLines("Builds/Release/release-build.txt", log);
            if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
        }

        public static void Build(bool player)
        {
            log.Clear();
            Directory.CreateDirectory("Reports/Sidney");
            try
            {
                SidneyDeploy.UnpackIfPresent();
                SidneyCharacters.Build();
                log.AddRange(SidneyCharacters.Log);
                Directory.CreateDirectory("Assets/Sidney/Scenes"); Directory.CreateDirectory("Assets/Sidney/Resources/Portraits"); Directory.CreateDirectory("Assets/Sidney/Resources/Icons");
                StudioRenders();
                EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect();
                BuildScene();
                if (player) BuildPlayer();
                log.Add("OK");
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/game-build.txt", log);
            foreach (var l in log) Debug.Log("SIDNEY_GAME " + l);
        }

        // ------------------------------------------------------------ portraits & icons
        static void StudioRenders()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = SidneyLook.Setup(null);
            SidneyLook.SetTime(14f);
            RenderSettings.fog = false;
            var clips = SidneyCharacters.Clips();
            clips.TryGetValue("Idle_Loop", out var idle);
            // portraits: a touch less light than the town so the pale toy skin doesn't bleach out
            var sunLights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(x => x.type == LightType.Directional).ToList();
            var sunWas = sunLights.Select(x => x.intensity).ToList();
            var ambWas = (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor);
            foreach (var l in sunLights) l.intensity *= 0.72f;
            RenderSettings.ambientSkyColor *= 0.72f; RenderSettings.ambientEquatorColor *= 0.72f; RenderSettings.ambientGroundColor *= 0.72f;
            foreach (var p in SidCast.People.Select(x => x.id).Concat(new[] { "player" }).Concat(SidLooks.Heroes.Select(h => h.id)))
            {
                // the playable heroes' approved portraits are kept exactly as they are (re-rendered only when missing)
                if ((p == "player" || SidLooks.Heroes.Any(h => h.id == p)) && File.Exists("Assets/Sidney/Resources/Portraits/" + p + ".png")) continue;
                var prefab = SidneyCharacters.Prefab(p); if (!prefab) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.Euler(0, 180, 0);
                if (idle) { AnimationMode.StartAnimationMode(); AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(go, idle, 0.4f); AnimationMode.EndSampling(); }
                var head = go.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                var hp = head ? head.position + Vector3.up * 0.2f : new Vector3(0, 1.2f, 0);
                bool chibi = true; /* v0.7: everyone has big storybook heads now */ if (chibi) hp += Vector3.up * 0.1f;
                Studio(cam, hp + (chibi ? new Vector3(0.22f, 0.02f, -1.75f) : new Vector3(0.15f, 0.04f, -0.95f)), hp - Vector3.up * (chibi ? 0.08f : 0.04f), 30, "Assets/Sidney/Resources/Portraits/" + p + ".png", 512, 512, SidUI.Hex("#E9DFCB"));
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
                UnityEngine.Object.DestroyImmediate(go);
            }
            for (int i = 0; i < sunLights.Count; i++) sunLights[i].intensity = sunWas[i];
            (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor) = ambWas;
            // furniture icons (transparent background, three-quarter view)
            foreach (var path in Directory.GetFiles("Assets/Sidney/Props", "furn_*.fbx"))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\', '/')); if (!prefab) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.Euler(0, 180 + 35, 0);
                var b = new Bounds(Vector3.zero, Vector3.zero); bool first = true;
                foreach (var r in go.GetComponentsInChildren<Renderer>()) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
                float size = b.extents.magnitude;
                var dir = new Vector3(0.0f, 0.55f, -1f).normalized;
                Studio(cam, b.center + dir * size * 3.1f, b.center, 34, "Assets/Sidney/Resources/Icons/" + prefab.name + ".png", 256, 256, new Color(0, 0, 0, 0));
                UnityEngine.Object.DestroyImmediate(go);
            }
            AssetDatabase.Refresh();
            foreach (var dir in new[] { "Assets/Sidney/Resources/Portraits", "Assets/Sidney/Resources/Icons" })
                foreach (var f in Directory.GetFiles(dir, "*.png"))
                {
                    var imp = (TextureImporter)AssetImporter.GetAtPath(f.Replace('\\', '/'));
                    if (imp) { imp.alphaIsTransparency = true; imp.mipmapEnabled = false; imp.textureCompression = TextureImporterCompression.Uncompressed; imp.SaveAndReimport(); }
                }
            log.Add("studio renders done");
        }

        static void Studio(Camera cam, Vector3 pos, Vector3 look, float fov, string file, int w, int h, Color bg)
        {
            var prevFlags = cam.clearFlags; var prevBg = cam.backgroundColor;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = bg;
            var layer = cam.GetComponent<UnityEngine.Rendering.PostProcessing.PostProcessLayer>(); bool post = layer && layer.enabled;
            if (bg.a < 0.5f && layer) layer.enabled = false;
            cam.transform.position = pos; cam.transform.LookAt(look); cam.fieldOfView = fov;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render(); cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            if (bg.a < 0.5f)
            {
                // deferred rendering writes alpha 1 everywhere: key out the clear colour
                var px = tex.GetPixels32();
                for (int i = 0; i < px.Length; i++) if (px[i].r < 2 && px[i].g < 2 && px[i].b < 2) px[i].a = 0;
                tex.SetPixels32(px); tex.Apply();
            }
            File.WriteAllBytes(file, tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex);
            cam.clearFlags = prevFlags; cam.backgroundColor = prevBg; if (layer) layer.enabled = post;
        }

        // ------------------------------------------------------------ scene
        static void BuildScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>(); camGo.AddComponent<AudioListener>();
            SidneyLook.Setup(cam);
            cam.nearClipPlane = 0.2f;           // depth precision for distant walls, roofs, glass and road paint (camera casts keep 0.3 m clear)
            var sidCam = camGo.AddComponent<SidCamera>(); sidCam.cam = cam;
            var town = SidneyTownBuilder.Build();
            foreach (var hi in town.GetComponentsInChildren<HarborInteractable>(true)) UnityEngine.Object.DestroyImmediate(hi);
            var layout = SidneyTownBuilder.Layout;
            var pois = layout.L("pois").Cast<Dictionary<string, object>>().ToList();
            var gameRoot = new GameObject("Sidney Game");
            var interRoot = new GameObject("Interactables").transform; interRoot.SetParent(gameRoot.transform);

            SidInteractable Inter(string name, Vector3 pos, SidKind kind, string id, string label, string verb, float radius = 2f, Transform parent = null)
            {
                var g = new GameObject(name); g.transform.SetParent(parent ? parent : interRoot); g.transform.position = pos;
                var it = g.AddComponent<SidInteractable>(); it.kind = kind; it.id = id; it.label = label; it.verb = verb; it.radius = radius;
                return it;
            }
            void Seat(Transform parent, Vector3 local, float yaw, string label = "Bench")
            {
                var g = new GameObject("Seat"); g.transform.SetParent(parent, false); g.transform.localPosition = local + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 0.45f;
                var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Seat; it.id = "seat"; it.label = label; it.verb = "Sit"; it.radius = 1.3f;
                var sp = new GameObject("SeatPoint").transform; sp.SetParent(parent, false); sp.localPosition = local; sp.localRotation = Quaternion.Euler(0, yaw, 0);
                it.seat = sp;
            }
            // benches & picnic tables from the town props
            int seats = 0;
            foreach (Transform p in SidneyTownBuilder.PropsRoot)
            {
                if (p.name.StartsWith("bench")) { Seat(p, new Vector3(-0.45f, 0, -0.04f), 180); Seat(p, new Vector3(0.45f, 0, -0.04f), 180); seats += 2; }
                else if (p.name.StartsWith("picnic")) { Seat(p, new Vector3(0, 0, -0.55f), 0, "Picnic table"); Seat(p, new Vector3(0, 0, 0.55f), 180, "Picnic table"); seats += 2; }
            }
            log.Add("seats " + seats);
            // points of interest
            var shopRoot = new GameObject("Shop interiors").transform; shopRoot.SetParent(gameRoot.transform);
            foreach (var p in pois)
            {
                string kind = p.S("kind"), id = p.S("id"); var pos = p.V3("pos");
                switch (kind)
                {
                    case "board": Inter("Noticeboard", pos, SidKind.Board, id, "Harbour Noticeboard", "Read", 2.4f); break;
                    case "home_spot" when id == "mailbox": Inter("Mailbox", pos + Vector3.up * 0.9f, SidKind.Mailbox, id, "Your mailbox", "Check", 1.8f); break;
                    case "fishing":
                        var f = Inter("Fishing " + id, pos, SidKind.Fishing, id, "Fishing spot", "Fish", 2.6f); f.transform.rotation = Quaternion.LookRotation(Vector3.right); break;
                    case "postcard": case "landmark": case "beachcomb": Inter("Postcard " + id, pos, SidKind.Landmark, id, p.S("label", id), "Admire", 3f); break;
                    case "cafe_window": Inter("Wharf cafe", pos, SidKind.Landmark, "wharfcafe", "The Wharf Cafe", "Admire", 2.5f); break;
                    case "shop" when p.Has("counter") && p["counter"] is bool hasCounter && !hasCounter:
                        break;      // a venue with no sales counter (the Library): its own producer builds the interaction points
                    case "shop":
                    {
                        string label = p.S("label");
                        var at = id == "fishmarket" && p.Has("outside_counter") ? p.V3("outside_counter") : pos;
                        Inter("Shop " + id, at + Vector3.up * 0.5f, SidKind.Shop, id, label, "Shop", 2.8f);
                        break;
                    }
                }
            }
            // outdoor cafe seating at the coffee shop (a named venue, Morning Tide Coffee House, brings its own bistro sets)
            var cafe = pois.FirstOrDefault(x => x.S("kind") == "shop" && x.S("id") == "cafe");
            if (cafe != null && !cafe.Has("venue"))
            {
                var door = cafe.V3("door"); var inside = cafe.V3("inside");
                var outward = (door - inside); outward.y = 0; outward.Normalize();
                var side = Vector3.Cross(Vector3.up, outward);
                for (int k = 0; k < 2; k++)
                {
                    var c = door + outward * 2.6f + side * (k == 0 ? -3.2f : 3.2f);
                    var table = Place("furn_side_table", c, 0, shopRoot);
                    for (int s = 0; s < 2; s++)
                    {
                        var chair = Place("furn_chair", c + side * (s == 0 ? -0.6f : 0.6f), Quaternion.LookRotation(-side * (s == 0 ? -1 : 1)).eulerAngles.y, shopRoot);
                        if (chair) Seat(chair.transform, Vector3.zero, 0, "Cafe chair");
                    }
                }
            }
            // easel prefab (for June) and garden plant prefab
            var easel = MakeEasel();
            // managers
            var world = gameRoot.AddComponent<SidWorld>(); world.sun = RenderSettings.sun;
            world.rainFx = MakeRain(gameRoot.transform);
            var game = gameRoot.AddComponent<SidGame>(); game.easelPrefab = easel;
            var home = gameRoot.AddComponent<SidHome>();
            home.prefabs = Directory.GetFiles("Assets/Sidney/Props", "furn_*.fbx").Select(f => AssetDatabase.LoadAssetAtPath<GameObject>(f.Replace('\\', '/'))).Where(x => x).ToArray();
            home.plantPrefab = Prop("shrub_0"); home.easelPrefab = easel;
            gameRoot.AddComponent<SidPerf>();          // frame-time housekeeping: sleeping far townsfolk, detail culling, reflection refresh
            gameRoot.AddComponent<SidTownLife>();      // keeps the street near you lively
            var net = gameRoot.AddComponent<SidNet>();
            net.avatarPrefab = SidneyCharacters.Prefab("player");
            // Update 2.0: Alex is the only built-in hero (co-op friends without a wardrobe look appear as Alex);
            // SidneyWardrobe.Install applies the same to an already-built scene.
            var alexPrefab = SidneyCharacters.Prefab(SidLooks.DefaultModel);
            if (!alexPrefab) throw new InvalidOperationException("Missing hero prefab " + SidLooks.DefaultModel);
            net.heroPrefabs = new[] { alexPrefab };
            // player: one persistent root (controller, camera target, interaction); the visible body is Alex, or a
            // wardrobe look spawned from Resources/PlayerModels at runtime (SidPlayer.SetModel)
            var playerGo = new GameObject("Player");
            var cc = playerGo.AddComponent<CharacterController>(); cc.height = 1.7f; cc.radius = 0.3f; cc.center = new Vector3(0, 0.87f, 0); cc.stepOffset = 0.35f; cc.slopeLimit = 50; cc.skinWidth = 0.03f;
            var obstacle = playerGo.AddComponent<NavMeshObstacle>(); obstacle.shape = NavMeshObstacleShape.Capsule; obstacle.radius = 0.35f; obstacle.height = 1.7f; obstacle.center = new Vector3(0, 0.87f, 0); obstacle.carving = false;   // townsfolk step round you
            var pl = playerGo.AddComponent<SidPlayer>();
            SidneyWardrobe.InstallPlayer(pl, alexPrefab);
            game.player = pl;
            var homePoi = pois.FirstOrDefault(x => x.S("kind") == "home");
            playerGo.transform.position = homePoi != null ? homePoi.V3("pos") + new Vector3(0, 0.1f, 2) : new Vector3(-110, 1, -85);
            sidCam.target = playerGo.transform;
            // neighbours
            var npcRoot = new GameObject("Neighbours").transform; npcRoot.SetParent(gameRoot.transform);
            var lots = layout.L("lots").Cast<Dictionary<string, object>>().Where(l => !l.B("home")).ToList();
            int li = 7;
            foreach (var person in SidCast.People)
            {
                var prefab = SidneyCharacters.Prefab(person.id); if (!prefab) { log.Add("missing npc prefab " + person.id); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.transform.SetParent(npcRoot);
                var lot = lots[(li += 13) % lots.Count]; var lp = lot.L("pos");
                var doorPos = new Vector3((float)(double)lp[0], 0.15f, (float)(double)lp[1]);
                go.transform.position = doorPos;
                var agent = go.AddComponent<NavMeshAgent>(); agent.radius = 0.3f; agent.height = 1.7f; agent.baseOffset = 0; agent.speed = 1.25f; agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance; agent.enabled = false;   // switched on by SidNPC once the navmesh is loaded
                var npc = go.AddComponent<SidNPC>(); npc.castId = person.id; npc.body = go.GetComponent<SidCharacter>(); npc.agent = agent; npc.homeDoor = doorPos;
                (npc.walkSpeed, npc.jogSpeed) = SidneyStride.For(go);
                var talk = new GameObject("Talk"); talk.transform.SetParent(go.transform, false); talk.transform.localPosition = Vector3.up * 1.0f;
                var it = talk.AddComponent<SidInteractable>(); it.kind = SidKind.Npc; it.id = person.id; it.label = person.first; it.verb = "Talk"; it.radius = 2.3f;
                npc.talkPoint = it;
                var col = go.AddComponent<CapsuleCollider>(); col.height = 1.7f; col.radius = 0.25f; col.center = new Vector3(0, 0.85f, 0);
            }
            // cozy runtime pieces: the player's car and town traffic
            SidneyStreets.Log.Clear();
            SidneyCozyTown.Runtime(gameRoot.transform);
            log.AddRange(SidneyCozyTown.Log.Select(l => "cozy " + l));
            // v0.8 streets: clear the roadway, zebra crossings, traffic lights, mountains, butterflies
            SidneyStreets.ClearRoads(SidneyTownBuilder.PropsRoot, shopRoot);
            SidneyStreets.Streets(gameRoot.transform);
            SidneyStreets.Backdrop(gameRoot.transform);
            Physics.SyncTransforms();
            AssetDatabase.SaveAssets(); EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect();
            SidneyStreets.Dress(gameRoot.transform, homePoi != null ? homePoi.V3("pos") : new Vector3(-114, 0, -94));
            // v0.7: nothing left standing in a street, benches facing the sea / the street / the garden
            Physics.SyncTransforms();
            SidneyRebuild.StreetFurniture(SidneyTownBuilder.PropsRoot, SidneyTownBuilder.PropsRoot.Find("Lamps"), gameRoot.transform.Find("Garden dressing"));
            log.AddRange(SidneySurface.Log.Select(l => "surface " + l));
            log.AddRange(SidneyRebuild.Log.Select(l => "rebuild " + l));
            // v0.9: real collision, clear front paths, shop interiors, rooms behind doors, roof gardens, seat heights
            Physics.SyncTransforms();
            EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect();
            SidneyPolish.Run(gameRoot.transform, shopRoot, homePoi != null ? homePoi.V3("pos") : new Vector3(-114, 0.7f, -94.3f));
            log.AddRange(SidneyPolish.Log.Select(l => "polish " + l));
            SidneyScenePolish.Run(gameRoot.transform);
            log.AddRange(SidneyScenePolish.Log);
            // The residential boundary fences are baked into the Ground_* chunks in brown M_Wood (RC1).  Converting
            // them to the town's low white boundaries used to happen only in the post-build SidneyTownOverhaul.Environment
            // pass, so every rebuild shipped the brown fences until someone re-ran that pass by hand (RC6, B20).  Do it
            // here, after the ground meshes are final (SidneyRoundaboutPolish) and before the lamps and the navmesh bake,
            // so the lamp free-spot test and the collision both see the finished boundaries.
            Physics.SyncTransforms();
            SidneyTownEnvironment.ApplyResidentialBoundaries(SidneyTownBuilder.Root);
            log.AddRange(SidneyTownEnvironment.Log.Select(l => "environment " + l));
            var flowers = SidneyTownBuilder.PropsRoot.Cast<Transform>().Where(t => t.name.StartsWith("flowerbed") || t.name.StartsWith("planter")).Select(t => t.position).ToList();
            var trees = SidneyTownBuilder.PropsRoot.Cast<Transform>().Where(t => t.name.StartsWith("park_tree") || t.name.StartsWith("garden_tree")).Select(t => t.position).ToList();
            var shuffle = new System.Random(9);
            SidneyStreets.Critters(gameRoot.transform, flowers.OrderBy(_ => shuffle.Next()), trees.OrderBy(_ => shuffle.Next()));
            // night lighting: street lamps along every residential street and park path (SidneyStreetLights; also
            // installed on the saved scene by SidneyStreetLights.Install), before the navmesh so it walks round the poles
            Physics.SyncTransforms();
            SidneyStreetLights.Log.Clear(); SidneyStreetLights.Place(SidneyTownBuilder.PropsRoot);
            log.AddRange(SidneyStreetLights.Log.Select(l => "night lighting " + l));
            // navmesh
            EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect();
            var navData = BakeNavMesh();
            log.AddRange(SidneyStreets.Log.Select(l => "streets " + l));
            log.AddRange(SidneyStride.Log);
            var navGo = new GameObject("NavMesh"); navGo.transform.SetParent(gameRoot.transform);
            navGo.AddComponent<SidNavMesh>().data = navData;
            // minimap texture from a top-down render (free what we can first: this machine is short on memory)
            EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect();
            if (Environment.GetCommandLineArgs().Contains("-sidneyKeepMap") && File.Exists("Assets/Sidney/Resources/sidney_map.png")) log.Add("map kept (-sidneyKeepMap)");
            else RenderMap(cam);
            // done
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            log.Add("scene saved " + ScenePath);
        }

        static GameObject Place(string id, Vector3 pos, float yaw, Transform parent)
        {
            var prefab = Prop(id); if (!prefab) { log.Add("missing prop " + id); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.transform.SetParent(parent);
            go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            // collider from the model's own bounds so it turns with the piece (a world AABB pushed through
            // InverseTransformVector gave skewed, oversized boxes at non-axis yaws)
            if (!id.StartsWith("furn_rug") && !id.Contains("wall_"))
            {
                var inv = go.transform.worldToLocalMatrix; var lb = new Bounds(); bool any = false;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (!mf.sharedMesh) continue; var m = inv * mf.transform.localToWorldMatrix; var mb = mf.sharedMesh.bounds;
                    for (int k = 0; k < 8; k++) { var c = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)); var p = m.MultiplyPoint3x4(c); if (!any) { lb = new Bounds(p, Vector3.zero); any = true; } else lb.Encapsulate(p); }
                }
                if (any) { var bc = go.AddComponent<BoxCollider>(); bc.center = lb.center; bc.size = lb.size; }
            }
            return go;
        }

        /// <summary>Dress a shop interior with furniture appropriate to the trade.</summary>
        static void Furnish(Transform root, string fn, Dictionary<string, object> p)
        {
            var counter = p.V3("pos"); var inside = p.V3("inside"); var door = p.V3("door");
            var sz = p.L("size"); float w = (float)(double)sz[0], d = (float)(double)sz[1];
            var fwd = door - inside; fwd.y = 0; fwd.Normalize();               // towards the street
            var right = Vector3.Cross(Vector3.up, fwd);
            float faceStreet = Quaternion.LookRotation(fwd).eulerAngles.y;
            var backWall = inside - fwd * (d / 2 - 0.3f);
            // counter facing the door
            Place(fn == "cafe" || fn == "market" ? "furn_kitchen_counter" : "furn_dresser", counter - fwd * 0.6f, faceStreet, root);
            // back wall shelving
            for (int k = -1; k <= 1; k++) Place("furn_bookshelf", backWall + right * k * 1.6f + fwd * 0.05f, faceStreet, root);
            float half = w / 2 - 0.35f;
            for (int k = 0; k < 3; k++)
            {
                var along = inside + fwd * (d * 0.3f - k * 2.6f);
                switch (fn)
                {
                    case "books": Place("furn_bookshelf", along - right * half, faceStreet + 90, root); Place("furn_bookshelf", along + right * half, faceStreet - 90, root); if (k == 1) Place("furn_armchair", along, faceStreet + 180, root); break;
                    case "cafe": Place("furn_dining_table", along + right * 1.5f, faceStreet, root); Place("furn_chair", along + right * 1.5f + right * 0.9f, faceStreet - 90, root); Place("furn_chair", along + right * 1.5f - right * 0.9f, faceStreet + 90, root); Place("furn_plant_tall", along - right * half, 0, root); break;
                    case "supplies": Place("furn_quilt_rack", along - right * (half - 0.3f), faceStreet + 90, root); Place("furn_wall_quilt", along + right * half, faceStreet - 90, root); if (k == 1) Place("furn_sewing_table", along, faceStreet + 180, root); break;
                    case "furniture": Place(k == 0 ? "furn_sofa" : k == 1 ? "furn_armchair_mustard" : "furn_rocking_chair", along - right * 1.2f, faceStreet + 90, root); Place(k == 0 ? "furn_floor_lamp" : k == 1 ? "furn_side_table" : "furn_clock", along + right * half, faceStreet - 90, root); if (k == 0) Place("furn_rug_round", along - right * 1.2f, 0, root); break;
                    case "market": Place("furn_dining_table", along - right * 1.2f, faceStreet + 90, root); Place("furn_plant_small", along - right * 1.2f + Vector3.up * 0.76f, 0, root); Place("furn_dining_table", along + right * 1.2f, faceStreet + 90, root); break;
                    case "flowers": Place("furn_plant_tall", along - right * half, k * 40, root); Place("furn_vase_flowers", along + right * (half - 0.2f), k * 70, root); Place("furn_dining_table", along, faceStreet, root); Place("furn_vase_flowers", along + Vector3.up * 0.76f, 0, root); break;
                    case "wardrobe": Place("furn_quilt_rack", along - right * (half - 0.3f), faceStreet + 90, root); Place("furn_dresser", along + right * (half - 0.3f), faceStreet - 90, root); if (k == 1) Place("furn_bench", along, faceStreet, root); break;
                }
            }
            // a warm light inside
            var lg = new GameObject("Shop light " + fn); lg.transform.SetParent(root); lg.transform.position = inside + Vector3.up * 3.2f;
            var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = Mathf.Max(w, d) * 0.9f; l.intensity = 1.1f; l.color = new Color(1f, 0.88f, 0.72f); l.shadows = LightShadows.None;
        }

        static GameObject MakeEasel()
        {
            const string path = "Assets/Sidney/Prefabs/Easel.prefab";
            Directory.CreateDirectory("Assets/Sidney/Prefabs");
            var root = new GameObject("Easel");
            var wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_WoodWarm.mat");
            var art = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_Art.mat");
            void Leg(Vector3 p, Vector3 rot) { var g = GameObject.CreatePrimitive(PrimitiveType.Cube); UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>()); g.transform.SetParent(root.transform); g.transform.localPosition = p; g.transform.localRotation = Quaternion.Euler(rot); g.transform.localScale = new Vector3(0.04f, 1.6f, 0.04f); if (wood) g.GetComponent<Renderer>().sharedMaterial = wood; }
            Leg(new Vector3(-0.3f, 0.78f, 0.05f), new Vector3(-8, 0, 8)); Leg(new Vector3(0.3f, 0.78f, 0.05f), new Vector3(-8, 0, -8)); Leg(new Vector3(0, 0.72f, -0.35f), new Vector3(25, 0, 0));
            var canvas = GameObject.CreatePrimitive(PrimitiveType.Quad); UnityEngine.Object.DestroyImmediate(canvas.GetComponent<Collider>());
            canvas.transform.SetParent(root.transform); canvas.transform.localPosition = new Vector3(0, 1.2f, -0.02f); canvas.transform.localRotation = Quaternion.Euler(-8, 180, 0); canvas.transform.localScale = new Vector3(0.7f, 0.55f, 1);
            if (art) canvas.GetComponent<Renderer>().sharedMaterial = art;
            var it = root.AddComponent<SidInteractable>(); it.kind = SidKind.Easel; it.id = "easel"; it.label = "June's easel"; it.verb = "Look"; it.radius = 1.8f;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>The camera-following rain volume (Update 2.0): set up by SidRainFx exactly as SidWeather sets it up
        /// at runtime, so a rebuilt scene rains like an old one.  (The old emitter was a Box (40, 1, 40) turned by
        /// Euler(90, 0, 0): a 40 m tall, 1 m thick wall of drops through the camera.)</summary>
        static ParticleSystem MakeRain(Transform parent)
        {
            var go = new GameObject("Rain"); go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var drop = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Resources/Fx/M_Rain.mat");
            var ring = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Resources/Fx/M_RainSplash.mat");
            if (!drop || !ring) throw new Exception("rain materials missing: Assets/Sidney/Resources/Fx/M_Rain.mat / M_RainSplash.mat (shader Sidney/Rain)");
            SidRainFx.Configure(ps, drop, ring);
            return ps;
        }

        // ------------------------------------------------------------ navmesh & map
        internal static NavMeshData BakeNavMesh()
        {
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.3f; settings.agentHeight = 1.7f; settings.agentClimb = 0.4f; settings.agentSlope = 40;
            settings.overrideVoxelSize = true; settings.voxelSize = 0.15f; settings.overrideTileSize = true; settings.tileSize = 128;
            var bounds = new Bounds(new Vector3(-100, 12, -20), new Vector3(560, 44, 560));      // high enough for the roof gardens
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            // keep characters' own capsules out of the bake
            sources.RemoveAll(s => s.component && (s.component.GetComponent<SidNPC>() || s.component.GetComponent<CharacterController>() || s.component.GetComponentInParent<SidVehicle>() || s.component.GetComponentInParent<SidWalker>() || s.component.GetComponentInParent<SidExtra>() || s.component.GetComponentInParent<SidBoat>()));
            // townsfolk keep to the pavements and cross the road only at the zebra crossings
            sources.AddRange(SidneyStreets.RoadBlockers());
            var t0 = DateTime.Now;
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            AssetDatabase.DeleteAsset("Assets/Sidney/Scenes/SidneyNavMesh.asset");
            AssetDatabase.CreateAsset(data, "Assets/Sidney/Scenes/SidneyNavMesh.asset");
            var probe = NavMesh.AddNavMeshData(data);
            var tri = NavMesh.CalculateTriangulation();
            int onMesh = 0; var pois = new[] { new Vector3(-60, 0, 0), new Vector3(-10, 2, 20), new Vector3(-115, 0, 30), new Vector3(-20, 0, -40) };
            foreach (var p in pois) if (NavMesh.SamplePosition(p, out var hit, 8f, NavMesh.AllAreas)) onMesh++;
            probe.Remove();
            log.Add("navmesh sources " + sources.Count + " in " + (DateTime.Now - t0).TotalSeconds.ToString("0.0") + "s, triangles " + (tri.indices.Length / 3) + ", probe points on mesh " + onMesh + "/" + pois.Length);
            return data;
        }

        internal static void RenderMap(Camera cam)
        {
            SidneyLook.SetTime(13f);
            var go = new GameObject("MapCam"); var mc = go.AddComponent<Camera>();
            mc.orthographic = true; mc.orthographicSize = MapWorld.height / 2; mc.aspect = MapWorld.width / MapWorld.height;
            mc.transform.position = new Vector3(MapWorld.center.x, 300, MapWorld.center.y); mc.transform.rotation = Quaternion.Euler(90, 0, 0);
            mc.nearClipPlane = 10; mc.farClipPlane = 600; mc.clearFlags = CameraClearFlags.SolidColor; mc.backgroundColor = SidUI.Hex("#7FA6B3");
            mc.renderingPath = RenderingPath.DeferredShading; mc.allowHDR = false;
            bool fog = RenderSettings.fog; RenderSettings.fog = false;
            float sd = QualitySettings.shadowDistance; QualitySettings.shadowDistance = 0;
            int W = 2048, H = Mathf.RoundToInt(2048 * MapWorld.height / MapWorld.width);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            mc.targetTexture = rt; mc.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            // soften into a painted-map look: lift and slightly desaturate
            var px = tex.GetPixels32();      // 32-bit pixels: a quarter of the memory of GetPixels
            var paper = new Color(0.97f, 0.95f, 0.9f);
            for (int i = 0; i < px.Length; i++) { Color c = px[i]; float l = c.grayscale; c = Color.Lerp(c, new Color(l, l, l), 0.15f); px[i] = Color.Lerp(c, paper, 0.12f); }
            tex.SetPixels32(px); tex.Apply();
            File.WriteAllBytes("Assets/Sidney/Resources/sidney_map.png", tex.EncodeToPNG());
            RenderTexture.active = null; mc.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(go);
            RenderSettings.fog = fog; QualitySettings.shadowDistance = sd;
            AssetDatabase.ImportAsset("Assets/Sidney/Resources/sidney_map.png");
            var imp = (TextureImporter)AssetImporter.GetAtPath("Assets/Sidney/Resources/sidney_map.png");
            if (imp) { imp.maxTextureSize = 2048; imp.mipmapEnabled = true; imp.wrapMode = TextureWrapMode.Clamp; imp.isReadable = true; imp.SaveAndReimport(); }
            log.Add("map rendered");
        }

        // ------------------------------------------------------------ player build
        static void BuildPlayer(bool release = false)
        {
            SidneyStableFurnitureMeshes.Build();
            PlayerSettings.productName = "Sidney Harbour";
            PlayerSettings.companyName = "Sidney Harbour";
            PlayerSettings.runInBackground = true;
            PlayerSettings.defaultScreenWidth = 1280; PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.bakeCollisionMeshes = true;
            var args = Environment.GetCommandLineArgs();
            int outputArg = Array.IndexOf(args, "-sidneyPlayerOutput");
            string output = outputArg >= 0 && outputArg + 1 < args.Length
                ? args[outputArg + 1] : release ? "Builds/Release/windows/SidneyHarbor.exe" : "Builds/Windows/SidneyHarbor.exe";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            var flags = BuildOptions.None;
            bool profilePlayer = !release && args.Contains("-sidneyProfilePlayer");
            bool previousFrameTiming = PlayerSettings.enableFrameTimingStats;
            if (profilePlayer)
            {
                flags |= BuildOptions.Development;
                PlayerSettings.enableFrameTimingStats = true;
                log.Add("diagnostic development player: CPU/GPU frame timings enabled");
            }
            if (Environment.GetCommandLineArgs().Any(a => string.Equals(a, "-sidneyForceFullPlayer", StringComparison.OrdinalIgnoreCase)))
            {
                flags |= BuildOptions.CleanBuildCache;
                log.Add("player build: forcing full content rebuild (-sidneyForceFullPlayer)");
            }
            var opts = new BuildPlayerOptions { scenes = new[] { ScenePath }, locationPathName = output, target = BuildTarget.StandaloneWindows64, options = flags };
            if (release)
            {
                if (Resources.Load<TextAsset>("Account/firebase") == null) throw new Exception("Release build refused: no Firebase config (Assets/Sidney/Resources/Account/firebase.json). See Docs/ACCOUNTS.md.");
                opts.extraScriptingDefines = new[] { "SIDNEY_RELEASE" };
                log.Add("release build: SIDNEY_RELEASE, output " + output);
            }
            UnityEditor.Build.Reporting.BuildReport report;
            try { report = BuildPipeline.BuildPlayer(opts); }
            finally { PlayerSettings.enableFrameTimingStats = previousFrameTiming; }
            log.Add("player build: " + report.summary.result + " size " + (report.summary.totalSize / 1048576) + " MB errors " + report.summary.totalErrors + " time " + report.summary.totalTime);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new Exception("Windows player build failed: " + report.summary.result + " errors=" + report.summary.totalErrors);
        }
    }

    // In 6000.6.4f1 the Performance Test Framework generates new resource GUIDs
    // even for ordinary players. These test-only files invalidate the packed town.
    internal sealed class BranchPlayerTestResources : IPreprocessBuildWithReport
    {
        static string[] generatedCandidates = Array.Empty<string>();
        public int callbackOrder => 1; // The framework writes its JSON at order 0.

        internal static void RememberMissingFiles()
        {
            generatedCandidates = new[] {
                "Assets/Resources/PerformanceTestRunInfo.json",
                "Assets/Resources/PerformanceTestRunSettings.json"
            }.Where(path => !File.Exists(path) && !File.Exists(path + ".meta")).ToArray();
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if ((report.summary.options & BuildOptions.IncludeTestAssemblies) != 0) return;
            string[] generated = generatedCandidates.Where(File.Exists).ToArray();
            generatedCandidates = Array.Empty<string>();
            if (generated.Length == 0) return;
            foreach (string path in generated)
            {
                File.Delete(path);
                File.Delete(path + ".meta");
            }
            AssetDatabase.Refresh();
        }
    }
}
