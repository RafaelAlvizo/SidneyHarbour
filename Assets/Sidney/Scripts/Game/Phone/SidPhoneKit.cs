using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>The phone prototype's components for UI Toolkit (src/components: Buttons.tsx, Icons.tsx, Tabs.tsx, Roll.tsx), styled by
    /// Resources/UI/Phone/SidPhone.uss.  Everything is built from code; elements ignore the pointer unless they are meant to be used
    /// (the HUD lies over the town, and a click that misses the buttons must reach the world).</summary>
    public static class SidPhoneKit
    {
        const string Dir = "UI/Phone/";
        static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { textures.Clear(); }

        /// <summary>A picture from Resources/UI/Phone (icon-*, img-*...), cached.</summary>
        public static Texture2D Tex(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (textures.TryGetValue(name, out var t) && t) return t;
            t = Resources.Load<Texture2D>(Dir + name);
            if (!t) Debug.LogWarning("phone: Resources/" + Dir + name + " is missing");
            textures[name] = t;
            return t;
        }

        // ------------------------------------------------------------ plain elements
        public static VisualElement E(string classes, VisualElement parent = null, string name = null)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            if (name != null) e.name = name;
            Classes(e, classes);
            parent?.Add(e);
            return e;
        }
        public static Label T(string text, string classes, VisualElement parent = null, string name = null)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore, enableRichText = true };
            if (name != null) l.name = name;
            l.AddToClassList("ph-t");
            Classes(l, classes);
            parent?.Add(l);
            return l;
        }
        static void Classes(VisualElement e, string classes)
        {
            if (string.IsNullOrEmpty(classes)) return;
            foreach (var c in classes.Split(' ')) if (c.Length > 0) e.AddToClassList(c);
        }
        /// <summary>A white icon (icon-&lt;name&gt;.png) the stylesheet tints.</summary>
        public static VisualElement Icon(string name, VisualElement parent = null, string classes = null)
        {
            var e = E("ph-icon " + (classes ?? ""), parent);
            e.style.backgroundImage = new StyleBackground(Tex("icon-" + name));
            return e;
        }
        public static void SetIcon(VisualElement e, string name) => e.style.backgroundImage = new StyleBackground(Tex("icon-" + name));
        /// <summary>A picture (img-&lt;name&gt;.png).</summary>
        public static VisualElement Pic(string name, VisualElement parent, string classes = "ph-pic")
        {
            var e = E(classes, parent);
            e.style.backgroundImage = new StyleBackground(Tex("img-" + name));
            return e;
        }
        /// <summary>A picture from Firebase Storage (SidMedia: its path there); <paramref name="standIn"/>, one of the game's own
        /// pictures, shows until it has arrived.</summary>
        public static VisualElement StoredPic(string path, string standIn, VisualElement parent, string classes = "ph-pic")
        {
            var e = Pic(standIn, parent, classes);
            SidMedia.Picture(path, t => e.style.backgroundImage = new StyleBackground(t));
            return e;
        }
        /// <summary>The Figma dot pattern over a surface (ink, blue or amber).</summary>
        public static VisualElement Dots(string tone, VisualElement parent, string classes = null) => E("dots dots--" + tone + " " + (classes ?? ""), parent);

        /// <summary>Make an element pressable: hover and press looks come from the stylesheet's :hover / :active, the click plays the
        /// game's click sound.</summary>
        public static void Pressable(VisualElement e, Action onClick, bool sound = true)
        {
            e.pickingMode = PickingMode.Position;
            e.AddManipulator(new Clickable(() =>
            {
                if (!e.enabledInHierarchy) return;
                if (sound) SidAudio.Click();
                onClick?.Invoke();
            }));
            e.RegisterCallback<PointerEnterEvent>(_ => { if (e.enabledInHierarchy) SidAudio.Hover(); });
        }

        // ------------------------------------------------------------ Button (Type x Size), Button Icon
        public sealed class Btn
        {
            public VisualElement root, face, lip, pattern, ring;
            public Label label;
            public VisualElement lead, trail;
            public Action onClick;
            public string Text { get => label?.text; set { if (label != null) label.text = value; } }
            public bool Enabled { get => root.enabledSelf; set => root.SetEnabled(value); }
            public void Press() { if (root.enabledInHierarchy) onClick?.Invoke(); }
        }

        /// <summary>type: primary | secondary | outline; size: large | medium.</summary>
        public static Btn Button(VisualElement parent, string type, string size, string text, string iconLeft, string iconRight, Action onClick, string classes = null)
        {
            var b = new Btn { onClick = onClick };
            b.root = E("btn btn--" + type + " btn--" + size + " " + (classes ?? ""), parent);
            b.lip = E("btn__lip", b.root);
            b.face = E("btn__face", b.root);
            if (type != "outline") b.pattern = Dots(type == "primary" ? "blue" : "ink", b.face, "btn__pattern");
            if (iconLeft != null) b.lead = Icon(iconLeft, b.face, "ph-icon--20 lead");
            b.label = T(text, "btn__label", b.face);
            if (iconRight != null) b.trail = Icon(iconRight, b.face, "ph-icon--20 trail");
            b.ring = E("ph-focus-ring", b.root);
            Pressable(b.root, () => b.onClick?.Invoke());
            return b;
        }

        /// <summary>size: sm | md | lg; <paramref name="width"/> overrides the face (the phone's home button is 85 wide).</summary>
        public static Btn IconButton(VisualElement parent, string type, string size, string icon, Action onClick, float width = 0, string classes = null)
        {
            var b = new Btn { onClick = onClick };
            b.root = E("btn btn--icon btn--" + type + " btn--" + size + " " + (classes ?? ""), parent);
            b.lip = E("btn__lip", b.root);
            b.face = E("btn__face", b.root);
            b.pattern = Dots(type == "primary" ? "blue" : "ink", b.face, "btn__pattern");
            b.lead = Icon(icon, b.face);
            b.ring = E("ph-focus-ring", b.root);
            if (width > 0) { b.face.style.width = width; b.lip.style.width = width; }
            Pressable(b.root, () => b.onClick?.Invoke());
            return b;
        }

        // ------------------------------------------------------------ HUD button (SH-073): an 82 px tile on a 4 px edge
        public sealed class HudTile
        {
            public VisualElement root, face, badge; public Label count; int shown = -1;
            /// <summary>The red count on the corner: hidden at 0, pops in.</summary>
            public void SetBadge(int n, SidPhoneMotion motion, bool animate)
            {
                if (n == shown) return;
                bool was = shown > 0; shown = n;
                badge.style.display = n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                count.text = n > 99 ? "99+" : n.ToString();
                if (n > 0 && !was && animate) { motion.Set(badge, scale: 0); motion.To(badge, SidPhoneMotion.Pop, scale: 1); }
            }
        }

        /// <summary>tone: navy | blue | teal; <paramref name="name"/>: its hover bubble, over or under the tile (null: none).</summary>
        public static HudTile HudButton(VisualElement parent, string tone, string name, bool above, Action onClick)
        {
            var t = new HudTile { root = E("hudbtn hudbtn--" + tone, parent) };
            E("hudbtn__lip", t.root);
            t.face = E("hudbtn__face", t.root);
            t.badge = E("hudbtn__badge-pop", t.root);
            t.count = T("", "t-p-lg-bold", E("hudbtn__badge", t.badge));
            t.badge.style.display = DisplayStyle.None;
            if (name != null)
            {
                var tip = E("hudbtn__tip hudbtn__tip--" + (above ? "above" : "below"), t.root);
                E("hudbtn__tip-point", tip);
                T(name, "t-h6-alt", tip);
            }
            Pressable(t.root, onClick);
            return t;
        }

        // ------------------------------------------------------------ Alternative Button, with text that changes on itself (Morph)
        public sealed class Morph
        {
            public VisualElement box; public Label current; public float minWidth;
            public string Value => current?.text;
        }
        public sealed class Alt
        {
            public VisualElement root, face, lip;
            public Morph label;
            public Action onClick;
        }

        /// <summary>The white corner button ("Close", "Back to menu"): its words alone, centred.  Esc does the same thing,
        /// and the button no longer names the key (SH-079).</summary>
        public static Alt AltButton(VisualElement parent, string text, Action onClick, string classes = null)
        {
            var a = new Alt { onClick = onClick };
            a.root = E("altbtn " + (classes ?? ""), parent);
            a.lip = E("altbtn__lip", a.root);
            a.face = E("altbtn__face", a.root);
            a.label = NewMorph(E("altbtn__label", a.face), text, 0);
            Pressable(a.root, () => a.onClick?.Invoke());
            return a;
        }

        static Morph NewMorph(VisualElement holder, string text, float minWidth)
        {
            var m = new Morph { minWidth = minWidth };
            m.box = E("morph", holder);
            m.box.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("width") };
            m.box.style.transitionDuration = new List<TimeValue> { new TimeValue(0.34f) };
            m.box.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseOutCubic) };
            m.current = T(text, "morph__text", m.box);
            // the width is the text's: measured once the font is known
            m.current.RegisterCallback<GeometryChangedEvent>(_ => Fit(m, false));
            return m;
        }
        static float Measure(Label l, string text) => l.MeasureTextSize(text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
        static void Fit(Morph m, bool animate)
        {
            if (m.current == null || m.current.panel == null) return;
            float w = Mathf.Ceil(Mathf.Max(m.minWidth, Measure(m.current, m.current.text)));
            if (!animate) m.box.style.transitionDuration = new List<TimeValue> { new TimeValue(0) };
            m.box.style.width = w;
            if (!animate) m.box.schedule.Execute(() => m.box.style.transitionDuration = new List<TimeValue> { new TimeValue(0.34f) });
            // the text centres in the box as it grows or shrinks (the prototype's translateX(-50%))
            foreach (var c in m.box.Children()) c.style.left = (w - Measure((Label)c, ((Label)c).text)) / 2;
        }

        /// <summary>The label leaves upward as the new one rises into place, and the box eases to the new width.</summary>
        public static void SetMorph(Morph m, string text, SidPhoneMotion motion)
        {
            if (m.current != null && m.current.text == text) return;
            var old = m.current;
            var next = T(text, "morph__text", m.box);
            m.current = next;
            next.RegisterCallback<GeometryChangedEvent>(_ => Fit(m, true));
            if (old == null || motion == null || SidPhoneMotion.Reduce) { old?.RemoveFromHierarchy(); Fit(m, false); return; }
            motion.Set(next, y: 10, opacity: 0);
            motion.To(next, SidPhoneMotion.Soft, y: 0);
            motion.Tween(next, 0.14f, SidPhoneMotion.EaseOut, opacity: 1);
            motion.To(old, SidPhoneMotion.Soft, y: -10);
            motion.Tween(old, 0.14f, SidPhoneMotion.EaseOut, opacity: 0);
            old.schedule.Execute(() => { motion.Forget(old); old.RemoveFromHierarchy(); }).StartingIn(400);
            Fit(m, true);
        }

        // ------------------------------------------------------------ tabs: a pill that glides between them
        public sealed class Tabs
        {
            public VisualElement root, pill;
            public readonly List<(string id, VisualElement tab, VisualElement badge, Label count)> items = new List<(string, VisualElement, VisualElement, Label)>();
            public string value;
            public Action<string> changed;
        }

        public static Tabs NewTabs(VisualElement parent, IEnumerable<(string id, string label, string icon)> defs, string value, Action<string> changed)
        {
            var t = new Tabs { value = value, changed = changed };
            t.root = E("tabs", parent);
            t.root.pickingMode = PickingMode.Position;
            t.pill = E("tabs__pill", t.root);
            int i = 0;
            foreach (var (id, label, icon) in defs)
            {
                var tab = E("tab" + (i++ > 0 ? " gap" : ""), t.root, "tab-" + id);
                Icon(icon, tab);
                T(label, "t-h6-bold tab__label", tab);
                var badge = E("tab__badge", tab); var count = T("", "t-p-lg-bold", badge);
                badge.style.display = DisplayStyle.None;
                string key = id;
                Pressable(tab, () => Select(t, key, true));
                t.items.Add((id, tab, badge, count));
            }
            t.root.RegisterCallback<GeometryChangedEvent>(_ => MovePill(t, false));
            Select(t, value, false);
            return t;
        }

        public static void Select(Tabs t, string id, bool user)
        {
            bool changed = t.value != id;
            t.value = id;
            foreach (var it in t.items) it.tab.EnableInClassList("is-selected", it.id == id);
            MovePill(t, user);
            if (changed && user) t.changed?.Invoke(id);
        }

        static void MovePill(Tabs t, bool animate)
        {
            foreach (var it in t.items)
            {
                if (it.id != t.value) continue;
                var r = it.tab.layout;
                if (float.IsNaN(r.width) || r.width <= 0) return;
                t.pill.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("translate"), new StylePropertyName("width") };
                float seconds = animate && !SidPhoneMotion.Reduce ? 0.36f : 0;
                t.pill.style.transitionDuration = new List<TimeValue> { new TimeValue(seconds), new TimeValue(seconds) };
                t.pill.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseOutCubic), new EasingFunction(EasingMode.EaseOutCubic) };
                t.pill.style.translate = new Translate(r.x, 0);
                t.pill.style.width = r.width;
            }
        }

        /// <summary>The red count on a tab's corner, hidden at 0; a new number rolls into place.</summary>
        public static void SetBadge(Tabs t, string id, int n, SidPhoneMotion motion)
        {
            foreach (var it in t.items)
            {
                if (it.id != id) continue;
                bool show = n > 0, was = it.badge.style.display != DisplayStyle.None;
                string text = n.ToString();
                if (show && it.count.text != text)
                {
                    it.count.text = text;
                    if (motion != null && was) { motion.Set(it.count, y: 12, opacity: 0); motion.To(it.count, SidPhoneMotion.Pop, y: 0, opacity: 1); }
                }
                if (show && !was)
                {
                    it.badge.style.display = DisplayStyle.Flex;
                    if (motion != null) { motion.Set(it.badge, scale: 0); motion.To(it.badge, SidPhoneMotion.Pop, scale: 1); }
                }
                else if (!show && was) it.badge.style.display = DisplayStyle.None;
            }
        }

        // ------------------------------------------------------------ people: avatar, flag
        /// <summary>An avatar tile: the player's passport portrait when known, else the prototype's stock picture.  size: lg | md | sm.</summary>
        public static VisualElement Avatar(VisualElement parent, string size, Texture2D portrait)
        {
            var a = E("avatar avatar--" + size, parent);
            var pic = E("avatar__pic", a, "avatar-pic");
            SetAvatar(a, portrait);
            E("avatar__ring", a);
            return a;
        }
        public static void SetAvatar(VisualElement avatar, Texture2D portrait)
        {
            var pic = avatar.Q("avatar-pic");
            if (pic == null) return;
            pic.EnableInClassList("avatar__pic--stock", !portrait);
            pic.style.backgroundImage = portrait ? new StyleBackground(portrait) : new StyleBackground(StyleKeyword.Null);
        }

        /// <summary>A country's flag (Resources/UI/Flags/&lt;code&gt;.png, the profile's set), or null.</summary>
        public static Texture2D Flag(string code) => string.IsNullOrWhiteSpace(code) ? null : Resources.Load<Texture2D>("UI/Flags/" + code.Trim().ToLowerInvariant());
    }
}
