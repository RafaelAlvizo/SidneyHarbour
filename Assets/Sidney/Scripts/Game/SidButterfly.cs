using UnityEngine;

namespace SidneyHarbor.Game
{
    public sealed class SidButterfly : MonoBehaviour
    {
        Transform left, right;
        Vector3 origin;
        float phase, returnAt;
        SidInteractable target;
        static Material amber, blue, dark;
        internal static void Populate(SidWorld world, Transform parent)
        {
            var rng = new System.Random(944);
            void Spawn(Vector3 p)
            {
                if (!SidVehiclePlacement.Ground(p, out var ground) || ground < world.seaY || SidVehiclePlacement.RoadAt(p)) return;
                var go = new GameObject("Harbour butterfly");
                go.transform.SetParent(parent, false);
                var bug = go.AddComponent<SidButterfly>();
                bug.origin = new Vector3(p.x, ground + .88f, p.z);
                go.transform.position = bug.origin;
                bug.phase = (float)rng.NextDouble() * 20;
                var tint = rng.Next(2) == 0 ? SidStreetFrontage.Surface(ref amber, new Color(1,.51f,.09f)) :
                    SidStreetFrontage.Surface(ref blue, new Color(.15f,.74f,1));
                var ink = SidStreetFrontage.Surface(ref dark, new Color(.1f,.13f,.22f));
                Transform Wing(int side)
                {
                    var pivot = new GameObject("Wing").transform;
                    pivot.SetParent(go.transform, false);
                    for (int lobe = 0; lobe < 2; ++lobe)
                    for (int border = 0; border < 2; ++border)
                    {
                        var part = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        Destroy(part.GetComponent<Collider>());
                        part.transform.SetParent(pivot, false);
                        part.transform.localPosition = new Vector3(side * (lobe == 0 ? .065f : .046f), 0, .031f - .07f * lobe);
                        part.transform.localScale = new Vector3(.135f, border == 0 ? .012f : .018f, .108f) * (lobe == 0 ? 1 : .76f) * (border == 0 ? 1 : .79f);
                        part.GetComponent<Renderer>().sharedMaterial = border == 0 ? ink : tint;
                    }
                    return pivot;
                }
                bug.left = Wing(-1); bug.right = Wing(1);
                var trigger = go.AddComponent<SphereCollider>(); trigger.radius = .35f; trigger.isTrigger = true;
                bug.target = go.AddComponent<SidInteractable>();
                bug.target.kind = SidKind.Butterfly; bug.target.verb = "Catch"; bug.target.label = "Butterfly"; bug.target.radius = 2.15f;
                bug.target.available = () => SidFieldKit.Net;
            }
            foreach (var spot in world.Pois("npc_spot"))
                if (spot.S("id") == "park_lawn")
                    for (int i=0; i<14; ++i) Spawn(spot.V3("pos") + new Vector3(rng.Next(-9,10),0,rng.Next(-9,10)));
            if (SidHousing.I)
                foreach (var plot in SidHousing.I.plots)
                    if (rng.Next(4) == 0) Spawn(plot.World(-plot.size.x * .32f, plot.size.y * .4f));
        }
        public void Catch()
        {
            if (returnAt > 0 || Vector3.Distance(SidPlayer.I.transform.position, transform.position) > 2.5f || !SidFieldKit.UseNet()) return;
            SidSave.State.Add("butterfly",1);
            SidHUD.I?.Toast("Caught a butterfly!", SidUI.Gold, 2);
            SidAudio.Play("chime_soft",.3f);
            returnAt = Time.time + 75;
            Show(false);
        }
        void Show(bool on)
        {
            left.gameObject.SetActive(on); right.gameObject.SetActive(on);
            target.enabled = on; GetComponent<Collider>().enabled = on;
        }
        void Update()
        {
            if (returnAt > 0)
            {
                if (Time.time < returnAt) return;
                returnAt = 0; Show(true);
            }
            float t = Time.time + phase;
            transform.position = origin + new Vector3(Mathf.Sin(t*.75f), .24f*Mathf.Sin(t*2.2f), .73f*Mathf.Sin(t*1.5f));
            transform.rotation = Quaternion.LookRotation(new Vector3(.75f*Mathf.Cos(t*.75f),0,1.095f*Mathf.Cos(t*1.5f)));
            float flap = 28 + Mathf.Sin(t*26)*48;
            left.localRotation = Quaternion.Euler(0,0,-flap);
            right.localRotation = Quaternion.Euler(0,0,flap);
        }
    }
}
