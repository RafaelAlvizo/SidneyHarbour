using System;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>Which houses the Harbour Office offers to players (sidneyHarbor/live/houses, set on the admin site's
    /// Houses page through the setHouseOffers function):
    ///   { "rev": n, "updatedAt": ms, "types": { "&lt;house id&gt;": "offered" | "withdrawn" | "hidden" } }
    /// <b>offered</b> (also any house the office says nothing about): listed in the house chooser and for sale.
    /// <b>withdrawn</b>: still listed so players can look at it, marked "Not for sale", and can't be bought.
    /// <b>hidden</b>: not listed at all.
    /// Only buying is affected: a house a player already owns stays theirs (and still comes along to online towns), and the
    /// town's neighbours keep their houses.  Games that aren't linked to the office (offline, not signed in, automated
    /// runs) offer every house in the build.</summary>
    public static class SidHouseOffers
    {
        public enum Offer { Offered, Withdrawn, Hidden }

        static D Types => testTypes ?? (SidLiveLink.Running ? SidLiveLink.Live.D("houses").D("types") : null);
        static D testTypes;
        /// <summary>Automated checks (SidRenovationAudit): stand in for the office's list (null: the office's again).</summary>
        public static void TestSet(D types)
        {
            testTypes = types;
            try { Changed?.Invoke(); } catch (Exception e) { UnityEngine.Debug.LogException(e); }
        }

        /// <summary>The office's word on this house (Offered when it says nothing).</summary>
        public static Offer Of(string houseId)
        {
            var t = Types;
            if (t == null || string.IsNullOrEmpty(houseId)) return Offer.Offered;
            switch (t.S(houseId))
            {
                case "hidden": return Offer.Hidden;
                case "withdrawn": return Offer.Withdrawn;
                default: return Offer.Offered;
            }
        }
        /// <summary>Players can see this house in the chooser (offered or withdrawn).</summary>
        public static bool Listed(string houseId) => Of(houseId) != Offer.Hidden;
        /// <summary>Players can buy this house.</summary>
        public static bool ForSale(string houseId) => Of(houseId) == Offer.Offered;

        /// <summary>The office changed what it offers (the house chooser lists the houses again).</summary>
        public static event Action Changed;
        static int rev = int.MinValue;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Changed = null; rev = int.MinValue; testTypes = null; }

        /// <summary>SidLiveLink.LiveChanged (wired by SidHarbourOffice): tell the chooser only when the houses changed.</summary>
        internal static void OnLive()
        {
            var h = SidLiveLink.Running ? SidLiveLink.Live.D("houses") : null;
            int now = h != null ? h.I("rev", -1) : -1;
            if (now == rev) return;
            rev = now;
            try { Changed?.Invoke(); } catch (Exception e) { UnityEngine.Debug.LogException(e); }
        }
    }
}
