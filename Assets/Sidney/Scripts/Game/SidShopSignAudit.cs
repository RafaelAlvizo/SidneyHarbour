using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in check (-sidneyShopSignAudit &lt;dir&gt; -sidneySaveDir &lt;dir&gt;) of the name over the shops that live in
    /// a kit storefront (Harbour Homes Realty, Saanich Motors): the sign is on the shopfront and inside its width, its words
    /// fit the board, and the cameras players have really show all of it — up close in the Follow view (at the door and
    /// before the sign and from the street, square on and from either side) and in Town Overview (zoomed in, further out,
    /// level and steep).  What a camera shows is measured from its own pictures: the view as it is, the view without the
    /// sign, and the sign alone.  Pictures with the HUD go beside checks.txt (every view that fails a check gets one).</summary>
    public sealed class SidShopSignAudit : MonoBehaviour
    {
        const string Flag = "-sidneyShopSignAudit";
        const int W = 960, H = 540, Alone = 31;
        static readonly (string id, string name)[] Shops = { ("realestate", "Harbour Homes Realty"), ("dealership", "Saanich Motors") };

        readonly List<string> lines = new List<string>();
        string folder; int failures, errors, shot; bool done;
        Texture2D shotA, shotB, shotC; RenderTexture screen;
        static SidCamera Cam => SidCamera.I;
        static SidGame Game => SidGame.I;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg(Flag) != null && SidSave.Arg("-sidneySaveDir") != null && !FindAnyObjectByType<SidShopSignAudit>())
                new GameObject("Shop sign checks").AddComponent<SidShopSignAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg(Flag)); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Guarded());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string m, string s, LogType t)
        {
            if (t != LogType.Error && t != LogType.Exception) return;
            errors++; Write("ERROR " + m + " " + (s ?? "").Split('\n').FirstOrDefault());
        }
        void Write(string line) { lines.Add(line); try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Info(string label) => Write("INFO " + label);
        static string F(float v, string f = "F2") => v.ToString(f, CultureInfo.InvariantCulture);
        static string Pct(float v) => v < 0 ? "not in the picture" : Mathf.RoundToInt(v * 100) + "%";
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        void Finish()
        {
            done = true; Time.timeScale = 1;
            Write("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures + errors == 0 ? 0 : 1);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures + errors == 0 ? 0 : 1);
#endif
        }
        /// <summary>A step that throws must not leave the run hanging in Play Mode, nor may a run that never ends.</summary>
        IEnumerator Guarded()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(Run());
            float limit = Time.realtimeSinceStartup + 900;
            while (stack.Count > 0)
            {
                object step = null; bool more;
                if (Time.realtimeSinceStartup > limit) { Check(false, "finished within fifteen minutes"); break; }
                try { more = stack.Peek().MoveNext(); if (more) step = stack.Peek().Current; }
                catch (Exception e) { errors++; Write("ERROR the checks stopped: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()); break; }
                if (!more) { stack.Pop(); continue; }
                if (step is IEnumerator nested) { stack.Push(nested); continue; }
                yield return step;
            }
            if (!done) Finish();
        }

        // ------------------------------------------------------------------ what the camera really shows
        Color32[] Read(RenderTexture rt, ref Texture2D into)
        {
            if (!into) into = new Texture2D(W, H, TextureFormat.RGB24, false);
            var keep = RenderTexture.active; RenderTexture.active = rt;
            into.ReadPixels(new Rect(0, 0, W, H), 0, 0); into.Apply();
            RenderTexture.active = keep;
            return into.GetPixels32();
        }

        /// <summary>The share of these renderers' pixels the camera shows with nothing in front of them, from three
        /// pictures of this very frame: the view as it is, the view without them, and them alone.  -1: not in the picture.
        /// <paramref name="within"/>: only the pixels inside this four-cornered outline (picture pixels) count.
        /// (SidCameraSightAudit.Seen, at a size that still draws a sign's letters.)</summary>
        float Seen(Renderer[] parts, float far, Vector2[] within = null)
        {
            var cam = Cam.cam;
            var live = parts.Where(r => r && r.gameObject.activeInHierarchy).ToArray();
            if (live.Length == 0) return -1;
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            var keepTarget = cam.targetTexture; int mask = cam.cullingMask; var flags = cam.clearFlags; var back = cam.backgroundColor;
            var shadows = live.Select(r => r.shadowCastingMode).ToArray();
            var layers = live.Select(r => r.gameObject.layer).ToArray();
            var off = live.Select(r => r.forceRenderingOff).ToArray();
            float keepFar = cam.farClipPlane; var shade = QualitySettings.shadows;
            Color32[] a, b, c;
            try
            {
                // (what could hide a sign is near it: the far town and the shadow pass are left out)
                cam.targetTexture = rt; cam.farClipPlane = far; QualitySettings.shadows = ShadowQuality.Disable;
                for (int i = 0; i < live.Length; i++) live[i].shadowCastingMode = ShadowCastingMode.Off;
                cam.Render(); a = Read(rt, ref shotA);
                for (int i = 0; i < live.Length; i++) live[i].forceRenderingOff = true;
                cam.Render(); b = Read(rt, ref shotB);
                for (int i = 0; i < live.Length; i++) { live[i].forceRenderingOff = false; live[i].gameObject.layer = Alone; }
                cam.cullingMask = 1 << Alone; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1, 0, 1, 1);
                cam.Render(); c = Read(rt, ref shotC);
            }
            finally
            {
                for (int i = 0; i < live.Length; i++)
                {
                    if (!live[i]) continue;
                    live[i].forceRenderingOff = off[i]; live[i].shadowCastingMode = shadows[i]; live[i].gameObject.layer = layers[i];
                }
                cam.cullingMask = mask; cam.clearFlags = flags; cam.backgroundColor = back; cam.targetTexture = keepTarget;
                cam.farClipPlane = keepFar; QualitySettings.shadows = shade;
                RenderTexture.ReleaseTemporary(rt);
            }
            int all = 0, shown = 0;
            for (int i = 0; i < c.Length; i++)
            {
                var k = c[i];
                if (k.g < 70 && k.r > 170 && k.b > 170) continue;        // the key colour: not them
                if (within != null && !Inside(within, new Vector2(i % W + 0.5f, i / W + 0.5f))) continue;
                all++;
                var p = a[i]; var q = b[i];
                if (Mathf.Abs(p.r - q.r) > 10 || Mathf.Abs(p.g - q.g) > 10 || Mathf.Abs(p.b - q.b) > 10) shown++;
            }
            return all < 12 ? -1 : shown / (float)all;
        }

        static bool Inside(Vector2[] q, Vector2 p)
        {
            int side = 0;
            for (int i = 0; i < q.Length; i++)
            {
                var a = q[i]; var b = q[(i + 1) % q.Length];
                float cross = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                if (Mathf.Abs(cross) < 1e-4f) continue;
                int now = cross > 0 ? 1 : -1;
                if (side != 0 && now != side) return false;
                side = now;
            }
            return true;
        }

        /// <summary>The picture the camera draws now, the HUD included (the canvas drawn by the camera for one frame: in batch
        /// mode nothing else draws the town).</summary>
        IEnumerator Shot(string name, float far)
        {
            var cam = Cam.cam;
            if (!screen) screen = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { name = "Shop sign check" };
            var canvas = SidHUD.I ? SidHUD.I.GetComponentInParent<Canvas>() : null;
            if (canvas) canvas = canvas.rootCanvas;
            var mode = RenderMode.ScreenSpaceOverlay; float keepFar = cam.farClipPlane; var shade = QualitySettings.shadows;
            cam.targetTexture = screen; cam.farClipPlane = far; QualitySettings.shadows = ShadowQuality.Disable;
            if (canvas) { mode = canvas.renderMode; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 1f; yield return null; Canvas.ForceUpdateCanvases(); yield return null; }
            cam.Render();
            var keep = RenderTexture.active; RenderTexture.active = screen;
            var tex = new Texture2D(screen.width, screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, screen.width, screen.height), 0, 0); tex.Apply();
            RenderTexture.active = keep;
            File.WriteAllBytes(Path.Combine(folder, (++shot).ToString("00") + "-" + name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            cam.targetTexture = null; cam.farClipPlane = keepFar; QualitySettings.shadows = shade;
            if (canvas) { canvas.renderMode = mode; canvas.worldCamera = null; }
            yield return null; yield return null;
        }

        // ------------------------------------------------------------------ one sign
        sealed class SignParts
        {
            public string name; public SidStore store; public Transform root, kit; public Renderer board, words;
            public Vector3 out_;       // the way the shopfront faces
            public float halfFront;    // half the shopfront's width, metres
        }

        /// <summary>The corners of the box a renderer is drawn in.  (Its bounds in the world: a board is part of a static
        /// batch in play, so its own mesh and transform no longer say where it is.  Shopfronts face along the town's
        /// grid, so the box is as tight as the board.)</summary>
        static IEnumerable<Vector3> Corners(Renderer r)
        {
            var b = r.bounds;
            foreach (var sx in new[] { -1f, 1f }) foreach (var sy in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
                yield return b.center + Vector3.Scale(b.extents, new Vector3(sx, sy, sz));
        }
        /// <summary>The rectangle a renderer covers across and up another transform's frame (depth left out).</summary>
        static Rect In(Transform frame, Renderer r)
        {
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var corner in Corners(r))
            {
                var p = frame.InverseTransformPoint(corner);
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
            }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        SignParts Find(string id, string name, Dictionary<string, object> meta, Transform town)
        {
            var store = SidStore.Get(id);
            Check(store && store.outside, name + ": the shop is in town");
            if (!store || !store.outside) return null;
            var root = store.transform.Cast<Transform>().FirstOrDefault(t => t.name == "Sign " + name);
            Check(root, name + ": it has a sign with its name");
            if (!root) return null;
            var s = new SignParts { name = name, store = store, root = root };
            var board = root.Find("Board"); s.board = board ? board.GetComponent<Renderer>() : null;
            // (the lettering is on both faces of the board: the face towards the street is the one that reads from it)
            s.out_ = -Flat(root.forward).normalized;
            var words = root.GetComponentsInChildren<TextMesh>().FirstOrDefault(t => Vector3.Dot(t.transform.forward, root.forward) > 0.5f);
            s.words = words ? words.GetComponent<Renderer>() : null;
            Check(s.board && s.words && words.text == name, name + ": a board with the words “" + (words ? words.text : "nothing") + "” facing the street");
            if (!s.board || !s.words) return null;
            // the kit storefront its door is in
            foreach (var k in town.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("cozy_shop") && meta.D(t.name) != null))
            {
                float half = Convert.ToSingle(meta.D(k.name)["w"], CultureInfo.InvariantCulture) / 2 * k.lossyScale.x;
                var door = Vector3.Scale(k.InverseTransformPoint(store.outside.position - s.out_ * 1.7f), k.lossyScale);
                if (Mathf.Abs(door.x) > half + 0.3f || Mathf.Abs(door.z) > 1.5f) continue;
                s.kit = k; s.halfFront = half; break;
            }
            Check(s.kit, name + ": its door is in a kit storefront");
            return s.kit ? s : null;
        }

        /// <summary>Where the sign is on its building: on the shopfront, inside its width, the words inside the board.</summary>
        void Placed(SignParts s)
        {
            var k = s.kit; var sc = k.lossyScale;
            var b = In(k, s.board);
            float left = b.xMin * sc.x, right = b.xMax * sc.x, low = b.yMin * sc.y, high = b.yMax * sc.y;
            float over = Mathf.Max(Mathf.Abs(left), Mathf.Abs(right)) - s.halfFront;
            Info(s.name + ": in " + k.name + ", the front " + F(2 * s.halfFront) + " m wide; the board from " + F(left) + " to " + F(right) + " m across it and " + F(low) + " to " + F(high) + " m up");
            Check(over <= 0.01f, s.name + ": the sign is within the shopfront's width (" + (over > 0 ? F(over) + " m past its end" : F(-over) + " m inside its nearer end") + ")");
            var board = In(s.root, s.board); var words = In(s.root, s.words);
            float side = Mathf.Min(words.xMin - board.xMin, board.xMax - words.xMax), edge = Mathf.Min(words.yMin - board.yMin, board.yMax - words.yMax);
            Info(s.name + ": the board " + F(board.width) + " x " + F(board.height) + " m, the words " + F(words.width) + " x " + F(words.height) + " m");
            Check(side >= 0.05f && edge >= 0, s.name + ": the words fit on the board (" + F(side) + " m to spare at the sides, " + F(edge) + " m above and below)");
        }

        /// <summary>Where a point is in the picture (0–1 across and up, then its distance) on a 16:9 screen: the shape of the
        /// measuring pictures and of the screenshots (the window a batch run draws in has a shape of its own).</summary>
        static Vector3 View(Vector3 world)
        {
            var cam = Cam.cam; var p = cam.worldToCameraMatrix.MultiplyPoint3x4(world);      // (a camera looks down its -z)
            float away = -p.z; if (away <= 0.01f) return new Vector3(0, 0, -1);
            float half = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * away;
            return new Vector3(0.5f + p.x / (half * W / H) * 0.5f, 0.5f + p.y / half * 0.5f, away);
        }

        /// <summary>The outline of the sign's face (the side of its board towards the street) in the measuring picture, or
        /// null when part of it is behind the camera.  (Seen from above or from the side a board also shows its top or its
        /// end, a few centimetres deep and tucked under the fascia's cornice: that is not the face a player reads.  The
        /// outline is drawn a pixel and a half in, clear of the board's blended edge.)</summary>
        Vector2[] Face(SignParts s)
        {
            var b = s.board.bounds; var right = Vector3.Cross(Vector3.up, s.out_);
            float across = Mathf.Abs(right.x) * b.extents.x + Mathf.Abs(right.z) * b.extents.z, deep = Mathf.Abs(s.out_.x) * b.extents.x + Mathf.Abs(s.out_.z) * b.extents.z;
            var middle = b.center + s.out_ * deep;
            var q = new Vector2[4]; int i = 0;
            foreach (var (sx, sy) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
            {
                var v = View(middle + right * across * sx + Vector3.up * b.extents.y * sy);
                if (v.z <= 0) return null;
                q[i++] = new Vector2(v.x * W, v.y * H);
            }
            var centre = (q[0] + q[1] + q[2] + q[3]) / 4;
            for (i = 0; i < 4; i++) q[i] = Vector2.MoveTowards(q[i], centre, 2.1f);
            return q;
        }

        /// <summary>How tall the words are on a 720-line screen, and whether the whole board is inside the picture.</summary>
        float OnScreen(SignParts s, out bool whole)
        {
            whole = true;
            foreach (var corner in Corners(s.board))
            {
                var v = View(corner);
                if (v.z <= 0 || v.x < 0 || v.x > 1 || v.y < 0 || v.y > 1) whole = false;
            }
            var w = s.words.bounds;
            var top = View(w.center + Vector3.up * w.extents.y); var bottom = View(w.center - Vector3.up * w.extents.y);
            return top.z <= 0 || bottom.z <= 0 ? 0 : Mathf.Abs(top.y - bottom.y) * 720f;
        }

        /// <summary>One look: all of the sign is in the picture with nothing in front of it and its words show in full;
        /// where the view is close enough for any sign to be read (<paramref name="minLetters"/> > 0), they are big enough.
        /// <paramref name="framed"/>: the view looks at the sign, so all of it has to be in the picture (at the door, at one
        /// end of the shopfront, the camera is centred on the player and the sign may run off the side of the screen).</summary>
        IEnumerator Look(SignParts s, string view, float far, float minLetters, string picture, bool framed = true)
        {
            // (the Follow camera may still be finding its place round a lamp post or a traffic light)
            var cam = Cam.transform; var was = cam.position; float still = 0;
            for (float end = Time.realtimeSinceStartup + 4; Time.realtimeSinceStartup < end && still < 0.3f;)
            {
                yield return null;
                still = (cam.position - was).sqrMagnitude < 1e-6f ? still + Time.unscaledDeltaTime : 0; was = cam.position;
            }
            int before = failures;
            float tall = OnScreen(s, out bool whole);
            float sign = Seen(new[] { s.board, s.words }, far, Face(s)), words = Seen(new[] { s.words }, far);
            string at = s.name + ", " + view + ": ";
            if (framed) Check(whole, at + "the whole sign is in the picture");
            else Info(at + (whole ? "the whole sign is in the picture" : "the sign runs off the side of the picture (the camera is centred on the player at the door)"));
            // (from so far that its letters are a few lines tall, a sign is a dozen lines of the picture: too small to measure,
            // and the shop's own pin over its door may float across it)
            if (tall >= 6)
            {
                Check(sign >= 0.97f, at + "nothing stands in front of the sign's face (" + Pct(sign) + " of it shows)");
                Check(words >= 0.9f, at + "the words show in full (" + Pct(words) + " of the lettering)");
            }
            else Info(at + Pct(sign) + " of the sign's face shows");
            if (minLetters > 0) Check(tall >= minLetters, at + "the words are big enough to read (" + F(tall, "F0") + " of 720 lines tall)");
            else Info(at + "the words are " + F(tall, "F0") + " of 720 lines tall here: a view from too far or too steep to read a shop's name");
            if (picture == null && failures > before) picture = "fail-" + new string(view.Select(ch => char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : '-').ToArray());
            if (picture != null) yield return Shot(picture, Mathf.Max(far, 140f));
        }

        // ------------------------------------------------------------------ the run
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = Game; game.NewGame("Shop sign check", new SidLook());
            // (a slow machine takes its time over the first frames of the town)
            for (float end = Time.realtimeSinceStartup + 150; Time.realtimeSinceStartup < end && !(game.Started && game.Mode == SidGame.GameMode.Play);) yield return null;
            Check(game.Started && game.Mode == SidGame.GameMode.Play, "a new adventure is in play");
            if (!game.Started) yield break;
            yield return new WaitForSecondsRealtime(3);
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 13 * 60;
            Check(SidPov.Click, "the cameras are the players' own (point and click)");
            var metaFile = Resources.Load<TextAsset>("sidney_buildings_meta");
            var meta = metaFile ? SidneyJson.Parse(metaFile.text) as Dictionary<string, object> : null;
            var townRoot = GameObject.Find("Sidney (town)");
            Check(meta != null && townRoot, "the town and its kit measures are loaded");
            if (meta == null || !townRoot) yield break;

            foreach (var (id, name) in Shops)
            {
                var s = Find(id, name, meta, townRoot.transform);
                if (s == null) continue;
                string tag = id == "realestate" ? "realty" : "motors";
                Placed(s);
                float facing = Quaternion.LookRotation(-s.out_).eulerAngles.y;       // the heading that looks at the shopfront square on
                var door = s.store.outside.position;

                // ---- up close: the Follow view, at the door (at one end of the shopfront), on the pavement before the sign
                // and from the street, square on and from either side
                var before = Flat(s.root.position) + Vector3.up * door.y;
                foreach (var (stand, at, framed, file) in new[] { ("at the door", door, false, "door"), ("before the sign", before + s.out_ * 2.6f, true, "front"), ("from the street", before + s.out_ * 7.5f, true, "street") })
                    foreach (var turn in new[] { 0f, 40f, -40f })
                    {
                        Game.PlaceAt(new SidSpawn { pos = at, yaw = facing });
                        yield return new WaitForSecondsRealtime(0.4f);
                        Cam.TurnHeld(Mathf.DeltaAngle(Cam.yaw, facing + turn)); Cam.Snap();
                        yield return new WaitForSecondsRealtime(1.2f);
                        string view = "Follow view " + stand + (turn == 0 ? ", square on" : turn > 0 ? ", from its left" : ", from its right");
                        yield return Look(s, view, 60f, 12f, turn == 0 ? tag + "-follow-" + file : !framed && turn > 0 ? tag + "-follow-door-side" : null, framed);
                    }

                // ---- Town Overview: zoomed right in, a little further out, level and steep, and from the side
                Game.PlaceAt(new SidSpawn { pos = door + s.out_ * 5f, yaw = facing });
                yield return new WaitForSecondsRealtime(1f);
                string blocked = SidTownOverview.Blocked();
                Check(SidTownOverview.Enter(), name + ": Town Overview opens" + (blocked != null ? " (" + blocked + ")" : ""));
                if (!SidTownOverview.Active) continue;
                yield return new WaitForSecondsRealtime(SidTownOverview.OpenTime + 0.6f);
                var focus = Flat(s.root.position) + Vector3.up * door.y;
                foreach (var (dist, pitch, turn, read) in new[]
                {
                    // (zoomed right in at the overview's own angle a shop's name can be read; steeper or further out it is too small)
                    (SidTownOverview.MinDistance, SidTownOverview.StartPitch, 0f, 10f), (SidTownOverview.MinDistance, SidTownOverview.StartPitch, 45f, 10f),
                    (SidTownOverview.MinDistance, SidTownOverview.StartPitch, -45f, 10f), (SidTownOverview.MinDistance, SidTownOverview.MaxPitch, 0f, 0f),
                    (30f, SidTownOverview.StartPitch, 0f, 0f), (30f, SidTownOverview.MaxPitch, 45f, 0f), (60f, SidTownOverview.StartPitch, 0f, 0f),
                })
                {
                    SidTownOverview.TestLook(focus, facing + turn, pitch, dist);
                    yield return new WaitForSecondsRealtime(0.5f);
                    string view = "Town Overview " + F(SidTownOverview.Distance, "F0") + " m out, looking " + F(SidTownOverview.Pitch, "F0") + "° down" + (turn == 0 ? ", square on" : turn > 0 ? ", from its left" : ", from its right");
                    bool keep = turn == 0 && (pitch == SidTownOverview.StartPitch || dist == SidTownOverview.MinDistance);
                    yield return Look(s, view, dist + 70f, read, keep ? tag + "-overview-" + F(dist, "F0") + "m-" + F(pitch, "F0") : null);
                }
                SidTownOverview.Exit();
                for (float end = Time.realtimeSinceStartup + 6; Time.realtimeSinceStartup < end && SidTownOverview.Active;) yield return null;
                yield return new WaitForSecondsRealtime(0.5f);
                Check(!SidTownOverview.Active && game.Mode == SidGame.GameMode.Play, name + ": back down in the Follow view");
            }
            Check(errors == 0, "no errors or exceptions in the log (" + errors + ")");
        }
    }
}
