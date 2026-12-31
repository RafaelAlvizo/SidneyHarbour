using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Import rules for the v0.4 Sidney art (Assets/Sidney).</summary>
    public class SidneyAssetPostprocessor : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Sidney/")) return;
            var t = (TextureImporter)assetImporter;
            string n = Path.GetFileNameWithoutExtension(assetPath);
            // Character creation (Tools/prepare_character_closet.py, SidneyAvatars.Install): its own rules, nothing below applies
            if (assetPath.Contains("/Avatars/"))
            {
                t.textureCompression = TextureImporterCompression.Compressed; t.isReadable = false; t.wrapMode = TextureWrapMode.Clamp;
                if (assetPath.Contains("/Resources/Avatars/"))
                {
                    // tile pictures and the customisation screen's background: shown 1:1 on the screen
                    bool tile = assetPath.Contains("/Thumbs/");
                    t.textureType = TextureImporterType.Default; t.sRGBTexture = true; t.mipmapEnabled = false; t.npotScale = TextureImporterNPOTScale.None;
                    t.maxTextureSize = tile ? 512 : 2048; t.alphaIsTransparency = tile; t.alphaSource = tile ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                    t.filterMode = FilterMode.Bilinear; t.anisoLevel = 1;
                    return;
                }
                bool normal = n.EndsWith("_normal"), mask = n.EndsWith("_mask"), hair = assetPath.Contains("/Avatars/Hair/");
                t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; t.sRGBTexture = !normal && !mask;
                // (a character's mask keeps its alpha: RGB = skin, iris, hair, alpha = 1 - beard; it is as large as the
                // painted colour, so the edge of an iris or a hairline is as sharp as the paint)
                bool whole = assetPath.Contains("/Avatars/Characters/");
                t.mipmapEnabled = true; t.filterMode = FilterMode.Trilinear; t.anisoLevel = 4;
                t.alphaSource = mask && whole ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None; t.alphaIsTransparency = false;
                t.maxTextureSize = (normal || mask || hair) && !(mask && whole) ? 1024 : 2048;      // the body's painted colour carries the face
                return;
            }
            t.mipmapEnabled = true; t.anisoLevel = 8; t.filterMode = FilterMode.Trilinear;
            t.maxTextureSize = 2048;
            if (n.EndsWith("_N") || n.Contains("Normal")) { t.textureType = TextureImporterType.NormalMap; t.sRGBTexture = false; }
            if (n.StartsWith("T_Cloud")) { t.sRGBTexture = false; t.wrapMode = TextureWrapMode.Repeat; }
            if (n.StartsWith("T_Fabric")) { t.sRGBTexture = false; t.wrapMode = TextureWrapMode.Repeat; t.maxTextureSize = 512; }
            if (n.StartsWith("T_Skin")) { t.maxTextureSize = 2048; t.textureCompression = TextureImporterCompression.CompressedHQ; t.wrapMode = TextureWrapMode.Clamp; }
            if (n.StartsWith("T_Eye")) { t.wrapMode = TextureWrapMode.Clamp; t.maxTextureSize = 256; }
            if (n == "T_RoadPaint" || n.StartsWith("T_Leaf") || n.StartsWith("T_Foliage") || n.StartsWith("T_Hair"))
            { t.alphaIsTransparency = true; t.alphaSource = TextureImporterAlphaSource.FromInput; t.mipMapsPreserveCoverage = true; t.alphaTestReferenceValue = .45f; }
            if (n == "T_Signs" || n.StartsWith("T_Map")) { t.maxTextureSize = 4096; t.textureCompression = TextureImporterCompression.CompressedHQ; }
            if (assetPath.Contains("/UI/")) { t.textureType = TextureImporterType.Sprite; t.mipmapEnabled = false; t.maxTextureSize = 2048; }
            // Harbor Arcade attract screens: crisp pixel art (no blur between pixels, no mips smearing the frames together)
            if (assetPath.Contains("/Arcade/Screens/")) { t.filterMode = FilterMode.Point; t.mipmapEnabled = false; t.anisoLevel = 0; t.textureCompression = TextureImporterCompression.Uncompressed; t.wrapMode = TextureWrapMode.Clamp; }
            if (n == "T_ArcadeGlow") { t.alphaIsTransparency = true; t.wrapMode = TextureWrapMode.Clamp; t.maxTextureSize = 128; }
            // Restaurant & Bar: packed metallic (R) / smoothness (A) maps are data, the beam cone is an alpha shape, the
            // sign and chalkboards stay crisp
            if (n.EndsWith("_MS")) { t.sRGBTexture = false; t.alphaSource = TextureImporterAlphaSource.FromInput; }
            if (n == "T_RestBeam") { t.alphaIsTransparency = true; t.wrapMode = TextureWrapMode.Clamp; t.maxTextureSize = 256; }
            if (n == "T_RestSign" || n.StartsWith("T_RestMenu") || n.StartsWith("T_RestStage")) { t.wrapMode = TextureWrapMode.Clamp; t.textureCompression = TextureImporterCompression.CompressedHQ; }
            // Morning Tide Coffee House: the sign, the menu and the chalkboard stay crisp, nothing tiles
            if (n == "T_CafeSign" || n == "T_CafeMenu" || n == "T_CafeAFrame" || n.StartsWith("T_CafeWindow") || n.StartsWith("T_CafePainting")) { t.wrapMode = TextureWrapMode.Clamp; t.textureCompression = TextureImporterCompression.CompressedHQ; }
            // Harbor Arcade minigames (Part 2): scenes, notion cut-outs and emoji, loaded as UI sprites (Resources.Load<Sprite>)
            if (assetPath.Contains("/Resources/ArcadeGames/"))
            {
                t.textureType = TextureImporterType.Sprite; t.spriteImportMode = SpriteImportMode.Single; t.mipmapEnabled = false;
                t.alphaIsTransparency = true; t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear; t.anisoLevel = 1;
                t.maxTextureSize = assetPath.Contains("/Scenes/") ? 2048 : 512;
                t.textureCompression = assetPath.Contains("/Scenes/") ? TextureImporterCompression.Compressed : TextureImporterCompression.CompressedHQ;
            }
            // House chores: painted scenes, cut-outs, rendered web pieces and emoji, loaded as UI sprites
            if (assetPath.Contains("/Resources/HouseChores/"))
            {
                t.textureType = TextureImporterType.Sprite; t.spriteImportMode = SpriteImportMode.Single; t.mipmapEnabled = false;
                t.alphaIsTransparency = true; t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear; t.anisoLevel = 1;
                t.maxTextureSize = 2048; t.npotScale = TextureImporterNPOTScale.None;
                t.textureCompression = assetPath.EndsWith(".jpg") ? TextureImporterCompression.Compressed : TextureImporterCompression.CompressedHQ;
            }
            // Morning Tide's coffee bar (the café cashier job): drawn pieces loaded as UI sprites (SidCoffeeArt)
            // the Department Store's checkout (SidCheckoutArt) and the library's front desk (SidLibraryDeskArt)
            if (assetPath.Contains("/Resources/CoffeeBar/") || assetPath.Contains("/Resources/Checkout/") || assetPath.Contains("/Resources/LibraryDesk/"))
            {
                t.textureType = TextureImporterType.Sprite; t.spriteImportMode = SpriteImportMode.Single; t.mipmapEnabled = false;
                t.alphaIsTransparency = true; t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear; t.anisoLevel = 1;
                t.maxTextureSize = 2048; t.npotScale = TextureImporterNPOTScale.None; t.textureCompression = TextureImporterCompression.CompressedHQ;
            }
            // Mystery Club: Maria and the role pictures (the concept deck's art), the backdrops and the prop renders,
            // shown as UI pictures at their own size (SidMysteryArt.Art)
            if (assetPath.Contains("/Resources/MysteryClub/Art/"))
            {
                t.textureType = TextureImporterType.Sprite; t.spriteImportMode = SpriteImportMode.Single; t.mipmapEnabled = false;
                t.alphaIsTransparency = true; t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear; t.anisoLevel = 1;
                t.maxTextureSize = 2048; t.npotScale = TextureImporterNPOTScale.None;
                t.textureCompression = assetPath.EndsWith(".jpg") ? TextureImporterCompression.Compressed : TextureImporterCompression.CompressedHQ;
            }
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/Sidney/")) return;
            var m = (ModelImporter)assetImporter;
            bool character = assetPath.Contains("/Characters/") || assetPath.Contains("/Animations/")
                || (assetPath.Contains("/Expansion/") && SidneyHarbor.Game.SidExpansionNeighbors.Ids.Contains(Path.GetFileNameWithoutExtension(assetPath)))
                || assetPath.Contains("/Avatars/Bodies/");          // the created-character bodies (SidneyAvatars.Install maps their bones)
            m.importCameras = false; m.importLights = false; m.importVisibility = false;
            m.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            m.importTangents = ModelImporterTangents.CalculateMikk;
            m.importNormals = ModelImporterNormals.Import;
            m.indexFormat = ModelImporterIndexFormat.Auto;
            m.meshCompression = ModelImporterMeshCompression.Off;
            // town chunks are readable so the v0.7 rebuild can cut replaced buildings out of the merged meshes
            m.isReadable = assetPath.Contains("/Town/Collision") || (assetPath.Contains("/Town/Sidney_") && !assetPath.Contains("Land") && !assetPath.Contains("Backdrop"));
            // the houses players own: painted by their vertex colours (SidHouseFront)
            if (Array.IndexOf(SidneyHarbor.Game.SidHouseFront.Kits, Path.GetFileNameWithoutExtension(assetPath)) >= 0) m.isReadable = true;
            m.useFileScale = true; m.globalScale = 1;
            m.bakeAxisConversion = true;
            m.importBlendShapes = assetPath.EndsWith("/hero_explorer.fbx");
            if (!character)
            {
                m.importAnimation = false;
                // hairstyles keep their skin (long hair has a bone that hangs with the chest); nothing else has one
                bool hair = assetPath.Contains("/Avatars/Hair/");
                m.animationType = hair ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
                if (hair) { m.avatarSetup = ModelImporterAvatarSetup.NoAvatar; m.optimizeGameObjects = false; }
                m.addCollider = false;
            }
            else
            {
                m.animationType = ModelImporterAnimationType.Human;
                m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                m.optimizeGameObjects = false;
                m.importAnimation = assetPath.Contains("/Animations/");
                m.materialImportMode = assetPath.Contains("/Animations/") ? ModelImporterMaterialImportMode.None : ModelImporterMaterialImportMode.ImportStandard;
                m.importNormals = ModelImporterNormals.Import;
                m.addCollider = false;
            }
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Sidney/Resources/Audio/")) return;
            var a = (AudioImporter)assetImporter;
            string n = Path.GetFileNameWithoutExtension(assetPath);
            var s = a.defaultSampleSettings;
            if (n.StartsWith("music")) { s.loadType = AudioClipLoadType.Streaming; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.6f; }
            else if (n.StartsWith("amb")) { s.loadType = AudioClipLoadType.CompressedInMemory; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.5f; }
            else { s.loadType = AudioClipLoadType.DecompressOnLoad; s.compressionFormat = AudioCompressionFormat.ADPCM; }
            a.defaultSampleSettings = s;
            a.forceToMono = n.StartsWith("step") || n.StartsWith("ui_");
        }

        void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith("Assets/Sidney/Animations/")) return;
            var m = (ModelImporter)assetImporter;
            var clips = m.defaultClipAnimations;
            foreach (var c in clips)
            {
                bool loop = c.name.Contains("Loop") || c.name.Contains("_Idle") || c.name.EndsWith("Idle") || c.name.Contains("Kneeling") || c.name.StartsWith("SH_Loop");
                c.loopTime = loop; c.loopPose = loop;
                c.lockRootRotation = true; c.lockRootHeightY = true; c.lockRootPositionXZ = true;
                c.keepOriginalOrientation = true; c.keepOriginalPositionY = true; c.keepOriginalPositionXZ = true;
            }
            m.clipAnimations = clips;
        }
    }

    [Serializable] public class SidneyMaterialRow { public string name, texture, normal, kind; public float[] color; public float smoothness, metallic; }
    [Serializable] public class SidneyMaterialTable { public SidneyMaterialRow[] materials; }

    public static class SidneyMaterials
    {
        public const string Folder = "Assets/Sidney/Materials";
        public static readonly Dictionary<string, Material> All = new Dictionary<string, Material>();

        public static Texture2D FindTexture(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var root in new[] { "Assets/Sidney", "Assets/Harbor" })
            {
                if (!AssetDatabase.IsValidFolder(root)) continue;
                foreach (var guid in AssetDatabase.FindAssets(name + " t:Texture2D", new[] { root }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    if (Path.GetFileNameWithoutExtension(p) == name) return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                }
            }
            Debug.LogWarning("Sidney texture not found: " + name);
            return null;
        }

        static Material Get(string name, string shader)
        {
            Directory.CreateDirectory(Folder);
            string path = Folder + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader);
            if (!sh) { Debug.LogError("Missing shader " + shader); sh = Shader.Find("Standard"); }
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else m.shader = sh;
            m.name = name; m.enableInstancing = true;
            return m;
        }

        public static void Build()
        {
            AssetDatabase.Refresh();
            All.Clear();
            var json = Resources.Load<TextAsset>("sidney_materials");
            if (!json) throw new Exception("sidney_materials.json missing");
            var table = JsonUtility.FromJson<SidneyMaterialTable>(json.text);
            foreach (var r in table.materials)
            {
                Material m;
                var c = r.color != null && r.color.Length >= 3 ? new Color(r.color[0], r.color[1], r.color[2], 1) : Color.white;
                switch (r.kind)
                {
                    case "window":
                        m = Get(r.name, "Sidney/Window"); m.SetTexture("_RoomAtlas", FindTexture("T_RoomAtlas")); m.SetFloat("_Shop", 0); break;
                    case "shopwindow":
                        m = Get(r.name, "Sidney/Window"); m.SetTexture("_RoomAtlas", FindTexture("T_RoomAtlas")); m.SetTexture("_ShopAtlas", FindTexture("T_ShopAtlas"));
                        m.SetFloat("_Shop", 1); m.SetFloat("_Depth", 1.6f); break;
                    case "glass":
                        m = Get(r.name, "Sidney/Glass"); m.SetColor("_Color", new Color(.62f, .78f, .8f, .18f)); break;
                    case "water":
                        m = Get(r.name, "Sidney/Water"); m.SetTexture("_NormalMap", FindTexture("T_WaterNormal")); break;
                    case "foliage":
                        m = Get(r.name, "Sidney/Foliage"); m.SetTexture("_MainTex", FindTexture(r.texture)); m.SetColor("_Color", c); break;
                    case "backdrop":
                        m = Get(r.name, "Sidney/Backdrop"); break;
                    case "decal":
                        m = Get(r.name, "Sidney/Decal"); m.SetTexture("_MainTex", FindTexture(r.texture)); m.SetColor("_Color", c); break;
                    default:
                        m = Get(r.name, "Sidney/Lit");
                        var tex = FindTexture(r.texture);
                        m.SetTexture("_MainTex", tex);
                        m.SetColor("_Color", c);
                        var nrm = FindTexture(r.normal);
                        m.SetTexture("_BumpMap", nrm);
                        m.SetFloat("_BumpScale", nrm ? .9f : 0f);
                        m.SetFloat("_Glossiness", r.smoothness);
                        m.SetFloat("_Metallic", r.metallic);
                        m.SetFloat("_AOStrength", 1);
                        if (r.kind == "emissive") { m.SetColor("_EmissionColor", new Color(3.2f, 2.3f, 1.3f)); m.SetFloat("_NightOnly", 1); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
                        if (r.kind == "sign") m.SetFloat("_BumpScale", 0);
                        m.SetFloat("_Macro", r.kind == "macro" ? 1f : 0f);
                        if (r.kind == "macro") m.SetTexture("_MacroTex", FindTexture("T_CloudNoise"));
                        break;
                }
                Cozy(m, r.name, r.kind);
                EditorUtility.SetDirty(m);
                All[r.name] = m;
            }
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------ cozy palette
        // sRGB colour, weight (how strongly it replaces the texture's own colour), lift (darks raised)
        static readonly Dictionary<string, (string hex, float w, float lift)> Palette = new Dictionary<string, (string, float, float)>
        {
            { "M_Asphalt", ("#7C8399", .88f, .08f) }, { "M_Concrete", ("#D9CFBE", .85f, .1f) }, { "M_ConcreteSmooth", ("#E2D8C7", .8f, .1f) },
            { "M_Pavers", ("#E9CDAA", .78f, .1f) }, { "M_Cobble", ("#D3C3AF", .7f, .1f) },
            { "M_Grass", ("#7CC24F", .93f, .06f) }, { "M_Terrain", ("#84C457", .93f, .06f) }, { "M_Forest", ("#4F8E4A", .88f, .05f) },
            { "M_Sand", ("#F5E0B3", .85f, .1f) }, { "M_WetSand", ("#DDC79A", .8f, .18f) }, { "M_Gravel", ("#D2CABC", .7f, .1f) },
            { "M_ForestFloor", ("#A88F6C", .6f, .16f) }, { "M_Rock", ("#B9BCC6", .75f, .1f) },
            { "M_Plaster", ("#FFF7EA", .45f, .1f) }, { "M_Siding", ("#FFF9F0", .55f, .1f) }, { "M_BoardBatten", ("#FFF9F0", .55f, .1f) },
            { "M_Shingle", ("#F6E6CF", .5f, .1f) }, { "M_Brick", ("#DE8E74", .62f, .1f) }, { "M_RedBrick", ("#D47762", .62f, .1f) },
            { "M_Stone", ("#E2DCD2", .5f, .1f) }, { "M_Trim", ("#FFFFFF", .7f, .1f) },
            { "M_RoofAsphalt", ("#7E92BE", .8f, .18f) }, { "M_RoofMetal", ("#A3B9CF", .7f, .1f) }, { "M_RoofTile", ("#DE7D63", .75f, .18f) }, { "M_RoofFlat", ("#C3BCB0", .7f, .18f) },
            { "M_Wood", ("#CFA073", .6f, .18f) }, { "M_WoodDark", ("#946F55", .55f, .14f) }, { "M_WoodWarm", ("#DDAD7C", .55f, .18f) }, { "M_Floor", ("#D9A877", .5f, .18f) },
            { "M_Canvas", ("#F6EEE1", .5f, .1f) }, { "M_Bark", ("#8E6C55", .7f, .14f) }, { "M_ArbutusBark", ("#E8D2C0", 1f, .12f) },
            { "M_Hull", ("#FFFFFF", .5f, .1f) }, { "M_Interior", ("#FFF4E4", .5f, .1f) }, { "M_Upholstery", ("#F0E4D4", .3f, .1f) },
            { "M_Rubber", ("#2E3038", 0f, .03f) }, { "M_CarGlass", ("#2F3E52", .6f, .05f) }, { "M_Mirror", ("#DDE6EE", 0f, .1f) },
        };

        public static void Cozy(Material m, string name, string kind)
        {
            if (m.shader.name == "Sidney/Lit")
            {
                if (Palette.TryGetValue(name, out var p))
                {
                    ColorUtility.TryParseHtmlString(p.hex, out var c); c.a = p.w;
                    m.SetColor("_CozyColor", c); m.SetFloat("_Lift", p.lift);
                }
                else { m.SetColor("_CozyColor", new Color(1, 1, 1, 0)); m.SetFloat("_Lift", .1f); }
                m.SetFloat("_Detail", name.Contains("Brick") || name.Contains("Roof") || name.Contains("Shingle") || name.Contains("Siding") || name.Contains("Board") ? .4f : .25f);
                m.SetFloat("_Sat", 1.3f); m.SetFloat("_Fill", .1f); m.SetFloat("_Rim", .1f);
                if (name == "M_Grass" || name == "M_Terrain" || name == "M_Forest") { m.SetFloat("_Detail", .45f); m.SetFloat("_Sat", .92f); }
                if (name.Contains("Bark")) { m.SetFloat("_Detail", .2f); m.SetFloat("_Sat", 1.0f); }
                // storybook foliage: crowns keep their colour in shade, a touch less acid
                if (name == "M_LeafBlob") { m.SetFloat("_Fill", .2f); m.SetFloat("_Sat", 1.18f); }
                // arbutus: the trunk vertex colour already carries the red-orange, so a pale palette
                // colour and softer saturation give cinnamon rather than brick red (~#A47264)
                if (name == "M_ArbutusBark") m.SetFloat("_Sat", .55f);
                // Update 2.0 rain (SidWeather / Sidney/Lit): how much a surface darkens and shines when wet, and which collect puddles
                float wetResponse = name == "M_Grass" || name == "M_Terrain" || name == "M_Forest" ? .35f : name == "M_ForestFloor" ? .4f : name == "M_LeafBlob" ? .3f
                    : name == "M_Sand" ? .5f : name.Contains("Bark") ? .6f : name == "M_Canvas" ? .45f : name == "M_Wicker" ? .5f
                    : name == "M_Upholstery" || name == "M_Quilt" || name == "M_Rug" || name == "M_Lampshade" ? .4f : name == "M_Paper" ? .3f : name == "M_Bread" ? .2f
                    : name == "M_Emissive" || name == "M_LampGlow" || name == "M_FireGlow" || name == "M_CarLight" || name == "M_CarTail" || name == "M_Mirror" || name == "M_WaterStill" || name == "M_Collision" || name == "M_CarGlass" ? 0f : 1f;
                m.SetFloat("_WetResponse", wetResponse);
                m.SetFloat("_Puddles", name == "M_Asphalt" ? 1f : name == "M_Pavers" || name == "M_Cobble" ? .8f : name == "M_Gravel" ? .7f : 0f);
            }
            else if (m.shader.name == "Sidney/Water")
            {
                m.SetColor("_Deep", Hex("#1F78C0")); m.SetColor("_Shallow", Hex("#48C8D4"));
                m.SetFloat("_Smooth", .9f); m.SetFloat("_Strength", .45f); m.SetFloat("_Swell", .08f);
            }
            else if (m.shader.name == "Sidney/Glass") m.SetColor("_Color", new Color(.75f, .9f, .95f, .25f));
            else if (m.shader.name == "Sidney/Window") { m.SetColor("_Glass", Hex("#BFE3EC")); m.SetFloat("_Smooth", .9f); }
        }
        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        /// <summary>Point every embedded FBX material at the shared Sidney material with the same name.</summary>
        public static void Remap(string folder)
        {
            foreach (var path in Directory.GetFiles(folder, "*.fbx", SearchOption.AllDirectories))
            {
                string asset = path.Replace('\\', '/');
                var imp = AssetImporter.GetAtPath(asset) as ModelImporter;
                if (!imp) continue;
                bool changed = false;
                foreach (var mat in AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Material>())
                {
                    string n = mat.name;
                    if (All.TryGetValue(n, out var rep)) { imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), n), rep); changed = true; }
                }
                if (changed) imp.SaveAndReimport();
            }
        }
    }
}
