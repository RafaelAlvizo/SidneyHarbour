using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Focused housing acceptance tour; always uses SidSave's isolated audit directory.</summary>
    public sealed class SidNeighborhoodAudit : MonoBehaviour
    {
        const string Flag = "-sidneyNeighborhoodAudit";
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors; bool finished;
        SidGame Game => SidGame.I;
        SidHousing Housing => SidHousing.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains(Flag)) new GameObject("Neighborhood acceptance tour").AddComponent<SidNeighborhoodAudit>();
        }
        void Awake()
        {
            folder = Path.Combine(SidSave.ReportsDir, "TownOverhaul", "housing");
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            Write("START neighborhood acceptance; isolated save directory: " + SidSave.Dir);
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message.Split('\n')[0]);
        }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Until(Func<bool> predicate, float seconds = 15)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(420);
            if (!finished) { Check(false, "housing tour completes in seven minutes"); Finish(); }
        }
        void Finish()
        {
            finished = true;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        string Signature() => string.Join(";", SidSave.State.neighbors.Select(n => n.plotId + ":" + n.type + ":" + n.ownerId).OrderBy(s => s, StringComparer.Ordinal));

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            if (!Housing || !Housing.Ready) { Check(false, "housing installer data exists"); Finish(); yield break; }
            var choices = new List<string>();
            int reusedMailboxCases = 0;
            for (int adventure = 0; adventure < 3; adventure++)
            {
                if (Game.Started) { Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1); }
                Game.NewGame("Neighborhood " + adventure, new SidLook { modelId = SidLooks.DefaultModel });
                yield return Until(() => Playing, 30);
                Check(Playing, "fresh adventure " + adventure + " reaches play");
                if (!Playing) break;
                SidWorld.I.clockRunning = false; SidSave.State.minutes = 11 * 60;
                var plots = Housing.plots;
                Check(plots.Count >= 10, "expanded residential set contains at least ten valid lots (" + plots.Count + ")");
                Check(Housing.Neighborhood && plots.All(p => Housing.IsFree(p.id)), "every valid lot is available before choosing");
                Check(Housing.StandingHouseCount == 0 && plots.All(p => !p.existingHouse || !p.existingHouse.activeSelf), "managed neighborhood starts without houses");
                Check(Housing.OrdinaryHomesVisible == 0, "all ordinary residential homes, including constrained nonselectable properties, start hidden");
                Check(plots.All(p => p.frame && p.arrive && Housing.TypesFor(p).Count > 0), "every available lot has an interior and at least one fitting house");
                Check(plots.All(p => Housing.TypesFor(p).Any(t => Housing.CostFor(t, p) == 0)), "welcome deed affords a house on every plot");
                Check(SidQuests.Current().title == "A place to call home", "first objective guides the player to a plot");
                if (choices.Count == 0)
                {
                    var residential = plots.Where(p => p.existingHouse).ToList();
                    choices.Add(plots[0].id);
                    choices.Add(residential.Count > 0 ? residential[residential.Count / 2].id : plots[plots.Count / 2].id);
                    choices.Add(residential.Count > 0 ? residential[residential.Count - 1].id : plots[plots.Count - 1].id);
                }
                var plot = Housing.Plot(choices[adventure]);
                var authoredMailbox = Housing.AuthoredMailbox(plot);
                int mailboxVisualsBefore = authoredMailbox ? MailboxVisualsNear(authoredMailbox.position) : 0;
                if (authoredMailbox) reusedMailboxCases++;
                SidPlayer.I.Teleport(plot.World(0, plot.size.y / 2 + 1.2f, plot.groundY + .05f), plot.yaw + 180);
                yield return new WaitForSecondsRealtime(.8f);
                var view = Housing.View(plot);
                Check(view && view.prompt.Available, "lot " + plot.id + " exposes the real E interaction");
                Game.Interact(view.prompt); yield return Until(() => SidHousingClaim.IsOpen, 3);
                Check(SidHousingClaim.IsOpen && view.selected, "preview highlights the selected lot");
                if (adventure == 0) yield return Capture("01-empty-preview", plot);
                SidHousingClaim.Current?.Abort(); yield return Until(() => !SidHousingClaim.IsOpen && Playing, 3);
                Check(Housing.Owned == null && Housing.IsFree(plot.id) && Housing.ResidentCount == 0 && !view.selected, "cancel leaves ownership and neighborhood unchanged");
                var walkingNpc = SidNPC.All.FirstOrDefault(n => n && !n.atHome && n.agent && n.agent.enabled && n.agent.isOnNavMesh && n.transform.position.y > -5 && n.body && !n.body.Sitting);
                Vector3 oldNpcPosition = walkingNpc ? walkingNpc.transform.position : Vector3.zero;
                bool npcHadPath = walkingNpc && walkingNpc.agent.hasPath;
                bool npcWasStopped = walkingNpc && walkingNpc.agent.isStopped;
                Vector3 npcDestination = walkingNpc ? walkingNpc.agent.destination : Vector3.zero;
                bool npcPlaced = false;
                if (adventure == 0 && walkingNpc)
                {
                    npcPlaced = SidNavMesh.PlaceAgent(walkingNpc.agent, plot.World(0, 0), 1);
                    Check(npcPlaced && plot.Contains(walkingNpc.transform.position), "walking NPC can enter a vacant lawn before selection");
                    if (npcPlaced) { walkingNpc.agent.ResetPath(); walkingNpc.agent.isStopped = true; }
                }
                var parkedCar = SidVehicle.Player;
                var carPlot = plots.First(p => p.id != plot.id);
                Vector3 carHome = parkedCar ? parkedCar.transform.position : Vector3.zero;
                if (adventure == 0 && parkedCar)
                {
                    parkedCar.Stage(carPlot.World(0, 0, carPlot.groundY + .5f), carPlot.yaw);
                    Check(carPlot.Contains(parkedCar.transform.position), "player car is parked on a different vacant lot before confirmation");
                }
                int coinsBefore = SidSave.State.coins;
                Game.Interact(view.prompt); yield return Until(() => SidHousingClaim.IsOpen, 3);
                Check(SidHousingClaim.Current && SidHousingClaim.Current.TestConfirm(), "confirm uses the actual house-selection action");
                yield return Until(() => Playing && !Housing.Building && Housing.Mine != null, 15);
                Check(Housing.Owned != null && Housing.Owned.plotId == plot.id && SidSave.State.activeHome == plot.id, "chosen lot is the permanent active home: " + plot.id);
                Check(Housing.Owned != null && Housing.Type(Housing.Owned.type).price == Housing.TypesFor(plot).Min(t => t.price) && SidSave.State.coins == coinsBefore,
                    "real selector defaults to this plot's cheapest fitting cottage and the welcome deed pays in full");
                if (adventure == 0)
                {
                    Check(parkedCar && !plots.Any(p => p.Contains(parkedCar.transform.position, .5f))
                        && Vector3.Distance(parkedCar.transform.position, carHome) < 2,
                        "parked player car returns to its safe cottage parking before other lots fill");
                    Check(walkingNpc && npcPlaced && !plot.Contains(walkingNpc.transform.position, -.2f) && walkingNpc.agent.isOnNavMesh,
                        "NPC inside a vacant lot is relocated to navigable pavement before houses appear");
                    if (walkingNpc)
                    {
                        SidNavMesh.PlaceAgent(walkingNpc.agent, oldNpcPosition);
                        walkingNpc.agent.isStopped = npcWasStopped;
                        if (npcHadPath) walkingNpc.agent.SetDestination(npcDestination);
                    }
                }
                Check(Housing.ResidentCount == plots.Count - 1 && Housing.StandingHouseCount == plots.Count, "every other lot has exactly one resident house");
                Check(Housing.neighborhoodBackdropHomes.All(go => !go || go.activeSelf), "constrained residential properties return only after confirmation");
                Check(SidSave.State.neighbors.Select(n => n.plotId).Distinct().Count() == Housing.ResidentCount, "resident lot assignments are unique");
                Check(!Housing.TestClaim(choices[(adventure + 1) % choices.Count], ""), "a confirmed home cannot silently move to another lot");
                Check(Housing.HouseMailbox, "the selected home keeps its mailbox");
                if (authoredMailbox) CheckReusedMailbox(authoredMailbox, mailboxVisualsBefore, "confirmation");
                Check(Housing.Mine != null && Housing.Mine.root.GetComponent<UnityEngine.AI.NavMeshObstacle>(), "player house carves its footprint for NPC navigation");
                yield return Until(() => GateBlockers(plot).Count == 0, 4); // let a passing pedestrian or car clear the approach
                var gateBlockers = GateBlockers(plot);
                Check(gateBlockers.Count == 0, "player-width street-to-gate approach is clear, including merged fences and trees");
                foreach (var blocker in gateBlockers) Write("INFO gate blocker " + plot.id + ": " + blocker.transform.root.name + "/" + blocker.name + " bounds " + blocker.bounds);
                if (Housing.Mine == null) break;
                string signature = Signature(); int furniture = Housing.HouseContext.items.Count;
                Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(.8f);
                Game.Continue(); yield return Until(() => Playing, 30);
                Check(Housing.Mine != null && Housing.Owned.plotId == plot.id && Signature() == signature, "reload restores player and all resident assignments deterministically");
                Check(Housing.StandingHouseCount == plots.Count && Housing.HouseContext.items.Count == furniture, "reload introduces no duplicate houses or lost furniture");
                if (authoredMailbox) CheckReusedMailbox(authoredMailbox, mailboxVisualsBefore, "reload");
                Check(Housing.TestEnter(), "selected home front door opens"); yield return Until(() => Playing && Housing.InsideHouse, 5);
                Check(Housing.InsideHouse, "selected home's interior is reachable");
                Check(Housing.TestExit(), "selected home's exit opens"); yield return Until(() => Playing && !Housing.InsideHouse, 5);
                Check(!Housing.InsideHouse && Vector3.Distance(SidPlayer.I.transform.position, Housing.HouseOutside.position) < 1, "exit returns to the correct front path");
                yield return Capture("0" + (adventure + 2) + "-populated-" + plot.id, plot);
            }
            Check(reusedMailboxCases > 0, "acceptance tour exercises an existing property's authored mailbox");
            // An older save remains on the established-house flow, with its existing contents intact.
            if (Game.Started) { Game.QuitToMenu(); yield return new WaitForSecondsRealtime(.8f); }
            var legacy = new SidState { schema = 3, coins = 777 };
            legacy.Add("thread", 7); SidSave.State = legacy; SidSave.Save();
            Game.Continue(); yield return Until(() => Playing, 30);
            Check(!Housing.Neighborhood && SidSave.State.coins == 777 * SidEconomy.LegacyScale && SidSave.State.Count("thread") == 7, "legacy save loads without resetting inventory (its coins scaled once to the new economy) or opting into new housing");
            // (each lot keeps a resident's house: its NPC placeholder design where it has one, else its authored home)
            Check(Housing.plots.All(p => !p.existingHouse || p.existingHouse.activeSelf || Housing.NpcStanding(p.id) != null && Housing.NpcStanding(p.id) == Housing.NpcType(p)), "legacy save preserves a home on every authored residential lot");
            var oldPlots = Housing.plots.Where(p => !p.neighborhoodOnly).ToList();
            if (oldPlots.Count > 1)
            {
                Check(Housing.TestClaim(oldPlots[0].id, ""), "legacy first house can still be claimed");
                Check(Housing.TestClaim(oldPlots[1].id, ""), "legacy house-moving feature still works");
            }
            Check(errors == 0, "no Unity errors or exceptions during housing tour");
            Finish();
        }

        void CheckReusedMailbox(Transform authoredPost, int visualCountBefore, string stage)
        {
            var home = Housing.Mine;
            Check(authoredPost && authoredPost.gameObject.activeInHierarchy && MailboxVisualsNear(authoredPost.position) == visualCountBefore
                && home != null && !home.root.transform.Find("Your mailbox"), stage + " reuses the authored mailbox without adding a second visual");
            Check(authoredPost && home != null && home.mailbox && home.mailbox.transform.parent == home.root.transform
                && Vector3.Distance(home.mailbox.transform.position, authoredPost.position + Vector3.up) < .02f,
                stage + " keeps the retained mailbox with runtime-owned cleanup");
        }
        static int MailboxVisualsNear(Vector3 position)
        {
            int count = 0;
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if ((t.name != "mailbox_post" && t.name != "Your mailbox") || (t.position - position).sqrMagnitude > 9f || !t.GetComponentInChildren<Renderer>()) continue;
                bool nested = false;
                for (var parent = t.parent; parent; parent = parent.parent)
                    if (parent.name == "mailbox_post" || parent.name == "Your mailbox") { nested = true; break; }
                if (!nested) count++;
            }
            return count;
        }

        static HashSet<Collider> GateBlockers(SidHousePlot plot)
        {
            var player = SidPlayer.I; var controller = player.GetComponent<CharacterController>();
            float radius = controller.radius + controller.skinWidth;
            // The controller can step over ground and curbs. Test the non-steppable portion of its
            // real width/height; never exclude Ground_ meshes, which also contain solid pickets.
            float foot = plot.groundY + .04f;
            float lower = foot + controller.stepOffset + radius;
            float upper = Mathf.Max(lower, foot + controller.height - radius);
            var blocked = new HashSet<Collider>();
            foreach (float side in new[] { -.12f, 0, .12f })
            {
                var from = plot.World(side, plot.size.y / 2 + 3, lower);
                var to = plot.World(side, plot.size.y / 2 - .5f, lower);
                var vertical = Vector3.up * (upper - lower);
                foreach (var hit in Physics.CapsuleCastAll(from, from + vertical, radius, -plot.Forward, 3.5f,
                    ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore))
                    if (hit.collider && hit.collider.transform != player.transform && !hit.collider.transform.IsChildOf(player.transform)) blocked.Add(hit.collider);
                // Casts can omit initial overlaps. Check both ends so an embedded trunk cannot pass.
                foreach (var at in new[] { from, to })
                    foreach (var collider in Physics.OverlapCapsule(at, at + vertical, radius,
                        ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore))
                        if (collider && collider.transform != player.transform && !collider.transform.IsChildOf(player.transform)) blocked.Add(collider);
            }
            return blocked;
        }

        IEnumerator Capture(string name, SidHousePlot plot)
        {
            // The audit renders an exact pose. Gameplay shot easing and the chooser's card offset
            // must not turn visual evidence into a partially settled transition frame.
            var rig = SidCamera.I; var cam = rig.cam;
            bool wasEnabled = rig.enabled; var mode = rig.mode;
            var position = cam.transform.position; var rotation = cam.transform.rotation; float fov = cam.fieldOfView;
            var previous = cam.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(1600, 900, 24, RenderTextureFormat.ARGB32);
            Texture2D image = null;
            try
            {
                var at = plot.World(plot.size.x * .12f, plot.size.y / 2 + 11, plot.groundY + 14);
                var look = plot.World(0, -.7f, plot.groundY + 2.8f);
                rig.enabled = false;
                cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at)); cam.fieldOfView = 55;
                yield return null; // give visibility/LOD components one frame at the final camera pose
                cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
                image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); image.Apply();
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = previous; RenderTexture.active = active;
                cam.transform.SetPositionAndRotation(position, rotation); cam.fieldOfView = fov;
                rig.mode = mode; rig.enabled = wasEnabled;
                RenderTexture.ReleaseTemporary(rt); if (image) Destroy(image);
            }
        }
    }
}
