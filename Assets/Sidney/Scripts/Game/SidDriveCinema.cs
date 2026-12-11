using UnityEngine;

namespace SidneyHarbor.Game
{
    // Framing is relative to this car's heading. The roadside shot keeps its camera in place as the car passes.
    public sealed class SidDriveCinema : MonoBehaviour
    {
        static readonly Vector3[] Angles = { new Vector3(-2, 2.3f, -7), new Vector3(8, 2.4f, 2),
            new Vector3(-5, 2.8f, 10), new Vector3(3, 12, -3) };
        static readonly float[] Lenses = { 52, 43, 46, 39 };
        readonly RaycastHit[] hits = new RaycastHit[24];
        Camera lens;
        SidVehicle car;
        Material grade;
        float started, originalFov;
        Vector3 entryPosition;
        Quaternion entryRotation;
        static readonly int Blend = Shader.PropertyToID("_Blend");
        int shot;
        Vector3 roadside;

        internal void Begin(Camera camera, SidVehicle vehicle)
        {
            lens = camera;
            car = vehicle;
            originalFov = lens.fieldOfView;
            entryPosition = lens.transform.position;
            entryRotation = lens.transform.rotation;
            started = Time.unscaledTime;
            shot = -1;
            if (!grade)
            {
                var shader = Resources.Load<Shader>("Fx/DriveCinema");
                if (shader && shader.isSupported) grade = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (grade) grade.SetFloat(Blend, 0);
        }

        internal void Frame()
        {
            if (!car || !lens) return;
            var t = car.transform;
            float elapsed = Time.unscaledTime - started;
            int next = Mathf.FloorToInt(elapsed / 4.8f) % Angles.Length;
            bool cut = next != shot;
            shot = next;
            var focus = t.position + Vector3.up * .95f;
            var wanted = focus + t.rotation * Angles[shot];
            if (shot == 2)
            {
                if (cut) roadside = focus + t.rotation * new Vector3(-7, 3, Mathf.Clamp(Mathf.Abs(car.Speed) * 2, 10, 24));
                wanted = roadside;
            }
            var offset = wanted - focus;
            float room = offset.magnitude;
            int count = Physics.SphereCastNonAlloc(focus, .28f, offset.normalized, hits, room, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!hits[i].transform.IsChildOf(t)) room = Mathf.Min(room, Mathf.Max(.7f, hits[i].distance - .18f));
            var position = focus + offset.normalized * room;
            if (room < 2) position = focus + Vector3.up * 3 - t.forward * .4f;
            var look = focus + t.forward * Mathf.Min(1.4f, room * .09f);
            float blend = SidSave.Settings.reduceMotion ? 1f : Mathf.SmoothStep(0, 1, elapsed / .85f);
            lens.transform.SetPositionAndRotation(Vector3.Lerp(entryPosition, position, blend),
                Quaternion.Slerp(entryRotation, Quaternion.LookRotation(look - position), blend));
            lens.fieldOfView = Mathf.Lerp(originalFov, Lenses[shot], blend);
            if (grade) grade.SetFloat(Blend, blend);
        }

        void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (grade) Graphics.Blit(source, destination, grade);
            else Graphics.Blit(source, destination);
        }

        void OnDisable() { if (lens) lens.fieldOfView = originalFov; }
        void OnDestroy() { if (grade) Destroy(grade); }
    }
}
