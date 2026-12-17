using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>What Summer's tour puts on the screen (the route itself is SidTutorial.cs).
    /// The stage: Summer in the bottom-left corner with her words, the chapter, how far along the tour is, a button
    /// when a stop has one, and Skip tour.  A finished step gets a word of praise first, then the next thing to do.
    /// The stage steps aside when the player starts moving or opens a screen, and a small card with her face keeps the
    /// task at the top of the screen (click it, or stand still a moment, and she is back).
    /// The marker: a gold label with a bouncing arrow over the place to click, in the world or on a button.</summary>
    public sealed partial class SidTutorial
    {
        RectTransform panel, stage, bubble, offerRow, pin, pointer, halo, chip, remark;
        RawImage summer;
        Text words, chapterLabel, pinText, chipText;
        Image pinFace;
        internal Button TargetButton, ChipButton, SkipButton, StopFishingButton;
        /// <summary>The first button of this stop (Show me my home, Got it, Continue, Finish tour…), if it has one.</summary>
        internal Button StartButton => offerButtons.Count > 0 && offerButtons[0] && offerButtons[0].gameObject.activeInHierarchy ? offerButtons[0] : null;
        internal Button Choice(int i) => i < offerButtons.Count ? offerButtons[i] : null;
        internal bool Expanded => expanded;
        internal string Words => words ? words.text : "";
        internal string TaskLine => TaskNow();
        readonly List<(string label, Action act, bool primary)> offers = new List<(string, Action, bool)>();
        readonly List<Button> offerButtons = new List<Button>();
        readonly List<Image> pips = new List<Image>();
        bool expanded, sticky, armed, cheering, pointFromSide;
        string line, pinName, chipShown;
        SidSummer.Pose pose;
        float cheerUntil, shownAt, idle, pop, toastDown;
        /// <summary>The picture for the next word of praise, when thumbs-up or clapping would not suit it.</summary>
        SidSummer.Pose? cheerPose;
        int praise;
        Vector3 lastSpot;
        const float BubbleX = 304, BubbleWidth = 660;
        static readonly Color Gold = SidUI.Hex("#FFD868");
        static readonly string[] Chapters = { "Home", "Drive", "Market", "Bank", "Waterfront", "Finish" };

        void Offer(string label, Action act, bool primary = true) => offers.Add((label, act, primary));

        int Chapter => Current <= Step.LeaveHome ? 0 : Current <= Step.Retry ? 1 : Current <= Step.LeaveMarket ? 2 :
            Current <= Step.LeaveBank ? 3 : Current <= Step.Fished ? 4 : 5;

        void Build()
        {
            // (a replay builds the stage again: nothing of the last one may be left in these lists)
            pips.Clear(); offerButtons.Clear(); offers.Clear(); remark = null; chipShown = null; toastDown = 0;
            panel = SidUI.New("Summer’s tour", SidUI.RootRT).Fill();
            stage = SidUI.New("Stage", panel).At(Vector2.zero, Vector2.zero, new Vector2(1000, 640));

            bubble = SidDesign.Panel(stage, "Summer’s words");
            bubble.At(Vector2.zero, new Vector2(BubbleX, 30), new Vector2(BubbleWidth, 200));
            var hush = bubble.gameObject.AddComponent<Button>();            // a click on her words skips the word of praise
            hush.transition = Selectable.Transition.None; hush.navigation = new Navigation { mode = Navigation.Mode.None };
            hush.onClick.AddListener(() => { if (cheering) EndCheer(); });
            var tail = SidUI.Icon(bubble, SidDesign.BubbleTail, SidDesign.Strokes, 30);
            tail.raycastTarget = false; tail.preserveAspect = false;
            tail.rectTransform.At(Vector2.zero, new Vector2(-17, 64), new Vector2(32, 19));
            tail.rectTransform.pivot = new Vector2(.5f, .5f);
            tail.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);
            var name = SidDesign.Label(bubble, SidSummer.Name, SidDesign.Type.H3, SidDesign.Primary);
            name.fontSize = 30;
            name.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(30, -56), new Vector2(-30, -12));
            chapterLabel = SidDesign.Label(bubble, "", SidDesign.Type.LargeBodyBold, SidDesign.FontSoft, TextAnchor.MiddleRight);
            chapterLabel.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(140, -54), new Vector2(-28, -14));
            words = SidUI.Label(bubble, "", 24, SidDesign.SecondarySemiBold, SidDesign.FontColor, TextAnchor.UpperLeft);
            words.lineSpacing = 1.12f;
            offerRow = SidUI.New("Choices", bubble);
            offerRow.Place(Vector2.zero, new Vector2(1, 0), new Vector2(30, 54), new Vector2(-30, 110));

            // how far along: one dot a chapter
            var dots = SidUI.New("Progress", bubble).At(Vector2.zero, new Vector2(30, 20), new Vector2(200, 16));
            for (int i = 0; i < Chapters.Length; i++)
            {
                var dot = SidUI.Panel(dots, SidDesign.Strokes, SidUI.Pill, Chapters[i]);
                dot.raycastTarget = false;
                dot.rectTransform.At(new Vector2(0, .5f), new Vector2(i * 26, 0), new Vector2(18, 10));
                pips.Add(dot);
            }
            var skip = SidDesign.Label(bubble, "Skip tour", SidDesign.Type.LargeBodyBold, SidDesign.Primary, TextAnchor.MiddleRight);
            skip.rectTransform.At(new Vector2(1, 0), new Vector2(-26, 8), new Vector2(140, 40));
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

            // the marker
            halo = SidUI.Panel(panel, new Color(Gold.r, Gold.g, Gold.b, .5f), SidUI.Ring, "Marker glow").rectTransform;
            halo.GetComponent<Image>().raycastTarget = false;
            halo.At(Vector2.one * .5f, Vector2.zero, new Vector2(120, 120));
            pinFace = SidUI.Panel(panel, SidDesign.Strokes, SidUI.Pill, "Guide marker", true);
            pin = pinFace.rectTransform.At(Vector2.one * .5f, Vector2.zero, new Vector2(218, 58));
            var face = SidUI.Panel(pin, Gold, SidUI.Pill, "Face");
            face.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(2, 5), new Vector2(-2, -2));
            pinText = SidUI.Label(pin, "", 22, SidDesign.SecondaryBold, SidDesign.FontColor, TextAnchor.MiddleCenter);
            pinText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(10, 5), new Vector2(-10, -2));
            pinText.horizontalOverflow = HorizontalWrapMode.Overflow;
            TargetButton = pin.gameObject.AddComponent<Button>(); TargetButton.targetGraphic = face;
            TargetButton.navigation = new Navigation { mode = Navigation.Mode.None };
            TargetButton.onClick.AddListener(() => { SidAudio.Click(); Select(); });
            pin.gameObject.AddComponent<SidHover>();
            // (while fishing on the tour: the way out, for a player who has had enough)
            StopFishingButton = SidDesign.Button(panel, "Stop fishing", () => { if (SidFishing.Current) SidFishing.Current.Quit(); },
                SidDesign.ButtonKind.Secondary, 220, height: 54, type: SidDesign.Type.LargeBodyBold);
            ((RectTransform)StopFishingButton.transform).At(Vector2.zero, new Vector2(48, 44), new Vector2(220, 54));
            StopFishingButton.gameObject.SetActive(false);
            pointer = SidUI.New("Guide arrow", panel).At(Vector2.one * .5f, Vector2.zero, new Vector2(40, 30));
            for (int i = -1; i <= 1; i += 2)
            {
                var stroke = SidUI.Panel(pointer, Gold, SidUI.Pill);
                stroke.raycastTarget = false;
                stroke.rectTransform.At(Vector2.one * .5f, new Vector2(i * 9, 0), new Vector2(30, 11));
                stroke.rectTransform.localRotation = Quaternion.Euler(0, 0, i * 42);
                var outline = stroke.gameObject.AddComponent<Outline>();
                outline.effectColor = SidDesign.Strokes; outline.effectDistance = new Vector2(2, -2);
            }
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
                pips[i].rectTransform.sizeDelta = new Vector2(i == at ? 26 : 18, 10);
                pips[i].rectTransform.anchoredPosition = new Vector2(i * 26 + (i > at ? 8 : 0), 0);
            }
            SidUI.Clear(offerRow); offerButtons.Clear();
            float x = 0;
            foreach (var offer in offers)
            {
                var act = offer.act;
                float width = Mathf.Clamp(64 + offer.label.Length * 11.5f, 150, 300);
                var b = SidDesign.Button(offerRow, offer.label, act, offer.primary ? SidDesign.ButtonKind.Primary : SidDesign.ButtonKind.Secondary,
                    width, height: 54, type: SidDesign.Type.LargeBodyBold);
                ((RectTransform)b.transform).At(new Vector2(0, .5f), new Vector2(x, 0), new Vector2(width, 54));
                offerButtons.Add(b);
                x += width + 14;
            }
            if (remark) Destroy(remark.gameObject);
            expanded = true; armed = false; idle = 0; chipShown = null;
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
            float height = SidUI.TextHeight(words, BubbleWidth - 60) + 6;
            float under = buttons ? 124 : 50;
            words.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(30, under), new Vector2(-30, -62));
            bubble.sizeDelta = new Vector2(BubbleWidth, Mathf.Max(168, 62 + height + under + 8));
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

        /// <summary>One passing line that asks for nothing: a card under the task that leaves by itself.</summary>
        void Remark(string text)
        {
            if (remark) Destroy(remark.gameObject);
            remark = SidSummer.Chip(panel, out var label, out _);
            label.text = text;
            SidSummer.FitChip(remark, label, 820);
            remark.anchoredPosition = new Vector2(0, -100);
            remark.gameObject.AddComponent<SidSummerBob>().life = Mathf.Clamp(3f + text.Length * .05f, 5, 8);
            SidAudio.Play("chime_soft", .3f, true);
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

            bool showStage = free && expanded;
            if (stage.gameObject.activeSelf != showStage) stage.gameObject.SetActive(showStage);
            if (showStage)
            {
                float fit = Mathf.Min(1, Mathf.Min(panel.rect.width / 1580f, panel.rect.height / 740f));
                pop = Mathf.Max(0, pop - dt / .22f);
                float bounce = pop * pop;
                stage.localScale = Vector3.one * fit;
                bubble.localScale = Vector3.one * (1 - .06f * bounce);
                float breath = calm ? 0 : 4 * Mathf.Sin(now * 2.2f);
                summer.rectTransform.anchoredPosition = new Vector2(146, -190 + breath + 14 * bounce);
            }

            // the task card stands in for her
            string doing = TaskNow();
            bool fishing = Current == Step.Fish && SidFishing.Current;
            if (StopFishingButton.gameObject.activeSelf != fishing) StopFishingButton.gameObject.SetActive(fishing);
            bool showChip = !showStage && !string.IsNullOrEmpty(doing) &&
                (play || SidDecor.Active || window || fishing) && !SidTownOverview.Active;
            if (chip.gameObject.activeSelf != showChip) chip.gameObject.SetActive(showChip);
            if (showChip && chipShown != doing)
            {
                chipShown = doing; chipText.text = doing;
                SidSummer.FitChip(chip, chipText, 780);
            }
            float down = showChip ? chip.sizeDelta.y + 14 : 0;
            if (remark) { remark.anchoredPosition = new Vector2(0, -22 - down); down += remark.sizeDelta.y + 12; }
            // (the game's own messages drop below her cards)
            if (!Mathf.Approximately(down, toastDown)) { toastDown = down; SidHUD.I?.SetToastOffset(down); }
            // windows, the bank machine and the decorating tray are drawn after the tour: keep its card and arrow over them
            if ((window || SidDecor.Active || fishing) && panel.GetSiblingIndex() != panel.parent.childCount - 1) panel.SetAsLastSibling();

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

            float hop = calm ? 0 : 6 * Mathf.Abs(Mathf.Sin(now * 4));
            float pulse = Mathf.Repeat(now * .9f, 1);
            halo.localScale = Vector3.one * (.45f + .75f * pulse);
            halo.GetComponent<Image>().color = new Color(Gold.r, Gold.g, Gold.b, .7f * (1 - pulse));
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
                    pointer.anchoredPosition = right + Vector2.right * (26 + hop);
                    halo.anchoredPosition = right - Vector2.right * 40;
                    return;
                }
                bool under = over.y + 70 > bounds.yMax;
                // (a tall tile: the arrow rests on its top edge, clear of the row above)
                float lift = over.y - below.y > 100 ? 6 + hop * .5f : 24 + hop;
                pointer.localRotation = Quaternion.Euler(0, 0, under ? 180 : 0);
                pointer.anchoredPosition = under ? below - Vector2.up * (24 + hop) : over + Vector2.up * lift;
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
                pin.sizeDelta = new Vector2(Mathf.Clamp(pinText.preferredWidth + 52, 150, 460), 58);
            }
            float half = pin.sizeDelta.x * .5f + 12;
            p.x = Mathf.Clamp(p.x, bounds.xMin + half, bounds.xMax - half);
            p.y = Mathf.Clamp(p.y, bounds.yMin + 90, bounds.yMax - (chip.gameObject.activeSelf ? 236 : 150));       // (under the task card)
            pointer.localRotation = Quaternion.identity;
            pin.anchoredPosition = p + Vector2.up * 78;
            pointer.anchoredPosition = p + Vector2.up * (22 + hop);
            halo.anchoredPosition = p;
        }
    }
}
