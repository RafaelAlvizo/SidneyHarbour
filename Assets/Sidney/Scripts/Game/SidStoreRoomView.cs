using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Shared fixed camera for shops and lobbies built with ClosedRoom, the bank
    /// and Grace's two storeys. Dedicated venue views keep their own art and click areas.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class SidStoreRoomView : SidFixedRoomView
    {
        SidStore store;
        public override SidStore Store => store ? store : (store = GetComponent<SidStore>());
        bool Residence => Store.id == "grace_house";
        protected override string ShellName => Residence ? "Ground floor shell" : Store.id == "bank" ? "Bank shell" : "Shell";
        public override string Hint => "Click to walk · Click pins to interact · Exit to leave";

        internal static bool Supports(SidStore s) => s.id == "bank" || s.id == "grace_house" ||
            (s.id != SidSaanichMotorsView.StoreId && !s.room.GetComponent<SidLocationView>() && s.room.transform.Find("Shell"));

        // Baked by SidneyStoreOpenRooms, alongside the dedicated venue views.
        public static string Resource(string id, string part) => "StoreRooms/" + id + "_" + part.Replace(' ', '_');
        public static bool CutMesh(string name) => name == "Shell" || name == "Bank shell" ||
            name == "Ground floor shell" || name == "Upper floor shell" ||
            name == "Ground floor trim" || name == "Upper floor trim";

        // Grace's floors share one SidRoom, with the two front walls at local z = 0.
        // Frame each floor from its floor slab, switching only when the stairs are used.
        Vector3 ground, upstairs;
        protected override float FrontWallZ => Residence ? 0 : base.FrontWallZ;
        protected override Vector3 FloorCentre => !Residence ? Vector3.zero :
            Frame.InverseTransformPoint(SidPlayer.I.transform.position).x > (ground.x + upstairs.x) * .5f ? upstairs : ground;

        protected override void Measure()
        {
            if (!Residence) { base.Measure(); return; }
            if (HalfWidth > 0) return;
            foreach (Transform child in Room)
            {
                if (child.name != "Floor" || !child.TryGetComponent<BoxCollider>(out var floor)) continue;
                var centre = Frame.InverseTransformPoint(child.position);
                centre.y = 0;
                if (centre.x > floor.size.x) upstairs = centre; else ground = centre;
                HalfWidth = Mathf.Max(HalfWidth, floor.size.x / 2);
                HalfDepth = Mathf.Max(HalfDepth, floor.size.z / 2);
            }
            Height = 3.4f;
        }

        protected override void OpenShell(Transform room, Transform shell)
        {
            foreach (Transform child in room)
            {
                if (!CutMesh(child.name) || !child.TryGetComponent<MeshFilter>(out var filter)) continue;
                AddShell(filter, Resources.Load<Mesh>(Resource(Store.id, child.name)));
            }
        }
    }
}
