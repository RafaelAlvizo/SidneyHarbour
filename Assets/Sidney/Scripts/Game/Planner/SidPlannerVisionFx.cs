using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Town Planner accessibility preview: a full-screen filter on the game camera that simulates colour
    /// vision deficiencies, low vision and age-related haze (shader Resources/Fx/SidPlannerVision).  View only.</summary>
    [DisallowMultipleComponent]
    public sealed class SidPlannerVisionFx : MonoBehaviour
    {
        public int Mode;
        Material mat; bool looked;
        public bool Supported { get { Ensure(); return mat; } }

        void Ensure()
        {
            if (looked) return;
            looked = true;
            var sh = Resources.Load<Shader>("Fx/SidPlannerVision");
            if (!sh) sh = Shader.Find("Hidden/SidPlanner/Vision");
            if (sh && sh.isSupported) mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
        }

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            Ensure();
            if (Mode <= 0 || !mat) { Graphics.Blit(src, dst); return; }
            mat.SetFloat("_Mode", Mode);
            Graphics.Blit(src, dst, mat);
        }

        void OnDestroy() { if (mat) Destroy(mat); }
    }
}
