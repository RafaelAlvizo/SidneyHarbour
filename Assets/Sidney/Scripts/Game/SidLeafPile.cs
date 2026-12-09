using UnityEngine;

namespace SidneyHarbor.Game
{
    public sealed class SidLeafPile : MonoBehaviour
    {
        static Material leaves;
        bool scattered;

        internal static void Place(Transform parent, Vector3 point, Quaternion rotation)
        {
            var pile = SidStreetFrontage.Prop("LeafPile", parent, Vector3.zero);
            pile.transform.SetPositionAndRotation(point + Vector3.up * .015f, rotation);
            var box = pile.AddComponent<BoxCollider>();
            box.center = new Vector3(0, .32f, 0); box.size = new Vector3(1.8f, .68f, 1.25f); box.isTrigger = true;
            var body = pile.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
            pile.AddComponent<SidLeafPile>();
        }
        void OnTriggerEnter(Collider other)
        {
            if (scattered || !SidGame.I || !SidGame.I.Started) return;
            if (!(other is CharacterController) && !other.GetComponentInParent<SidTrafficCar>() && !other.GetComponentInParent<SidVehicle>()
                && !other.GetComponentInParent<SidWalker>() && !other.GetComponentInParent<SidNPC>() && !other.GetComponentInParent<SidNetPlayer>()) return;
            Scatter();
        }

        internal void Scatter()
        {
            if (scattered) return;
            scattered = true;
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
            GetComponent<BoxCollider>().enabled = false;
            var ps = gameObject.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = false; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = .22f; main.maxParticles = 44; main.startRotation3D = true;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-2f, 2f); rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
            var collision = ps.collision; collision.enabled = true; collision.type = ParticleSystemCollisionType.World;
            collision.collidesWith = SidTraffic.WorldMask; collision.bounce = .12f; collision.dampen = .78f;
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient(); gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, .55f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            var pr = GetComponent<ParticleSystemRenderer>();
            if (!leaves) leaves = new Material(Shader.Find("Sprites/Default"));
            pr.sharedMaterial = leaves; pr.renderMode = ParticleSystemRenderMode.Mesh;
            pr.mesh = LeafMesh();
            ps.Play();
            for (int i = 0; i < 40; i++)
            {
                var offset = Random.insideUnitCircle;
                var particle = new ParticleSystem.EmitParams {
                    position = transform.position + new Vector3(offset.x * .75f, .17f, offset.y * .5f),
                    velocity = new Vector3(offset.x * 3.9f, Random.Range(.9f, 2.9f), offset.y * 3.9f),
                    startSize = Random.Range(.12f, .24f), startLifetime = Random.Range(3.2f, 5.8f),
                    startColor = Color.Lerp(new Color(.63f, .21f, .08f), new Color(.97f, .66f, .18f), Random.value)
                };
                ps.Emit(particle, 1);
            }
            Destroy(gameObject, 6.2f);
        }
        static Mesh leafMesh;
        static Mesh LeafMesh()
        {
            if (leafMesh) return leafMesh;
            leafMesh = new Mesh { name = "Curled leaf" };
            leafMesh.vertices = new[] { new Vector3(0,0,-.54f), new Vector3(-.33f,0,-.12f), new Vector3(-.18f,.04f,.20f),
                new Vector3(0,.03f,.56f), new Vector3(.31f,0,.08f), new Vector3(.17f,.02f,-.23f), new Vector3(0,.11f,0) };
            leafMesh.triangles = new[] { 0,1,6,1,2,6,2,3,6,3,4,6,4,5,6,5,0,6 };
            leafMesh.RecalculateNormals(); leafMesh.RecalculateBounds(); return leafMesh;
        }
    }
}
