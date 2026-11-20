using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Keeps authored popup layouts within the available canvas, including windowed play.</summary>
    public sealed class SidScreenFit : MonoBehaviour
    {
        public Vector2 designSize;
        public float margin = 40;
        /// <summary>For a card on the right of the title: never reach into the title block on the left.  Set clearLeft (the block's right
        /// edge, in the block's own units, plus a gap), blockSize (that block's design size) and rightGap (the card's distance from the right edge).</summary>
        public float clearLeft, rightGap; public Vector2 blockSize;           // space kept free (in total) above and below
        RectTransform rect;
        void LateUpdate() => Refresh();
        public void Refresh()
        {
            if (!rect) rect = (RectTransform)transform;
            var parent = rect.parent as RectTransform;
            if (!parent || designSize.x <= 0 || designSize.y <= 0) return;
            float scale = Mathf.Min(1, (parent.rect.width - 40) / designSize.x, (parent.rect.height - margin) / designSize.y);
            if (clearLeft > 0 && blockSize.x > 0 && blockSize.y > 0)
            {
                float block = Mathf.Min(1, (parent.rect.width - 40) / blockSize.x, (parent.rect.height - 40) / blockSize.y);     // how the title block was scaled
                scale = Mathf.Min(scale, (parent.rect.width - rightGap - clearLeft * block) / designSize.x);
            }
            rect.sizeDelta = designSize;
            rect.localScale = Vector3.one * Mathf.Max(0.1f, scale);
        }
    }
}
