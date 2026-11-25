using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    public enum SidHouseAccess { Public, Friends, Selected, Private }
    public enum SidHouseAction { Enter, Decorate, Chores, Closet, Other, Sit }

    /// <summary>Saved on the house, never in the computer's general settings. IDs, not names, grant access.</summary>
    [Serializable] public sealed class SidHousePolicy
    {
        public SidHouseAccess access;
        public bool decorate, chores, closet, other;
        public List<SidPlayerRef> allowed = new List<SidPlayerRef>();

        public void Normalize()
        {
            if (!Enum.IsDefined(typeof(SidHouseAccess), access)) access = SidHouseAccess.Private;
            if (allowed == null) allowed = new List<SidPlayerRef>();
            var ids = new HashSet<string>();
            allowed.RemoveAll(p => p == null || string.IsNullOrEmpty(p.id) || p.id.Length > 128 || !ids.Add(p.id));
        }

        public bool Allows(string owner, string visitor, bool friend, SidHouseAction action)
        {
            if (string.IsNullOrEmpty(owner) || string.IsNullOrEmpty(visitor)) return false;
            if (owner == visitor) return true;
            bool enter = access == SidHouseAccess.Public || access == SidHouseAccess.Friends && friend
                || access == SidHouseAccess.Selected && allowed != null && allowed.Exists(p => p != null && p.id == visitor);
            if (!enter) return false;
            switch (action)
            {
                case SidHouseAction.Enter:
                case SidHouseAction.Sit: return true;
                case SidHouseAction.Decorate: return decorate;
                case SidHouseAction.Chores: return chores;
                case SidHouseAction.Closet: return closet;
                case SidHouseAction.Other: return other;
                default: return false;
            }
        }
    }

    [Serializable] public sealed class SidSharedHouse
    {
        public string owner = "", name = "";
        public ulong client;
        public int slot, revision;
        public int edits;                    // furniture and garden ornament commits only (decorating checks this, so a watered bed doesn't spoil a draft)
        public SidHouse house;
        public List<string> friends = new List<string>();
        public string Id => owner + "/" + house.plotId;
        public SidSharedHouse Copy() => JsonUtility.FromJson<SidSharedHouse>(JsonUtility.ToJson(this));
    }
}
