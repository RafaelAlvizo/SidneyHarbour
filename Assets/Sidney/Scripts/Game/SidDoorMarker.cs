using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A friendly badge floating over a door you can go through (gold bag = shop, teal = apartment
    /// lobby, coral = your cottage).  It bobs gently, always faces the camera, stays readable at a distance,
    /// and fades away when you're right at the door or far off.</summary>
    public class SidDoorMarker : MonoBehaviour
    {
        public float size = 0.9f, showWithin = 70f;
        Renderer rend; MaterialPropertyBlock block; float phase; Vector3 basePos;

        void Start()
        {
            rend = GetComponent<Renderer>(); block = new MaterialPropertyBlock();
            phase = (transform.position.x * 0.37f + transform.position.z * 0.21f) % 6.28f;
            basePos = transform.position;
        }

        void LateUpdate()
        {
            var cam = Camera.main; if (!cam || !rend) return;
            var pl = SidPlayer.I;
            var to = cam.transform.position - basePos;
            float d = to.magnitude;
            bool hide = d > showWithin || (pl && pl.InInterior) || (SidGame.I && (SidGame.I.Mode == SidGame.GameMode.Decorate || SidGame.I.Mode == SidGame.GameMode.Photo || SidGame.I.Mode == SidGame.GameMode.Overview));
            if (hide) { if (rend.enabled) rend.enabled = false; return; }
            float near = pl ? Vector3.ProjectOnPlane(pl.transform.position - basePos, Vector3.up).magnitude : d;
            float alpha = Mathf.Clamp01((near - 1.8f) / 2.5f) * Mathf.Clamp01((showWithin - d) / 15f);
            if (!rend.enabled) rend.enabled = true;
            transform.position = basePos + Vector3.up * Mathf.Sin(Time.time * 2.2f + phase) * 0.12f;
            transform.rotation = Quaternion.LookRotation(-to.normalized, Vector3.up);
            // grow a little with distance so it reads from down the street
            transform.localScale = Vector3.one * size * Mathf.Lerp(1f, 2.4f, Mathf.Clamp01((d - 8f) / 50f));
            rend.GetPropertyBlock(block);
            block.SetColor("_Color", new Color(1, 1, 1, alpha));
            rend.SetPropertyBlock(block);
        }
    }
}
