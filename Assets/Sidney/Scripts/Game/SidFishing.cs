using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Fishing off the wharf or the pier (SH-070): a relaxed session of up to five minutes, played with the mouse.
    /// The player's avatar stands at the rail facing the water, the rod in both hands, and fish swim about below.
    ///   cast    hold the button to fill the bar, let go to cast (as before)
    ///   wait    a fish notices the bait and swims up to it, nibbles once or twice: the player sees it coming
    ///   bite    the bobber goes under with a splash and a "!": click any time in the next eight seconds (early clicks
    ///           only get a friendly "not yet")
    ///   reel    hold the button (or keep clicking) to bring it in; letting go only pauses, nothing is lost
    ///   landed  the fish leaps out of the water and is held up; its picture, name, tier and coins are shown
    /// The catch moves from common fish toward uncommon, rare and prize ones as the session goes on, at random within
    /// that.  The coins add up on screen; at the end (time is up, or Finish whenever the player likes) a results card
    /// lists what was caught and the coins are paid into the player's own save once.  Each player fishes on their own
    /// machine with their own session; friends see the rod in their hands through the Fishing pose flag (SidNetPlayer).</summary>
    public class SidFishing : MonoBehaviour
    {
        public const float SessionSeconds = 300;
        /// <summary>The bite: how long the bobber stays under for a click (a comfortable window, no reflexes needed).</summary>
        public const float BiteWindow = 8f;

        enum Phase { Aim, Wait, Bite, Reel, Landed, Done }
        Phase phase;
        float power, timer, progress, sessionStart, tugAt, nextNibble, landedAt;
        int nibbles;
        bool pressedForCast, awarded, finishing;
        GameObject bobber, marker; LineRenderer line;
        RectTransform ui, hudCard, catchCard, results, biteBadge; Image powerFill, reelFill; Text label, timeText, coinsText, countText;
        Button finishButton;
        Vector3 waterDir, bobberHome;
        string catchId;
        readonly List<string> catches = new List<string>();
        readonly List<Swimmer> swimmers = new List<Swimmer>();
        Swimmer taker;
        GameObject leaping;

        sealed class Swimmer { public string id; public GameObject go; public Transform model; public Vector3 target; public float speed, phase, idleUntil; }

        public static void Open(SidInteractable spot) => new GameObject("Fishing").AddComponent<SidFishing>().Begin(spot.transform.forward);
        internal static void CastTowards(Vector3 direction) => new GameObject("Fishing").AddComponent<SidFishing>().Begin(direction);

        // ---- what Summer's tour reads to talk the player through a first catch (SidTutorial)
        /// <summary>The game being played right now (null: nobody is fishing).</summary>
        internal static SidFishing Current { get; private set; }
        /// <summary>0 aim, 1 waiting for a bite, 2 a bite, 3 reeling in (and the moment the fish is landed).</summary>
        internal int Stage => phase == Phase.Landed ? 3 : phase == Phase.Done ? 0 : (int)phase;
        internal int Catches => catches.Count;
        internal string LastCatch => catches.Count > 0 ? catches[catches.Count - 1] : null;
        internal int SessionCoins => catches.Sum(SidFishArt.Coins);
        internal float TimeLeft => Mathf.Max(0, SessionSeconds - (Time.time - sessionStart));
        internal float ReelProgress => progress;
        internal RectTransform PowerBar => ui ? (RectTransform)ui.Find("Power") : null;
        internal RectTransform ReelMeter => ui ? (RectTransform)ui.Find("Reel") : null;
        internal RectTransform ResultsCard => results;
        internal Button FinishButton => finishButton;
        /// <summary>Why the last try ended without a fish, and when (the tour's coach says it for a moment).</summary>
        internal string Miss { get; private set; }
        internal float MissAt { get; private set; }
        /// <summary>The fish swimming in front of the player right now (checks).</summary>
        internal int SwimmersVisible => swimmers.Count(s => s.go && s.go.activeInHierarchy);
        internal IEnumerable<string> SwimmerSpecies => swimmers.Where(s => s.go).Select(s => s.id);
        /// <summary>The fish on its way to the bait (checks: how close it is).</summary>
        internal float TakerDistance => taker != null && taker.go && bobber ? Vector3.Distance(Flat(taker.go.transform.position), Flat(bobber.transform.position)) : -1;
        /// <summary>Checks: hold the reel as a pressed mouse button would.</summary>
        internal static bool TestHold;
        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (!awarded && catches.Count > 0) Award(false);          // (never lose a session's coins, whatever ends it)
        }

        /// <summary>Checks: move on as the player's hands would (cast, the bite, hook it, land it).</summary>
        internal void TestStep()
        {
            switch (phase)
            {
                case Phase.Aim: power = .5f; CastNow(); break;
                case Phase.Wait: StartBite(); break;
                case Phase.Bite: Hook(); break;
                case Phase.Reel: progress = 1; break;
                case Phase.Landed: landedAt = -99; break;
            }
        }

        void Begin(Vector3 direction)
        {
            SidGame.I.SetMode(SidGame.GameMode.Minigame);
            Current = this;
            sessionStart = Time.time;
            var pl = SidPlayer.I;
            // face the water, and stay facing it for the whole session
            waterDir = direction; waterDir.y = 0; if (waterDir.sqrMagnitude < 0.1f) waterDir = Vector3.right;
            waterDir.Normalize();
            pl.transform.rotation = Quaternion.LookRotation(waterDir);
            pl.body.HoldRod(true);
            line = new GameObject("Line").AddComponent<LineRenderer>(); line.widthMultiplier = 0.007f; line.positionCount = 12;
            line.material = new Material(Shader.Find("Sprites/Default")); line.startColor = line.endColor = new Color(0.95f, 0.95f, 0.95f, 0.85f); line.enabled = false;
            bobber = BuildBobber(); bobber.SetActive(false);
            SidCamera.I.Shot(pl.transform.position - waterDir * 3.2f + Vector3.up * 2.4f + Vector3.Cross(Vector3.up, waterDir) * 1.2f, pl.transform.position + waterDir * 8, 50);
            BuildUI();
            for (int i = 0; i < 6; i++) swimmers.Add(NewSwimmer(PickSpecies(true), true));
            phase = Phase.Aim;
            Say(Aim);
        }

        static GameObject BuildBobber()
        {
            var root = new GameObject("Bobber");
            var top = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(top.GetComponent<Collider>());
            top.transform.SetParent(root.transform, false); top.transform.localScale = Vector3.one * .1f; top.transform.localPosition = Vector3.up * .03f;
            top.GetComponent<Renderer>().material.color = new Color(0.95f, 0.3f, 0.25f);
            var band = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(band.GetComponent<Collider>());
            band.transform.SetParent(root.transform, false); band.transform.localScale = new Vector3(.105f, .012f, .105f); band.transform.localPosition = Vector3.up * .03f;
            band.GetComponent<Renderer>().material.color = Color.white;
            return root;
        }

        // ---------------------------------------------------------------- the screen
        const string Aim = "Hold the mouse button to fill the bar, then let go to cast";

        void BuildUI()
        {
            ui = SidUI.New("FishingUI", SidUI.RootRT); ui.Fill();
            bool tour = SidTutorial.Active;
            // the instruction, at the bottom (on Summer's tour her coach gives it at the top: one voice at a time)
            // (the pop-ups in the location pins' style: a navy edge on its depth round their paper, Quicksand)
            var card = Plate(ui, "Help", SidPinUI.Paper);
            ((RectTransform)card.transform).At(new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(940, 74));
            if (tour) card.gameObject.SetActive(false);
            label = SidUI.Label(card.transform, "", 26, SidDesign.SecondaryBold, SidPinUI.Ink, TextAnchor.MiddleCenter); ((RectTransform)label.transform).Fill(14);
            // the cast bar
            var pb = SidDesign.Track(ui, "Power", SidPinUI.Blue, out powerFill);
            ((RectTransform)pb.transform).At(new Vector2(0.5f, 0), new Vector2(0, 136), new Vector2(520, 30));
            // the reel: a wide bar that fills while the button is held
            var reel = SidDesign.Track(ui, "Reel", SidDesign.Tertiary, out reelFill);
            ((RectTransform)reel.transform).At(new Vector2(0.5f, 0), new Vector2(0, 136), new Vector2(620, 44));
            var rl = SidUI.Label(reel.transform, "Reeling in", 22, SidDesign.SecondaryBold, SidPinUI.Ink, TextAnchor.MiddleCenter, "Words"); ((RectTransform)rl.transform).Fill();
            reel.gameObject.SetActive(false);
            // the session: time left, fish and coins so far, and Finish (top centre; under the tour's coach on the tour)
            var hud = Plate(ui, "Session", SidPinUI.Paper);
            hudCard = ((RectTransform)hud.transform).At(new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(760, 84));
            var row = SidUI.HStack(hudCard, 26, 0, TextAnchor.MiddleCenter); row.Place(Vector2.zero, Vector2.one, new Vector2(26, 8), new Vector2(-26, -8));
            timeText = SidUI.Label(row, "", 26, SidDesign.SecondaryBold, SidPinUI.Ink, TextAnchor.MiddleCenter, "Time"); ((RectTransform)timeText.transform).Size(210, 60);
            countText = SidUI.Label(row, "", 26, SidDesign.SecondaryBold, SidPinUI.Ink, TextAnchor.MiddleCenter, "Fish"); ((RectTransform)countText.transform).Size(130, 60);
            coinsText = SidUI.Label(row, "", 26, SidDesign.SecondaryBold, SidUI.Hex("#9A6A12"), TextAnchor.MiddleCenter, "Coins"); ((RectTransform)coinsText.transform).Size(150, 60);
            finishButton = SidDesign.Button(row, "Finish", Finish, SidDesign.ButtonKind.Secondary, 150, height: 58, type: SidDesign.Type.GeneralBold);
            if (tour) hud.gameObject.SetActive(false);
            // "!" over the bobber at a bite
            var badge = Plate(ui, "Bite", SidDesign.Tertiary);
            biteBadge = ((RectTransform)badge.transform).At(Vector2.zero, Vector2.zero, new Vector2(74, 74));
            var bl = SidUI.Label(badge.transform, "!", 50, SidDesign.PrimaryBold, Color.white, TextAnchor.MiddleCenter); ((RectTransform)bl.transform).Place(Vector2.zero, Vector2.one, new Vector2(0, 4), Vector2.zero);
            badge.gameObject.SetActive(false);
            RefreshHud();
        }

        /// <summary>A card in the location pins' style: the navy edge (its 6 px depth along the bottom) round a face of
        /// <paramref name="face"/>; what goes on it is added to the card itself (the face is its first child).</summary>
        static Image Plate(Transform parent, string name, Color face)
        {
            var edge = SidUI.Panel(parent, SidPinUI.Ink, SidUI.RoundLg, name);
            var inside = SidUI.Panel(edge.transform, face, SidUI.RoundLg, "Inside"); inside.raycastTarget = false;
            ((RectTransform)inside.transform).Place(Vector2.zero, Vector2.one, new Vector2(2, 6), new Vector2(-2, -2));
            return edge;
        }

        void Say(string text) { if (label) label.text = text; }

        void RefreshHud()
        {
            float left = TimeLeft;
            int m = Mathf.FloorToInt(Mathf.Ceil(left) / 60), s = Mathf.CeilToInt(left) % 60;
            timeText.text = "Time  " + m + ":" + s.ToString("00");
            // (the last half minute in a warm amber, never a flashing red)
            timeText.color = left <= 30 ? SidUI.Hex("#B4651C") : SidUI.Ink;
            countText.text = "Fish  " + catches.Count;
            coinsText.text = SessionCoins + " coins";
        }

        // ---------------------------------------------------------------- the loop
        void Update()
        {
            if (phase == Phase.Done) return;
            var pl = SidPlayer.I;
            if (!pl) { End(); return; }
            bool mouseFree = !SidWindows.HasOpen && !OverButton();
            bool press = (Input.GetMouseButton(0) && mouseFree) || Input.GetKey(KeyCode.Space) || TestHold;
            bool down = (Input.GetMouseButtonDown(0) && mouseFree) || Input.GetKeyDown(KeyCode.Space);
            if (results) return;
            if (Input.GetKeyDown(KeyCode.Escape)) { Finish(); return; }
            Swim();
            DrawLine();
            RefreshHud();
            // time is up: a fish on the line is still landed (a short grace), then the results
            if (TimeLeft <= 0 && !finishing && (phase == Phase.Aim || phase == Phase.Wait || Time.time - sessionStart > SessionSeconds + 20)) { Finish(); return; }
            switch (phase)
            {
                case Phase.Aim:
                    if (TimeLeft <= 0) break;
                    if (press) { pressedForCast = true; power = Mathf.PingPong(timer += Time.deltaTime * 0.8f, 1); SidUI.SetBar(powerFill, power); }
                    else if (pressedForCast) CastNow();
                    break;
                case Phase.Wait:
                    Approach();
                    if (down) { Say("Not yet. Wait until the bobber goes under"); Miss = null; }
                    break;
                case Phase.Bite:
                    timer -= Time.deltaTime;
                    BobberAt(-.11f + Mathf.Sin(Time.time * 16) * .02f);
                    PlaceBadge();
                    if (down) Hook();
                    else if (timer <= 0) Missed("It swam off. No worries, cast again!");
                    break;
                case Phase.Reel:
                    Reel(press, down);
                    break;
                case Phase.Landed:
                    Landing();
                    break;
            }
        }

        bool OverButton()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (!es || !es.IsPointerOverGameObject()) return false;
            return finishButton && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)finishButton.transform, Input.mousePosition, null);
        }

        void LateUpdate()
        {
            if (phase == Phase.Done || !SidPlayer.I) return;
            // the avatar faces the water the whole time (a gesture or a click elsewhere never turns them round)
            SidPlayer.I.transform.rotation = Quaternion.LookRotation(waterDir);
            var body = SidPlayer.I.body;
            if (body)
            {
                body.HoldRod(true);
                float dip = phase == Phase.Bite ? 1 : phase == Phase.Reel ? .55f + .3f * Mathf.Sin(Time.time * 9) * (Time.time < tugAt ? 1 : .2f) : 0;
                body.RodDip = Mathf.MoveTowards(body.RodDip, dip, Time.deltaTime * 4);
            }
        }

        void CastNow()
        {
            var pl = SidPlayer.I;
            pressedForCast = false; timer = 0;
            pl.body.Do(SidCharacter.Action.Cast);
            SidAudio.Play("cast", 0.7f);
            bobber.SetActive(true); line.enabled = true;
            bobberHome = Flat(pl.transform.position) + waterDir * (4.5f + power * 5.5f);
            BobberAt(0);
            SidAudio.PlayAt("splash", bobber.transform.position, .35f);
            Ripple(bobber.transform.position, .5f);
            ui.Find("Power").gameObject.SetActive(false);
            phase = Phase.Wait;
            // the fish that will take the bait: one already swimming if it is the right kind, else one coming in
            catchId = PickSpecies(false);
            taker = swimmers.FirstOrDefault(s => s.id == catchId && s.go);
            if (taker == null)
            {
                var old = swimmers.OrderByDescending(s => Vector3.Distance(Flat(s.go.transform.position), bobberHome)).First();
                Destroy(old.go); swimmers.Remove(old);
                taker = NewSwimmer(catchId, false, bobberHome + Quaternion.AngleAxis(Random.Range(-70, 70), Vector3.up) * waterDir * 5.5f);
                swimmers.Add(taker);
            }
            taker.speed = .7f; taker.idleUntil = 0;
            nibbles = Random.Range(1, 3); nextNibble = 0;
            Say("A fish is looking at your bait...");
        }

        /// <summary>The chosen fish swims up to the bait, circles it and nibbles: the player sees it coming.</summary>
        void Approach()
        {
            if (taker == null || !taker.go) { StartBite(); return; }
            var at = Flat(taker.go.transform.position);
            float d = Vector3.Distance(at, bobberHome);
            BobberAt(Mathf.Sin(Time.time * 2.2f) * .015f);
            if (d > .55f) { taker.target = bobberHome + (at - bobberHome).normalized * .3f; return; }
            taker.target = bobberHome + Quaternion.AngleAxis(Time.time * 60, Vector3.up) * Vector3.forward * .35f;
            Say("Here it comes... wait for the bobber to go under");
            if (Time.time < nextNibble) return;
            if (nibbles-- > 0)
            {
                nextNibble = Time.time + Random.Range(1.1f, 1.8f);
                StartCoroutine(Nibble());
                return;
            }
            StartBite();
        }

        System.Collections.IEnumerator Nibble()
        {
            SidAudio.PlayAt("water", bobber.transform.position, .25f);
            Ripple(bobber.transform.position, .35f);
            for (float t = 0; t < .35f && phase == Phase.Wait; t += Time.deltaTime) { BobberAt(-.04f * Mathf.Sin(t / .35f * Mathf.PI)); yield return null; }
        }

        void StartBite()
        {
            phase = Phase.Bite; timer = BiteWindow;
            SidAudio.Play("bite", 0.9f);
            SidAudio.PlayAt("splash", bobber.transform.position, .5f);
            Ripple(bobber.transform.position, .9f);
            biteBadge.gameObject.SetActive(true);
            Say("<b>A bite!</b>  Click now");
        }

        void PlaceBadge()
        {
            var cam = Camera.main; if (!cam || !biteBadge) return;
            var sp = cam.WorldToScreenPoint(bobber.transform.position + Vector3.up * .55f);
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)biteBadge.parent, sp, null, out var local);
            var pr = ((RectTransform)biteBadge.parent).rect;
            biteBadge.anchoredPosition = local - pr.min - biteBadge.sizeDelta / 2 + Vector2.up * 8 * Mathf.Abs(Mathf.Sin(Time.time * 6));
        }

        void Hook()
        {
            phase = Phase.Reel; progress = 0; tugAt = 0;
            biteBadge.gameObject.SetActive(false);
            ui.Find("Reel").gameObject.SetActive(true);
            SidAudio.Play("reel", 0.6f);
            Say("Hooked! Hold the mouse button to reel it in");
        }

        /// <summary>Hold (or keep clicking) to bring the fish in; the bigger the fish, the longer it takes.  A tug now
        /// and then pauses the reel for a moment; letting go only pauses it.  Nothing here can lose the fish.</summary>
        void Reel(bool press, bool down)
        {
            var tier = SidFishArt.TierOf(catchId);
            float seconds = tier == SidFishArt.Tier.Common ? 2.4f : tier == SidFishArt.Tier.Uncommon ? 3f : tier == SidFishArt.Tier.Rare ? 3.6f : 4.2f;
            bool tugging = Time.time < tugAt;
            if (!tugging && Random.value < Time.deltaTime * (.15f + .1f * (int)tier) && progress > .15f && progress < .85f)
            {
                tugAt = Time.time + .7f; SidAudio.PlayAt("splash", bobber.transform.position, .3f); Ripple(bobber.transform.position, .6f);
            }
            if (down) progress += .06f;
            if (press && !tugging) progress += Time.deltaTime / seconds;
            progress = Mathf.Clamp01(progress);
            SidUI.SetBar(reelFill, progress);
            var words = ui.Find("Reel/Words")?.GetComponent<Text>();
            if (words) words.text = tugging ? "It's pulling! Keep going" : press ? "Reeling in..." : "Hold the button to reel";
            Say(tugging ? "A strong one! Keep holding" : "Hold the mouse button to reel it in");
            if (Time.frameCount % 20 == 0 && press) SidAudio.Play("reel", .25f);
            // the fish and the bobber come in toward the rail
            var near = Flat(SidPlayer.I.transform.position) + waterDir * 2.2f;
            bobberHome = Vector3.Lerp(bobberHome, near, Time.deltaTime * (press ? .5f : .05f));
            BobberAt(-.06f + Mathf.Sin(Time.time * 12) * (tugging ? .05f : .015f));
            if (taker != null && taker.go) { taker.target = bobberHome; taker.speed = 2.5f; }
            if (progress >= 1) Land();
        }

        void Land()
        {
            phase = Phase.Landed; landedAt = Time.time;
            ui.Find("Reel").gameObject.SetActive(false);
            bobber.SetActive(false); line.enabled = false;
            var tier = SidFishArt.TierOf(catchId);
            // the fish leaves the water: the one that took the bait comes out as itself
            var from = taker != null && taker.go ? taker.go.transform.position : bobber.transform.position;
            if (taker != null) { Destroy(taker.go); swimmers.Remove(taker); taker = null; }
            leaping = SidFishArt.Spawn(catchId, null, false);
            leaping.transform.position = from;
            leapFrom = from;
            SidAudio.PlayAt("splash", from, .8f);
            Ripple(from, 1.1f);
            catches.Add(catchId);
            SidAudio.Play(tier >= SidFishArt.Tier.Rare ? "complete_cozy" : "success", tier >= SidFishArt.Tier.Rare ? .8f : .6f);
            SidAudio.Play("coin", .7f);
            SidPlayer.I.body.Do(tier >= SidFishArt.Tier.Rare ? SidCharacter.Action.Cheer : SidCharacter.Action.Clap);
            ShowCatch(catchId);
            if (!SidTutorial.Active) SidHUD.I.Toast(CatchLine(catchId), SidUI.Gold);      // (on the tour Summer says it)
            Say(CatchLine(catchId));
            // a new fish comes in to take its place
            swimmers.Add(NewSwimmer(PickSpecies(true), false));
        }
        Vector3 leapFrom;
        static string CatchLine(string id) => "You caught a " + SidCatalog.Name(id) + "!  +" + SidFishArt.Coins(id) + " coins";

        /// <summary>The landed fish arcs up out of the water to just in front of the avatar and is held there a moment,
        /// turning to show itself; then back to casting.</summary>
        void Landing()
        {
            float t = Time.time - landedAt;
            if (leaping)
            {
                var pl = SidPlayer.I.transform;
                var cam = SidCamera.I && SidCamera.I.cam ? SidCamera.I.cam.transform : pl;
                var hold = pl.position + Vector3.up * 1.45f * SidPlayer.I.body.Scale + pl.forward * .25f - Vector3.ProjectOnPlane(pl.position - cam.position, Vector3.up).normalized * .1f + Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized * .55f;
                float k = Mathf.Clamp01(t / .9f);
                var p = Vector3.Lerp(leapFrom, hold, Mathf.SmoothStep(0, 1, k)) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 1.4f;
                leaping.transform.position = p;
                leaping.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized) * Quaternion.Euler(Mathf.Sin(t * 9) * 12 * (1 - k * .6f), Mathf.Sin(t * 3) * 15, 0);
                float size = 1.7f + .25f * (int)SidFishArt.TierOf(catchId);
                leaping.transform.localScale = Vector3.one * size * Mathf.SmoothStep(.6f, 1, k);
            }
            if (catchCard) catchCard.localScale = Vector3.one * (1 + .08f * Mathf.Max(0, 1 - t * 3));
            if (t < 2.6f) return;
            if (leaping) Destroy(leaping);
            if (catchCard) Destroy(catchCard.gameObject);
            if (TimeLeft <= 0) { Finish(); return; }
            ToAim(null);
        }

        void ShowCatch(string id)
        {
            if (catchCard) Destroy(catchCard.gameObject);
            var tier = SidFishArt.TierOf(id);
            var card = Plate(ui, "Catch", SidPinUI.Paper);
            catchCard = ((RectTransform)card.transform).At(new Vector2(1, 0.5f), new Vector2(-40, 30), new Vector2(380, 360));
            var frame = SidUI.Panel(card.transform, Color.Lerp(SidFishArt.TierColour(tier), Color.white, .82f), SidUI.RoundLg, "Picture");
            ((RectTransform)frame.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -196), new Vector2(-24, -22));
            var pic = SidUI.Icon(frame.transform, SidUI.ItemIcon(id), Color.white, 170); ((RectTransform)pic.transform).Fill(6);
            var chip = SidUI.Panel(card.transform, SidFishArt.TierColour(tier), SidUI.Pill, "Tier");
            ((RectTransform)chip.transform).At(new Vector2(.5f, 1), new Vector2(0, -206), new Vector2(200, 36));
            var ct = SidUI.Label(chip.transform, SidFishArt.TierName(tier), 20, SidDesign.SecondaryBold, Color.white, TextAnchor.MiddleCenter); ((RectTransform)ct.transform).Fill();
            var name = SidUI.Label(card.transform, SidCatalog.Name(id), 30, SidDesign.PrimarySemiBold, SidUI.Hex("#1B283A"), TextAnchor.MiddleCenter, "Name");
            ((RectTransform)name.transform).Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(16, 70), new Vector2(-16, 118));
            var coins = SidUI.Label(card.transform, "+" + SidFishArt.Coins(id) + " coins", 28, SidDesign.SecondaryBold, SidUI.Hex("#9A6A12"), TextAnchor.MiddleCenter, "Coins");
            ((RectTransform)coins.transform).Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(16, 22), new Vector2(-16, 68));
            // a rare or prize fish: a ring of little stars round the card for a moment
            if (tier >= SidFishArt.Tier.Rare)
                for (int i = 0; i < 10; i++)
                {
                    var star = SidUI.Panel(card.transform, SidUI.Hex("#F6C94C"), SidUI.Round, "Star");
                    float a = i * Mathf.PI * 2 / 10;
                    ((RectTransform)star.transform).At(new Vector2(.5f, .5f), new Vector2(Mathf.Cos(a) * 205, Mathf.Sin(a) * 195), new Vector2(16, 16));
                    star.transform.localRotation = Quaternion.Euler(0, 0, 45);
                    star.gameObject.AddComponent<Twinkle>().delay = i * .05f;
                }
        }

        sealed class Twinkle : MonoBehaviour
        {
            public float delay; float t;
            void Update() { t += Time.deltaTime; float k = Mathf.Clamp01((t - delay) / .9f); transform.localScale = Vector3.one * Mathf.Sin(k * Mathf.PI) * 1.4f; }
        }

        void Missed(string why)
        {
            Miss = why; MissAt = Time.unscaledTime;
            if (taker != null && taker.go) { taker.target = bobberHome + (Flat(taker.go.transform.position) - bobberHome).normalized * 6; taker.speed = 1.6f; taker.idleUntil = Time.time + 3; }
            taker = null;
            SidAudio.PlayAt("water", bobber.transform.position, .3f);
            ToAim(why);
        }

        void ToAim(string why)
        {
            phase = Phase.Aim; timer = 0; power = 0; pressedForCast = false; SidUI.SetBar(powerFill, 0);
            bobber.SetActive(false); line.enabled = false;
            biteBadge.gameObject.SetActive(false);
            ui.Find("Reel").gameObject.SetActive(false);
            ui.Find("Power").gameObject.SetActive(TimeLeft > 0);
            Say(why ?? Aim);
            if (why != null) StartCoroutine(BackToAim());
        }
        System.Collections.IEnumerator BackToAim() { yield return new WaitForSeconds(2.2f); if (phase == Phase.Aim && !pressedForCast) Say(Aim); }

        // ---------------------------------------------------------------- which fish: common first, then a mix, then the big ones
        /// <summary>How far into the session the catch has moved (0 at the start, 1 by about four minutes or a dozen
        /// catches).  Common fish only at first; uncommon ones join in, then rare ones, then the prize fish; always at
        /// random within that, so the next fish is never certain.</summary>
        float Progression => ProgressionAt(Time.time - sessionStart, catches.Count);
        /// <summary>How far a session has come (0 to 1): its time and its catches.  Rarer fish turn up as it grows.</summary>
        internal static float ProgressionAt(float seconds, int caught) => Mathf.Clamp01(seconds / 240f + caught * .045f);
        /// <summary>How likely a tier is at a session's progression (before each species' own weight).</summary>
        internal static float TierWeight(SidFishArt.Tier t, float p) => t == SidFishArt.Tier.Common ? Mathf.Lerp(1, .32f, p)
            : t == SidFishArt.Tier.Uncommon ? .38f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.08f, .5f, p))
            : t == SidFishArt.Tier.Rare ? .2f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.3f, .8f, p))
            : .12f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.55f, 1f, p));

        string PickSpecies(bool ambient)
        {
            float p = Progression + (ambient ? .1f : 0);
            float Weight(SidFishArt.Tier t) => TierWeight(t, p);
            float h = SidSave.State != null ? SidSave.State.Hours % 24 : 12;
            var pool = SidFishArt.Species.Select(s => (s.id, w: Weight(s.tier) * s.weight / 100f
                * (s.id == "fish_salmon" && (h < 8 || h > 18) ? 1.6f : 1f))).Where(x => x.w > 0).ToList();
            float r = Random.Range(0, pool.Sum(x => x.w));
            foreach (var x in pool) { r -= x.w; if (r <= 0) return x.id; }
            return "fish_herring";
        }

        // ---------------------------------------------------------------- fish in the water
        Swimmer NewSwimmer(string id, bool anywhere, Vector3? at = null)
        {
            var go = SidFishArt.Spawn(id, transform, true);
            var s = new Swimmer { id = id, go = go, model = go.transform.GetChild(0), speed = Random.Range(.35f, .6f), phase = Random.value * 10 };
            // just under the surface: flattened a little, so the shape reads through the water
            go.transform.localScale = new Vector3(1, .55f, 1) * SwimScale(id);
            var p = at ?? RandomSpot(anywhere ? 0 : 1);
            go.transform.position = SurfaceAt(p);
            go.transform.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(Random.Range(0, 360), Vector3.up) * Vector3.forward);
            s.target = RandomSpot(0);
            return s;
        }

        /// <summary>Fish in the water are drawn larger than life (about twice), so a 24 cm herring still reads as a herring
        /// from the pier eight metres away; the biggest ones a little less so.</summary>
        static float SwimScale(string id) => id == "fish_lingcod" ? 1.9f : id == "fish_salmon" ? 2.2f : 2.6f;

        /// <summary>A place in the water in front of the player (edge 1: toward the far side, where new fish come in).</summary>
        Vector3 RandomSpot(float edge)
        {
            var side = Vector3.Cross(Vector3.up, waterDir);
            var origin = SidPlayer.I ? Flat(SidPlayer.I.transform.position) : Flat(transform.position);
            float along = edge > 0 ? Random.Range(9f, 11f) : Random.Range(4f, 10f);
            return origin + waterDir * along + side * Random.Range(-4.5f, 4.5f);
        }

        Vector3 SurfaceAt(Vector3 flat) { flat.y = SidWorld.I.seaY + .07f; return flat; }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        void Swim()
        {
            foreach (var s in swimmers)
            {
                if (!s.go) continue;
                var pos = Flat(s.go.transform.position);
                var to = Flat(s.target) - pos;
                if (s != taker && (to.magnitude < .4f || Time.time > s.idleUntil + 12)) { s.target = RandomSpot(0); s.idleUntil = Time.time + Random.Range(0, 2.5f); to = Flat(s.target) - pos; }
                float speed = s != taker && Time.time < s.idleUntil ? s.speed * .25f : s.speed;
                if (to.sqrMagnitude > .0004f)
                {
                    var want = Quaternion.LookRotation(to.normalized);
                    s.go.transform.rotation = Quaternion.RotateTowards(s.go.transform.rotation, want, Time.deltaTime * 110);
                }
                var step = s.go.transform.forward * Mathf.Min(speed * Time.deltaTime, to.magnitude);
                s.go.transform.position = SurfaceAt(pos + step);
                // the tail swings as it swims
                s.phase += Time.deltaTime * (4 + speed * 8);
                if (s.model) s.model.localRotation = Quaternion.Euler(0, Mathf.Sin(s.phase) * (s.id == "crab" ? 4 : 12), 0);
            }
        }

        void BobberAt(float dy)
        {
            if (!bobber || !bobber.activeSelf) return;
            var p = SurfaceAt(bobberHome); p.y = SidWorld.I.seaY + .02f + dy;
            bobber.transform.position = p;
        }

        void DrawLine()
        {
            if (!line.enabled || !SidPlayer.I) return;
            var a = SidPlayer.I.body.RodTip; var b = bobber.transform.position + Vector3.up * .05f;
            float sag = phase == Phase.Reel ? .05f : .45f;
            for (int i = 0; i < line.positionCount; i++)
            {
                float t = i / (float)(line.positionCount - 1);
                line.SetPosition(i, Vector3.Lerp(a, b, t) - Vector3.up * Mathf.Sin(t * Mathf.PI) * sag);
            }
        }

        /// <summary>A ring spreading on the water (a cast landing, a nibble, a bite, a fish leaving the water).</summary>
        void Ripple(Vector3 at, float size) { var r = new GameObject("Ripple").AddComponent<SidRipple>(); r.transform.position = SurfaceAt(at) + Vector3.up * .01f; r.size = size; }

        // ---------------------------------------------------------------- the end of the session
        /// <summary>Finish now (the Finish button, Esc, time up): the results, and the coins paid in once.</summary>
        void Finish()
        {
            if (phase == Phase.Done || results) return;
            finishing = true;
            if (leaping) Destroy(leaping);
            if (catchCard) Destroy(catchCard.gameObject);
            bobber.SetActive(false); line.enabled = false; biteBadge.gameObject.SetActive(false);
            ui.Find("Reel").gameObject.SetActive(false); ui.Find("Power").gameObject.SetActive(false);
            if (SidTutorial.Active) { Award(true); End(); return; }        // (the tour carries on by itself)
            Award(false);
            ShowResults();
        }

        /// <summary>Pay the session's coins into the player's own save, once (the catches are paid in coins: they do not
        /// go into the bag).</summary>
        void Award(bool toast)
        {
            if (awarded) return;
            awarded = true;
            var s = SidSave.State; if (s == null || catches.Count == 0) return;
            int coins = SessionCoins;
            s.coins += coins; s.fishCaught += catches.Count;
            SidSave.Save();
            if (toast && SidHUD.I) SidHUD.I.Toast("+" + coins + " coins for your catch", SidUI.Gold);
        }

        /// <summary>The results card: one row a species (its picture, name and tier, how many at what price, the coins they
        /// made) in the same four columns, the totals and Collect along the bottom.  Every row has its place inside the
        /// card, whatever was caught: all six species fit without scrolling, and a long number steps its own size down
        /// rather than wrap or reach out of its column.</summary>
        void ShowResults()
        {
            ui.gameObject.SetActive(false);          // (the session's bar and the instruction would peep out behind the card)
            var body = SidDesign.Modal("Your catch", out var root, 900, 880, TimeLeft <= 0 ? "Time's up! Here is what you caught." : "Here is what you caught.");
            results = (RectTransform)root.transform;
            const float Foot = 92, Gap = 20, Space = 8;
            var gold = SidUI.Hex("#9A6A12");
            float width = body.rect.width, room = body.rect.height - Foot - Gap;
            if (catches.Count == 0)
            {
                var none = SidUI.Label(body, "No fish this time. The fish will be waiting for you next time!", 28, SidDesign.SecondaryBold, SidUI.Hex("#576981"), TextAnchor.MiddleCenter);
                none.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(40, Foot + Gap), new Vector2(-40, 0));
            }
            else
            {
                var kinds = catches.GroupBy(c => c).OrderByDescending(g => SidFishArt.Coins(g.Key)).ToList();
                var view = SidUI.Scroll(body, out var content).Place(Vector2.zero, Vector2.one, new Vector2(0, Foot + Gap), Vector2.zero);
                view.name = "Catch list";
                float high = Mathf.Clamp((room - Space * (kinds.Count - 1)) / kinds.Count, 60, 104);
                content.sizeDelta = new Vector2(0, kinds.Count * (high + Space) - Space);
                for (int i = 0; i < kinds.Count; i++)
                {
                    string id = kinds[i].Key; int n = kinds[i].Count(); var tier = SidFishArt.TierOf(id);
                    var row = (RectTransform)SidUI.Panel(content, Color.white, SidUI.RoundLg, "Row " + id).transform;
                    var edge = row.gameObject.AddComponent<Outline>(); edge.effectColor = SidUI.Hex("#ABB4C0"); edge.effectDistance = new Vector2(1.5f, -1.5f);
                    float top = -i * (high + Space);
                    row.Place(new Vector2(0, 1), Vector2.one, new Vector2(0, top - high), new Vector2(0, top));
                    ((RectTransform)SidUI.Icon(row, SidUI.ItemIcon(id), Color.white, 80).transform).At(new Vector2(0, .5f), new Vector2(26, 0), new Vector2(80, Mathf.Min(80, high - 4)));
                    // the columns: name over tier | how many at what price | coins
                    float count = 150, coins = 170, right = 30, left = 126, name = width - left - count - coins - right - 24;
                    Cell(row, SidCatalog.Name(id), 27, SidDesign.SecondaryBold, SidPinUI.Ink, TextAnchor.LowerLeft, left, name, 0, high / 2 - 2, "Name");
                    Cell(row, SidFishArt.TierName(tier), 21, SidDesign.SecondaryBold, SidFishArt.TierColour(tier), TextAnchor.UpperLeft, left, name, -high / 2 + 2, 0, "Tier");
                    Cell(row, n + " × " + SidFishArt.Coins(id), 26, SidDesign.SecondarySemiBold, SidUI.Hex("#576981"), TextAnchor.MiddleRight, width - right - coins - count, count, -high / 2, high / 2, "Count");
                    Cell(row, n * SidFishArt.Coins(id) + " coins", 27, SidDesign.SecondaryBold, gold, TextAnchor.MiddleRight, width - right - coins, coins, -high / 2, high / 2, "Coins");
                }
            }
            // the totals on the left, Collect on the right, on the card's bottom line
            var foot = SidUI.New("Totals", body).Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, Foot));
            float half = width - 400;
            Cell(foot, "Fish caught: " + catches.Count, 30, SidDesign.SecondaryBold, SidPinUI.Ink, TextAnchor.MiddleLeft, 26, half - 26, 0, Foot / 2, "Fish");
            Cell(foot, "Total: <color=#9A6A12>" + SessionCoins + " coins</color>", 30, SidDesign.SecondaryBold, SidPinUI.Ink, TextAnchor.MiddleLeft, 26, half - 26, -Foot / 2, 0, "Total");
            var button = SidDesign.Button(foot, catches.Count > 0 ? "Collect " + SessionCoins + " coins" : "Done", () => { SidAudio.Play(catches.Count > 0 ? "coin" : "ui_click", .7f); CloseResults(); },
                SidDesign.ButtonKind.Primary, 380, height: 72, type: SidDesign.Type.GeneralBold);
            ((RectTransform)button.transform).At(new Vector2(1, .5f), Vector2.zero, new Vector2(380, 72));
            SidWindows.Push(root, () => { results = null; End(); });
        }

        /// <summary>One line of text in a column of a row: from <paramref name="x"/>, <paramref name="wide"/> across, between
        /// two heights measured from the row's middle.</summary>
        static void Cell(RectTransform row, string text, int size, Font font, Color colour, TextAnchor align, float x, float wide, float low, float up, string name)
        {
            var t = SidUI.Label(row, text, size, font, colour, align, name);
            t.rectTransform.Place(new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(x, low), new Vector2(x + wide, up));
            SidUI.OneLine(t, wide, up - low);
        }

        void CloseResults() { if (results) SidWindows.CloseTop(); }

        /// <summary>Leave (the tour's Stop fishing, the menu, the automated tours): the session finishes, coins paid.</summary>
        public void Quit()
        {
            if (phase == Phase.Done) return;
            if (results) { CloseResults(); return; }
            Award(!SidTutorial.Active || catches.Count > 0);
            End();
        }

        void End()
        {
            if (phase == Phase.Done) return;
            phase = Phase.Done;
            if (Current == this) Current = null;
            if (SidPlayer.I && SidPlayer.I.body) SidPlayer.I.body.HoldRod(false);
            foreach (var s in swimmers) if (s.go) Destroy(s.go);
            if (leaping) Destroy(leaping);
            Destroy(bobber); Destroy(line.gameObject); Destroy(ui.gameObject);
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            SidGame.I.SetMode(SidGame.GameMode.Play);
            Destroy(gameObject);
        }
    }

    /// <summary>A ring spreading out on the water and fading (fishing).</summary>
    public sealed class SidRipple : MonoBehaviour
    {
        public float size = 1;
        LineRenderer ring; float t;
        static Material mat;
        void Start()
        {
            ring = gameObject.AddComponent<LineRenderer>(); ring.loop = true; ring.positionCount = 28; ring.useWorldSpace = false;
            if (!mat) mat = new Material(Shader.Find("Sprites/Default"));
            ring.material = mat; ring.widthMultiplier = .035f;
        }
        void Update()
        {
            t += Time.deltaTime / 1.1f;
            if (t >= 1) { Destroy(gameObject); return; }
            float r = Mathf.Lerp(.1f, size, Mathf.Sqrt(t));
            for (int i = 0; i < ring.positionCount; i++) { float a = i * Mathf.PI * 2 / ring.positionCount; ring.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r)); }
            var c = new Color(1, 1, 1, .7f * (1 - t)); ring.startColor = ring.endColor = c;
        }
    }
}
