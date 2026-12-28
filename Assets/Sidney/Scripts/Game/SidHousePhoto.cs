using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A picture of a house design from outside, taken in a little studio far under the town (layer 31, its own light):
    /// the house catalogue's big preview and the small ones in the phone's My House app.</summary>
    internal static class SidHousePhoto
    {
        const int Layer = 31;
        internal static readonly Color Ground = SidUI.Hex("#D8EBE6");

        internal static bool CanTake => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        /// <summary>Draw <paramref name="design"/> into <paramref name="picture"/>, filling its frame (a small picture wants a softer light, or pale walls burn out).  The studio is gone again afterwards.</summary>
        internal static bool Take(SidHouseType design, RenderTexture picture, float brightness = 3)
        {
            if (!CanTake || design == null || !design.prefab || !picture) return false;
            var studio = new GameObject("House photo studio");
            studio.transform.position = new Vector3(0, -16000, 0);
            try
            {
                var light = new GameObject("Studio light").AddComponent<Light>();
                light.transform.SetParent(studio.transform, false);
                light.type = LightType.Point; light.range = 80; light.intensity = brightness;
                light.transform.localPosition = new Vector3(-9, 15, 13);
                light.cullingMask = 1 << Layer;
                var model = Object.Instantiate(design.prefab, studio.transform, false);
                model.transform.localPosition = Vector3.zero;
                foreach (var child in model.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = Layer;
                var renderers = model.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) return false;
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);

                var camera = new GameObject("Studio camera").AddComponent<Camera>();
                camera.transform.SetParent(studio.transform, false);
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Ground;
                camera.orthographic = true;
                camera.cullingMask = 1 << Layer;
                camera.targetTexture = picture;
                var offset = new Vector3(.64f, .43f, 1f).normalized;
                camera.transform.SetPositionAndRotation(bounds.center + offset * 45, Quaternion.LookRotation(-offset));
                var e = bounds.extents;
                Vector3 right = camera.transform.right, up = camera.transform.up;
                float Radius(Vector3 axis) => Mathf.Abs(axis.x) * e.x + Mathf.Abs(axis.y) * e.y + Mathf.Abs(axis.z) * e.z;
                camera.orthographicSize = Mathf.Max(Radius(up), Radius(right) / camera.aspect) * 1.07f;
                camera.Render();
                camera.targetTexture = null;
                return true;
            }
            finally
            {
                studio.SetActive(false);        // (Destroy waits for the end of the frame: the next house must not stand in this one)
                Object.Destroy(studio);
            }
        }
    }
}
