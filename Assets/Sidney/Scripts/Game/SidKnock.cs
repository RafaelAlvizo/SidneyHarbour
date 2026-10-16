using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>A gentle cartoon tumble when the player's car bumps someone: a little arc backwards,
    /// a flop onto their back, a moment on the ground, then up again (they're fine!).</summary>
    public static class SidKnock
    {
        static readonly string[] Barks = { "Oof!", "Whoa there!", "Careful, dear!", "My goodness!", "I'm okay!", "Beep beep, huh?", "Wheee… ouch." };

        public static IEnumerator Flop(Transform t, SidCharacter body, NavMeshAgent agent, Vector3 push, Action done)
        {
            if (agent && agent.enabled) { if (agent.isOnNavMesh) agent.isStopped = true; agent.enabled = false; }
            push.y = 0; if (push.sqrMagnitude < 0.01f) push = -t.forward;
            var dir = push.normalized;
            var start = t.position; var end = start + dir * 2.4f;
            if (NavMesh.SamplePosition(end, out var hit, 2.5f, NavMesh.AllAreas)) end = hit.position;
            end.y = SidCozyData.Ground(end, start.y);
            t.rotation = Quaternion.LookRotation(-dir);          // facing the car, so they fall backwards
            body?.Down(true);
            SidAudio.PlayAt("whee", start, 0.6f);
            for (float k = 0; k < 0.42f; k += Time.deltaTime)
            {
                float u = k / 0.42f;
                t.position = Vector3.Lerp(start, end, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.7f;
                yield return null;
            }
            t.position = end;
            SidAudio.PlayAt("pop", end, 0.5f);
            if (SidHUD.I && SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play) SidHUD.I.Bark(t, Barks[UnityEngine.Random.Range(0, Barks.Length)], 2.5f);
            yield return new WaitForSeconds(2.0f);
            body?.Down(false);
            yield return new WaitForSeconds(0.7f);
            if (agent)
            {
                agent.enabled = true;
                if (NavMesh.SamplePosition(t.position, out var h2, 3f, NavMesh.AllAreas)) agent.Warp(h2.position);
                if (agent.isOnNavMesh) agent.isStopped = false;
            }
            done?.Invoke();
        }
    }
}
