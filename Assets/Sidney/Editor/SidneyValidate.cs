using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Static integrity checks over the built scene and the Sidney prefabs (quality pass, Oct 2026):
    /// missing scripts, renderers without a mesh or with empty / missing material slots, shaders that failed to
    /// load, invalid humanoid avatars, extreme scales, opaque-looking renderers on transparent-queue materials,
    /// disabled renderers and colliders with degenerate sizes. Writes Reports/Sidney/QualityPass/validation.txt;
    /// the first line is "RESULT PASS" or "RESULT FAIL n".</summary>
    public static class SidneyValidate
    {
        [MenuItem("Sidney Harbor/Validate scene and prefabs")]
        public static void Run()
        {
            var rows = new List<string>(); int fail = 0;
            void Bad(string what) { rows.Add("FAIL " + what); fail++; }
            void Note(string what) => rows.Add("NOTE " + what);
            string Path(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }
            try
            {
                var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
                rows.Add("scene objects " + all.Count);
                // known translucent things: glass, water-ish fx, markers, signs, particles
                string[] translucentOk = { "Glass", "Window", "Marker", "Sign", "Fx", "Notes", "Rain", "Particle", "Bubble", "Shadow", "Glow", "Splash", "Smoke", "Butterfly" };
                int renderers = 0, missingScripts = 0, emptySlots = 0, noMesh = 0, badShader = 0, extremeScale = 0, transparentOdd = 0, disabled = 0, badColliders = 0;
                var oddTransparent = new HashSet<string>();
                foreach (var t in all)
                {
                    int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                    if (missing > 0) { missingScripts += missing; if (missingScripts <= 20) Bad("missing script on " + Path(t)); }
                    var s = t.lossyScale;
                    if (t.GetComponent<Renderer>() && (Mathf.Abs(s.x) < 0.005f || Mathf.Abs(s.y) < 0.005f || Mathf.Abs(s.z) < 0.005f || s.magnitude > 2000))
                    { extremeScale++; if (extremeScale <= 10) Note("extreme scale " + s + " on " + Path(t)); }
                }
                foreach (var r in all.SelectMany(t => t.GetComponents<Renderer>()))
                {
                    if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                    renderers++;
                    if (!r.enabled) disabled++;
                    var mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>() ? r.GetComponent<MeshFilter>().sharedMesh : null;
                    if (!(r is SkinnedMeshRenderer) && !r.GetComponent<MeshFilter>()) { }
                    else if (!mesh) { noMesh++; if (noMesh <= 20) Bad("renderer without mesh: " + Path(r.transform)); }
                    var mats = r.sharedMaterials;
                    if (mats.Length == 0 || mats.Any(m => !m)) { emptySlots++; if (emptySlots <= 20) Bad("empty material slot: " + Path(r.transform)); }
                    if (mesh && mats.Length > mesh.subMeshCount && !(r is SkinnedMeshRenderer)) Note("more materials than submeshes (extra passes): " + Path(r.transform));
                    foreach (var m in mats.Where(m => m))
                    {
                        if (!m.shader || !m.shader.isSupported || m.shader.name == "Hidden/InternalErrorShader") { badShader++; if (badShader <= 20) Bad("unsupported shader on " + m.name + " (" + Path(r.transform) + ")"); }
                        if (m.renderQueue >= 2950 && !translucentOk.Any(k => m.name.Contains(k) || r.name.Contains(k))) { transparentOdd++; oddTransparent.Add(m.name + " [" + m.shader.name + "]"); }
                    }
                }
                foreach (var c in all.SelectMany(t => t.GetComponents<Collider>()))
                {
                    if (c is BoxCollider b && (b.size.x <= 0 || b.size.y <= 0 || b.size.z <= 0)) { badColliders++; Bad("degenerate box collider " + Path(c.transform)); }
                    if (c is MeshCollider mc && !mc.sharedMesh) { badColliders++; Bad("mesh collider without mesh " + Path(c.transform)); }
                }
                foreach (var a in all.SelectMany(t => t.GetComponents<Animator>()))
                    if (a.avatar && (!a.avatar.isValid || (a.GetComponent<Game.SidCharacter>() && !a.avatar.isHuman))) Bad("invalid avatar on " + Path(a.transform));
                foreach (var n in oddTransparent) Note("transparent-queue material outside glass/fx: " + n);
                rows.Add("renderers " + renderers + ", disabled " + disabled + " (hidden until needed: interiors, LOD and night lights), missing scripts " + missingScripts + ", meshless " + noMesh +
                    ", empty material slots " + emptySlots + ", unsupported shaders " + badShader + ", extreme scales " + extremeScale + ", odd transparent " + transparentOdd + ", bad colliders " + badColliders);
                // prefabs
                int prefabs = 0;
                foreach (var path in Directory.GetFiles("Assets/Sidney", "*.prefab", SearchOption.AllDirectories))
                {
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\', '/')); if (!go) { Bad("prefab failed to load " + path); continue; }
                    prefabs++;
                    foreach (var t in go.GetComponentsInChildren<Transform>(true))
                        if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0) Bad("missing script in prefab " + path + " at " + t.name);
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                        if (r.sharedMaterials.Any(m => !m)) Bad("empty material slot in prefab " + path + " at " + r.name);
                    var anim = go.GetComponent<Animator>();
                    if (go.GetComponent<Game.SidCharacter>() && (!anim || !anim.avatar || !anim.avatar.isValid || !anim.avatar.isHuman)) Bad("character prefab without a valid humanoid: " + path);
                }
                rows.Add("prefabs checked " + prefabs);
                EnvironmentChecks(all, Bad, Note, rows, Path);
            }
            catch (Exception e) { Bad("EXCEPTION " + e); }
            rows.Insert(0, fail == 0 ? "RESULT PASS" : "RESULT FAIL " + fail);
            Directory.CreateDirectory("Reports/Sidney/QualityPass");
            File.WriteAllLines("Reports/Sidney/QualityPass/validation.txt", rows);
            Debug.Log("SIDNEY_VALIDATE " + rows[0]);
            // Update 2.0: a failed validation fails the pipeline step
            if (Application.isBatchMode) EditorApplication.Exit(fail == 0 ? 0 : 1);
        }

        /// <summary>Update 2.0 environment checks: foliage markers only on plants (the see-through buildings bug),
        /// kit buildings running into each other, coincident faces left in town meshes, the cottage's winding, rooms
        /// without a ceiling collider, renderers left shadows-only, balcony glass culling.</summary>
        static void EnvironmentChecks(List<Transform> all, Action<string> Bad, Action<string> Note, List<string> rows, Func<Transform, string> Path)
        {
            // foliage: every marked renderer is a plant, nothing under a building is marked
            int markers = 0, marked = 0, leafyNotFoliage = 0;
            foreach (var f in all.SelectMany(t => t.GetComponents<Game.SidFoliage>()))
            {
                markers++;
                if (Game.SidFoliage.UnderBuilding(f.transform)) { Bad("foliage marker on a building: " + Path(f.transform)); continue; }
                foreach (var r in f.Renderers)
                {
                    marked++;
                    if (!r) Bad("foliage marker with a missing renderer: " + Path(f.transform));
                    else if (!Game.SidFoliage.IsPlantRenderer(r)) Bad("foliage marker on a non-plant renderer (" + string.Join(", ", r.sharedMaterials.Where(m => m).Select(m => m.name)) + "): " + Path(r.transform));
                }
            }
            var markedSet = new HashSet<Renderer>(all.SelectMany(t => t.GetComponents<Game.SidFoliage>()).SelectMany(f => f.Renderers).Where(r => r));
            foreach (var r in all.SelectMany(t => t.GetComponents<MeshRenderer>()))
                if (!markedSet.Contains(r) && r.sharedMaterials.Any(m => m && (m.name.Contains("Leaf") || (m.shader && m.shader.name == "Sidney/Foliage")))) leafyNotFoliage++;
            if (markers == 0) Bad("no foliage markers in the scene (the camera's foliage fade falls back to its material rule)");
            rows.Add("foliage: " + markers + " markers, " + marked + " renderers; " + leafyNotFoliage + " renderers with a leaf material that are not foliage (buildings' flower boxes, planters, baskets: never faded)");
            // kit buildings must not run into each other
            var town = all.FirstOrDefault(t => t.name == "Sidney (town)");
            if (town)
            {
                var overlaps = SidneyRebuild.Overlaps(town, 0.05f);
                foreach (var (what, depth) in overlaps.OrderByDescending(o => o.depth).Take(25))
                    if (depth > 0.3f) Bad("buildings overlap by " + depth.ToString("F2") + " m: " + what); else Note("buildings touch, overlap " + depth.ToString("F2") + " m: " + what);
                rows.Add("building overlaps over 5 cm: " + overlaps.Count + " (over 30 cm: " + overlaps.Count(o => o.depth > 0.3f) + ")");
            }
            else Bad("town root 'Sidney (town)' missing");
            // geometry: coincident faces, open sheets, the cottage's winding
            var seen = new HashSet<Mesh>(); int coincident = 0, open = 0, meshes = 0;
            foreach (var mf in all.SelectMany(t => t.GetComponents<MeshFilter>()))
            {
                var m = mf.sharedMesh; if (!m || !seen.Add(m)) continue;
                bool chunk = mf.name.StartsWith("Buildings_") || mf.name.StartsWith("Details") || mf.name.StartsWith("Ground_");
                bool kit = SidneyRebuild.InKit(mf.transform);
                bool cottage = Path(mf.transform).Contains("Hazel's seaside cottage");
                if (!chunk && !kit && !cottage) continue;
                var st = SidneyMeshRepair.Analyse(m); meshes++;
                coincident += st.coincident; open += st.openEdges;
                if (st.coincident > 0) Bad("coincident duplicate faces (z-fighting): " + st.coincident + " in " + m.name + " (" + Path(mf.transform) + ")");
                if (cottage)
                {
                    int bad = SidneyMeshRepair.WindingMismatch(m);
                    if (bad > 0) Bad("cottage faces wound against their normals: " + bad + " in " + m.name);
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mr && mr.sharedMaterials.Any(x => x && x.shader && x.shader.name != "Sidney/Lit")) Note("cottage part not on Sidney/Lit: " + m.name);
                }
            }
            rows.Add("geometry: " + meshes + " town / kit / cottage meshes, coincident duplicates " + coincident + ", open edges " + open + " (open sheets of the old blocks carry their own back faces)");
            // rooms behind doors have a ceiling the camera collides with
            int rooms = 0;
            foreach (var room in all.SelectMany(t => t.GetComponents<Game.SidRoom>()))
            {
                rooms++;
                var arrive = room.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Arrive");
                var from = (arrive ? arrive.position : room.transform.position) + Vector3.up * 1.2f;
                bool ceiling = room.GetComponentsInChildren<BoxCollider>(true).Any(b => !b.isTrigger && RayHitsBox(from, Vector3.up, 6f, b));
                if (!ceiling) Bad("room without a ceiling collider above its arrival spot: " + Path(room.transform));
            }
            rows.Add("rooms checked for ceilings " + rooms);
            // nothing static should be left shadows-only (that is how buildings went see-through)
            int ghost = all.SelectMany(t => t.GetComponents<MeshRenderer>()).Count(r => r.shadowCastingMode == ShadowCastingMode.ShadowsOnly && !r.GetComponentInParent<Game.SidCharacter>(true));
            if (ghost > 0) Note(ghost + " scene renderers are shadows-only (invisible) at build time");
            // the kit's glass panes are back-to-back pairs: drawn with Cull Off each pane shows twice and flickers
            int twoSidedKitGlass = all.Where(t => SidneyRebuild.InKit(t)).SelectMany(t => t.GetComponents<MeshRenderer>())
                .Count(r => r.sharedMaterials.Any(m => m && m.shader && m.shader.name == "Sidney/Glass" && (!m.HasProperty("_Cull") || m.GetFloat("_Cull") != (float)CullMode.Back)));
            if (twoSidedKitGlass > 0) Bad(twoSidedKitGlass + " kit building renderers draw their back-to-back glass panes two-sided (SidneyScenePolish.RepairKit not applied)");
            var shared = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_GlassClear.mat");
            if (shared && shared.HasProperty("_Cull") && shared.GetFloat("_Cull") != (float)CullMode.Off) Bad("M_GlassClear must stay two-sided (cars, lamps and the old town's panes are single quads)");
        }

        /// <summary>Does the ray hit the (oriented) box collider within the distance? Works for inactive rooms too.</summary>
        static bool RayHitsBox(Vector3 from, Vector3 dir, float dist, BoxCollider b)
        {
            var t = b.transform;
            var o = t.InverseTransformPoint(from) - b.center; var d = t.InverseTransformVector(dir * dist);     // in the box's (scaled) local units
            var h = b.size * 0.5f; float t0 = 0, t1 = 1;
            for (int k = 0; k < 3; k++)
            {
                if (Mathf.Abs(d[k]) < 1e-6f) { if (Mathf.Abs(o[k]) > h[k]) return false; continue; }
                float a = (-h[k] - o[k]) / d[k], c = (h[k] - o[k]) / d[k];
                if (a > c) (a, c) = (c, a);
                t0 = Mathf.Max(t0, a); t1 = Mathf.Min(t1, c);
                if (t0 > t1) return false;
            }
            return true;
        }
    }
}
