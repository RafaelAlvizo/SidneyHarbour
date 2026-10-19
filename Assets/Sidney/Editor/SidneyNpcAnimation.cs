using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Update 2.0 NPC animation pipeline (run after SidneyMeshyExpansion.Install; never touches the heroes,
    /// the player or SidneyCharacter.controller).
    /// · NPC clips (Animations/NPC/Base): the shared idle / walk / jog / talk grounded on the feet, plus three generated
    ///   ones: a step on the spot for turning, a Stop step from the walk's passing pose and a Start step into it.
    /// · Per-body arm offsets: muscle-space retargeting keeps the mannequin's arm angles, which on these wide storybook
    ///   torsos (and the Meshy neighbours' aprons and puffed sleeves) hold the hands out from the body. For every NPC body
    ///   the arm Down-Up (with a share of shoulder and elbow) is searched, per side and per clip, until the hands just
    ///   clear the body (2 cm, measured on the skinned mesh) without the upper arm going past vertical. Similar bodies
    ///   share an archetype; each archetype gets its clip variants and an AnimatorOverrideController.
    /// · SidneyNPC.controller: the shared controller's parameters (so SidCharacter keeps working) plus Turn / Stop /
    ///   StopMirror / Start; locomotion, TurnL/TurnR, Stop, Start with foot IK; a Sit sub-machine; talk and hand gestures
    ///   on an upper-body layer (so a seated neighbour can wave and a turning one keeps talking).
    /// · Assignment to the NPC prefabs and the NPC instances in the scene, with each body's measured standing / walking
    ///   ground offsets and calibration for SidNpcMotor's diagnostics. Report: Reports/Sidney/Update2/npc-animation.txt.
    /// Idempotent: clips and override controllers are updated in place.</summary>
    public static class SidneyNpcAnimation
    {
        public const string Dir = "Assets/Sidney/Animations/NPC", ControllerPath = Dir + "/SidneyNPC.controller", MaskPath = Dir + "/NPC_UpperBody.mask";
        const string BaseDir = Dir + "/Base", ReportPath = "Reports/Sidney/Update2/npc-animation.txt", ScenePath = "Assets/Sidney/Scenes/Sidney.unity";
        /// <summary>Never given NPC animation, whatever SidLooks lists today.</summary>
        static readonly string[] ProtectedIds = { "hero_boy", "hero_girl", "hero_explorer", "player" };
        const float Target = 0.02f, MinArmAngle = 4f, ShoulderShare = 0.35f, ForearmShare = 0.35f, TurnWalk = 0.42f;
        const float StopLength = 0.5f, StartLength = 0.4f;
        public static readonly List<string> Log = new List<string>();

        public static bool IsProtected(string id) => string.IsNullOrEmpty(id) || ProtectedIds.Contains(id) || SidLooks.Heroes.Any(h => h.id == id);

        // ------------------------------------------------------------ install
        [MenuItem("Sidney Harbor/Update 2.0/Install NPC animation")]
        public static void Install()
        {
            Log.Clear(); searches = saturated = 0;
            Folder(BaseDir); Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var src = SidneyCharacters.Clips();
            AnimationClip Need(string n) => src.TryGetValue(n, out var c) && c ? c : throw new Exception("NPC animation needs clip " + n);
            var walkSrc = Need("Walk_Loop");
            // neutral NPC clips
            var neutral = new Dictionary<string, AnimationClip>
            {
                ["NPC_Idle"] = Neutral("NPC_Idle", Need("Idle_Loop"), true), ["NPC_Walk"] = Neutral("NPC_Walk", walkSrc, true),
                ["NPC_Jog"] = Neutral("NPC_Jog", Need("Jog_Fwd_Loop"), true), ["NPC_Talk"] = Neutral("NPC_Talk", Need("Idle_Talking_Loop"), true),
                ["NPC_SitIdle"] = Neutral("NPC_SitIdle", Need("Sitting_Idle_Loop"), false), ["NPC_SitTalk"] = Neutral("NPC_SitTalk", Need("Sitting_Talking_Loop"), false),
            };
            var bodies = Bodies();
            if (bodies.Count == 0) throw new Exception("No NPC prefabs found");
            // the walk's passing and contact phases, measured on a body (they are the clip's, the same for every body)
            var (passA, passB, contact) = WalkPhases(bodies.First(b => !b.meshy).prefab, neutral["NPC_Walk"]);
            Log.Add(string.Format("walk phases: passing {0:0.000} / {1:0.000}, contact {2:0.000} (SidNpcMotor stops at {3:0.00} / {4:0.00})", passA, passB, contact, SidNpcMotor.PassA, SidNpcMotor.PassB));
            if (Mathf.Abs(Mathf.DeltaAngle(passA * 360, SidNpcMotor.PassA * 360)) > 15 || Mathf.Abs(Mathf.DeltaAngle(passB * 360, SidNpcMotor.PassB * 360)) > 15)
                Log.Add("WARN measured walk passing phases differ from SidNpcMotor.PassA/PassB; update the constants");
            // the generated steps are built at the motor's phases, so the Stop it fires always matches its clip
            float walkLen = neutral["NPC_Walk"].length, idleLen = neutral["NPC_Idle"].length;
            neutral["NPC_TurnStep"] = Save(Generate("NPC_TurnStep", neutral["NPC_Idle"], neutral["NPC_Walk"], walkLen, t => t * idleLen / walkLen, t => t, t => TurnWalk, walkSrc, true), BaseDir + "/NPC_TurnStep.anim");
            neutral["NPC_Stop"] = Save(Generate("NPC_Stop", neutral["NPC_Walk"], neutral["NPC_Idle"], StopLength, t => SidNpcMotor.PassA * walkLen + 0.45f * t, t => t, t => Mathf.SmoothStep(0, 1, t / StopLength), walkSrc, false), BaseDir + "/NPC_Stop.anim");
            neutral["NPC_Start"] = Save(Generate("NPC_Start", neutral["NPC_Idle"], neutral["NPC_Walk"], StartLength, t => t, t => contact * walkLen - 0.6f * (StartLength - t), t => Mathf.SmoothStep(0, 1, t / StartLength), walkSrc, false), BaseDir + "/NPC_Start.anim");
            AssetDatabase.SaveAssets();
            var mask = UpperBodyMask();
            var controller = BuildController(neutral, src, mask, contact, StopLength / idleLen);

            // per-body arm offsets
            AnimationMode.StartAnimationMode();
            try { foreach (var b in bodies) MeasureArms(b, neutral); }
            finally { AnimationMode.StopAnimationMode(); }
            var archetypes = Archetypes(bodies);
            var overrides = new Dictionary<string, AnimatorOverrideController>();
            foreach (var arch in archetypes) overrides[arch.Key] = BuildArchetype(arch.Key, arch.Value, neutral, controller);
            RemoveStaleArchetypes(archetypes.Keys);
            AssetDatabase.SaveAssets();
            foreach (var arch in archetypes) Stance(arch.Key, arch.Value, overrides[arch.Key], neutral);
            AssetDatabase.SaveAssets();

            // results with the final clips, grounding through the real controller, prefabs
            AnimationMode.StartAnimationMode();
            try { foreach (var b in bodies) Verify(b, overrides[b.arch], neutral); }
            finally { AnimationMode.StopAnimationMode(); }
            foreach (var b in bodies) { Ground(b, overrides[b.arch]); AssignPrefab(b, overrides[b.arch]); Object.DestroyImmediate(b.go); }
            AssetDatabase.SaveAssets();

            // the NPC instances in the scene
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            int assigned = 0, skipped = 0;
            var byId = bodies.ToDictionary(b => b.id);
            foreach (var ch in Object.FindObjectsByType<SidCharacter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!(ch.GetComponent<SidNPC>() || ch.GetComponent<SidWalker>() || ch.GetComponent<SidExtra>())) continue;
                if (ch.GetComponentInParent<SidPlayer>(true) || IsProtected(ch.castId)) { skipped++; continue; }
                if (!byId.TryGetValue(ch.castId, out var b)) { Log.Add("WARN scene NPC " + ch.name + " has unknown body '" + ch.castId + "'"); skipped++; continue; }
                Apply(ch, ch.animator ? ch.animator : ch.GetComponent<Animator>(), overrides[b.arch], b);
                assigned++;
            }
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Log.Add("scene: NPC controller on " + assigned + " NPC instances (" + skipped + " skipped)");
            Log.Add("arm fit: " + saturated + " of " + searches + " clip/side searches could not clear the body within the cap (kept the shared angle)");
            Log.Add(saturated * 4 > searches ? "WARN arm fit saturated on more than a quarter of the searches - check the measurement" : "OK");
            File.WriteAllLines(ReportPath, Log);
            Debug.Log("NPC_ANIMATION installed: " + bodies.Count + " bodies, " + archetypes.Count + " archetypes, " + assigned + " scene NPCs");
        }

        // ------------------------------------------------------------ bodies
        class Body
        {
            public string id, path, arch; public bool meshy;
            public GameObject prefab, go; public Animator anim;
            public readonly List<Skin> skins = new List<Skin>();
            public Transform[] upper = new Transform[2], lower = new Transform[2], hand = new Transform[2];
            public Transform footL, footR;
            /// <summary>Per clip (neutral name) the arm offsets found, left / right.</summary>
            public readonly Dictionary<string, Vector2> offsets = new Dictionary<string, Vector2>();
            public Vector2 idleBefore, idleAfter, walkBefore, walkAfter, angleBefore, angleAfter;
            public float stand, walk, ankle, half;
            public float strideWalk, strideJog;     // ground speed of the planted foot through this NPC controller (foot IK included)
            public bool measured;
        }
        class Skin
        {
            public SkinnedMeshRenderer smr; public Mesh baked; public byte[] cls; public int[] tris;
            public readonly List<Vector3> verts = new List<Vector3>();
        }
        const byte Ignore = 0, Torso = 1, ArmL = 2, ArmR = 3, UpperL = 4, UpperR = 5;

        static List<Body> Bodies()
        {
            var list = new List<Body>();
            foreach (var f in Directory.GetFiles(SidneyCharacters.PrefabDir, "*.prefab").OrderBy(f => f))
            {
                string id = Path.GetFileNameWithoutExtension(f);
                if (IsProtected(id)) continue;
                list.Add(new Body { id = id, path = f.Replace('\\', '/') });
            }
            foreach (var id in SidExpansionNeighbors.Ids) list.Add(new Body { id = id, path = "Assets/Sidney/Expansion/Prefabs/" + id + ".prefab", meshy = true });
            foreach (var b in list)
            {
                b.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(b.path);
                if (!b.prefab) throw new Exception("Missing NPC prefab " + b.path);
                b.go = Object.Instantiate(b.prefab); b.go.name = b.id; b.go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                b.anim = b.go.GetComponent<Animator>();
                if (!b.anim || !b.anim.avatar || !b.anim.avatar.isHuman || !b.anim.avatar.isValid || !b.go.GetComponent<SidCharacter>()) throw new Exception("NPC prefab " + b.id + " has no valid humanoid SidCharacter");
                b.anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; b.anim.applyRootMotion = false;
                Classify(b);
            }
            Log.Add("bodies: " + list.Count + " (" + string.Join(", ", list.Select(b => b.id)) + ")");
            return list;
        }

        /// <summary>Per vertex, which part of the body it moves with (its strongest bone): the hands and forearms that must
        /// clear the body, the torso / hips / thighs (skirts, aprons, bags) they clear, and the rest.</summary>
        static void Classify(Body b)
        {
            var a = b.anim; var map = new Dictionary<Transform, byte>();
            for (var hb = HumanBodyBones.Hips; hb < HumanBodyBones.LastBone; hb++) { var t = a.GetBoneTransform(hb); if (t) map[t] = Ignore; }
            void Mark(HumanBodyBones hb, byte c) { var t = a.GetBoneTransform(hb); if (t) map[t] = c; }
            foreach (var hb in new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg }) Mark(hb, Torso);
            Mark(HumanBodyBones.LeftLowerArm, ArmL); Mark(HumanBodyBones.LeftHand, ArmL); Mark(HumanBodyBones.RightLowerArm, ArmR); Mark(HumanBodyBones.RightHand, ArmR);
            Mark(HumanBodyBones.LeftUpperArm, UpperL); Mark(HumanBodyBones.RightUpperArm, UpperR);
            for (int s = 0; s < 2; s++)
            {
                b.upper[s] = a.GetBoneTransform(s == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                b.lower[s] = a.GetBoneTransform(s == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                b.hand[s] = a.GetBoneTransform(s == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (!b.upper[s] || !b.lower[s] || !b.hand[s]) throw new Exception(b.id + " has no complete arm");
            }
            b.footL = a.GetBoneTransform(HumanBodyBones.LeftFoot); b.footR = a.GetBoneTransform(HumanBodyBones.RightFoot);
            foreach (var smr in b.go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!smr.sharedMesh || smr.name.EndsWith("_LOD1")) continue;
                var bones = smr.bones; var weights = smr.sharedMesh.boneWeights;
                var boneCls = new byte[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    byte c = Ignore;
                    for (var t = bones[i]; t && t != b.go.transform; t = t.parent) if (map.TryGetValue(t, out c)) break;
                    boneCls[i] = c;
                }
                var cls = new byte[weights.Length];
                for (int v = 0; v < weights.Length; v++)
                {
                    var w = weights[v]; int best = w.boneIndex0; float bw = w.weight0;
                    if (w.weight1 > bw) { best = w.boneIndex1; bw = w.weight1; }
                    if (w.weight2 > bw) { best = w.boneIndex2; bw = w.weight2; }
                    if (w.weight3 > bw) best = w.boneIndex3;
                    cls[v] = best >= 0 && best < boneCls.Length ? boneCls[best] : Ignore;
                }
                var skin = new Skin { smr = smr, baked = new Mesh(), cls = cls };
                // torso triangles also add their edge midpoints, so low-poly side walls leave no holes in the grid
                var tri = smr.sharedMesh.triangles; var keep = new List<int>();
                for (int i = 0; i + 2 < tri.Length; i += 3) if (cls[tri[i]] == Torso && cls[tri[i + 1]] == Torso && cls[tri[i + 2]] == Torso) keep.AddRange(new[] { tri[i], tri[i + 1], tri[i + 2] });
                skin.tris = keep.ToArray();
                b.skins.Add(skin);
            }
            if (b.skins.Count == 0) throw new Exception(b.id + " has no skinned body");
        }

        static void Bake(Body b)
        {
            foreach (var s in b.skins)
            {
                s.smr.BakeMesh(s.baked, true); s.baked.GetVertices(s.verts);
                var m = Matrix4x4.TRS(s.smr.transform.position, s.smr.transform.rotation, Vector3.one);
                var root = b.go.transform.worldToLocalMatrix * m;
                for (int i = 0; i < s.verts.Count; i++) s.verts[i] = root.MultiplyPoint3x4(s.verts[i]);
            }
        }

        // ------------------------------------------------------------ hand clearance
        const float Cell = 0.015f, ZMin = -0.7f; const int NY = 140, NZ = 94;
        static readonly float[] extL = new float[NY * NZ], extR = new float[NY * NZ];

        static void Fill(float x, float y, float z)
        {
            int iy = Mathf.FloorToInt(y / Cell), iz = Mathf.FloorToInt((z - ZMin) / Cell);
            if (iy < 0 || iy >= NY || iz < 0 || iz >= NZ) return;
            int k = iy * NZ + iz;
            if (-x > extL[k]) extL[k] = -x;
            if (x > extR[k]) extR[k] = x;
        }

        /// <summary>Smallest sideways gap between each forearm / hand (and the lower half of the upper arm) and the body
        /// beside it in the current pose (NaN where no arm is beside the body), and the upper arm's angle out from vertical.</summary>
        static (Vector2 gap, Vector2 angle) Clearance(Body b)
        {
            Bake(b);
            for (int k = 0; k < extL.Length; k++) extL[k] = extR[k] = float.MinValue;
            foreach (var s in b.skins)
            {
                var v = s.verts;
                for (int i = 0; i < v.Count; i++) if (s.cls[i] == Torso) Fill(v[i].x, v[i].y, v[i].z);
                for (int i = 0; i + 2 < s.tris.Length; i += 3)
                {
                    Vector3 p0 = v[s.tris[i]], p1 = v[s.tris[i + 1]], p2 = v[s.tris[i + 2]];
                    var m = (p0 + p1) * 0.5f; Fill(m.x, m.y, m.z); m = (p1 + p2) * 0.5f; Fill(m.x, m.y, m.z); m = (p0 + p2) * 0.5f; Fill(m.x, m.y, m.z);
                    m = (p0 + p1 + p2) / 3f; Fill(m.x, m.y, m.z);
                }
            }
            var root = b.go.transform;
            Vector3 sh0 = root.InverseTransformPoint(b.upper[0].position), sh1 = root.InverseTransformPoint(b.upper[1].position);
            Vector3 el0 = root.InverseTransformPoint(b.lower[0].position), el1 = root.InverseTransformPoint(b.lower[1].position);
            Vector3 wr0 = root.InverseTransformPoint(b.hand[0].position), wr1 = root.InverseTransformPoint(b.hand[1].position);
            float g0 = float.MaxValue, g1 = float.MaxValue;
            foreach (var s in b.skins)
            {
                var v = s.verts;
                for (int i = 0; i < v.Count; i++)
                {
                    // only what reads as "hands out": the hand and the outer half of the forearm.  (Counting the upper arm
                    // measured the sleeve against the chest beside the shoulder pivot, which no arm angle can clear, so every
                    // body was pushed to the raise cap: arms held further out, the opposite of the goal.)
                    byte c = s.cls[i]; int side;
                    if (c == ArmL) side = 0; else if (c == ArmR) side = 1; else continue;
                    Vector3 elb = side == 0 ? el0 : el1, wri = side == 0 ? wr0 : wr1;
                    if (Vector3.Dot(v[i] - elb, wri - elb) < 0.5f * (wri - elb).sqrMagnitude) continue;
                    var p = v[i]; float lateral = side == 0 ? -p.x : p.x;
                    int iy = Mathf.FloorToInt(p.y / Cell), iz = Mathf.FloorToInt((p.z - ZMin) / Cell);
                    float ext = float.MinValue;
                    for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                    {
                        int y = iy + dy, z = iz + dz; if (y < 0 || y >= NY || z < 0 || z >= NZ) continue;
                        float e = side == 0 ? extL[y * NZ + z] : extR[y * NZ + z]; if (e > ext) ext = e;
                    }
                    if (ext == float.MinValue) continue;
                    float gap = lateral - ext;
                    if (side == 0) g0 = Mathf.Min(g0, gap); else g1 = Mathf.Min(g1, gap);
                }
            }
            float Out(Vector3 sh, Vector3 el, float sign) => Mathf.Atan2((el.x - sh.x) * sign, sh.y - el.y) * Mathf.Rad2Deg;
            return (new Vector2(g0 == float.MaxValue ? float.NaN : g0, g1 == float.MaxValue ? float.NaN : g1), new Vector2(Out(sh0, el0, -1), Out(sh1, el1, 1)));
        }

        /// <summary>Closest approach over a clip (the walk's swing, the idle's breathing) and the mean upper-arm angle.</summary>
        static (Vector2 gap, Vector2 angle) Clearance(Body b, AnimationClip clip, int samples)
        {
            Vector2 gap = new Vector2(float.NaN, float.NaN), angle = Vector2.zero;
            for (int i = 0; i < samples; i++)
            {
                AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(b.go, clip, clip.length * (i + 0.5f) / samples); AnimationMode.EndSampling();
                var (g, a) = Clearance(b);
                for (int s = 0; s < 2; s++) if (!float.IsNaN(g[s])) gap[s] = float.IsNaN(gap[s]) ? g[s] : Mathf.Min(gap[s], g[s]);
                angle += a / samples;
            }
            return (gap, angle);
        }

        // which clips get searched, with how many samples and within what range (raising is capped low: a hand that
        // cannot clear a bag or a flared hem should not turn into arms held out again; such bodies are logged)
        static readonly (string clip, int samples, float lo, float hi)[] Searched =
            { ("NPC_Idle", 6, -0.45f, 0.15f), ("NPC_Walk", 10, -0.45f, 0.15f), ("NPC_Jog", 8, -0.2f, 0.1f), ("NPC_Talk", 8, -0.4f, 0.15f) };

        static int searches, saturated;
        static void MeasureArms(Body b, Dictionary<string, AnimationClip> neutral)
        {
            try
            {
                foreach (var (name, samples, lo0, hi0) in Searched)
                {
                    var clip = neutral[name]; var work = Object.Instantiate(clip);
                    try
                    {
                        Vector2 lo = new Vector2(lo0, lo0), hi = new Vector2(hi0, hi0); bool any = false;
                        for (int it = 0; it < 8; it++)
                        {
                            var mid = (lo + hi) * 0.5f;
                            ApplyArms(work, clip, mid.x, mid.y);
                            var (gap, angle) = Clearance(b, work, samples);
                            for (int s = 0; s < 2; s++)
                            {
                                // too low (raise): a hand into the body, or the upper arm past hanging straight down; a hand with
                                // nothing beside it (out in front, or far out) counts as clear
                                bool raise = (!float.IsNaN(gap[s]) && gap[s] < Target) || angle[s] < MinArmAngle;
                                any |= !float.IsNaN(gap[s]);
                                if (raise) lo[s] = mid[s]; else hi[s] = mid[s];
                            }
                        }
                        // a clip that never brings a hand beside the body keeps the idle's offsets (within its own range)
                        var found = !any && name != "NPC_Idle" && b.offsets.TryGetValue("NPC_Idle", out var idle) ? idle : (lo + hi) * 0.5f;
                        for (int s = 0; s < 2; s++)
                        {
                            // a hand that cannot clear a bag, an apron or a flared hem within the cap is not a reason to hold
                            // the arm out: keep the shared clip's angle (or lower) and say so
                            if (any && hi0 - found[s] < 0.02f) { Log.Add("WARN " + b.id + " " + name + (s == 0 ? " left" : " right") + ": hand cannot clear the body within the cap; kept the shared arm angle"); found[s] = Mathf.Min(found[s], 0f); saturated++; }
                            else if (any && found[s] - lo0 < 0.02f) Log.Add("NOTE " + b.id + " " + name + (s == 0 ? " left" : " right") + " arm lowered to the end of its range (" + found[s].ToString("+0.00;-0.00") + ")");
                            searches++;
                        }
                        b.offsets[name] = new Vector2(Mathf.Clamp(found.x, lo0, hi0), Mathf.Clamp(found.y, lo0, hi0));
                    }
                    finally { Object.DestroyImmediate(work); }
                }
                (b.idleBefore, b.angleBefore) = Clearance(b, neutral["NPC_Idle"], 6);
                b.walkBefore = Clearance(b, neutral["NPC_Walk"], 10).gap;
                b.measured = true;
            }
            catch (Exception e) { Log.Add("WARN " + b.id + ": arm search failed, neutral clips kept (" + e.Message + ")"); b.measured = false; }
            if (!b.measured) foreach (var (name, _, _, _) in Searched) b.offsets[name] = Vector2.zero;
            // the derived clips share the measured ones
            Vector2 i0 = b.offsets["NPC_Idle"], w0 = b.offsets["NPC_Walk"];
            b.offsets["NPC_TurnStep"] = Vector2.Lerp(i0, w0, TurnWalk); b.offsets["NPC_Stop"] = b.offsets["NPC_Start"] = (i0 + w0) * 0.5f;
            b.offsets["NPC_SitIdle"] = b.offsets["NPC_SitTalk"] = i0 * 0.6f;
        }

        /// <summary>The arm offsets on a clip: Arm Down-Up, with a share on the shoulder and the elbow straightening a little
        /// as the arm comes down (so the hand falls alongside rather than kinking out at the cuff).</summary>
        static void ApplyArms(AnimationClip clip, AnimationClip source, float left, float right)
        {
            var bindings = new List<EditorCurveBinding>(); var curves = new List<AnimationCurve>();
            foreach (var (side, o) in new[] { ("Left ", left), ("Right ", right) })
                foreach (var (muscle, share) in new[] { ("Arm Down-Up", 1f), ("Shoulder Down-Up", ShoulderShare), ("Forearm Stretch", -ForearmShare) })
                {
                    var binding = EditorCurveBinding.FloatCurve("", typeof(Animator), side + muscle);
                    var curve = AnimationUtility.GetEditorCurve(source, binding) ?? AnimationCurve.Constant(0, Mathf.Max(source.length, 1 / 30f), 0);
                    var keys = curve.keys;
                    for (int k = 0; k < keys.Length; k++) keys[k].value = Mathf.Clamp(keys[k].value + o * share, -1, 1);
                    curve.keys = keys; bindings.Add(binding); curves.Add(curve);
                }
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
        }

        // ------------------------------------------------------------ archetypes
        /// <summary>The Meshy neighbours are one archetype each; the storybook cast and townsfolk (one skeleton, different
        /// clothes) are grouped by the offset they need, in steps of 0.06 (about 3.5 degrees).</summary>
        static Dictionary<string, List<Body>> Archetypes(List<Body> bodies)
        {
            var d = new Dictionary<string, List<Body>>();
            foreach (var b in bodies)
            {
                string key;
                if (b.meshy) key = b.id;
                else
                {
                    var i = b.offsets["NPC_Idle"]; var w = b.offsets["NPC_Walk"];
                    int q = Mathf.RoundToInt((i.x + i.y + w.x + w.y) / 4 / 0.06f);
                    key = "chibi_" + (q < 0 ? "m" + (-q) : "p" + q);
                }
                b.arch = key;
                if (!d.TryGetValue(key, out var l)) d[key] = l = new List<Body>();
                l.Add(b);
            }
            foreach (var kv in d) Log.Add("archetype " + kv.Key + ": " + string.Join(", ", kv.Value.Select(b => b.id)));
            return d;
        }

        static AnimatorOverrideController BuildArchetype(string key, List<Body> members, Dictionary<string, AnimationClip> neutral, AnimatorController controller)
        {
            string dir = Dir + "/" + key; Folder(dir);
            var map = new Dictionary<AnimationClip, AnimationClip>();
            var parts = new List<string>();
            foreach (var kv in neutral)
            {
                var o = Vector2.zero; foreach (var m in members) o += m.offsets[kv.Key] / members.Count;
                var clip = Object.Instantiate(kv.Value); clip.name = kv.Key + "_" + key;
                ApplyArms(clip, kv.Value, o.x, o.y);
                AnimationUtility.SetAnimationClipSettings(clip, AnimationUtility.GetAnimationClipSettings(kv.Value));
                map[kv.Value] = Save(clip, dir + "/" + clip.name + ".anim");
                parts.Add(kv.Key.Substring(4) + " " + o.x.ToString("+0.00;-0.00") + "/" + o.y.ToString("+0.00;-0.00"));
            }
            string path = dir + "/NPC_" + key + ".overrideController";
            var oc = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path);
            if (!oc) { oc = new AnimatorOverrideController(controller) { name = "NPC_" + key }; AssetDatabase.CreateAsset(oc, path); }
            oc.runtimeAnimatorController = controller;
            var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>(oc.overridesCount); oc.GetOverrides(pairs);
            oc.ApplyOverrides(pairs.Select(p => new KeyValuePair<AnimationClip, AnimationClip>(p.Key, p.Key && map.TryGetValue(p.Key, out var v) ? v : null)).ToList());
            foreach (var kv in map) if (oc[kv.Key] != kv.Value) throw new Exception("Override " + kv.Key.name + " did not take in " + path);
            EditorUtility.SetDirty(oc);
            Log.Add("archetype " + key + " arm offsets L/R: " + string.Join(", ", parts));
            return oc;
        }

        // ------------------------------------------------------------ stance
        static readonly string[] FeetClips = { "NPC_Idle", "NPC_Walk", "NPC_Jog", "NPC_TurnStep", "NPC_Stop", "NPC_Start" };
        const float StanceTarget = 1.08f, StanceLo = 0.95f, StanceHi = 1.3f, StanceRange = 0.15f;

        /// <summary>Stance (the leg In-Out part of the per-body fit). The feet-grounded states plant the feet with foot IK on
        /// the clip's own foot goals, which carry the mannequin's proportions: on these wide storybook hips they set the
        /// feet closer together than the hip joints (and without IK the mannequin's leg angles set them wide apart). Each
        /// foot's goal track is moved sideways by one amount, searched through the real controller until the standing
        /// ankles are about as far apart as the hip joints, and the same shift goes on every feet-grounded clip so the
        /// feet don't drift sideways between walking, stopping and standing.</summary>
        static void Stance(string key, List<Body> members, AnimatorOverrideController oc, Dictionary<string, AnimationClip> neutral)
        {
            var b = members[0]; var a = b.anim; var root = b.go.transform;
            float X(HumanBodyBones hb) => root.InverseTransformPoint(a.GetBoneTransform(hb).position).x;
            float Ratio(float d)
            {
                ShiftFeet(oc, neutral, d);
                a.runtimeAnimatorController = oc; a.Rebind(); a.SetFloat("Speed", 0); a.Play("Locomotion", 0, 0); a.Update(0);
                for (int f = 0; f < 12; f++) a.Update(1 / 30f);
                float hips = Mathf.Abs(X(HumanBodyBones.LeftUpperLeg) - X(HumanBodyBones.RightUpperLeg));
                return hips > 1e-4f ? Mathf.Abs(X(HumanBodyBones.LeftFoot) - X(HumanBodyBones.RightFoot)) / hips : 1;
            }
            float before = Ratio(0), d = 0;
            // which way the goal tracks widen the stance, and whether they act at all in this evaluation
            float probe = Ratio(0.05f), dir = probe > before ? 1 : -1;
            if (Mathf.Abs(probe - before) < 1e-3f) Log.Add("WARN stance " + key + ": the foot goals do not move the feet here; stance left as the clips have it (" + before.ToString("0.00") + "x the hips)");
            else if (before < StanceLo || before > StanceHi)
            {
                float lo = -StanceRange, hi = StanceRange;
                for (int i = 0; i < 10; i++) { float m = (lo + hi) * 0.5f; if (Ratio(dir * m) < StanceTarget) lo = m; else hi = m; }
                d = dir * (lo + hi) * 0.5f;
            }
            float after = Ratio(d);                                   // also leaves the clips at the chosen shift
            Log.Add(string.Format("stance {0}: ankles {1:0.00}x the hip joints apart -> {2:0.00}x (foot goals {3:+0.000;-0.000})", key, before, after, d));
        }

        /// <summary>The archetype's feet-grounded clips with each foot's goal track moved <paramref name="d"/> outwards
        /// (from the neutral clip's track, so it never accumulates).</summary>
        static void ShiftFeet(AnimatorOverrideController oc, Dictionary<string, AnimationClip> neutral, float d)
        {
            foreach (var n in FeetClips)
            {
                var src = neutral[n]; var clip = oc[src]; if (!clip || clip == src) continue;
                foreach (var foot in new[] { "LeftFootT.x", "RightFootT.x" })
                {
                    var binding = EditorCurveBinding.FloatCurve("", typeof(Animator), foot);
                    var side = AnimationUtility.GetEditorCurve(neutral["NPC_Idle"], binding);
                    var curve = AnimationUtility.GetEditorCurve(src, binding); if (curve == null || curve.length == 0 || side == null || side.length == 0) continue;
                    float mean = 0; foreach (var k in side.keys) mean += k.value / side.length;
                    var keys = curve.keys; float s = Mathf.Sign(mean) * d;
                    for (int k = 0; k < keys.Length; k++) keys[k].value += s;
                    curve.keys = keys; AnimationUtility.SetEditorCurve(clip, binding, curve);
                }
                EditorUtility.SetDirty(clip);
            }
        }

        static void RemoveStaleArchetypes(IEnumerable<string> keep)
        {
            var set = new HashSet<string>(keep) { "Base" };
            foreach (var d in Directory.GetDirectories(Dir))
            {
                string n = Path.GetFileName(d);
                if (!set.Contains(n)) { AssetDatabase.DeleteAsset(Dir + "/" + n); Log.Add("removed stale archetype " + n); }
            }
        }

        static void Verify(Body b, AnimatorOverrideController oc, Dictionary<string, AnimationClip> neutral)
        {
            if (!b.measured) return;
            AnimationClip V(string n) => oc[neutral[n]] ?? neutral[n];
            (b.idleAfter, b.angleAfter) = Clearance(b, V("NPC_Idle"), 6);
            b.walkAfter = Clearance(b, V("NPC_Walk"), 10).gap;
        }

        // ------------------------------------------------------------ grounding through the real controller
        static float Bottom(Body b)
        {
            Bake(b); float y = float.MaxValue;
            foreach (var s in b.skins) foreach (var v in s.verts) if (v.y < y) y = v.y;
            return y;
        }

        /// <summary>Stand and walk the body through its own controller (foot IK and the feet-grounded clips included) and
        /// measure how high the soles end up; also the ankle height and the hand calibration the motor's diagnostics use.</summary>
        static void Ground(Body b, AnimatorOverrideController oc)
        {
            var a = b.anim; a.runtimeAnimatorController = oc; a.Rebind();
            a.SetFloat("Speed", 0); a.Play("Locomotion", 0, 0); a.Update(0);
            for (int f = 0; f < 12; f++) a.Update(1 / 30f);
            float bottom = Bottom(b);
            if (float.IsInfinity(bottom) || Mathf.Abs(bottom) > 0.4f) throw new Exception(b.id + " invalid ground offset " + bottom);
            b.stand = 0.005f - bottom;
            b.ankle = Mathf.Min(b.footL.position.y, b.footR.position.y) - bottom;
            var (gap, _) = Clearance(b);
            float sum = 0; int n = 0;
            for (int s = 0; s < 2; s++) if (!float.IsNaN(gap[s])) { sum += Mathf.Abs(b.go.transform.InverseTransformPoint(b.hand[s].position).x) - gap[s]; n++; }
            b.half = n > 0 ? sum / n : 0;
            a.SetFloat("Speed", SidStride.WalkParam); a.Play("Locomotion", 0, 0); a.Update(0);
            // the planted foot, not the lowest vertex of the cycle: the rigid shoe tip dips through the ground at toe-off,
            // and holding the hips up by that transient left the planted sole hovering for the whole walk (Poppy +15 cm)
            float len = 1.333f; var soles = new List<float>(16);
            for (int f = 0; f < 16; f++) { a.Update(len / 16); soles.Add(Mathf.Min(b.footL.position.y, b.footR.position.y) - b.ankle); }
            soles.Sort(); float planted = soles[soles.Count / 2];
            b.walk = Mathf.Abs(planted) > 0.4f ? b.stand : 0.005f - planted;
            if (Mathf.Abs(b.walk - b.stand) > 0.03f) Log.Add("WARN " + b.id + " walking sole differs from standing by " + (b.walk - b.stand).ToString("+0.000;-0.000") + " m");
            // stride calibration through the controller the NPC really plays (its foot IK re-places the feet, so the raw
            // clip's stride - what SidneyStride measured - read ~40% long and the motor's cadence left the feet skating)
            b.strideWalk = StrideSpeed(b, SidStride.WalkParam); b.strideJog = StrideSpeed(b, SidStride.JogParam);
            Log.Add(b.id + " stride through the NPC controller: walk " + b.strideWalk.ToString("0.00") + " m/s (jog reading " + b.strideJog.ToString("0.00") + ", not used)");
            Log.Add(string.Format("{0} [{1}]: idle hand gap L {2} R {3} -> {4} {5} m, upper arm out {6:0}/{7:0} -> {8:0}/{9:0} deg; walk closest {10} {11} -> {12} {13} m; ground stand {14:+0.000;-0.000} walk {15:+0.000;-0.000} ankle {16:0.000} half-width {17:0.000}",
                b.id, b.arch, F(b.idleBefore.x), F(b.idleBefore.y), F(b.idleAfter.x), F(b.idleAfter.y), b.angleBefore.x, b.angleBefore.y, b.angleAfter.x, b.angleAfter.y,
                F(b.walkBefore.x), F(b.walkBefore.y), F(b.walkAfter.x), F(b.walkAfter.y), b.stand, b.walk, b.ankle, b.half));
        }
        static string F(float v) => float.IsNaN(v) ? "-" : v.ToString("0.000");

        /// <summary>How fast the planted foot slides back under the body at normal playback (= how fast the body should
        /// travel for the feet to stay put), with the locomotion blend held at <paramref name="param"/>.</summary>
        static float StrideSpeed(Body b, float param)
        {
            var a = b.anim; a.speed = 1; a.SetFloat("Speed", param); a.Play("Locomotion", 0, 0); a.Update(0);
            for (int f = 0; f < 24; f++) a.Update(1 / 30f);                    // let the blend settle
            var root = b.go.transform;
            const int N = 160; const float span = 2.6f; float dt = span / N;  // about two walk cycles
            Vector3 pl = root.InverseTransformPoint(b.footL.position), pr = root.InverseTransformPoint(b.footR.position);
            float back = 0;
            for (int i = 0; i < N; i++)
            {
                a.Update(dt);
                Vector3 nl = root.InverseTransformPoint(b.footL.position), nr = root.InverseTransformPoint(b.footR.position);
                var d = nl.y <= nr.y ? nl - pl : nr - pr;                       // the lower foot is the planted one
                if (d.z < 0) back -= d.z;
                pl = nl; pr = nr;
            }
            return back / span;
        }

        static void Apply(SidCharacter ch, Animator anim, AnimatorOverrideController oc, Body b)
        {
            if (!anim) throw new Exception(ch.name + " has no Animator");
            anim.runtimeAnimatorController = oc;
            ch.npc = true; ch.npcStandOffset = b.stand; ch.npcWalkOffset = b.walk; ch.npcAnkle = b.ankle; ch.npcHalfWidth = b.half;
            // the motor's cadence comes from these: give the NPC the stride its own controller really has
            // (walk only: in a jog both feet leave the ground and the planted-foot reading is not reliable, so the jog keeps
            // SidneyStride's clip measurement)
            bool sane = b.strideWalk > 0.15f && b.strideWalk < 1.2f;
            var npc = ch.GetComponentInParent<SidNPC>(); var walker = ch.GetComponentInParent<SidWalker>();
            if (sane && npc) { npc.walkSpeed = b.strideWalk; EditorUtility.SetDirty(npc); }
            if (sane && walker) { walker.walkSpeed = b.strideWalk; EditorUtility.SetDirty(walker); }
            if (PrefabUtility.IsPartOfPrefabInstance(ch)) { PrefabUtility.RecordPrefabInstancePropertyModifications(anim); PrefabUtility.RecordPrefabInstancePropertyModifications(ch); }
            EditorUtility.SetDirty(anim); EditorUtility.SetDirty(ch);
        }

        static void AssignPrefab(Body b, AnimatorOverrideController oc)
        {
            var root = PrefabUtility.LoadPrefabContents(b.path);
            try
            {
                var ch = root.GetComponent<SidCharacter>();
                Apply(ch, ch.animator ? ch.animator : root.GetComponent<Animator>(), oc, b);
                PrefabUtility.SaveAsPrefabAsset(root, b.path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>For a prefab about to be rebuilt by SidneyCharacters.BuildPrefabs or SidneyMeshyExpansion: keep the NPC
        /// controller and measurements Install gave it (never for the heroes or the player), so a rebuild keeps NPC animation.</summary>
        public static void CarryOver(string prefabPath, string id, Animator anim, SidCharacter ch)
        {
            if (IsProtected(id) || !anim || !ch) return;
            var old = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            var oldCh = old ? old.GetComponent<SidCharacter>() : null; var oldAnim = old ? old.GetComponent<Animator>() : null;
            if (!oldCh || !oldCh.npc || !oldAnim || !(oldAnim.runtimeAnimatorController is AnimatorOverrideController oc) || !AssetDatabase.GetAssetPath(oc).StartsWith(Dir + "/")) return;
            anim.runtimeAnimatorController = oc;
            ch.npc = true; ch.npcStandOffset = oldCh.npcStandOffset; ch.npcWalkOffset = oldCh.npcWalkOffset; ch.npcAnkle = oldCh.npcAnkle; ch.npcHalfWidth = oldCh.npcHalfWidth;
        }

        // ------------------------------------------------------------ clips
        /// <summary>An asset folder the AssetDatabase knows about (CreateAsset needs one), parents first.</summary>
        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            Folder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static AnimationClip Save(AnimationClip clip, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing) { EditorUtility.CopySerialized(clip, existing); Object.DestroyImmediate(clip); EditorUtility.SetDirty(existing); return existing; }
            AssetDatabase.CreateAsset(clip, path); return clip;
        }

        /// <summary>A copy of a shared clip for NPCs; standing clips take their height from the feet instead of the
        /// mannequin's original root height, so short storybook legs stay on the ground.</summary>
        static AnimationClip Neutral(string name, AnimationClip src, bool feet)
        {
            var clip = Object.Instantiate(src); clip.name = name;
            var st = AnimationUtility.GetAnimationClipSettings(src);
            if (feet) { st.keepOriginalPositionY = false; st.heightFromFeet = true; }
            AnimationUtility.SetAnimationClipSettings(clip, st);
            return Save(clip, BaseDir + "/" + name + ".anim");
        }

        /// <summary>A clip blended from two: every humanoid track sampled at 30 fps from <paramref name="a"/> at ta(t) and
        /// <paramref name="b"/> at tb(t) and mixed by w(t); rotations renormalised, smooth tangents.</summary>
        static AnimationClip Generate(string name, AnimationClip a, AnimationClip b, float len, Func<float, float> ta, Func<float, float> tb, Func<float, float> w, AnimationClip settingsFrom, bool loop)
        {
            var bindings = AnimationUtility.GetCurveBindings(a).Concat(AnimationUtility.GetCurveBindings(b))
                .GroupBy(x => x.path + "|" + x.propertyName).Select(g => g.First()).Where(x => x.type == typeof(Animator)).ToArray();
            int n = Mathf.Max(2, Mathf.CeilToInt(len * 30));
            float Wrap(float t, float l) => l <= 0 ? 0 : t - Mathf.Floor(t / l) * l;
            var values = new Dictionary<string, float[]>();
            foreach (var bd in bindings)
            {
                var ca = AnimationUtility.GetEditorCurve(a, bd); var cb = AnimationUtility.GetEditorCurve(b, bd);
                var v = new float[n + 1];
                for (int k = 0; k <= n; k++)
                {
                    float t = len * k / n;
                    float va = ca != null ? ca.Evaluate(Wrap(ta(t), a.length)) : cb.Evaluate(Wrap(tb(t), b.length));
                    float vb = cb != null ? cb.Evaluate(Wrap(tb(t), b.length)) : va;
                    v[k] = Mathf.Lerp(va, vb, w(t));
                }
                values[bd.propertyName] = v;
            }
            // blended quaternion tracks (root, IK goals) back to unit length
            foreach (var q in values.Keys.Where(p => p.EndsWith("Q.x")).ToList())
            {
                string s = q.Substring(0, q.Length - 1);
                if (!values.TryGetValue(s + "y", out var y) || !values.TryGetValue(s + "z", out var z) || !values.TryGetValue(s + "w", out var ww)) continue;
                var x = values[q];
                for (int k = 0; k <= n; k++)
                {
                    float m = Mathf.Sqrt(x[k] * x[k] + y[k] * y[k] + z[k] * z[k] + ww[k] * ww[k]);
                    if (m > 1e-6f) { x[k] /= m; y[k] /= m; z[k] /= m; ww[k] /= m; }
                }
            }
            var clip = new AnimationClip { name = name, frameRate = 30 };
            var curves = new AnimationCurve[bindings.Length];
            for (int i = 0; i < bindings.Length; i++)
            {
                var v = values[bindings[i].propertyName]; var keys = new Keyframe[n + 1]; float dt = len / n;
                for (int k = 0; k <= n; k++)
                {
                    float prev = k > 0 ? v[k - 1] : loop ? v[n - 1] : v[k], next = k < n ? v[k + 1] : loop ? v[1] : v[k];
                    float slope = (next - prev) / ((k > 0 && k < n) || loop ? 2 * dt : dt);
                    keys[k] = new Keyframe(len * k / n, v[k], slope, slope);
                }
                curves[i] = new AnimationCurve(keys);
            }
            AnimationUtility.SetEditorCurves(clip, bindings, curves);
            var st = AnimationUtility.GetAnimationClipSettings(settingsFrom);
            st.loopTime = loop; st.loopBlend = loop; st.startTime = 0; st.stopTime = len; st.cycleOffset = 0;
            st.keepOriginalPositionY = false; st.heightFromFeet = true;
            AnimationUtility.SetAnimationClipSettings(clip, st);
            return clip;
        }

        /// <summary>Normalised walk times where the feet pass each other (right foot swinging forward, then left) and where
        /// the left foot is furthest forward (heel strike), from the feet relative to the hips.</summary>
        static (float passA, float passB, float contact) WalkPhases(GameObject prefab, AnimationClip walk)
        {
            var go = Object.Instantiate(prefab); go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            try
            {
                var a = go.GetComponent<Animator>(); a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var hips = a.GetBoneTransform(HumanBodyBones.Hips); var l = a.GetBoneTransform(HumanBodyBones.LeftFoot); var r = a.GetBoneTransform(HumanBodyBones.RightFoot);
                const int N = 120; var dz = new float[N];
                AnimationMode.StartAnimationMode();
                try
                {
                    for (int i = 0; i < N; i++)
                    {
                        AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(go, walk, walk.length * i / N); AnimationMode.EndSampling();
                        dz[i] = go.transform.InverseTransformPoint(l.position).z - go.transform.InverseTransformPoint(r.position).z;
                    }
                }
                finally { AnimationMode.StopAnimationMode(); }
                float passA = -1, passB = -1; int contact = 0;
                for (int i = 0; i < N; i++)
                {
                    int j = (i + 1) % N;
                    float frac = dz[i] / (dz[i] - dz[j] == 0 ? 1e-6f : dz[i] - dz[j]);
                    if (dz[i] > 0 && dz[j] <= 0) passA = (i + frac) / N;           // the right foot comes through
                    if (dz[i] < 0 && dz[j] >= 0) passB = (i + frac) / N;           // the left foot comes through
                    if (dz[i] > dz[contact]) contact = i;
                }
                if (passA < 0 || passB < 0) throw new Exception("Walk_Loop: the feet never pass each other");
                return (passA, passB, (float)contact / N);
            }
            finally { Object.DestroyImmediate(go); }
        }

        // ------------------------------------------------------------ controller
        static AvatarMask UpperBodyMask()
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
            if (!mask) { mask = new AvatarMask { name = "NPC_UpperBody" }; AssetDatabase.CreateAsset(mask, MaskPath); }
            // arms and hands only: the spine and hips stay with the legs underneath (turning, sitting, standing), and the
            // head stays with the base layer, whose IK pass turns it towards whoever they are talking to (SidCharacter
            // look-at); no IK goals either, so the base layer's hand IK (umbrella, snack) is never overridden by a mask
            for (var p = AvatarMaskBodyPart.Root; p < AvatarMaskBodyPart.LastBodyPart; p++)
                mask.SetHumanoidBodyPartActive(p, p == AvatarMaskBodyPart.LeftArm || p == AvatarMaskBodyPart.RightArm
                    || p == AvatarMaskBodyPart.LeftFingers || p == AvatarMaskBodyPart.RightFingers);
            EditorUtility.SetDirty(mask);
            return mask;
        }

        static AnimatorController BuildController(Dictionary<string, AnimationClip> c, Dictionary<string, AnimationClip> src, AvatarMask mask, float contact, float stopIdleOffset)
        {
            AnimationClip C(params string[] names)
            {
                foreach (var n in names) if (src.TryGetValue(n, out var clip) && clip) return clip;
                throw new Exception("NPC controller needs clip " + names[0]);
            }
            AssetDatabase.DeleteAsset(ControllerPath);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            foreach (var (n, t) in new[] { ("Speed", AnimatorControllerParameterType.Float), ("Sitting", AnimatorControllerParameterType.Bool), ("Talking", AnimatorControllerParameterType.Bool),
                ("Kneel", AnimatorControllerParameterType.Bool), ("Dance", AnimatorControllerParameterType.Bool), ("Swim", AnimatorControllerParameterType.Bool), ("Act", AnimatorControllerParameterType.Trigger),
                ("ActId", AnimatorControllerParameterType.Int), ("Jump", AnimatorControllerParameterType.Trigger), ("Down", AnimatorControllerParameterType.Bool),
                ("Turn", AnimatorControllerParameterType.Float), ("Stop", AnimatorControllerParameterType.Trigger), ("StopMirror", AnimatorControllerParameterType.Bool), ("Start", AnimatorControllerParameterType.Trigger) })
                ac.AddParameter(n, t);
            ac.AddParameter(new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            var layers = ac.layers; layers[0].iKPass = true; ac.layers = layers;
            var sm = ac.layers[0].stateMachine;

            // feet-planted states play the NPC clips grounded on the feet: tagged so SidCharacter lifts the hips by the
            // body's measured NPC height there, and by its shared-controller height in the states that play the shared
            // clips at their original height (kneeling, dancing, whole-body gestures)
            AnimatorState S(AnimatorStateMachine m, string name, Motion clip, float speed = 1, bool feet = false, bool mirror = false)
            {
                var s = m.AddState(name); s.motion = clip; s.speed = speed; s.iKOnFeet = feet; s.mirror = mirror; if (feet) s.tag = SidCharacter.NpcFeetTag; return s;
            }
            AnimatorStateTransition T(AnimatorState a, AnimatorState b, float dur = 0.2f, bool exit = false, float exitTime = 0.9f)
            {
                var t = a.AddTransition(b); t.duration = dur; t.hasExitTime = exit; if (exit) t.exitTime = exitTime; return t;
            }

            // locomotion (same Speed scale as the shared controller), feet planted by foot IK
            var loco = ac.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendParameter = "Speed"; tree.useAutomaticThresholds = false;
            tree.AddChild(c["NPC_Idle"], 0f); tree.AddChild(c["NPC_Walk"], SidStride.WalkParam); tree.AddChild(c["NPC_Jog"], SidStride.JogParam); tree.AddChild(C("Sprint_Loop"), 5.8f);
            loco.iKOnFeet = true; loco.tag = SidCharacter.NpcFeetTag; sm.defaultState = loco;
            // turning on the spot: small steps while the motor turns the body
            var turnL = S(sm, "TurnL", c["NPC_TurnStep"], 1, true);
            var turnR = S(sm, "TurnR", c["NPC_TurnStep"], 1, true, true);
            var tl = T(loco, turnL, 0.2f); tl.AddCondition(AnimatorConditionMode.Less, -0.5f, "Turn"); tl.AddCondition(AnimatorConditionMode.Less, 0.4f, "Speed");
            var tr = T(loco, turnR, 0.2f); tr.AddCondition(AnimatorConditionMode.Greater, 0.5f, "Turn"); tr.AddCondition(AnimatorConditionMode.Less, 0.4f, "Speed");
            T(turnL, loco, 0.2f).AddCondition(AnimatorConditionMode.Greater, -0.5f, "Turn");
            T(turnR, loco, 0.2f).AddCondition(AnimatorConditionMode.Less, 0.5f, "Turn");
            T(turnL, loco, 0.15f).AddCondition(AnimatorConditionMode.Greater, 0.6f, "Speed");
            T(turnR, loco, 0.15f).AddCondition(AnimatorConditionMode.Greater, 0.6f, "Speed");
            // a tidy stop from the passing pose (mirrored for the other foot), and a first step from standing
            var stop = S(sm, "Stop", c["NPC_Stop"], 1, true);
            var stopM = S(sm, "StopMirror", c["NPC_Stop"], 1, true, true);
            var start = S(sm, "Start", c["NPC_Start"], 1, true);
            var ts = T(loco, stop, 0.12f); ts.AddCondition(AnimatorConditionMode.If, 0, "Stop"); ts.AddCondition(AnimatorConditionMode.IfNot, 0, "StopMirror");
            var tsm = T(loco, stopM, 0.12f); tsm.AddCondition(AnimatorConditionMode.If, 0, "Stop"); tsm.AddCondition(AnimatorConditionMode.If, 0, "StopMirror");
            foreach (var s in new[] { stop, stopM })
            {
                var back = T(s, loco, 0.2f, true, 0.9f); back.offset = Mathf.Repeat(stopIdleOffset, 1);
                T(s, loco, 0.15f).AddCondition(AnimatorConditionMode.Greater, 0.6f, "Speed");
                // stopped at a sharp corner: straight into the turn on the spot
                T(s, turnL, 0.15f).AddCondition(AnimatorConditionMode.Less, -0.5f, "Turn");
                T(s, turnR, 0.15f).AddCondition(AnimatorConditionMode.Greater, 0.5f, "Turn");
            }
            var tst = T(loco, start, 0.1f); tst.AddCondition(AnimatorConditionMode.If, 0, "Start"); tst.AddCondition(AnimatorConditionMode.Less, 0.3f, "Speed");
            var into = T(start, loco, 0.08f, true, 0.95f); into.offset = contact;          // carries on from the step's last pose
            // sitting
            var sitSm = sm.AddStateMachine("Sit");
            var sitIn = S(sitSm, "SitEnter", C("Sitting_Enter"));
            var sit = S(sitSm, "Sit", c["NPC_SitIdle"]);
            var sitTalk = S(sitSm, "SitTalk", c["NPC_SitTalk"]);
            var sitOut = S(sitSm, "SitExit", C("Sitting_Exit"));
            sitSm.defaultState = sitIn;
            foreach (var s in new[] { loco, turnL, turnR, stop, stopM, start }) T(s, sitIn, 0.15f).AddCondition(AnimatorConditionMode.If, 0, "Sitting");
            T(sitIn, sit, 0.2f, true, 0.92f);
            T(sitIn, sitOut, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0, "Sitting");
            T(sit, sitTalk).AddCondition(AnimatorConditionMode.If, 0, "Talking");
            T(sitTalk, sit).AddCondition(AnimatorConditionMode.IfNot, 0, "Talking");
            T(sit, sitOut).AddCondition(AnimatorConditionMode.IfNot, 0, "Sitting");
            T(sitTalk, sitOut).AddCondition(AnimatorConditionMode.IfNot, 0, "Sitting");
            T(sitOut, loco, 0.2f, true, 0.85f);
            // kneeling, dancing, swimming, jumping, knocked over (as the shared controller)
            var kneel = S(sm, "Kneel", C("Fixing_Kneeling"));
            var dance = S(sm, "Dance", C("Dance_Loop"));
            var swim = S(sm, "Swim", C("Swim_Fwd_Loop", "Swim_Idle_Loop"));
            T(loco, kneel, 0.35f).AddCondition(AnimatorConditionMode.If, 0, "Kneel");
            T(kneel, loco, 0.35f).AddCondition(AnimatorConditionMode.IfNot, 0, "Kneel");
            T(loco, dance, 0.3f).AddCondition(AnimatorConditionMode.If, 0, "Dance");
            T(dance, loco, 0.3f).AddCondition(AnimatorConditionMode.IfNot, 0, "Dance");
            T(loco, swim, 0.4f).AddCondition(AnimatorConditionMode.If, 0, "Swim");
            T(swim, loco, 0.4f).AddCondition(AnimatorConditionMode.IfNot, 0, "Swim");
            var jStart = S(sm, "JumpStart", C("Jump_Start"), 1.3f);
            var jLoop = S(sm, "JumpLoop", C("Jump_Loop"));
            var jLand = S(sm, "JumpLand", C("Jump_Land"), 1.4f);
            T(loco, jStart, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Jump");
            T(jStart, jLoop, 0.12f, true, 0.85f);
            T(jStart, jLand, 0.08f, true, 0.35f).AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            T(jLoop, jLand, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            T(jLand, loco, 0.15f, true, 0.6f);
            var down = S(sm, "Down", C("Death01", "Hit_Chest"), 1.25f);
            foreach (var s in new[] { loco, turnL, turnR, stop, stopM, start, kneel, dance }) T(s, down, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Down");
            T(down, loco, 0.45f).AddCondition(AnimatorConditionMode.IfNot, 0, "Down");
            // whole-body actions stay on the base layer
            foreach (var (name, id, clip, speed) in new[] { ("Interact", 1, C("Interact"), 1f), ("PickUp", 2, C("PickUp_Table"), 1f), ("Cast", 5, C("SH_Cast", "Sword_Attack"), 0.8f), ("Bow", 8, C("SH_Bow"), 1f), ("Stretch", 10, C("SH_Stretch"), 1f) })
            {
                var st = S(sm, name, clip, speed); st.tag = "Gesture";
                var go = T(loco, st, 0.15f); go.AddCondition(AnimatorConditionMode.If, 0, "Act"); go.AddCondition(AnimatorConditionMode.Equals, id, "ActId");
                T(st, loco, 0.25f, true, 0.88f);
                T(st, loco, 0.12f).AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");
            }

            // upper body: talking with the hands, waving, clapping, pointing, cheering, shrugging (SidCharacter fades this
            // layer out while a hand is held by IK: an umbrella, a snack)
            ac.AddLayer("Upper body");
            layers = ac.layers; layers[1].avatarMask = mask; layers[1].defaultWeight = 1; layers[1].blendingMode = AnimatorLayerBlendingMode.Override; layers[1].iKPass = false; ac.layers = layers;
            var up = ac.layers[1].stateMachine;
            var empty = up.AddState("Empty"); up.defaultState = empty;
            var talk = S(up, "Talk", c["NPC_Talk"]);
            var tt = T(empty, talk, 0.3f); tt.AddCondition(AnimatorConditionMode.If, 0, "Talking"); tt.AddCondition(AnimatorConditionMode.IfNot, 0, "Sitting"); tt.AddCondition(AnimatorConditionMode.Less, 0.3f, "Speed");
            T(talk, empty, 0.3f).AddCondition(AnimatorConditionMode.IfNot, 0, "Talking");
            T(talk, empty, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Sitting");
            T(talk, empty, 0.2f).AddCondition(AnimatorConditionMode.Greater, 0.3f, "Speed");
            foreach (var (name, id, clip) in new[] { ("Wave", 3, C("SH_Wave", "Spell_Simple_Enter")), ("Clap", 4, C("SH_Clap", "Interact")), ("Point", 6, C("SH_Point", "Interact")), ("Cheer", 7, C("SH_Cheer")), ("Shrug", 9, C("SH_Shrug")) })
            {
                var st = S(up, name, clip); st.tag = "Gesture";
                foreach (var from in new[] { empty, talk })
                {
                    var go = T(from, st, 0.15f); go.AddCondition(AnimatorConditionMode.If, 0, "Act"); go.AddCondition(AnimatorConditionMode.Equals, id, "ActId");
                }
                T(st, empty, 0.25f, true, 0.88f);
                T(st, empty, 0.12f).AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");
            }
            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();
            Log.Add("controller " + ControllerPath + ": " + ac.layers.Length + " layers, " + ac.parameters.Length + " parameters");
            return ac;
        }

        // ------------------------------------------------------------ preview (needs graphics)
        /// <summary>Acceptance renders: a line-up of NPC bodies standing and walking with the shared controller and with
        /// their NPC controllers (Reports/Sidney/Update2/npc/), with arm angles and hand gaps.</summary>
        [MenuItem("Sidney Harbor/Update 2.0/Preview NPC animation")]
        public static void Preview()
        {
            const string Out = "Update2/npc/"; Directory.CreateDirectory("Reports/Sidney/" + Out);
            var rows = new List<string>();
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var cam = SidneyLook.Setup(null); SidneyLook.SetTime(11);
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.transform.localScale = Vector3.one * 4;
                var paths = SidExpansionNeighbors.Ids.Select(id => "Assets/Sidney/Expansion/Prefabs/" + id + ".prefab")
                    .Concat(new[] { "nora", "maggie", "folk_3", "folk_7" }.Select(id => SidneyCharacters.PrefabDir + "/" + id + ".prefab")).ToArray();
                var shared = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SidneyCharacters.ControllerPath);
                var anims = new List<(Animator a, RuntimeAnimatorController npc, SidCharacter ch)>();
                for (int i = 0; i < paths.Length; i++)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]); if (!prefab) continue;
                    var go = Object.Instantiate(prefab); go.name = prefab.name;
                    go.transform.SetPositionAndRotation(new Vector3(-(paths.Length - 1) * 0.7f + i * 1.4f, 0, 0), Quaternion.Euler(0, 180, 0));
                    var a = go.GetComponent<Animator>(); a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    anims.Add((a, a.runtimeAnimatorController, go.GetComponent<SidCharacter>()));
                }
                foreach (var (label, npc) in new[] { ("shared", false), ("npc", true) })
                    foreach (var (pose, speed) in new[] { ("idle", 0f), ("walk", SidStride.WalkParam) })
                    {
                        foreach (var (a, rac, ch) in anims)
                        {
                            a.runtimeAnimatorController = npc ? rac : shared; a.Rebind(); a.SetFloat("Speed", speed); a.Play("Locomotion", 0, 0);
                            var p = a.transform.position; p.y = npc && ch && ch.npc ? Mathf.Lerp(ch.npcStandOffset, ch.npcWalkOffset, speed / SidStride.WalkParam) : ch ? ch.standingHeightOffset : 0; a.transform.position = p;
                        }
                        for (int f = 0; f < 14; f++) foreach (var (a, _, _) in anims) a.Update(1 / 30f);
                        foreach (var (a, _, _) in anims) rows.Add(label + " " + pose + " " + Pose(a));
                        SidneyPipelineTest.Shot(cam, new Vector3(0, 1.0f, -6.4f), new Vector3(0, 0.62f, 0), Out + label + "-" + pose + ".png", 40, 1600, 720);
                    }
                rows.Add("OK");
            }
            catch (Exception e) { rows.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/" + Out + "preview.txt", rows);
        }

        /// <summary>Degrees from hanging straight down in the body's front plane, elbow bend, stance width, hands from hips.</summary>
        static string Pose(Animator a)
        {
            Vector3 P(HumanBodyBones b) => a.transform.InverseTransformPoint(a.GetBoneTransform(b).position);
            float Out(HumanBodyBones from, HumanBodyBones to) { var d = P(to) - P(from); return Mathf.Atan2(Mathf.Abs(d.x), -d.y) * Mathf.Rad2Deg; }
            float Bend(HumanBodyBones x, HumanBodyBones y, HumanBodyBones z) => 180 - Vector3.Angle(P(x) - P(y), P(z) - P(y));
            return string.Format("{0}: upper arm out L {1:0} R {2:0}, elbow bend L {3:0} R {4:0}, feet apart {5:0.000} m, hands from hips L {6:0.000} R {7:0.000} m",
                a.name, Out(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm), Out(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm),
                Bend(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand), Bend(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand),
                Mathf.Abs(P(HumanBodyBones.LeftFoot).x - P(HumanBodyBones.RightFoot).x),
                Mathf.Abs(P(HumanBodyBones.LeftHand).x - P(HumanBodyBones.LeftUpperLeg).x), Mathf.Abs(P(HumanBodyBones.RightHand).x - P(HumanBodyBones.RightUpperLeg).x));
        }
    }
}
