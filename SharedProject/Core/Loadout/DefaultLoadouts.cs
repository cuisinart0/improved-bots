using System.Collections.Generic;

namespace ImprovedBots.Core.Loadout;

/// <summary>
/// Hardcoded empty default loadout groups (Captain, Engineer, Mechanic, Medic, Security Officer)
/// seeded on first run or when resetting to defaults.
/// </summary>
public static class DefaultLoadouts
{
    public static List<Loadout> CreateAll() =>
    [
        CreateCaptain(),
        CreateEngineer(),
        CreateMechanic(),
        CreateMedic(),
        CreateSecurityOfficer()
    ];

    public static Loadout CreateCaptain() => new("captain", "Captain");

    public static Loadout CreateEngineer() => new("engineer", "Engineer");

    public static Loadout CreateMechanic() => new("mechanic", "Mechanic");

    public static Loadout CreateMedic() => new("medicaldoctor", "Medic");

    public static Loadout CreateSecurityOfficer() => new("securityofficer", "Security Officer");
}
