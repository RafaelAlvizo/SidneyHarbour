using System;
using System.IO;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Builds the Netcode player prefab SidOnline spawns for every player (Resources/Online/SidNetPlayer):
    /// a NetworkObject, a server-authoritative NetworkTransform (position + yaw, interpolated) and SidNetPlayer.
    /// No scene changes: the NetworkManager is made at runtime.  Idempotent; log in Reports/Sidney/Online/setup.txt.
    /// Batch: -executeMethod SidneyHarbor.EditorTools.SidneyOnlineSetup.CreatePlayerPrefab</summary>
    public static class SidneyOnlineSetup
    {
        public const string PrefabPath = "Assets/Sidney/Resources/Online/SidNetPlayer.prefab";

        [MenuItem("Sidney Harbor/Online/Create network player prefab")]
        public static void CreatePlayerPrefab()
        {
            var log = new List<string>();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
                var go = new GameObject("SidNetPlayer");
                var no = go.AddComponent<NetworkObject>();
                no.DontDestroyWithOwner = false;               // a player who leaves takes their avatar with them
                no.AutoObjectParentSync = false;
                no.SynchronizeTransform = true;
                no.SpawnWithObservers = true;
                var nt = go.AddComponent<NetworkTransform>();
                nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;    // host publishes collision-validated positions
                nt.SyncPositionX = nt.SyncPositionY = nt.SyncPositionZ = true;
                nt.SyncRotAngleX = nt.SyncRotAngleZ = false; nt.SyncRotAngleY = true;
                nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
                nt.InLocalSpace = false; nt.Interpolate = true;
                nt.PositionThreshold = 0.01f; nt.RotAngleThreshold = 0.5f;
                nt.UseHalfFloatPrecision = false;              // the town spans +-400 m
                go.AddComponent<SidNetPlayer>();
                var saved = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath, out bool ok);
                Object.DestroyImmediate(go);
                if (!ok || !saved) throw new Exception("SaveAsPrefabAsset failed for " + PrefabPath);
                AssetDatabase.ImportAsset(PrefabPath, ImportAssetOptions.ForceUpdate);
                // the GlobalObjectIdHash every peer uses to name the prefab is made in NetworkObject.OnValidate
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                var netObj = asset.GetComponent<NetworkObject>();
                uint hash = Hash(netObj);
                if (hash == 0)
                {
                    typeof(NetworkObject).GetMethod("OnValidate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(netObj, null);
                    EditorUtility.SetDirty(asset); AssetDatabase.SaveAssets();
                    hash = Hash(netObj);
                }
                if (hash == 0) throw new Exception("the prefab's NetworkObject has no GlobalObjectIdHash");
                // OnValidate sets the hash in memory only: write it into the .prefab so builds carry it
                EditorUtility.SetDirty(netObj); EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();
                if (!File.ReadAllText(PrefabPath).Contains("GlobalObjectIdHash: " + hash)) throw new Exception("GlobalObjectIdHash " + hash + " was not saved into " + PrefabPath);
                log.Add("prefab " + PrefabPath + " guid " + AssetDatabase.AssetPathToGUID(PrefabPath) + " GlobalObjectIdHash " + hash);
                log.Add("OK");
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory("Reports/Sidney/Online");
            File.WriteAllLines("Reports/Sidney/Online/setup.txt", log);
            foreach (var l in log) Debug.Log("SIDNEY_ONLINE " + l);
        }

        static uint Hash(NetworkObject netObj)
        {
            var so = new SerializedObject(netObj);
            var p = so.FindProperty("GlobalObjectIdHash");
            return p != null ? p.uintValue : 0;
        }
    }
}
