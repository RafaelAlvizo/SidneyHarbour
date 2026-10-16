using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Measures wrapped modal headings before positioning the remaining content.</summary>
    public sealed class SidModalLayout : MonoBehaviour
    {
        public Text title, subtitle;
        public RectTransform body;
        string lastTitle, lastSubtitle;
        float lastWidth;
        void LateUpdate() => Refresh();
        public void Refresh()
        {
            if (!title || !body) return;
            float width = ((RectTransform)transform).rect.width;
            if (width == lastWidth && title.text == lastTitle && (!subtitle || subtitle.text == lastSubtitle)) return;
            lastWidth = width; lastTitle = title.text; lastSubtitle = subtitle ? subtitle.text : null;
            float available = Mathf.Max(80, width - 168);
            float height = Mathf.Max(58, SidUI.TextHeight(title, available));
            title.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(48, -30 - height), new Vector2(-120, -30));
            float bottom = 30 + height;
            if (subtitle)
            {
                float subHeight = SidUI.TextHeight(subtitle, available);
                subtitle.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(50, -bottom - 8 - subHeight), new Vector2(-118, -bottom - 8));
                bottom += subHeight + 8;
            }
            body.offsetMax = new Vector2(-48, -bottom - 24);
        }
    }
}
