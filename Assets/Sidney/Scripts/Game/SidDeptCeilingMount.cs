using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>On a hanging department store piece (a ceiling fan, a pendant): the prefab's pivot is on the floor under the
    /// piece (so decorating places it like floor furniture) and its model ("Hang") hangs from <see cref="SidDeptItems.CeilingHeight"/>.
    /// Once it stands in a home this lifts the model so its canopy meets that room's real ceiling.</summary>
    public sealed class SidDeptCeilingMount : MonoBehaviour
    {
        public Transform hang;

        void Start() => Fit();

        public void Fit()
        {
            if (!hang) return;
            var f = GetComponent<SidFurniture>();
            float ceiling = f && f.home != null && f.home.layout && f.home.layout.ceiling > 1.5f ? f.home.layout.ceiling : SidDeptItems.CeilingHeight;
            // the ceiling height is measured from the room's floor, where the piece's pivot stands (lpos.y = 0 on the floor)
            float lift = Mathf.Clamp(ceiling - SidDeptItems.CeilingHeight - (f ? f.lpos.y : 0f), 0f, 1.5f);
            hang.localPosition = new Vector3(0, SidDeptItems.CeilingHeight + lift, 0);
        }
    }
}
