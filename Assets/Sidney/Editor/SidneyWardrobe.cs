using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Update 2.0 characters: Alex is the one starting hero, and the wardrobe can dress the player as any
    /// compatible humanoid in the project.  Install (idempotent, safe under -nographics):
    ///  1. measures and validates every character prefab (Prefabs/Characters, Expansion/Prefabs) in the shared idle;
    ///  2. writes one prefab VARIANT per wearable model to Resources/PlayerModels — the source prefabs are never
    ///     touched — carrying the player's animator controller and a measured ground offset;
    ///  3. writes Resources/SidCharacterCatalog.asset: the wearable looks in display order plus every model that was
    ///     looked at and cannot be worn, with the reason;
    ///  4. patches the saved scene: the Player root and the title stage carry Alex only, SidNet.heroPrefabs = Alex
    ///     (Leo and Mia's assets stay in the project, untouched);
    ///  5. renders the missing portraits (256 px, compressed) when the editor has a graphics device.
    /// Run it after SidneyGameBuilder.TownOnly and SidneyMeshyExpansion.Install (both can rebuild those prefabs).
    /// Report: Reports/Sidney/Update2/wardrobe-install.txt.</summary>
    public static class SidneyWardrobe
    {
        const string ScenePath = "Assets/Sidney/Scenes/Sidney.unity";
        const string VariantDir = "Assets/Sidney/Resources/PlayerModels";
        const string CatalogPath = "Assets/Sidney/Resources/SidCharacterCatalog.asset";
        const string PortraitDir = "Assets/Sidney/Resources/Portraits";
        const string ExpansionPrefabs = "Assets/Sidney/Expansion/Prefabs";
        const string ReportPath = "Reports/Sidney/Update2/wardrobe-install.txt";
        static readonly string[] Retired = { "hero_boy", "hero_girl" };
        static readonly List<string> Report = new List<string>();

        // what the player's animations, seat fitting, IK, snacks and first-person eye need
        static readonly HumanBodyBones[] Required = {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Head,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot };
        // the 1.7 m x 0.3 m CharacterController must suit the body (it is never resized)
        const float MinHeight = 0.7f, MaxHeight = 1.8f, MaxRadius = 0.6f, MaxFootGap = 0.25f;

        // the twenty townsfolk get friendly names and their outfits described (their seeded looks in make_characters.py folk(i))
        static readonly (string name, string outfit)[] Folk = {
            ("Oliver", "Sky-blue shirt, a smart vest and a proud moustache"), ("Arthur", "Tangerine tee, overall shorts and round glasses"),
            ("Clara", "Cream blouse and a swishy skirt"), ("Dot", "Straw hat, a buttercup top and reading glasses"),
            ("Edith", "A sunny dress under a cosy cardigan"), ("Mabel", "Lilac top, rolled trousers and a light jacket"),
            ("Sam", "Cream tee, cargo trousers and specs"), ("Lucy", "Rose-pink top and bouncy pigtails"),
            ("Ivy", "A lilac sundress"), ("Ben", "Sky-blue shirt and a weekend jacket"),
            ("George", "Sky-blue shirt and a harbour jacket"), ("Willow", "Beanie, a sage top and a vest"),
            ("Pip", "Rose-pink top and a baker's apron"), ("Nell", "Cornflower top and a summer skirt"),
            ("Margot", "Beret, a rose dress and a jacket"), ("Agnes", "Teal top with a garden apron"),
            ("Theo", "Peach tee and summer shorts"), ("Jamie", "Buttercup tee and easy trousers"),
            ("Frank", "Lilac shirt, a workshop apron and glasses"), ("Callum", "Lilac shirt, cargo trousers and a trim beard") };

        struct Measured { public float hips, bottom, top, radius; }

        [MenuItem("Sidney Harbor/Characters/Install wardrobe (Alex + catalog)")]
        public static void Install()
        {
            Report.Clear();
            Report.Add("SidneyWardrobe.Install " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var entries = BuildCatalog();
            InstallScene();
            if (Graphics()) RenderPortraits(false);
            else Report.Add("portraits: skipped (no graphics device; run SidneyWardrobe.RenderPortraits with -force-d3d11)");
            WriteReport();
            Debug.Log("SIDNEY_WARDROBE installed " + entries.Count(e => e.ok) + " wearable looks, " + entries.Count(e => !e.ok) + " excluded");
        }

        /// <summary>Only the scene part (Player, title stage, co-op prefabs = Alex), for SidneyHeroScene.Refresh.</summary>
        public static void SceneOnly() { Report.Clear(); InstallScene(); WriteReport(); }

        static bool Graphics() => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        // ------------------------------------------------------------ catalog + variants
        static List<SidCharacterCatalog.Entry> BuildCatalog()
        {
            if (!AssetDatabase.IsValidFolder(VariantDir)) AssetDatabase.CreateFolder("Assets/Sidney/Resources", "PlayerModels");
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SidneyCharacters.ControllerPath);
            if (!controller) throw new InvalidOperationException("Missing the player controller " + SidneyCharacters.ControllerPath);
            if (!SidneyCharacters.Clips().TryGetValue("Idle_Loop", out var idle)) throw new InvalidOperationException("Idle_Loop is needed to measure the bodies");
            var entries = new List<SidCharacterCatalog.Entry>();
            int n = 0;
            foreach (var (id, path) in Candidates())
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var e = Describe(id, prefab);
                if (Retired.Contains(id)) Exclude(e, "Leo and Mia are retired from play in Update 2.0 (their assets are kept as they are)");
                else if (id == "player") Exclude(e, "the tintable base body (six hairstyles, tinted materials) only works through SidLooks.Apply");
                else if (id == SidLooks.DefaultModel)
                {
                    // the protected starting hero is worn straight from the Player root: measured for the record, never excluded
                    if (Validate(prefab, idle, out var a, out var note)) { e.hipsHeight = Round(a.hips); e.height = Round(a.top - a.bottom); e.radius = Round(a.radius); }
                    e.groundOffset = prefab ? Round(prefab.GetComponent<SidCharacter>().standingHeightOffset) : 0;
                    e.ok = true; e.resource = ""; e.reason = "built into the Player" + (note != null ? " (measurement note: " + note + ")" : "");
                }
                else if (Validate(prefab, idle, out var m, out var why))
                {
                    e.hipsHeight = Round(m.hips); e.height = Round(m.top - m.bottom); e.radius = Round(m.radius);
                    e.groundOffset = Round(0.005f - m.bottom);
                    e.ok = true;
                    WriteVariant(prefab, id, e, controller); e.resource = "PlayerModels/" + id; e.reason = "";
                }
                else Exclude(e, why);
                entries.Add(e);
                Report.Add((e.ok ? "  wear    " : "  exclude ") + id.PadRight(14) + (e.ok ? e.group + " · " + e.displayName + " · hips " + e.hipsHeight + " m, height " + e.height + " m, radius " + e.radius + " m, ground offset " + e.groundOffset : e.reason));
                if (++n % 8 == 0) { EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect(); }
            }
            // humanoid-looking models that are not character prefabs at all, so a reader knows why they're missing
            foreach (var f in Directory.Exists("Assets/Harbor/Resources/Characters") ? Directory.GetFiles("Assets/Harbor/Resources/Characters", "*.fbx") : new string[0])
            {
                var importer = AssetImporter.GetAtPath(f.Replace('\\', '/')) as ModelImporter;
                if (importer && importer.animationType == ModelImporterAnimationType.Human) continue;
                var e = new SidCharacterCatalog.Entry { id = Path.GetFileNameWithoutExtension(f), displayName = Path.GetFileNameWithoutExtension(f), group = SidCharacterCatalog.Visitors };
                Exclude(e, "Generic rig with baked clips (re-import it as Humanoid and give it a SidCharacter prefab to wear it)");
                entries.Add(e); Report.Add("  exclude " + e.id.PadRight(14) + e.reason);
            }
            entries = Order(entries);
            // variants of looks that are no longer wearable go away (they are generated, never hand-made)
            foreach (var f in Directory.GetFiles(VariantDir, "*.prefab"))
            {
                string id = Path.GetFileNameWithoutExtension(f);
                if (!entries.Any(e => e.ok && e.id == id && !string.IsNullOrEmpty(e.resource))) { AssetDatabase.DeleteAsset(f.Replace('\\', '/')); Report.Add("  removed stale variant " + id); }
            }
            var cat = AssetDatabase.LoadAssetAtPath<SidCharacterCatalog>(CatalogPath);
            if (!cat) { cat = ScriptableObject.CreateInstance<SidCharacterCatalog>(); AssetDatabase.CreateAsset(cat, CatalogPath); }
            cat.entries = entries;
            EditorUtility.SetDirty(cat);
            AssetDatabase.SaveAssets();
            Report.Add("catalog: " + entries.Count(e => e.ok) + " wearable, " + entries.Count(e => !e.ok) + " excluded -> " + CatalogPath);
            return entries;
        }

        /// <summary>Every prefab that is a character: the cast/townsfolk/heroes folder, plus the expansion's people
        /// (vehicles, boats and the cottage there are not characters; Buddy is reported as an animal).</summary>
        static IEnumerable<(string id, string path)> Candidates()
        {
            foreach (var f in Directory.GetFiles(SidneyCharacters.PrefabDir, "*.prefab").OrderBy(f => f, StringComparer.Ordinal))
                yield return (Path.GetFileNameWithoutExtension(f), f.Replace('\\', '/'));
            if (!Directory.Exists(ExpansionPrefabs)) yield break;
            foreach (var f in Directory.GetFiles(ExpansionPrefabs, "*.prefab").OrderBy(f => f, StringComparer.Ordinal))
            {
                string path = f.Replace('\\', '/'), id = Path.GetFileNameWithoutExtension(f);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go && (go.GetComponent<SidCharacter>() || id == "buddy")) yield return (id, path);
            }
        }

        static SidCharacterCatalog.Entry Describe(string id, GameObject prefab)
        {
            var ch = prefab ? prefab.GetComponent<SidCharacter>() : null;
            var e = new SidCharacterCatalog.Entry { id = id, portrait = File.Exists(PortraitDir + "/" + id + ".png") ? "Portraits/" + id : "" };
            var person = SidCast.Get(id);
            int folk = id.StartsWith("folk_") && int.TryParse(id.Substring(5), out var k) ? k : -1;
            if (id == SidLooks.DefaultModel) { e.displayName = e.fullName = SidLooks.Heroes[0].name; e.role = "Coastal explorer"; e.group = SidCharacterCatalog.Explorers; }
            else if (Retired.Contains(id)) { e.displayName = e.fullName = id == "hero_boy" ? "Leo" : "Mia"; e.group = SidCharacterCatalog.Explorers; }
            else if (person != null) { e.displayName = person.first; e.fullName = person.name; e.role = person.role; e.group = SidCharacterCatalog.Neighbours; }
            else if (folk >= 0 && folk < Folk.Length) { e.displayName = e.fullName = Folk[folk].name; e.role = Folk[folk].outfit; e.group = SidCharacterCatalog.Townsfolk; }
            else
            {
                string shown = ch && !string.IsNullOrEmpty(ch.displayName) && ch.displayName != id ? ch.displayName : Pretty(id);
                e.displayName = e.fullName = shown; e.role = "A visitor to Sidney"; e.group = SidCharacterCatalog.Visitors;
            }
            return e;
        }
        static string Pretty(string id) => string.Join(" ", id.Split('_', '-').Where(s => s.Length > 0).Select(s => char.ToUpperInvariant(s[0]) + s.Substring(1)));
        static void Exclude(SidCharacterCatalog.Entry e, string why) { e.ok = false; e.reason = why; e.resource = ""; }
        static float Round(float v) => Mathf.Round(v * 1000f) / 1000f;

        /// <summary>Display order: Alex, the neighbours as SidCast lists them, the townsfolk by number, then visitors.</summary>
        static List<SidCharacterCatalog.Entry> Order(List<SidCharacterCatalog.Entry> all)
        {
            int Rank(SidCharacterCatalog.Entry e)
            {
                if (e.id == SidLooks.DefaultModel) return 0;
                int cast = SidCast.People.FindIndex(p => p.id == e.id);
                if (cast >= 0) return 1000 + cast;
                if (e.id.StartsWith("folk_") && int.TryParse(e.id.Substring(5), out var k)) return 2000 + k;
                return e.group == SidCharacterCatalog.Explorers ? 10 : 3000;
            }
            return all.OrderBy(e => e.ok ? 0 : 1).ThenBy(Rank).ThenBy(e => e.id, StringComparer.Ordinal).ToList();
        }

        /// <summary>A valid humanoid with every required bone, measured in the shared idle: height, reach and where the
        /// feet are, so the 1.7 m capsule suits it and the feet can be put on the ground.</summary>
        static bool Validate(GameObject prefab, AnimationClip idle, out Measured m, out string why)
        {
            m = default; why = null;
            if (!prefab) { why = "the prefab could not be loaded"; return false; }
            var ch = prefab.GetComponent<SidCharacter>();
            var an = prefab.GetComponent<Animator>();
            if (!ch) { why = "an animal or prop: no SidCharacter"; return false; }
            if (!an || !an.avatar) { why = "no Animator avatar"; return false; }
            if (!an.avatar.isValid || !an.avatar.isHuman) { why = "Generic or invalid rig (needs a valid Humanoid avatar)"; return false; }
            var map = an.avatar.humanDescription.human.ToDictionary(h => h.humanName, h => h.boneName);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var bones = go.GetComponentsInChildren<Transform>(true);
                var live = go.GetComponent<Animator>();
                AnimationMode.StartAnimationMode(); AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(go, idle, 0.4f);
                AnimationMode.EndSampling();
                // the bound animator answers directly; the avatar's own bone map is the fallback
                Transform Bone(HumanBodyBones b) => (live ? live.GetBoneTransform(b) : null)
                    ?? (map.TryGetValue(HumanTrait.BoneName[(int)b], out var name) ? bones.FirstOrDefault(t => t.name == name) : null);
                foreach (var b in Required) if (!Bone(b)) { why = "missing the " + b + " bone"; return false; }
                float bottom = float.PositiveInfinity, top = float.NegativeInfinity, radius = 0;
                foreach (var skin in go.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!skin.sharedMesh) continue;
                    var baked = new Mesh();
                    skin.BakeMesh(baked, true);
                    var toWorld = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                    foreach (var v in baked.vertices)
                    {
                        var p = toWorld.MultiplyPoint3x4(v);
                        bottom = Mathf.Min(bottom, p.y); top = Mathf.Max(top, p.y); radius = Mathf.Max(radius, new Vector2(p.x, p.z).magnitude);
                    }
                    Object.DestroyImmediate(baked);
                }
                var hips = Bone(HumanBodyBones.Hips);
                m = new Measured { hips = hips ? hips.position.y : 0, bottom = bottom, top = top, radius = radius };
                if (float.IsInfinity(bottom)) { why = "no skinned mesh to wear"; return false; }
                float height = top - bottom;
                if (height < MinHeight || height > MaxHeight) { why = "height " + height.ToString("0.00") + " m does not suit the player's 1.7 m capsule"; return false; }
                if (radius > MaxRadius) { why = "reaches " + radius.ToString("0.00") + " m sideways in the idle pose (the player is 0.3 m wide)"; return false; }
                if (Mathf.Abs(bottom) > MaxFootGap) { why = "feet are " + bottom.ToString("0.00") + " m from the ground in the idle pose"; return false; }
                return true;
            }
            finally
            {
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>Create or refresh Resources/PlayerModels/&lt;id&gt; as a variant of the source prefab: the player's
        /// controller, no root motion, its measured ground offset, never an NPC.  A variant whose base is no longer
        /// the source (a re-imported model) is made again.</summary>
        static void WriteVariant(GameObject source, string id, SidCharacterCatalog.Entry e, RuntimeAnimatorController controller)
        {
            string path = VariantDir + "/" + id + ".prefab";
            if (File.Exists(path))
            {
                var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var basePrefab = existing ? PrefabUtility.GetCorrespondingObjectFromSource(existing) : null;
                if (!basePrefab || AssetDatabase.GetAssetPath(basePrefab) != AssetDatabase.GetAssetPath(source)) { AssetDatabase.DeleteAsset(path); Report.Add("  remade variant " + id + " (its base changed)"); }
            }
            bool fresh = !File.Exists(path);
            var root = fresh ? (GameObject)PrefabUtility.InstantiatePrefab(source) : PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = id;
                var ch = root.GetComponent<SidCharacter>();
                ch.castId = id; ch.displayName = e.displayName; ch.standingHeightOffset = e.groundOffset; ch.lookTarget = null; ch.lookWeight = 0;
                var an = root.GetComponent<Animator>();
                an.runtimeAnimatorController = controller; an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                ch.animator = an;
                ch.npc = false;                                // a worn body is never an NPC (no NPC grounding / foot planting)
                PrefabUtility.SaveAsPrefabAsset(root, path, out bool ok);
                if (!ok) throw new InvalidOperationException("Could not save the wardrobe variant " + path);
            }
            finally
            {
                if (fresh) Object.DestroyImmediate(root); else PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ------------------------------------------------------------ the saved scene
        /// <summary>The Player root and the title stage carry Alex only; co-op avatars fall back to Alex.</summary>
        static void InstallScene()
        {
            var alexPrefab = SidneyCharacters.Prefab(SidLooks.DefaultModel);
            if (!alexPrefab) throw new InvalidOperationException("Missing " + SidneyCharacters.PrefabDir + "/" + SidLooks.DefaultModel + ".prefab");
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var player = Object.FindAnyObjectByType<SidPlayer>(FindObjectsInactive.Include);
            if (!player) throw new InvalidOperationException("The saved scene has no Player (run SidneyGameBuilder.TownOnly first)");
            var alex = InstallPlayer(player, alexPrefab);
            var stage = Object.FindAnyObjectByType<SidMenuStage>(FindObjectsInactive.Include);
            if (!stage) throw new InvalidOperationException("The saved scene has no title stage (SidMenuStage)");
            SidneyCozyTown.ConfigureTitleHeroes(stage);
            var net = Object.FindAnyObjectByType<SidNet>(FindObjectsInactive.Include);
            if (!net) throw new InvalidOperationException("The saved scene has no SidNet");
            net.heroPrefabs = new[] { alexPrefab };
            EditorUtility.SetDirty(player); EditorUtility.SetDirty(stage); EditorUtility.SetDirty(net);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Report.Add("scene: Player carries " + string.Join(", ", player.heroes.Select(h => h.castId)) + " (body " + alex.castId + "); title displays "
                + string.Join(", ", stage.heroes.Select(h => h.castId)) + "; co-op hero prefabs " + string.Join(", ", net.heroPrefabs.Select(p => p.name)));
        }

        /// <summary>Alex is the Player's only built-in body: other bodies directly under the root (Leo, Mia, a stray
        /// base body) are removed from the scene; their prefabs and art are not touched.  Also used by the builder.</summary>
        public static SidCharacter InstallPlayer(SidPlayer player, GameObject alexPrefab)
        {
            SidCharacter alex = null;
            foreach (var c in player.GetComponentsInChildren<SidCharacter>(true).ToList())
            {
                if (c.transform.parent != player.transform) continue;
                if (c.castId == SidLooks.DefaultModel && !alex) { alex = c; continue; }
                Report.Add("  removed the Player's " + c.castId + " body");
                Object.DestroyImmediate(c.gameObject);
            }
            if (!alex)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(alexPrefab, player.transform);
                alex = go.GetComponent<SidCharacter>();
            }
            var an = alex.animator;
            if (!an || !an.avatar || !an.avatar.isValid || !an.avatar.isHuman || !an.runtimeAnimatorController)
                throw new InvalidOperationException(SidLooks.DefaultModel + " needs a valid humanoid avatar and controller");
            alex.gameObject.SetActive(true);
            player.heroes = new[] { alex }; player.body = alex;
            return alex;
        }

        // ------------------------------------------------------------ portraits
        /// <summary>Render the portraits the wardrobe is missing (the townsfolk have none): 256 px, compressed, in the
        /// studio look of the neighbours' portraits.  Existing portraits are never redrawn (the heroes' are protected).
        /// Needs a graphics device (-force-d3d11); without one it only says so.</summary>
        [MenuItem("Sidney Harbor/Characters/Render missing wardrobe portraits")]
        public static void RenderPortraits() => RenderPortraits(true);

        static void RenderPortraits(bool standalone)
        {
            if (standalone) { Report.Clear(); Report.Add("SidneyWardrobe.RenderPortraits " + DateTime.Now.ToString("yyyy-MM-dd HH:mm")); }
            if (!Graphics()) { Report.Add("portraits: skipped (no graphics device)"); if (standalone) WriteReport(); Debug.Log("SIDNEY_WARDROBE portraits skipped: no graphics device"); return; }
            var cat = AssetDatabase.LoadAssetAtPath<SidCharacterCatalog>(CatalogPath);
            if (!cat) throw new InvalidOperationException("Run SidneyWardrobe.Install first (no catalog)");
            var missing = cat.entries.Where(e => e.ok && !e.id.StartsWith("hero") && !File.Exists(PortraitDir + "/" + e.id + ".png")).ToList();
            if (missing.Count > 0)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var cam = SidneyLook.Setup(null);
                SidneyLook.SetTime(14f); RenderSettings.fog = false;
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(x => x.type == LightType.Directional)) l.intensity *= 0.72f;
                RenderSettings.ambientSkyColor *= 0.72f; RenderSettings.ambientEquatorColor *= 0.72f; RenderSettings.ambientGroundColor *= 0.72f;
                SidneyCharacters.Clips().TryGetValue("Idle_Loop", out var idle);
                Directory.CreateDirectory(PortraitDir);
                foreach (var e in missing)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VariantDir + "/" + e.id + ".prefab");
                    if (!prefab) continue;
                    string file = PortraitDir + "/" + e.id + ".png";
                    Portrait(cam, prefab, idle, file);
                    var importer = (TextureImporter)AssetImporter.GetAtPath(file);
                    importer.textureType = TextureImporterType.Default; importer.mipmapEnabled = false; importer.alphaIsTransparency = false;
                    importer.maxTextureSize = 256; importer.textureCompression = TextureImporterCompression.Compressed; importer.isReadable = false;
                    importer.SaveAndReimport();
                    Report.Add("  portrait " + e.id);
                }
            }
            // the new scene and the reimports above can unload the catalog asset: load it again before writing to it
            cat = AssetDatabase.LoadAssetAtPath<SidCharacterCatalog>(CatalogPath);
            foreach (var e in cat.entries) if (e.ok && string.IsNullOrEmpty(e.portrait) && File.Exists(PortraitDir + "/" + e.id + ".png")) e.portrait = "Portraits/" + e.id;
            EditorUtility.SetDirty(cat); AssetDatabase.SaveAssets();
            Report.Add("portraits: " + missing.Count + " rendered");
            if (standalone) WriteReport();
        }

        static void Portrait(Camera cam, GameObject prefab, AnimationClip idle, string file)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            RenderTexture rt = null; Texture2D tex = null;
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, 180, 0));
                if (idle) { AnimationMode.StartAnimationMode(); AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(go, idle, 0.4f); AnimationMode.EndSampling(); }
                var head = go.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                var hp = (head ? head.position + Vector3.up * 0.2f : new Vector3(0, 1.2f, 0)) + Vector3.up * 0.1f;      // the same framing as the neighbours' portraits
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = SidUI.Hex("#E9DFCB");
                cam.transform.position = hp + new Vector3(0.22f, 0.02f, -1.75f); cam.transform.LookAt(hp - Vector3.up * 0.08f); cam.fieldOfView = 30;
                rt = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
                cam.targetTexture = rt; cam.Render(); cam.Render();
                RenderTexture.active = rt;
                tex = new Texture2D(256, 256, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); tex.Apply();
                File.WriteAllBytes(file, tex.EncodeToPNG());
                AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceUpdate);
            }
            finally
            {
                RenderTexture.active = null; cam.targetTexture = null;
                if (rt) Object.DestroyImmediate(rt); if (tex) Object.DestroyImmediate(tex);
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
                Object.DestroyImmediate(go);
            }
        }

        static void WriteReport()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllLines(ReportPath, Report);
            foreach (var l in Report) Debug.Log("SIDNEY_WARDROBE " + l);
        }
    }
}
