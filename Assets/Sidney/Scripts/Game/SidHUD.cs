using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>In-game overlay: clock & weather, coins, current goal, interaction prompt,
    /// speech barks, toasts, screen fades and the rotating minimap.</summary>
    public class SidHUD : MonoBehaviour
    {
        public static SidHUD I;
        RectTransform root, goalCard, clockCard, decorChip;
        bool shown = true;         // SetVisible (windows hide the HUD; LateUpdate must not bring panels back)
        string lastGoalTitle, lastGoalText;
        Text clock, dayLine, coins, goalTitle, goalText, prompt, hint, promptKey;
        RectTransform promptKeyRT;
        Image promptCard, fade, weatherIcon;
        RectTransform toastBox, barkLayer;
        readonly List<(RectTransform rt, Transform who, float until)> barks = new List<(RectTransform, Transform, float)>();
        // minimap
        RawImage mapImg; RectTransform mapRT, mapArrow, mapRoot; Texture2D mapTex; Rect mapWorld;
        readonly List<(RectTransform rt, Vector3 pos)> mapPins = new List<(RectTransform, Vector3)>();
        RectTransform taxiCard, taxiMark, taxiArrow; Text taxiText, taxiMarkText;
        readonly List<(RectTransform rt, System.Func<Transform> who)> livePins = new List<(RectTransform, System.Func<Transform>)>();

        public static void Create()
        {
            if (I) return;
            var go = new GameObject("HUD", typeof(RectTransform)); go.transform.SetParent(SidUI.RootRT, false);
            I = go.AddComponent<SidHUD>(); I.Build();
        }

        void Build()
        {
            root = (RectTransform)transform; root.Fill();
            // clock card (top-left)
            var card = SidUI.Panel(root, new Color(1, 0.985f, 0.955f, 0.92f), SidUI.RoundLg, "Clock", true);
            clockCard = ((RectTransform)card.transform).At(new Vector2(0, 1), new Vector2(32, -28), new Vector2(330, 128));
            clock = SidUI.Label(card.transform, "8:30 am", 46, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft);
            ((RectTransform)clock.transform).Place(Vector2.zero, Vector2.one, new Vector2(26, 0), new Vector2(-80, -14));
            dayLine = SidUI.Label(card.transform, "Monday · spring 1", 21, SidUI.Bold, SidUI.InkSoft, TextAnchor.LowerLeft);
            ((RectTransform)dayLine.transform).Place(Vector2.zero, Vector2.one, new Vector2(28, 18), new Vector2(-20, 0));
            weatherIcon = SidUI.Icon(card.transform, SidUI.Circle, SidUI.Gold, 46);
            ((RectTransform)weatherIcon.transform).At(new Vector2(1, 1), new Vector2(-24, -24), new Vector2(46, 46));
            // coins
            var coinCard = SidUI.Panel(root, new Color(1, 0.985f, 0.955f, 0.92f), SidUI.Pill, "Coins", true);
            ((RectTransform)coinCard.transform).At(new Vector2(0, 1), new Vector2(32, -170), new Vector2(200, 56));
            var ci = SidUI.Icon(coinCard.transform, SidUI.Circle, SidUI.Gold, 30); ((RectTransform)ci.transform).At(new Vector2(0, 0.5f), new Vector2(16, 0), new Vector2(30, 30));
            coins = SidUI.Label(coinCard.transform, "150", 28, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleLeft);
            ((RectTransform)coins.transform).Place(Vector2.zero, Vector2.one, new Vector2(58, 0), new Vector2(-10, 0));
            // Update 2.0: "Decorate · H" while you're inside a home of yours (decorating had no visible way in)
            var chip = SidUI.Panel(root, new Color(1, 0.985f, 0.955f, 0.92f), SidUI.Pill, "Decorate chip", true);
            decorChip = ((RectTransform)chip.transform).At(new Vector2(0, 1), new Vector2(32, -240), new Vector2(214, 56));
            var chipKey = SidUI.KeyBadge(decorChip, "H", 20);
            ((RectTransform)chipKey.transform).At(new Vector2(0, 0.5f), new Vector2(10, 0), new Vector2(40, 38));
            var chipText = SidUI.Label(decorChip, "Decorate", 24, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleLeft);
            chipText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(62, 0), new Vector2(-12, 0));
            decorChip.gameObject.SetActive(false);
            // goal tracker (under the minimap, top-right)
            var goal = SidUI.Panel(root, new Color(1, 0.985f, 0.955f, 0.9f), SidUI.RoundLg, "Goal", true);
            var gr = ((RectTransform)goal.transform).At(new Vector2(1, 1), new Vector2(-32, -330), new Vector2(380, 120));
            goalCard = gr;
            goalTitle = SidUI.Label(gr, "Settling in", 18, SidUI.Heavy, SidUI.Sage, TextAnchor.UpperLeft);
            ((RectTransform)goalTitle.transform).Place(Vector2.zero, Vector2.one, new Vector2(24, 0), new Vector2(-20, -16));
            goalText = SidUI.Label(gr, "", 23, SidUI.Bold, SidUI.Ink, TextAnchor.UpperLeft);
            ((RectTransform)goalText.transform).Place(Vector2.zero, Vector2.one, new Vector2(24, 12), new Vector2(-20, -44));
            // prompt (bottom-centre)
            promptCard = SidUI.Panel(root, new Color(1, 0.985f, 0.955f, 0.95f), SidUI.Pill, "Prompt", true);
            ((RectTransform)promptCard.transform).At(new Vector2(0.5f, 0), new Vector2(0, 150), new Vector2(520, 70));
            var key = SidUI.Panel(promptCard.transform, SidUI.Sage, SidUI.Round, "Key");
            ((RectTransform)key.transform).At(new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(48, 48));
            promptKeyRT = (RectTransform)key.transform;
            promptKey = SidUI.Label(key.transform, "E", 26, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter); ((RectTransform)promptKey.transform).Fill();
            promptKey.resizeTextForBestFit = true; promptKey.resizeTextMinSize = 14; promptKey.resizeTextMaxSize = 26;
            prompt = SidUI.Label(promptCard.transform, "", 26, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleLeft);
            ((RectTransform)prompt.transform).Place(Vector2.zero, Vector2.one, new Vector2(78, 0), new Vector2(-16, 0));
            prompt.resizeTextForBestFit = true; prompt.resizeTextMinSize = 18; prompt.resizeTextMaxSize = prompt.fontSize;
            prompt.verticalOverflow = VerticalWrapMode.Truncate;
            // control hint (bottom-left)
            hint = SidUI.Label(root, SidControls.HudHint, 19, SidUI.Bold, new Color(1, 1, 1, 0.85f), TextAnchor.LowerLeft);     // the one controls table
            var hs = hint.gameObject.AddComponent<Shadow>(); hs.effectColor = new Color(0, 0, 0, 0.5f); hs.effectDistance = new Vector2(1.5f, -1.5f);
            ((RectTransform)hint.transform).Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(34, 20), new Vector2(-34, 60));
            // toasts (top-centre)
            toastBox = SidUI.VStack(root, 10, 0, TextAnchor.UpperCenter, false);
            toastBox.At(new Vector2(0.5f, 1), new Vector2(0, -30), new Vector2(700, 400));
            barkLayer = SidUI.New("Barks", root); barkLayer.Fill();
            BuildMinimap();
            BuildTaxiTracker();
            fade = SidUI.Panel(root, new Color(0.08f, 0.07f, 0.07f, 0), null, "Fade"); fade.sprite = null; ((RectTransform)fade.transform).Fill(); fade.raycastTarget = false;
        }

        string shownKey = "E";
        /// <summary>The key badge on the prompt pill ("" hides it).  Wider keys ("Space") get a wider badge.</summary>
        void SetPromptKey(string k)
        {
            k = k ?? "";
            if (k == shownKey) return;
            shownKey = k;
            promptKeyRT.gameObject.SetActive(k.Length > 0);
            float w = k.Length <= 1 ? 48 : Mathf.Min(110, 26 + 15 * k.Length);
            promptKeyRT.sizeDelta = new Vector2(w, 48);
            promptKey.text = k;
            prompt.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(k.Length > 0 ? w + 30 : 28, 0), new Vector2(-16, 0));
        }

        void BuildMinimap()
        {
            mapTex = Resources.Load<Texture2D>("sidney_map");
            var frame = SidUI.Panel(root, new Color(1, 0.985f, 0.955f, 0.95f), SidUI.Circle, "Minimap", true);
            mapRoot = ((RectTransform)frame.transform).At(new Vector2(1, 1), new Vector2(-40, -36), new Vector2(260, 260));
            var mask = SidUI.New("Mask", mapRoot); mask.Fill(8);
            var mi = mask.gameObject.AddComponent<Image>(); mi.sprite = SidUI.Circle; var m = mask.gameObject.AddComponent<Mask>(); m.showMaskGraphic = true; mi.color = SidUI.Hex("#BFD6D3");
            mapRT = SidUI.New("Map", mask);
            mapImg = mapRT.gameObject.AddComponent<RawImage>(); mapImg.texture = mapTex; mapImg.raycastTarget = false;
            var b = SidWorld.I ? SidWorld.I.layout.L("map_bounds") : null;
            mapWorld = b != null ? new Rect((float)(double)b[0], (float)(double)b[1], (float)(double)b[2] - (float)(double)b[0], (float)(double)b[3] - (float)(double)b[1]) : new Rect(-420, -300, 640, 560);
            var ring = SidUI.Icon(mapRoot, SidUI.Ring, SidUI.Paper, 260); ((RectTransform)ring.transform).Fill(0);
            mapArrow = SidUI.New("You", mapRoot); mapArrow.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(26, 26));
            var ai = mapArrow.gameObject.AddComponent<Image>(); ai.sprite = SidUI.Circle; ai.color = SidUI.Coral;
            var dot = SidUI.Icon(mapArrow, SidUI.Circle, Color.white, 10); ((RectTransform)dot.transform).At(new Vector2(0.5f, 1), new Vector2(0, 2), new Vector2(10, 10));
            var n = SidUI.Label(mapRoot, "N", 20, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleCenter, "North"); ((RectTransform)n.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30, 30));
            mapPins.Add(((RectTransform)n.transform, new Vector3(0, 0, 99999)));
            // v0.10: every shop (gold bag) and apartment lobby (teal) on the minimap
            foreach (var st in SidStore.All.OrderBy(x => x.kind == SidStore.Kind.Shop ? 1 : 0)) StorePin(st);
            LivePin(() => SidVehicle.Available && SidVehicle.Driving != SidVehicle.Player ? SidVehicle.Player.transform : null, "car", SidUI.Hex("#5E8A58"));
            LivePin(() => SidTaxi.Riding ? null : SidTaxi.Car, "taxi", SidUI.Hex("#E9A931"));
        }

        /// <summary>Minimap badge for a door you can go through.  Update 2.0: also for stores that appear
        /// later (a house built on a claimed plot) — the HUD is built once, before they exist; pinning the
        /// same store twice is harmless, and <see cref="UnpinStore"/> takes the badge away with the store.</summary>
        public void StorePin(SidStore st)
        {
            if (!st || !mapRT || storePins.ContainsKey(st)) return;
            bool shop = st.kind == SidStore.Kind.Shop || st.kind == SidStore.Kind.Counter;
            var badge = Resources.Load<Sprite>("Fx/T_Marker_" + (shop ? "Shop" : st.kind == SidStore.Kind.Home ? "Home" : "Apartment"));
            var pin = badge ? SidUI.Icon(mapRT, badge, Color.white, shop ? 30 : 22) : SidUI.Icon(mapRT, SidUI.Circle, SidStore.ColorOf(st.kind), shop ? 18 : 12);
            mapPins.Add(((RectTransform)pin.transform, st.DoorPosition));
            storePins[st] = (RectTransform)pin.transform;
        }
        public void UnpinStore(SidStore st)
        {
            if (!st || !storePins.TryGetValue(st, out var rt)) return;
            storePins.Remove(st);
            mapPins.RemoveAll(p => p.rt == rt);
            if (rt) Destroy(rt.gameObject);
        }
        readonly Dictionary<SidStore, RectTransform> storePins = new Dictionary<SidStore, RectTransform>();

        /// <summary>A marker that follows something that moves (your car, your taxi).</summary>
        public void LivePin(System.Func<Transform> who, string icon, Color c)
        {
            var pin = SidUI.Icon(mapRT, SidUI.Circle, c, 34);
            var o = pin.gameObject.AddComponent<Outline>(); o.effectColor = Color.white; o.effectDistance = new Vector2(2, -2);
            var sp = Resources.Load<Sprite>("UI/icon_" + icon);
            if (sp) { var ic = SidUI.Icon(pin.transform, sp, Color.white, 24); ((RectTransform)ic.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24, 24)); }
            livePins.Add(((RectTransform)pin.transform, who));
        }

        void BuildTaxiTracker()
        {
            var card = SidUI.Panel(root, new Color(1, 0.96f, 0.82f, 0.96f), SidUI.Pill, "Taxi tracker", true);
            taxiCard = ((RectTransform)card.transform).At(new Vector2(0.5f, 0), new Vector2(0, 236), new Vector2(760, 64));
            var ic = SidUI.Icon(taxiCard, SidUI.Circle, SidUI.Hex("#F2B630"), 46); ((RectTransform)ic.transform).At(new Vector2(0, 0.5f), new Vector2(12, 0), new Vector2(46, 46));
            var sp = Resources.Load<Sprite>("UI/icon_taxi");
            if (sp) { var t = SidUI.Icon(ic.transform, sp, Color.white, 30); ((RectTransform)t.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30, 30)); }
            taxiText = SidUI.Label(taxiCard, "", 23, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleLeft); ((RectTransform)taxiText.transform).Place(Vector2.zero, Vector2.one, new Vector2(70, 0), new Vector2(-18, 0));
            // marker floating over the cab (or pinned to the screen edge, pointing at it)
            taxiMark = SidUI.New("Taxi marker", root); taxiMark.anchorMin = taxiMark.anchorMax = new Vector2(0.5f, 0.5f); taxiMark.sizeDelta = new Vector2(64, 64);
            var bub = SidUI.Panel(taxiMark, SidUI.Hex("#F2B630"), SidUI.Circle, "Bubble", true); ((RectTransform)bub.transform).Fill();
            var o = bub.gameObject.AddComponent<Outline>(); o.effectColor = Color.white; o.effectDistance = new Vector2(3, -3);
            if (sp) { var t = SidUI.Icon(bub.transform, sp, Color.white, 40); ((RectTransform)t.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40, 40)); }
            var arrowSprite = Resources.Load<Sprite>("UI/icon_arrow");
            taxiArrow = SidUI.New("Arrow", taxiMark); taxiArrow.anchorMin = taxiArrow.anchorMax = new Vector2(0.5f, 0.5f); taxiArrow.sizeDelta = new Vector2(150, 150);
            var ai = SidUI.Icon(taxiArrow, arrowSprite ? arrowSprite : SidUI.Circle, SidUI.Hex("#F2B630"), 30); ((RectTransform)ai.transform).At(new Vector2(0.5f, 1), Vector2.zero, new Vector2(30, 30));
            taxiMarkText = SidUI.Label(taxiMark, "", 20, SidUI.Heavy, Color.white, TextAnchor.UpperCenter); taxiMarkText.gameObject.AddComponent<Outline>().effectColor = new Color(0.3f, 0.2f, 0.1f, 0.8f);
            ((RectTransform)taxiMarkText.transform).Place(new Vector2(-1.5f, -0.9f), new Vector2(2.5f, 0f), Vector2.zero, Vector2.zero);
            taxiCard.gameObject.SetActive(false); taxiMark.gameObject.SetActive(false);
        }

        void UpdateTaxiTracker(Camera cam)
        {
            var car = SidTaxi.Car; var pl = SidPlayer.I; var game = SidGame.I;
            bool show = car && pl && (SidTaxi.Coming || SidTaxi.Waiting) && game && game.Mode == SidGame.GameMode.Play;
            taxiCard.gameObject.SetActive(show); taxiMark.gameObject.SetActive(show && cam);
            if (!show || !cam) return;
            float dist = Vector3.Distance(pl.transform.position, car.position);
            taxiText.text = SidTaxi.Coming
                ? "Your taxi is coming from the " + SidTaxi.Compass(pl.transform.position, car.position) + "  ·  " + Mathf.RoundToInt(dist) + " m  ·  about " + Mathf.CeilToInt(SidTaxi.Eta(pl.transform.position)) + " s"
                : "Your taxi is here! Press E anywhere near it to hop in  ·  walk away to cancel";
            taxiMarkText.text = SidTaxi.Waiting ? "E · Hop in" : Mathf.RoundToInt(dist) + " m";
            var sp = cam.WorldToScreenPoint(car.position + Vector3.up * (2.9f + Mathf.Sin(Time.unscaledTime * 4f) * 0.15f));
            bool behind = sp.z < 0; if (behind) { sp.x = Screen.width - sp.x; sp.y = Screen.height - sp.y; }
            float m = 90;
            bool off = behind || sp.x < m || sp.x > Screen.width - m || sp.y < m || sp.y > Screen.height - m;
            var c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            var v = new Vector2(sp.x, sp.y) - c;
            if (off)
            {
                if (behind && v.sqrMagnitude < 1) v = Vector2.down;
                float sx = (Screen.width / 2f - m) / Mathf.Max(1e-3f, Mathf.Abs(v.x)), sy = (Screen.height / 2f - m) / Mathf.Max(1e-3f, Mathf.Abs(v.y));
                v *= Mathf.Min(sx, sy);
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, c + v, null, out var lp);
            taxiMark.anchoredPosition = lp;
            taxiArrow.gameObject.SetActive(off);
            if (off) taxiArrow.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg - 90);
        }

        public void AddPin(Vector3 world, Color c, string label = null)
        {
            var pin = SidUI.Icon(mapRT, SidUI.Circle, c, 16);
            mapPins.Add(((RectTransform)pin.transform, world));
        }

        public void Toast(string msg, Color? accent = null, float seconds = 4f)
        {
            // Bound the stack during purchases/quest updates; each message gets its actual wrapped height.
            if (toastBox.childCount >= 3)
            {
                var oldest = toastBox.GetChild(0).gameObject; oldest.SetActive(false); Destroy(oldest);
            }
            var card = SidUI.Panel(toastBox, new Color(1, 0.985f, 0.955f, 0.96f), SidUI.Pill, "Toast", true);
            var r = (RectTransform)card.transform; r.Size(0, 64);
            var dot = SidUI.Icon(card.transform, SidUI.Circle, accent ?? SidUI.Sage, 22); ((RectTransform)dot.transform).At(new Vector2(0, 0.5f), new Vector2(22, 0), new Vector2(22, 22));
            var t = SidUI.Label(card.transform, msg, 24, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleLeft); ((RectTransform)t.transform).Place(Vector2.zero, Vector2.one, new Vector2(58, 0), new Vector2(-24, 0));
            var le = card.gameObject.GetComponent<LayoutElement>(); le.preferredWidth = Mathf.Clamp(110 + msg.Length * 12.5f, 260, 680);
            le.preferredHeight = le.minHeight = Mathf.Max(64, SidUI.TextHeight(t, le.preferredWidth - 82) + 24);
            StartCoroutine(Life(card.gameObject, seconds));
            SidAudio.Play("ui_chime", 0.35f, true);
        }
        IEnumerator Life(GameObject g, float s)
        {
            var cg = g.AddComponent<CanvasGroup>(); cg.alpha = 0;
            for (float t = 0; t < 0.25f; t += Time.unscaledDeltaTime) { if (!g) yield break; cg.alpha = t / 0.25f; yield return null; }
            if (!g) yield break;
            cg.alpha = 1; yield return new WaitForSecondsRealtime(s);
            if (!g) yield break;
            for (float t = 0; t < 0.4f; t += Time.unscaledDeltaTime) { if (!g) yield break; cg.alpha = 1 - t / 0.4f; yield return null; }
            Destroy(g);
        }

        public void Bark(Transform who, string text, float seconds = 3.5f)
        {
            foreach (var b in barks) if (b.who == who && b.rt) Destroy(b.rt.gameObject);
            barks.RemoveAll(b => b.who == who || !b.rt);
            var card = SidUI.Panel(barkLayer, new Color(1, 0.985f, 0.955f, 0.95f), SidUI.RoundLg, "Bark", true);
            var r = (RectTransform)card.transform; r.pivot = new Vector2(0.5f, 0); r.sizeDelta = new Vector2(Mathf.Clamp(text.Length * 12 + 50, 160, 420), text.Length > 34 ? 88 : 56);
            var t = SidUI.Label(card.transform, text, 21, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter); ((RectTransform)t.transform).Fill(12);
            r.sizeDelta = new Vector2(r.sizeDelta.x, Mathf.Max(56, SidUI.TextHeight(t, r.sizeDelta.x - 24) + 24));
            barks.Add((r, who, Time.time + seconds));
        }

        public IEnumerator Fade(float to, float seconds)
        {
            float from = fade.color.a;
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime) { var c = fade.color; c.a = Mathf.Lerp(from, to, t / seconds); fade.color = c; yield return null; }
            var cc = fade.color; cc.a = to; fade.color = cc;
        }

        public void SetVisible(bool v) { shown = v; foreach (Transform c in root) if (c != fade.transform && c != toastBox) c.gameObject.SetActive(v); DecorPanels(); }

        /// <summary>Decorating (Update 2.0) keeps the coins and the toasts but hides the clock and the goal (its own
        /// header sits there) and the minimap (LateUpdate).</summary>
        void DecorPanels()
        {
            decorating = SidDecor.Active;
            clockCard.gameObject.SetActive(shown && !decorating);
            goalCard.gameObject.SetActive(shown && !decorating);
        }
        bool decorating;

        void LateUpdate()
        {
            var s = SidSave.State; var game = SidGame.I;
            clock.text = s.Clock;
            dayLine.text = s.DayName + " · " + s.Season.ToLowerInvariant() + " " + s.DayOfSeason;
            coins.text = s.coins.ToString("N0");
            float hh = s.Hours % 24f; weatherIcon.color = SidWorld.I && SidWorld.I.rain > .15f ? SidUI.Hex("#7F95A3") : (hh >= 20.5f || hh < 6) ? SidUI.Lilac : SidWorld.I && SidWorld.I.cloud > .5f ? SidUI.Hex("#B8C2C7") : SidUI.Gold;
            var q = SidQuests.Current();
            if (lastGoalTitle != q.title || lastGoalText != q.text)
            {
                lastGoalTitle = q.title; lastGoalText = q.text;
                goalTitle.text = q.title; goalText.text = q.text;
                float titleHeight = SidUI.TextHeight(goalTitle, 336), textHeight = SidUI.TextHeight(goalText, 336);
                goalCard.sizeDelta = new Vector2(380, Mathf.Max(120, titleHeight + textHeight + 42));
                goalTitle.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(24, -18 - titleHeight), new Vector2(-20, -18));
                goalText.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(24, -26 - titleHeight - textHeight), new Vector2(-20, -26 - titleHeight));
            }
            var tgt = SidPlayer.I ? SidPlayer.I.Target : null;
            bool showPrompt = tgt && game && game.Mode == SidGame.GameMode.Play;
            bool driving = SidVehicle.Driving && game && game.Mode == SidGame.GameMode.Play;
            promptCard.gameObject.SetActive(showPrompt || driving || (SidTaxi.Riding && game.Mode == SidGame.GameMode.Play) || (SidPlayer.I && (SidPlayer.I.IsSeated || SidPlayer.I.Swimming) && game.Mode == SidGame.GameMode.Play));
            string keyText = "E";
            if (showPrompt) { prompt.text = tgt.Prompt; keyText = tgt.key; }
            else if (SidTaxi.RideText != null) { prompt.text = SidTaxi.RideText; keyText = ""; }
            else if (driving) { bool slow = Mathf.Abs(SidVehicle.Driving.Speed) < 1.5f; prompt.text = slow ? "Get out of the car" : Mathf.RoundToInt(Mathf.Abs(SidVehicle.Driving.Speed) * 3.6f) + " km/h  ·  H horn"; keyText = slow ? "E" : ""; }
            else if (SidPlayer.I && SidPlayer.I.IsSeated) prompt.text = "Stand up · E, G, Space or move";
            else if (SidPlayer.I && SidPlayer.I.Swimming) { prompt.text = "Swimming  ·  swim to a ledge and press Space to climb out"; keyText = "Space"; }
            SetPromptKey(keyText);
            hint.gameObject.SetActive(s.day <= 2 && game && game.Mode == SidGame.GameMode.Play);
            if (decorating != SidDecor.Active) DecorPanels();
            bool chip = shown && !decorating && SidHome.CanDecorateHere;
            if (decorChip.gameObject.activeSelf != chip) decorChip.gameObject.SetActive(chip);
            var cam = Camera.main;
            UpdateTaxiTracker(cam);
            for (int i = barks.Count - 1; i >= 0; i--)
            {
                var b = barks[i];
                if (!b.rt || !b.who || Time.time > b.until) { if (b.rt) Destroy(b.rt.gameObject); barks.RemoveAt(i); continue; }
                var sp = cam ? cam.WorldToScreenPoint(b.who.position + Vector3.up * 2.05f) : Vector3.zero;
                bool vis = sp.z > 0 && sp.z < 25;
                b.rt.gameObject.SetActive(vis);
                if (vis) { RectTransformUtility.ScreenPointToLocalPointInRectangle(barkLayer, sp, null, out var lp); b.rt.anchoredPosition = lp; b.rt.anchorMin = b.rt.anchorMax = new Vector2(0.5f, 0.5f); }
            }
            // minimap: map scrolls and rotates with the camera
            if (mapTex && SidPlayer.I)
            {
                mapRoot.gameObject.SetActive(SidSave.Settings.showMinimap && !decorating);
                var p = SidPlayer.I.transform.position;
                float scale = 3.2f;   // pixels per metre at the minimap
                mapRT.sizeDelta = new Vector2(mapWorld.width * scale, mapWorld.height * scale);
                mapRT.anchorMin = mapRT.anchorMax = new Vector2(0.5f, 0.5f);
                mapRT.pivot = new Vector2((p.x - mapWorld.x) / mapWorld.width, (p.z - mapWorld.y) / mapWorld.height);
                mapRT.anchoredPosition = Vector2.zero;
                float camYaw = cam ? cam.transform.eulerAngles.y : 0;
                mapRT.localRotation = Quaternion.Euler(0, 0, camYaw);
                mapArrow.localRotation = Quaternion.Euler(0, 0, camYaw - SidPlayer.I.transform.eulerAngles.y);
                foreach (var (rt, wp) in mapPins)
                {
                    if (!rt) continue;
                    if (wp.z > 9999) { rt.anchoredPosition = Quaternion.Euler(0, 0, camYaw) * new Vector2(0, 108); continue; }
                    rt.anchorMin = rt.anchorMax = new Vector2((wp.x - mapWorld.x) / mapWorld.width, (wp.z - mapWorld.y) / mapWorld.height);
                    rt.anchoredPosition = Vector2.zero; rt.localRotation = Quaternion.Euler(0, 0, -camYaw);
                }
                foreach (var (rt, who) in livePins)
                {
                    var t = who();
                    rt.gameObject.SetActive(t);
                    if (!t) continue;
                    var wp = t.position;
                    rt.anchorMin = rt.anchorMax = new Vector2((wp.x - mapWorld.x) / mapWorld.width, (wp.z - mapWorld.y) / mapWorld.height);
                    rt.anchoredPosition = Vector2.zero; rt.localRotation = Quaternion.Euler(0, 0, -camYaw); rt.SetAsLastSibling();
                }
            }
        }
    }
}
