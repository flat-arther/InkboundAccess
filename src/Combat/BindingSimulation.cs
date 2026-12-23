using InkboundAccess.Exploration;
using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Buffers;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;
using Outcome = InkboundAccess.Combat.PreviewOutcome;

namespace InkboundAccess.Combat
{
    /// <summary>Copied results of the last native binding simulation and the exact aim that produced them.</summary>
    internal sealed class BindingSimulation
    {
        internal readonly Dictionary<int, Outcome> Outcomes = new Dictionary<int, Outcome>();
        internal BindingAim Aim;
        internal string Warning;

        internal void Clear() { Aim = null; Warning = null; Outcomes.Clear(); }

        internal void Capture(CombatPreviewSystem.Components comps)
        {
            Clear();
            if (!comps.targetingSystemRo.GetIsTargeting() || !comps.targetingSystemRo.TargetIsValid) return;
            GameText.Localization = WorldModel.Application.GetLocalizationRo();
            var predicted = comps.combatPrediction.SimulatedAbilityWorldStateCopy.GetUnitCombatDBRo();
            var current = comps.predictedWorldStateRo.GetUnitCombatDBRo();
            var damage = new Dictionary<int, int>();
            var effects = new Dictionary<int, Outcome>();
            var local = comps.targetingSystemRo.GetEntityHandle();
            var randomChanges = ChanceStatusPreview.RandomChanges(comps.combatPrediction.AbilitySimulatedWorldStateChanges);
            bool finishesCombat = comps.combatPrediction.AbilitySimulatedWorldStateChanges.WorldStateChangesListRo
                .Any(change => change is WorldStateChangeCombatFinishedStartSequence);
            var warningTargets = new List<PreviewReadout.Target>();
            foreach (var recipient in GameBufferSources.Party(comps.predictedWorldStateRo))
            {
                var reaction = new Outcome();
                foreach (var source in IncomingThreats.Sources(comps.predictedWorldStateRo,
                    comps.combatPrediction.AbilitySimulatedWorldStateChanges, recipient, comps.assetLibrary))
                {
                    if (source.Owner == local.Handle || (source.Damage <= 0 && source.HpLoss <= 0 && source.ShieldLoss <= 0)) continue;
                    string key = source.Kind == "other" ? "preview.retaliation" : "preview.external_damage";
                    if (!string.IsNullOrWhiteSpace(source.DamageType)) key += "_typed";
                    reaction.Consequences[source.Owner + ":" + source.EffectId + ":" + source.DamageType] =
                        Loc.T(key, new { amount = source.Damage, type = source.DamageType, name = source.Name, effect = source.Effect });
                }
                foreach (var source in TriggeredEffects.Statuses(comps.predictedWorldStateRo,
                    comps.combatPrediction.SimulatedAbilityWorldStateCopy,
                    comps.combatPrediction.AbilitySimulatedWorldStateChanges, recipient))
                    reaction.Consequences[source.Owner.Handle + ":status:" + source.Status.Guid + ":" + source.Chance] =
                        Loc.T(source.Chance < 100 ? "preview.external_status_chance" : "preview.external_status", new
                        { name = IncomingThreats.SourceName(source.Owner, current.GetHasEntity(source.Owner)
                            ? comps.predictedWorldStateRo : comps.combatPrediction.SimulatedAbilityWorldStateCopy),
                            effect = GameText.Key(source.Status.NameKey), amount = source.Stacks, chance = source.Chance });
                if (reaction.Consequences.Count == 0) continue;
                reaction.Kills = NewlyDefeated(recipient, current, predicted);
                effects[recipient.Handle] = reaction;
                warningTargets.Add(new PreviewReadout.Target { Id = recipient.Handle,
                    Name = GameBufferSources.PartyName(recipient, comps.predictedWorldStateRo), Result = reaction.Describe() });
            }
            Warning = warningTargets.Count == 0 ? null : new PreviewReadout().Read(warningTargets, true);
            var extras = new CombatChanges(comps.combatPrediction.SimulatedAbilityWorldStateCopy, local, comps.assetLibrary, true);
            foreach (var change in comps.combatPrediction.AbilitySimulatedWorldStateChanges.WorldStateChangesListRo)
            {
                if (change is WorldStateChangeCombatFinishedStartSequence) break;
                var extra = extras.Read(change, out var recipient);
                if (extra != null && current.GetHasEntity(recipient))
                {
                    if (randomChanges.TryGetValue(change, out int probability)) extra.Chance = probability;
                    Result(effects, recipient.Handle).Changes.Add(extra);
                }
                if (change is WorldStateChangeHealUnit heal)
                {
                    var healing = Result(effects, heal.UnitEntityHandle.Handle);
                    healing.HealingAttempt = true;
                    healing.Healing += heal.HealAmount;
                }
                else if (change is WorldStateChangeAddEnergyShieldToUnit shield)
                    Result(effects, shield.UnitEntityHandle.Handle).ShieldGain += shield.AddEnergyShield;
                else if (change is WorldStateChangeUnitAddStatusEffectStacks gain)
                {
                    randomChanges.TryGetValue(change, out int chance);
                    // Party reactions are attributed separately from outgoing binding effects.
                    if (!ExternalPartyEffect(gain.TargetUnitEntityHandle, gain.CasterUnitEntityHandle, local,
                        comps.predictedWorldStateRo, comps.combatPrediction.SimulatedAbilityWorldStateCopy))
                        CaptureStatus(effects, gain.TargetUnitEntityHandle.Handle, gain.CasterUnitEntityHandle.Handle,
                            gain.StatusEffectData, gain.StacksAdded, false, current, chance == 0 ? 100 : chance);
                }
                else if (change is WorldStateChangeUnitRemoveStatusEffectStacks loss)
                {
                    randomChanges.TryGetValue(change, out int chance);
                    // Ending the encounter retires Weaver's combat statuses before the
                    // formal finish event too. These are not another target of the cast.
                    if (!finishesCombat || loss.TargetUnitEntityHandle != local)
                        CaptureStatus(effects, loss.TargetUnitEntityHandle.Handle, loss.CasterUnitEntityHandle.Handle,
                            loss.StatusEffectData, loss.StacksRemoved, true, current, chance == 0 ? 100 : chance);
                }
                if (!(change is WorldStateChangeDamageUnit hit)) continue;
                if (current.GetTeam(hit.TargetUnitHandle) == Team.Friendly && hit.SourceEntityHandle != local) continue;
                var result = Result(effects, hit.TargetUnitHandle.Handle);
                if (hit.WasDodged) { result.Dodges = true; continue; }
                damage.TryGetValue(hit.TargetUnitHandle.Handle, out int amount);
                damage[hit.TargetUnitHandle.Handle] = amount + Math.Max(0, hit.DamageAmount);
            }
            foreach (var candidate in ChanceStatusPreview.OtherResults(comps.combatPrediction.SimulatedAbilityWorldStateCopy))
            {
                if (!current.GetHasEntity(new EntityHandle(candidate.Target))) continue;
                var changes = Result(effects, candidate.Target).Changes;
                var item = candidate.Result;
                if (!changes.Any(c => c.Chance == item.Chance && c.Id == item.Id &&
                    c.StatusId == item.StatusId && c.StatusRemoved == item.StatusRemoved &&
                    (c.Kind == item.Kind || c.Kind == "created" && item.Kind == "create_chance"))) changes.Add(item);
            }
            foreach (var candidate in ChanceStatusPreview.Read(comps.combatPrediction.SimulatedAbilityWorldStateCopy))
            {
                if (ExternalPartyEffect(new EntityHandle(candidate.Target), new EntityHandle(candidate.Source), local,
                    comps.predictedWorldStateRo, comps.combatPrediction.SimulatedAbilityWorldStateCopy)) continue;
                var effect = candidate.Effect;
                Result(effects, candidate.Target).AddStatus(candidate.Id, effect.Name, effect.Amount, effect.Removed, effect.Chance);
            }
            foreach (var handle in current.GetUnits())
            {
                if (!predicted.GetHasEntity(handle) || current.GetIsDead(handle)) continue;
                // Blight pools and Creeping Blight are native units the simulation hits, not targets.
                if (BlightHelper.IsGroundGunk(handle, comps.predictedWorldStateRo, WorldModel.Application.AssetLibrary)) continue;
                var before = UnitCombatDBHelper.GetHpEnergyShieldStats(handle, current);
                var after = UnitCombatDBHelper.GetHpEnergyShieldStats(handle, predicted);
                bool despawns = predicted.GetIsDespawned(handle);
                bool kills = !despawns && NewlyDefeated(handle, current, predicted);
                damage.TryGetValue(handle.Handle, out int damageAmount);
                bool hitTarget = damage.ContainsKey(handle.Handle);
                effects.TryGetValue(handle.Handle, out var result);
                // A temporary stack or an unchanged aspect counter leaves no recipient.
                if (result != null && !result.HasBindingEffect && result.Consequences.Count == 0) result = null;
                // Keep attributed reactions alongside actual self-healing/shield/status results.
                if (handle == local && !hitTarget && result == null) continue;
                if (before == after && !kills && !despawns && !hitTarget && result == null) continue;
                result = result ?? new Outcome();
                result.Damage = damageAmount;
                result.Hp = Math.Max(0, after.hp);
                result.MaxHp = after.maxHp;
                result.PercentHealth = GameBufferSources.UsePercentHealth(handle, local, comps.predictedWorldStateRo);
                result.Shield = Math.Max(0, after.energyShield);
                result.ShieldChanged = before.energyShield != after.energyShield;
                result.Hit = hitTarget;
                result.Kills = kills;
                result.Despawns = despawns;
                result.Immune = current.GetInvulnerable(handle);
                Outcomes[handle.Handle] = result;
            }
            Aim = new BindingAim(comps.targetingSystemRo, comps.predictedWorldStateRo);
        }

        internal static bool NewlyDefeated(EntityHandle handle, UnitCombatDB.IReadonly current, UnitCombatDB.IReadonly predicted)
        {
            return !current.GetIsDead(handle) && !current.GetIsNearDeath(handle)
                && UnitCombatDBHelper.GetHpEnergyShieldStats(handle, current).hp > 0
                && (predicted.GetIsDead(handle) || predicted.GetIsNearDeath(handle)
                    || UnitCombatDBHelper.GetHpEnergyShieldStats(handle, predicted).hp <= 0);
        }

        private static bool ExternalPartyEffect(EntityHandle target, EntityHandle source, EntityHandle caster,
            WorldState.IReadonly current, WorldState.IReadonly predicted) => source != caster
            && current.GetUnitCombatDBRo().GetTeam(target) == Team.Friendly
            && TriggeredEffects.ExternalHostile(source, target, current, predicted);

        private static Outcome Result(Dictionary<int, Outcome> results, int id)
        {
            if (!results.TryGetValue(id, out var result)) results[id] = result = new Outcome();
            return result;
        }

        private static void CaptureStatus(Dictionary<int, Outcome> results, int targetId, int casterId,
            Data.StatusEffectData data, int amount, bool removed, UnitCombatDB.IReadonly units, int chance = 100)
        {
            var target = new EntityHandle(targetId);
            if (data == null || amount <= 0 || !units.GetHasEntity(target)) return;
            // The local aspect counter (Psionic Charge, Heat) is hidden natively but shown on the aspect icon.
            bool counter = target == NavigationCursor.Player
                && GameBufferSources.AspectCounter(target, data, NavigationCursor.World, WorldModel.Application.AssetLibrary);
            if (!counter && (data.HideNotification || !GameBufferSources.StatusVisible(data.GetVisualizeInUILocation(),
                units.GetTeam(target) == Team.Friendly, casterId == NavigationCursor.Player.Handle))) return;
            Result(results, targetId).AddStatus(data.Guid, GameText.Key(data.NameKey), amount, removed, chance);
        }

    }
}
