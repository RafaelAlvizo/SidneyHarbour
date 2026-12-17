using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>What Summer's tour puts on the screen (the route itself is SidTutorial.cs).  Everything is sized to be
    /// read at a glance, and only one of these asks for attention at a time.
    /// The stage: Summer in the bottom-left corner with her words in big letters, the chapter, how far along the tour is,
    /// a button when a stop has one, and Skip tour.  A finished step gets a word of praise first, then the next thing to do.
    /// The stage steps aside when the player starts moving or opens a screen, and a card with her face keeps the
    /// task at the top of the screen (click it, or stand still a moment, and she is back).
    /// The marker: a gold label with a bouncing arrow and a pulsing ring over the place to click, in the world or on a button.
    /// In the Department Store, when the choice is the player's, every other section wears a gold label of its own.
    /// The fishing coach (in place of the task card while fishing): four lamps, Cast, Wait, Hook and Reel, the one in
    /// turn lit and pulsing and the ones behind it green; a signal with one word (Hold, Wait, Click!, Reel) in the colour
    /// of what to do; and one instruction.</summary>
    public sealed partial class SidTutorial
    {
        RectTransform panel, stage, bubble, offerRow, pin, pointer, halo, chip, coach, lampGlow;
        RawImage summer;
        Text words, chapterLabel, pinText, chipText, coachText, signalText;
        Image pinFace, signalFace;
        internal Button TargetButton, ChipButton, SkipButton, StopFishingButton;
        /// <summary>The first button of this stop (Show me my home, Try fishing, Take me home…), if it has one.</summary>
        internal Button StartButton => offerButtons.Count > 0 && offerButtons[0] && offerButtons[0].gameObject.activeInHierarchy ? offerButtons[0] : null;
        internal Button Choice(int i) => i < offerButtons.Count ? offerButtons[i] : null;
        internal bool Expanded => expanded;
        internal string Words => words ? words.text : "";
        internal string TaskLine => TaskNow();
        /// <summary>The fishing coach is up (checks), and the lamp that is lit on it (0 cast … 3 reel, 4: landed).</summary>
        internal bool CoachShown => coach && coach.gameObject.activeInHierarchy;
        internal int CoachLamp => FishCue().lamp;
        readonly List<(string label, Action act, bool primary)> offers = new List<(string, Action, bool)>();
        readonly List<Button> offerButtons = new List<Button>();
        readonly List<Image> pips = new List<Image>(), lamps = new List<Image>(), links = new List<Image>();
        readonly List<Text> lampNames = new List<Text>();
        /// <summary>The gold labels over the store's sections while the player picks one (Step.StoreMore).</summary>
        readonly List<(Button button, SidInteractable point)> aisles = new List<(Button, SidInteractable)>();
        internal Button SectionPin(string id) => aisles.FirstOrDefault(a => a.point && a.point.id == id).button;
        bool expanded, sticky, armed, cheering, pointFromSide;
        string line, pinName, chipShown, coachShown;
        SidSummer.Pose pose;
        float cheerUntil, shownAt, idle, pop, chipPop, toastDown;
        /// <summary>The picture for the next word of praise, when thumbs-up or clapping would not suit it.</summary>
        SidSummer.Pose? cheerPose;
        int praise;
        Vector3 lastSpot;
        const float BubbleX = 304, BubbleWidth = 780, OfferHeight = 66, PinHeight = 72, CoachGap = 236;
        static readonly Color Gold = SidUI.Hex("#FFD868"), LampOff = SidUI.Hex("#C9CFD8");
        static readonly string[] Chapters = { "Home", "Drive", "Store", "Bank", "Waterfront", "Finish" };
        static readonly string[] FishSteps = { "Cast", "Wait", "Hook", "Reel" };

        void Offer(string label, Action act, bool primary = true) => offers.Add((label, act, primary));

        int Chapter => Current <= Step.LeaveHome ? 0 : Current <= Step.Retry ? 1 : Current <= Step.LeaveStore ? 2 :
            Current <= Step.LeaveBank ? 3 : Current <= Step.Fished ? 4 : 5;

        void Build()
        {
            // (a replay builds the stage again: nothing of the last one may be left in these lists)
            pips.Clear(); offerButtons.Clear(); offers.Clear(); lamps.Clear(); links.Clear(); lampNames.Clear(); aisles.Clear();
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

            // how far along: one dot a chapter
            var dots = SidUI.New("Progress", bubble).At(Vector2.zero, new Vector2(34, 22), new Vector2(240, 18));
            for (int i = 0; i < Chapters.Length; i++)
            {
                var dot = SidUI.Panel(dots, SidDesign.Strokes, SidUI.Pill, Chapters[i]);
                dot.raycastTarget = false;
                dot.rectTransform.At(new Vector2(0, .5f), new Vector2(i * 30, 0), new Vector2(22, 12));
                pips.Add(dot);
            }
            var skip = SidUI.Label(bubble, "Skip tour", 22, SidDesign.SecondaryBold, SidDesign.Primary, TextAnchor.MiddleRight, "Skip tour");
            skip.rectTransform.At(new Vector2(1, 0), new Vector2(-30, 8), new Vector2(170, 44));
            skip.raycastTarget = true;
            SkipButton = skip.gameObject.AddComponent<Button>(); SkipButton.targetGraphic = skip;
            SkipButton.navigation = new Navigation { mode = Navigation.Mode.None };
            SkipButton.onClick.AddListener(() =>
            {
                SidAudio.Click();
                Leave();
                SidHUD.I?.Toast("Tour skipped. Play tutorial on the title screen starts it again.", SidUI.Sea, 4);
            });

            // (over her words, so an open hand reaches across the bubble's edge)
            summer = SidUI.New("Summer", stage).gameObject.AddComponent<RawImage>();
            summer.raycastTarget = false;
            summer.rectTransform.At(Vector2.zero, new Vector2(-46, -190), new Vector2(384, 576));
            summer.rectTransform.pivot = new Vector2(.5f, 0);
            summer.rectTransform.anchoredPosition = new Vector2(-46 + 192, -190);

            // the task card, for when she has stepped aside
            chip = SidSummer.Chip(panel, out chipText, out _);
            chip.anchoredPosition = new Vector2(0, -22);
            ChipButton = chip.gameObject.AddComponent<Button>();
            ChipButton.transition = Selectable.Transition.None; ChipButton.navigation = new Navigation { mode = Navigation.Mode.None };
            ChipButton.onClick.AddListener(() => { SidAudio.Click(); Expand(); });
            chip.gameObject.AddComponent<SidHover>();
            chip.gameObject.SetActive(false);

            BuildCoach();

            // the marker
            halo = SidUI.Panel(panel, new Color(Gold.r, Gold.g, Gold.b, .5f), SidUI.Ring, "Marker glow").rectTransform;
            halo.GetComponent<Image>().raycastTarget = false;
            halo.At(Vector2.one * .5f, Vector2.zero, new Vector2(160, 160));
            pinFace = SidUI.Panel(panel, SidDesign.Strokes, SidUI.Pill, "Guide marker", true);
            pin = pinFace.rectTransform.At(Vector2.one * .5f, Vector2.zero, new Vector2(260, PinHeight));
            var face = SidUI.Panel(pin, Gold, SidUI.Pill, "Face");
            face.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(2, 6), new Vector2(-2, -2));
            pinText = SidUI.Label(pin, "", 28, SidDesign.SecondaryBold, SidDesign.FontColor, TextAnchor.MiddleCenter);
            pinText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(12, 6), new Vector2(-12, -2));
            pinText.horizontalOverflow = HorizontalWrapMode.Overflow;
            TargetButton = pin.gameObject.AddComponent<Button>(); TargetButton.targetGraphic = face;
            TargetButton.navigation = new Navigation { mode = Navigation.Mode.None };
            TargetButton.onClick.AddListener(() => { SidAudio.Click(); Select(); });
            pin.gameObject.AddComponent<SidHover>();
            // (while fishing on the tour: the way out, for a player who has had enough)
            StopFishingButton = SidDesign.Button(panel, "Stop fishing", () => { if (SidFishing.Current) SidFishing.Current.Quit(); },
                SidDesign.ButtonKind.Secondary, 260, height: OfferHeight, type: SidDesign.Type.GeneralBold);
            ((RectTransform)StopFishingButton.transform).At(Vector2.zero, new Vector2(48, 44), new Vector2(260, OfferHeight));
            StopFishingButton.gameObject.SetActive(false);
            pointer = SidUI.New("Guide arrow", panel).At(Vector2.one * .5f, Vector2.zero, new Vector2(52, 38));
            for (int i = -1; i <= 1; i += 2)
            {
                var stroke = SidUI.Panel(pointer, Gold, SidUI.Pill);
                stroke.raycastTarget = false;
                stroke.rectTransform.At(Vector2.one * .5f, new Vector2(i * 12, 0), new Vector2(40, 14));
                stroke.rectTransform.localRotation = Quaternion.Euler(0, 0, i * 42);
                var outline = stroke.gameObject.AddComponent<Outline>();
                outline.effectColor = SidDesign.Strokes; outline.effectDistance = new Vector2(2, -2);
            }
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

        /// <summary>A gold label over each section of the Department Store the player has not opened yet: a click on one
        /// walks up to it and opens its shop.  (The store's own markers are put away during the tour.)</summary>
        void BuildAisles()
        {
            foreach (var aisle in aisles) if (aisle.button) Destroy(aisle.button.gameObject);
            aisles.Clear();
            if (Current != Step.StoreMore || !SidDepartmentStore.I) return;
            foreach (var point in SidDepartmentStore.I.ShopPoints)
            {
                var section = point && point.isActiveAndEnabled && point.id != seenSection ? SidDeptCatalog.Get(point.id) : null;
                if (section == null) continue;
                var rim = SidUI.Panel(panel, SidDesign.Strokes, SidUI.Pill, "Section " + section.id, true);
                var label = rim.rectTransform.At(Vector2.one * .5f, Vector2.zero, new Vector2(200, 62));
                label.SetAsFirstSibling();          // (under Summer and her words)
                var face = SidUI.Panel(label, Gold, SidUI.Pill, "Face");
                face.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(2, 6), new Vector2(-2, -2));
                var text = SidUI.Label(label, section.name, 26, SidDesign.SecondaryBold, SidDesign.FontColor, TextAnchor.MiddleCenter);
                text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(12, 6), new Vector2(-12, -2));
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.sizeDelta = new Vector2(Mathf.Clamp(text.preferredWidth + 60, 150, 380), 62);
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
            int at = Chapter;
            for (int i = 0; i < pips.Count; i++)
            {
                pips[i].color = i < at ? SidDesign.Secondary : i == at ? SidDesign.Tertiary : new Color(.18f, .26f, .38f, .22f);
                pips[i].rectTransform.sizeDelta = new Vector2(i == at ? 32 : 22, 12);
                pips[i].rectTransform.anchoredPosition = new Vector2(i * 30 + (i > at ? 10 : 0), 0);
            }
            SidUI.Clear(offerRow); offerButtons.Clear();
            float x = 0;
            foreach (var offer in offers)
            {
                var act = offer.act;
                float width = Mathf.Clamp(84 + offer.label.Length * 15f, 200, 380);
                var b = SidDesign.Button(offerRow, offer.label, act, offer.primary ? SidDesign.ButtonKind.Primary : SidDesign.ButtonKind.Secondary,
                    width, height: OfferHeight, type: SidDesign.Type.GeneralBold);
                ((RectTransform)b.transform).At(new Vector2(0, .5f), new Vector2(x, 0), new Vector2(width, OfferHeight));
                offerButtons.Add(b);
                x += width + 16;
            }
            expanded = true; armed = false; idle = 0; chipShown = null;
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

        /// <summary>Put a line in the bubble and size the bubble to it.</summary>
        void Say(string text, SidSummer.Pose stance, bool choices)
        {
            bool buttons = choices && offerButtons.Count > 0;
            offerRow.gameObject.SetActive(buttons);
            words.text = text;
            summer.texture = SidSummer.Picture(stance);
            float height = SidUI.TextHeight(words, BubbleWidth - 68) + 6;
            float under = buttons ? 74 + OfferHeight : 58;
            words.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(34, under), new Vector2(-34, -72));
            bubble.sizeDelta = new Vector2(BubbleWidth, Mathf.Max(190, 72 + height + under + 8));
            shownAt = Time.unscaledTime; armed = false;
            pop = SidSave.Settings.reduceMotion ? 0 : 1;
            SidAudio.Play("pop", .22f, true);
        }

        /// <summary>Bring Summer and her words back (the task card, or standing still, does this).</summary>
        internal void Expand()
        {
            if (expanded) return;
            expanded = true; armed = false; idle = 0; shownAt = Time.unscaledTime;
            pop = SidSave.Settings.reduceMotion ? 0 : 1;
        }

        void Collapse()
        {
            if (!expanded || sticky) return;
            cheering = false;
            if (words.text != line) Say(line, pose, true);
            expanded = false; idle = 0;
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
            else if (!expanded)
            {
                idle = free && !moving ? idle + dt : 0;
                if (idle > 8) Expand();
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
            }

            // while fishing the coach has the top of the screen; otherwise the task card stands in for her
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
                (play || SidDecor.Active || window) && !SidTownOverview.Active;
            if (chip.gameObject.activeSelf != showChip) chip.gameObject.SetActive(showChip);
            if (showChip && chipShown != doing)
            {
                chipShown = doing; chipText.text = doing;
                SidSummer.FitChip(chip, chipText, Mathf.Min(1100, panel.rect.width - 60));
                chipPop = calm ? 0 : 1;          // (a new thing to do: the card gives a little jump)
            }
            // (over a section of the Department Store the card sits inside the page's top bar, clear of its banner)
            chip.anchoredPosition = new Vector2(0, SidDeptShop.IsOpen ? -2 : -22);
            chipPop = Mathf.Max(0, chipPop - dt / .25f);
            chip.localScale = Vector3.one * (1 + .08f * chipPop * chipPop);
            float down = fishing ? coach.sizeDelta.y * coach.localScale.y + 14 : showChip ? chip.sizeDelta.y + 14 : 0;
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
            bool showPin = !string.IsNullOrEmpty(pinName) && (place.HasValue || centre) &&
                ((play && !window) || (overview && Current == Step.HomePin));
            var button = showPin ? null : Highlight();
            bool markButton = button && button.gameObject.activeInHierarchy && (free || window || SidDecor.Active || fishing);
            pin.gameObject.SetActive(showPin);
            pointer.gameObject.SetActive(showPin || markButton);
            halo.gameObject.SetActive((showPin && !centre || markButton) && !calm);
            if (!showPin && !markButton) return;

            float hop = calm ? 0 : 8 * Mathf.Abs(Mathf.Sin(now * 4));
            float pulse = Mathf.Repeat(now * .9f, 1);
            halo.localScale = Vector3.one * (.45f + .75f * pulse);
            halo.GetComponent<Image>().color = new Color(Gold.r, Gold.g, Gold.b, .8f * (1 - pulse));
            var bounds = panel.rect;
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
                    pointer.anchoredPosition = right + Vector2.right * (32 + hop);
                    halo.anchoredPosition = right - Vector2.right * 40;
                    return;
                }
                bool under = over.y + 80 > bounds.yMax;
                // (a tall tile: the arrow rests on its top edge, clear of the row above)
                float lift = over.y - below.y > 100 ? 8 + hop * .5f : 30 + hop;
                pointer.localRotation = Quaternion.Euler(0, 0, under ? 180 : 0);
                pointer.anchoredPosition = under ? below - Vector2.up * (30 + hop) : over + Vector2.up * lift;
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
                pin.sizeDelta = new Vector2(Mathf.Clamp(pinText.preferredWidth + 64, 190, 560), PinHeight);
            }
            float half = pin.sizeDelta.x * .5f + 12;
            p.x = Mathf.Clamp(p.x, bounds.xMin + half, bounds.xMax - half);
            p.y = Mathf.Clamp(p.y, bounds.yMin + 100, bounds.yMax - (chip.gameObject.activeSelf ? 280 : 180));       // (under the task card)
            pointer.localRotation = Quaternion.identity;
            pin.anchoredPosition = p + Vector2.up * 96;
            pointer.anchoredPosition = p + Vector2.up * (30 + hop);
            halo.anchoredPosition = p;
        }
    }
}
