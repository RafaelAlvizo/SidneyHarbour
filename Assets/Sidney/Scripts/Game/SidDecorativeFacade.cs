using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A storefront that is scenery only: it has an exterior and collision, but no interior, no door and no
    /// shop.  Placed by SidneyRebuild.Buildings on a lot whose layout collider gives "shopKit" (Beacon Avenue's
    /// smaller storefronts, Buildings Update 1.0).  The passes that turn a kit building into a real venue
    /// (SidneyPolish.NewShops, SidneyRestaurant) skip every building carrying this marker, so a decorative
    /// storefront can never gain a room, a door or a shopping interaction.</summary>
    public class SidDecorativeFacade : MonoBehaviour
    {
    }
}
