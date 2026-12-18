using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>What Summer's tour puts on the screen (the route itself is SidTutorial.cs).  Everything is sized to be
    /// read at a glance, and only one of these asks for attention at a time.
    /// Her words: Summer in the bottom-left corner with her words in big letters and the chapter.  A stop with a choice
    /// has its buttons (the main one, in blue, on the right); every other stop has Continue · Enter, which puts her words
    /// away.  A finished step gets a word of praise first, then the next thing to do.
    /// The task bar: once her words are away (Continue, or the player sets off or opens a screen), a bar with her face
    /// at the bottom of the screen keeps the one thing to do (at the top over a window or the decorating tray).  A
    /// click on it brings her back.
    /// The marker, shown once her words are away: a gold label in the style of the town's own location pins, with a
    /// gold arrow box under it and a pulsing ring, over the place to click in the world or on a button.
    /// In the Department Store, when the choice is the player's, every section wears a gold label of its own.
    /// The fishing coach (in place of the task bar while fishing): four lamps, Cast, Wait, Hook and Reel, the one in
    /// turn lit and pulsing and the ones behind it green; a signal with one word (Hold, Wait, Click!, Reel) in the colour
    /// of what to do; and one instruction.
    /// The progress card at the top left, from the character screen to the goodbye, and its Skip question, are
    /// SidTourBar's (below).</summary>
    public sealed partial class SidTutorial
    {
        RectTransform panel, stage, bubble, offerRow, pin, pointer, halo, chip, coach, lampGlow, onward;
        RawImage summer;
        Text words, chapterLabel, pinText, chipText, coachText, signalText;
        Image pinFace, signalFace;
        internal Button TargetButton, ChipButton, StopFishingButton, ContinueButton;
        /// <summary>The progress card's Skip (it asks first: SidTourBar.SkipNow).</summary>
        internal Button SkipButton => SidTourBar.Skip;
        /// <summary>The first button of this stop (Show me my home, Try fishing, Finish the tour…), if it has one.</summary>
        internal Button StartButton => offerButtons.Count > 0 && offerButtons[0] && offerButtons[0].gameObject.activeInHierarchy ? offerButtons[0] : null;
        internal Button Choice(int i) => i < offerButtons.Count ? offerButtons[i] : null;
        internal bool Expanded => expanded;
        internal string Words => words ? words.text : "";
        internal string TaskLine => TaskNow();
        /// <summary>The task bar sits at the bottom of the screen (not at the top, over a window).</summary>
        internal bool TaskBarLow => chip && chip.gameObject.activeInHierarchy && chipLow;
        /// <summary>The marker over the place to click is on screen.</summary>
        internal bool MarkerShown => pin && pin.gameObject.activeInHierarchy;
        /// <summary>The fishing coach is up (checks), and the lamp that is lit on it (0 cast … 3 reel, 4: landed).</summary>
        internal bool CoachShown => coach && coach.gameObject.activeInHierarchy;
        internal int CoachLamp => FishCue().lamp;
        readonly List<(string label, Action act, bool primary)> offers = new List<(string, Action, bool)>();
        readonly List<Button> offerButtons = new List<Button>();
        readonly List<Image> lamps = new List<Image>(), links = new List<Image>();
        readonly List<Text> lampNames = new List<Text>();
        /// <summary>The gold labels over the store's sections while the player explores it (Step.StoreMore).</summary>
        readonly List<(Button button, SidInteractable point)> aisles = new List<(Button, SidInteractable)>();
        internal Button SectionPin(string id) => aisles.FirstOrDefault(a => a.point && a.point.id == id).button;
        bool expanded, sticky, armed, cheering, pointFromSide, chipLow;
        string line, pinName, chipShown, coachShown;
        SidSummer.Pose pose;
        float cheerUntil, shownAt, pop, chipPop, toastDown;
        /// <summary>The picture for the next word of praise, when thumbs-up or clapping would not suit it.</summary>
        SidSummer.Pose? cheerPose;
        int praise;
        Vector3 lastSpot;
        const float BubbleX = 304, BubbleWidth = 780, OfferHeight = 66, PinHeight = 72, CoachGap = 236, OnwardHeight = 60, ArrowBox = 56;
        static readonly Color Gold = SidUI.Hex("#FFD868"), GoldLight = SidUI.Hex("#FFF4C9"), LampOff = SidUI.Hex("#C9CFD8");
        /// <summary>The tour's stages, as the progress card counts them: the character screen, then the five chapters in
        /// town and Town view.</summary>
        internal static readonly string[] Stages = { "Your look", "Home", "Drive", "Store", "Bank", "Waterfront", "Town view" };
        static readonly string[] FishSteps = { "Cast", "Wait", "Hook", "Reel" };

        void Offer(string label, Action act, bool primary = true) => offers.Add((label, act, primary));

        int Chapter => Current <= Step.LeaveHome ? 0 : Current <= Step.Retry ? 1 : Current <= Step.LeaveStore ? 2 :
            Current <= Step.LeaveBank ? 3 : Current <= Step.Fished ? 4 : 5;
        /// <summary>The stage on the progress card (0 is the character screen, before the town).</summary>
        internal int Stage => Chapter + 1;

        void Build()
        {
            // (a replay builds the stage again: nothing of the last one may be left in these lists)
            offerButtons.Clear(); offers.Clear(); lamps.Clear(); links.Clear(); lampNames.Clear(); aisles.Clear();
            chipShown = coachShown = null; toastDown = 0;
            panel = SidUI.New("Summer’s tour", SidUI.RootRT).Fill();
            stage = SidUI.New("Stage", panel).At(Vector2.zero, Vector2.zero, new Vector2(BubbleX + BubbleWidth + 40, 660));

            bubble = SidDesign.Panel(stage, "Summer’s words");
            bubble.At(Vector2.zero, new Vector2(BubbleX, 30), new Vector2(BubbleWidth, 220));
            var hush = bubble.gameObject.AddComponent<Button>();            // a click on her words skips the word of praise
            hush.transition = Selectable.Transition.None; hush.navigation = new Navigation { mode = Navigation.Mode.None };
            hush.onClick.AddListener(() => { if (cheering) EndCheer(); });
            var tail = SidUI.Icon(bubble, SidDesign.BubbleTail, SidDesign.Strokes, 30);
            tail.raycastTarget = false; tail.preserveAspect = false;
            tail.rectTransform.At(Vector2.zero, new Vector2(-17, 64), new Vector2(32, 19));
            tail.rectTransform.pivot = new Vector2(.5f, .5f);
            tail.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);
            var name = SidDesign.Label(bubble, SidSummer.Name, SidDesign.Type.H3, SidDesign.Primary);
            name.fontSize = 34;
            name.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(34, -64), new Vector2(-34, -14));
            chapterLabel = SidUI.Label(bubble, "", 22, SidDesign.SecondaryBold, SidDesign.FontSoft, TextAnchor.MiddleRight, "Chapter");
            chapterLabel.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(180, -62), new Vector2(-32, -16));
            words = SidUI.Label(bubble, "", 30, SidDesign.SecondarySemiBold, SidDesign.FontColor, TextAnchor.UpperLeft, "Words");
            words.lineSpacing = 1.14f;
            offerRow = SidUI.New("Choices", bubble);
            offerRow.Place(Vector2.zero, new Vector2(1, 0), new Vector2(34, 60), new Vector2(-34, 60 + OfferHeight));

            // Continue · Enter: her words away, and on to the thing to do
            var edge = SidUI.Panel(bubble, SidDesign.Strokes, SidUI.Pill, "Continue");
            onward = edge.rectTransform.At(new Vector2(1, 0), new Vector2(-30, 24), new Vector2(246, OnwardHeight));
            var face = SidUI.Panel(onward, Color.white, SidUI.Pill, "Face");
            face.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(2, 5), new Vector2(-2, -2));
            var go = SidUI.Label(face.transform, "Continue", 25, SidDesign.SecondaryBold, SidDesign.FontColor, TextAnchor.MiddleLeft, "Label");
            go.raycastTarget = false;
            go.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(26, 0), new Vector2(-104, 0));
            var key = SidUI.Panel(face.transform, SidDesign.Strokes, SidUI.Round, "Key");
            key.raycastTarget = false;
            key.rectTransform.At(new Vector2(1, .5f), new Vector2(-8, 0), new Vector2(86, 40));
            var enter = SidUI.Label(key.transform, "Enter", 20, SidDesign.SecondaryBold, Color.white, TextAnchor.MiddleCenter, "Enter");
            enter.raycastTarget = false; enter.rectTransform.Fill();
            ContinueButton = onward.gameObject.AddComponent<Button>(); ContinueButton.targetGraphic = face;
            ContinueButton.navigation = new Navigation { mode = Navigation.Mode.None };
            ContinueButton.onClick.AddListener(() => { SidAudio.Click(); Dismiss(); });
            onward.gameObject.AddComponent<SidHover>();

            // (over her words, so an open hand reaches across the bubble's edge)
            summer = SidUI.New("Summer", stage).gameObject.AddComponent<RawImage>();
            summer.raycastTarget = false;
            summer.rectTransform.At(Vector2.zero, new Vector2(-46, -190), new Vector2(384, 576));
            summer.rectTransform.pivot = new Vector2(.5f, 0);
            summer.rectTransform.anchoredPosition = new Vector2(-46 + 192, -190);

            // the task bar, for when her words are away
            chip = TaskBar(panel, out chipText);
            ChipButton = chip.gameObject.AddComponent<Button>();
            ChipButton.transition = Selectable.Transition.None; ChipButton.navigation = new Navigation { mode = Navigation.Mode.None };
            ChipButton.onClick.AddListener(() => { SidAudio.Click(); Expand(); });
            chip.gameObject.AddComponent<SidHover>();
            chip.gameObject.SetActive(false);

            BuildCoach();

            // the marker: a gold label like the town's location pins, and a gold arrow box under it
            halo = SidUI.Panel(panel, new Color(Gold.r, Gold.g, Gold.b, .5f), SidUI.Ring, "Marker glow").rectTransform;
            halo.GetComponent<Image>().raycastTarget = false;
            halo.At(Vector2.one * .5f, Vector2.zero, new Vector2(160, 160));
            pin = GoldPin(panel, "Guide marker", PinHeight, 28, out pinText, out pinFace);
            TargetButton = pin.gameObject.AddComponent<Button>(); TargetButton.targetGraphic = pinFace;
            TargetButton.navigation = new Navigation { mode = Navigation.Mode.None };
            TargetButton.onClick.AddListener(() => { SidAudio.Click(); Select(); });
            pin.gameObject.AddComponent<SidHover>();
            // (while fishing on the tour: the way out, for a player who has had enough)
            StopFishingButton = SidDesign.Button(panel, "Stop fishing", () => { if (SidFishing.Current) SidFishing.Current.Quit(); },
                SidDesign.ButtonKind.Secondary, 260, height: OfferHeight, type: SidDesign.Type.GeneralBold);
            ((RectTransform)StopFishingButton.transform).At(Vector2.zero, new Vector2(48, 44), new Vector2(260, OfferHeight));
            StopFishingButton.gameObject.SetActive(false);
            pointer = GoldBox(panel, "Guide arrow");
            var arrow = SidSettingsUI.Icon(pointer.GetChild(pointer.childCount - 1), "arrow", SidDesign.Strokes);
            arrow.At(Vector2.one * .5f, Vector2.zero, new Vector2(30, 30));
            arrow.localRotation = Quaternion.Euler(0, 0, -90);          // (the glyph points right: down, at the place)
        }

        /// <summary>A gold box with a dark outline and a light inner edge (the town's location pins, in the tour's gold).
        /// The last child is the face, for what goes on it.</summary>
        static RectTransform GoldBox(Transform parent, string name, float radius = 14)
        {
            var outline = SidUI.Panel(parent, SidDesign.Strokes, SidUI.Round, name);
            outline.raycastTarget = false;
            outline.pixelsPerUnitMultiplier = 16f / radius;
            var rt = outline.rectTransform.At(Vector2.one * .5f, Vector2.zero, new Vector2(ArrowBox, ArrowBox));
            var light = SidUI.Panel(rt, GoldLight, SidUI.Round, "Edge");
            light.raycastTarget = false; light.pixelsPerUnitMultiplier = 16f / (radius - 2);
            light.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(2, 2), new Vector2(-2, -2));
            var face = SidUI.Panel(rt, Gold, SidUI.Round, "Face");
            face.raycastTarget = false; face.pixelsPerUnitMultiplier = 16f / (radius - 4);
            face.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(5, 7), new Vector2(-5, -4));
            return rt;
        }

        /// <summary>A gold label: the pin's stepped plus, then the words.</summary>
        static RectTransform GoldPin(Transform parent, string name, float height, int size, out Text text, out Image face)
        {
            var rt = GoldBox(parent, name, 16);
            rt.sizeDelta = new Vector2(260, height);
            face = rt.GetChild(rt.childCount - 1).GetComponent<Image>();
            face.raycastTarget = true;
            var mark = SidPinUI.Plus(face.transform, SidDesign.Strokes);
            mark.raycastTarget = false;
            mark.rectTransform.At(new Vector2(0, .5f), new Vector2(16, 0), new Vector2(18, 18));
            text = SidUI.Label(face.transform, "", size, SidDesign.SecondaryBold, SidDesign.FontColor, TextAnchor.MiddleCenter);
            text.raycastTarget = false;
            text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(40, 0), new Vector2(-14, 0));
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return rt;
        }

        /// <summary>The task bar: a white bar with her face on a tile and the one thing to do.</summary>
        static RectTransform TaskBar(Transform parent, out Text text)
        {
            var edge = SidUI.Panel(parent, SidDesign.Strokes, SidUI.Round, "Task bar", true);
            var rt = edge.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, 0);
            var paper = SidUI.Panel(rt, Color.white, SidUI.Round, "Paper");
            paper.raycastTarget = false;
            paper.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(2, 5), new Vector2(-2, -2));
            var tile = SidUI.Panel(rt, SidUI.Hex("#74A7E8"), SidUI.Round, "Tile");
            tile.raycastTarget = false;
            tile.rectTransform.At(new Vector2(0, .5f), new Vector2(12, 1.5f), new Vector2(64, 64));
            var mask = SidUI.Panel(tile.transform, Color.white, SidUI.Round, "Face");
            mask.raycastTarget = false; mask.rectTransform.Fill(3);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var head = SidUI.Icon(mask.transform, SidSummer.FaceSprite, Color.white, 58);
            head.rectTransform.Fill(); head.preserveAspect = false; head.raycastTarget = false;
            text = SidUI.Label(rt, "", 26, SidDesign.SecondaryBold, SidDesign.FontColor, TextAnchor.MiddleLeft);
            text.raycastTarget = false; text.lineSpacing = 1.05f;
            text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(TaskLeft, 5), new Vector2(-TaskRight, -2));
            return rt;
        }
        const float TaskLeft = 94, TaskRight = 30;

        /// <summary>One line when it fits in <paramref name="max"/>, two lines otherwise.</summary>
        static void FitTaskBar(RectTransform bar, Text text, float max)
        {
            float one = text.preferredWidth + TaskLeft + TaskRight + 4;
            if (one <= max) { bar.sizeDelta = new Vector2(Mathf.Max(360, one), 84); return; }
            bar.sizeDelta = new Vector2(max, Mathf.Min(150, SidUI.TextHeight(text, max - TaskLeft - TaskRight) + 40));
        }

        /// <summary>The fishing coach: a row of four numbered lamps joined by a line, and under it the signal (one word on
        /// a coloured plate) beside the instruction.</summary>
        void BuildCoach()
        {
            const float width = 1060, height = 246, gap = CoachGap;
            coach = SidDesign.Panel(panel, "Fishing coach");
            coach.At(new Vector2(.5f, 1), new Vector2(0, -22), new Vector2(width, height));
            foreach (var graphic in coach.GetComponentsInChildren<Graphic>()) graphic.raycastTarget = false;      // (the mouse belongs to the rod)
            var row = SidUI.New("Steps", coach).At(new Vector2(.5f, 1), new Vector2(0, -20), new Vector2(width - 60, 110));
            for (int i = 0; i < FishSteps.Length - 1; i++)
            {
                var link = SidUI.Panel(row, LampOff, SidUI.Pill, "Link");
                link.raycastTarget = false;
                link.rectTransform.At(new Vector2(.5f, 1), new Vector2((i - 1.5f) * gap + gap * .5f, -32), new Vector2(gap - 84, 8));
                link.rectTransform.pivot = new Vector2(.5f, .5f);
                links.Add(link);
            }
            lampGlow = SidUI.Panel(row, Gold, SidUI.Ring, "Lamp glow").rectTransform;
            lampGlow.GetComponent<Image>().raycastTarget = false;
            lampGlow.At(new Vector2(.5f, 1), new Vector2(0, -32), new Vector2(104, 104));
            lampGlow.pivot = Vector2.one * .5f;
            for (int i = 0; i < FishSteps.Length; i++)
            {
                float x = (i - 1.5f) * gap;
                var rim = SidUI.Panel(row, SidDesign.Strokes, SidUI.Circle, "Lamp " + FishSteps[i]);
                rim.raycastTarget = false;
                rim.rectTransform.At(new Vector2(.5f, 1), new Vector2(x, -32), new Vector2(64, 64));
                rim.rectTransform.pivot = Vector2.one * .5f;
                var lamp = SidUI.Panel(rim.transform, LampOff, SidUI.Circle, "Light");
                lamp.raycastTarget = false; lamp.rectTransform.Fill(4);
                var number = SidUI.Label(lamp.transform, (i + 1).ToString(), 30, SidDesign.PrimaryBold, Color.white, TextAnchor.MiddleCenter, "Number");
                number.rectTransform.Fill();
                var caption = SidUI.Label(row, FishSteps[i], 24, SidDesign.SecondaryBold, SidDesign.FontSoft, TextAnchor.MiddleCenter, "Name");
                caption.rectTransform.At(new Vector2(.5f, 1), new Vector2(x, -68), new Vector2(200, 36));
                lamps.Add(lamp); lampNames.Add(caption);
            }
            signalFace = SidUI.Panel(coach, SidDesign.Tertiary, SidDesign.Rounded, "Signal");
            signalFace.raycastTarget = false;
            signalFace.rectTransform.At(Vector2.zero, new Vector2(30, 26), new Vector2(200, 76));
            signalText = SidUI.Label(signalFace.transform, "", 34, SidDesign.PrimaryBold, Color.white, TextAnchor.MiddleCenter, "Word");
            signalText.rectTransform.Fill();
            coachText = SidUI.Label(coach, "", 30, SidDesign.SecondaryBold, SidDesign.FontColor, TextAnchor.MiddleLeft, "Instruction");
            coachText.lineSpacing = 1.08f;
            coachText.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(254, 16), new Vector2(-30, 112));
            coach.gameObject.SetActive(false);
        }

        /// <summary>A gold label over every section of the Department Store once the choice is the player's: a click on one
        /// walks up to it and opens its shop, as often as they like.  (The store's own markers are put away during the tour.)</summary>
        void BuildAisles()
        {
            foreach (var aisle in aisles) if (aisle.button) Destroy(aisle.button.gameObject);
            aisles.Clear();
            if (Current != Step.StoreMore || !SidDepartmentStore.I) return;
            foreach (var point in SidDepartmentStore.I.ShopPoints)
            {
                var section = point && point.isActiveAndEnabled ? SidDeptCatalog.Get(point.id) : null;
                if (section == null) continue;
                var label = GoldPin(panel, "Section " + section.id, 62, 26, out var text, out var face);
                label.SetAsFirstSibling();          // (under Summer and her words)
                text.text = section.name;
                label.sizeDelta = new Vector2(Mathf.Clamp(text.preferredWidth + 88, 170, 400), 62);
                var button = label.gameObject.AddComponent<Button>(); button.targetGraphic = face;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                var chosen = point;
                button.onClick.AddListener(() => { SidAudio.Click(); Browse(chosen); });
                label.gameObject.AddComponent<SidHover>();
                label.gameObject.SetActive(false);
                aisles.Add((button, point));
            }
        }

        /// <summary>Light the coach's lamps for the step in turn and put its word and instruction up.</summary>
        void ShowCoach(float now, bool calm)
        {
            var cue = FishCue();
            for (int i = 0; i < lamps.Count; i++)
            {
                bool done = i < cue.lamp, lit = i == cue.lamp;
                lamps[i].color = done ? SidDesign.Success : lit ? cue.colour : LampOff;
                lamps[i].transform.parent.localScale = Vector3.one * (lit ? 1.18f : 1);
                lampNames[i].color = lit ? SidDesign.FontColor : SidDesign.FontSoft;
                if (i < links.Count) links[i].color = done ? SidDesign.Success : LampOff;
            }
            bool glow = cue.lamp < lamps.Count && !calm;
            if (lampGlow.gameObject.activeSelf != glow) lampGlow.gameObject.SetActive(glow);
            if (glow)
            {
                // (a bite is urgent: the ring beats faster)
                float beat = Mathf.Repeat(now * (cue.lamp == 2 ? 2.6f : 1.1f), 1);
                lampGlow.anchoredPosition = new Vector2((cue.lamp - 1.5f) * CoachGap, -32);
                lampGlow.localScale = Vector3.one * (.8f + .7f * beat);
                lampGlow.GetComponent<Image>().color = new Color(cue.colour.r, cue.colour.g, cue.colour.b, .85f * (1 - beat));
            }
            // the signal: the colour says what the hands do; on a bite it flashes
            bool flash = cue.lamp == 2 && !calm && Mathf.Repeat(now * 5, 1) < .5f;
            // (white letters, but navy ones on the amber plate, where white is hard to read)
            var ink = cue.colour == SidDesign.Tertiary ? SidDesign.Strokes : Color.white;
            signalFace.color = flash ? Color.white : cue.colour;
            signalText.color = flash ? cue.colour : ink;
            string shown = cue.signal + "|" + cue.line;
            if (coachShown == shown) return;
            coachShown = shown;
            signalText.text = cue.signal; coachText.text = cue.line;
            pop = calm ? 0 : 1;
        }

        // ---------------------------------------------------------------- her words
        void Present(string chapter, string text, string label, SidSummer.Pose stance, string cheer, bool stays)
        {
            line = text; pose = stance; pinName = label; sticky = stays;
            chapterLabel.text = chapter;
            SidUI.Clear(offerRow); offerButtons.Clear();
            // the main choice (the blue one) on the right, the other on its left; the row ends at the bubble's right edge
            var widths = offers.Select(o => Mathf.Clamp(84 + o.label.Length * 15f, 200, 380)).ToList();
            foreach (var offer in offers)
            {
                var b = SidDesign.Button(offerRow, offer.label, offer.act, offer.primary ? SidDesign.ButtonKind.Primary : SidDesign.ButtonKind.Secondary,
                    widths[offerButtons.Count], height: OfferHeight, type: SidDesign.Type.GeneralBold);
                offerButtons.Add(b);
            }
            var order = Enumerable.Range(0, offers.Count).OrderBy(i => offers[i].primary ? 1 : 0).ToList();
            float right = 0;
            for (int k = order.Count - 1; k >= 0; k--)
            {
                int i = order[k];
                ((RectTransform)offerButtons[i].transform).At(new Vector2(1, .5f), new Vector2(-right, 0), new Vector2(widths[i], OfferHeight));
                right += widths[i] + 16;
            }
            expanded = true; armed = false; chipShown = null;
            BuildAisles();
            if (!string.IsNullOrEmpty(cheer))
            {
                cheering = true;
                cheerUntil = Time.unscaledTime + Mathf.Clamp(1.2f + cheer.Length * .04f, 2f, 3.4f);
                Say(cheer, cheerPose ?? (praise++ % 2 == 0 ? SidSummer.Pose.Thumbs : SidSummer.Pose.Clap), false);
            }
            else { cheering = false; Say(line, pose, true); }
            cheerPose = null;
        }

        void EndCheer()
        {
            if (!cheering) return;
            cheering = false;
            Say(line, pose, true);
        }

        /// <summary>Put a line in the bubble and size the bubble to it: with this stop's buttons, or with Continue.</summary>
        void Say(string text, SidSummer.Pose stance, bool choices)
        {
            bool buttons = choices && offerButtons.Count > 0;
            offerRow.gameObject.SetActive(buttons);
            onward.gameObject.SetActive(!buttons);
            words.text = text;
            summer.texture = SidSummer.Picture(stance);
            float height = SidUI.TextHeight(words, BubbleWidth - 68) + 6;
            float under = buttons ? 74 + OfferHeight : 38 + OnwardHeight;
            words.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(34, under), new Vector2(-34, -72));
            bubble.sizeDelta = new Vector2(BubbleWidth, Mathf.Max(190, 72 + height + under + 8));
            shownAt = Time.unscaledTime; armed = false;
            pop = SidSave.Settings.reduceMotion ? 0 : 1;
            SidAudio.Play("pop", .22f, true);
        }

        /// <summary>Bring Summer and her words back (a click on the task bar does this).</summary>
        internal void Expand()
        {
            if (expanded) return;
            expanded = true; armed = false; shownAt = Time.unscaledTime;
            pop = SidSave.Settings.reduceMotion ? 0 : 1;
        }

        /// <summary>She steps aside by herself: the player set off, or opened a screen (not at a stop that waits for them).</summary>
        void Collapse()
        {
            if (!expanded || sticky) return;
            cheering = false;
            if (words.text != line) Say(line, pose, true);
            expanded = false;
        }

        /// <summary>Continue · Enter: the word of praise gives way to the next thing to do; her words give way to the task
        /// bar and the marker.  (A stop with a choice waits for one of its buttons.)</summary>
        internal void Dismiss()
        {
            if (!expanded) return;
            if (cheering) { EndCheer(); return; }
            if (offers.Count > 0) return;
            expanded = false;
        }

        /// <summary>A finished stop: a chime and a little paper in the air.</summary>
        void Celebrate()
        {
            SidAudio.Play("success", .4f, true);
            SidSummer.Confetti(new Vector2(-620, -250), 26);
        }

        // ---------------------------------------------------------------- every frame
        void LateUpdate()
        {
            if (!Active) return;
            var game = SidGame.I; var player = SidPlayer.I;
            if (!game || !player) return;
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
            bool calm = SidSave.Settings.reduceMotion;
            bool play = game.Mode == SidGame.GameMode.Play;
            bool window = SidWindows.HasOpen || SidAtm.IsOpen || SidChoreBoard.IsOpen;
            bool overview = SidTownOverview.Active && !SidTownOverview.Busy && !SidTownOverview.Returning && !window;
            bool free = (play && !window) || overview;
            var spot = player.transform.position;
            bool moving = !SidVehicle.Driving && (player.Click.Active || (spot - lastSpot).sqrMagnitude > .0004f);
            lastSpot = spot;

            // a word of praise, then the next thing to do; she steps aside as the player sets off
            if (cheering && now >= cheerUntil) EndCheer();
            if (expanded && !sticky && !cheering)
            {
                if (!moving && now - shownAt > .5f) armed = true;
                if ((armed && moving && play) || window || SidDecor.Active) Collapse();
            }

            pop = Mathf.Max(0, pop - dt / .22f);
            float bounce = pop * pop;
            bool showStage = free && expanded;
            if (stage.gameObject.activeSelf != showStage) stage.gameObject.SetActive(showStage);
            if (showStage)
            {
                float fit = Mathf.Min(1, Mathf.Min(panel.rect.width / 1700f, panel.rect.height / 760f));
                stage.localScale = Vector3.one * fit;
                bubble.localScale = Vector3.one * (1 - .06f * bounce);
                float breath = calm ? 0 : 4 * Mathf.Sin(now * 2.2f);
                summer.rectTransform.anchoredPosition = new Vector2(146, -190 + breath + 14 * bounce);
                // Enter is Continue (the Skip question, when it is up, has the keys)
                if ((Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) && !SidTourBar.Asking && now - shownAt > .15f)
                {
                    if (cheering) EndCheer();
                    else if (offers.Count == 0) { SidAudio.Click(); Dismiss(); }
                }
            }
            // her words are up and wait for Continue: the marker comes after them
            bool reading = showStage && offers.Count == 0;
            // walking a leg (the avenue, the pier): gold arrows on the ground lead the way
            SidTourArrows.Draw(walkTo.HasValue && !reading && play && !window && !player.InInterior && !SidRoom.Current && !SidVehicle.Driving);

            // while fishing the coach has the top of the screen; otherwise the task bar stands in for her
            string doing = TaskNow();
            bool fishing = Current == Step.Fish && SidFishing.Current;
            if (StopFishingButton.gameObject.activeSelf != fishing) StopFishingButton.gameObject.SetActive(fishing);
            if (coach.gameObject.activeSelf != fishing) { coach.gameObject.SetActive(fishing); coachShown = null; }
            if (fishing)
            {
                ShowCoach(now, calm);
                // (the casting bar is on screen only while it is the thing to use: one bar at a time)
                var cast = SidFishing.Current.PowerBar; bool casting = SidFishing.Current.Stage == 0 && caught == null;
                if (cast && cast.gameObject.activeSelf != casting) cast.gameObject.SetActive(casting);
                coach.localScale = Vector3.one * Mathf.Min(1, (panel.rect.width - 40) / coach.sizeDelta.x) * (1 + .04f * bounce);
            }
            bool showChip = !showStage && !fishing && !string.IsNullOrEmpty(doing) &&
                (((play || SidDecor.Active || window) && !SidTownOverview.Active) || overview);
            if (chip.gameObject.activeSelf != showChip) chip.gameObject.SetActive(showChip);
            if (showChip && chipShown != doing)
            {
                chipShown = doing; chipText.text = doing;
                FitTaskBar(chip, chipText, Mathf.Min(980, panel.rect.width - 60));
                chipPop = calm ? 0 : 1;          // (a new thing to do: the bar gives a little jump)
            }
            // at the bottom of the screen; over a window, a shop's page or the decorating tray, at the top
            bool low = !window && !SidDecor.Active && !SidDeptShop.IsOpen;
            if (low != chipLow || chip.pivot.y != (low ? 0 : 1))
            {
                chipLow = low;
                chip.anchorMin = chip.anchorMax = chip.pivot = new Vector2(.5f, low ? 0 : 1);
            }
            // (over a section of the Department Store the bar sits inside the page's top bar, clear of its banner)
            chip.anchoredPosition = new Vector2(0, low ? 118 : SidDeptShop.IsOpen ? -2 : -22);
            chipPop = Mathf.Max(0, chipPop - dt / .25f);
            chip.localScale = Vector3.one * (1 + .08f * chipPop * chipPop);
            float down = fishing ? coach.sizeDelta.y * coach.localScale.y + 14 : showChip && !low ? chip.sizeDelta.y + 14 : 0;
            // (the game's own messages drop below her cards)
            if (!Mathf.Approximately(down, toastDown)) { toastDown = down; SidHUD.I?.SetToastOffset(down); }
            // windows, the bank machine and the decorating tray are drawn after the tour: keep its card and arrow over them
            if ((window || SidDecor.Active || fishing) && panel.GetSiblingIndex() != panel.parent.childCount - 1) panel.SetAsLastSibling();

            // the store's sections, each under its own label, while the choice is the player's
            bool pickAisle = Current == Step.StoreMore && play && !window && !going && !cheering;
            for (int i = 0; i < aisles.Count; i++)
            {
                var aisle = aisles[i];
                bool on = pickAisle && aisle.button && aisle.point && aisle.point.isActiveAndEnabled;
                if (aisle.button && aisle.button.gameObject.activeSelf != on) aisle.button.gameObject.SetActive(on);
                if (!on) continue;
                var shelf = SidCamera.I.cam.WorldToScreenPoint(aisle.point.transform.position + Vector3.up * 1.3f);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(panel, shelf, null, out var above);
                float lift = calm ? 0 : 7 * Mathf.Abs(Mathf.Sin(now * 3 + i * .9f));
                ((RectTransform)aisle.button.transform).anchoredPosition = above + Vector2.up * (20 + lift);
            }

            // the marker over the place to click
            var place = MarkerPlace();
            bool centre = Current == Step.Choose && !window;
            bool showPin = !reading && !string.IsNullOrEmpty(pinName) && (place.HasValue || centre) &&
                ((play && !window) || (overview && Current == Step.HomePin));
            var button = showPin ? null : Highlight();
            bool markButton = !reading && button && button.gameObject.activeInHierarchy && (free || window || SidDecor.Active || fishing);
            pin.gameObject.SetActive(showPin);
            pointer.gameObject.SetActive(showPin || markButton);
            halo.gameObject.SetActive((showPin && !centre || markButton) && !calm);
            if (!showPin && !markButton) return;

            float hop = calm ? 0 : 8 * Mathf.Abs(Mathf.Sin(now * 4));
            float pulse = Mathf.Repeat(now * .9f, 1);
            halo.localScale = Vector3.one * (.45f + .75f * pulse);
            halo.GetComponent<Image>().color = new Color(Gold.r, Gold.g, Gold.b, .8f * (1 - pulse));
            var bounds = panel.rect;
            const float reach = ArrowBox * .5f + 8;          // (from an edge to the middle of the arrow box)
            if (markButton)
            {
                // above the button, or under it when the button sits at the top of the screen
                var top = RectTransformUtility.WorldToScreenPoint(null, button.TransformPoint(new Vector3(button.rect.center.x, button.rect.yMax, 0)));
                var bottom = RectTransformUtility.WorldToScreenPoint(null, button.TransformPoint(new Vector3(button.rect.center.x, button.rect.yMin, 0)));
                RectTransformUtility.ScreenPointToLocalPointInRectangle(panel, top, null, out var over);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(panel, bottom, null, out var below);
                halo.anchoredPosition = (over + below) * .5f;
                if (pointFromSide)
                {
                    var edge = RectTransformUtility.WorldToScreenPoint(null, button.TransformPoint(new Vector3(button.rect.xMax, button.rect.center.y, 0)));
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(panel, edge, null, out var right);
                    pointer.localRotation = Quaternion.Euler(0, 0, -90);
                    pointer.anchoredPosition = right + Vector2.right * (reach + hop);
                    halo.anchoredPosition = right - Vector2.right * 40;
                    return;
                }
                bool under = over.y + 90 > bounds.yMax;
                // (a tall tile: the arrow rests on its top edge, clear of the row above)
                float lift = over.y - below.y > 100 ? 12 + hop * .5f : reach + hop;
                pointer.localRotation = Quaternion.Euler(0, 0, under ? 180 : 0);
                pointer.anchoredPosition = under ? below - Vector2.up * (reach + hop) : over + Vector2.up * lift;
                return;
            }
            Vector2 screen;
            if (centre) screen = new Vector2(Screen.width * .5f, Screen.height * .56f);
            else
            {
                var pt = SidCamera.I.cam.WorldToScreenPoint(place.Value);
                // behind the camera: the marker waits on the edge of the screen on that side
                if (pt.z < 0) { pt.x = pt.x < Screen.width * .5f ? Screen.width : 0; pt.y = Screen.height * .5f; }
                screen = pt;
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(panel, screen, null, out var p);
            string label = pinName;
            if (walkTo.HasValue)
            {
                var gap = walkTo.Value - spot; gap.y = 0;
                label = pinName + "  ·  " + Mathf.Max(1, Mathf.RoundToInt(gap.magnitude)) + " m";
            }
            if (pinText.text != label)
            {
                pinText.text = label;
                pin.sizeDelta = new Vector2(Mathf.Clamp(pinText.preferredWidth + 92, 200, 580), PinHeight);
            }
            float half = pin.sizeDelta.x * .5f + 12;
            bool barLow = chip.gameObject.activeSelf && chipLow, barHigh = chip.gameObject.activeSelf && !chipLow;
            p.x = Mathf.Clamp(p.x, bounds.xMin + half, bounds.xMax - half);
            p.y = Mathf.Clamp(p.y, bounds.yMin + (barLow ? 250 : 100), bounds.yMax - (barHigh ? 290 : 190));       // (clear of the task bar)
            pointer.localRotation = Quaternion.identity;
            pin.anchoredPosition = p + Vector2.up * 112;
            pointer.anchoredPosition = p + Vector2.up * (34 + hop);
            halo.anchoredPosition = p;
        }
    }

    /// <summary>Gold arrows on the ground, lit from within and pulsing forward, along the way to the next stop while the
    /// tour has the player walk a leg (the avenue, the pier).  They stand still on the ground (spaced from the end of the
    /// route, not from the player), from a couple of metres ahead to about twenty, and fade in and out at both ends.</summary>
    internal sealed class SidTourArrows : MonoBehaviour
    {
        const int Count = 8;
        const float Spacing = 2.8f, Near = 2.2f, Far = Near + Count * Spacing, Size = 1.9f;
        static SidTourArrows I;
        readonly List<MeshRenderer> marks = new List<MeshRenderer>();
        MaterialPropertyBlock block;
        static readonly int ColorId = Shader.PropertyToID("_Color");
        /// <summary>Checks: how many arrows are on the ground now.</summary>
        internal static int Shown { get; private set; }
        static readonly Color Yellow = SidUI.Hex("#FFD33D"), Rim = SidUI.Hex("#C27A08"), Hot = SidUI.Hex("#FFF6C8");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; Shown = 0; }

        internal static void Draw(bool on)
        {
            if (!on) { Hide(); return; }
            if (!I) I = new GameObject("Tour arrows").AddComponent<SidTourArrows>();
            I.Place();
        }

        internal static void Hide()
        {
            if (!I || Shown == 0) return;
            foreach (var m in I.marks) m.enabled = false;
            Shown = 0;
        }

        void Build()
        {
            var mesh = new Mesh { name = "Tour arrow" };
            mesh.SetVertices(new List<Vector3> { new Vector3(-.5f, 0, -.5f), new Vector3(-.5f, 0, .5f), new Vector3(.5f, 0, .5f), new Vector3(.5f, 0, -.5f) });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateBounds();
            var mat = new Material(Shader.Find("Sidney/Marker") ?? Shader.Find("Sprites/Default")) { name = "Tour arrow", mainTexture = Chevron() };
            block = new MaterialPropertyBlock();
            for (int i = 0; i < Count + 2; i++)
            {
                var go = new GameObject("Arrow " + i);
                go.transform.SetParent(transform, false);
                go.transform.localScale = Vector3.one * Size;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                r.enabled = false;
                marks.Add(r);
            }
        }

        /// <summary>A thick chevron pointing up the texture (forward on the ground): a bright yellow core, lighter down its
        /// middle, an amber rim that keeps it clear on pale paving, and a soft yellow glow round it.</summary>
        static Texture2D Chevron()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Tour arrow", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color[n * n];
            Vector2 a = new Vector2(.16f, .30f), b = new Vector2(.5f, .66f), e = new Vector2(.84f, .30f);
            static float Seg(Vector2 p, Vector2 u, Vector2 v) { var d = v - u; float k = Mathf.Clamp01(Vector2.Dot(p - u, d) / d.sqrMagnitude); return (p - (u + d * k)).magnitude; }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2((x + .5f) / n, (y + .5f) / n);
                    float d = Mathf.Min(Seg(p, a, b), Seg(p, b, e));
                    float body = Mathf.Clamp01((.095f - d) / .015f), core = Mathf.Clamp01((.07f - d) / .015f), hot = Mathf.Clamp01((.03f - d) / .02f);
                    float glow = Mathf.Exp(-(d / .12f) * (d / .12f)) * .55f;
                    var c = Color.Lerp(Color.Lerp(Rim, Yellow, core), Hot, hot * .6f);
                    if (body <= 0) c = Yellow;
                    px[y * n + x] = new Color(c.r, c.g, c.b, Mathf.Max(body, glow));
                }
            t.SetPixels(px); t.Apply(true);
            return t;
        }

        void Place()
        {
            if (marks.Count == 0) Build();
            var plan = SidRoute.Current; var player = SidPlayer.I;
            if (plan == null || plan.points.Count < 2 || !player) { Hide(); return; }
            var pts = plan.points;
            float length = plan.Length;
            float feet = player.transform.position.y;
            bool calm = SidSave.Settings != null && SidSave.Settings.reduceMotion;
            float now = Time.unscaledTime;
            int used = 0;
            // (counted back from the end of the route: the arrows keep their place on the ground as the player walks)
            int first = Mathf.Max(0, Mathf.CeilToInt((length - Far) / Spacing)), last = Mathf.FloorToInt((length - Near) / Spacing);
            for (int m = last; m >= first && used < marks.Count; m--)
            {
                float s = length - m * Spacing;
                if (s > length - 2.2f) continue;           // (not on top of the door or the end of the pier)
                var at = Along(pts, s); var ahead = Along(pts, s + .6f) - Along(pts, s - .6f); ahead.y = 0;
                if (ahead.sqrMagnitude < .0001f) continue;
                at.y = Ground(at, feet);
                var r = marks[used++];
                r.transform.SetPositionAndRotation(at, Quaternion.LookRotation(ahead.normalized));
                // fade in from the far end, out at the player's feet; a glow that runs forward along the row
                float edge = Mathf.Clamp01((s - Near + .4f) / 1.6f) * Mathf.Clamp01((Far - s) / 3f);
                float wave = calm ? 0 : Mathf.Pow(Mathf.Max(0, Mathf.Sin(now * 4.2f - s * .55f)), 2);
                // (the light running forward brightens each arrow in turn; the colours are the texture's)
                block.SetColor(ColorId, new Color(1 + .25f * wave, 1 + .2f * wave, 1 + .1f * wave, edge * (.85f + .15f * wave)));
                r.SetPropertyBlock(block);
                r.enabled = true;
            }
            for (int i = used; i < marks.Count; i++) marks[i].enabled = false;
            Shown = used;
        }

        static Vector3 Along(List<Vector3> pts, float s)
        {
            s = Mathf.Max(0, s);
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var b = pts[i]; a.y = b.y = 0;
                float l = (b - a).magnitude;
                if (s <= l || i == pts.Count - 1) return Vector3.Lerp(a, b, l > .001f ? Mathf.Clamp01(s / l) : 0);
                s -= l;
            }
            var end = pts[pts.Count - 1]; end.y = 0; return end;
        }

        /// <summary>The walkable ground there (the street, the pier's deck), a hair above it.</summary>
        static float Ground(Vector3 at, float feet)
        {
            var probe = new Vector3(at.x, feet, at.z);
            float y = NavMesh.SamplePosition(probe, out var hit, 3f, NavMesh.AllAreas) ? hit.position.y : feet;
            if (Physics.Raycast(new Vector3(at.x, y + .8f, at.z), Vector3.down, out var down, 1.8f, ~((1 << 2) | (1 << 4)), QueryTriggerInteraction.Ignore) && down.normal.y > .8f)
                y = down.point.y;
            return y + .045f;
        }
    }

    /// <summary>The tour's progress card, at the top left from the character screen to the goodbye: Tutorial, the stage
    /// it is at (Your look, Home, Drive, Store, Bank, Waterfront, Town view) and how many there are, a bar with one dot a
    /// stage, and Skip, which asks first (Back to Tutorial, or Skip).  It has a canvas of its own, over the character
    /// screen (a UI Toolkit panel, sorted 12) and the game's windows; the pause menu and settings stay over it.</summary>
    internal sealed class SidTourBar : MonoBehaviour
    {
        static SidTourBar I;
        RectTransform root, card, track, fill, ask;
        Text title, count;
        Button skip, skipNow, back;
        readonly List<Image> dots = new List<Image>();
        int shown = -2;

        internal static Button Skip => I ? I.skip : null;
        /// <summary>The question's Skip and Back to Tutorial (while it is asked).</summary>
        internal static Button SkipNow => Asking ? I.skipNow : null;
        internal static Button BackToTour => Asking ? I.back : null;
        internal static bool Asking => I && I.ask && I.ask.gameObject.activeSelf;
        internal static bool Shown => I && I.card && I.card.gameObject.activeInHierarchy;
        /// <summary>The stage on the card (-1: no card), and its words ("Home 2/7").</summary>
        internal static int StageShown => Shown ? I.shown : -1;
        internal static string Caption => Shown ? I.title.text + " " + I.count.text : "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I) return;
            var go = new GameObject("Tour progress");
            DontDestroyOnLoad(go);
            I = go.AddComponent<SidTourBar>();
        }

        /// <summary>The stage to show now: the tour's, or the character screen before a tour (-1: none).</summary>
        static int Stage()
        {
            if (SidTutorial.Active) return SidTutorial.I.Stage;
            if (SidCustomizer.Creating && !SidTutorial.SkippedEarly && (SidTutorial.Busy || SidTutorial.FromTitle || SidSummer.Expected)) return 0;
            return -1;
        }

        void Update()
        {
            int stage = Stage();
            if (stage < 0)
            {
                if (root && root.gameObject.activeSelf) { root.gameObject.SetActive(false); ask.gameObject.SetActive(false); shown = -2; }
                return;
            }
            if (!root) Build();
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            if (stage != shown)
            {
                shown = stage;
                int n = SidTutorial.Stages.Length;
                title.text = SidTutorial.Stages[Mathf.Clamp(stage, 0, n - 1)];
                count.text = (stage + 1) + "/" + n;
                count.rectTransform.anchoredPosition = new Vector2(96 + Mathf.Min(220, title.preferredWidth) + 10, -40);
                fill.anchorMax = new Vector2((stage + 1f) / n, 1);
                for (int i = 0; i < dots.Count; i++) dots[i].color = i <= stage ? Color.white : SidUI.Hex("#9AA6B5");
            }
            // (decorating: the tray's header has the top left, so the card sits under it)
            card.anchoredPosition = new Vector2(28, SidDecor.Active ? -176 : -24);
            if (Asking && Input.GetKeyDown(KeyCode.Escape)) Close();
        }

        void Build()
        {
            SidUI.Init();
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 13;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            gameObject.AddComponent<GraphicRaycaster>();
            root = SidUI.New("Tour progress", transform).Fill();

            const int n = 7;
            card = SidDesign.Panel(root, "Progress card");
            card.At(new Vector2(0, 1), new Vector2(28, -24), new Vector2(440, 120));
            var tile = SidUI.Panel(card, SidUI.Hex("#74A7E8"), SidUI.Round, "Tile");
            tile.raycastTarget = false;
            tile.rectTransform.At(new Vector2(0, 1), new Vector2(18, -16), new Vector2(62, 62));
            var mask = SidUI.Panel(tile.transform, Color.white, SidUI.Round, "Face");
            mask.raycastTarget = false; mask.rectTransform.Fill(3);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var head = SidUI.Icon(mask.transform, SidSummer.FaceSprite, Color.white, 56);
            head.rectTransform.Fill(); head.preserveAspect = false; head.raycastTarget = false;
            var caption = SidUI.Label(card, "Tutorial", 19, SidDesign.SecondaryBold, SidDesign.FontSoft, TextAnchor.MiddleLeft, "Caption");
            caption.raycastTarget = false;
            caption.rectTransform.At(new Vector2(0, 1), new Vector2(96, -14), new Vector2(200, 24));
            title = SidUI.Label(card, "", 28, SidDesign.PrimaryBold, SidDesign.FontColor, TextAnchor.MiddleLeft, "Stage");
            title.raycastTarget = false; title.horizontalOverflow = HorizontalWrapMode.Overflow;
            title.rectTransform.At(new Vector2(0, 1), new Vector2(96, -38), new Vector2(220, 38));
            count = SidUI.Label(card, "", 20, SidDesign.SecondaryBold, SidDesign.FontSoft, TextAnchor.MiddleLeft, "Count");
            count.raycastTarget = false;
            count.rectTransform.At(new Vector2(0, 1), new Vector2(200, -40), new Vector2(70, 36));
            skip = SidDesign.Button(card, "Skip", Ask, SidDesign.ButtonKind.Secondary, 108, height: 52, type: SidDesign.Type.GeneralBold);
            ((RectTransform)skip.transform).At(new Vector2(1, 1), new Vector2(-16, -18), new Vector2(108, 52));
            // the bar: filled to this stage, one dot a stage
            track = SidUI.Panel(card, SidUI.Hex("#DDE3EC"), SidUI.Pill, "Track").rectTransform;
            track.GetComponent<Image>().raycastTarget = false;
            track.Place(Vector2.zero, new Vector2(1, 0), new Vector2(18, 16), new Vector2(-18, 34));
            fill = SidUI.Panel(track, SidDesign.Primary, SidUI.Pill, "Fill").rectTransform;
            fill.GetComponent<Image>().raycastTarget = false;
            fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(1f / n, 1); fill.offsetMin = fill.offsetMax = Vector2.zero;
            for (int i = 0; i < n; i++)
            {
                var dot = SidUI.Panel(track, Color.white, SidUI.Circle, "Dot " + (i + 1));
                dot.raycastTarget = false;
                dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = dot.rectTransform.pivot = new Vector2((i + .5f) / n, .5f);
                dot.rectTransform.anchoredPosition = Vector2.zero; dot.rectTransform.sizeDelta = new Vector2(8, 8);
                dots.Add(dot);
            }

            // the question: Skip Tutorial?
            ask = SidUI.New("Skip tutorial?", root).Fill();
            var dim = SidUI.Panel(ask, new Color(.08f, .12f, .2f, .45f), null, "Dim");
            dim.rectTransform.Fill();
            var sheet = SidDesign.Panel(ask, "Question");
            sheet.At(Vector2.one * .5f, Vector2.zero, new Vector2(660, 300));
            var heading = SidUI.Label(sheet, "Skip Tutorial?", 46, SidDesign.PrimaryBold, SidDesign.FontColor, TextAnchor.MiddleCenter, "Title");
            heading.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(30, -100), new Vector2(-30, -34));
            var note = SidUI.Label(sheet, "You can take the tour again any time: choose Play tutorial on the title screen.", 23,
                SidDesign.SecondarySemiBold, SidDesign.FontColor, TextAnchor.MiddleCenter, "Note");
            note.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(40, -170), new Vector2(-40, -104));
            back = SidDesign.Button(sheet, "Back to Tutorial", Close, SidDesign.ButtonKind.Secondary, 270, height: 64, type: SidDesign.Type.GeneralBold);
            ((RectTransform)back.transform).At(new Vector2(.5f, 0), new Vector2(-148, 34), new Vector2(270, 64));
            skipNow = SidDesign.Button(sheet, "Skip", SkipTour, SidDesign.ButtonKind.Primary, 270, height: 64, type: SidDesign.Type.GeneralBold);
            ((RectTransform)skipNow.transform).At(new Vector2(.5f, 0), new Vector2(148, 34), new Vector2(270, 64));
            ask.gameObject.SetActive(false);
        }

        void Ask() { SidAudio.Click(); ask.gameObject.SetActive(true); ask.SetAsLastSibling(); }
        void Close() { SidAudio.Click(); ask.gameObject.SetActive(false); }
        void SkipTour()
        {
            SidAudio.Click();
            ask.gameObject.SetActive(false);
            SidTutorial.SkipFromBar();
        }
    }
}
