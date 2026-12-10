using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Stitchery seen from one fixed camera (<see cref="SidFixedRoomView"/>): the whole shop in one picture, a
    /// camera nobody can turn, zoom or move, and an Exit button back out to Beacon Avenue.  Lives on the venue's store
    /// root next to <see cref="SidStitchery"/>, which adds it.
    ///
    /// One thing in the shop is clicked on itself (<see cref="SidClickMove.Areas"/>): the hoop and pattern display on the
    /// left wall (the sage board with its six hoops, the shelf of pattern books under it and the picture over it).  It is
    /// the shop's "hoops" point, now "Visit · Thea Dueck's designs": pointing at the display names it beside the pointer,
    /// with a second line directly under it, "Click to open website."; a click walks up to the display and opens the
    /// website (<see cref="SidStitchery.OpenDesigns"/>).  The address itself is never shown.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class SidStitcheryView : SidFixedRoomView
    {
        public static SidStitcheryView I;
        /// <summary>The shop's shell without its ceiling and front wall (cut by SidneyStitcheryOpenRoom).</summary>
        public const string OpenRoom = "Stitchery/room_open";
        /// <summary>The line under the display's name beside the pointer.</summary>
        public const string WebsiteLine = "Click to open website.";

        SidStitchery shop;
        public override SidStore Store => shop ? shop.store : null;
        protected override string OpenRoomMesh => OpenRoom;
        protected override string ShellName => "Stitchery shell";
        public override string Hint => "Click to walk · Click people and things to use them · Exit to leave · M map · B actions · Esc menu";

        protected override void OnEnable() { I = this; shop = GetComponent<SidStitchery>(); base.OnEnable(); }
        protected override void OnDisable()
        {
            base.OnDisable();
            if (websiteTip) Destroy(websiteTip.gameObject);
            if (I == this) I = null;
        }

        // ---------------------------------------------------------------- the hoop and pattern display
        /// <summary>The display's click areas (room space): the board, the shelf under it and the picture over it.</summary>
        readonly List<Bounds> display = new List<Bounds>();
        public IReadOnlyList<Bounds> DisplayAreas => display;
        /// <summary>The display's interaction point (the shop's "hoops").</summary>
        public SidInteractable Display { get; private set; }

        protected override void OnPrepared(Transform room)
        {
            display.Clear();
            Display = room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Stitchery && i.id == SidStitchery.DesignsPoint);
            if (!Display) return;
            Display.available = DisplayAvailable;
            // the display stands against the left wall as you come in (room +x), in the front half of the shop
            // (SidneyStitcheryRoom: 3.4 m of wall from 5.2 m to 8.6 m off the back wall)
            float hw = HalfWidth, z0 = -HalfDepth + 5.2f, z1 = -HalfDepth + 8.6f, mid = (z0 + z1) / 2;
            // the sage board with its six hoops, flat on the wall (0.62 m to 2.58 m up)
            display.Add(new Bounds(new Vector3(hw - 0.08f, 1.6f, mid), new Vector3(0.16f, 1.96f, z1 - z0 + 0.1f)));
            // the shelf of pattern books under it (0.84 m out from the wall, the books to 1 m up)
            display.Add(new Bounds(new Vector3(hw - 0.43f, 0.5f, mid), new Vector3(0.86f, 1.0f, z1 - z0 - 0.3f)));
            // the picture over the board
            display.Add(new Bounds(new Vector3(hw - 0.06f, 2.9f, -HalfDepth + 6.9f), new Vector3(0.12f, 0.8f, 1.3f)));
        }

        /// <summary>The display, when the pointer's ray goes through it.</summary>
        public override SidInteractable Pick(Ray ray)
        {
            var f = Frame;
            if (!Active || !f || !Display) return null;
            var local = new Ray(f.InverseTransformPoint(ray.origin), f.InverseTransformDirection(ray.direction));
            foreach (var b in display) if (b.IntersectRay(local)) { pointedFrame = Time.frameCount; return Display; }
            return null;
        }

        int pointedFrame = -9, walkingFrame = -9;
        /// <summary>In the fixed view the display answers only to the pointer: it can be used while the pointer is on it,
        /// and while the player is walking up to it after a click (so the click is carried out on arriving).  Standing
        /// beside it is not enough, so its prompt does not sit at the bottom of the screen.  (With the classic camera,
        /// where the view is off, it is used like every other point.)</summary>
        bool DisplayAvailable() => !Active || Time.frameCount - pointedFrame <= 1 || Time.frameCount - walkingFrame <= 1;

        /// <summary>The display is clicked on itself (not by pointing near its prompt on the floor in front of it).</summary>
        public override bool Owns(SidInteractable it) => base.Owns(it) || (Active && it && it == Display);

        // ---------------------------------------------------------------- "Click to open website." under its name
        RectTransform websiteTip; Text websiteText;
        /// <summary>The second line's box (for the checks).</summary>
        public RectTransform WebsiteTip => websiteTip;

        protected override void LateUpdate()
        {
            base.LateUpdate();
            // (after the HUD has placed its own label beside the pointer)
            var tip = Active && SidHUD.I && Display ? SidHUD.I.transform.Find("Hover tip") as RectTransform : null;
            var label = tip && tip.gameObject.activeInHierarchy ? tip.GetComponentInChildren<Text>() : null;
            bool show = label && label.text == Display.Prompt;
            var pl = SidPlayer.I;
            if (Active && Display && pl && pl.Click.Using == Display) walkingFrame = Time.frameCount;
            PromptLine(show);
            if (show && !websiteTip) BuildTip(tip);
            if (!websiteTip) return;
            if (websiteTip.gameObject.activeSelf != show) websiteTip.gameObject.SetActive(show);
            if (!show) return;
            // directly under the name: the same edge towards the pointer, a small gap, its own width
            float width = Mathf.Clamp(websiteText.preferredWidth + 44, 120, 520);
            websiteTip.sizeDelta = new Vector2(width, 42);
            websiteTip.pivot = tip.pivot;
            websiteTip.anchoredPosition = tip.anchoredPosition + new Vector2(0, -(tip.sizeDelta.y / 2 + 6 + 21));
            websiteTip.SetSiblingIndex(tip.GetSiblingIndex() + 1);
        }

        // ---------------------------------------------------------------- its prompt at the bottom, only while pointed at
        RectTransform promptPill; Text promptText, promptKey;

        /// <summary>The HUD's prompt at the bottom of the screen ("Click  Visit · Thea Dueck's designs") belongs to the
        /// pointer here, not to where the player stands: it is up while the pointer is on the display, wherever the
        /// player is, and down again as soon as the pointer leaves.  Every other prompt is the HUD's own, untouched.</summary>
        void PromptLine(bool pointedAt)
        {
            if (!Active || !Display || !SidHUD.I) return;
            if (!promptPill)
            {
                promptPill = SidHUD.I.transform.Find("Prompt") as RectTransform;
                if (!promptPill) return;
                foreach (Transform c in promptPill) { var t = c.GetComponent<Text>(); if (t) promptText = t; }
                var key = promptPill.Find("Key");
                promptKey = key ? key.GetComponentInChildren<Text>(true) : null;
            }
            if (!promptText) return;
            if (pointedAt)
            {
                if (!promptPill.gameObject.activeSelf) promptPill.gameObject.SetActive(true);
                if (promptText.text != Display.Prompt) promptText.text = Display.Prompt;
                if (promptKey && promptKey.transform.parent.gameObject.activeSelf && promptKey.text != "Click") promptKey.text = "Click";
            }
            else if (promptPill.gameObject.activeSelf && promptText.text == Display.Prompt) promptPill.gameObject.SetActive(false);
        }

        /// <summary>A pill like the HUD's own label (the same panel, the same lettering a size down), never a button.</summary>
        void BuildTip(RectTransform like)
        {
            var panel = SidUI.Panel(like.parent, new Color(1, 0.985f, 0.955f, 0.96f), SidUI.Pill, "Website tip", true);
            panel.raycastTarget = false;                     // never between the pointer and the display it points at
            websiteTip = (RectTransform)panel.transform;
            websiteTip.anchorMin = websiteTip.anchorMax = like.anchorMin; websiteTip.pivot = like.pivot; websiteTip.sizeDelta = new Vector2(260, 42);
            websiteText = SidUI.Label(websiteTip, WebsiteLine, 20, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleCenter);
            websiteText.rectTransform.Fill(6); websiteText.horizontalOverflow = HorizontalWrapMode.Overflow;
            websiteTip.gameObject.SetActive(false);
        }
    }
}
