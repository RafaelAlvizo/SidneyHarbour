using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Experimental.Rendering;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Photo mode: K (or Photo mode in the pause menu or the phone's Actions) frees the camera so you can frame a
    /// picture of the town, yourself and your friends, then saves it as a PNG on your computer.
    ///
    /// * Its own game mode (<see cref="SidGame.GameMode.Photo"/>): the HUD steps aside and the player stands still, but
    ///   the world, the town clock and the online session carry on.  Nothing is sent to the other players: online
    ///   you simply stand where you were while you take your picture (your emotes, 1 – 8, are seen as usual).
    /// * The camera (<see cref="SidCamera.CamMode.Photo"/>) starts where the play camera was (stepped out of your head in
    ///   first person), flies with W A S D / Q E, looks with a mouse drag, zooms with the wheel and tilts with Z / X.  It
    ///   collides with the town and stays within <see cref="MaxRange"/> of you (a room's walls and ceiling inside).
    /// * A photo is the game camera rendered on its own into a texture, so nothing on the interface canvas (HUD, these
    ///   panels, name tags, toasts, chat) can be in it; the floating door badges and the green free-lot lawns hide too.
    ///   The PNG is encoded and written on a worker thread, so taking a picture never stalls the game.
    /// * Photos go to Pictures\Sidney Harbour (-sidneyPhotoDir overrides it) as SidneyHarbour_yyyy-MM-dd_NNN.png, numbered
    ///   on from the day's highest number; a file is only ever created new, never overwritten.  If that folder can't be
    ///   used the photo goes to the game's own Photos folder and the card says why.  Every result (saved, or the reason it
    ///   failed) is shown on a card with the exact path, and as a notification.
    /// * Leaving (Esc, K, Leave) puts the play camera back exactly as it was, with the same view and controls.</summary>
    public sealed class SidPhotoMode : MonoBehaviour
    {
        public static SidPhotoMode I;
        /// <summary>Photo mode is on.</summary>
        public static bool Active => I && I.active;

        /// <summary>How far the photo camera may wander from you: in town, and inside a room.</summary>
        public const float MaxRange = 30f, RoomRange = 9f;
        public const float MinFov = 20, MaxFov = 90, MaxTilt = 30, Radius = 0.2f;
        /// <summary>Photo files: SidneyHarbour_2026-11-19_001.png.</summary>
        public const string FilePrefix = "SidneyHarbour_";
        /// <summary>Captures may queue up behind each other while they are written; more than this waits.</summary>
        const int MaxPending = 3;
        static readonly int Mask = ~(1 << 4) & ~(1 << 2) & ~(1 << 8);
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly object NameLock = new object();

        // ---------------------------------------------------------------- where photos go
        /// <summary>Pictures\Sidney Harbour (OneDrive's Pictures when Windows keeps it there); null if Windows has none.</summary>
        public static string PicturesFolder
        {
            get
            {
                string p = null;
                try { p = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures); } catch { }
                return string.IsNullOrEmpty(p) ? null : Path.Combine(p, "Sidney Harbour");
            }
        }
        /// <summary>The game's own Photos folder, used when the chosen folder can't be written.</summary>
        public static string BackupFolder => BackupOverride ?? Path.Combine(Application.persistentDataPath, "Photos");
        /// <summary>Tests: the folder photos go to, and whether a failed folder may fall back on the backup one.</summary>
        internal static string FolderOverride, BackupOverride; internal static bool AllowBackup = true;
        /// <summary>The folder new photos are saved in.</summary>
        public static string Folder => Full(FolderOverride ?? ArgFolder() ?? PicturesFolder ?? BackupFolder);
        static string ArgFolder() { var a = SidSave.Arg("-sidneyPhotoDir"); return string.IsNullOrEmpty(a) || a.StartsWith("-") ? null : a; }
        static string Full(string p) { try { return Path.GetFullPath(p); } catch { return p; } }

        /// <summary>What happened to one photo.</summary>
        public sealed class Result
        {
            public bool ok;
            /// <summary>The saved file (ok), the folder it went to (or was meant for), and the message shown.</summary>
            public string path, folder, message;
            /// <summary>Saved, but not in the chosen folder: why that folder couldn't be used.</summary>
            public string backupReason;
            public int width, height; public long bytes;
            public string FileName => string.IsNullOrEmpty(path) ? "" : Path.GetFileName(path);
        }
        /// <summary>The last photo's result, and every result as it comes in (tests).</summary>
        public static Result Last { get; private set; }
        public static event Action<Result> Finished;
        public static int Pending => I ? I.pending : 0;

        // ---------------------------------------------------------------- state
        bool active, dragging, panelsHidden;
        static bool grid;
        int enteredFrame, pending, photosThisVisit;
        readonly System.Collections.Generic.List<string> visitFolders = new System.Collections.Generic.List<string>();
        Vector3 pos, startPos; float yaw, pitch, tilt, fov, startYaw, startPitch, startFov;
        Vector3 savedPos; Quaternion savedRot; float savedFov;
        Func<bool> escape;
        readonly ConcurrentQueue<Result> done = new ConcurrentQueue<Result>();
        /// <summary>Tests: camera input added each frame (x right, y up, z forward; look in degrees per frame; zoom in degrees
        /// per frame; tilt in degrees per frame) and a move speed in m/s instead of the keyboard's.</summary>
        internal static Vector3 TestMove; internal static Vector2 TestLook; internal static float TestZoom, TestTilt, TestSpeed;

        /// <summary>Where the photo camera is and how it is pointed (tests).</summary>
        public static Vector3 CameraPosition => I ? I.pos : Vector3.zero;
        public static float Tilt => I ? I.tilt : 0;
        public static float Lens => I ? I.fov : 0;
        public static bool GridOn => grid;
        public static bool PanelsHidden => I && I.panelsHidden;
        public static int PhotosThisVisit => I ? I.photosThisVisit : 0;

        static void Ensure()
        {
            if (I) return;
            var go = new GameObject("Photo mode controller"); DontDestroyOnLoad(go);
            I = go.AddComponent<SidPhotoMode>();
        }
        void Awake() { SidGame.OnModeChanged += ModeChanged; }
        void OnDestroy() { SidGame.OnModeChanged -= ModeChanged; if (I == this) I = null; }

        /// <summary>Something else took over (a friend's invitation, a window, the title screen): photo mode closes
        /// quietly and the camera goes back to the player; the new mode keeps the controls.</summary>
        void ModeChanged(SidGame.GameMode from, SidGame.GameMode to)
        {
            if (active && from == SidGame.GameMode.Photo && to != SidGame.GameMode.Photo) End(false);
        }

        // ---------------------------------------------------------------- in and out
        /// <summary>Why photo mode can't start right now (null: it can).</summary>
        public static string Blocked()
        {
            var g = SidGame.I;
            if (!g || !g.Started || !SidCamera.I || !SidPlayer.I) return "Photo mode opens once you're in town.";
            if (g.Mode != SidGame.GameMode.Play) return "Close what's open first, then press K for photo mode.";
            var car = SidVehicle.Driving;
            if (car && Mathf.Abs(car.Speed) > 1.5f) return "Stop the car first, then press K to take photos.";
            return null;
        }

        /// <summary>Open photo mode from play (K, the pause menu, the phone).  False, with a note why, when it can't.</summary>
        public static bool Enter()
        {
            var why = Blocked();
            if (why != null) { SidHUD.I?.Toast(why, SidUI.Coral, 3); return false; }
            Ensure();
            I.Begin();
            return true;
        }
        /// <summary>Back to play with the camera and controls exactly as they were.</summary>
        public static void Exit() { if (Active) I.End(true); }
        public static void Toggle() { if (Active) Exit(); else Enter(); }

        void Begin()
        {
            var c = SidCamera.I; var t = c.transform;
            savedPos = t.position; savedRot = t.rotation; savedFov = c.cam.fieldOfView;
            pos = t.position;
            var f = t.forward;
            yaw = t.eulerAngles.y; pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(-f.y, -1, 1)) * Mathf.Rad2Deg, -85, 85); tilt = 0;
            fov = Mathf.Clamp(c.cam.fieldOfView, MinFov, MaxFov);
            if (c.FirstPersonActive)
            {
                // step back out of your head so the picture can have you in it
                var back = -Flat(f); float d = 2.4f;
                if (Physics.SphereCast(pos, Radius, back, out var hit, d, Mask, QueryTriggerInteraction.Ignore)) d = Mathf.Max(0, hit.distance - 0.05f);
                pos += back * d;
                pos = MoveWithCollision(pos, Vector3.up * 0.3f);
                pitch = Mathf.Clamp(pitch + 8, -85, 85);
                fov = SidCamera.FollowFov;
            }
            pos = Constrain(pos);
            startPos = pos; startYaw = yaw; startPitch = pitch; startFov = fov;
            active = true; dragging = false; panelsHidden = false; photosThisVisit = 0; visitFolders.Clear();
            enteredFrame = Time.frameCount;
            SidGame.I.SetMode(SidGame.GameMode.Photo);
            c.mode = SidCamera.CamMode.Photo;
            escape = () => { if (!active || SidWindows.HasOpen) return false; End(true); return true; };
            SidGame.EscapeHandlers.Add(escape);
            BuildUI();
            SidAudio.Play("ui_open", 0.5f, true);
            Debug.Log("PHOTO mode on, saving to " + Folder);
        }

        void End(bool backToPlay)
        {
            if (!active) return;
            active = false;
            if (dragging) { dragging = false; Cursor.visible = true; }
            SidGame.EscapeHandlers.Remove(escape);
            var c = SidCamera.I;
            if (c)
            {
                if (c.mode == SidCamera.CamMode.Photo) c.mode = SidCamera.CamMode.Follow;
                // the same view as before: the orbit (yaw, pitch, zoom, first person) was never touched; put the lens and
                // the camera back too, so it doesn't glide in from where the photo was taken
                c.transform.SetPositionAndRotation(savedPos, savedRot);
                if (c.cam) c.cam.fieldOfView = savedFov;
                c.Snap();
            }
            DestroyUI();
            if (backToPlay && SidGame.I && SidGame.I.Mode == SidGame.GameMode.Photo) SidGame.I.SetMode(SidGame.GameMode.Play);
            if (photosThisVisit > 0)
                SidHUD.I?.Toast((photosThisVisit == 1 ? "1 photo" : photosThisVisit + " photos") + " saved in " + string.Join(" and ", visitFolders), SidUI.Sage, 6);
            Debug.Log("PHOTO mode off (" + photosThisVisit + " saved)");
        }

        // ---------------------------------------------------------------- input
        void Update()
        {
            while (done.TryDequeue(out var r)) { pending = Mathf.Max(0, pending - 1); Report(r); }
            if (!active) return;
            if (!SidGame.I || SidGame.I.Mode != SidGame.GameMode.Photo) { End(false); return; }
            if (Time.frameCount == enteredFrame) return;      // the K that opened it
            if (Input.GetKeyDown(KeyCode.K)) { End(true); return; }
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) TakePhoto();
            if (Input.GetKeyDown(KeyCode.G)) SetGrid(!grid);
            if (Input.GetKeyDown(KeyCode.H)) SetPanelsHidden(!panelsHidden);
            if (Input.GetKeyDown(KeyCode.R)) ResetView();
            if (SidPlayer.I) for (int i = 1; i <= 8; i++) if (Input.GetKeyDown(KeyCode.Alpha0 + i)) SidPlayer.I.PlayEmote(i);
            // look: hold the right button anywhere, or the left one over the picture (not on a button)
            bool overUi = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            if (!dragging && (Input.GetMouseButtonDown(1) || (Input.GetMouseButtonDown(0) && !overUi)))
            {
                dragging = true; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            }
            if (dragging && !Input.GetMouseButton(0) && !Input.GetMouseButton(1))
            {
                dragging = false; Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            }
            UpdateUI();
        }

        /// <summary>SidCamera.LateUpdate hands the camera over while photo mode is on.</summary>
        internal static void Drive(SidCamera c) { if (I && I.active) I.DriveCamera(c); }

        void DriveCamera(SidCamera c)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            var st = SidSave.Settings;
            // look
            Vector2 look = TestLook;
            if (dragging)
            {
                float sens = 2.2f * st.mouse;
                look += new Vector2(Input.GetAxis("Mouse X") * sens, Input.GetAxis("Mouse Y") * sens * (st.invertY ? 1 : -1));
            }
            float turn = 80 * dt;
            if (Input.GetKey(KeyCode.LeftArrow)) look.x -= turn;
            if (Input.GetKey(KeyCode.RightArrow)) look.x += turn;
            if (Input.GetKey(KeyCode.UpArrow)) look.y -= turn * 0.7f;
            if (Input.GetKey(KeyCode.DownArrow)) look.y += turn * 0.7f;
            yaw = Mathf.Repeat(yaw + look.x, 360); pitch = Mathf.Clamp(pitch + look.y, -85, 85);
            // zoom (a narrower lens) and tilt
            float zoom = Input.GetAxis("Mouse ScrollWheel") * 40f + TestZoom;
            if (Input.GetKey(KeyCode.Equals) || Input.GetKey(KeyCode.KeypadPlus)) zoom += 30 * dt;
            if (Input.GetKey(KeyCode.Minus) || Input.GetKey(KeyCode.KeypadMinus)) zoom -= 30 * dt;
            fov = Mathf.Clamp(fov - zoom, MinFov, MaxFov);
            float t = TestTilt;
            if (Input.GetKey(KeyCode.Z)) t += 30 * dt;
            if (Input.GetKey(KeyCode.X)) t -= 30 * dt;
            tilt = Mathf.Clamp(tilt + t, -MaxTilt, MaxTilt);
            // move: level with the ground, plus straight up and down
            Vector3 m = TestMove;
            if (Input.GetKey(KeyCode.W)) m.z += 1;
            if (Input.GetKey(KeyCode.S)) m.z -= 1;
            if (Input.GetKey(KeyCode.D)) m.x += 1;
            if (Input.GetKey(KeyCode.A)) m.x -= 1;
            if (Input.GetKey(KeyCode.E)) m.y += 1;
            if (Input.GetKey(KeyCode.Q)) m.y -= 1;
            if (m.sqrMagnitude > 1) m.Normalize();
            float speed = TestSpeed > 0 ? TestSpeed : 3f;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) speed *= 3f;
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) speed *= 0.3f;
            var level = Quaternion.Euler(0, yaw, 0);
            var delta = (level * new Vector3(m.x, 0, m.z) + Vector3.up * m.y) * speed * dt;
            pos = Constrain(MoveWithCollision(pos, delta));
            c.transform.SetPositionAndRotation(pos, Quaternion.Euler(pitch, yaw, tilt));
            c.cam.fieldOfView = fov;
            c.cam.nearClipPlane = 0.1f;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

        /// <summary>Slide along walls, floors and roofs instead of passing through them.</summary>
        static Vector3 MoveWithCollision(Vector3 from, Vector3 delta)
        {
            float len = delta.magnitude;
            if (len < 1e-6f) return from;
            var dir = delta / len;
            if (!Physics.SphereCast(from, Radius, dir, out var hit, len, Mask, QueryTriggerInteraction.Ignore)) return from + delta;
            var p = from + dir * Mathf.Max(0, hit.distance - 0.02f);
            var rest = Vector3.ProjectOnPlane(dir * (len - hit.distance), hit.normal);
            float rl = rest.magnitude;
            if (rl < 1e-5f) return p;
            if (!Physics.SphereCast(p, Radius, rest / rl, out var h2, rl, Mask, QueryTriggerInteraction.Ignore)) return p + rest;
            return p + rest / rl * Mathf.Max(0, h2.distance - 0.02f);
        }

        /// <summary>Near you: within <see cref="MaxRange"/> in town (above the sea), or inside the room you are in.</summary>
        static Vector3 Constrain(Vector3 p)
        {
            var pl = SidPlayer.I; if (!pl) return p;
            var feet = pl.transform.position; var pivot = feet + Vector3.up * 1.2f;
            bool room = pl.InInterior;
            var off = p - pivot; float range = room ? RoomRange : MaxRange;
            if (off.magnitude > range) p = pivot + off.normalized * range;
            if (room) p.y = Mathf.Clamp(p.y, feet.y + 0.25f, feet.y + 3.0f);       // rooms are 3.5 m high: stay under the ceiling
            else if (SidWorld.I) p.y = Mathf.Max(p.y, SidWorld.I.seaY + 0.3f);
            return p;
        }

        /// <summary>R: the camera back where photo mode started.</summary>
        public void ResetView() { pos = startPos; yaw = startYaw; pitch = startPitch; fov = startFov; tilt = 0; }

        // ---------------------------------------------------------------- taking the photo
        /// <summary>Take a photo (Space, Enter, the Take photo button).</summary>
        public static void Snap() { if (Active) I.TakePhoto(); }

        void TakePhoto()
        {
            if (!active) return;
            if (pending >= MaxPending) { SidHUD.I?.Toast("Still saving your last photos. One moment…", SidUI.Sea, 2); return; }
            StartCoroutine(Capture());
        }

        IEnumerator Capture()
        {
            pending++;
            yield return new WaitForEndOfFrame();             // after the camera has moved this frame
            Texture2D tex = null; string why = null;
            try { tex = RenderPhoto(); }
            catch (Exception e) { why = e.Message; }
            string primary = Folder;
            if (!tex)
            {
                pending = Mathf.Max(0, pending - 1);
                Report(new Result { ok = false, folder = primary, message = "The picture couldn't be taken" + (why != null ? ": " + why : ".") });
                yield break;
            }
            Flash();
            SidAudio.Play("tick", 0.9f, true);
            byte[] raw; var format = GraphicsFormat.R8G8B8_UNorm; int w = tex.width, h = tex.height;      // (8-bit: the bytes are the same either way)
            try { raw = tex.GetRawTextureData<byte>().ToArray(); }
            catch (Exception e) { pending = Mathf.Max(0, pending - 1); Destroy(tex); Report(new Result { ok = false, folder = primary, message = "The picture couldn't be read back: " + e.Message }); yield break; }
            ShowSaving(tex);
            var when = DateTime.Now;
            string backup = AllowBackup ? Full(BackupFolder) : null;
            if (backup != null && string.Equals(backup.TrimEnd('\\', '/'), primary.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) backup = null;
            Task.Run(() =>
            {
                Result r;
                try { r = Save(raw, format, w, h, when, primary, backup); }
                catch (Exception e) { r = new Result { ok = false, folder = primary, message = "The photo couldn't be saved: " + e.Message }; }
                done.Enqueue(r);
            });
        }

        /// <summary>The game camera alone, rendered into a texture the size of the screen: the interface canvas is never
        /// part of it (and the hidden test windows, where a screen grab comes out black, still get a picture).</summary>
        internal static Texture2D RenderPhoto()
        {
            var c = SidCamera.I ? SidCamera.I.cam : Camera.main;
            if (!c) return null;
            int w = Screen.width, h = Screen.height;
            if (w < 16 || h < 16) return null;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, Mathf.Max(1, QualitySettings.antiAliasing));
            var target = c.targetTexture; var activeRT = RenderTexture.active;
            try
            {
                c.targetTexture = rt; c.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false) { name = "Photo" };
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false); tex.Apply(false);
                return tex;
            }
            finally { c.targetTexture = target; RenderTexture.active = activeRT; RenderTexture.ReleaseTemporary(rt); }
        }

        /// <summary>Encode and write one photo (worker thread: no Unity objects here).  The chosen folder first, then the
        /// backup folder; each file is created new under the next free number, and checked once written.</summary>
        static Result Save(byte[] raw, GraphicsFormat format, int w, int h, DateTime when, string primary, string backup)
        {
            byte[] png;
            try { png = ImageConversion.EncodeArrayToPNG(raw, format, (uint)w, (uint)h); }
            catch (Exception e) { return new Result { ok = false, folder = primary, message = "The picture couldn't be turned into a PNG: " + e.Message }; }
            if (png == null || png.Length < 8) return new Result { ok = false, folder = primary, message = "The picture couldn't be turned into a PNG." };
            string firstProblem = null;
            foreach (var folder in backup != null ? new[] { primary, backup } : new[] { primary })
            {
                try
                {
                    var path = WriteNew(folder, when, png);
                    return new Result { ok = true, path = path, folder = Path.GetDirectoryName(path), width = w, height = h, bytes = png.Length, backupReason = folder == primary ? null : firstProblem };
                }
                catch (Exception e) when (IsFileProblem(e)) { if (firstProblem == null) firstProblem = Describe(e, folder); }
            }
            return new Result { ok = false, folder = primary, message = firstProblem ?? "The photo couldn't be saved." };
        }

        static bool IsFileProblem(Exception e) => e is IOException || e is UnauthorizedAccessException || e is NotSupportedException
            || e is ArgumentException || e is System.Security.SecurityException;

        /// <summary>A plain-language reason a folder couldn't take the photo.</summary>
        internal static string Describe(Exception e, string folder)
        {
            int code = e.HResult & 0xFFFF;
            if (e is UnauthorizedAccessException || e is System.Security.SecurityException)
                return "Windows didn't let the game write in " + folder + " (permission denied: the folder may be read-only or protected).";
            if (e is PathTooLongException) return "The folder path is too long to save in: " + folder;
            var blocker = FileInPath(folder);
            if (blocker != null) return "The folder " + folder + " can't be made: " + blocker + " is a file, not a folder.";
            if (e is DirectoryNotFoundException) return "The folder " + folder + " couldn't be found or created (is the drive connected?).";
            if (e is IOException && (code == 0x70 || code == 0x27)) return "There is no space left on the drive for " + folder + ".";
            if (e is IOException && code == 0x20) return "Another program is using the photo file in " + folder + ".";
            if (e is ArgumentException || e is NotSupportedException) return "\"" + folder + "\" isn't a folder the game can save in.";
            return "The photo couldn't be saved in " + folder + ": " + e.Message;
        }

        /// <summary>A file standing where part of the folder path should be (null: none).</summary>
        static string FileInPath(string folder)
        {
            try
            {
                for (var d = folder; !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d))
                    if (File.Exists(d)) return d;
            }
            catch { }
            return null;
        }

        /// <summary>Create SidneyHarbour_yyyy-MM-dd_NNN.png in <paramref name="folder"/> (made if missing) under the day's next
        /// free number.  FileMode.CreateNew: an existing photo is never replaced, even one that appeared a moment ago.</summary>
        internal static string WriteNew(string folder, DateTime when, byte[] png)
        {
            Directory.CreateDirectory(folder);
            lock (NameLock)
            {
                string stem = FilePrefix + when.ToString("yyyy-MM-dd", Inv) + "_";
                int n = NextNumber(folder, stem);
                for (int tries = 0; tries < 100000; tries++, n++)
                {
                    string path = Path.Combine(folder, stem + n.ToString("000", Inv) + ".png");
                    if (File.Exists(path)) continue;
                    FileStream fs;
                    try { fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
                    catch (IOException) when (File.Exists(path)) { continue; }        // taken in the meantime: the next number
                    try { using (fs) { fs.Write(png, 0, png.Length); fs.Flush(true); } }
                    catch { TryDelete(path); throw; }
                    // read it back: the whole file, starting with the PNG signature
                    var info = new FileInfo(path);
                    bool good = info.Exists && info.Length == png.Length;
                    if (good)
                    {
                        var head = new byte[8];
                        using (var check = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) good = check.Read(head, 0, 8) == 8;
                        good = good && head[0] == 0x89 && head[1] == (byte)'P' && head[2] == (byte)'N' && head[3] == (byte)'G';
                    }
                    if (!good) { TryDelete(path); throw new IOException("the file came out incomplete"); }
                    return path;
                }
            }
            throw new IOException("there is no free file name left for today");
        }

        /// <summary>One past the highest number already used today in this folder (1 for the first).</summary>
        internal static int NextNumber(string folder, string stem)
        {
            int max = 0;
            foreach (var f in Directory.GetFiles(folder, stem + "*.png"))
            {
                var name = Path.GetFileNameWithoutExtension(f);
                if (name.Length > stem.Length && int.TryParse(name.Substring(stem.Length), NumberStyles.None, Inv, out int k)) max = Mathf.Max(max, k);
            }
            return max + 1;
        }
        /// <summary>The last two parts of a folder ("Pictures\Sidney Harbour"), for a notification.</summary>
        public static string ShortFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return "";
            folder = folder.TrimEnd('\\', '/');
            var name = Path.GetFileName(folder);
            var parent = Path.GetFileName(Path.GetDirectoryName(folder) ?? "");
            return string.IsNullOrEmpty(parent) ? name : parent + Path.DirectorySeparatorChar + name;
        }

        static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }

        /// <summary>A result arrives (main thread): the card, a notification and the log.</summary>
        void Report(Result r)
        {
            Last = r;
            if (r.ok)
            {
                photosThisVisit++;
                if (!visitFolders.Contains(r.folder, StringComparer.OrdinalIgnoreCase)) visitFolders.Add(r.folder);
                // short here (photos can come quickly); the card beside the bar has the whole path
                SidHUD.I?.Toast("Photo saved: " + r.FileName + " in " + ShortFolder(r.folder) + (r.backupReason != null ? " (the backup folder: see the card for why)" : ""), SidUI.Sage, 4);
                Debug.Log("PHOTO saved " + r.path + " (" + r.width + "x" + r.height + ", " + r.bytes + " bytes)" + (r.backupReason != null ? " backup: " + r.backupReason : ""));
            }
            else
            {
                SidHUD.I?.Toast("Couldn't save the photo: " + r.message, SidUI.Coral, 8);
                SidAudio.Play("ui_error", 0.6f, true);
                Debug.LogWarning("PHOTO failed: " + r.message);
            }
            ShowResult(r);
            try { Finished?.Invoke(r); } catch (Exception e) { Debug.LogException(e); }
        }

        // ---------------------------------------------------------------- folder actions
        /// <summary>Show the photo (or the folder) in File Explorer.</summary>
        public static void OpenFolder(string file, string folder)
        {
            try
            {
                if (string.IsNullOrEmpty(file) || !File.Exists(file))
                {
                    file = null;
                    Directory.CreateDirectory(folder);
                }
                if (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor)
                {
                    try { System.Diagnostics.Process.Start("explorer.exe", file != null ? "/select,\"" + file + "\"" : "\"" + folder + "\""); return; }
                    catch { }
                }
                Application.OpenURL(new Uri(folder).AbsoluteUri);
            }
            catch (Exception e) { SidHUD.I?.Toast("Couldn't open the photo folder: " + Describe(e, folder), SidUI.Coral, 6); }
        }

        static void CopyPath(string path)
        {
            GUIUtility.systemCopyBuffer = path;
            SidHUD.I?.Toast("Copied: " + path, SidUI.Sea, 3);
        }

        // ---------------------------------------------------------------- interface
        static readonly Color CardColor = new Color(1, 0.985f, 0.955f, 0.94f);
        RectTransform ui, help, bar, card, gridRT, hiddenChip;
        Image flash, cardDot; RawImage thumb; Texture2D thumbTex;
        Text lens, cardTitle, cardFile, cardFolder;
        Button gridButton, openButton, copyButton;
        Result shown;

        /// <summary>A button that never keeps the keyboard focus: Space takes photos here, and must not also press the last
        /// button clicked.</summary>
        static Action Tap(Action a) => () => { a(); if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null); };

        void BuildUI()
        {
            DestroyUI();
            ui = SidUI.New("Photo mode", SidUI.RootRT); ui.Fill(); ui.SetAsLastSibling();
            // rule-of-thirds guides (G)
            gridRT = SidUI.New("Thirds grid", ui); gridRT.Fill();
            for (int k = 1; k <= 2; k++)
            {
                var v = SidUI.Panel(gridRT, new Color(1, 1, 1, 0.5f), null, "Line"); v.sprite = null; v.raycastTarget = false;
                ((RectTransform)v.transform).Place(new Vector2(k / 3f, 0), new Vector2(k / 3f, 1), new Vector2(-1, 0), new Vector2(1, 0));
                var hz = SidUI.Panel(gridRT, new Color(1, 1, 1, 0.5f), null, "Line"); hz.sprite = null; hz.raycastTarget = false;
                ((RectTransform)hz.transform).Place(new Vector2(0, k / 3f), new Vector2(1, k / 3f), new Vector2(0, -1), new Vector2(0, 1));
            }
            gridRT.gameObject.SetActive(grid);

            // what the keys do (from the one controls table), top left where the clock usually is
            var rows = SidControls.In(SidControls.Photo).Where(b => b.keys != "K").ToList();
            float rowH = 34, helpH = 104 + rows.Count * (rowH + 4) + 18;
            var hp = SidUI.Panel(ui, CardColor, SidUI.RoundLg, "Photo help", true);
            const float helpW = 520;
            help = ((RectTransform)hp.transform).At(new Vector2(0, 1), new Vector2(32, -28), new Vector2(helpW, helpH));
            var fit = hp.gameObject.AddComponent<SidScreenFit>(); fit.designSize = new Vector2(helpW, helpH);
            var title = SidUI.Label(help, "Photo mode", 32, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft);
            title.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(26, -62), new Vector2(-20, -16));
            SidUI.OneLine(title, 420, 46);
            var sub = SidUI.Label(help, "Frame your shot. Only the town goes in the picture.", 18, SidUI.Bold, SidUI.InkSoft, TextAnchor.UpperLeft);
            sub.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(28, -94), new Vector2(-20, -64));
            SidUI.OneLine(sub, 420, 28);
            var list = SidUI.VStack(help, 4); list.Place(Vector2.zero, Vector2.one, new Vector2(24, 16), new Vector2(-20, -104));
            foreach (var b in rows)
            {
                var row = SidUI.KeyHint(list, b.keys, b.action, 17); row.Size(0, rowH);
                // one line beside its key cap, smaller only if it really has to be
                var texts = row.GetComponentsInChildren<Text>(); var cap = (RectTransform)row.GetChild(0);
                float capW = cap.GetComponent<LayoutElement>() ? cap.GetComponent<LayoutElement>().preferredWidth : 60;
                SidUI.OneLine(texts.Last(), helpW - 24 - 20 - capW - 14, rowH, 15);
            }

            // the bar along the bottom: leave, grid, lens, take the photo, the folder
            var bp = SidUI.Panel(ui, CardColor, SidUI.Pill, "Photo bar", true);
            bar = ((RectTransform)bp.transform).At(new Vector2(0.5f, 0), new Vector2(0, 28), new Vector2(1180, 104));
            var bfit = bp.gameObject.AddComponent<SidScreenFit>(); bfit.designSize = new Vector2(1180, 104);
            var line = SidUI.HStack(bar, 14, 0, TextAnchor.MiddleCenter); line.Fill(16);
            SidUI.Button(line, "Leave", Tap(Exit), SidUI.Style.Secondary, 23, 160, 64).name = "Button Leave photo mode";
            gridButton = SidUI.Button(line, "Grid", Tap(() => SetGrid(!grid)), SidUI.Style.Secondary, 23, 140, 64);
            SidUI.SetChoice(gridButton, grid);
            lens = SidUI.Label(line, "Zoom 1.0×", 22, SidUI.Heavy, SidUI.InkSoft, TextAnchor.MiddleCenter, "Lens");
            lens.rectTransform.Size(150, 64);
            var shoot = SidUI.Button(line, "Take photo", Tap(TakePhoto), SidUI.Style.Primary, 27, 280, 74);
            shoot.name = "Button Take photo";
            var dot = SidUI.Icon(shoot.targetGraphic.transform, SidUI.Ring, Color.white, 34);
            ((RectTransform)dot.transform).At(new Vector2(0, 0.5f), new Vector2(22, 0), new Vector2(34, 34));
            var inner = SidUI.Icon(dot.transform, SidUI.Circle, Color.white, 16);
            ((RectTransform)inner.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16, 16));
            shoot.GetComponentInChildren<Text>().rectTransform.offsetMin = new Vector2(56, 4);
            SidUI.Button(line, "Photos folder", Tap(() => OpenFolder(Last != null && Last.ok ? Last.path : null, Last != null && Last.ok ? Last.folder : Folder)), SidUI.Style.Secondary, 23, 210, 64).name = "Button Photos folder";

            // the last photo: a thumbnail, whether it was saved, and exactly where (bottom right, over the bar)
            var cp = SidUI.Panel(ui, CardColor, SidUI.RoundLg, "Photo result", true);
            card = ((RectTransform)cp.transform).At(new Vector2(1, 0), new Vector2(-32, 152), new Vector2(700, 200));
            var frame = SidUI.Panel(card, SidUI.PaperDark, SidUI.Round, "Thumbnail frame");
            ((RectTransform)frame.transform).At(new Vector2(0, 1), new Vector2(18, -18), new Vector2(252, 146));
            var tr = SidUI.New("Thumbnail", frame.transform); tr.Fill(6);
            thumb = tr.gameObject.AddComponent<RawImage>(); thumb.raycastTarget = false;
            cardDot = SidUI.Icon(card, SidUI.Circle, SidUI.Sage, 18);
            ((RectTransform)cardDot.transform).At(new Vector2(0, 1), new Vector2(290, -27), new Vector2(18, 18));
            cardTitle = SidUI.Label(card, "", 24, SidUI.Heavy, SidUI.Ink, TextAnchor.UpperLeft, "Result title");
            cardFile = SidUI.Label(card, "", 19, SidUI.Bold, SidUI.Ink, TextAnchor.UpperLeft, "Result file");
            cardFolder = SidUI.Label(card, "", 17, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Result folder");
            var buttons = SidUI.HStack(card, 12); buttons.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(288, 16), new Vector2(-18, 62));
            openButton = SidUI.Button(buttons, "Show in folder", null, SidUI.Style.Secondary, 19, 190, 46);
            copyButton = SidUI.Button(buttons, "Copy path", null, SidUI.Style.Secondary, 19, 160, 46);
            card.gameObject.SetActive(false);

            // the shutter flash, and the way to get the panels back: a button now (H still does it; it names no key, SH-079)
            flash = SidUI.Panel(ui, new Color(1, 1, 1, 0), null, "Flash"); flash.sprite = null; flash.raycastTarget = false; ((RectTransform)flash.transform).Fill();
            var chip = SidUI.Panel(ui, new Color(1, 0.985f, 0.955f, 0.75f), SidUI.Pill, "Show panels chip");
            hiddenChip = ((RectTransform)chip.transform).At(new Vector2(0, 1), new Vector2(24, -20), new Vector2(210, 48));
            SidUI.Label(hiddenChip, "Show photo panels", 18, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter).rectTransform.Fill();
            var showPanels = chip.gameObject.AddComponent<Button>(); showPanels.targetGraphic = chip;
            showPanels.navigation = new Navigation { mode = Navigation.Mode.None };
            var show = Tap(() => SetPanelsHidden(false));
            showPanels.onClick.AddListener(() => show());
            hiddenChip.gameObject.SetActive(false);
            SetPanelsHidden(false);
        }

        void DestroyUI()
        {
            if (ui) { ui.gameObject.SetActive(false); Destroy(ui.gameObject); }
            ui = null; card = null; thumb = null;
            if (thumbTex) { Destroy(thumbTex); thumbTex = null; }
            shown = null;
        }

        void UpdateUI()
        {
            if (!ui) return;
            if (lens) lens.text = "Zoom " + (Mathf.Tan(SidCamera.FollowFov * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad)).ToString("0.0", Inv) + "×";
        }

        public void SetGrid(bool on)
        {
            grid = on;
            if (gridRT) gridRT.gameObject.SetActive(on);
            if (gridButton) SidUI.SetChoice(gridButton, on);
        }

        public void SetPanelsHidden(bool hide)
        {
            panelsHidden = hide;
            if (help) help.gameObject.SetActive(!hide);
            if (bar) bar.gameObject.SetActive(!hide);
            if (card) card.gameObject.SetActive(!hide && shown != null);
            if (hiddenChip) hiddenChip.gameObject.SetActive(hide);
        }

        void Flash() { if (flash) StartCoroutine(FlashRoutine()); }
        IEnumerator FlashRoutine()
        {
            float d = SidSave.Settings.reduceMotion ? 0.2f : 0.35f, from = SidSave.Settings.reduceMotion ? 0.25f : 0.6f;
            for (float t = 0; t < d && flash; t += Time.unscaledDeltaTime) { flash.color = new Color(1, 1, 1, from * (1 - t / d)); yield return null; }
            if (flash) flash.color = new Color(1, 1, 1, 0);
        }

        /// <summary>The card while the file is being written: the picture, "Saving…".</summary>
        void ShowSaving(Texture2D tex)
        {
            if (thumbTex && thumbTex != tex) Destroy(thumbTex);
            thumbTex = tex;
            if (!card) return;
            thumb.texture = tex;
            shown = new Result { ok = true, folder = Folder };
            Fill("Saving…", SidUI.Gold, "", "Saving in " + Folder, false);
        }

        void ShowResult(Result r)
        {
            shown = r;
            if (!card) return;
            if (r.ok)
            {
                Fill(r.backupReason != null ? "Photo saved (in the backup folder)" : "Photo saved", SidUI.Sage, r.FileName,
                    "Saved in " + r.folder + (r.backupReason != null ? "\n" + r.backupReason : ""), true);
                Wire(openButton, "Show in folder", () => OpenFolder(r.path, r.folder));
                Wire(copyButton, "Copy path", () => CopyPath(r.path));
            }
            else
            {
                Fill("Couldn't save the photo", SidUI.Coral, r.message, "Check that the folder exists and you can write to it, then try again.", true);
                Wire(openButton, "Try again", TakePhoto);
                Wire(copyButton, "Copy folder", () => CopyPath(r.folder));
            }
        }

        void Fill(string title, Color accent, string file, string folder, bool buttons)
        {
            cardDot.color = accent;
            cardTitle.text = title; cardTitle.color = accent == SidUI.Coral ? SidUI.Hex("#C9533F") : SidUI.Ink;
            cardFile.text = file; cardFolder.text = folder;
            const float textW = 700 - 288 - 20;
            SidUI.OneLine(cardTitle, textW - 26, 34, 16);
            float fileH = string.IsNullOrEmpty(file) ? 0 : SidUI.TextHeight(cardFile, textW);
            float folderH = SidUI.TextHeight(cardFolder, textW);
            float y = 18;
            cardTitle.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(318, -y - 34), new Vector2(-20, -y)); y += 40;
            cardFile.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(288, -y - fileH), new Vector2(-20, -y)); y += fileH + (fileH > 0 ? 6 : 0);
            cardFolder.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(288, -y - folderH), new Vector2(-20, -y)); y += folderH + 10;
            openButton.transform.parent.gameObject.SetActive(buttons);
            float h = Mathf.Max(182, y + (buttons ? 62 : 0));
            card.sizeDelta = new Vector2(700, h);
            card.gameObject.SetActive(!panelsHidden);
        }

        static void Wire(Button b, string label, Action a)
        {
            SidUI.SetLabel(b, label);
            b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() => { SidAudio.Click(); Tap(a)(); });
        }
    }
}
