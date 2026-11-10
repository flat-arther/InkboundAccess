using System;

namespace InkboundAccess.Exploration
{
    internal static class InteractableLifecycle
    {
        // Authored native state-machine names, not localized object labels. State names alone
        // are ambiguous: ActivatedState is a usable potion supply, but a completed draft.
        internal static bool IsSpent(string machine, string state, bool canInteract)
        {
            if (canInteract) return false;
            if (state == "HiddenState") return true;
            if (machine == "Destructible_FSM") return state == "DestroyedState";
            if (machine == "Potion_Interactable_FSM") return state == "DisabledState";
            // CombatStart has no outgoing transitions from either consumed/unavailable state.
            // A usable marker (including one restored by the game) still wins above.
            if (machine == "CombatStart_FSM") return state == "OpenedState" || state == "InactiveState";
            if (string.IsNullOrEmpty(machine)) return false;

            if (state == "OpenedState")
                return machine.StartsWith("Vault_", StringComparison.Ordinal)
                    || machine.StartsWith("InkOrb_", StringComparison.Ordinal);
            if (state != "ActivatedState") return false;
            return machine.StartsWith("ItemDraft_", StringComparison.Ordinal)
                || machine.StartsWith("ChestOpen_", StringComparison.Ordinal)
                || machine.StartsWith("SpawnLoot_", StringComparison.Ordinal)
                || machine.StartsWith("AbilityDraft_", StringComparison.Ordinal)
                || machine.StartsWith("AbilityUpgradeDraft_", StringComparison.Ordinal)
                || machine.StartsWith("AbilityAscensionDraft_", StringComparison.Ordinal)
                || machine.StartsWith("InventoryModification_", StringComparison.Ordinal);
        }
    }
}
