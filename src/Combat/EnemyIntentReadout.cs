using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Buffers;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe.Ares;
using ShinyShoe.Ares.SharedSOs.ActionNodes;
using ShinyShoe.Ares.SharedSOs.SetupNodes;
using ShinyShoe.Ares.WorldHandle;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    // Short inspection of the displayed attack, independent of the player's aimed binding.
    internal static class EnemyIntentReadout
    {
        internal static string Read(EntityHandle owner, WorldState.IReadonly world)
        {
            // Scanner and cursor already report invulnerability in place of health.
            if (GameBufferSources.InvulnerableEnemy(owner, world)) return null;
            var library = WorldModel.Application.AssetLibrary;
            var local = NavigationCursor.Player;
            var intent = IncomingThreats.GetIntent(owner, world, library, local);
            if (intent == null) return null;
            var target = local;
            if (intent.Direct)
            {
                target = world.GetUnitCombatDBRo().GetDirectTargetEntityHandle(owner);
                if (!target.IsValid || !world.GetUnitCombatDBRo().GetHasEntity(target))
                    return Loc.T("incoming.direct");
                intent = IncomingThreats.GetIntent(owner, world, library, target);
            }
            intent.Hits &= intent.Ability.GetActionDataWrappers().Any(wrapper => TeamThreats.ActionEligible(owner, target, wrapper, world));
            string effects = intent.Hits ? Effects(intent, target, world, library) : null;
            return Format(intent.Direct, intent.Hits,
                intent.Direct ? UnitNames.Get(target, world, library) : ZoneShapeText.Name(intent.Ability.GetTargetInfo()), effects);
        }

        internal static string Format(bool direct, bool hits, string subject, string effects)
        {
            string action = direct ? Loc.T("intent.attacking", new { name = subject })
                : hits ? Loc.T("intent.affecting_you", new { shape = subject }) : subject;
            return string.IsNullOrEmpty(effects) ? action : Loc.T("intent.effects", new { action, effects });
        }

        internal static string Effects(IncomingThreats.Intent intent, EntityHandle target, WorldState.IReadonly world,
            ShinyShoe.SharedDataLoader.AssetLibrary library)
        {
            var statuses = Collect(intent, target, world, library, out int damage);
            return DescribeEffects(damage, statuses.Values);
        }

        internal static Dictionary<string, PreviewStatus> Collect(IncomingThreats.Intent intent, EntityHandle target,
            WorldState.IReadonly world, ShinyShoe.SharedDataLoader.AssetLibrary library, out int damage)
        {
            var statuses = new Dictionary<string, PreviewStatus>();
            var additions = new Dictionary<string, int>();
            damage = 0;
            foreach (var wrapper in intent.Ability.GetActionDataWrappers())
            {
                if (!TeamThreats.ActionEligible(intent.Owner, target, wrapper, world)) continue;
                var action = wrapper.GetAction();
                var state = ActionState.CreateCollectDamageForAbility(intent.Owner, target, intent.Ability,
                    Handle<AbilityInUse>.Invalid, action, DamagePreviewType.AbilityData);
                var parameters = new Data.ActionNodeMethodParameters(state, action, null, null, world, library);
                Data.ActionNodeBase node = action.GetActionGraph().nodes.OfType<ActionNodeEntry>().FirstOrDefault();
                var visited = new HashSet<Data.ActionNodeBase>();
                while (node != null && visited.Add(node) && visited.Count <= 256)
                {
                    bool adds = node is AddStatusActionNode && node.GetPortEntityHandle("unitEntityHandle", parameters) == target;
                    adds |= node is AddStatusToTeamActionNode
                        && node.GetPortTeam("team", parameters) == world.GetUnitCombatDBRo().GetTeam(target);
                    if (adds)
                    {
                        string id = node.GetPortStatusEffectId("statusId", parameters);
                        int amount = node.GetPortInteger("amount", parameters);
                        if (amount > 0 && library.TryGetData<Data.StatusEffectData>(id, out var status, false)
                            && !status.HideNotification
                            && GameBufferSources.StatusVisible(status.GetVisualizeInUILocation(), true, false)
                            && !StatusEffectHelper.StatusIsCurrentlyOverwritten(target, status, world.GetStatusEffectDBRo(), library))
                        {
                            if (!statuses.TryGetValue(id, out var value))
                                statuses.Add(id, value = new PreviewStatus { Name = GameText.Key(status.NameKey) });
                            var source = node.GetPortEntityHandle("sourceUnitEntityHandle", parameters);
                            if (node is AddStatusToTeamActionNode && source.IsInvalid) source = intent.Owner;
                            string instance = status.CreateNewInstancePerUnit ? id + ":" + source.Handle : id;
                            additions.TryGetValue(instance, out int added);
                            int existing = status.CreateNewInstanceOnAdd ? 0 : world.GetStatusEffectDBRo().GetStatusEffects(target)
                                .FirstOrDefault(effect => effect.StatusDataId == id
                                    && (!status.CreateNewInstancePerUnit || effect.SourceUnitEntityHandle == source))?.Stacks ?? 0;
                            if (status.MaxStacks > 0) amount = System.Math.Min(amount,
                                System.Math.Max(0, status.MaxStacks - existing - (status.CreateNewInstanceOnAdd ? 0 : added)));
                            additions[instance] = added + amount;
                            value.Amount += amount;
                        }
                    }
                    // Native read-only traversal evaluates the same conditional exits and damage ports
                    // as the intent UI. Never Resolve nodes or change the inspected world.
                    node = node.CollectDamage(state, action, false, world, library,
                        out var baseDamage, out var buffedDamage, out var finalDamage, out var ignoresShields);
                    damage += System.Math.Max(0, finalDamage);
                }
            }
            return statuses;
        }

        internal static string DescribeEffects(int damage, IEnumerable<PreviewStatus> statuses)
        {
            var names = statuses.Where(status => status.Amount > 0 && !string.IsNullOrWhiteSpace(status.Name))
                .Select(status => Message.Localized(Loc.Table, "intent.status", new { amount = status.Amount, name = status.Name })).ToArray();
            Message applications = names.Length < 2 ? Message.Join("", names) : Message.Localized(Loc.Table,
                names.Length == 2 ? "log.list_pair" : "log.list_last", new
                { head = Message.Join(", ", names.Take(names.Length - 1).ToArray()), tail = names.Last() });
            var parts = new List<Message>();
            if (damage > 0) parts.Add(Message.Localized(Loc.Table, "preview.damage", new { amount = damage }));
            if (names.Length > 0) parts.Add(Message.Localized(Loc.Table, "intent.applies", new { effects = applications }));
            return Message.Join("\n", parts.ToArray()).Resolve();
        }
    }
}
