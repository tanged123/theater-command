using HarmonyLib;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Uprated Turbines on a jet: every nozzle, afterburner included, pushes the extra on top of the
/// force the game just put on the part. Only where the aircraft is simulated.
/// </summary>
[HarmonyPatch(typeof(JetNozzle), nameof(JetNozzle.Thrust))]
internal static class CommanderJetThrustPatches
{
    private static float askedAt = -1f;
    private static FactionHQ? askedFor;
    private static float extra;

    [HarmonyPostfix]
    internal static void Postfix(Aircraft ___aircraft, UnitPart ___part, Transform ___thrustTransform, float ___thrustProportion, float ___totalThrust)
    {
        if (___aircraft == null || !___aircraft.LocalSim || ___thrustProportion <= 0f || ___part == null || ___part.rb == null)
        {
            return;
        }

        // Hundreds of nozzles a frame, and the ones of an aircraft follow each other: ask once per side and step.
        FactionHQ hq = ___aircraft.NetworkHQ;
        if (askedAt != Time.fixedTime || !ReferenceEquals(askedFor, hq))
        {
            askedAt = Time.fixedTime;
            askedFor = hq;
            extra = CommanderEconomyService.ThrustFactor(hq) - 1f;
        }

        if (extra > 0f)
        {
            ___part.rb.AddForceAtPosition(___thrustTransform.forward * (___totalThrust * extra), ___thrustTransform.position);
        }
    }
}
