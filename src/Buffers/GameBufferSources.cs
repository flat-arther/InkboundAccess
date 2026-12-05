using System;
using System.Collections.Generic;
using System.Linq;
using FixedPointy;
using InkboundAccess.Combat;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Buffers
{
    // Resolve current entities on demand; no pooled Components or native UI references are retained.
    internal static class GameBufferSources
    {
        internal static bool Available => WorldModel.Available;
        internal static WorldState.IReadonly World => NavigationCursor.World;
        internal static EntityHandle Player => NavigationCursor.Player;
        internal static string Context => World.GetWorldGenerationDBRo().GetStageGuid() + ":" + Player.Handle + ":";
        internal static string ScannerKey(int id) => Context + "scanner:" + id;
        internal static string NavKey(ScanItem item) => Context + "nav:" + (item.HazardKey ?? item.Id.ToString());

        private sealed class ReadContext
        {
            internal bool HasNavigation;
            internal int Frame, Revision;
            internal string Context;
            internal FixVec2 Position;
            internal ScanItem Navigation;
        }
        private static ReadContext _read;

        // Share only copied scanner facts during one synchronous read operation.
        // Nested readers share their owner's context; no scope may cross a yield or action.
        internal readonly struct ReadScope : IDisposable
        {
            private readonly ReadContext _owner;
            internal ReadScope(bool begin)
            {
                _owner = _read == null ? (_read = new ReadContext()) : null;
            }
            public void Dispose()
            {
                if (_owner != null && ReferenceEquals(_read, _owner)) _read = null;
            }
        }

        internal static ReadScope BeginRead() => new ReadScope(true);

        internal static IEnumerable<ReviewBuffer> PlayerBuffers()
        {
            if (!Available) yield break;
            var key = Context;
            yield return new ReviewBuffer(key + "player", Loc.T("buffers.player"), () =>
                Available && Context == key ? PlayerLines() : Array.Empty<string>());
        }

        internal static IReadOnlyList<string> PlayerLines()
        {
            var world = World;
            var units = world.GetUnitCombatDBRo();
            var local = Player;
            GameText.Localization = WorldModel.Application.GetLocalizationRo();
            var lines = new List<string>();
            lines.Add(IdentityLine(local, world));
            AddCurrencies(local, world, lines);
            AddHealth(local, world, lines, true);
            lines.Add(WillLine(local, world));
            if (NavigationCursor.InCombat)
            {
                if (units.GetGodModeEnabled(local)) lines.Add(Loc.T("buffers.movement_unlimited"));
                else
                    lines.Add(MovementLine(local, world));
            }
            AddStatuses(local, world, lines, true);
            return lines;
        }

        internal static string IdentityLine(EntityHandle owner, WorldState.IReadonly world)
        {
            var units = world.GetUnitCombatDBRo();
            var library = WorldModel.Application.AssetLibrary;
            string aspectName = CharacterClassDBHelper.TryGetCharacterClassData(owner, world.GetCharacterClassDBRo(),
                library, out var aspect, expectToFind: false) ? GameText.Key(aspect.NameKey) : "";
            // Use the same best solo/party rank and tier label as native player identification.
            var tier = DifficultyHelper.GetDifficultyTierData(library.GetOrLoadGlobalGameData(),
                Math.Max(units.GetFunctionalStat(owner, "YhryT6Wf"), units.GetFunctionalStat(owner, "gQKLeQ3n")), out _);
            return Message.Join("\n", Message.Raw(aspectName),
                Message.Raw(Loc.T("party.level", new { level = units.GetFunctionalStat(owner, "ggntvzpF") })),
                Message.Raw(tier == null ? "" : GameText.Key(tier.NameKey))).Resolve();
        }

        internal static string WillLine(EntityHandle owner, WorldState.IReadonly world)
        {
            int will = world.GetUnitResourceDBRo().GetResourceCountAdjustedForReservations(owner, ResourceType.ManaPoints);
            return Loc.T("buffers.will", new { current = will, max = Math.Max(will, world.GetUnitCombatDBRo().GetFunctionalStat(owner, "bFwnYuVx")) });
        }

        internal static void AddCurrencies(EntityHandle owner, WorldState.IReadonly world, List<string> lines)
        {
            var inventory = world.GetInventoryDBRo();
            lines.Add(Message.Join("\n",
                Message.Raw(Loc.T("buffers.currency", new { name = Loc.T("icon.kwillings"), amount = inventory.GetCurrencyAmount(owner, CurrencyType.Run) })),
                Message.Raw(Loc.T("buffers.currency", new { name = Loc.T("icon.glyphs"), amount = inventory.GetCurrencyAmount(owner, CurrencyType.Gold) }))).Resolve());
        }

        internal static string MovementLine(EntityHandle local, WorldState.IReadonly world)
        {
            var units = world.GetUnitCombatDBRo();
            WorldEngineHelper.CalculateMaxMovementRadiusForPlayer(local, units, out var radius, out var unused);
            double used = (world.GetWorldBoardDBRo().GetEntityPosition(local) - units.GetLastWorldPositionInCombat(local)).GetMagnitude().ToFloat();
            return Loc.T("buffers.movement", new
            {
                remaining = BufferValues.Number(BufferValues.MovementRemaining(radius.ToFloat(), used)),
                max = BufferValues.Number(BufferValues.MovementMeters(units.GetFunctionalStat(local, BufferValues.MovementStat)))
            });
        }

        internal static IEnumerable<ReviewBuffer> ScannerBuffers()
        {
            if (!Available || !Scanner.SelectedId.HasValue) yield break;
            int id = Scanner.SelectedId.Value;
            var item = WorldModel.Collect(out var unused, includeTelegraphs: true).Find(i => i.Id == id);
            if (item == null) yield break;
            string context = Context;
            yield return new ReviewBuffer(ScannerKey(id), Loc.T("buffers.scanner", new { name = item.Name }), () =>
            {
                if (!Available || Context != context || Scanner.SelectedId != id) return Array.Empty<string>();
                var current = WorldModel.Collect(out var origin, includeTelegraphs: true).Find(i => i.Id == id);
                return current == null ? Array.Empty<string>() : ObjectLines(current, false);
            });
        }

        internal static IEnumerable<ReviewBuffer> NavigationCursorBuffers()
        {
            if (!Available || !NavigationCursor.InitializedForWorld) yield break;
            var item = NavigationSubject();
            if (item == null) yield break;
            string key = NavKey(item);
            string context = Context;
            yield return new ReviewBuffer(key, Loc.T("buffers.nav_cursor", new { name = item.Name }), () =>
            {
                if (!Available || Context != context || !NavigationCursor.InitializedForWorld) return Array.Empty<string>();
                var current = NavigationSubject();
                return current != null && NavKey(current) == key ? ObjectLines(current, true) : Array.Empty<string>();
            });
        }

        // Ordinary objects retain hover priority; zones are review-only subjects.
        internal static ScanItem NavigationSubject()
        {
            if (_read == null) return ResolveNavigationSubject();
            string context = Context;
            var position = NavigationCursor.Position;
            int frame = UnityEngine.Time.frameCount, revision = NavigationCursor.CursorRevision;
            if (_read.HasNavigation && _read.Frame == frame && _read.Revision == revision
                && _read.Context == context && _read.Position == position) return _read.Navigation;
            var item = ResolveNavigationSubject();
            _read.Frame = frame; _read.Revision = revision; _read.Context = context; _read.Position = position;
            _read.Navigation = item; _read.HasNavigation = true;
            return item;
        }

        private static ScanItem ResolveNavigationSubject()
        {
            var items = WorldModel.Collect(out var unused, includeTelegraphs: true,
                comparisonOrigin: NavigationCursor.Position.FixVec2ToVector3());
            var hit = NavigationCursor.Hit();
            return hit != null ? items.Find(item => item.Id == hit.Id)
                : items.Find(item => item.HazardKey != null && item.IsHere);
        }

        internal static IReadOnlyList<string> ObjectLines(ScanItem item, bool navigation)
        {
            GameText.Localization = WorldModel.Application.GetLocalizationRo();
            if (item.HazardKey != null) return HazardBuffers.ObjectLines(item);
            var world = World;
            var handle = new EntityHandle(item.Id);
            var lines = new List<string> { item.Name };
            bool equipment = false;
            var loot = world.GetLootDBRo();
            var assets = WorldModel.Application.AssetLibrary;
            if (item.Id >= 0 && loot.GetHasEntity(handle)
                && assets.TryGetData<Data.IItemable>(loot.GetItemDataId(handle), out var data, false)
                && data is Data.EquipmentData equipmentData)
            {
                var subject = ItemBufferSources.Live(Player, world, assets);
                subject.Equipment = equipmentData;
                subject.Item = handle;
                lines = ItemBufferSources.EquipmentLines(subject, artwork: false).ToList();
                equipment = true;
            }
            // Deliberately omit scanner position and interaction state.
            var units = world.GetUnitCombatDBRo();
            bool unit = item.Id >= 0 && units.GetHasEntity(handle);
            bool enemy = unit && units.GetTeam(handle).HasFlag(Team.Enemy);
            if (enemy && InvulnerableEnemy(handle, world))
            {
                var immune = new List<string> { item.Name, Loc.T("preview.immune") };
                AddDescription(item, immune);
                return immune;
            }
            if (unit && !enemy && !string.IsNullOrEmpty(units.GetPlayerId(handle)))
                lines.Add(IdentityLine(handle, world));
            if (enemy) lines.AddRange(EnemyOverview(handle, world, EnemyAttack(handle, world)));
            if (!equipment && !string.IsNullOrWhiteSpace(item.Description)) lines.Add(item.Description);
            AddTotemAuras(handle, world, lines);
            if (unit)
            {
                if (!enemy) AddHealth(handle, world, lines, false);
                AddStatuses(handle, world, lines, false);
                AddBossPhases(handle, world, lines);
            }
            if (navigation && NavigationCursor.Aiming && item.Id >= 0)
                lines.Add(BindingPreview.Individual(item.Id));
            AddDescription(item, lines);
            return lines;
        }

        // How the object looks in the world. Card artwork belongs to UI items only.
        private static void AddDescription(ScanItem item, List<string> lines)
        {
            string description = WorldDescriptions.For(item);
            if (description != null) lines.Add(description);
        }

        // Shield and HP share the first entry so the attack always occupies entry two.
        internal static IReadOnlyList<string> EnemyOverview(EntityHandle handle, WorldState.IReadonly world, string attack)
        {
            if (InvulnerableEnemy(handle, world)) return new[] { Loc.T("preview.immune") };
            var health = new List<string>();
            AddHealth(handle, world, health, false);
            return new[] { health.Count == 0 ? Loc.T("buffers.health_unavailable")
                : Message.Join("\n", health.Select(text => Message.Raw(text)).ToArray()).Resolve(), attack };
        }

        private static string EnemyAttack(EntityHandle owner, WorldState.IReadonly world)
        {
            var library = WorldModel.Application.AssetLibrary;
            var intent = IncomingThreats.GetIntent(owner, world, library, Player);
            if (intent == null) return Loc.T("buffers.no_attack_shown");
            string directTarget = null, timing = null;
            var state = world.GetAIActionIntentDBRo().GetAIActionIntentState(owner);
            if (state.TryGetDirectAttackIntentState(out var direct, out var unused))
            {
                var target = world.GetUnitCombatDBRo().GetDirectTargetEntityHandle(owner);
                if (target.IsValid && world.GetUnitCombatDBRo().GetHasEntity(target))
                    directTarget = UnitNames.Get(target, world, library);
            }
            else if (state.TryGetRegularIntentState(out var regular, out var unused2))
            {
                if (regular.ActionTiming == AIActionTimingType.Immediate) timing = Loc.T("buffers.attack_immediate");
            }
            var targets = Party(world).Select(target => new { Target = target,
                Intent = IncomingThreats.GetIntent(owner, world, library, target) })
                .Where(target => target.Intent?.Hits == true && target.Intent.Ability.GetActionDataWrappers()
                    .Any(wrapper => TeamThreats.ActionEligible(owner, target.Target, wrapper, world))).ToList();
            var results = targets.Select(target => new PreviewReadout.Target { Id = target.Target.Handle,
                Name = UnitNames.Get(target.Target, world, library),
                Result = EnemyIntentReadout.Effects(target.Intent, target.Target, world, library) }).ToList();
            foreach (var result in results)
                if (string.IsNullOrWhiteSpace(result.Result)) result.Result = Loc.T("zones.affected");
            return EnemyAttackReadout.Build(intent.Direct, directTarget, results,
                intent.Direct ? null : AttackGeometry(owner, world, intent.Ability.GetTargetInfo(), false), timing,
                GameText.Key(intent.Ability.NameKey), AbilityDescription(intent.Ability, owner, world));
        }

        internal static string AttackGeometry(EntityHandle owner, WorldState.IReadonly world, Data.TargetInfo.IReadonly info, bool direct)
        {
            if (!direct && info.GetRangeMode() == RangeMode.TeamImmediate)
                return Loc.T("threat.team_wide");
            var state = world.GetAIActionIntentDBRo().GetAIActionIntentState(owner);
            if (direct) return Loc.T("buffers.attack_direct");
            string geometry;
            if (state != null && state.TryGetRegularIntentState(out var regular, out var unused2)
                && TelegraphBoundary.TryShape(world, owner, info, regular.TargetPos, out var shape))
                geometry = HazardBuffers.Geometry(shape, info);
            else geometry = BindingPreview.ShapeForOwner(info, world.GetUnitCombatDBRo().GetDynamicTargetingIndex(owner), world, owner, default);
            return geometry;
        }

        internal static void AddHealth(EntityHandle handle, WorldState.IReadonly world, List<string> lines, bool showZeroShield)
        {
            if (InvulnerableEnemy(handle, world)) { lines.Add(Loc.T("preview.immune")); return; }
            var health = UnitCombatDBHelper.GetHpEnergyShieldStats(handle, world.GetUnitCombatDBRo());
            var text = Message.Join("\n",
                HealthReadout.Current(health.hp, health.maxHp, UsePercentHealth(handle, Player, world), true),
                Message.Raw(showZeroShield || health.energyShield > 0 ? Loc.T("binding.shield", new { amount = health.energyShield }) : "")).Resolve();
            if (!string.IsNullOrWhiteSpace(text)) lines.Add(text);
        }

        internal static void AddStatuses(EntityHandle handle, WorldState.IReadonly world, List<string> lines, bool player, bool detailed = true)
        {
            if (InvulnerableEnemy(handle, world)) return;
            var app = WorldModel.Application;
            if (!app.EventOrchestration.ClientUnitStateRo.TryGetUnitStatusEffects(handle, out var statuses, false)) return;
            foreach (var state in statuses)
            {
                var data = state.statusEffectData;
                if (data == null || state.stacks <= 0) continue;
                var location = data.GetVisualizeInUILocation();
                bool visible = StatusVisible(location, player, state.sourceEntHandle == Player);
                if (!visible) continue;
                string name = GameText.Key(data.NameKey);
                string counterId = data.ClassPassiveStatusEffectNumeralReferenceGuid;
                int? count = null;
                // Match the native aspect HUD's referenced counter, including zero
                // when absent, rather than the passive status's own single stack.
                if (player && location == VisualizeInUILocation.ClassPassiveHudIcon && !string.IsNullOrEmpty(counterId))
                    count = statuses.FirstOrDefault(effect => effect.statusEffectData?.Guid == counterId)?.stacks ?? 0;
                else if (data.IsStackable && (player || state.stacks != 1 || !data.HideNumeralWhenOneStackCount))
                    count = state.stacks;
                string heading = count.HasValue ? Loc.T("buffers.effect_stacked", new { count = count.Value, name }) : name;
                if (location == VisualizeInUILocation.ClassPassiveHudIcon) heading = Loc.T("buffers.passive", new { heading });
                if (!detailed) { lines.Add(heading); continue; }
                StatusEffectStateLocalizationContext context;
                using (StatusEffectStateLocalizationContext.GetFromPool(data, Player, handle, world, app.AssetLibrary, out context))
                {
                    ILocalizationParameterContext descriptionContext = world.GetUnitCombatDBRo().GetTeam(handle) == Team.Enemy
                        ? new EnemyStatusContext(context) : (ILocalizationParameterContext)context;
                    var parts = new List<Message> { Message.Raw(heading) };
                    if (state.numeratorCount.HasValue)
                        parts.Add(Message.Raw(state.denominatorCount.HasValue
                            ? Loc.T("buffers.effect_progress", new { current = state.numeratorCount, total = state.denominatorCount })
                            : Loc.T("buffers.effect_count", new { count = state.numeratorCount })));
                    parts.Add(Message.Raw(GameText.Format(data.DescriptionKey, descriptionContext)));
                    foreach (var helper in data.GetAdditionalHelperDatas())
                        parts.Add(Message.Join("\n", Message.Raw(GameText.Key(helper.NameKey)), Message.Raw(GameText.Format(helper.DescriptionKey, descriptionContext))));
                    lines.Add(Message.Join("\n", parts.ToArray()).Resolve());
                }
            }
        }

        internal static bool StatusVisible(VisualizeInUILocation location, bool player, bool localSource) =>
            location == VisualizeInUILocation.Default
            || (location == VisualizeInUILocation.VisibleForSourcePlayerOnly && localSource)
            || (!player && location == VisualizeInUILocation.EnemyChallengeBuff)
            || (player && location == VisualizeInUILocation.ClassPassiveHudIcon);

        /// <summary>
        /// Whether a hidden status is the stack count behind the local player's aspect icon (Heat,
        /// Psionic Charge): an active ClassPassiveHudIcon status references it as its numeral.
        /// </summary>
        internal static bool AspectCounter(EntityHandle target, Data.StatusEffectData data, WorldState.IReadonly world, ShinyShoe.SharedDataLoader.AssetLibrary library)
        {
            var statuses = world.GetStatusEffectDBRo();
            foreach (var state in statuses.GetStatusEffects(target))
            {
                if (state.Stacks <= 0 || !statuses.TryFindStatusEffectDataId(target, state.InstanceHandle, out var id)
                    || !library.TryGetData<Data.StatusEffectData>(id, out var icon, false)) continue;
                if (icon.GetVisualizeInUILocation() == VisualizeInUILocation.ClassPassiveHudIcon
                    && icon.ClassPassiveStatusEffectNumeralReferenceGuid == data.Guid) return true;
            }
            return false;
        }

        internal static bool InvulnerableEnemy(EntityHandle handle, WorldState.IReadonly world)
        {
            var units = world.GetUnitCombatDBRo();
            return units.GetHasEntity(handle) && units.GetTeam(handle).HasFlag(Team.Enemy) && units.GetInvulnerable(handle);
        }

        internal static bool UsePercentHealth(EntityHandle handle, EntityHandle local, WorldState.IReadonly world)
            => handle != local && UnitCombatDBHelper.GetUnitIsPlayer(world.GetUnitCombatDBRo(), handle);

        // A totem's active auras as keyword entries: the scanner description names them and who
        // they affect; the buffer adds what each one does.
        private static void AddTotemAuras(EntityHandle handle, WorldState.IReadonly world, List<string> lines)
        {
            var totems = world.GetTotemDBRo();
            var library = WorldModel.Application.AssetLibrary;
            if (handle.Handle < 0 || !totems.TryGetTotemDataGuid(handle, out var id)
                || !library.TryGetData<Data.TotemData>(id, out var data, false)
                || !totems.TryGetCreatorUnitHandle(handle, out var creator)
                || !world.GetUnitCombatDBRo().GetHasEntity(creator)) return;
            foreach (var aura in AuraZones.Active(world, handle, creator, data))
            {
                string description;
                using (TotemAuraDataLocalizationContext.GetFromPool(aura.Aura, Player, creator, handle,
                    DamagePreviewType.TotemAuraState, world, library, out var context))
                    description = GameText.Format(aura.Aura.DescriptionKey, context);
                lines.Add(Message.Join("\n", Message.Raw(GameText.Key(aura.Aura.NameKey)), Message.MaybeRaw(description)).Resolve());
            }
        }

        internal static string AbilityDescription(Data.AbilityData ability, EntityHandle owner, WorldState.IReadonly world)
        {
            var app = WorldModel.Application;
            AbilityDataLocalizationContext context;
            using (AbilityDataLocalizationContext.GetFromPool(ability, Handle<AbilityInUse>.Invalid, Player, owner,
                DamagePreviewType.AbilityData, world, app.GetLocalizationRo(), app.AssetLibrary, out context))
                return GameText.Format(ability.DescriptionKey, context);
        }

        internal static IEnumerable<EntityHandle> Party(WorldState.IReadonly world)
        {
            var units = world.GetUnitCombatDBRo();
            foreach (var handle in units.GetUnitsOnTeam(Team.Friendly).OrderBy(h => h == Player ? 0 : 1).ThenBy(h => h.Handle))
                if (!units.GetIsDead(handle)
                    && !units.IsPreSpawned(handle) && !units.GetIsDespawned(handle) && !units.GetIsUnitSuspended(handle)
                    && units.GetCombatZoneEntityHandle(handle) == units.GetCombatZoneEntityHandle(Player)) yield return handle;
        }

        internal static string PartyName(EntityHandle handle, WorldState.IReadonly world) => handle == Player
            ? Loc.T("buffers.you") : UnitNames.Get(handle, world, WorldModel.Application.AssetLibrary);

        internal static void AddBossPhases(EntityHandle handle, WorldState.IReadonly world, List<string> lines,
            bool upcomingOnly = false)
        {
            if (InvulnerableEnemy(handle, world)) return;
            if (!CombatZoneDBHelper.TryGetObjectiveUnitEntityHandle(Player, world.GetUnitCombatDBRo(), world.GetCombatZoneDBRo(), out var boss)
                || boss != handle || !world.GetScriptableObjectDBRo().TryGetGuid(handle, out var id)
                || !WorldModel.Application.AssetLibrary.TryGetData<Data.UnitData>(id, out var data, false)) return;
            var health = UnitCombatDBHelper.GetHpEnergyShieldStats(handle, world.GetUnitCombatDBRo());
            string phaseName = upcomingOnly ? GameText.Key("HelperData_titleKey-hnterW7D-58d8c166e06889647b7db560df4e8be3") : null;
            foreach (var phase in data.AIPhasesRo(handle, world))
            {
                if (phase.StatusEffectCondition != null && world.GetStatusEffectDBRo().GetNumStacks(handle, phase.StatusEffectCondition.Guid) <= 0) continue;
                int percent = phase.UseLiteralHpThreshold && health.maxHp > 0
                    ? (int)((long)phase.HpThreshold * 100 / health.maxHp)
                    : phase.UseLiteralHpThreshold ? 0 : phase.HpThreshold;
                if (percent <= 1) continue;
                if (upcomingOnly)
                {
                    int threshold = phase.UseLiteralHpThreshold ? phase.HpThreshold
                        : DamageHelper.GetHpFromPercent(percent, health.maxHp);
                    if (threshold <= 0 || health.hp <= threshold) continue;
                }
                lines.Add(string.IsNullOrEmpty(phaseName) ? Loc.T("buffers.boss_phase", new { percent })
                    : Loc.T("scanner.boss_phase", new { name = phaseName, percent }));
            }
        }

        internal static IEnumerable<ReviewBuffer> RunBuffers()
        {
            if (!Available) yield break;
            string context = Context;
            yield return new ReviewBuffer(context + "run", Loc.T("buffers.run"), () =>
                Available && Context == context ? RunLines() : Array.Empty<string>());
        }

        internal static IReadOnlyList<string> RunLines() => RunEntries().Select(entry => entry.Text).ToArray();

        // Semantic identities let the Party tree reuse these entries as live, focus-stable rows.
        internal static IReadOnlyList<(string Id, string Text)> RunEntries()
        {
            var app = WorldModel.Application;
            var world = World;
            var generation = world.GetWorldGenerationDBRo();
            var library = app.AssetLibrary;
            GameText.Localization = app.GetLocalizationRo();
            var lines = new List<(string Id, string Text)>();
            if (library.TryGetData<Data.WorldGen.Stage>(generation.GetStageGuid(), out var stage, false))
                lines.Add(("location", GameText.Key(stage.NameKey)));
            if (!WorldGenerationHelper.IsCurrentWorldHub(generation))
            {
                int room = RoomPassages.CurrentRoom(world, library, Player);
                if (room > 0) lines.Add(("room", Loc.T("scanner.room", new { room })));
            }
            if (!WorldGenerationHelper.IsCurrentWorldHub(generation))
            {
                lines.Add(("encounters", Loc.T("buffers.encounters", new { count = generation.GetNumEncountersCompletedThisStage() })));
                lines.Add(("lives", SharedLives(world.GetUnitCombatDBRo())));
            }
            UnitEntityLocalizationContext unitContext;
            using (UnitEntityLocalizationContext.GetFromPool(Player, Player, DamagePreviewType.None, library, world, out unitContext))
            {
                var helperIds = new HashSet<string>();
                AddRunHud(lines, world, unitContext, helperIds);
                var ids = new HashSet<string>();
                if (generation.GetIsRankedRun()) ids.UnionWith(generation.GetStageMutatorsGuids());
                if (generation.GetIsDailyChallenge()) ids.UnionWith(generation.GetDailyChallengeMutatorGuids());
                foreach (var id in ids)
                    if (library.TryGetData<Data.StageMutatorData>(id, out var modifier, false) && !modifier.IsHiddenFromUI
                        && helperIds.Add(modifier.HelperData.Guid))
                        lines.Add(("modifier:" + id, Message.Join("\n", Message.Raw(GameText.Key(modifier.NameKey)),
                            Message.Raw(GameText.Format(modifier.HelperData.DescriptionKey, unitContext))).Resolve()));
            }
            return lines;
        }

        internal static string SharedLives(UnitCombatDB.IReadonly units) => Loc.T("buffers.shared_lives", new { count = units.GetLifePoints() });

        private static void AddRunHud(List<(string Id, string Text)> lines, WorldState.IReadonly world,
            ILocalizationParameterContext context, HashSet<string> helperIds)
        {
            var app = WorldModel.Application;
            var library = app.AssetLibrary;
            var generation = world.GetWorldGenerationDBRo();
            var global = library.GetOrLoadGlobalGameData();
            bool hub = WorldGenerationHelper.IsCurrentWorldHub(generation);
            bool ranked = generation.GetIsRankedRun();
            Data.DifficultyTierData difficulty = null;
            if (hub || ranked)
            {
                int tier = hub ? app.GetPartyRo().GetPartyRankedModeTierLevel(global, app.GetNetworkRo(), world.GetUnitCombatDBRo())
                    : DifficultyHelper.GetTierLevel(global, generation.GetRunDifficultyLevel());
                var levels = global.RankedDifficultyData.DifficultyLevelData;
                if (tier >= 0 && tier < levels.Count)
                {
                    difficulty = levels[tier];
                    lines.Add(("difficulty", Loc.T("buffers.ranked_level", new { level = tier })));
                }
            }
            var challenge = DifficultyHelper.GetChallengeRunData(app.GetPartyRo().OptionalChallengeRunDataGuid, library);
            if (challenge != null) lines.Add(("challenge", GameText.Key(challenge.NameKey)));
            if (!hub)
            {
                if (library.TryGetData<Data.VillainData>(generation.GetVillainGuid(), out var villain, false))
                {
                    lines.Add(("villain", Message.Join("\n", Message.Raw(GameText.Key(villain.NameKey)),
                        Message.Raw(GameText.Format(villain.DescriptionKey, context))).Resolve()));
                    if (DifficultyHelper.TryGetBossChallengeBuffAffix(villain.VillainUnit, world, library, out var buff)
                        && buff.StatusEffectData != null)
                        lines.Add(("villain-buff", Message.Join("\n", Message.Raw(GameText.Key(buff.StatusEffectData.NameKey)),
                            Message.Raw(GameText.Format(buff.StatusEffectData.DescriptionKey, context))).Resolve()));
                }
                // The native tooltip uses challenge helpers instead of difficulty helpers when present.
                foreach (var helper in challenge?.HelperDatas ?? (ranked ? difficulty?.HelperDatas : null) ?? Array.Empty<Data.HelperData>())
                    if (helperIds.Add(helper.Guid))
                        lines.Add(("helper:" + helper.Guid, Message.Join("\n", Message.Raw(GameText.Key(helper.NameKey)),
                            Message.Raw(GameText.Format(helper.DescriptionKey, context))).Resolve()));
            }
            if (generation.GetIsDailyChallenge())
            {
                lines.Add(("daily-score", Loc.T("buffers.daily_score", new { score = DailyChallengeHelper.CalculateDailyChallengeScore(Player, world, library) })));
                // These authored keys live on the HUD prefab rather than in gameplay definitions.
                var hud = app.Screens.FindScreen(ScreenName.HudRunInfo)?.GetVisual() as HudRunInfoScreenVisual;
                if (hud != null && !hub)
                    lines.Add(("daily-description", Message.Join("\n", Message.Raw(GameText.Key(hud.dailyTitleKey)),
                        Message.Raw(GameText.Key(hud.dailyDescriptionKey))).Resolve()));
            }
            var statuses = world.GetStatusEffectDBRo();
            foreach (var state in statuses.GetStatusEffects(Player))
            {
                if (state.Stacks <= 0 || !statuses.TryFindStatusEffectDataId(Player, state.InstanceHandle, out var guid)
                    || !library.TryGetData<Data.StatusEffectData>(guid, out var data)
                    || data.GetVisualizeInUILocation() != VisualizeInUILocation.CombinerKeys) continue;
                using (StatusEffectStateLocalizationContext.GetFromPool(data, Player, Player, world, library, out var statusContext))
                    lines.Add(("key:" + state.InstanceHandle, GameText.WithKeywords(Message.Join("\n", Message.Raw(GameText.Key(data.NameKey)),
                        Message.Raw(GameText.Format(data.DescriptionKey, statusContext))).Resolve(), data.GetAdditionalHelperDatas(), statusContext)));
            }
        }
    }
}
