using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A townsperson the jobs bring along: a taxi fare at the kerb, a customer waiting for a delivery, a shopper in
    /// the queue at a register, the townsperson behind a till.  A plain animated body from the wardrobe catalog (no agent,
    /// collider or brain: SidCharacterCatalog.Spawn strips them) that walks in straight lines between the points it is
    /// given, stands, waves, sits in a car seat, and walks off and fades away when it is done.</summary>
    public class SidJobActor : MonoBehaviour
    {
        internal static readonly List<SidJobActor> All = new List<SidJobActor>();
        internal bool OnFoot => !seat && shown && !knocked && body && !body.Sitting;
        bool knocked;
        void OnEnable() => All.Add(this);
        void OnDisable()
        {
            All.Remove(this);
            if (knocked) { StopAllCoroutines(); knocked = false; body?.Down(false); }
        }
        internal void Knock(Vector3 push)
        {
            if (!OnFoot) return;
            knocked = true;
            StartCoroutine(SidKnock.Flop(transform, body, null, push, () => knocked = false));
        }
        public SidCharacter body;
        public string displayName;
        Vector3 target; bool walking; float speed = 1.2f; Action arrived;
        float leaveUntil = -1; Vector3? lookAt; Transform seat;
        Renderer[] renderers; bool shown = true;
        float nextIdle;

        /// <summary>The models townsfolk may wear (the catalog's townsfolk, neighbours and visitors).</summary>
        static List<string> models;
        static List<string> Models
        {
            get
            {
                if (models != null && models.Count > 0) return models;
                models = new List<string>();
                foreach (var e in SidCharacterCatalog.Wearable)
                    if (e != null && !string.IsNullOrEmpty(e.resource) && e.group != SidCharacterCatalog.Explorers) models.Add(e.id);
                return models;
            }
        }

        /// <summary>The model a seed's townsperson wears (as <see cref="Spawn"/> picks it first), for their portrait.</summary>
        public static string ModelFor(int seed)
        {
            var list = Models;
            return list.Count == 0 ? null : list[(int)((uint)seed % (uint)list.Count)];
        }

        /// <summary>A body for a seed (the same seed gives the same look on every machine), standing at <paramref name="at"/>.
        /// Null when the catalog has no townsfolk to wear.</summary>
        public static SidJobActor Spawn(int seed, string name, Vector3 at, float yaw, Transform parent = null)
        {
            var list = Models;
            if (list.Count == 0) return null;
            var root = new GameObject("Job townsperson " + name);
            if (parent) root.transform.SetParent(parent, true);
            root.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            var pl = SidPlayer.I;
            SidCharacter ch = null;
            for (int k = 0; k < 4 && !ch; k++)
            {
                var id = list[(int)((uint)(seed + k * 7919) % (uint)list.Count)];
                ch = SidCharacterCatalog.Spawn(id, root.transform, pl ? pl.PlayerController : null, out var why);
                if (!ch) Debug.LogWarning("jobs: townsperson body " + id + ": " + why);
            }
            if (!ch) { Destroy(root); return null; }
            return Wrap(root, ch, name, at);
        }

        /// <summary>A body wearing one model of the catalog (a cast member or a townsperson: "bea", "folk_12"), for the
        /// people a scripted activity needs (the Mystery Club's Maria, the delivery worker...).  Null when it can't be worn.</summary>
        public static SidJobActor SpawnAs(string modelId, string name, Vector3 at, float yaw, Transform parent = null)
        {
            var root = new GameObject("Townsperson " + name);
            if (parent) root.transform.SetParent(parent, true);
            root.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            var pl = SidPlayer.I;
            var ch = SidCharacterCatalog.Spawn(modelId, root.transform, pl ? pl.PlayerController : null, out var why);
            if (!ch) { Debug.LogWarning("townsperson " + name + " (" + modelId + "): " + why); Destroy(root); return null; }
            return Wrap(root, ch, name, at);
        }

        static SidJobActor Wrap(GameObject root, SidCharacter ch, string name, Vector3 at)
        {
            ch.gameObject.SetActive(true);
            var a = root.AddComponent<SidJobActor>();
            a.body = ch; a.displayName = name; a.target = at;
            a.renderers = ch.GetComponentsInChildren<Renderer>(true);
            ch.Move(0);
            return a;
        }

        public bool Walking => walking;
        public bool Leaving => leaveUntil > 0;
        public bool Seated => seat;

        /// <summary>Walk (straight) to a point, then call <paramref name="done"/>.</summary>
        public void WalkTo(Vector3 p, Action done = null, float metresPerSecond = 1.2f)
        {
            if (seat) Unseat(transform.position, transform.eulerAngles.y);
            target = p; walking = true; speed = metresPerSecond; arrived = done; lookAt = null;
        }

        /// <summary>Stand still facing a point.</summary>
        public void Face(Vector3 p) { lookAt = p; }

        /// <summary>Put the body exactly here (no walk).</summary>
        public void Place(Vector3 p, float yaw)
        {
            if (seat) Unseat(p, yaw);
            walking = false; arrived = null; target = p;
            transform.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0));
        }

        /// <summary>Sit in a car seat (the body rides along as the seat's child, like a friend's avatar does).</summary>
        public void SitIn(Transform carSeat, float seatTop)
        {
            if (!carSeat) return;
            walking = false; arrived = null; seat = carSeat; lookAt = null;
            transform.SetParent(carSeat, false);
            transform.localPosition = Vector3.zero; transform.localRotation = Quaternion.identity;
            if (body) { body.Move(0); body.SitAt(carSeat, seatTop); }
        }

        void Unseat(Vector3 p, float yaw)
        {
            seat = null;
            transform.SetParent(null, true);
            transform.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0));
            if (body) body.Sit(false);
        }

        /// <summary>Out of the car at <paramref name="p"/>, on their feet.</summary>
        public void GetOut(Vector3 p, float yaw) { Unseat(p, yaw); target = p; walking = false; }

        /// <summary>Walk off a few metres in a direction and fade away (the object is destroyed).</summary>
        public void Leave(Vector3 direction, float metres = 5f)
        {
            if (Leaving) return;
            direction.y = 0;
            if (direction.sqrMagnitude < 0.01f) direction = -transform.forward;
            var to = transform.position + direction.normalized * metres;
            WalkTo(to, null, 1.25f);
            leaveUntil = Time.time + metres / 1.25f + 0.3f;
        }

        /// <summary>Show or hide the body (a hidden actor keeps its place).</summary>
        public void Show(bool on)
        {
            if (shown == on) return;
            shown = on;
            if (renderers != null) foreach (var r in renderers) if (r) r.enabled = on;
        }
        public bool Shown => shown;

        public void Wave() { if (body && !seat) body.Do(SidCharacter.Action.Wave); }
        public void Gesture(SidCharacter.Action a) { if (body && !seat) body.Do(a); }

        /// <summary>A speech bubble over their head (only when the player can hear it).</summary>
        public void Say(string text, float seconds = 3.5f)
        {
            if (!SidHUD.I || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Play || !shown) return;
            SidHUD.I.Bark(transform, text, seconds);
        }

        void Update()
        {
            if (knocked) return;
            if (!body) return;
            if (seat) { body.Move(0); return; }
            // Job actors and departing drivers walk without SidNpcMotor.
            if (!walking && shown && SidSignal.CrosswalkExit(transform.position, Vector3.zero, out var pavement))
                WalkTo(SidHousing.SafeSpot(pavement, transform.forward, transform.position.y));
            if (walking)
            {
                var to = target - transform.position; to.y = 0;
                float step = speed * Time.deltaTime;
                if (to.magnitude <= step + 0.02f)
                {
                    var p = target; transform.position = p; walking = false; body.Move(0);
                    var cb = arrived; arrived = null; cb?.Invoke();
                }
                else
                {
                    var dir = to.normalized;
                    if (Mathf.Abs(transform.position.y) < 5 && SidSignal.WaitAtKerb(transform.position,dir))
                    { body.Move(0); return; }
                    var next = transform.position + dir * step;
                    transform.position = Mathf.Abs(next.y) < 5 ? SidVehiclePlacement.KeepOutsideCars(next) : next;
                    var y = Mathf.Lerp(transform.position.y, target.y, Mathf.Clamp01(Time.deltaTime * 4));
                    transform.position = new Vector3(transform.position.x, y, transform.position.z);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 540 * Time.deltaTime);
                    body.Move(speed);
                }
            }
            else
            {
                body.Move(0);
                if (lookAt.HasValue)
                {
                    var d = lookAt.Value - transform.position; d.y = 0;
                    if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 360 * Time.deltaTime);
                }
                var pl = SidPlayer.I;
                bool near = pl && (pl.transform.position - transform.position).sqrMagnitude < 25;
                body.lookTarget = near && pl.body && pl.body.animator ? pl.body.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                body.lookWeight = 0.7f;
                if (Time.time > nextIdle) { nextIdle = Time.time + UnityEngine.Random.Range(9f, 20f); if (UnityEngine.Random.value < 0.25f) body.Do(SidCharacter.Action.Stretch); }
            }
            if (leaveUntil > 0 && (Time.time > leaveUntil || !walking)) Destroy(gameObject);
        }
    }
}
