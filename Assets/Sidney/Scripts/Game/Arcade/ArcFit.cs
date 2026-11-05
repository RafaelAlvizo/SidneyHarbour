using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Keeps a fixed-size layout (authored in design pixels) whole inside its parent: uniform scale to fit,
    /// centred.  Every arcade screen is laid out at a fixed size and scaled with this, so any window shape works.</summary>
    public sealed class ArcFit : MonoBehaviour
    {
        public Vector2 designSize = new Vector2(1920, 1080);
        public float maxScale = 1.35f;
        RectTransform rect;

        void LateUpdate() => Refresh();

        public void Refresh()
        {
            if (!rect) rect = (RectTransform)transform;
            var parent = rect.parent as RectTransform;
            if (!parent) return;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = designSize;
            float s = Mathf.Min(parent.rect.width / designSize.x, parent.rect.height / designSize.y, maxScale);
            rect.localScale = Vector3.one * Mathf.Max(0.05f, s);
        }

        public static RectTransform Make(Transform parent, Vector2 size, string name = "Fit", float maxScale = 1.35f)
        {
            var r = SidUI.New(name, parent);
            var f = r.gameObject.AddComponent<ArcFit>(); f.designSize = size; f.maxScale = maxScale; f.Refresh();
            return r;
        }
    }
}
