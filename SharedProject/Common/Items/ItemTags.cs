using Barotrauma;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Cached item tags that are not already exposed by Barotrauma <see cref="Tags"/> or item wrappers.
/// </summary>
public static class ItemTags
{
    public static readonly Identifier DivingLocker = "diving".ToIdentifier();
    public static readonly Identifier RailgunAmmo = "railgunammo".ToIdentifier();
    public static readonly Identifier DepthChargeAmmo = "depthchargeammo".ToIdentifier();
    public static readonly Identifier TurretAmmo = "turretammo".ToIdentifier();
    public static readonly Identifier TurretAmmoSource = "turretammosource".ToIdentifier();
    public static readonly Identifier DepthChargeAmmoSource = "depthchargeammosource".ToIdentifier();
}