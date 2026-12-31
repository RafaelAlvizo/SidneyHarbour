using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance checks for SH-088 (-sidneySh088Audit folder, with an isolated -sidneySaveDir):
    /// <list type="bullet">
    /// <item>the title's Play Together button is there, greyed out, and answers nothing; no other way starts a multiplayer
    /// session; Single Player is untouched;</item>
    /// <item>a house comes with only its bed, wardrobe, TV and chore board, each in its room, in every house model, also
    /// when the furniture came along from a model with its rooms elsewhere;</item>
    /// <item>a save from before the update is reset once (houses and furniture bag), and never again;</item>
    /// <item>the Decorate tray shows only what is in the bag: a piece is in the home or in the bag, through placing, putting
    /// away, saving and loading;</item>
    /// <item>Primrose Cottage has a smaller living room; its kitchen and bedroom, and the other cottages, are as they were.</item>
    /// </list>
    /// Writes checks.txt and pictures to the folder, then quits (exit code 0 = pass).</summary>
    public sealed class SidSh088Audit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder;
        int failures, errors;
        SidGame Game => SidGame.I;
        SidHousing Housing => SidHousing.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneySh088Audit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("SH-088 checks").AddComponent<SidSh088Audit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneySh088Audit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Guarded());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message + (type == LogType.Exception ? " " + stack.Split('\n').FirstOrDefault() : ""));
        }
        void Write(string line) { lines.Add(line); try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Info(string label) => Write("INFO " + label);
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(1500); Check(false, "finished within twenty-five minutes"); Finish(); }
        void Finish()
        {
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 && errors == 0 ? 0 : 1);
#endif
        }
        IEnumerator Guarded()
        {
            var run = Run();
            while (true)
            {
                object step;
                try { if (!run.MoveNext()) break; step = run.Current; }
                catch (System.Exception e) { errors++; Write("ERROR the checks stopped: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()); break; }
                yield return step;
            }
            Finish();
        }

        /// <summary>A picture through the game's camera (drawn into a texture: a batch run has no Game view).</summary>
        IEnumerator Shot(string name, float wait = 0.8f)
        {
            yield return new WaitForSecondsRealtime(wait);
            var cam = SidCamera.I ? SidCamera.I.cam : null;
            if (!cam) yield break;
            RenderTexture rt = null; Texture2D t = null;
            var previous = cam.targetTexture; var active = RenderTexture.active;
            try
            {
                rt = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
                t = new Texture2D(1280, 720, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply();
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG());
            }
            catch (System.Exception e) { Info("picture " + name + " not taken: " + e.Message); }
            finally
            {
                cam.targetTexture = previous; RenderTexture.active = active;
                if (rt) RenderTexture.ReleaseTemporary(rt);
                if (t) Destroy(t);
            }
        }

        /// <summary>A picture of the title's UI Toolkit panel (drawn into a texture for two frames, then given back).</summary>
        IEnumerator TitleShot(string name)
        {
            var settings = SidTitleScreen.PanelSettingsForAudit;
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { name = "SH-088 title" };
            Texture2D t = null;
            settings.targetTexture = rt; settings.clearColor = true; settings.colorClearValue = new Color(0.74f, 0.80f, 0.90f, 1);
            yield return null; yield return null; yield return new WaitForSecondsRealtime(0.4f);
            var active = RenderTexture.active;
            try
            {
                RenderTexture.active = rt;
                t = new Texture2D(1920, 1080, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); t.Apply();
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG());
            }
            catch (System.Exception e) { Info("picture " + name + " not taken: " + e.Message); }
            finally { RenderTexture.active = active; settings.targetTexture = null; settings.clearColor = false; if (t) Destroy(t); }
            yield return null;
            rt.Release(); Destroy(rt);
        }

        const string Bought = "furn_sofa", Planter = "garden_bed", Keepsake = "fabric_cream";
        static string F(float v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        static bool Same(Rect a, Rect b) => Mathf.Abs(a.xMin - b.xMin) < 1e-4f && Mathf.Abs(a.yMin - b.yMin) < 1e-4f && Mathf.Abs(a.xMax - b.xMax) < 1e-4f && Mathf.Abs(a.yMax - b.yMax) < 1e-4f;
        static string R(Rect r) => "x " + F(r.xMin) + ".." + F(r.xMax) + ", z " + F(r.yMin) + ".." + F(r.yMax) + " (" + F(r.width) + " x " + F(r.height) + " m)";

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            // (with -sidneyPlayTogether, the switch the online tests use: only that Play Together is whole again behind it)
            if (SidOnline.PlayTogetherAvailable) { yield return Reopened(); yield break; }
            yield return Title();
            ResetRules();

            Game.NewGame("SH-088 test", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing, 180);
            Check(Playing, "a new adventure starts (Single Player's own game)");
            if (!Playing) yield break;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 660;
            yield return new WaitForSecondsRealtime(2);
            if (SidTutorial.Busy) { SidTutorial.Abandon(); yield return null; Info("the guided tour was put away"); }
            var s = SidSave.State;
            Check(s.homeReset == SidHomeReset.Version, "a new adventure is born already on the new furniture rules (nothing to reset)");
            Check(!SidOnline.InSession && !SidOnline.LobbyOpen, "playing alone: no online session, no Play Together window");

            // ---- the new adventure's own house
            if (Housing.Mine == null)
            {
                var free = Housing.plots.FirstOrDefault(p => p != null && p.types.Contains("primrose") && Housing.IsFree(p.id));
                if (free != null) Housing.TestClaim(free.id, "primrose");
            }
            yield return Until(() => Housing.Mine != null && !Housing.Building, 60);
            var home = Housing.Mine;
            Check(home != null, "the new adventure has a home" + (home != null ? " (" + home.type.label + " on " + home.plot.id + ")" : ""));
            if (home == null) yield break;
            string ownLot = home.plot.id;
            yield return new WaitForSecondsRealtime(1);
            if (home.type.id != "primrose")
            {
                home = Housing.TestModel(ownLot, "primrose"); yield return new WaitForSecondsRealtime(1);
                Check(home != null, "the home is rebuilt as Primrose Cottage for the checks");
                if (home == null) yield break;
            }
            Model(home, "a new account's Primrose Cottage");
            yield return Primrose(home);
            yield return Inventory(home);

            // ---- an account from before the update
            yield return OldAccount(ownLot);

            // ---- every house model, the furniture coming along from the model before it
            yield return Models(ownLot);
        }

        // ------------------------------------------------------------ Play Together
        IEnumerator Title()
        {
            yield return Until(() => SidTitleScreen.Current && SidTitleScreen.Current.Ready, 150);
            var T = SidTitleScreen.Current;
            Check(T && T.Ready, "the title screen is up");
            if (!T) yield break;
            T.Refresh();
            yield return new WaitForSecondsRealtime(0.6f);
            Check(!SidOnline.PlayTogetherEnabled && !SidOnline.PlayTogetherAvailable, "Play Together is switched off (SidOnline.PlayTogetherEnabled = false, one line to bring it back)");
            Check(SidAccount.CanPlay, "the player may play (signed in, or an automated run)");
            var multi = T.Element("multiplayer") as Button; var single = T.Element("single-player") as Button;
            Check(multi != null && T.Visible("multiplayer") && T.TextOf("multiplayer") == "Play Together", "the Play Together button is still on the title, with its label");
            Check(multi != null && !T.Enabled("multiplayer") && multi.ClassListContains("sh-button--unavailable"), "it is disabled and carries the greyed-out style");
            Check(single != null && T.Enabled("single-player") && T.Visible("single-player"), "Single Player is enabled as before");
            if (multi != null && single != null)
            {
                var a = single.worldBound; var b = multi.worldBound;
                Check(Mathf.Abs(a.width - b.width) < 0.5f && Mathf.Abs(a.xMin - b.xMin) < 0.5f && b.yMin > a.yMax && b.yMin - a.yMax < 30,
                    "it sits where it always did, under Single Player and as wide (" + b.xMin.ToString("0") + "," + b.yMin.ToString("0") + " " + b.width.ToString("0") + "x" + b.height.ToString("0") + ")");
                Color g = multi.resolvedStyle.backgroundColor, c = single.resolvedStyle.backgroundColor, ink = multi.resolvedStyle.color;
                float spread = Mathf.Max(g.r, g.g, g.b) - Mathf.Min(g.r, g.g, g.b);
                Check(spread < 0.03f && g.r < c.r - 0.1f && Mathf.Abs(ink.r - ink.b) < 0.06f,
                    "its face is grey (#" + ColorUtility.ToHtmlStringRGB(g) + ", lettering #" + ColorUtility.ToHtmlStringRGB(ink) + ") beside Single Player's cream (#" + ColorUtility.ToHtmlStringRGB(c) + ")");
            }
            yield return TitleShot("01-title-play-together-greyed");
            // nothing answers
            Check(!T.Press("multiplayer"), "pressing it does nothing (the button takes no press)");
            SidMenu.PlayMultiplayer(); yield return null; yield return null;
            Check(!SidOnline.LobbyOpen && !SidPlayTogetherScreen.Current && !SidWindows.HasOpen, "the title's own Play Together action opens no window");
            SidOnline.ShowPlay(); SidOnline.ShowLobby(); yield return null;
            SidOnline.JoinByCode("ABC123"); SidOnline.JoinInvite("ABC123", "friend", "A friend"); SidOnline.Visit("town", "A town"); SidOnline.OpenYourTown(); SidOnline.FindPublicTown();
            yield return new WaitForSecondsRealtime(0.5f);
            Check(!SidOnline.LobbyOpen && !SidPlayTogetherScreen.Current && !SidOnline.Busy && !SidOnline.InSession && !SidWindows.HasOpen,
                "no other way in starts anything: the town list, a friend's Join, an invitation, Visit, Open Your Town, quick match");
            Check(!SidInvites.CanInvite(out var why) && why == SidOnline.PlayTogetherClosedNote && !SidInvites.Incoming.Any(), "friends cannot be invited to a town and no invitation is shown (\"" + why + "\")");
            Check(T.Enabled("single-player") && T.Visible("settings") && T.Visible("exit"), "the rest of the title is as it was");
        }

        /// <summary>The same title with Play Together switched back on (-sidneyPlayTogether): nothing of it was taken out.  The
        /// button is a button again and opens the Play Together window, as before SH-088.</summary>
        IEnumerator Reopened()
        {
            yield return Until(() => SidTitleScreen.Current && SidTitleScreen.Current.Ready, 150);
            var T = SidTitleScreen.Current;
            Check(T && T.Ready, "the title screen is up");
            if (!T) yield break;
            T.Refresh();
            yield return new WaitForSecondsRealtime(0.6f);
            Check(!SidOnline.PlayTogetherEnabled && SidOnline.PlayTogetherAvailable, "Play Together is off for players and switched on for this run only (-sidneyPlayTogether)");
            var multi = T.Element("multiplayer") as Button;
            Check(multi != null && T.Visible("multiplayer") && T.Enabled("multiplayer") && !multi.ClassListContains("sh-button--unavailable"), "switched on, the Play Together button is an ordinary enabled button again");
            Check(T.Enabled("single-player"), "beside Single Player");
            yield return TitleShot("00-title-play-together-switched-on");
            SidSave.Settings.hidePlayTogetherIntro = false;
            Check(T.Press("multiplayer"), "pressing it");
            yield return Until(() => SidPlayTogetherScreen.Current && SidOnline.LobbyOpen, 8);
            yield return new WaitForSecondsRealtime(1);
            Check(SidPlayTogetherScreen.Current && SidOnline.LobbyOpen && SidWindows.HasOpen, "opens the Play Together window, as it always did");
            Check(SidInvites.CanInvite(out var why) || why != SidOnline.PlayTogetherClosedNote, "invitations are not refused as closed (" + (why ?? "they can be sent") + ")");
            if (SidWindows.HasOpen) SidWindows.CloseTop();
            yield return new WaitForSecondsRealtime(0.8f);
            Check(!SidOnline.LobbyOpen && !SidOnline.InSession, "and closing it comes back to the title");
        }

        // ------------------------------------------------------------ the reset, on plain data
        void ResetRules()
        {
            SidPlaced P(string item, float x, float z) => new SidPlaced { uid = System.Guid.NewGuid().ToString("N"), item = item, local = true, lx = x, lz = z, mount = "floor" };
            var old = new SidState { coins = 4321, day = 9, schema = 3, economy = SidEconomy.Version };
            var house = new SidHouse { plotId = "P8", type = "primrose", seeded = true, interior = SidHouseInterior.Version, wallTint = Color.red };
            foreach (var id in new[] { "furn_bed_double", "furn_dresser", SidHomeEssentials.TvItem, "furn_fridge", "furn_stove", "furn_sofa", "dept_liv_round_side_table" }) house.items.Add(P(id, 0, 0));
            old.houses.Add(house); old.activeHome = "P8";
            old.unplacedHome = new SidHouse { seeded = true }; old.unplacedHome.items.Add(P("furn_armchair", 1, 1));
            old.home.Add(P("furn_bookshelf", 0, 0));
            old.Add("furn_armchair", 2); old.Add("dept_liv_round_side_table", 1); old.Add("furn_bed_single", 1); old.Add(Planter, 2); old.Add(Keepsake, 3); old.Add("seeds_lettuce", 4);
            old.SetFlag("cozybase:house=412"); old.SetFlag("decorated"); old.cozyStars = 2;
            Check(old.homeReset == 0 && SidHomeReset.IsHouseFurniture("furn_armchair") && SidHomeReset.IsHouseFurniture("dept_liv_round_side_table") && !SidHomeReset.IsHouseFurniture(Planter) && !SidHomeReset.IsHouseFurniture(Keepsake),
                "a save from before the update is marked as such; chairs and store pieces are house furniture, planters and fabric are not");
            bool did = SidHomeReset.Apply(old);
            Check(did && old.homeReset == SidHomeReset.Version, "the reset runs on it and marks the save");
            Check(house.items.Count == 0 && !house.seeded && old.unplacedHome.items.Count == 0 && old.home.Count == 0,
                "every placed piece is gone, the bought ones too, and the house will be given its four pieces afresh (" + SidHomeReset.LastPlaced + " removed)");
            Check(old.inventory.All(i => !SidHomeReset.IsHouseFurniture(i.id)) && SidHomeReset.LastBagged == 4, "the furniture bag is empty (" + SidHomeReset.LastBagged + " pieces removed)");
            Check(old.Count(Planter) == 2 && old.Count(Keepsake) == 3 && old.Count("seeds_lettuce") == 4, "planters, fabric and seeds stay in the bag");
            Check(old.coins == 4321 && old.day == 9 && old.cozyStars == 2 && old.houses.Count == 1 && house.plotId == "P8" && house.type == "primrose" && house.wallTint == Color.red && old.Flag("decorated") && !old.Flag("cozybase:house=412"),
                "coins, the day, the house itself, its paint and the rest of the save are untouched (only the cozy baseline starts again)");
            // never twice
            old.Add("furn_sofa", 1); house.items.Add(P("furn_sofa", 2, 2));
            bool again = SidHomeReset.Apply(old);
            Check(!again && old.Count("furn_sofa") == 1 && house.items.Count == 1, "run again on the same save it does nothing: new furniture is safe");
        }

        // ------------------------------------------------------------ one house model
        /// <summary>The rules every house keeps: only the bed, the wardrobe and the TV, each whole inside its room at a place
        /// decorating itself accepts, working, and the chore board on a wall of the living room.</summary>
        void Model(SidHousing.House h, string what)
        {
            var ctx = h.ctx; var L = ctx.layout;
            Check(ctx.items.Count(p => p.item == SidDoormat.Item) == 1, what + ": one doormat (SH-099)"); var items = ctx.items.Where(p => p.item != SidDoormat.Item).ToList();
            Info(what + " (" + h.type.label + ", plan '" + h.plot.InteriorKind + "' on " + h.plot.id + "): " + string.Join(", ", items.Select(p => p.item + " @ " + F(p.lx) + "," + F(p.lz))));
            var roles = items.Select(p => SidHomeEssentials.Role(p.item)).ToList();
            Check(items.Count == 3 && SidHomeEssentials.Roles.All(r => roles.Count(x => x == r) == 1), what + ": the house holds a bed, a wardrobe and a TV, and nothing else (" + items.Count + " pieces)");
            int living = SidHomeEssentials.LivingRoom(L), bedroom = SidHomeEssentials.RoomFor(L, SidHomeEssentials.Bed);
            Check(living >= 0 && bedroom >= 0 && living != bedroom, what + ": its plan names a living room and a bedroom (" + string.Join(", ", L.roomNames) + ")");
            var pieces = SidHome.Pieces.Where(f => f && f.home == ctx).ToList();
            foreach (var role in SidHomeEssentials.Roles)
            {
                var p = items.FirstOrDefault(x => SidHomeEssentials.Role(x.item) == role);
                if (p == null) continue;
                int want = SidHomeEssentials.RoomFor(L, role);
                var at = new SidHomeEssentials.Spot { pos = p.LocalPos, yaw = p.lyaw };
                int stands = SidHomeEssentials.RoomAt(L, new Vector2(p.lx, p.lz));
                string room = stands >= 0 && stands < L.roomNames.Count ? L.roomNames[stands] : "no room";
                Check(stands == want && SidHomeEssentials.InRoom(L, want, SidHome.ModelBounds(p.item), at), what + ": the " + SidHomeEssentials.Noun(role) + " stands in the " + L.roomNames[want] + ", all of it (it is in: " + room + ")");
                var f = pieces.FirstOrDefault(x => x.placed == p);
                Check(f && SidHomeEssentials.RoomAt(L, new Vector2(ctx.ToLocal(f.transform.position).x, ctx.ToLocal(f.transform.position).z)) == want, what + ": and that is where it is in the room itself");
                if (!f) continue;
                // (the room rule is off for this look: the checks are not standing in that room)
                SidRoomView.Suspended++;
                string bad = SidDecorPlacement.Check(ctx, f.Item, f.bounds, new SidPose { pos = f.lpos, yaw = f.lyaw, mount = f.mount, wall = -1 }, f, null, false);
                SidRoomView.Suspended--;
                Check(bad == null, what + ": its place is one decorating accepts" + (bad != null ? " (refused: " + bad + ")" : ""));
                var kind = role == SidHomeEssentials.Bed ? SidKind.Bed : role == SidHomeEssentials.Wardrobe ? SidKind.Wardrobe : SidKind.Tv;
                Check(f.GetComponentsInChildren<SidInteractable>(true).Any(i => i.kind == kind), what + ": the " + SidHomeEssentials.Noun(role) + " works (" + kind + ")");
            }
            var board = SidChoreBoardSpot.BoardOf(ctx);
            Check(board && board.kind == SidKind.Chores, what + ": the chore board hangs in the house");
            if (board)
            {
                var bl = ctx.ToLocal(board.transform.position); var b2 = new Vector2(bl.x, bl.z);
                float wall = float.MaxValue;
                foreach (var w in L.walls)
                {
                    float len = w.Length; if (len < 0.01f) continue;
                    var u = (w.b - w.a) / len; float along = Vector2.Dot(b2 - w.a, u), off = Vector2.Dot(b2 - w.a, w.inward.normalized);
                    if (along > -0.05f && along < len + 0.05f && off > -0.05f) wall = Mathf.Min(wall, off);
                }
                int room = SidHomeEssentials.RoomAt(L, b2);
                Check(room == living && wall < 0.6f, what + ": on a wall of the " + (living >= 0 ? L.roomNames[living] : "living room") + " (it hangs in: " + (room >= 0 ? L.roomNames[room] : "no room") + ", " + F(wall) + " m from the wall)");
                Check(!board.GetComponentInParent<SidFurniture>() && SidChoreBoardSpot.RenderersOf(ctx).Count > 0, what + ": it is fixed there: no piece of furniture, nothing decorating can pick up");
            }
        }

        // ------------------------------------------------------------ Primrose Cottage's living room
        Rect[] installed;
        IEnumerator Primrose(SidHousing.House home)
        {
            var ctx = home.ctx; var L = ctx.layout; var frame = home.plot.frame;
            int living = SidHomeEssentials.LivingRoom(L), bedroom = SidHomeEssentials.RoomFor(L, SidHomeEssentials.Bed);
            int kitchen = L.roomNames.FindIndex(n => n.IndexOf("kitchen", System.StringComparison.OrdinalIgnoreCase) >= 0);
            // the plan as installed: any other lot's cottage frame (nobody lives there, so it has its installed shape)
            var other = Housing.plots.FirstOrDefault(p => p != null && p.id != home.plot.id && p.InteriorFor(SidPlotInterior.Cottage) != null && SidCottageShape.ShapeOf(p.InteriorFor(SidPlotInterior.Cottage).frame) == "");
            var plan = other != null ? other.InteriorFor(SidPlotInterior.Cottage).frame.GetComponent<SidInteriorLayout>() : null;
            Check(plan && plan.rooms.Count == L.rooms.Count, "another lot gives the kit cottages' plan as installed, to compare with");
            if (!plan) yield break;
            installed = plan.rooms.ToArray();
            Check(SidCottageShape.CutFor("primrose", out float c0, out float c1) && c1 - c0 > 0.5f && SidCottageShape.ShapeOf(frame) != "", "Primrose Cottage has a living room of its own (sidney_plots.json livingCut " + F(c0) + ".." + F(c1) + ")");
            Check(!SidCottageShape.CutFor("sagebrook", out _, out _) && !SidCottageShape.CutFor("rosehip", out _, out _) && !SidCottageShape.CutFor("house1", out _, out _), "no other house model has one");
            var was = installed[living]; var now = L.rooms[living];
            Info("living room as installed: " + R(was)); Info("Primrose's living room:   " + R(now));
            Check(Mathf.Abs(now.width - was.width) < 0.001f && now.height < was.height - 0.5f && Mathf.Abs(now.yMax - was.yMax) < 0.001f,
                "the living room is smaller: " + F(now.width * now.height) + " m² instead of " + F(was.width * was.height) + " m² (" + F(was.height - now.height) + " m less deep, " + (100 - 100 * now.height / was.height).ToString("0") + "% smaller)");
            Check(Same(L.rooms[kitchen], installed[kitchen]), "the kitchen keeps its size and its place: " + R(L.rooms[kitchen]));
            Check(Same(L.rooms[bedroom], installed[bedroom]), "the bedroom keeps its size and its place: " + R(L.rooms[bedroom]));
            Check(L.rooms.Count == 3 && L.size == plan.size && Mathf.Abs(L.ceiling - plan.ceiling) < 0.001f, "no room was added or removed; the ceiling is where it was");
            // the doorway to the bedroom, and every opening behind the strip, are where they were
            var doors = L.walls.SelectMany(w => (w.openings ?? new List<SidOpening>()).Where(o => o.door).Select(o => (w.a + (w.b - w.a).normalized * (o.from + o.to) / 2, o.to - o.from))).ToList();
            var doorsWas = plan.walls.SelectMany(w => (w.openings ?? new List<SidOpening>()).Where(o => o.door).Select(o => (w.a + (w.b - w.a).normalized * (o.from + o.to) / 2, o.to - o.from))).ToList();
            Check(doors.Count == doorsWas.Count && doorsWas.Where(d => d.Item1.y > c1).All(d => doors.Any(x => (x.Item1 - d.Item1).magnitude < 0.01f && Mathf.Abs(x.Item2 - d.Item2) < 0.01f)),
                "the doorway between the living room and the bedroom is where it was, as wide (" + doors.Count + " doorways in the plan)");
            var front = doors.OrderBy(d => d.Item1.y).First(); var frontWas = doorsWas.OrderBy(d => d.Item1.y).First();
            Check(Mathf.Abs(front.Item1.x - frontWas.Item1.x) < 0.01f && Mathf.Abs(front.Item2 - frontWas.Item2) < 0.01f && Mathf.Abs(front.Item1.y - now.yMin) < 0.01f,
                "the front door is in the living room's front wall, as wide as before (z " + F(front.Item1.y) + ")");
            // what is drawn: nothing in front of the new front wall
            float drawnFront = float.MaxValue; int cut = 0;
            foreach (Transform t in frame)
            {
                var mf = t.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || t.name.StartsWith("Garden") || t.name.StartsWith("Backdrop") || t.name.StartsWith("Plinth")) continue;
                if (mf.sharedMesh.vertexCount == 0) continue;
                cut++; drawnFront = Mathf.Min(drawnFront, mf.sharedMesh.bounds.min.z + t.localPosition.z);
            }
            Check(cut > 8 && drawnFront > now.yMin - 0.4f, "walls, floor and ceiling end at the new front wall (nothing is drawn further out than z " + F(drawnFront) + "; the room starts at " + F(now.yMin) + ")");
            // what is solid
            var cols = frame.Find("Colliders");
            var boxes = cols ? cols.GetComponentsInChildren<BoxCollider>(true).Where(b => b.enabled).ToList() : new List<BoxCollider>();
            float solidFront = boxes.Count > 0 ? boxes.Min(b => frame.InverseTransformPoint(b.transform.TransformPoint(b.center)).z - b.size.z / 2) : 0;
            Check(boxes.Count >= 8 && solidFront > now.yMin - 0.4f, "the walls you cannot walk through end there too (" + boxes.Count + " boxes, the furthest out at z " + F(solidFront) + ")");

            // ---- walking in it
            Check(Housing.TestEnter(), "the front door opens");
            yield return Until(() => Playing && Housing.InsideHouse, 15);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(Housing.InsideHouse, "inside Primrose Cottage");
            if (!Housing.InsideHouse) yield break;
            var pl = SidPlayer.I; var here = ctx.ToLocal(pl.transform.position);
            Check(now.Contains(new Vector2(here.x, here.z)) && here.z - now.yMin < 2.2f, "you come in just inside the front door, in the living room (" + F(here.x) + ", " + F(here.z) + ")");
            var view = SidRoomView.Of(ctx);
            Check(view && view.Current == living && view.CurrentRect == now, "the view shows the living room, the smaller one");
            yield return Shot("02-primrose-living-room");
            Physics.SyncTransforms();
            var origin = ctx.ToWorld(new Vector3(-2.5f, 1.2f, now.center.y)); var back = ctx.frame.TransformDirection(Vector3.back);
            bool hit = Physics.Raycast(origin, back, out var wallHit, 12, ~0, QueryTriggerInteraction.Ignore);
            float wallZ = hit ? ctx.ToLocal(wallHit.point).z : float.NaN;
            Check(hit && Mathf.Abs(wallZ - now.yMin) < 0.06f, "a wall stands at the front of the room: walking towards the street stops at z " + F(wallZ) + " (the plan says " + F(now.yMin) + ")");
            var reach = SidDecorReach.FromDoor(ctx);
            bool Walk(Vector3 a, Vector3 b, out string where)
            {
                where = null;
                for (float k = 0; k <= 1.0001f; k += 0.25f / Mathf.Max(0.25f, Vector3.Distance(a, b)))
                {
                    var p = Vector3.Lerp(a, b, k);
                    if (SidHome.Crowded(ctx.ToWorld(p))) { where = F(p.x) + ", " + F(p.z); return false; }
                }
                return true;
            }
            var arrive = ctx.ToLocal(ctx.entrance.pos); arrive.y = 0;
            var bedDoor = doors.OrderByDescending(d => d.Item1.x).First(d => d.Item1.y > c1).Item1;
            var path = new[] { arrive, new Vector3(0, 0, -0.9f), new Vector3(bedDoor.x, 0, -0.9f), new Vector3(bedDoor.x, 0, bedDoor.y + 1.0f) };
            string stuck = null; bool through = true;
            for (int i = 0; i + 1 < path.Length && through; i++) through = Walk(path[i], path[i + 1], out stuck);
            Check(through, "the way from the front door through the doorway into the bedroom is clear" + (stuck != null ? " (blocked at " + stuck + ")" : ""));
            bool toKitchen = Walk(arrive, new Vector3(0, 0, 0), out stuck) && Walk(new Vector3(0, 0, 0), new Vector3(-0.2f, 0, L.rooms[kitchen].yMin + 1.2f), out stuck);
            Check(toKitchen, "and so is the way into the kitchen" + (stuck != null && !toKitchen ? " (blocked at " + stuck + ")" : ""));
            Check(reach(ctx.ToWorld(new Vector3(bedDoor.x, 0, bedDoor.y + 1.0f))) && reach(ctx.ToWorld(new Vector3(-0.2f, 0, L.rooms[kitchen].yMin + 1.2f))) && reach(ctx.ToWorld(new Vector3(-3.5f, 0, now.center.y))),
                "the bedroom, the kitchen and the far side of the living room can all be reached from the front door");
            Check(!L.InsideRooms(new Vector2(0, was.yMin + 0.6f)) && L.InsideRooms(new Vector2(0, now.yMin + 0.6f)), "the floor that was taken out is no longer part of any room");
            // the rooms list takes you to each room
            foreach (int room in new[] { kitchen, bedroom, living })
            {
                SidHomeRooms.Visit(ctx, room);
                yield return new WaitForSecondsRealtime(0.7f);
                Check(SidHomeRooms.Current(ctx) == room && L.rooms[room].Contains(new Vector2(ctx.ToLocal(pl.transform.position).x, ctx.ToLocal(pl.transform.position).z)), "Rooms takes you to the " + L.roomNames[room]);
                if (room == bedroom) yield return Shot("03-primrose-bedroom");
                if (room == kitchen) yield return Shot("04-primrose-kitchen");
            }
            // out and in again
            Check(Housing.TestExit(), "Exit House, at the front door");
            yield return Until(() => Playing && !Housing.InsideHouse, 15);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(!Housing.InsideHouse && Playing, "leads out to the street");
        }

        // ------------------------------------------------------------ the bag and the home
        IEnumerator Inventory(SidHousing.House home)
        {
            var s = SidSave.State; var ctx = home.ctx; var L = ctx.layout;
            foreach (var st in s.inventory.Where(i => SidHomeReset.IsHouseFurniture(i.id)).ToList()) Info("a new adventure's bag holds furniture: " + st.id + " x" + st.count);
            Check(!s.inventory.Any(i => SidHomeReset.IsHouseFurniture(i.id)), "a new adventure's bag holds no furniture");
            Check(Housing.TestEnter(), "into the house again");
            yield return Until(() => Playing && Housing.InsideHouse, 15);
            yield return new WaitForSecondsRealtime(1.2f);
            if (!Housing.InsideHouse) { Check(false, "inside the house"); yield break; }

            // ---- the tray starts empty
            yield return Decorate();
            var ui = SidDecor.Ui;
            Check(ui != null, "Decorate opens");
            if (ui == null) yield break;
            var shown = new List<string>();
            foreach (var g in SidDecorUI.Groups) { if (g == "paint" || ui.TabOf(g) == null) continue; ui.SetGroup(g); yield return null; shown.AddRange(ui.ShownIds); }
            Check(shown.Count == 0, "the furniture inventory is empty to begin with: no tab shows a piece" + (shown.Count > 0 ? " (" + string.Join(", ", shown) + ")" : ""));
            ui.SetGroup("beds"); yield return null;
            Check(ui.EmptyNote != null && ui.EmptyNote.Contains("Department Store"), "an empty tab says where furniture is bought: " + ui.EmptyNote);
            yield return Shot("05-decorate-empty-inventory", 0.4f);

            // ---- the three pieces can be moved; the chore board cannot be picked up
            var tv = SidHome.Pieces.FirstOrDefault(f => f && f.home == ctx && SidHomeEssentials.Role(f.item) == SidHomeEssentials.Tv);
            if (tv)
            {
                var side = Quaternion.Euler(0, tv.lyaw, 0) * Vector3.right; var from = tv.lpos; bool moved = false;
                foreach (float d in new[] { 0.4f, -0.4f, 0.8f, -0.8f })
                    if (SidDecor.TestMove(tv.uid, from + side * d, tv.lyaw)) { moved = true; break; }
                Check(moved && (tv.lpos - from).magnitude > 0.2f && SidHomeEssentials.RoomAt(L, new Vector2(tv.lpos.x, tv.lpos.z)) == SidHomeEssentials.LivingRoom(L),
                    "the TV can be moved in the living room (" + F(from.x) + "," + F(from.z) + " -> " + F(tv.lpos.x) + "," + F(tv.lpos.z) + ")" + (moved ? "" : ": " + SidDecor.LastTestError));
                Check(!SidHome.CanPutAway(tv, out var keep) && !string.IsNullOrEmpty(keep), "but it cannot leave the home: " + keep);
            }
            else Check(false, "the home's TV is in the room");
            SidHome.Exit();
            yield return Until(() => Playing && !SidDecor.Active, 5);
            int bedroom = SidHomeEssentials.RoomFor(L, SidHomeEssentials.Bed);
            SidHomeRooms.Visit(ctx, bedroom);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Decorate();
            foreach (var role in new[] { SidHomeEssentials.Bed, SidHomeEssentials.Wardrobe })
            {
                var f = SidHome.Pieces.FirstOrDefault(x => x && x.home == ctx && SidHomeEssentials.Role(x.item) == role);
                if (!f) { Check(false, "the home's " + SidHomeEssentials.Noun(role) + " is in the room"); continue; }
                var from = f.lpos; bool moved = false;
                foreach (var d in new[] { new Vector3(-0.3f, 0, 0), new Vector3(0.3f, 0, 0), new Vector3(0, 0, -0.3f), new Vector3(0, 0, 0.3f), new Vector3(-0.6f, 0, -0.6f) })
                    if (SidDecor.TestMove(f.uid, from + d, f.lyaw)) { moved = true; break; }
                Check(moved && (f.lpos - from).magnitude > 0.2f && SidHomeEssentials.RoomAt(L, new Vector2(f.lpos.x, f.lpos.z)) == bedroom,
                    "the " + SidHomeEssentials.Noun(role) + " can be moved in the bedroom (" + F(from.x) + "," + F(from.z) + " -> " + F(f.lpos.x) + "," + F(f.lpos.z) + ")" + (moved ? "" : ": " + SidDecor.LastTestError));
                if (moved) SidDecor.TestMove(f.uid, from, f.lyaw);
            }
            SidHome.Exit();
            yield return Until(() => Playing && !SidDecor.Active, 5);
            SidHomeRooms.Visit(ctx, SidHomeEssentials.LivingRoom(L));
            yield return new WaitForSecondsRealtime(0.8f);

            // ---- buy a piece at the Department Store: it is in the bag, and only there
            s.coins = Mathf.Max(s.coins, 20000);
            int coins = s.coins;
            var shop = SidDeptShop.Open(SidDeptCatalog.Furniture);
            yield return null; yield return null;
            var item = SidDeptCatalog.Item(Bought);
            Check(shop && item != null && item.Purchasable, "the Department Store sells the classic sofa");
            if (shop && item != null)
            {
                shop.FilterRoom(SidDeptCatalog.ClassicRoom); yield return null;
                shop.Select(Bought); yield return null;
                shop.PressBuy(); yield return null;
                Check(s.coins == coins - item.price.Value && s.Count(Bought) == 1, "buying it spends its " + item.price.Value + " coins and puts one in the bag");
                shop.Close(); yield return null;
                yield return Until(() => Playing, 5);
            }
            int Placed() => ctx.items.Count(p => p.item == Bought);
            yield return Decorate();
            ui = SidDecor.Ui;
            if (ui == null) { Check(false, "Decorate opens again"); yield break; }
            string group = SidCatalog.Get(Bought).group;
            ui.SetGroup(group); yield return null;
            Check(ui.TagOf(Bought) == "Place" && Placed() == 0 && s.Count(Bought) == 1, "in the bag: the tray shows it to place, the room does not have it");
            yield return Shot("06-decorate-bought-piece", 0.4f);
            // ---- set out: in the home, out of the bag and off the tray
            var living = L.rooms[SidHomeEssentials.LivingRoom(L)];
            string uid = null;
            foreach (var at in new[] { new Vector3(-3.6f, 0, living.center.y + 0.3f), new Vector3(-2.6f, 0, living.center.y), new Vector3(-3.6f, 0, living.yMin + 1.0f), new Vector3(3.6f, 0, living.yMin + 1.0f) })
                foreach (float yaw in new[] { 0f, 180f, 90f, -90f })
                    if (uid == null) uid = SidDecor.TestPlace(Bought, at, yaw);
            Check(uid != null, "the sofa is set out in the living room" + (uid == null ? " (" + SidDecor.LastTestError + ")" : ""));
            if (uid == null) yield break;
            ui.Refresh(); yield return null;
            Check(Placed() == 1 && s.Count(Bought) == 0 && ui.TagOf(Bought) == null && !ui.ShownIds.Contains(Bought), "set out: it is in the home, no longer in the bag, and the tray does not show it");
            yield return Shot("07-decorate-piece-set-out", 0.4f);
            // ---- put away: back in the bag and on the tray, out of the home
            Check(SidDecor.TestStore(uid), "it can be put away");
            ui.Refresh(); yield return null;
            Check(Placed() == 0 && s.Count(Bought) == 1 && ui.TagOf(Bought) == "Place" && !SidHome.Pieces.Any(f => f && f.home == ctx && f.item == Bought), "put away: it is in the bag and on the tray again, and gone from the room");
            // ---- a piece cannot be set out without one in the bag
            var loose = SidHome.SpawnLoose(ctx, "furn_armchair", new Vector3(-3.6f, 0, living.center.y), 0, "floor");
            bool spawned = loose; bool adopted = spawned && SidHome.Adopt(loose);
            Check(spawned && !adopted && s.Count("furn_armchair") == 0 && !ctx.items.Any(p => p.item == "furn_armchair"), "a piece that is not in the bag cannot be set out (nothing appears from nowhere)");
            // ---- set out again, leave, save, load: still once, in the home
            uid = null;
            foreach (var at in new[] { new Vector3(-3.6f, 0, living.center.y + 0.3f), new Vector3(-2.6f, 0, living.center.y), new Vector3(-3.6f, 0, living.yMin + 1.0f), new Vector3(3.6f, 0, living.yMin + 1.0f) })
                foreach (float yaw in new[] { 0f, 180f, 90f, -90f })
                    if (uid == null) uid = SidDecor.TestPlace(Bought, at, yaw);
            SidHome.Exit();
            yield return Until(() => Playing && !SidDecor.Active, 8);
            Check(uid != null && Placed() == 1 && s.Count(Bought) == 0, "set out once more and Done");
            Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1.5f);
            Game.Continue(); yield return Until(() => Playing, 180); yield return new WaitForSecondsRealtime(1.5f);
            Check(Playing, "the game is left and entered again");
            if (!Playing) yield break;
            s = SidSave.State; var back = Housing.Mine;
            Check(back != null && back.ctx.items.Count(p => p.item == Bought) == 1 && s.Count(Bought) == 0 && back.ctx.items.Count == 5,
                "after leaving and coming back the sofa is in the home once and not in the bag (" + (back != null ? back.ctx.items.Count : 0) + " pieces at home)");
            Check(s.homeReset == SidHomeReset.Version && SidHomeReset.LastPlaced == 0 && SidHomeReset.LastBagged == 0, "loading did not reset the home again");
            if (back != null) Check(SidHome.Pieces.Count(f => f && f.home == back.ctx) == 5, "and the room holds exactly those five pieces");
        }

        IEnumerator Decorate()
        {
            yield return Until(() => SidDecor.I && SidDecor.I.CanBegin && Playing, 8);
            SidHome.Enter();
            yield return Until(() => SidDecor.Active && SidDecor.Ui != null && SidDecor.Ui.Visible, 8);
            yield return new WaitForSecondsRealtime(0.8f);
        }

        // ------------------------------------------------------------ a save from before the update, through the game
        IEnumerator OldAccount(string lot)
        {
            Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1.5f);
            string path = SidSave.SavePathForChecks;
            var old = JsonUtility.FromJson<SidState>(File.ReadAllText(path));
            var house = old.houses.FirstOrDefault();
            Check(house != null && house.plotId == lot, "the saved adventure has its house on " + lot);
            if (house == null) yield break;
            // as it was before the update: the old starter set, pieces bought at the Department Store, furniture in the bag
            old.homeReset = 0;
            SidPlaced P(string item, float x, float z, float yaw = 0) => new SidPlaced { uid = System.Guid.NewGuid().ToString("N"), item = item, local = true, lx = x, lz = z, lyaw = yaw, mount = "floor" };
            house.items.Add(P("furn_fridge", -5.01f, 4.43f, 180)); house.items.Add(P("furn_stove", -4.25f, 4.46f, 180)); house.items.Add(P("furn_kitchen_counter", -2.83f, 4.46f, 180));
            house.items.Add(P("furn_dining_table", -2.5f, 1.9f)); house.items.Add(P("dept_liv_round_side_table", -4.6f, 0.2f)); house.items.Add(P("furn_nightstand", 2.7f, 4.57f, 180));
            // (and a second bed left in the kitchen, as old saves had)
            house.items.Add(P("furn_bed_single", -4.3f, 2.6f, 90));
            old.Add("furn_armchair", 2); old.Add("dept_liv_round_side_table", 1); old.Add("furn_wall_art", 3); old.Add(Planter, 1); old.Add(Keepsake, 2);
            old.coins = 7777; old.SetFlag("cozybase:house=300");
            int placedBefore = house.items.Count, keepsakes = old.Count(Keepsake), planters = old.Count(Planter), day = old.day;
            string type = house.type; var wall = house.wallTint;
            File.WriteAllText(path, JsonUtility.ToJson(old, true));
            Info("an account from before the update: " + placedBefore + " pieces in the house (" + string.Join(", ", house.items.Select(p => p.item)) + "), furniture in the bag: " + string.Join(", ", old.inventory.Where(i => SidHomeReset.IsHouseFurniture(i.id)).Select(i => i.id + " x" + i.count)));

            Game.Continue(); yield return Until(() => Playing, 180); yield return new WaitForSecondsRealtime(2);
            Check(Playing, "the old account opens");
            if (!Playing) yield break;
            SidWorld.I.clockRunning = false;
            var s = SidSave.State; var home = Housing.Mine;
            Check(s.homeReset == SidHomeReset.Version && SidHomeReset.LastPlaced == placedBefore && SidHomeReset.LastBagged == 6, "its house and its furniture bag were reset as it loaded (" + SidHomeReset.LastPlaced + " placed, " + SidHomeReset.LastBagged + " in the bag)");
            Check(home != null && home.plot.id == lot && home.type.id == type && s.houses.Count == 1 && s.houses[0].wallTint == wall, "it still has its house, the same model on the same lot, with its paint");
            if (home == null) yield break;
            Model(home, "the old account's house");
            Check(!s.inventory.Any(i => SidHomeReset.IsHouseFurniture(i.id)), "no furniture is left in its bag");
            Check(s.coins == 7777 && s.day == day && s.Count(Keepsake) == keepsakes && s.Count(Planter) == planters, "its coins (" + s.coins + "), its day and the rest of its bag are untouched");
            Check(Housing.TestEnter(), "into the old account's house");
            yield return Until(() => Playing && Housing.InsideHouse, 15);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("08-old-account-house");
            yield return Decorate();
            var ui = SidDecor.Ui; var shown = new List<string>();
            if (ui != null) foreach (var g in SidDecorUI.Groups) { if (g == "paint" || ui.TabOf(g) == null) continue; ui.SetGroup(g); yield return null; shown.AddRange(ui.ShownIds); }
            Check(ui != null && shown.Count == 0, "its Decorate inventory is empty" + (shown.Count > 0 ? " (" + string.Join(", ", shown) + ")" : ""));
            SidHome.Exit();
            yield return Until(() => Playing && !SidDecor.Active, 8);
            // new furniture can be bought, and survives the next load
            s.Add(Bought, 1);
            Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1.5f);
            Game.Continue(); yield return Until(() => Playing, 180); yield return new WaitForSecondsRealtime(1.5f);
            s = SidSave.State; home = Housing.Mine;
            Check(Playing && home != null && s.Count(Bought) == 1 && SidHomeReset.LastPlaced == 0 && SidHomeReset.LastBagged == 0 && home.ctx.items.Count == 4,
                "opened again, nothing is reset a second time: furniture bought since is still in the bag, the house still has its three pieces and its doormat");
            if (Playing) SidWorld.I.clockRunning = false;
        }

        // ------------------------------------------------------------ every house model
        IEnumerator Models(string ownLot)
        {
            if (!Playing || Housing.Mine == null) { Check(false, "a house to rebuild as the other models"); yield break; }
            var s = SidSave.State;
            if (s.Count(Bought) > 0) s.Add(Bought, -s.Count(Bought));
            // the order makes the furniture come along from a house whose rooms are elsewhere (the bed of a two-storey house
            // stands where a cottage has its kitchen)
            string[] order = { "house2", "house1", "house3", "sagebrook", "rosehip", "primrose" };
            var tried = new List<string>();
            foreach (var id in order.Concat(Housing.types.Select(t => t.id).Where(t => !order.Contains(t))))
            {
                var type = Housing.Type(id);
                if (type == null) { Info("no house model '" + id + "' in this town"); continue; }
                var own = Housing.Plot(ownLot);
                var lot = own != null && own.types.Contains(id) && own.Takes(type) ? own
                    : Housing.plots.FirstOrDefault(p => p != null && p.frame && p.arrive && p.types.Contains(id) && p.Takes(type) && p.InteriorFor(type.interior) != null);
                if (lot == null) { Check(false, type.label + ": a lot that takes it"); continue; }
                var before = Housing.Mine;
                string from = before != null ? before.type.label : "nothing";
                // a full-size cottage rebuilt as Primrose: a piece standing on the floor Primrose does without
                bool strip = id == "primrose" && before != null && installed != null && SidPlotInterior.Kind(before.type.interior) == SidPlotInterior.Cottage && !SidCottageShape.CutFor(before.type.id, out _, out _);
                if (strip) before.ctx.items.Add(SidHome.NewPlaced(before.ctx, Bought, new Vector3(-3.0f, 0, installed[SidHomeEssentials.LivingRoom(before.ctx.layout)].yMin + 0.8f), 0, "floor"));
                var h = Housing.TestModel(lot.id, id);
                yield return new WaitForSecondsRealtime(1.2f);
                Check(h != null && Housing.Mine == h && h.type.id == id, type.label + " stands on " + lot.id + " (rebuilt from " + from + ")");
                if (h == null) continue;
                tried.Add(id);
                if (strip)
                {
                    Check(!h.ctx.items.Any(p => p.item == Bought) && s.Count(Bought) == 1, "a sofa that stood on the floor Primrose does without is not left in the wall: it waits in the bag (" + s.Count(Bought) + ")");
                    if (s.Count(Bought) > 0) s.Add(Bought, -s.Count(Bought));
                }
                Model(h, type.label);
                var L = h.ctx.layout; int living = SidHomeEssentials.LivingRoom(L);
                if (SidPlotInterior.Kind(type.interior) == SidPlotInterior.Cottage && installed != null && living >= 0)
                {
                    bool small = SidCottageShape.CutFor(id, out _, out _);
                    Check(small ? L.rooms[living].height < installed[living].height - 0.5f : Same(L.rooms[living], installed[living]),
                        type.label + ": its living room is " + (small ? "the smaller one" : "the full-size one, as before") + " (" + R(L.rooms[living]) + ")");
                    for (int i = 0; i < L.rooms.Count && i < installed.Length; i++)
                        if (i != living) Check(Same(L.rooms[i], installed[i]), type.label + ": its " + L.roomNames[i] + " is as installed");
                    var front = h.plot.frame.Find("Colliders").GetComponentsInChildren<BoxCollider>(true).Where(b => b.enabled).Min(b => h.plot.frame.InverseTransformPoint(b.transform.TransformPoint(b.center)).z - b.size.z / 2);
                    Check(Mathf.Abs(front - (L.rooms[living].yMin - 0.15f)) < 0.05f, type.label + ": its front wall stands at the front of that room (z " + F(front) + ")");
                }
                if (id == "sagebrook")
                {
                    Check(Housing.TestEnter(), "into Sagebrook Cottage");
                    yield return Until(() => Playing && Housing.InsideHouse, 15);
                    yield return new WaitForSecondsRealtime(1.5f);
                    var view = SidRoomView.Of(h.ctx);
                    Check(view && view.Current == living && Same(view.CurrentRect, installed[living]), "Sagebrook's view shows its full-size living room");
                    yield return Shot("09-sagebrook-living-room");
                    Check(Housing.TestExit(), "and out again");
                    yield return Until(() => Playing && !Housing.InsideHouse, 15);
                    yield return new WaitForSecondsRealtime(1);
                }
            }
            Check(Housing.types.All(t => tried.Contains(t.id)), "every house model in the game was checked (" + string.Join(", ", tried) + ")");
            // the last one is Primrose again: its own living room is back
            var last = Housing.Mine;
            if (last != null && last.type.id == "primrose")
            {
                Check(Housing.TestEnter(), "into Primrose Cottage, rebuilt after the other models");
                yield return Until(() => Playing && Housing.InsideHouse, 15);
                yield return new WaitForSecondsRealtime(1.5f);
                var view = SidRoomView.Of(last.ctx); int living = SidHomeEssentials.LivingRoom(last.ctx.layout);
                Check(view && view.Current == living && installed != null && view.CurrentRect.height < installed[living].height - 0.5f, "its view shows the smaller living room again");
                yield return Shot("10-primrose-again");
            }
        }
    }
}
