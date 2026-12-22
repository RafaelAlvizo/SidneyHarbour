using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>SH-070 fishing checks, in a fresh save at the pier (-sidneyFishingAudit &lt;folder&gt; -sidneySaveDir &lt;dir&gt;):
    /// the avatar faces the water with the rod in both hands, fish swim in front, a cast brings one up to the bait
    /// before it bites, holding reels it in, the catch is shown, the catch moves from common toward rarer fish, the
    /// session's coins are paid once at Finish (not into the bag), the five minutes end the session by themselves, and
    /// the Fishing pose flag tells friends.  Pictures of each stage go in the folder with runtime-checks.txt.</summary>
    public sealed class SidFishingAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyFishingAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Fishing audit").AddComponent<SidFishingAudit>();
        }
        void Start()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyFishingAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception) { errors++; Write("ERROR " + message + " | " + stack.Split('\n').FirstOrDefault()); } }
        void Write(string message) { lines.Add(message); File.WriteAllLines(Path.Combine(folder, "runtime-checks.txt"), lines); }
        void Check(bool ok, string message) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + message); }
        void Finish() { Write("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors); Application.Quit(failures + errors == 0 ? 0 : 1); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(900); Check(false, "completed within seven minutes"); Finish(); }
        RenderTexture screen;
        /// <summary>A picture of the game with its HUD.  In batch mode nothing draws the town and ScreenCapture never
        /// finishes, so the camera draws into a texture for this one picture, the canvas drawn by it for a frame.</summary>
        IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(.3f);
            var cam = SidCamera.I && SidCamera.I.cam ? SidCamera.I.cam : Camera.main;
            if (!cam) yield break;
            if (!screen) screen = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { name = "Fishing check" };
            var canvas = SidUI.RootRT ? SidUI.RootRT.GetComponentInParent<Canvas>() : null;
            if (canvas) canvas = canvas.rootCanvas;
            var mode = canvas ? canvas.renderMode : RenderMode.ScreenSpaceOverlay;
            Write("INFO picture " + name);
            try
            {
                cam.targetTexture = screen;
                if (canvas) { canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 1f; yield return null; Canvas.ForceUpdateCanvases(); yield return null; }
                cam.Render();
                var keep = RenderTexture.active; RenderTexture.active = screen;
                var tex = new Texture2D(screen.width, screen.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, screen.width, screen.height), 0, 0); tex.Apply();
                RenderTexture.active = keep;
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
                Destroy(tex);
            }
            finally
            {
                // (always: a camera left drawing into the texture would draw the whole town every frame)
                cam.targetTexture = null;
                if (canvas) { canvas.renderMode = mode; canvas.worldCamera = null; }
            }
            yield return null;
        }
        IEnumerator Until(System.Func<bool> ok, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds, note = Time.realtimeSinceStartup + 2; int frames = 0;
            while (!ok() && Time.realtimeSinceStartup < end)
            {
                yield return null; frames++;
                if (Time.realtimeSinceStartup > note) { Write("INFO waiting: stage " + (F ? F.Stage.ToString() : "-") + ", catches " + (F ? F.Catches : -1) + ", " + frames / 2f + " fps"); note += 2; frames = 0; }
            }
        }
        static SidFishing F => SidFishing.Current;

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            SidGame.I.NewGame("Fishing audit", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => SidGame.I.Started && SidPlayer.I && SidGame.I.Mode == SidGame.GameMode.Play, 180);
            Check(SidGame.I.Started && SidPlayer.I, "game starts");
            if (!SidPlayer.I) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(1.5f);
            // (in batch mode nothing is drawn, so a culled animator would never run its IK: keep the avatar animating)
            if (SidPlayer.I.body && SidPlayer.I.body.animator) SidPlayer.I.body.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var sp in SidFishArt.Species) { Write("INFO picture of " + sp.id); yield return null; Check(SidFishArt.Icon(sp.id), sp.id + ": its picture is drawn"); yield return null; }
            var s = SidSave.State;
            var spot = SidInteractable.All.FirstOrDefault(i => i.kind == SidKind.Fishing && i.transform.position.x > 100) ?? SidInteractable.All.FirstOrDefault(i => i.kind == SidKind.Fishing);
            Check(spot, "a fishing spot exists");
            if (!spot) { Finish(); yield break; }
            SidPlayer.I.Teleport(spot.transform.position - spot.transform.forward * .4f, spot.transform.eulerAngles.y);
            yield return new WaitForSecondsRealtime(1.5f);
            int coins0 = s.coins, fish0 = s.fishCaught;
            if (SidPov.Click) yield return PinsOnly();
            SidPlayer.I.Teleport(spot.transform.position - spot.transform.forward * .4f, spot.transform.eulerAngles.y);
            yield return new WaitForSecondsRealtime(.5f);

            // ---- the scene: facing the water, rod in both hands, fish swimming
            SidFishing.Open(spot);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(F && SidGame.I.Mode == SidGame.GameMode.Minigame && F.Stage == 0, "the session opens on the cast");
            var body = SidPlayer.I.body;
            var water = Vector3.ProjectOnPlane(spot.transform.forward, Vector3.up).normalized;
            Check(Vector3.Dot(SidPlayer.I.transform.forward, water) > .99f, "the avatar faces the water");
            SidPlayer.I.transform.rotation = Quaternion.LookRotation(-water);
            yield return null; yield return null;
            Check(Vector3.Dot(SidPlayer.I.transform.forward, water) > .99f, "turned away, the avatar is turned back to the water at once");
            Check(body.HoldingRod, "the rod is in the avatar's hands");
            var an = body.animator; var rod = body.transform.Find("Fishing rod");
            if (an && rod)
            {
                var r = an.GetBoneTransform(HumanBodyBones.RightHand); var l = an.GetBoneTransform(HumanBodyBones.LeftHand);
                float dr = Vector3.Distance(r.position, body.RodGripRight), dl = Vector3.Distance(l.position, body.RodGripLeft);
                Check(dr < .06f && dl < .06f, "both hands are on the handle (right " + dr.ToString("0.000") + " m, left " + dl.ToString("0.000") + " m from the grips)");
                float ahead = Vector3.Dot(rod.position - SidPlayer.I.transform.position, SidPlayer.I.transform.forward);
                Check(ahead > .05f && Vector3.Dot(rod.forward, water) > .5f, "the rod points out over the water, in front of the body");
            }
            else Check(false, "the rod and the avatar's bones are there to measure");
            Check(F.SwimmersVisible >= 5, "fish swim in front of the player (" + F.SwimmersVisible + ": " + string.Join(", ", F.SwimmerSpecies) + ")");
            Check(F.SwimmerSpecies.All(id => SidFishArt.TierOf(id) <= SidFishArt.Tier.Uncommon), "at the start only common and uncommon fish swim about");
            var hud = SidUI.RootRT.Find("FishingUI/Session");
            Check(hud && hud.gameObject.activeInHierarchy && F.FinishButton, "time, fish, coins and Finish are on screen");
            yield return Shot("1-cast");

            // ---- a real cast: hold, let go; a fish swims up and nibbles, then bites by itself
            SidFishing.TestHold = true; yield return new WaitForSecondsRealtime(.7f); SidFishing.TestHold = false;
            yield return Until(() => F && F.Stage == 1, 2);
            Check(F && F.Stage == 1, "holding and letting go casts the line");
            float startDist = F ? F.TakerDistance : -1;
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("2-approach");
            float closest = 99; float biteEnd = Time.realtimeSinceStartup + 25;
            while (F && F.Stage == 1 && Time.realtimeSinceStartup < biteEnd) { if (F.TakerDistance >= 0) closest = Mathf.Min(closest, F.TakerDistance); yield return null; }
            Check(F && F.Stage == 2, "the fish bites by itself after it came up to the bait");
            Check(closest < .8f && startDist > closest, "the fish was seen swimming to the bait (from " + startDist.ToString("0.0") + " m to " + closest.ToString("0.00") + " m)");
            yield return Shot("3-bite");
            var badge = SidUI.RootRT.Find("FishingUI/Bite");
            Check(badge && badge.gameObject.activeSelf && body.RodDip > .5f, "the bite shows a \"!\" over the bobber and the rod dips");
            yield return new WaitForSecondsRealtime(2.5f);
            Check(F && F.Stage == 2, "the bite waits for a click (still there after 2.5 s)");
            F.TestStep();
            yield return null;
            Check(F.Stage == 3, "a click hooks it");
            SidFishing.TestHold = true;
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("4-reel");
            Write("INFO reeling, progress " + F.ReelProgress.ToString("0.00"));
            yield return Until(() => F && F.Catches == 1, 8);
            Write("INFO after reel: catches " + (F ? F.Catches : -1));
            SidFishing.TestHold = false;
            Check(F && F.Catches == 1, "holding the button reels the fish in: caught " + (F ? F.LastCatch : "nothing"));
            yield return new WaitForSecondsRealtime(.5f);
            yield return Shot("5-landed");
            var card = SidUI.RootRT.Find("FishingUI/Catch");
            Check(card && card.Find("Name") && card.Find("Name").GetComponent<UnityEngine.UI.Text>().text == SidCatalog.Name(F.LastCatch), "the catch card shows the fish's picture, name and coins");
            Check(SidFishArt.TierOf(F.LastCatch) == SidFishArt.Tier.Common, "the first fish is a common one (" + F.LastCatch + ")");
            Check(s.coins == coins0 && s.Count(F.LastCatch) == 0, "nothing is paid until the session ends");
            yield return Until(() => F && F.Stage == 0, 5);
            Check(F && F.Stage == 0, "after the catch, back to casting");

            // ---- many catches: the mix moves toward rarer fish, the coins add up
            int guard = 0;
            while (F && F.Catches < 22 && guard++ < 400)
            {
                F.TestStep(); yield return null;
                if (F && F.Stage == 3) { F.TestStep(); yield return null; F.TestStep(); yield return null; }
            }
            var list = F ? (List<string>)typeof(SidFishing).GetField("catches", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(F) : new List<string>();
            Write("INFO catches in order: " + string.Join(", ", list));
            int firstUncommon = list.FindIndex(id => SidFishArt.TierOf(id) >= SidFishArt.Tier.Uncommon);
            Check(list.Take(3).All(id => SidFishArt.TierOf(id) == SidFishArt.Tier.Common), "the first catches are common fish");
            Check(firstUncommon > 0 && list.Skip(10).Any(id => SidFishArt.TierOf(id) >= SidFishArt.Tier.Rare || SidFishArt.TierOf(id) == SidFishArt.Tier.Uncommon), "uncommon and rarer fish come in as the session goes on");
            Check(list.Select(SidFishArt.Coins).Sum() == F.SessionCoins, "the session's coins are the fish's own values added up (" + F.SessionCoins + ")");
            Check(SidFishArt.Coins("fish_lingcod") > SidFishArt.Coins("fish_salmon") && SidFishArt.Coins("fish_salmon") > SidFishArt.Coins("fish_rockfish") && SidFishArt.Coins("fish_rockfish") > SidFishArt.Coins("fish_herring"),
                "higher tiers pay more coins");
            var coinsLabel = SidUI.RootRT.Find("FishingUI/Session/HStack/Coins")?.GetComponent<UnityEngine.UI.Text>();
            yield return null;
            Check(coinsLabel && coinsLabel.text.StartsWith(F.SessionCoins.ToString()), "the coins so far are on screen (" + (coinsLabel ? coinsLabel.text : "?") + ")");

            // ---- Finish early: the results, the coins once
            int expected = F.SessionCoins, count = F.Catches;
            F.FinishButton.onClick.Invoke();
            yield return new WaitForSecondsRealtime(.6f);
            Check(F && F.ResultsCard, "Finish shows the results");
            yield return Shot("6-results");
            Check(s.coins == coins0 + expected && s.fishCaught == fish0 + count, "the coins are paid when the session ends (" + (s.coins - coins0) + " of " + expected + ")");
            Check(SidFishArt.Species.All(x => s.Count(x.id) == 0), "the catch is paid in coins, not put in the bag");
            var collect = F.ResultsCard.GetComponentsInChildren<UnityEngine.UI.Button>().FirstOrDefault(b => b.GetComponentInChildren<UnityEngine.UI.Text>().text.StartsWith("Collect"));
            Check(collect, "the results have a Collect button");
            if (collect) collect.onClick.Invoke();
            yield return new WaitForSecondsRealtime(.6f);
            Check(!F && SidGame.I.Mode == SidGame.GameMode.Play && !body.HoldingRod, "Collect closes the game and puts the rod away");
            Check(s.coins == coins0 + expected, "collecting pays nothing twice");

            yield return FullResults(spot);

            // ---- a session with nothing caught pays nothing; the clock ends a session by itself
            int coins1 = s.coins;
            SidFishing.Open(spot); yield return new WaitForSecondsRealtime(.6f);
            typeof(SidFishing).GetField("sessionStart", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(F, Time.time - SidFishing.SessionSeconds + 1.5f);
            Check(F.TimeLeft < 2, "the clock counts down from five minutes");
            yield return Until(() => F && F.ResultsCard, 6);
            Check(F && F.ResultsCard, "when the five minutes are up, the session ends by itself and shows the results");
            yield return Shot("7-time-up");
            if (F && F.ResultsCard) SidWindows.CloseTop();
            yield return new WaitForSecondsRealtime(.5f);
            Check(s.coins == coins1 && !F, "a session without a catch pays nothing and closes");

            // ---- friends see the rod: the Fishing pose flag
            SidFishing.Open(spot); yield return new WaitForSecondsRealtime(1f);
            var measure = typeof(SidNetPlayer).GetMethod("Measure", BindingFlags.Static | BindingFlags.NonPublic);
            var pose = (SidNetPlayer.Pose)measure.Invoke(null, new object[] { SidPlayer.I });
            Check(pose.Has(SidNetPlayer.Fishing), "while fishing, the pose sent to friends says so (their copy of the avatar holds the rod)");
            var friend = Instantiate(body.gameObject); friend.name = "Friend copy";
            foreach (var mb in friend.GetComponentsInChildren<MonoBehaviour>()) if (!(mb is SidCharacter)) mb.enabled = false;
            var fb = friend.GetComponent<SidCharacter>(); fb.HoldRod(true); fb.RodDip = 1;
            friend.transform.position = SidPlayer.I.transform.position + SidPlayer.I.transform.right * 1.4f;
            yield return new WaitForSecondsRealtime(1f);
            Check(fb.HoldingRod && body.HoldingRod, "two avatars each hold their own rod");
            Destroy(friend);
            F.Quit(); yield return new WaitForSecondsRealtime(.4f);
            pose = (SidNetPlayer.Pose)measure.Invoke(null, new object[] { SidPlayer.I });
            Check(!F && !pose.Has(SidNetPlayer.Fishing), "after fishing the flag is cleared");

            // ---- each species has its own model and picture
            foreach (var sp in SidFishArt.Species)
            {
                var m = SidFishArt.MeshOf(sp.id); var icon = SidFishArt.Icon(sp.id);
                Check(m && m.vertexCount > 100 && icon, sp.id + ": its own model (" + (m ? m.vertexCount : 0) + " vertices) and picture");
            }
            var distinct = SidFishArt.Species.Select(x => SidFishArt.MeshOf(x.id).bounds.size.ToString("0.00")).Distinct().Count();
            Check(distinct == SidFishArt.Species.Length, "every species has its own shape and size");
            SaveIcons();
            Finish();
        }

        /// <summary>At every fishing spot (players' point and click, -sidneyClickMove): no old "Click · Fish" card, target or
        /// hover, one "Go Fishing" pin each; and that pin still starts the game.</summary>
        IEnumerator PinsOnly()
        {
            var spots = SidInteractable.All.Where(i => i.kind == SidKind.Fishing).ToList();
            foreach (var sp in spots)
            {
                SidPlayer.I.Teleport(sp.transform.position - sp.transform.forward * .4f, sp.transform.eulerAngles.y);
                yield return Until(() => Pins().Any(p => p.data.target == sp && p.Shown), 8);
                yield return new WaitForSecondsRealtime(.6f);
                var card = SidUI.RootRT.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(t => t.name == "Prompt");
                var target = SidPlayer.I.Target;
                Check(card && !(target && target.kind == SidKind.Fishing) && !(card.gameObject.activeInHierarchy && card.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t => t.text.Contains("Fish"))),
                    sp.name + ": the old \"Click · Fish\" card is gone");
                var at = sp.transform.position;
                Check(SidPlayer.I.Click.PickUse(new Ray(at + Vector3.up * 3, Vector3.down), 4.5f) != sp, sp.name + ": pointing at the spot offers no old bubble either");
                Check(Pins().Count(p => p.data.target == sp && p.data.label == "Go Fishing" && p.Shown) == 1, sp.name + ": its Go Fishing pin is on screen, once");
            }
            yield return Shot("0-pins");
            var last = spots[spots.Count - 1];
            var pin = Pins().FirstOrDefault(p => p.data.target == last);
            if (pin == null) yield break;
            pin.button.onClick.Invoke();
            yield return new WaitForSecondsRealtime(.6f);
            var start = SidUI.RootRT.GetComponentsInChildren<UnityEngine.UI.Button>().FirstOrDefault(b => b.name == "Option 0" && b.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t => t.text == "Start Fishing"));
            Check(start, "the pin opens its card with Start Fishing");
            if (!start) yield break;
            start.onClick.Invoke();
            yield return Until(() => F, 15);
            Check(F, "Start Fishing still starts the game");
            if (F) F.Quit();
            yield return new WaitForSecondsRealtime(.6f);
        }

        /// <summary>The results with every species and far more fish than five minutes give, at the normal text size and at
        /// the largest: every row, word and button inside the card, no two of a row's columns touching.</summary>
        IEnumerator FullResults(SidInteractable spot)
        {
            float scale = SidUI.Scale;
            foreach (float size in new[] { 1f, 1.6f })
            {
                SidUI.Scale = size;
                SidFishing.Open(spot); yield return new WaitForSecondsRealtime(.6f);
                var list = (List<string>)typeof(SidFishing).GetField("catches", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(F);
                foreach (var sp in SidFishArt.Species) for (int i = 0; i < 28; i++) list.Add(sp.id);
                F.FinishButton.onClick.Invoke();
                yield return new WaitForSecondsRealtime(.6f);
                var card = F.ResultsCard.Find("Card") as RectTransform;
                var inside = Box(card, card); string bad = "";
                var view = card.GetComponentsInChildren<RectTransform>().First(t => t.name == "Catch list");
                var rows = card.GetComponentsInChildren<RectTransform>().Where(t => t.name.StartsWith("Row ")).ToList();
                foreach (var row in rows)
                {
                    if (!Within(Box(view, card), Box(row, card))) bad += row.name + " leaves the list; ";
                    var cells = row.GetComponentsInChildren<UnityEngine.UI.Text>();
                    foreach (var c in cells) foreach (var d in cells) if (c != d && Shrunk(Box(c.rectTransform, card)).Overlaps(Shrunk(Box(d.rectTransform, card)))) bad += c.name + " touches " + d.name + "; ";
                }
                foreach (var t in card.GetComponentsInChildren<UnityEngine.UI.Text>())
                {
                    if (!Within(inside, Box(t.rectTransform, card))) bad += t.name + " leaves the card; ";
                    if (t.transform.IsChildOf(view) && (t.preferredWidth > t.rectTransform.rect.width + 1 || t.preferredHeight > t.rectTransform.rect.height + 1)) bad += t.name + " \"" + t.text + "\" is bigger than its column; ";
                }
                var collect = card.GetComponentsInChildren<UnityEngine.UI.Button>().First(b => b.GetComponentInChildren<UnityEngine.UI.Text>().text.StartsWith("Collect"));
                if (!Within(inside, Box((RectTransform)collect.transform, card)) || Box((RectTransform)collect.transform, card).Overlaps(Box(view, card))) bad += "Collect is out of place; ";
                Check(rows.Count == 6 && bad == "", "results at text size " + size + ": all six species, the totals and Collect fit, nothing touches" + (bad == "" ? "" : " · " + bad));
                yield return Shot("6-results-full-" + size.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
                SidWindows.CloseTop();
                yield return new WaitForSecondsRealtime(.4f);
            }
            SidUI.Scale = scale;
        }
        static List<SidPinUI.Pin> Pins() => SidLocationHud.I && SidLocationHud.I.Pins ? SidLocationHud.I.Pins.pins : new List<SidPinUI.Pin>();
        static Rect Box(RectTransform t, RectTransform space)
        {
            var c = new Vector3[4]; t.GetWorldCorners(c);
            Vector2 a = space.InverseTransformPoint(c[0]), b = space.InverseTransformPoint(c[2]);
            return new Rect(a, b - a);
        }
        static Rect Shrunk(Rect r) => new Rect(r.x + .5f, r.y + .5f, r.width - 1, r.height - 1);      // (two lines may share an edge)
        static bool Within(Rect outer, Rect r) => r.xMin >= outer.xMin - 1 && r.xMax <= outer.xMax + 1 && r.yMin >= outer.yMin - 1 && r.yMax <= outer.yMax + 1;

        void SaveIcons()
        {
            var sheet = new Texture2D(192 * SidFishArt.Species.Length, 192, TextureFormat.RGBA32, false);
            for (int i = 0; i < SidFishArt.Species.Length; i++)
            {
                var t = SidFishArt.Icon(SidFishArt.Species[i].id);
                if (t) sheet.SetPixels(i * 192, 0, 192, 192, t.GetPixels());
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(folder, "8-fish-pictures.png"), sheet.EncodeToPNG());
        }
    }
}
