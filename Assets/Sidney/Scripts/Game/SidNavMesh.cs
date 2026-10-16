using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>Loads the baked town navmesh at runtime. NPC agents are saved disabled and only
    /// switched on once this has run, so they never spawn before the navmesh exists.</summary>
    [DefaultExecutionOrder(-500)]
    public class SidNavMesh : MonoBehaviour
    {
        public NavMeshData data;
        NavMeshDataInstance inst;
        static SidNavMesh current;
        public static bool Loaded => current && current.inst.valid;

        void Awake() { Load(); }
        void OnEnable() { Load(); }
        void Load()
        {
            if (inst.valid || !data) return;
            inst = NavMesh.AddNavMeshData(data); current = this;
        }
        void OnDisable() { if (inst.valid) inst.Remove(); }

        /// <summary>Make sure the navmesh is in (safe to call from any Start).</summary>
        public static void Ensure()
        {
            if (Loaded) return;
            var n = FindAnyObjectByType<SidNavMesh>(); if (n) n.Load();
        }

        /// <summary>Place a disabled/seated agent on a valid surface before enabling it.</summary>
        public static bool PlaceAgent(NavMeshAgent agent, Vector3 at, float radius = 4f)
        {
            if (!agent) return false;
            Ensure();
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            if (!NavMesh.SamplePosition(at, out var hit, radius, filter)) return false;
            if (agent.enabled && agent.isOnNavMesh) return agent.Warp(hit.position);
            agent.enabled = false;
            agent.transform.position = hit.position;
            agent.enabled = true;
            return agent.isOnNavMesh;
        }

        public static int Triangles() { var t = NavMesh.CalculateTriangulation(); return t.indices == null ? 0 : t.indices.Length / 3; }
    }
}
