using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Gives a sign's TextMesh the depth-tested Sidney/SignText material (Resources/Fx/M_SignText),
    /// fed with its dynamic font's glyph texture, so each face of a sign only shows its own words.</summary>
    [RequireComponent(typeof(TextMesh))]
    public class SidSignText : MonoBehaviour
    {
        TextMesh tm; Material mat;

        void OnEnable()
        {
            tm = GetComponent<TextMesh>();
            var baseMat = Resources.Load<Material>("Fx/M_SignText");
            if (!tm || !tm.font || !baseMat) return;
            if (mat) Destroy(mat);
            mat = new Material(baseMat) { mainTexture = tm.font.material.mainTexture };
            GetComponent<MeshRenderer>().sharedMaterial = mat;
            Font.textureRebuilt -= Rebuilt;
            Font.textureRebuilt += Rebuilt;
        }

        void Rebuilt(Font f) { if (mat && tm && f == tm.font) mat.mainTexture = f.material.mainTexture; }

        void OnDisable() { Font.textureRebuilt -= Rebuilt; }
        void OnDestroy() { Font.textureRebuilt -= Rebuilt; if (mat) Destroy(mat); }
    }
}
