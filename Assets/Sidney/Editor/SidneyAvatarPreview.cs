using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Animations;
using UnityEditor;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Check sheets of the playable characters in the game's own animation clips, without building the player.
    /// One picture a character: a column a pose, rows = front quarter, side, back.  A grey floor at y = 0 shows
    /// whether the feet stand on the ground.  Alex (hero_explorer) can be put beside them as the reference.
    ///   -sidneyPreview "woodland_wanderer,av2/woodland_wanderer/deep/blue/blonde,hero_explorer"
    ///        a character id (as painted), a full appearance key (recoloured), or a catalog prefab id
    ///   -sidneyPreviewPoses "Idle_Loop@0.4,Walk_Loop@0.0,Walk_Loop@0.25"   (default: idle, four walk phases, jog, sit)
    ///   -sidneyPreviewOut Reports/Sidney/Characters/preview
    ///   -sidneyPreviewSize 420x540      one cell
    /// Nothing in the project is changed.</summary>
    public static class SidneyAvatarPreview
    {
        /// <summary>How the pose leans, in degrees forward of upright (the torso, hips to head) or forward of straight
        /// down (each thigh and shin): two characters playing the same clip should read the same.</summary>
        static string Angles(Animator an)
        {
            if (!an || !an.isHuman) return "";
            Func<HumanBodyBones, HumanBodyBones, bool, string> lean = (a, b, up) =>
            {
                var ta = an.GetBoneTransform(a); var tb = an.GetBoneTransform(b); if (!ta || !tb) return "-";
                var d = tb.position - ta.position;
                return (Mathf.Atan2(d.z, up ? d.y : -d.y) * Mathf.Rad2Deg).ToString("0");
            };
            return " | torso " + lean(HumanBodyBones.Hips, HumanBodyBones.Head, true) + " thigh L " + lean(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, false) + " R " + lean(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, false)
                + " shin L " + lean(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, false) + " R " + lean(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, false)
                + " arm L " + lean(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, false) + " hips rot " + an.GetBoneTransform(HumanBodyBones.Hips).rotation.eulerAngles.ToString("0");
        }

        public static void Run()
        {
            var log = new List<string>();
            string outDir = SidSave.Arg("-sidneyPreviewOut") ?? "Reports/Sidney/Characters/preview";
            Directory.CreateDirectory(outDir);
            try
            {
                int W = 300, H = 380;
                var size = (SidSave.Arg("-sidneyPreviewSize") ?? "").Split('x');
                if (size.Length == 2 && int.TryParse(size[0], out int w) && int.TryParse(size[1], out int h)) { W = w; H = h; }
                string who = SidSave.Arg("-sidneyPreview") ?? "woodland_wanderer,hero_explorer";
                string poseArg = SidSave.Arg("-sidneyPreviewPoses") ?? "Idle_Loop@0.4,Walk_Loop@0.0,Walk_Loop@0.25,Walk_Loop@0.5,Walk_Loop@0.75,Jog_Fwd_Loop@0.2,Sitting_Idle_Loop@0.3";
                Render(who, poseArg, outDir, W, H, log);
                log.Add("OK");
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines(outDir + "/preview-log.txt", log);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>One sheet per character in <paramref name="who"/>, written to <paramref name="outDir"/> as the
        /// character's name plus <paramref name="suffix"/> (SidneyEmoteAnimation renders a sheet per emote this way).</summary>
        public static void Render(string who, string poseArg, string outDir, int W, int H, List<string> log, string suffix = "")
        {
            Directory.CreateDirectory(outDir);
            {
                var clips = SidneyCharacters.Clips();
                log.Add("clips: " + string.Join(" ", clips.OrderBy(k => k.Key).Select(k => k.Key + "(" + k.Value.length.ToString("0.00") + ")")));
                var poses = new List<(AnimationClip clip, float t, string name)>();
                foreach (var p in poseArg.Split(','))
                {
                    var q = p.Split('@');
                    if (!clips.TryGetValue(q[0], out var c)) { log.Add("no clip " + q[0]); continue; }
                    float f = q.Length > 1 ? float.Parse(q[1], System.Globalization.CultureInfo.InvariantCulture) : 0;
                    poses.Add((c, f * c.length, p));
                }
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.62f, .62f, .66f);
                var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.15f; sun.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(48, 150, 0);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = Vector3.one * 2;
                var fm = new Material(Shader.Find("Standard")); fm.color = new Color(.78f, .78f, .8f); fm.SetFloat("_Glossiness", 0); floor.GetComponent<Renderer>().sharedMaterial = fm;
                var cam = new GameObject("Cam").AddComponent<Camera>(); cam.orthographic = true; cam.orthographicSize = .95f; cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(.9f, .9f, .92f); cam.nearClipPlane = .1f; cam.farClipPlane = 30; cam.allowHDR = false;
                var cat = AssetDatabase.LoadAssetAtPath<SidAvatarCatalog>("Assets/Sidney/Resources/SidAvatarCatalog.asset");
                var views = new[] { new Vector3(.45f, .18f, 1), new Vector3(1, .12f, 0), new Vector3(-.3f, .2f, -1) };
                foreach (var spec in who.Split(','))
                {
                    GameObject go = null;
                    try
                    {
                        // a full key is read as it is written (the catalog asset is loaded straight from the project here)
                        var look = new SidAppearance { character = spec, skin = SidAppearance.Natural, eyes = SidAppearance.Natural, hair = SidAppearance.Natural, beard = SidAppearance.Natural };
                        var part = spec.Split('/');
                        if (part.Length >= 5 && part[0] == SidAppearance.Version) look = new SidAppearance { character = part[1], skin = part[2], eyes = part[3], hair = part[4], beard = part[part.Length > 5 ? 5 : 4] };
                        var entry = cat ? cat.characters.FirstOrDefault(o => o.id == look.character) : null;
                        string path = entry != null ? "Assets/Sidney/Resources/" + entry.resource + ".prefab" : "Assets/Sidney/Prefabs/Characters/" + spec + ".prefab";
                        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                        if (!prefab) { log.Add(spec + ": no prefab " + path); continue; }
                        go = (GameObject)Object.Instantiate(prefab); go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                        if (entry != null) SidAvatarBody.Paint(go, look, entry);
                        var ch = go.GetComponent<SidCharacter>(); var an = go.GetComponentInChildren<Animator>();
                        var sheet = new Texture2D(W * poses.Count, H * views.Length, TextureFormat.RGB24, false);
                        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                        var cell = new Texture2D(W, H, TextureFormat.RGB24, false);
                        var hips = an.GetBoneTransform(HumanBodyBones.Hips);
                        for (int p = 0; p < poses.Count; p++)
                        {
                            // the clip through the animator itself (as the game plays it), not the editor's preview sampler
                            an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                            var graph = PlayableGraph.Create("preview");
                            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                            var output = AnimationPlayableOutput.Create(graph, "out", an);
                            var cp = AnimationClipPlayable.Create(graph, poses[p].clip);
                            cp.SetApplyFootIK(false); output.SetSourcePlayable(cp);
                            cp.SetTime(poses[p].t); graph.Evaluate(0f);
                            graph.Destroy();
                            if (hips && ch) hips.position += Vector3.up * ch.standingHeightOffset;
                            float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
                            var stills = new List<GameObject>(); var bakes = new List<Mesh>(); var skins = new List<SkinnedMeshRenderer>();
                            foreach (var skin in go.GetComponentsInChildren<SkinnedMeshRenderer>())
                            {
                                var baked = new Mesh(); skin.BakeMesh(baked, true);
                                var m = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                                foreach (var v in baked.vertices) { float y = m.MultiplyPoint3x4(v).y; lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
                                // drawn from this bake: the editor skins a SkinnedMeshRenderer a render late, which would show the
                                // last pose in this pose's cell
                                var still = new GameObject("still"); still.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
                                still.AddComponent<MeshFilter>().sharedMesh = baked;
                                var sr = still.AddComponent<MeshRenderer>(); sr.sharedMaterials = skin.sharedMaterials;
                                var pb = new MaterialPropertyBlock(); skin.GetPropertyBlock(pb); sr.SetPropertyBlock(pb);
                                skin.enabled = false; stills.Add(still); bakes.Add(baked); skins.Add(skin);
                            }
                            log.Add(spec + " " + poses[p].name + ": lowest " + lo.ToString("0.000") + " highest " + hi.ToString("0.000") + " hips " + (hips ? hips.position.y.ToString("0.000") : "-") + Angles(an));
                            for (int v = 0; v < views.Length; v++)
                            {
                                var centre = new Vector3(0, .8f, 0);
                                cam.transform.position = centre + views[v].normalized * 8; cam.transform.LookAt(centre);
                                cam.targetTexture = rt; cam.Render(); cam.Render(); cam.Render(); RenderTexture.active = rt;
                                cell.ReadPixels(new Rect(0, 0, W, H), 0, 0); cell.Apply();
                                sheet.SetPixels(p * W, (views.Length - 1 - v) * H, W, H, cell.GetPixels());
                                RenderTexture.active = null; cam.targetTexture = null;
                            }
                            foreach (var g in stills) Object.DestroyImmediate(g);
                            foreach (var b in bakes) Object.DestroyImmediate(b);
                            foreach (var k in skins) k.enabled = true;
                        }
                        sheet.Apply();
                        File.WriteAllBytes(outDir + "/" + spec.Replace('/', '-') + suffix + ".png", sheet.EncodeToPNG());
                        Object.DestroyImmediate(rt); Object.DestroyImmediate(cell); Object.DestroyImmediate(sheet);
                        log.Add("sheet " + spec + suffix);
                    }
                    catch (Exception e) { log.Add(spec + " EXCEPTION " + e); }
                    finally { if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode(); if (go) Object.DestroyImmediate(go); }
                }
            }
        }
    }
}
