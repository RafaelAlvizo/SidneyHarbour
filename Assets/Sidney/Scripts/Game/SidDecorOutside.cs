using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Decorating the outside of the house (SH-099): the view from the street.  You stay where you are indoors (online the
    /// host needs you there); only the camera goes out to the front of the house, fitted into the free part of the screen, and it
    /// is a clear day there whatever the hour, so the colours are seen as they are.  The view buttons turn it a little to either
    /// side (never round into the neighbours), closer, further away and higher.  Trees and hedges that stand between you and the
    /// house are put out of sight until you go back in.</summary>
    internal sealed class SidDecorOutside
    {
        public Transform Model { get; private set; }
        /// <summary>The hour whose sun shines on this front from the side.</summary>
        public float Hours { get; private set; } = 11;
        const float Side = 48, Step = 24, Low = 7, High = 62, Usual = 15, Above = 48;
        Bounds box; float yaw, pitch, zoom, fit, dist, aspect; Vector2 anchor;
        public float Yaw => yaw; public float Zoom => zoom; public bool FromAbove => pitch > 38;

        public bool Enter(SidHomeContext ctx)
        {
            Model = SidHouseFront.Model(ctx); if (!Model) return false;
            box = SidHouseFront.Box(Model); yaw = -24; pitch = Usual; zoom = 1;
            // the sun goes from 70 to 290 degrees between 6 and 18: the hour it stands beside the front, not behind it
            float front = Model.eulerAngles.y, best = float.MaxValue;
            for (float h = 9; h <= 15; h += 0.25f) { float off = Mathf.Abs(Mathf.Abs(Mathf.DeltaAngle(front, Mathf.Lerp(70, 290, (h - 6) / 12))) - 35); if (off < best - 0.5f) { best = off; Hours = h; } }
            Refit(); Gather(); return true;
        }
        public void Turn(int dir) { yaw = Mathf.Clamp(Mathf.Round((yaw + dir * Step) / Step) * Step, -Side, Side); Refit(); }
        public void Zoomed(float notches) { zoom = Mathf.Clamp(zoom * Mathf.Pow(0.9f, notches), 0.4f, 1.35f); dist = fit * zoom; }
        public void TopView() { pitch = FromAbove ? Usual : Above; Refit(); }
        public void Drag(float x, float y) { yaw = Mathf.Clamp(yaw + x, -Side, Side); pitch = Mathf.Clamp(pitch + y, Low, High); }
        public void Resized(float a) { if (Mathf.Abs(a - aspect) > 0.01f) Refit(); }

        Quaternion Rot => Quaternion.Euler(pitch, Model.eulerAngles.y + 180 + yaw, 0);
        /// <summary>Stand back just far enough to see all of the house in the free part of the screen.</summary>
        void Refit()
        {
            var c = SidCamera.I ? SidCamera.I.cam : null; aspect = c ? c.aspect : 16f / 9f; var view = SidDecorUI.FreeView(out _); anchor = new Vector2(view.center.x * 2 - 1, view.center.y * 2 - 1);
            var rot = Rot; var ray = rot * SidCamera.AnchorRay(anchor, SidCamera.DecorFov, aspect); float tv = Mathf.Tan(SidCamera.DecorFov * 0.5f * Mathf.Deg2Rad), lo = 4, hi = 60; var mid = Model.TransformPoint(box.center);
            bool Fits(float d)
            {
                var eye = mid - ray * d; Vector3 f = rot * Vector3.forward, r = rot * Vector3.right, u = rot * Vector3.up;
                for (int k = 0; k < 8; k++)
                {
                    var v = Model.TransformPoint(box.center + Vector3.Scale(box.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1))) - eye; float z = Vector3.Dot(v, f); if (z < 0.5f) return false;
                    float x = 0.5f + 0.5f * Vector3.Dot(v, r) / (z * tv * aspect), y = 0.5f + 0.5f * Vector3.Dot(v, u) / (z * tv);
                    if (x < view.xMin || x > view.xMax || y < view.yMin || y > view.yMax) return false;
                }
                return true;
            }
            for (int k = 0; k < 18; k++) { float m = (lo + hi) / 2; if (Fits(m)) hi = m; else lo = m; }
            fit = hi; dist = fit * zoom;
        }
        public void Push(SidCamera cam)
        {
            cam.decorPivot = Model.TransformPoint(box.center); cam.decorYaw = Model.eulerAngles.y + 180 + yaw; cam.decorPitch = pitch; cam.decorDist = dist; cam.decorAnchor = anchor;
            ClearView(cam.decorPivot - Rot * SidCamera.AnchorRay(anchor, SidCamera.DecorFov, aspect) * dist);
        }

        // ------------------------------------------------------------ nothing in front of the house
        readonly List<Renderer> plants = new List<Renderer>(), hidden = new List<Renderer>(); Vector3 cleared;
        /// <summary>The trees and hedges round the house (its own flower boxes and garden stay).</summary>
        void Gather()
        {
            Leave(); plants.Clear(); cleared = Vector3.positiveInfinity; var mid = Model.TransformPoint(box.center);
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!SidFoliage.IsPlantRenderer(r) || r.transform.IsChildOf(Model)) continue; var b = r.bounds;
                if (b.size.y > 1.2f && Mathf.Max(b.size.x, b.size.z) < 30 && (b.ClosestPoint(mid) - mid).sqrMagnitude < 65 * 65) plants.Add(r);
            }
        }
        /// <summary>What is in the way stays away until you leave, so nothing pops in and out while you turn the view.</summary>
        void ClearView(Vector3 eye)
        {
            if ((eye - cleared).sqrMagnitude < 0.01f) return; cleared = eye;
            for (int i = plants.Count - 1; i >= 0; i--) { var r = plants[i]; if (r && !InTheWay(r.bounds, eye)) continue; plants.RemoveAt(i); if (r) Hide(r); }
        }
        bool InTheWay(Bounds b, Vector3 eye)
        {
            if ((b.ClosestPoint(eye) - eye).sqrMagnitude < 3 * 3) return true; b.extents *= 0.9f;
            for (int x = 0; x < 5; x++) for (int y = 0; y < 4; y++) for (int z = 0; z < 3; z++)
            {
                var to = Model.TransformPoint(box.min + Vector3.Scale(box.size, new Vector3(x / 4f, y / 3f, z / 2f))) - eye;
                if (b.IntersectRay(new Ray(eye, to), out float d) && d < to.magnitude) return true;
            }
            return false;
        }
        void Hide(Renderer r)
        {
            Off(r); var up = r.transform.parent; if (!up || !up.TryGetComponent<MeshRenderer>(out var trunk)) return;
            Off(trunk); foreach (Transform bough in up) if (bough.TryGetComponent<MeshRenderer>(out var leaves) && SidFoliage.IsPlantRenderer(leaves)) Off(leaves);
        }
        void Off(Renderer r) { if (r.forceRenderingOff) return; r.forceRenderingOff = true; hidden.Add(r); }
        /// <summary>The trees are back where they stand.</summary>
        public void Leave() { foreach (var r in hidden) if (r) r.forceRenderingOff = false; hidden.Clear(); }
        internal int TestHidden => hidden.Count;
        /// <summary>Plants still standing between the camera and the house (tests).</summary>
        internal int TestInTheWay(Vector3 eye) { int n = 0; foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (!r.forceRenderingOff && r.bounds.size.y > 1.2f && SidFoliage.IsPlantRenderer(r) && !r.transform.IsChildOf(Model) && InTheWay(r.bounds, eye)) n++; return n; }
    }
}
