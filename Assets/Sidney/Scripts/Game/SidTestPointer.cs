using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>A mouse for the checks (SH-092): the event system reads it in place of the real one, so a check can click
    /// a button the way a player does (what is under the pointer, press, release, click) rather than call it.  A check
    /// that calls a button cannot see a click that never arrives.  One step of the pointer is played each frame, before
    /// the event system looks; the window need not be in front.  Only the checks install it.</summary>
    [DefaultExecutionOrder(-30000)]
    public sealed class SidTestPointer : BaseInput
    {
        struct Frame { public Vector2 at; public bool down, up; }
        /// <summary>Off the screen: nothing is under the pointer there.</summary>
        static readonly Vector2 Away = new Vector2(-10, -10);

        readonly Queue<Frame> script = new Queue<Frame>();
        static readonly List<RaycastResult> hits = new List<RaycastResult>();
        Vector2 at = Away; bool down, up, held; FieldInfo focus;

        public override bool mousePresent => true;
        public override Vector2 mousePosition => at;
        public override Vector2 mouseScrollDelta => Vector2.zero;
        public override bool GetMouseButtonDown(int button) => button == 0 && down;
        public override bool GetMouseButtonUp(int button) => button == 0 && up;
        public override bool GetMouseButton(int button) => button == 0 && held;
        public override bool touchSupported => false;
        public override int touchCount => 0;
        public override float GetAxisRaw(string axisName) => 0;
        public override bool GetButtonDown(string buttonName) => false;

        /// <summary>Where the pointer is (screen pixels).</summary>
        internal Vector2 At => at;
        /// <summary>Each frame, once the pointer is set for it and before the event system looks.</summary>
        internal event System.Action Stepped;

        /// <summary>Hands the event system this mouse (the one already there, if a check installed it before).</summary>
        internal static SidTestPointer Install()
        {
            var es = EventSystem.current; var module = es ? es.GetComponent<BaseInputModule>() : null;
            if (!module) return null;
            var p = es.GetComponent<SidTestPointer>();
            if (!p) p = es.gameObject.AddComponent<SidTestPointer>();
            module.inputOverride = p;
            // (a test window that is not in front still takes the pointer)
            p.focus = typeof(EventSystem).GetField("m_HasFocus", BindingFlags.NonPublic | BindingFlags.Instance);
            return p;
        }

        void Update()
        {
            var es = EventSystem.current;
            if (es && focus != null) focus.SetValue(es, true);
            down = up = false;
            if (script.Count > 0)
            {
                var f = script.Dequeue();
                at = f.at; down = f.down; up = f.up;
                if (f.down) held = true;
                if (f.up) held = false;
            }
            Stepped?.Invoke();
        }

        /// <summary>One click: the pointer comes over the place, the button goes down and, a frame later (or within the
        /// same frame, a tap), up again, at the same place or a little away.  Ends once the event system has seen it.</summary>
        internal IEnumerator Click(Vector2 point, Vector2 release, bool tap = false)
        {
            if ((at - point).sqrMagnitude > .25f) script.Enqueue(new Frame { at = point });
            if (tap) script.Enqueue(new Frame { at = point, down = true, up = true });
            else { script.Enqueue(new Frame { at = point, down = true }); script.Enqueue(new Frame { at = release, up = true }); }
            while (script.Count > 0) yield return null;
        }

        /// <summary>The pointer leaves the screen (so it rests on nothing between clicks).</summary>
        internal IEnumerator Leave()
        {
            script.Enqueue(new Frame { at = Away });
            while (script.Count > 0) yield return null;
        }

        /// <summary>What a press would meet at a place on the screen: the thing on top there.</summary>
        internal static GameObject Top(Vector2 point)
        {
            var es = EventSystem.current; if (!es) return null;
            hits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = point }, hits);
            foreach (var h in hits) if (h.gameObject) return h.gameObject;
            return null;
        }

        /// <summary>The same, in words: the top three things there, and which raycaster found each.</summary>
        internal static string Under(Vector2 point)
        {
            var es = EventSystem.current; if (!es) return "no event system";
            hits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = point }, hits);
            return hits.Count == 0 ? "nothing" : string.Join(" over ", hits.Take(3).Select(h => Trail(h.gameObject) + " [" + h.module.GetType().Name + " " + h.module.sortOrderPriority + "]"));
        }

        internal static bool Within(Component holder, GameObject go) => holder && go && go.transform.IsChildOf(holder.transform);

        internal static string Trail(GameObject go)
        {
            if (!go) return "nothing";
            var names = new List<string>();
            for (var t = go.transform; t && names.Count < 4; t = t.parent) names.Insert(0, t.name);
            return string.Join("/", names);
        }

        /// <summary>A piece of an overlay canvas on the screen (pixels).</summary>
        internal static Rect OnScreen(RectTransform rt)
        {
            if (!rt) return default;
            var w = new Vector3[4]; rt.GetWorldCorners(w);
            return Rect.MinMaxRect(w[0].x, w[0].y, w[2].x, w[2].y);
        }
    }
}
