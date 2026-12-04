using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>A dropdown for the UI Toolkit screens, from the Design Team's Dropdown component sheet (Docs/register-screen/reference-dropdown.jpg):
    /// the field (Default / Hover / Open / Selected / Open - Selected), and under it a list of options with a Hover and a Selected row and a
    /// slim scroll bar.  The screen's UXML supplies the elements and SidRegister.uss the look; this class gives them behaviour:
    /// <list type="bullet">
    /// <item>click or Enter / Space / Up / Down opens it; a click on an option, or Enter / Space on the highlighted one, picks it and closes it;</item>
    /// <item>Up / Down / Home / End / Page keys move the highlight, typing letters jumps to the next option that starts with them;</item>
    /// <item>Esc, Tab, a click anywhere else or opening something else closes it without changing the value;</item>
    /// <item>the chosen option is ticked and written in bold, and the list opens scrolled to it.</item>
    /// </list>The value is the option's key (a country code); the field shows its label, or the placeholder while nothing is chosen.</summary>
    public sealed class SidDropdown
    {
        const float RowPitch = 44f;

        readonly VisualElement field, chevron, list;
        readonly Label text;
        readonly ScrollView scroll;
        readonly string placeholder;
        readonly List<VisualElement> rows = new List<VisualElement>();
        readonly List<string> keys = new List<string>(), labels = new List<string>();
        int selected = -1, highlight = -1;
        string typed = ""; float typedAt;
        bool open;
        VisualElement outside;

        public event Action<string> Changed;
        /// <summary>Called when the list opens, so the screen can close other things first.</summary>
        public event Action Opened;

        public SidDropdown(VisualElement field, Label text, VisualElement chevron, VisualElement list, ScrollView scroll, string placeholder)
        {
            this.field = field; this.text = text; this.chevron = chevron; this.list = list; this.scroll = scroll; this.placeholder = placeholder;
            field.focusable = true;
            field.RegisterCallback<PointerDownEvent>(e => { if (e.button == 0 && field.enabledInHierarchy) { field.Focus(); Toggle(); e.StopPropagation(); } });
            field.RegisterCallback<KeyDownEvent>(e => { if (HandleKey(e)) { e.StopPropagation(); e.PreventDefault(); } });
            field.RegisterCallback<FocusOutEvent>(e => { if (open && !(e.relatedTarget is VisualElement t && list.Contains(t))) Close(); });
            scroll.mouseWheelScrollSize = RowPitch * 2;
            Refresh();
        }

        public bool IsOpen => open;
        public int Count => keys.Count;
        public VisualElement Field => field;
        public VisualElement List => list;
        public VisualElement Row(int i) => i >= 0 && i < rows.Count ? rows[i] : null;
        public ScrollView Scroll => scroll;
        public int SelectedIndex => selected;
        public int HighlightIndex => highlight;
        /// <summary>The chosen option's key, or "" while nothing is chosen.</summary>
        public string Value
        {
            get => selected >= 0 ? keys[selected] : "";
            set { int i = keys.IndexOf(value ?? ""); selected = i; highlight = i; Refresh(); }
        }
        public string Label => selected >= 0 ? labels[selected] : "";
        public string ShownText => text.text;

        public void SetOptions(IReadOnlyList<KeyValuePair<string, string>> options)
        {
            string keep = Value;
            scroll.contentContainer.Clear(); rows.Clear(); keys.Clear(); labels.Clear();
            for (int i = 0; i < options.Count; i++) { keys.Add(options[i].Key); labels.Add(options[i].Value); }
            BuildRows();
            Value = keep;
        }

        void BuildRows()
        {
            for (int i = 0; i < keys.Count; i++)
            {
                int at = i;
                var row = new VisualElement { focusable = false };
                row.AddToClassList("register-option");
                row.Add(new Label(labels[i]) { pickingMode = PickingMode.Ignore, name = "option-text" });
                row.ElementAt(0).AddToClassList("register-option__text");
                var tick = new VisualElement { pickingMode = PickingMode.Ignore, name = "option-check" }; tick.AddToClassList("register-option__check");
                row.Add(tick);
                row.RegisterCallback<PointerEnterEvent>(_ => Highlight(at, false));
                row.RegisterCallback<PointerDownEvent>(e => { if (e.button == 0) { Pick(at); e.StopPropagation(); } });
                scroll.Add(row); rows.Add(row);
            }
        }

        public void Toggle() { if (open) Close(); else Open(); }

        public void Open()
        {
            if (open || keys.Count == 0 || !field.enabledInHierarchy) return;
            Opened?.Invoke();
            open = true;
            var parent = field.parent;
            list.style.left = field.layout.x; list.style.width = field.layout.width; list.style.top = field.layout.yMax + 8;
            list.BringToFront();
            highlight = selected;
            Refresh();
            // the first layout of the rows happens when the list is shown: scroll to the chosen one after it
            list.schedule.Execute(() => { if (open && highlight >= 0) ScrollTo(highlight); }).StartingIn(1);
            outside = field.panel?.visualTree;
            outside?.RegisterCallback<PointerDownEvent>(OnPointerOutside, TrickleDown.TrickleDown);
        }

        public void Close()
        {
            if (!open) return;
            open = false;
            outside?.UnregisterCallback<PointerDownEvent>(OnPointerOutside, TrickleDown.TrickleDown);
            outside = null;
            typed = "";
            Refresh();
        }

        void OnPointerOutside(PointerDownEvent e)
        {
            if (e.target is VisualElement t && (list.Contains(t) || field.Contains(t))) return;
            Close();
        }

        public void Pick(int i)
        {
            if (i < 0 || i >= keys.Count) return;
            bool changed = selected != i;
            selected = i; highlight = i;
            Close();
            field.schedule.Execute(() => field.Focus()).StartingIn(1);       // the keyboard stays on the field after a click on an option
            if (changed) Changed?.Invoke(keys[i]);
        }

        public void Clear()
        {
            bool changed = selected >= 0;
            selected = -1; highlight = -1; Close(); Refresh();
            if (changed) Changed?.Invoke("");
        }

        /// <summary>Highlight an option (the pointer is over it, or the arrow keys moved to it); <paramref name="scrollTo"/> brings it into view.</summary>
        public void Highlight(int i, bool scrollTo)
        {
            if (i < 0 || i >= rows.Count) return;
            highlight = i;
            for (int r = 0; r < rows.Count; r++) rows[r].EnableInClassList("is-highlight", r == i);
            if (scrollTo) ScrollTo(i);
        }

        void ScrollTo(int i)
        {
            if (i < 0 || i >= rows.Count) return;
            float top = i * RowPitch, view = scroll.contentViewport.layout.height;
            if (view <= 0) view = 7 * RowPitch;
            float y = scroll.scrollOffset.y;
            if (top < y) y = top - 8; else if (top + 40 > y + view) y = top + 40 - view + 8;
            scroll.scrollOffset = new Vector2(0, Mathf.Max(0, y));
        }

        void Refresh()
        {
            field.EnableInClassList("is-open", open);
            field.EnableInClassList("has-value", selected >= 0);
            list.EnableInClassList("is-open", open);
            chevron.EnableInClassList("is-up", open);
            text.text = selected >= 0 ? labels[selected] : placeholder;
            for (int r = 0; r < rows.Count; r++)
            {
                rows[r].EnableInClassList("is-selected", r == selected);
                rows[r].EnableInClassList("is-highlight", open && r == highlight);
            }
        }

        // ------------------------------------------------------------ keyboard
        /// <summary>The keys of a focused dropdown.  True when the key was used (the caller stops it).</summary>
        public bool HandleKey(KeyDownEvent e)
        {
            var key = e.keyCode;
            if (!open)
            {
                if (key == KeyCode.Return || key == KeyCode.KeypadEnter || key == KeyCode.Space || key == KeyCode.DownArrow || key == KeyCode.UpArrow) { Open(); return true; }
                if (e.character > ' ' && char.IsLetter(e.character)) { Open(); Type(e.character); return true; }
                return false;
            }
            switch (key)
            {
                case KeyCode.Escape: Close(); return true;
                case KeyCode.Tab: Close(); return false;
                case KeyCode.DownArrow: Highlight(Mathf.Min(rows.Count - 1, (highlight < 0 ? -1 : highlight) + 1), true); return true;
                case KeyCode.UpArrow: Highlight(Mathf.Max(0, (highlight < 0 ? rows.Count : highlight) - 1), true); return true;
                case KeyCode.PageDown: Highlight(Mathf.Min(rows.Count - 1, Mathf.Max(0, highlight) + 7), true); return true;
                case KeyCode.PageUp: Highlight(Mathf.Max(0, Mathf.Max(0, highlight) - 7), true); return true;
                case KeyCode.Home: Highlight(0, true); return true;
                case KeyCode.End: Highlight(rows.Count - 1, true); return true;
                case KeyCode.Return: case KeyCode.KeypadEnter: case KeyCode.Space:
                    if (key == KeyCode.Space && typed.Length > 0) { Type(' '); return true; }      // a space inside a name being typed ("New Zealand")
                    if (highlight >= 0) Pick(highlight); else Close();
                    return true;
            }
            if (e.character > ' ' && char.IsLetter(e.character)) { Type(e.character); return true; }
            return false;
        }

        /// <summary>Type-ahead: the next option starting with what was typed in the last second.</summary>
        public void Type(char c)
        {
            if (Time.unscaledTime - typedAt > 1f) typed = "";
            typedAt = Time.unscaledTime;
            typed += char.ToLowerInvariant(c);
            int from = typed.Length == 1 && highlight >= 0 ? highlight + 1 : Mathf.Max(0, highlight);
            for (int n = 0; n < labels.Count; n++)
            {
                int i = (from + n) % labels.Count;
                if (labels[i].StartsWith(typed, StringComparison.OrdinalIgnoreCase)) { Highlight(i, true); return; }
            }
        }
    }
}
