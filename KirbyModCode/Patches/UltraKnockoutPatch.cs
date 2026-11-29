using HarmonyLib;
using KirbyMod.Mechanics;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace KirbyMod.Patches;

/// <summary>
/// An enemy killed by a rare Ultra card's attack is knocked out (UltraKnockout) instead of playing its death
/// animation. StartDeathAnim(bool shouldRemove) is the same in 0.111 and 0.114.
/// </summary>
[HarmonyPatch(typeof(NCreature), nameof(NCreature.StartDeathAnim))]
public static class UltraKnockoutPatch
{
    [HarmonyPrefix]
    public static bool Prefix(NCreature __instance, bool shouldRemove, ref float __result)
    {
        if (UltraKnockout.TryStart(__instance, shouldRemove) is not { } length)
            return true;
        __result = length;
        return false;
    }
}
