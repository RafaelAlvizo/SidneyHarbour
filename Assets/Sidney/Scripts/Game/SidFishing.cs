using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Fishing off the wharf or the pier, played in the world: hold to cast, wait for
    /// the bobber to dip, then keep the fish inside the reel zone.  The zone follows the cursor while it is over the
    /// reel bar (no button to hold); away from the bar, holding the button or Space lifts it as before.</summary>
    public class SidFishing : MonoBehaviour
    {
        enum Phase { Aim, Wait, Bite, Reel, Done }
        Phase phase; float power, timer, progress = 0.35f, zone = 0.5f, zoneVel, fishPos = 0.5f, fishTarget = 0.5f, fishTimer;
        GameObject bobber, rod; LineRenderer line; Transform hand;
        RectTransform ui; Image powerFill, zoneImg, fishImg, progressFill; Text label;
        string catchId; Vector3 waterDir;
        /// <summary>Reeling: the player has taken the bar in hand (until then, for a few seconds, the line does not slip).</summary>
        bool engaged; float reelAt;
        static readonly (string id, float weight, float difficulty)[] Fish = { ("fish_herring", 34, 0.2f), ("fish_rockfish", 24, 0.45f), ("fish_sole", 20, 0.35f), ("crab", 10, 0.3f), ("fish_salmon", 8, 0.7f), ("fish_lingcod", 4, 0.85f) };

        public static void Open(SidInteractable spot)
        {
            var go = new GameObject("Fishing"); var f = go.AddComponent<SidFishing>(); f.Begin(spot.transform.forward);
        }

        internal static void CastTowards(Vector3 direction) => new GameObject("Fishing").AddComponent<SidFishing>().Begin(direction);

        // ---- what Summer's tour reads to talk the player through a first catch (SidTutorial)
        /// <summary>The game being played right now (null: nobody is fishing).</summary>
        internal static SidFishing Current { get; private set; }
        /// <summary>0 aim, 1 waiting for a bite, 2 a bite, 3 reeling in.</summary>
        internal int Stage => (int)phase;
        internal int Catches { get; private set; }
        internal string LastCatch { get; private set; }
        internal RectTransform PowerBar => ui ? (RectTransform)ui.Find("Power") : null;
        internal RectTransform ReelMeter => ui ? (RectTransform)ui.Find("Reel") : null;
        /// <summary>Why the last try ended without a fish, and when (the tour's coach says it for a moment).</summary>
        internal string Miss { get; private set; }
        internal float MissAt { get; private set; }
        void OnDestroy() { if (Current == this) Current = null; }

        /// <summary>Checks: move on as the player's hands would (cast, a bite, hook it, land it).</summary>
        internal void TestStep()
        {
            switch (phase)
            {
                case Phase.Aim:
                    bobber.SetActive(true); line.enabled = true;
                    bobber.transform.position = SidPlayer.I.transform.position + waterDir * 9 + Vector3.up * (SidWorld.I.seaY + .05f - SidPlayer.I.transform.position.y);
                    phase = Phase.Wait; timer = 60; PickFish();
                    break;
                case Phase.Wait: timer = 0; break;
                case Phase.Bite:
                    phase = Phase.Reel; progress = 0.3f; zone = 0.4f; engaged = false; reelAt = Time.time;
                    ui.Find("Reel").gameObject.SetActive(true); ui.Find("Progress").gameObject.SetActive(true);
                    break;
                case Phase.Reel: Caught(); break;
            }
        }

        void Begin(Vector3 direction)
        {
            SidGame.I.SetMode(SidGame.GameMode.Minigame);
            Current = this;
            var pl = SidPlayer.I;
            // face the water (east of the wharf / pier is open sea)
            waterDir = direction; waterDir.y = 0; if (waterDir.sqrMagnitude < 0.1f) waterDir = Vector3.right;
            pl.transform.rotation = Quaternion.LookRotation(waterDir);
            hand = pl.body.animator ? pl.body.animator.GetBoneTransform(HumanBodyBones.RightHand) : pl.transform;
            rod = SidHarbourArt.Spawn("rod", transform);
            PlaceRod();
            line = new GameObject("Line").AddComponent<LineRenderer>(); line.widthMultiplier = 0.006f; line.positionCount = 2;
            line.material = new Material(Shader.Find("Sprites/Default")); line.startColor = line.endColor = new Color(0.9f, 0.9f, 0.9f, 0.8f); line.enabled = false;
            bobber = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(bobber.GetComponent<Collider>()); bobber.transform.localScale = Vector3.one * 0.09f;
            bobber.GetComponent<Renderer>().material.color = new Color(0.95f, 0.3f, 0.25f); bobber.SetActive(false);
            SidCamera.I.Shot(pl.transform.position - waterDir * 3.2f + Vector3.up * 2.4f + Vector3.Cross(Vector3.up, waterDir) * 1.2f, pl.transform.position + waterDir * 8, 50);
            BuildUI();
            phase = Phase.Aim;
        }

        void BuildUI()
        {
            ui = SidUI.New("FishingUI", SidUI.RootRT); ui.Fill();
            var card = SidUI.Panel(ui, new Color(1, 0.985f, 0.955f, 0.94f), SidUI.Pill, "Help", true);
            ((RectTransform)card.transform).At(new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(900, 70));
            // (on Summer's tour her coach gives the instructions, at the top of the screen: one voice at a time)
            if (SidTutorial.Active) card.gameObject.SetActive(false);
            label = SidUI.Label(card.transform, "", 25, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter); ((RectTransform)label.transform).Fill();
            var pb = SidUI.Panel(ui, new Color(1, 1, 1, 0.85f), SidUI.Pill, "Power", true);
            ((RectTransform)pb.transform).At(new Vector2(0.5f, 0), new Vector2(0, 130), new Vector2(500, 26));
            powerFill = SidUI.Panel(pb.transform, SidUI.Sea, SidUI.Pill, "Fill"); var pr = (RectTransform)powerFill.transform; pr.anchorMin = Vector2.zero; pr.anchorMax = new Vector2(0, 1); pr.offsetMin = pr.offsetMax = Vector2.zero;
            // reel meter (right side)
            var reel = SidUI.Panel(ui, SidUI.Hex("#DCE9E8"), SidUI.RoundLg, "Reel", true);
            var rr = ((RectTransform)reel.transform).At(new Vector2(1, 0.5f), new Vector2(-220, 0), new Vector2(110, 560));
            zoneImg = SidUI.Panel(rr, new Color(0.45f, 0.72f, 0.55f, 0.85f), SidUI.Round, "Zone");
            fishImg = SidUI.Icon(rr, SidUI.ItemIcon("fish_rockfish"), Color.white, 70);
            var prog = SidUI.Panel(ui, new Color(1, 1, 1, 0.85f), SidUI.Pill, "Progress");
            ((RectTransform)prog.transform).At(new Vector2(1, 0.5f), new Vector2(-150, 0), new Vector2(22, 560));
            progressFill = SidUI.Panel(prog.transform, SidUI.Gold, SidUI.Pill, "Fill"); var fr = (RectTransform)progressFill.transform; fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(1, 0); fr.offsetMin = fr.offsetMax = Vector2.zero;
            reel.gameObject.SetActive(false); prog.gameObject.SetActive(false);
        }

        void Update()
        {
            if (phase == Phase.Done) return;
            var pl = SidPlayer.I;
            bool press = Input.GetKey(KeyCode.Space) || Input.GetMouseButton(0);
            bool down = Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0);
            if (Input.GetKeyDown(KeyCode.Escape)) { End(null); return; }
            if (line.enabled) { line.SetPosition(0, rod.transform.TransformPoint(new Vector3(0,1.25f,.96f))); line.SetPosition(1, bobber.transform.position); }
            switch (phase)
            {
                case Phase.Aim:
                    label.text = "Hold Space (or the mouse) to cast — release to let go";
                    if (press) { power = Mathf.PingPong(timer += Time.deltaTime * 0.9f, 1); powerFill.rectTransform.anchorMax = new Vector2(power, 1); }
                    else if (timer > 0)
                    {
                        pl.body.Do(SidCharacter.Action.Cast);
                        SidAudio.Play("cast", 0.7f);
                        bobber.SetActive(true); line.enabled = true;
                        bobber.transform.position = pl.transform.position + waterDir * (4 + power * 10) + Vector3.up * (SidWorld.I.seaY + .05f - pl.transform.position.y);
                        phase = Phase.Wait; timer = UnityEngine.Random.Range(2.5f, 7.5f) * (SidWorld.I.rain > 0.3f ? 0.7f : 1f);
                        PickFish();
                    }
                    break;
                case Phase.Wait:
                    label.text = "Wait for a bite...";
                    Bob(0.02f);
                    timer -= Time.deltaTime;
                    if (down) { Missed("Too early! The fish swam off."); break; }
                    if (timer <= 0) { phase = Phase.Bite; timer = 7.4f; SidAudio.Play("bite", 0.8f); }      // (seven seconds and a half to click: time to read the sign and press)
                    break;
                case Phase.Bite:
                    label.text = "<b>A bite!</b> Click now!";
                    Bob(0.12f, 18);
                    timer -= Time.deltaTime;
                    if (down) { phase = Phase.Reel; progress = 0.3f; zone = 0.4f; engaged = false; reelAt = Time.time; ui.Find("Reel").gameObject.SetActive(true); ui.Find("Progress").gameObject.SetActive(true); SidAudio.Play("reel", 0.6f); }
                    else if (timer <= 0) Missed("Too slow! It got away.");
                    break;
                case Phase.Reel:
                {
                    label.text = "Move your cursor over the bar: the green zone follows it. Keep the fish inside!";
                    float diff = Fish.First(f => f.id == catchId).difficulty;
                    fishTimer -= Time.deltaTime;
                    if (fishTimer <= 0) { fishTimer = UnityEngine.Random.Range(0.5f, 1.6f) * (1.2f - diff); fishTarget = UnityEngine.Random.Range(0.05f, 0.95f); }
                    fishPos = Mathf.MoveTowards(fishPos, fishTarget, Time.deltaTime * (0.25f + diff * 0.6f));
                    bool steering = Steer(out float aim);
                    if (steering || press || Time.time - reelAt > 4) engaged = true;
                    if (steering)
                    {
                        // the cursor is over the bar: the zone's middle goes to its height (no button, no timing)
                        zoneVel = 0;
                        zone = Mathf.Lerp(zone, Mathf.Clamp(aim - ZoneSize(diff) / 2, 0, 1 - ZoneSize(diff)), 1 - Mathf.Exp(-16 * Time.deltaTime));
                    }
                    else
                    {
                        // away from the bar (or on the keyboard): hold to lift it, let go to lower it
                        zoneVel += (press ? 2.2f : -1.8f) * Time.deltaTime; zoneVel *= 0.92f;
                        zone = Mathf.Clamp(zone + zoneVel * Time.deltaTime, 0.0f, 1 - ZoneSize(diff));
                        if (zone <= 0 || zone >= 1 - ZoneSize(diff)) zoneVel *= -0.3f;
                    }
                    bool inside = fishPos >= zone && fishPos <= zone + ZoneSize(diff);
                    // (a moment to bring the cursor over to the bar before the line can slip)
                    progress = Mathf.Clamp01(progress + (inside ? 0.28f : engaged ? -0.16f : 0) * Time.deltaTime);
                    var zr = zoneImg.rectTransform; zr.anchorMin = new Vector2(0.08f, zone); zr.anchorMax = new Vector2(0.92f, zone + ZoneSize(diff)); zr.offsetMin = zr.offsetMax = Vector2.zero;
                    var fr = fishImg.rectTransform; fr.anchorMin = fr.anchorMax = new Vector2(0.5f, fishPos); fr.anchoredPosition = Vector2.zero;
                    progressFill.rectTransform.anchorMax = new Vector2(1, progress);
                    Bob(0.06f, 9);
                    if (progress >= 1) Caught();
                    else if (progress <= 0) Missed("The line went slack. It got away!");
                    break;
                }
            }
        }

        static float ZoneSize(float diff) => Mathf.Lerp(0.32f, 0.2f, diff);

        /// <summary>Checks: where the pointer is (screen pixels), in place of the mouse.</summary>
        internal static Vector2? TestPointer;
        /// <summary>Checks: the fish is inside the green zone right now.</summary>
        internal bool FishInZone => phase == Phase.Reel && fishPos >= zone && fishPos <= zone + ZoneSize(Fish.First(f => f.id == catchId).difficulty);
        /// <summary>Checks: the fish's height on the reel bar, as a point on the screen.</summary>
        internal Vector2 FishOnScreen => fishImg ? RectTransformUtility.WorldToScreenPoint(null, fishImg.rectTransform.position) : Vector2.zero;

        /// <summary>The cursor is over the reel bar (or beside it: the bar is narrow, so its column is wide): how high up
        /// the bar it is, from 0 at the bottom to 1 at the top.</summary>
        bool Steer(out float height)
        {
            height = 0;
            var bar = zoneImg ? zoneImg.rectTransform.parent as RectTransform : null;
            if (!bar) return false;
            Vector2 at = TestPointer ?? (Vector2)Input.mousePosition;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(bar, at, null, out var p)) return false;
            var r = bar.rect;
            if (p.x < r.xMin - 150 || p.x > r.xMax + 150) return false;
            height = Mathf.Clamp01(Mathf.InverseLerp(r.yMin, r.yMax, p.y));
            return true;
        }

        void Bob(float amp, float speed = 2.4f)
        {
            if (!bobber.activeSelf) return;
            var p = bobber.transform.position; p.y = -1.65f + Mathf.Sin(Time.time * speed) * amp - (amp > 0.1f ? 0.05f : 0);
            bobber.transform.position = p;
        }

        void PickFish()
        {
            float h = SidSave.State.Hours % 24;
            var pool = Fish.Select(f => (f.id, w: f.weight * (f.id == "fish_salmon" && (h < 8 || h > 18) ? 2.5f : 1f) * (f.id == "fish_lingcod" && SidPlayer.I.transform.position.x > 120 ? 3f : 1f))).ToList();
            float r = UnityEngine.Random.Range(0, pool.Sum(p => p.w));
            foreach (var p in pool) { r -= p.w; if (r <= 0) { catchId = p.id; break; } }
            catchId ??= "fish_herring";
            fishImg.sprite = SidUI.ItemIcon(catchId);
        }

        void Missed(string why)
        {
            label.text = why; Miss = why; MissAt = Time.unscaledTime;
            Reset();
        }

        void Reset()
        {
            phase = Phase.Aim; timer = 0; power = 0; powerFill.rectTransform.anchorMax = new Vector2(0, 1);
            bobber.SetActive(false); line.enabled = false;
            ui.Find("Reel").gameObject.SetActive(false); ui.Find("Progress").gameObject.SetActive(false);
            StartCoroutine(Hint());
        }
        IEnumerator Hint() { var t = label.text; yield return new WaitForSeconds(1.6f); if (phase == Phase.Aim) label.text = t; }

        void Caught()
        {
            var s = SidSave.State;
            s.Add(catchId, 1); s.fishCaught++;
            Catches++; LastCatch = catchId;
            SidAudio.Play("splash", 0.8f); SidAudio.Play("success", 0.6f);
            SidPlayer.I.body.Do(SidCharacter.Action.PickUp);
            if (!SidTutorial.Active) SidHUD.I.Toast("You caught a " + SidCatalog.Name(catchId) + "!", SidUI.Gold);      // (on the tour Summer says it)
            label.text = "Caught a " + SidCatalog.Name(catchId) + "! Cast again, or press Esc to stop.";
            phase = Phase.Aim; timer = 0; bobber.SetActive(false); line.enabled = false;
            ui.Find("Reel").gameObject.SetActive(false); ui.Find("Progress").gameObject.SetActive(false);
            powerFill.rectTransform.anchorMax = new Vector2(0, 1);
        }

        // the rod is held in the right hand, butt just behind the grip, tip out over the water
        void LateUpdate() { if (rod && phase != Phase.Done) PlaceRod(); }
        void PlaceRod()
        {
            Vector3 grip = hand ? hand.position : SidPlayer.I.transform.position + Vector3.up * 1.0f;
            float pitch = phase == Phase.Reel || phase == Phase.Bite ? -12f : 10f;
            rod.transform.SetPositionAndRotation(grip, Quaternion.LookRotation(waterDir) * Quaternion.Euler(pitch,0,0));
        }

        /// <summary>Leave without catching anything (used by the menu and the automated tour).</summary>
        public void Quit() { if (phase != Phase.Done) End(null); }

        void End(string msg)
        {
            phase = Phase.Done;
            if (Current == this) Current = null;
            Destroy(rod); Destroy(bobber); Destroy(line.gameObject); Destroy(ui.gameObject);
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            SidGame.I.SetMode(SidGame.GameMode.Play);
            Destroy(gameObject);
        }
    }
}
