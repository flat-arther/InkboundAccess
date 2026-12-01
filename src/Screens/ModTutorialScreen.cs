using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using InkboundAccess.Exploration;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Tutorials;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.EcsEventSystem;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    [HarmonyPatch]
    internal static class ModTutorialScreen
    {
        private const string OpeningNpc = "wyfkaLuJ";
        private static ConfigFile _config;
        private static ConfigEntry<string> _saved;
        private static LessonProgress _lesson;
        private static string _profile, _lastObjective, _objectiveStep, _lastCombatState;
        private static float _objectiveAt;
        private static float? _guardianObjectiveAt;
        private static Dialog _dialog;
        private static bool _covered;
        private static EntityHandle _npc = EntityHandle.InvalidEntity;
        private static string _npcName;
        private static bool _introWorld, _combat, _playerTurn, _dialogueSeen, _openingComplete;
        private static bool _played, _enemyPhase;
        private static bool _resumeObjective;
        private static WorldState.IReadonly World => WorldModel.Application.WorldClient.GetWorldStateRo();
        private static EntityHandle Player => WorldModel.Application.GetNetworkRo().LocalEntityHandleInWorld;

        internal static void Initialize(ConfigFile config)
        {
            _config = config;
            ModInput.GameActionPerformed += ActionPerformed;
        }

        internal static void Shutdown()
        {
            ModInput.GameActionPerformed -= ActionPerformed;
            Close();
        }

        private static void ActionPerformed(string id) => Guard(() =>
        {
            if (id == "CursorModeToggle" && UpdateContext() && _combat) TutorialExplanations.Queue("aimingmodes");
        });

        /// <summary>Current guided objective, or null when there is none to show.</summary>
        internal static string CurrentObjective => _lesson == null || _lesson.Done || !WorldModel.Available || !_introWorld
            || (_lesson.Step == Lesson.FindExit && !_lesson.AppearanceConfirmed)
            ? null : TutorialText.Objective(_lesson.Step.ToString());

        internal static string NpcName => _npcName;

        /// <summary>Only the first fight's first turn is held, until a binding has been used.</summary>
        internal static bool BlockEndTurn()
        {
            if (!EndTurnBlocked) return false;
            NavigationCursor.Announce(TutorialText.EndTurnLocked());
            return true;
        }

        // _played is set by the confirmed local binding-play event, even before Tick
        // has advanced the lesson. Selecting, aiming or confirming a warning cannot unlock it.
        internal static bool EndTurnBlocked => _config != null && UpdateContext() && _introWorld && _playerTurn && CurrentTurn() == 0
            && TutorialHelper.IsTutorialEncounter(1, World.GetWorldGenerationDBRo(), World.GetCombatZoneDBRo(),
                WorldModel.Application.AssetLibrary, out _)
            && _lesson.EndTurnLocked && !_played;

        [HarmonyPrefix, HarmonyPatch(typeof(TutorialSystem), "TryTransitionBecauseOfTrigger")]
        private static bool SuppressNative(ref bool __result) { __result = false; return false; }

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception error) { Plugin.Log.LogError($"[tutorial] {error}"); }
        }

        private static void Save()
        {
            if (_lesson == null || _saved == null) return;
            string value = _lesson.Save();
            if (_saved.Value != value) _saved.Value = value;
        }

        private static bool UpdateProfile()
        {
            var app = WorldModel.Application;
            if (app == null || _config == null) return false;
            var account = app.GetPlayerAccountRo();
            if (string.IsNullOrEmpty(account.PlayerId) || string.IsNullOrEmpty(account.CurrentCharacterId)) return false;
            string profile = (Diagnostics.TutorialTestProfile.Root ?? "normal") + "\n" + account.PlayerId + "\n" + account.CurrentCharacterId;
            if (_profile != profile)
            {
                Close(); _profile = profile;
                using (var hash = SHA256.Create())
                {
                    string key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(profile))).Replace("-", "");
                    var previous = _config.Bind("Tutorial progress", "Prologue2." + key, "", "Previous guided prologue progress.");
                    _saved = _config.Bind("Tutorial progress", "Prologue3." + key, LessonProgress.MigratePrototype(previous.Value),
                        "Guided exploration/combat progress for this player and character.");
                    TutorialExplanations.SetProfile(_config, key);
                }
                _lesson = LessonProgress.Load(_saved.Value);
                foreach (string tip in _lesson.LegacyTips) TutorialExplanations.Acknowledge(tip);
                Save();
                _npc = EntityHandle.InvalidEntity; _npcName = null; _lastObjective = _objectiveStep = _lastCombatState = null;
                _guardianObjectiveAt = null;
                _dialogueSeen = _openingComplete = _played = _enemyPhase = false;
                _dialogueSeen = _lesson.Step <= Lesson.ApproachNpc && _lesson.Has(1);
                _resumeObjective = _lesson.Practising || _lesson.Done;
            }
            return true;
        }

        private static bool UpdateContext()
        {
            if (!WorldModel.Available) { Close(); return false; }
            if (!UpdateProfile()) return false;
            var app = WorldModel.Application;
            var world = World;
            if (!world.GetWorldBoardDBRo().GetHasEntity(Player) || !world.GetUnitCombatDBRo().GetHasEntity(Player))
            { Close(); return false; }
            _introWorld = WorldGenerationHelper.IsCurrentWorldIntroStage(world.GetWorldGenerationDBRo(), app.AssetLibrary.GetOrLoadGlobalGameData());
            _combat = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(Player).IsValid
                && WorldEngineHelper.GetTurnPhase(world, Player)?.IsCombatActive() == true;
            _playerTurn = _combat && WorldEngineHelper.GetTurnPhase(world, Player) == TurnPhase.PlayerTurn
                && !world.GetUnitCombatDBRo().GetHasEndedTurnState(Player);
            bool dialogue = app.Screens.IsScreenOpenAndVisible(ScreenName.NpcDialogue, out var screen);
            if (_dialogueSeen && !dialogue) _openingComplete = true;
            if (_combat && WorldEngineHelper.GetTurnPhase(world, Player)?.IsEnemyTurn() == true) _enemyPhase = true;
            if (_combat && _lesson.Step == Lesson.EnemyTurn && CurrentTurn() > _lesson.Turn) _enemyPhase = true;
            return true;
        }

        private static int CurrentTurn()
        {
            var zone = World.GetUnitCombatDBRo().GetCombatZoneEntityHandle(Player);
            return World.GetCombatZoneDBRo().TryGetCombatStateRo(zone, out var combat)
                ? combat.GetTurnPhaseStateMachineRo().GetCurrentTurn() : 0;
        }

        private static bool GuardianCombat() => _introWorld && _combat && TutorialHelper.IsTutorialEncounter(2,
            World.GetWorldGenerationDBRo(), World.GetCombatZoneDBRo(), WorldModel.Application.AssetLibrary, out var encounter);

        private static bool StoryRecord(string id) => PlayerRecordQuerySystem.MakeSimpleBoolVariableQuery(Player, id,
            WorldModel.Application.WorldClient.GetWorldEngineRo(), World, WorldModel.Application.AssetLibrary);

        // Resolve IDs and copied labels afresh; never retain pooled Components or scene objects.
        private static List<ScanItem> Targets()
        {
            var items = WorldModel.Collect(out var origin);
            var scripts = World.GetScriptableObjectDBRo();
            _npc = EntityHandle.InvalidEntity;
            _npcName = null;
            foreach (var item in items)
                if (item.Id >= 0 && scripts.TryGetGuid(new EntityHandle(item.Id), out string id) && id == OpeningNpc)
                { _npc = new EntityHandle(item.Id); _npcName = item.Name; break; }
            return items;
        }

        internal static void Tick()
        {
            if (WorldModel.Application?.GetGameFsmRo().GetGameState() == GameState.EndRun)
            {
                Close();
                if (UpdateProfile()) TutorialExplanations.Tick(concepts: false);
                return;
            }
            if (!UpdateContext())
            { Close(); TutorialExplanations.Close(); _resumeObjective = _lesson?.Practising == true; return; }
            string combatState = _combat ? _lesson.Step + ":" + CurrentTurn() + ":"
                + WorldEngineHelper.GetTurnPhase(World, Player) + ":" + _playerTurn : "outside-combat:" + _lesson.Step;
            if (combatState != _lastCombatState)
            { Plugin.Log.LogInfo("[tutorial] " + combatState); _lastCombatState = combatState; }
            QueueReview(NavigationCursor.Aiming);
            if (_lesson.Step >= Lesson.GuardianFight || !_introWorld) CombatTutorials.Observe(World, Player);
            bool secondCombat = GuardianCombat();
            if (secondCombat)
            {
                TutorialExplanations.Queue("areaattacks");
                TutorialExplanations.Queue("hazardaudio");
            }
            bool enemyPhase = WorldEngineHelper.GetTurnPhase(World, Player)?.IsEnemyTurn() == true;
            bool inHub = WorldGenerationHelper.IsCurrentWorldHub(World.GetWorldGenerationDBRo());
            if ((_introWorld || (inHub && _lesson.Step >= Lesson.TalkAfterFight))
                && _lesson.Reconcile(_combat, _playerTurn, enemyPhase || (_lesson.Step == Lesson.EnemyTurn && _enemyPhase),
                World.GetUnitCombatDBRo().GetHasEndedTurnState(Player), _openingComplete, _combat ? CurrentTurn() : -1, secondCombat,
                _introWorld && _lesson.Step >= Lesson.TalkAfterFight && StoryRecord("cIeksK6y"),
                inHub))
            {
                Close(); _played = false; _resumeObjective = false;
                StepChanged();
                if (_lesson.Waiting || _lesson.Done) PublishObjective();
                Save();
            }
            if (TutorialExplanations.Tick(_lesson.Step >= Lesson.GuardianFight || !_introWorld)) return;
            if (!_introWorld) { Close(); return; }
            // Dialogue closure precedes aspect/customization in the prologue. Wait for
            // the native successful customization event, not a transient gameplay gap.
            if (_lesson.Step == Lesson.FindExit && !_lesson.AppearanceConfirmed)
            { Close(); return; }
            var app = WorldModel.Application;
            if (_lesson.Done)
            {
                Close();
                _resumeObjective = false;
                return;
            }
            if (_lesson.Step == Lesson.EnemyTurn)
            { if (_resumeObjective) { PublishObjective(); _resumeObjective = false; } return; }
            bool ready = app.Input.AppHasFocus && !app.Input.IsInSkippableCutscene
                && !app.RunSim.IsMovementInputLocked && app.Movement.IsMovementAllowed
                && !app.GamepadUIContextSystem.Mode.BlocksWorldInputs()
                && !app.Screens.IsAnyScreenBlockingInput(app.Screens)
                && (!_combat || _playerTurn);
            var controller = app.UnityEntities.GetWorldUnitController(Player);
            ready &= controller != null && !controller.CutsceneMode;
            if (!ready) return;
            var manager = UIManager.Instance;
            if (_dialog != null)
            {
                if (manager?.ActiveRoot != _dialog) _covered = true;
                else if (_covered)
                {
                    TutorialDialogContent.Refresh(_dialog, TutorialText.Rows(_lesson.Step.ToString()));
                    _covered = false;
                }
                return;
            }
            if (manager?.ActiveRoot != GameViewScreen.Root || !GameViewScreen.View.HasFocus)
            { Save(); return; }
            var items = Targets();
            Evaluate(items);
            if (_lesson.Practising) PublishObjective();
            _resumeObjective = false;
            if (!_lesson.Practising && !_lesson.Waiting && !_lesson.Done) Open();
            Save();
        }

        private static void Evaluate(List<ScanItem> items)
        {
            int selected = Scanner.SelectedId ?? -1;
            var target = items.Find(i => i.Id == selected);
            var facts = new LessonFacts {
                SelectedNpc = _npc.IsValid && selected == _npc.Handle,
                NearNpc = _npc.IsValid && InteractionTarget.Resolve()?.Id == _npc.Handle,
                OpeningComplete = _openingComplete,
                // The native prologue quest records its second Nib & Bin conversation.
                // Wait for the screen to close even if the record updates before presentation ends.
                FollowupComplete = _lesson.Step == Lesson.TalkAfterFight
                    && !WorldModel.Application.Screens.IsScreenOpenAndVisible(ScreenName.NpcDialogue, out var dialogue)
                    && StoryRecord("tRMKyYVT"),
                FinalConversationComplete = _lesson.Step == Lesson.TalkAfterGuardian
                    && !WorldModel.Application.Screens.IsScreenOpenAndVisible(ScreenName.NpcDialogue, out var finalDialogue)
                    && StoryRecord("3SDx6vSz"),
                SelectedEnemy = target != null && target.In("units.enemies"),
                Aiming = NavigationCursor.Aiming, Played = _played,
                WillSpent = _lesson.Step == Lesson.Will
                    && World.GetUnitResourceDBRo().GetResourceCount(Player, ResourceType.ManaPoints) == 0,
                OrbAvailable = items.Any(i => i.In("items.orbs"))
            };
            if (_lesson.Observe(facts))
            {
                _played = false;
                StepChanged();
                if (_lesson.Waiting || _lesson.Done) PublishObjective();
                Save();
            }
        }

        // Remember which turn these steps began on, to recognize the next player turn after a reload.
        private static void StepChanged()
        {
            switch (_lesson.Step)
            {
                case Lesson.CombatIntro: _enemyPhase = false; break;
                case Lesson.Will: _enemyPhase = false; _lesson.Turn = CurrentTurn(); break;
                case Lesson.EndTurn:
                case Lesson.EnemyTurn:
                case Lesson.CollectOrb: _lesson.Turn = CurrentTurn(); break;
            }
        }

        private static void PublishObjective(string step = null)
        {
            string objectiveStep = step ?? _lesson.Step.ToString();
            float now = UnityEngine.Time.unscaledTime;
            if (objectiveStep == nameof(Lesson.TalkAfterGuardian))
            {
                // The victory record leads its presentation. Let queued victory/XP and
                // level-up banners finish, then leave a short gap before this readout.
                var notifications = WorldModel.Application.Screens.FindScreen(ScreenName.Notification)?.GetVisual()
                    as NotificationScreenVisual;
                if (!_guardianObjectiveAt.HasValue || (notifications != null
                    && (notifications.notifInfosTop.Count > 0 || notifications.isVideoPlayingOrPausedTop
                        // Native bottom-banner updates can clear the top playback flag.
                        || (notifications.canvasGroupTop != null && notifications.canvasGroupTop.gameObject.activeSelf)
                        || notifications.screenBlockersActive || notifications.pauseNotifications)))
                    _guardianObjectiveAt = now + 3f;
                if (now < _guardianObjectiveAt.Value) return;
            }
            else _guardianObjectiveAt = null;
            // Refresh remapped controls without formatting every binding on every frame.
            if (_objectiveStep == objectiveStep && now - _objectiveAt < .5f) return;
            _objectiveStep = objectiveStep; _objectiveAt = now;
            string objective = TutorialText.Objective(objectiveStep);
            if (objective == _lastObjective) return;
            Events.GameEventLog.Instruction(objective);
            _lastObjective = objective;
        }

        private static void Open()
        {
            if ((_lesson.Step == Lesson.FindNpc || _lesson.Step == Lesson.ApproachNpc)
                && !_npc.IsValid) return;
            var manager = UIManager.Instance;
            var owner = manager.ActiveRoot;
            string step = _lesson.Step.ToString();
            var rows = TutorialDialogContent.Create("modtutorial", TutorialText.Rows(step));
            if (rows.Length == 0) return; // Native text is not loaded yet.
            _dialog = Dialog.Make("modtutorial", new Dynamic<string>(() => TutorialText.Title(step)), rows,
                new[] { new Button("modtutorial:continue", Acknowledge) { Label = new Dynamic<string>(() => Loc.T("tutorial.continue")) } });
            _dialog.Layer = Math.Max(80, owner.GetLayer() + 1);
            _dialog.BlockCancel();
            _covered = false;
            manager.Add(_dialog, focusTarget: rows[0]);
        }

        private static void Acknowledge()
        {
            if (_dialog == null || UIManager.Instance?.ActiveRoot != _dialog || !WorldModel.Available) return;
            _lesson.Acknowledge();
            // A step that only waits can be over already; Tick checks before reading its objective.
            if (_lesson.Practising && !_lesson.Waiting) PublishObjective();
            _played = false;
            Close(); Save();
        }

        internal static void Close()
        {
            if (_dialog == null) return;
            var dialog = _dialog; _dialog = null;
            _covered = false;
            dialog.RemoveFromParent(destroy: true);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.NpcDialogueScreen), "HandleEventOpenNpcDialogueScreen")]
        private static void Conversation(EventOpenNpcDialogueScreen ev) => Guard(() =>
        {
            if (!WorldModel.Available || _lesson == null) return;
            if (World.GetScriptableObjectDBRo().TryGetGuid(ev.InteractableHandle, out string guid) && guid == OpeningNpc)
            { _dialogueSeen = true; if (_lesson.Step <= Lesson.ApproachNpc) { _lesson.Mark(1); Save(); } }
        });

        [HarmonyPostfix, HarmonyPatch(typeof(CharacterCustomizationScreen), "HandleEventOnCharacterCustomizationSet")]
        private static void AppearanceConfirmed(EventOnCharacterCustomizationSet ev) => Guard(() =>
        {
            if (!UpdateContext() || ev.WorldStateChange.PlayerEntityHandle != Player) return;
            _lesson.ConfirmAppearance();
            Save();
        });

        [HarmonyPostfix, HarmonyPatch(typeof(TutorialSystem), "HandleEventOnUnitPlayedAbility")]
        private static void Played(EventOnUnitPlayedAbility ev) => Guard(() =>
        {
            if (!WorldModel.Available || ev.WorldStateChange.UnitEntityHandle != Player
                || ev.WorldStateChange.WasPlayedFromActionNode) return;
            UpdateContext();
            _played = true;
        });

        private static void QueueReview(bool aiming)
        {
            if (_lesson.ShouldOfferReview(aiming, _combat ? CurrentTurn() : 0))
                TutorialExplanations.Queue("reviewbuffers");
        }

        [HarmonyPostfix, HarmonyPatch(typeof(TutorialSystem), "HandleEventAbilityActivate")]
        private static void AimingStarted() => Guard(() =>
        {
            if (UpdateContext()) QueueReview(true);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(TutorialSystem), "HandleEventOnUnitDamaged")]
        private static void GroundHazard(EventOnUnitDamaged ev) => Guard(() =>
        {
            if (WorldModel.Available && ev.WorldStateChange.TargetUnitHandle == Player
                && World.GetScriptableObjectDBRo().TryGetGuid(ev.WorldStateChange.SourceEntityHandle, out string guid)
                && WorldModel.Application.AssetLibrary.TryGetData<Data.UnitData>(guid, out var unit) && Combat.ThreatZones.IsGround(unit))
                TutorialExplanations.Queue("groundhazards");
        });

        [HarmonyPostfix, HarmonyPatch(typeof(TutorialSystem), "HandleEventOnUnitRolledCritForAbility")]
        private static void Crit(EventOnUnitRolledCritForAbility ev) => Guard(() =>
        { if (WorldModel.Available && ev.WorldStateChange.UnitHandle == Player) TutorialExplanations.Queue("crit"); });

        [HarmonyPostfix, HarmonyPatch(typeof(TutorialSystem), "HandleEventOnPickUpLootCompleted")]
        private static void Fish(EventOnPickUpLootCompleted ev) => Guard(() =>
        {
            if (!WorldModel.Available || !ev.PredictionFlowType.IsRealAny() || ev.WorldStateChange.PlayerEntHandle != Player) return;
            var assets = WorldModel.Application.AssetLibrary;
            if (assets.TryGetData<Data.LootListData>("BhXuVmxK", out var fish)
                && LootHelper.DoesLootListContainLoot(fish, ev.WorldStateChange.ItemDataId)) TutorialExplanations.Queue("fish");
            if (assets.TryGetData<Data.EquipmentData>(ev.WorldStateChange.ItemDataId, out var item, false)
                && item.EquipmentType == EquipmentType.Accessory) TutorialExplanations.Queue("vestiges");
        });

        [HarmonyPostfix, HarmonyPatch(typeof(TutorialSystem), "HandleEventOnItemDrafted")]
        private static void Vestige(EventOnItemDrafted ev) => Guard(() =>
        {
            if (WorldModel.Available && ev.WorldStateChange.PlayerUnitHandle == Player
                && ev.WorldStateChange.ItemData is Data.EquipmentData item && item.EquipmentType == EquipmentType.Accessory)
                TutorialExplanations.Queue("vestiges");
        });

        [HarmonyPostfix, HarmonyPatch(typeof(TutorialSystem), "HandleEventDraftPassiveUpgrade")]
        private static void StatDrafted(EventDraftPassiveUpgrade ev) => Guard(() =>
        { if (WorldModel.Available && ev.SourceEntityHandle == Player && VestigesTaught()) TutorialExplanations.Queue("stats"); });

        [HarmonyPostfix, HarmonyPatch(typeof(TutorialSystem), "HandleEventOnUnitStatModified")]
        private static void StatModified(EventOnUnitStatModified ev) => Guard(() =>
        {
            var change = ev.WorldStateChange;
            if (WorldModel.Available && change.UnitEntityHandle == Player
                && change.StatChangeContext == GameplayChangeContext.EquippedItem && change.NewValue > change.OldValue
                && TutorialExplanations.Needs("stats")
                && WorldModel.Application.AssetLibrary.TryGetData<Data.StatData>(change.StatDataGuid, out var stat) && stat.IsPrimaryStat()
                && !WorldGenerationHelper.IsCurrentWorldHub(World.GetWorldGenerationDBRo()) && VestigesTaught())
                TutorialExplanations.Queue("stats");
        });

        // The game explains stats only after vestiges. Its own record is never set while native
        // tutorials are suppressed, so our acknowledgement counts too.
        private static bool VestigesTaught() => TutorialExplanations.Seen("vestiges") || StoryRecord("2cGFcrtV");

        [HarmonyPostfix, HarmonyPatch(typeof(TutorialSystem), "HandleEventLoadingFadeOutComplete")]
        private static void Multiplayer(TutorialSystem __instance, EventLoadingFadeOutComplete ev) => Guard(() =>
        {
            if (WorldModel.Available && ev.Tags.HasFlag(LoadingScreen.Tags.GameStateTransition)
                && TutorialExplanations.Needs("multiplayer")
                && WorldGenerationHelper.IsCurrentWorldHub(World.GetWorldGenerationDBRo())
                && PlayerRecordQuerySystem.GetPlayerRecordVariableValue(Player, "19qMMUtK", WorldModel.Application.WorldClient.GetWorldEngineRo(),
                    World, WorldModel.Application.AssetLibrary).GetInt() > 0
                && __instance.PartyScreenButtonAnchorAvailable()) TutorialExplanations.Queue("multiplayer");
        });
    }
}
