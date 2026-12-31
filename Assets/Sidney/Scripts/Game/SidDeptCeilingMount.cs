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
            float lift = LiftIn(f ? f.home : null, f ? f.lpos.y : 0);
            hang.localPosition = new Vector3(0, SidDeptItems.CeilingHeight + lift, 0);
            // what you point at and bump into goes up with it (SH-099: the box stayed 30 cm under the lamp)
            if (f && f.box) f.box.center = f.bounds.center + Vector3.up * lift;
        }

        /// <summary>How much higher than in its prefab a hanging piece hangs in this home: its rooms' ceiling height is measured
        /// from the floor, where the piece's pivot stands.</summary>
        public static float LiftIn(SidHomeContext home, float standsAt = 0)
        {
            float ceiling = home != null && home.layout && home.layout.ceiling > 1.5f ? home.layout.ceiling : SidDeptItems.CeilingHeight;
            return Mathf.Clamp(ceiling - SidDeptItems.CeilingHeight - standsAt, 0f, 1.5f);
        }
    }
}
