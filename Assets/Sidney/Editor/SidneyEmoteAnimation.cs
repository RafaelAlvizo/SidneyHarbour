using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>The player's emotes (Emotes update, November 2026): a natural wave (key 1), the handshake (key 2: hold a
    /// hand out, a friend shakes it) and two more dances (keys 4 and 5; key 3 keeps the library's Dance_Loop).
    /// Each clip is described the way you would describe it to a person: where each hand and elbow goes, which way the
    /// palm faces, where the feet stay planted, how the hips bounce and sway on the beat.  A small solver finds the
    /// humanoid muscle values that put Alex's real skeleton there, frame by frame, on top of the idle's breathing, and the
    /// result is saved as ordinary humanoid clips, so they retarget to every wearable body like the rest of the library.
    /// The solver measures the skeleton itself, so no muscle's sign or range has to be known in advance.
    /// <see cref="Wire"/> adds the clips to SidneyCharacter.controller (SidneyCharacters.BuildController calls it too).
    ///   Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyEmoteAnimation.BuildAndPreview -Graphics -LogDir Reports/Sidney/Emotes
    /// writes the clips, wires them, and renders check sheets of every clip to Reports/Sidney/Emotes.</summary>
    public static class SidneyEmoteAnimation
    {
        public const string WaveClip = "SH_WaveHello", OfferClip = "SH_HandOffer", ShakeClip = "SH_HandShake",
            GrooveClip = "SH_DanceGroove", DiscoClip = "SH_DanceDisco";
        /// <summary>ActId of the handshake gesture (SidCharacter.Action.Handshake).</summary>
        public const int HandshakeAct = 11;
        const string Reference = SidneyCharacters.PrefabDir + "/hero_explorer.prefab";
        const string LogDir = "Reports/Sidney/Emotes";
        const float Fps = 30, Beat = 0.5f;       // the dances are at 120 beats a minute, eight beats a loop
        static readonly List<string> Log = new List<string>();

        // ------------------------------------------------------------ entry points
        [MenuItem("Sidney/Emotes/Build emote clips")]
        public static void Build()
        {
            Log.Clear();
            try { Generate(); Wire(); AssetDatabase.SaveAssets(); Log.Add("OK"); }
            catch (Exception e) { Log.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory(LogDir);
            File.WriteAllLines(LogDir + "/emotes-log.txt", Log);
        }

        /// <summary>Build, then render check sheets of every clip, and quit in batch mode.
        /// -sidneyEmoteBodies "hero_explorer,woodland_wanderer" picks the bodies (default Alex).</summary>
        public static void BuildAndPreview()
        {
            Build();
            var log = new List<string>();
            try
            {
                string who = SidneyHarbor.Game.SidSave.Arg("-sidneyEmoteBodies") ?? SidneyHarbor.Game.SidLooks.DefaultModel;
                foreach (var (sheet, poses) in Sheets) SidneyAvatarPreview.Render(who, poses, LogDir, 240, 320, log, "-" + sheet);
                log.Add("OK");
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines(LogDir + "/preview-log.txt", log);
            if (Application.isBatchMode) EditorApplication.Exit(Log.Contains("OK") && log.Contains("OK") ? 0 : 1);
        }

        static readonly (string, string)[] Sheets =
        {
            ("wave", Poses(WaveClip, .08f, .17f, .25f, .33f, .42f, .55f, .68f, .9f)),
            ("hand", Poses(OfferClip, 0) + "," + Poses(ShakeClip, .06f, .12f, .18f, .3f, .5f, .7f, .9f)),
            ("groove", Poses(GrooveClip, 0, .0625f, .125f, .1875f, .25f, .3125f, .375f, .4375f)),
            ("disco", Poses(DiscoClip, .03f, .09f, .16f, .22f, .56f, .62f, .84f, .9f)),
        };
        static string Poses(string clip, params float[] at) =>
            string.Join(",", at.Select(f => clip + "@" + f.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)));

        // ------------------------------------------------------------ the emotes
        static IEnumerable<Emote> Emotes()
        {
            // The bodies are storybook proportions (a big head, arms about a quarter metre long), so every pose reaches
            // well away from the body: a hand kept close to the torso disappears against the head and chest.
            // 1 - hello: the arm swings up and out to the side, the hand well clear of the head, palm to the friend,
            //     waving from the elbow with a loose wrist
            yield return new Emote
            {
                name = WaveClip, length = 2.6f,
                body = (r, t) =>
                {
                    float w = WaveUp(t);
                    r.Tilt(.08f * w);            // a friendly tilt of the head towards the hand
                    r.Lean(-.05f * w);           // the body balances a touch the other way
                    r.Nod(-.08f * w);            // chin up: hello!
                },
                arm = (r, t, side) =>
                {
                    if (side < 0) return null;
                    float amp = 26 * Ease(.28f, .55f, t) * (1 - Ease(1.62f, 1.98f, t));
                    float a = amp * Mathf.Sin(2 * Mathf.PI * 2.3f * (t - .3f));
                    float wrist = 1.4f * amp * Mathf.Sin(2 * Mathf.PI * 2.3f * (t - .36f));     // the wrist follows a moment later
                    // arm frame: x outward, y up, z forward; the forearm swings about the forward axis, the elbow gives a little
                    var upper = Rot(new Vector3(.95f, .18f, .26f), Vector3.forward, -.15f * a);
                    var fore = Rot(new Vector3(.42f, .89f, .14f), Vector3.forward, a);
                    var fingers = Rot(new Vector3(.3f, 1, .05f), Vector3.forward, wrist);
                    return Pose(r, side, upper, fore, fingers, new Vector3(0, .05f, 1), WaveUp(t), .9f);
                },
            };
            // 2 - the hand held well out in front for a handshake, thumb up, palm in, at the middle of the body, eyes on
            //     the friend (held as long as you like)
            yield return new Emote
            {
                name = OfferClip, length = 2f, loop = true,
                body = (r, t) => { r.Bend(.04f); r.Nod(-.06f); },
                arm = (r, t, side) => side < 0 ? (ArmPlan?)null : Offer(r, 1, .01f * Mathf.Sin(Mathf.PI * t)),
            };
            // 2 - ...and shaken: three firm pumps with a little nod, then the arm comes back down
            yield return new Emote
            {
                name = ShakeClip, length = 2f,
                body = (r, t) =>
                {
                    float w = 1 - Ease(1.35f, 1.95f, t);
                    r.Bend(.04f * w); r.Nod((-.06f + .14f * Bump(.1f, .4f, .8f, t)) * w);
                    r.Shift(Vector3.up * (.015f * r.legLen * Pump(t)));
                },
                arm = (r, t, side) => side < 0 ? (ArmPlan?)null : Offer(r, 1 - Ease(1.35f, 1.95f, t), .14f * Pump(t)),
            };
            // 4 - the groove: step out and back on each beat (right, then left), a bounce in the knees, fists pumping in turn
            yield return new Emote
            {
                name = GrooveClip, length = 8 * Beat, loop = true,
                foot = (r, t, side) => GrooveFoot(r, t / Beat, side),
                body = (r, t) =>
                {
                    float b = t / Beat;
                    float sway = GrooveOut(b, 1) - GrooveOut(b, -1);              // toward the foot that stepped out
                    float dip = .5f + .5f * Mathf.Cos(2 * Mathf.PI * b);            // down on every beat
                    r.Shift(new Vector3(.09f * r.legLen * sway, -.05f * r.legLen * dip, 0));
                    r.TurnBody(0, 8 * sway, 0);
                    r.Lean(-.06f * sway);
                    r.Twist(-.12f * Mathf.Sin(Mathf.PI * b));                      // shoulders against the hips
                    r.Nod(.07f * dip - .1f);                                        // chin up, bobbing on the beat
                    r.Tilt(.07f * sway);
                },
                arm = (r, t, side) =>
                {
                    float b = t / Beat;
                    float swing = side * Mathf.Cos(Mathf.PI * b);                 // one fist forward as the other goes back
                    var upper = new Vector3(.45f, -.80f, .10f + .55f * swing);    // elbows out from the sides
                    var fore = new Vector3(.05f, .15f + .30f * swing, 1);          // forearms out in front, fists pumping
                    return Pose(r, side, upper, fore, new Vector3(0, .1f, 1), new Vector3(-1, 0, 0), 1, .05f);
                },
            };
            // 5 - disco: point up to the right and down across, the hips popping the other way, other hand on the hip;
            //     then the arms roll over each other in front of the chest and roll it up
            yield return new Emote
            {
                name = DiscoClip, length = 8 * Beat, loop = true,
                body = (r, t) =>
                {
                    float b = t / Beat, p = DiscoPointing(b), v = DiscoUp(b);
                    float dip = .5f + .5f * Mathf.Cos(2 * Mathf.PI * b);
                    float hip = p * (1 - 2 * v) + (1 - p) * .6f * Mathf.Sin(Mathf.PI * b);
                    r.Shift(new Vector3(.08f * r.legLen * hip, -.045f * r.legLen * dip, 0));
                    r.TurnBody(0, 6 * hip * p, 0);
                    r.Lean(-.08f * hip);
                    r.Look(p * (.3f * v - .15f * (1 - v)));                         // eyes on the pointing hand
                    r.Nod(p * (-.2f * v + .06f * (1 - v)) + (1 - p) * (.07f * dip - .1f));
                },
                arm = (r, t, side) =>
                {
                    float b = t / Beat, p = DiscoPointing(b), v = DiscoUp(b);
                    var roll = DiscoRoll(r, b, side);
                    ArmPlan point;
                    if (side > 0)
                    {
                        // up and out to the side, well clear of the head; down and across in front of the body
                        Vector3 upU = new Vector3(.80f, .58f, .18f), upF = new Vector3(.78f, .60f, .18f);
                        Vector3 dnU = new Vector3(-.05f, -.80f, .60f), dnF = new Vector3(-.50f, -.70f, .52f);
                        var fore = Vector3.Slerp(dnF, upF, v);
                        point = Pose(r, side, Vector3.Slerp(dnU, upU, v), fore, fore, Vector3.zero, 1, .05f, 1);
                    }
                    else point = HandOnHip(r, side);
                    return Mix(roll, point, p);
                },
            };
        }

        static float WaveUp(float t) => Ease(0, .42f, t) * (1 - Ease(1.95f, 2.55f, t));

        /// <summary>The handshake hand: at the middle of the body, a little below the chest and well out in front, so two
        /// friends' hands meet halfway between them.  <paramref name="pump"/> raises it (in arm lengths).</summary>
        static ArmPlan Offer(Rig r, float w, float pump)
        {
            var fr = r.ArmFrame(1);
            var hand = r.Mid + fr.u * ((-.28f + pump) * r.L) + fr.f * (.88f * r.L) + fr.r * (.10f * r.L);
            // the elbow a little below and outside the straight line to the hand: an easy, nearly straight arm
            var elbow = Vector3.Lerp(fr.o, hand, r.upper / r.L) + fr.u * (-.07f * r.L) + fr.r * (.05f * r.L);
            return new ArmPlan { hand = hand, elbow = elbow, fingers = fr.Dir(new Vector3(-.25f, -.05f + .8f * pump, 1)), palm = fr.Dir(new Vector3(-1, 0, .1f)), w = w, open = .75f, point = float.NaN };
        }
        static float Pump(float t) => Ease(.06f, .18f, t) * (1 - Ease(1.0f, 1.28f, t)) * Mathf.Sin(2 * Mathf.PI * 2.6f * (t - .1f));

        /// <summary>Step-tap: on beat 0 the right foot steps out and on beat 1 it comes back; beats 2 and 3 the left foot.</summary>
        static float GrooveOut(float b, int side)
        {
            float k = Mathf.Repeat(b, 4), start = side > 0 ? 0 : 2;
            return Ease(start, start + .45f, k) * (1 - Ease(start + 1, start + 1.45f, k));
        }
        static Vector3 GrooveFoot(Rig r, float b, int side)
        {
            float k = Mathf.Repeat(b, 4), start = side > 0 ? 0 : 2, lift = 0;
            if (k >= start && k < start + .45f) lift = Mathf.Sin(Mathf.PI * (k - start) / .45f);
            else if (k >= start + 1 && k < start + 1.45f) lift = Mathf.Sin(Mathf.PI * (k - start - 1) / .45f);
            return new Vector3(side * .24f * r.legLen * GrooveOut(b, side), .07f * r.legLen * lift, 0);
        }

        /// <summary>1 while pointing (beats 0-4), 0 while rolling (beats 4-8), easing across at both ends of the loop.</summary>
        static float DiscoPointing(float b)
        {
            float k = Mathf.Repeat(b + .3f, 8);
            return Ease(0, .5f, k) * (1 - Ease(4, 4.5f, k));
        }
        /// <summary>The pointing hand: up on even beats, down on odd ones, snapping there at the start of the beat.</summary>
        static float DiscoUp(float b)
        {
            int k = Mathf.FloorToInt(Mathf.Repeat(b, 8));
            float now = k % 2 == 0 ? 1 : 0;
            return Mathf.Lerp(1 - now, now, Ease(0, .3f, b - Mathf.Floor(b)));
        }
        static ArmPlan DiscoRoll(Rig r, float b, int side)
        {
            var fr = r.ArmFrame(side);
            float k = Mathf.Repeat(b, 8), phi = 2 * Mathf.PI * b + (side > 0 ? 0 : Mathf.PI);
            var c = r.Mid + fr.u * ((-.25f + .32f * Ease(5.8f, 7.4f, k)) * r.L) + fr.f * (.62f * r.L);
            var hand = c + fr.r * (.10f * r.L) + (fr.u * Mathf.Sin(phi) + fr.f * Mathf.Cos(phi)) * (.15f * r.L);
            var elbow = fr.o + fr.Dir(new Vector3(.75f, -.45f, .45f)) * r.upper;
            return new ArmPlan { hand = hand, elbow = elbow, fingers = fr.Dir(new Vector3(-.75f, 0, .65f)), palm = fr.Dir(new Vector3(0, -1, 0)), w = 1, open = .05f, point = float.NaN };
        }
        static ArmPlan HandOnHip(Rig r, int side)
        {
            var fr = r.ArmFrame(side);
            var hip = r.Bone(side > 0 ? HumanBodyBones.RightUpperLeg : HumanBodyBones.LeftUpperLeg).position;
            var hand = hip + fr.r * (.16f * r.L) + fr.u * (.10f * r.L) + fr.f * (.02f * r.L);
            var elbow = fr.o + fr.Dir(new Vector3(.85f, -.45f, -.25f)) * r.upper;
            return new ArmPlan { hand = hand, elbow = elbow, fingers = fr.Dir(new Vector3(-.25f, -.35f, .9f)), palm = fr.Dir(new Vector3(-1, 0, 0)), w = 1, open = .7f, point = float.NaN };
        }

        // ------------------------------------------------------------ describing a pose
        sealed class Emote
        {
            public string name; public float length; public bool loop;
            /// <summary>Hips, spine and head (Rig.Shift / TurnBody / Bend / Lean / Twist / Nod / Look / Tilt).</summary>
            public Action<Rig, float> body;
            /// <summary>Per arm (side -1 left, +1 right): where it goes, or null for the idle's own arm.</summary>
            public Func<Rig, float, int, ArmPlan?> arm;
            /// <summary>Per foot: how far it has moved from where the idle plants it (metres; x right, y up, z forward).</summary>
            public Func<Rig, float, int, Vector3> foot;
        }

        struct ArmPlan
        {
            public Vector3 hand, elbow;       // where the wrist and elbow go (world)
            public Vector3 fingers, palm;     // which way the fingers point and the palm faces (zero: either)
            public float w;                   // 0 = the idle's arm, 1 = this pose
            public float open, point;         // fingers 0 = fist .. 1 = straight (NaN keeps the idle hand); the index alone (NaN = as the rest)
        }

        static ArmPlan Pose(Rig r, int side, Vector3 upperDir, Vector3 foreDir, Vector3 fingers, Vector3 palm, float w, float open, float point = float.NaN)
        {
            var fr = r.ArmFrame(side);
            var elbow = fr.o + fr.Dir(upperDir) * r.upper;
            return new ArmPlan
            {
                elbow = elbow, hand = elbow + fr.Dir(foreDir) * r.fore,
                fingers = fingers == Vector3.zero ? Vector3.zero : fr.Dir(fingers), palm = palm == Vector3.zero ? Vector3.zero : fr.Dir(palm),
                w = w, open = open, point = point,
            };
        }

        static ArmPlan? Mix(ArmPlan a, ArmPlan b, float k)
        {
            Vector3 Dir(Vector3 x, Vector3 y) => x == Vector3.zero ? (k > .5f ? y : Vector3.zero) : y == Vector3.zero ? (k > .5f ? Vector3.zero : x) : Vector3.Slerp(x, y, k);
            float F(float x, float y) => float.IsNaN(x) ? (k > .5f ? y : x) : float.IsNaN(y) ? (k > .5f ? y : x) : Mathf.Lerp(x, y, k);
            return new ArmPlan
            {
                hand = Vector3.Lerp(a.hand, b.hand, k), elbow = Vector3.Lerp(a.elbow, b.elbow, k),
                fingers = Dir(a.fingers, b.fingers), palm = Dir(a.palm, b.palm),
                w = Mathf.Lerp(a.w, b.w, k), open = F(a.open, b.open), point = float.IsNaN(a.point) && float.IsNaN(b.point) ? float.NaN : F(float.IsNaN(a.point) ? a.open : a.point, float.IsNaN(b.point) ? b.open : b.point),
            };
        }

        static float Ease(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
        static float Bump(float a, float peak, float b, float t) => t < peak ? Ease(a, peak, t) : 1 - Ease(peak, b, t);
        static Vector3 Rot(Vector3 v, Vector3 axis, float degrees) => Quaternion.AngleAxis(degrees, axis) * v;

        /// <summary>Directions about a shoulder: x outward (to the right for the right arm, to the left for the left one),
        /// y up the spine, z forward, so one description mirrors onto either arm.</summary>
        struct Frame
        {
            public Vector3 o, r, u, f;
            public Vector3 Dir(Vector3 v) => (r * v.x + u * v.y + f * v.z).normalized;
        }

        // ------------------------------------------------------------ the body being posed
        sealed class Rig
        {
            public readonly Animator an;
            readonly HumanPoseHandler handler;
            public HumanPose pose;
            readonly AnimationClip idle;
            public readonly float idleLen;
            public float L, upper, fore, legLen;   // arm length (shoulder to wrist) and its two parts; hip to ankle
            float unit = 1;                        // metres the skeleton moves for one unit of bodyPosition
            // which way each nudge turns its bone on this rig (measured, so the descriptions never depend on conventions)
            float spineFwd = 1, chestFwd = 1, neckNod = 1, headNod = 1, neckTurn = 1, headTurn = 1, spineSide = 1, chestSide = 1, tilt = 1, twist = 1;
            readonly float[] straightness = new float[9];   // index-finger reach at muscle -1 .. 1 (straight = fingers out)

            public Rig(GameObject go, AnimationClip idle)
            {
                an = go.GetComponentInChildren<Animator>();
                if (!an || !an.avatar || !an.isHuman) throw new Exception("the reference body is not a humanoid");
                an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                this.idle = idle; idleLen = idle.length;
                handler = new HumanPoseHandler(an.avatar, an.transform);
                pose.muscles = new float[HumanTrait.MuscleCount];
                SampleIdle(0);
                Vector3 P(HumanBodyBones b) => Bone(b).position;
                upper = (P(HumanBodyBones.RightLowerArm) - P(HumanBodyBones.RightUpperArm)).magnitude;
                fore = (P(HumanBodyBones.RightHand) - P(HumanBodyBones.RightLowerArm)).magnitude;
                L = upper + fore;
                legLen = (P(HumanBodyBones.RightLowerLeg) - P(HumanBodyBones.RightUpperLeg)).magnitude + (P(HumanBodyBones.RightFoot) - P(HumanBodyBones.RightLowerLeg)).magnitude;
                var hips = Bone(HumanBodyBones.Hips); float y0 = hips.position.y;
                pose.bodyPosition += Vector3.up * .1f; Apply(); unit = Mathf.Max(.05f, (hips.position.y - y0) / .1f);
                pose.bodyPosition -= Vector3.up * .1f; Apply();
                spineFwd = Turn("Spine Front-Back", HumanBodyBones.Spine, Vector3.right);
                chestFwd = Turn("Chest Front-Back", HumanBodyBones.Chest, Vector3.right);
                neckNod = Turn("Neck Nod Down-Up", HumanBodyBones.Neck, Vector3.right);
                headNod = Turn("Head Nod Down-Up", HumanBodyBones.Head, Vector3.right);
                neckTurn = Turn("Neck Turn Left-Right", HumanBodyBones.Neck, Vector3.up);
                headTurn = Turn("Head Turn Left-Right", HumanBodyBones.Head, Vector3.up);
                spineSide = -Turn("Spine Left-Right", HumanBodyBones.Spine, Vector3.forward);     // + about forward tips the top left
                chestSide = -Turn("Chest Left-Right", HumanBodyBones.Chest, Vector3.forward);
                tilt = -Turn("Head Tilt Left-Right", HumanBodyBones.Head, Vector3.forward);
                twist = Turn("Chest Twist Left-Right", HumanBodyBones.Chest, Vector3.up);
                MeasureFingers();
            }

            public Transform Bone(HumanBodyBones b) => an.GetBoneTransform(b);
            public void Apply() => handler.SetHumanPose(ref pose);
            public Vector3 Mid => (Bone(HumanBodyBones.LeftUpperArm).position + Bone(HumanBodyBones.RightUpperArm).position) * .5f;

            /// <summary>The idle at time <paramref name="t"/>, played through the animator as the game plays it.</summary>
            public void SampleIdle(float t)
            {
                var graph = PlayableGraph.Create("emote idle");
                try
                {
                    graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    var output = AnimationPlayableOutput.Create(graph, "out", an);
                    var cp = AnimationClipPlayable.Create(graph, idle);
                    cp.SetApplyFootIK(false); output.SetSourcePlayable(cp);
                    cp.SetTime(t); graph.Evaluate(0f);
                }
                finally { graph.Destroy(); }
                handler.GetHumanPose(ref pose);
            }

            public Frame ArmFrame(int side)
            {
                var ls = Bone(HumanBodyBones.LeftUpperArm).position; var rs = Bone(HumanBodyBones.RightUpperArm).position;
                var right = (rs - ls).normalized;
                var up = Vector3.ProjectOnPlane(Bone(HumanBodyBones.Neck).position - Bone(HumanBodyBones.Hips).position, right).normalized;
                return new Frame { o = side > 0 ? rs : ls, r = right * side, u = up, f = Vector3.Cross(right, up) };
            }

            /// <summary>Which way the fingers of a hand point and its palm faces (false without finger bones).</summary>
            public bool Palm(int side, out Vector3 fingers, out Vector3 palm)
            {
                bool R = side > 0;
                var hand = Bone(R ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                var mid = Bone(R ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
                var index = Bone(R ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
                var little = Bone(R ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
                fingers = palm = Vector3.zero;
                if (!hand || !mid || !index || !little) return false;
                fingers = (mid.position - hand.position).normalized;
                palm = Vector3.Cross(fingers, index.position - little.position).normalized * side;   // T-pose: both palms down
                return true;
            }

            // nudges, in the body's own terms (signs measured above)
            public void Shift(Vector3 metres) => pose.bodyPosition += metres / unit;
            public void TurnBody(float pitch, float yaw, float roll) => pose.bodyRotation = Quaternion.Euler(pitch, yaw, roll) * pose.bodyRotation;
            public void Bend(float forward) { Add("Spine Front-Back", spineFwd * forward); Add("Chest Front-Back", chestFwd * forward * .5f); }
            public void Lean(float right) { Add("Spine Left-Right", spineSide * right); Add("Chest Left-Right", chestSide * right * .5f); }
            public void Twist(float right) { Add("Chest Twist Left-Right", twist * right); }
            public void Nod(float down) { Add("Neck Nod Down-Up", neckNod * down * .6f); Add("Head Nod Down-Up", headNod * down * .5f); }
            public void Look(float right) { Add("Neck Turn Left-Right", neckTurn * right * .6f); Add("Head Turn Left-Right", headTurn * right * .5f); }
            public void Tilt(float right) => Add("Head Tilt Left-Right", tilt * right);
            void Add(string muscle, float v) => pose.muscles[M(muscle)] += v;

            /// <summary>The sign of the turn a muscle gives its bone about a body axis as it grows (+1 when it is a positive
            /// rotation about the axis: forward for x, to the right for y, over to the left for z).</summary>
            float Turn(string muscle, HumanBodyBones bone, Vector3 axis)
            {
                var b = Bone(bone); if (!b) return 1;
                int i = M(muscle); float v0 = pose.muscles[i];
                Apply(); var q0 = b.rotation;
                pose.muscles[i] = v0 + .3f; Apply(); var q1 = b.rotation;
                pose.muscles[i] = v0; Apply();
                (q1 * Quaternion.Inverse(q0)).ToAngleAxis(out float angle, out Vector3 about);
                if (angle > 180) angle -= 360;
                float s = Vector3.Dot(about, axis) * angle;
                Log.Add("  " + muscle + " +0.3 turns " + bone + " " + s.ToString("0.0") + " deg about " + axis);
                return s < 0 ? -1 : 1;
            }

            void MeasureFingers()
            {
                var hand = Bone(HumanBodyBones.RightHand); var tip = Bone(HumanBodyBones.RightIndexDistal);
                var parts = new[] { "Right Index 1 Stretched", "Right Index 2 Stretched", "Right Index 3 Stretched" }.Where(n => MuscleIndex().ContainsKey(n)).Select(M).ToArray();
                if (!hand || !tip || parts.Length == 0) { for (int k = 0; k < 9; k++) straightness[k] = k; return; }
                var keep = parts.Select(i => pose.muscles[i]).ToArray();
                for (int k = 0; k < 9; k++)
                {
                    foreach (var i in parts) pose.muscles[i] = -1 + k * .25f;
                    Apply(); straightness[k] = (tip.position - hand.position).magnitude;
                }
                for (int j = 0; j < parts.Length; j++) pose.muscles[parts[j]] = keep[j];
                Apply();
                Log.Add("  index reach at -1..1: " + string.Join(" ", straightness.Select(d => (d * 100).ToString("0.0"))) + " cm");
            }

            /// <summary>The finger muscle value that makes a finger <paramref name="open"/> straight: 0 = as curled as it
            /// goes, 1 = as straight as it goes (read off the measured reach, whichever way this rig's muscles run).</summary>
            public float FingerMuscle(float open)
            {
                float lo = straightness.Min(), hi = straightness.Max(), want = Mathf.Lerp(lo, hi, Mathf.Clamp01(open));
                float best = 0, err = float.MaxValue;
                for (int k = 0; k <= 80; k++)
                {
                    float v = -1 + k * .025f, f = v * 4 + 4; int a = Mathf.Clamp(Mathf.FloorToInt(f), 0, 7);
                    float e = Mathf.Abs(Mathf.Lerp(straightness[a], straightness[a + 1], f - a) - want);
                    if (e < err - 1e-6f) { err = e; best = v; }
                }
                return best;
            }

            public void Dispose() => handler.Dispose();
        }

        // ------------------------------------------------------------ the solver
        static Dictionary<string, int> muscleIndex;
        static Dictionary<string, int> MuscleIndex()
        {
            if (muscleIndex != null) return muscleIndex;
            muscleIndex = new Dictionary<string, int>();
            for (int i = 0; i < HumanTrait.MuscleCount; i++) muscleIndex[HumanTrait.MuscleName[i]] = i;
            return muscleIndex;
        }
        static int M(string name) => MuscleIndex().TryGetValue(name, out int i) ? i : throw new Exception("no humanoid muscle \"" + name + "\"");

        static readonly string[] ArmParts = { "Shoulder Down-Up", "Shoulder Front-Back", "Arm Down-Up", "Arm Front-Back", "Arm Twist In-Out", "Forearm Stretch", "Forearm Twist In-Out", "Hand Down-Up", "Hand In-Out" };
        static readonly float[] ArmHold = { .03f, .03f, .001f, .001f, .002f, .001f, .002f, .004f, .004f };   // how much each prefers its idle value
        static readonly string[] LegParts = { "Upper Leg Front-Back", "Upper Leg In-Out", "Upper Leg Twist In-Out", "Lower Leg Stretch", "Foot Up-Down", "Foot Twist In-Out" };
        static readonly float[] LegHold = { .001f, .002f, .004f, .001f, .002f, .004f };
        static int[] Vars(int side, string[] parts) => parts.Select(p => M((side > 0 ? "Right " : "Left ") + p)).ToArray();

        /// <summary>Coordinate descent with a step per muscle that grows while it helps and halves when it doesn't.</summary>
        static void Solve(Rig r, int[] vars, float[] rest, float[] hold, Func<float> measure, int iterations)
        {
            var m = r.pose.muscles;
            float Error()
            {
                r.Apply();
                float e = measure();
                for (int k = 0; k < vars.Length; k++)
                {
                    float v = m[vars[k]], d = v - rest[k], over = Mathf.Abs(v) - 1;
                    e += hold[k % hold.Length] * d * d;
                    if (over > 0) e += 5 * over * over;
                }
                return e;
            }
            float best = Error();
            var step = new float[vars.Length];
            for (int k = 0; k < step.Length; k++) step[k] = .06f;
            for (int it = 0; it < iterations; it++)
            {
                float largest = 0;
                for (int k = 0; k < vars.Length; k++)
                {
                    int i = vars[k]; float v0 = m[i];
                    m[i] = v0 + step[k]; float e = Error();
                    if (e < best) { best = e; step[k] = Mathf.Min(step[k] * 1.4f, .25f); }
                    else
                    {
                        m[i] = v0 - step[k]; e = Error();
                        if (e < best) { best = e; step[k] = Mathf.Min(step[k] * 1.4f, .25f); }
                        else { m[i] = v0; step[k] *= .5f; }
                    }
                    largest = Mathf.Max(largest, step[k]);
                }
                if (largest < .0008f) break;
            }
            r.Apply();
        }

        static float SolveArm(Rig r, int side, ArmPlan p, float[] idleMuscles, int iterations)
        {
            var vars = Vars(side, ArmParts);
            var hand = r.Bone(side > 0 ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            var elbow = r.Bone(side > 0 ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
            float inv = 1 / (r.L * r.L);
            float Measure()
            {
                float e = (hand.position - p.hand).sqrMagnitude * inv + .35f * (elbow.position - p.elbow).sqrMagnitude * inv;
                if ((p.fingers != Vector3.zero || p.palm != Vector3.zero) && r.Palm(side, out var fd, out var pn))
                {
                    if (p.fingers != Vector3.zero) e += .12f * (1 - Vector3.Dot(fd, p.fingers));
                    if (p.palm != Vector3.zero) e += .12f * (1 - Vector3.Dot(pn, p.palm));
                }
                return e;
            }
            Solve(r, vars, vars.Select(i => idleMuscles[i]).ToArray(), ArmHold, Measure, iterations);
            return (hand.position - p.hand).magnitude;
        }

        /// <summary>Both legs at once (each one's pose moves the body's centre, and with it the other foot).</summary>
        static float SolveLegs(Rig r, Vector3[] ankleAt, Vector3[] toeAt, float[] idleMuscles, int iterations)
        {
            var vars = Vars(-1, LegParts).Concat(Vars(1, LegParts)).ToArray();
            var ankle = new[] { r.Bone(HumanBodyBones.LeftFoot), r.Bone(HumanBodyBones.RightFoot) };
            var toe = new[] { r.Bone(HumanBodyBones.LeftToes), r.Bone(HumanBodyBones.RightToes) };
            var knee = new[] { r.Bone(HumanBodyBones.LeftLowerLeg), r.Bone(HumanBodyBones.RightLowerLeg) };
            var hip = new[] { r.Bone(HumanBodyBones.LeftUpperLeg), r.Bone(HumanBodyBones.RightUpperLeg) };
            float inv = 1 / (r.legLen * r.legLen);
            float Measure()
            {
                float e = 0;
                for (int s = 0; s < 2; s++)
                {
                    e += (ankle[s].position - ankleAt[s]).sqrMagnitude * inv;
                    if (toe[s]) e += .5f * (toe[s].position - toeAt[s]).sqrMagnitude * inv;
                    // the knee bends forward, over the toes
                    Vector3 a = hip[s].position, b = ankle[s].position, k = knee[s].position;
                    var off = k - (a + Vector3.Project(k - a, b - a));
                    if (off.sqrMagnitude > 1e-6f) e += .02f * (1 - Vector3.Dot(off.normalized, new Vector3(s == 0 ? -.15f : .15f, 0, 1).normalized));
                }
                return e;
            }
            Solve(r, vars, vars.Select(i => idleMuscles[i]).ToArray(), LegHold, Measure, iterations);
            return Mathf.Max((ankle[0].position - ankleAt[0]).magnitude, (ankle[1].position - ankleAt[1]).magnitude);
        }

        static void Fingers(Rig r, int side, ArmPlan p, float[] idleMuscles)
        {
            if (float.IsNaN(p.open)) return;
            string s = side > 0 ? "Right " : "Left ";
            var map = MuscleIndex();
            foreach (var finger in new[] { "Index", "Middle", "Ring", "Little" })
            {
                float want = r.FingerMuscle(finger == "Index" && !float.IsNaN(p.point) ? p.point : p.open);
                foreach (var joint in new[] { " 1 Stretched", " 2 Stretched", " 3 Stretched" })
                    if (map.TryGetValue(s + finger + joint, out int i)) r.pose.muscles[i] = Mathf.Lerp(idleMuscles[i], want, p.w);
            }
        }

        // ------------------------------------------------------------ making the clips
        static void Generate()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Reference);
            if (!prefab) throw new Exception("no reference body at " + Reference);
            if (!SidneyCharacters.Clips().TryGetValue("Idle_Loop", out var idle)) throw new Exception("no Idle_Loop clip");
            var go = (GameObject)Object.Instantiate(prefab);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Rig r = null;
            try
            {
                r = new Rig(go, idle);
                Log.Add("reference " + prefab.name + ": arm " + (r.L * 100).ToString("0.0") + " cm (upper " + (r.upper * 100).ToString("0.0") + "), leg " + (r.legLen * 100).ToString("0.0")
                    + " cm, human scale " + r.an.humanScale.ToString("0.000") + ", idle " + r.idleLen.ToString("0.00") + " s, body at " + r.pose.bodyPosition.ToString("0.000"));
                foreach (var e in Emotes()) Make(r, e);
            }
            finally { r?.Dispose(); Object.DestroyImmediate(go); }
        }

        static void Make(Rig r, Emote e)
        {
            int frames = Mathf.RoundToInt(e.length * Fps);
            int cycles = Mathf.Max(1, Mathf.RoundToInt(e.length / r.idleLen));
            var times = new List<float>(); var muscles = new List<float[]>(); var rootT = new List<Vector3>(); var rootQ = new List<Quaternion>();
            var warmArm = new Dictionary<int, float[]>(); float[] warmLegs = null;
            var legVars = Vars(-1, LegParts).Concat(Vars(1, LegParts)).ToArray();
            float handSum = 0, handMax = 0, footMax = 0; int handN = 0;
            var feet = new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot };
            var toes = new[] { HumanBodyBones.LeftToes, HumanBodyBones.RightToes };
            for (int f = 0; f <= frames; f++)
            {
                float t = f / Fps;
                // a loop breathes a whole number of idle cycles, so its last frame is its first
                r.SampleIdle(e.loop ? Mathf.Repeat(t / e.length * cycles * r.idleLen, r.idleLen) : Mathf.Repeat(t, r.idleLen));
                var idleM = (float[])r.pose.muscles.Clone();
                var ankleAt = new Vector3[2]; var toeAt = new Vector3[2];
                for (int s = 0; s < 2; s++)
                {
                    var step = e.foot != null ? e.foot(r, t, s == 0 ? -1 : 1) : Vector3.zero;
                    ankleAt[s] = r.Bone(feet[s]).position + step;
                    var tb = r.Bone(toes[s]); toeAt[s] = (tb ? tb.position : ankleAt[s]) + step;
                }
                e.body?.Invoke(r, t);
                if (warmLegs != null) for (int k = 0; k < legVars.Length; k++) r.pose.muscles[legVars[k]] = warmLegs[k];
                r.Apply();
                SolveLegs(r, ankleAt, toeAt, idleM, f == 0 ? 300 : 50);
                warmLegs = legVars.Select(i => r.pose.muscles[i]).ToArray();
                foreach (int side in new[] { -1, 1 })
                {
                    var plan = e.arm?.Invoke(r, t, side);
                    if (plan == null) continue;
                    var p = plan.Value; var vars = Vars(side, ArmParts);
                    if (warmArm.TryGetValue(side, out var w0)) for (int k = 0; k < vars.Length; k++) r.pose.muscles[vars[k]] = w0[k];
                    float miss = SolveArm(r, side, p, idleM, warmArm.ContainsKey(side) ? 70 : 400);
                    warmArm[side] = vars.Select(i => r.pose.muscles[i]).ToArray();
                    if (p.w > .5f) { handSum += miss; handN++; handMax = Mathf.Max(handMax, miss); }
                    for (int k = 0; k < vars.Length; k++) r.pose.muscles[vars[k]] = Mathf.Lerp(idleM[vars[k]], r.pose.muscles[vars[k]], p.w);
                    Fingers(r, side, p, idleM);
                }
                r.Apply();
                footMax = Mathf.Max(footMax, SolveLegs(r, ankleAt, toeAt, idleM, 30));
                times.Add(t);
                muscles.Add((float[])r.pose.muscles.Clone());
                rootT.Add(r.pose.bodyPosition);
                var q = r.pose.bodyRotation;
                if (rootQ.Count > 0 && Quaternion.Dot(rootQ[rootQ.Count - 1], q) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                rootQ.Add(q);
            }
            Save(e, times, muscles, rootT, rootQ);
            Log.Add(e.name + ": " + (frames + 1) + " frames, " + e.length.ToString("0.00") + " s" + (e.loop ? " loop" : "")
                + ", hand off target avg " + (handN > 0 ? handSum / handN * 100 : 0).ToString("0.0") + " cm max " + (handMax * 100).ToString("0.0")
                + " cm, feet off their spots max " + (footMax * 100).ToString("0.0") + " cm");
        }

        /// <summary>Clip curve name of a muscle ("Left Thumb 1 Stretched" is "LeftHand.Thumb.1 Stretched" in a clip).</summary>
        static string Attr(string muscle)
        {
            foreach (var side in new[] { "Left", "Right" })
                foreach (var finger in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
                {
                    string head = side + " " + finger + " ";
                    if (muscle.StartsWith(head)) return side + "Hand." + finger + "." + muscle.Substring(head.Length);
                }
            return muscle;
        }

        static void Save(Emote e, List<float> times, List<float[]> muscles, List<Vector3> rootT, List<Quaternion> rootQ)
        {
            var clip = new AnimationClip { name = e.name, frameRate = Fps };
            void Curve(string attr, float[] v, float tolerance) =>
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), attr), new AnimationCurve(Keys(times, v, tolerance)));
            Curve("RootT.x", rootT.Select(p => p.x).ToArray(), .0002f);
            Curve("RootT.y", rootT.Select(p => p.y).ToArray(), .0002f);
            Curve("RootT.z", rootT.Select(p => p.z).ToArray(), .0002f);
            Curve("RootQ.x", rootQ.Select(q => q.x).ToArray(), .0002f);
            Curve("RootQ.y", rootQ.Select(q => q.y).ToArray(), .0002f);
            Curve("RootQ.z", rootQ.Select(q => q.z).ToArray(), .0002f);
            Curve("RootQ.w", rootQ.Select(q => q.w).ToArray(), .0002f);
            for (int m = 0; m < HumanTrait.MuscleCount; m++) Curve(Attr(HumanTrait.MuscleName[m]), muscles.Select(a => a[m]).ToArray(), .001f);
            var s = AnimationUtility.GetAnimationClipSettings(clip);
            s.loopTime = e.loop; s.loopBlend = false; s.startTime = 0; s.stopTime = e.length;
            s.keepOriginalOrientation = s.keepOriginalPositionY = s.keepOriginalPositionXZ = true;      // as the other SH_ clips
            s.loopBlendOrientation = s.loopBlendPositionY = s.loopBlendPositionXZ = true;                // baked into the pose
            s.heightFromFeet = false; s.mirror = false; s.cycleOffset = 0; s.level = 0; s.orientationOffsetY = 0;
            AnimationUtility.SetAnimationClipSettings(clip, s);
            string path = SidneyCharacters.AnimDir + "/" + e.name + ".anim";
            var old = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (old) { EditorUtility.CopySerialized(clip, old); EditorUtility.SetDirty(old); Object.DestroyImmediate(clip); }
            else AssetDatabase.CreateAsset(clip, path);
        }

        /// <summary>Keyframes for sampled values: only the frames a straight line between neighbours would miss by more than
        /// <paramref name="tolerance"/>, with smooth tangents.</summary>
        static Keyframe[] Keys(List<float> t, float[] v, float tolerance)
        {
            int n = v.Length; var keep = new bool[n]; keep[0] = keep[n - 1] = true;
            var spans = new Stack<(int, int)>(); spans.Push((0, n - 1));
            while (spans.Count > 0)
            {
                var (a, b) = spans.Pop(); float worst = tolerance; int at = -1;
                for (int i = a + 1; i < b; i++)
                {
                    float d = Mathf.Abs(v[i] - Mathf.Lerp(v[a], v[b], (t[i] - t[a]) / (t[b] - t[a])));
                    if (d > worst) { worst = d; at = i; }
                }
                if (at < 0) continue;
                keep[at] = true; spans.Push((a, at)); spans.Push((at, b));
            }
            var idx = Enumerable.Range(0, n).Where(i => keep[i]).ToList();
            var keys = new Keyframe[idx.Count];
            for (int k = 0; k < idx.Count; k++)
            {
                int i = idx[k], a = idx[Mathf.Max(0, k - 1)], b = idx[Mathf.Min(idx.Count - 1, k + 1)];
                float slope = b == a ? 0 : (v[b] - v[a]) / (t[b] - t[a]);
                keys[k] = new Keyframe(t[i], v[i], slope, slope);
            }
            return keys;
        }

        // ------------------------------------------------------------ the controller
        /// <summary>Put the emotes into the player's controller (SidneyCharacter.controller), replacing an earlier copy:
        /// the wave state plays the new wave; the "DanceStyle" int picks Dance (1), Dance2 (2, the groove) or Dance3
        /// (3, disco) while "Dance" is on, switching straight from one to another; the "Offer" bool holds a hand out
        /// (HandOffer), and the Act trigger with ActId 11 shakes it (HandShake, a gesture back to standing).</summary>
        public static void Wire(AnimatorController ac = null)
        {
            ac = ac ? ac : AssetDatabase.LoadAssetAtPath<AnimatorController>(SidneyCharacters.ControllerPath);
            if (!ac) { Log.Add("no controller at " + SidneyCharacters.ControllerPath); return; }
            AnimationClip Clip(string n)
            {
                var c = AssetDatabase.LoadAssetAtPath<AnimationClip>(SidneyCharacters.AnimDir + "/" + n + ".anim");
                if (!c) Log.Add("missing clip " + n);
                return c;
            }
            void Param(string n, AnimatorControllerParameterType type) { if (!ac.parameters.Any(p => p.name == n)) ac.AddParameter(n, type); }
            Param("DanceStyle", AnimatorControllerParameterType.Int);
            Param("Offer", AnimatorControllerParameterType.Bool);
            var sm = ac.layers[0].stateMachine;
            AnimatorState Find(string n) => sm.states.Select(s => s.state).FirstOrDefault(s => s.name == n);
            foreach (var n in new[] { "Dance2", "Dance3", "HandOffer", "HandShake" })
            {
                var old = Find(n); if (!old) continue;
                foreach (var cs in sm.states) foreach (var t in cs.state.transitions.Where(t => t.destinationState == old).ToArray()) cs.state.RemoveTransition(t);
                sm.RemoveState(old);
            }
            var loco = Find("Locomotion"); var talk = Find("Talk"); var dance = Find("Dance"); var wave = Find("Wave");
            if (!loco || !dance) throw new Exception("the controller has no Locomotion / Dance state");
            var waveClip = Clip(WaveClip); if (wave && waveClip) wave.motion = waveClip;
            AnimatorStateTransition T(AnimatorState a, AnimatorState b, float duration, bool exit = false, float exitTime = .9f)
            {
                var t = a.AddTransition(b); t.duration = duration; t.hasExitTime = exit; if (exit) t.exitTime = exitTime; return t;
            }
            // the library dance is style 1 (and 0: neighbours and older callers never set a style)
            foreach (var t in loco.transitions.Where(t => t.destinationState == dance))
                if (!t.conditions.Any(c => c.parameter == "DanceStyle")) t.AddCondition(AnimatorConditionMode.Less, 2, "DanceStyle");
            var dances = new[] { dance, sm.AddState("Dance2", new Vector3(540, 560)), sm.AddState("Dance3", new Vector3(540, 620)) };
            dances[1].motion = Clip(GrooveClip); dances[2].motion = Clip(DiscoClip);
            void Style(AnimatorStateTransition t, int style)
            {
                t.AddCondition(AnimatorConditionMode.If, 0, "Dance");
                if (style == 1) t.AddCondition(AnimatorConditionMode.Less, 2, "DanceStyle");
                else t.AddCondition(AnimatorConditionMode.Equals, style, "DanceStyle");
            }
            for (int i = 1; i < 3; i++)
            {
                Style(T(loco, dances[i], .3f), i + 1);
                T(dances[i], loco, .3f).AddCondition(AnimatorConditionMode.IfNot, 0, "Dance");
            }
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) if (i != j) Style(T(dances[i], dances[j], .35f), j + 1);
            // the handshake: the shake is listed first, so a shake asked for as the hand goes down still wins
            var offer = sm.AddState("HandOffer", new Vector3(540, 680)); offer.motion = Clip(OfferClip);
            var shake = sm.AddState("HandShake", new Vector3(540, 740)); shake.motion = Clip(ShakeClip); shake.tag = "Gesture";
            void Act(AnimatorStateTransition t) { t.AddCondition(AnimatorConditionMode.If, 0, "Act"); t.AddCondition(AnimatorConditionMode.Equals, HandshakeAct, "ActId"); }
            Act(T(offer, shake, .15f));
            T(offer, loco, .3f).AddCondition(AnimatorConditionMode.IfNot, 0, "Offer");
            T(offer, loco, .2f).AddCondition(AnimatorConditionMode.Greater, .15f, "Speed");
            T(loco, offer, .35f).AddCondition(AnimatorConditionMode.If, 0, "Offer");
            Act(T(loco, shake, .15f));
            if (talk) Act(T(talk, shake, .15f));
            T(shake, loco, .3f, true, .9f);
            T(shake, loco, .12f).AddCondition(AnimatorConditionMode.Greater, .15f, "Speed");
            EditorUtility.SetDirty(ac);
            Log.Add("controller wired: wave " + (waveClip ? waveClip.name : "-") + ", dances " + string.Join("/", dances.Select(d => d.motion ? d.motion.name : "-"))
                + ", offer " + (offer.motion ? offer.motion.name : "-") + ", shake " + (shake.motion ? shake.motion.name : "-"));
        }
    }
}
