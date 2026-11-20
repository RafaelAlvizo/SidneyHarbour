using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Keeps authored popup layouts within the available canvas, including windowed play.</summary>
    public sealed class SidScreenFit : MonoBehaviour
    {
        public Vector2 designSize;
        public float margin = 40;           // space kept free (in total) above and below
        RectTransform rect;
        void LateUpdate() => Refresh();
        public void Refresh()
        {
            if (!rect) rect = (RectTransform)transform;
            var parent = rect.parent as RectTransform;
            if (!parent || designSize.x <= 0 || designSize.y <= 0) return;
            float scale = Mathf.Min(1, (parent.rect.width - 40) / designSize.x, (parent.rect.height - margin) / designSize.y);
            rect.sizeDelta = designSize;
            rect.localScale = Vector3.one * Mathf.Max(0.1f, scale);
        }
    }
}
