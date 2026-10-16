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
            }
            catch (Exception e) { Bad("EXCEPTION " + e); }
            rows.Insert(0, fail == 0 ? "RESULT PASS" : "RESULT FAIL " + fail);
            Directory.CreateDirectory("Reports/Sidney/QualityPass");
            File.WriteAllLines("Reports/Sidney/QualityPass/validation.txt", rows);
            Debug.Log("SIDNEY_VALIDATE " + rows[0]);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
