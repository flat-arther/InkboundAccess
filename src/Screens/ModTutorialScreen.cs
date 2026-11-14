using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Configuration;
using FixedPointy;
using HarmonyLib;
using InkboundAccess.Combat;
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
        private static Widget _owner;
        private static UIManager.FocusCapture _focus;
        private static EntityHandle _npc = EntityHandle.InvalidEntity;
        private static string _npcName;
        private static int _enemy = -1;
        private static bool _introWorld, _combat, _playerTurn, _dialogueSeen, _openingComplete;
        private static bool _played, _enemyPhase;
        private static bool _resumeObjective;
        private static WorldState.IReadonly World => WorldModel.Application.WorldClient.GetWorldStateRo();
        private static EntityHandle Player => WorldModel.Application.GetNetworkRo().LocalEntityHandleInWorld;

        internal static void Initialize(ConfigFile config)
        {
            _config = config;
            ModInput.GameActionPerformed += ActionPerformed;
            MovementAnchor.ReturnRequested += AnchorReturnRequested;
        }

        internal static void Shutdown()
        {
            ModInput.GameActionPerformed -= ActionPerformed;
            MovementAnchor.ReturnRequested -= AnchorReturnRequested;
            Close();
        }

        private static void ActionPerformed(string id) => Guard(() =>
        {
            if (id != "ReadMovement" || !UpdateContext() || !_introWorld || !_playerTurn
                || UIManager.Instance?.ActiveRoot != GameViewScreen.Root || !GameViewScreen.View.HasFocus) return;
            if (_lesson.Action(id)) { _resumeObjective = false; _played = false; Save(); }
        });

        private static void AnchorReturnRequested() => Guard(() =>
        {
            if (!UpdateContext() || !_introWorld || !_playerTurn) return;
            _lesson.RequestAnchorReturn();
            Save();
        });

        internal static bool BlockCommit(bool endingTurn = false)
        {
            if (_config == null || !UpdateContext() || !_introWorld || !_playerTurn
                || !TutorialHelper.IsTutorialEncounter(1, World.GetWorldGenerationDBRo(), World.GetCombatZoneDBRo(),
                    WorldModel.Application.AssetLibrary, out var firstEncounter)) return false;
            if (_lesson.CommitLocked)
            {
                NavigationCursor.Announce(Loc.T(_lesson.Step == Lesson.ReturnAnchor
                    ? "tutorial.commit_return" : "tutorial.commit_read", new
                    { movement = Binding("ReadMovement"), back = Binding("ReturnMovementAnchor") }));
                return true;
            }
            // _played is set by the confirmed local binding-play event, even before Tick
            // has advanced the lesson. Selecting, aiming or confirming a warning cannot unlock it.
            if (endingTurn && _lesson.EndTurnLocked && !_played)
            {
                NavigationCursor.Announce(Loc.T("tutorial.end_turn_binding", new
                    { binding = Binding("AimAbility1"), confirm = Binding("WorldConfirm") }));
                return true;
            }
            return false;
        }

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
                    _saved = _config.Bind("Tutorial progress", "Prologue3." + key, LessonProgress.Migrate(previous.Value).Save(),
                        "Guided exploration/combat progress for this player and character.");
                    TutorialExplanations.SetProfile(_config, key);
                }
                _lesson = LessonProgress.Load(_saved.Value);
                if (_lesson.LegacyReviewAcknowledged) TutorialExplanations.AcknowledgeScreen("reviewbuffers");
                Save();
                _npc = EntityHandle.InvalidEntity; _enemy = -1; _lastObjective = _objectiveStep = _lastCombatState = null;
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
            QueueAimingExplanations(NavigationCursor.Aiming);
            RoomTutorials.Observe(World, Player);
            if (_lesson.Step >= Lesson.GuardianFight || !_introWorld) CombatTutorials.Observe(World, Player);
            bool secondCombat = GuardianCombat();
            if (secondCombat) TutorialExplanations.Queue("attackareas");
            bool enemyPhase = WorldEngineHelper.GetTurnPhase(World, Player)?.IsEnemyTurn() == true;
            bool inHub = WorldGenerationHelper.IsCurrentWorldHub(World.GetWorldGenerationDBRo());
            if ((_introWorld || (inHub && _lesson.Step >= Lesson.Rewards))
                && _lesson.Reconcile(_combat, _playerTurn, enemyPhase || (_lesson.Step == Lesson.EnemyTurn && _enemyPhase),
                World.GetUnitCombatDBRo().GetHasEndedTurnState(Player), _openingComplete, _combat ? CurrentTurn() : -1, secondCombat,
                _introWorld && _lesson.Step >= Lesson.Rewards && StoryRecord("cIeksK6y"),
                inHub))
            {
                Close(); _played = false; _resumeObjective = false;
                if (_lesson.Step == Lesson.CombatMovement) _enemyPhase = false;
                if (_lesson.Step == Lesson.EnemyTurn) _lesson.Turn = CurrentTurn();
                if (_lesson.Waiting || _lesson.Done) PublishObjective();
                Save();
            }
            bool rewardsPending = !_combat && (_lesson.Step == Lesson.FinishCombat || _lesson.Step == Lesson.Rewards);
            if (!rewardsPending && TutorialExplanations.Tick(_lesson.Step >= Lesson.GuardianFight || !_introWorld || secondCombat,
                secondCombat && NavigationCursor.Aiming ? "bindingtargets" : "reviewbuffers")) return;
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
                    TutorialDialogContent.Refresh(_dialog, Body());
                    _covered = false;
                }
                return;
            }
            if (manager?.ActiveRoot != GameViewScreen.Root || !GameViewScreen.View.HasFocus)
            { Save(); return; }
            var items = Targets();
            if (_resumeObjective || _lesson.Practising) { PublishObjective(); _resumeObjective = false; }
            Evaluate(items);
            if (!_lesson.Practising && !_lesson.Waiting && !_lesson.Done) Open();
            Save();
        }

        private static void Evaluate(List<ScanItem> items)
        {
            var position = World.GetWorldBoardDBRo().GetEntityPosition(Player);
            int selected = Scanner.SelectedId ?? -1;
            var target = items.Find(i => i.Id == selected);
            bool selectedEnemy = target != null && target.In("units.enemies");
            if (selectedEnemy) _enemy = selected;
            bool validPreview = NavigationCursor.Aiming && BindingPreview.Ready && _enemy >= 0
                && BindingPreview.HoverPreview(_enemy, false) != null;
            var facts = new LessonFacts {
                SelectedNpc = _npc.IsValid && selected == _npc.Handle,
                AtAnchor = position == World.GetUnitCombatDBRo().GetLastWorldPositionInCombat(Player),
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
                SelectedEnemy = selectedEnemy,
                Aiming = NavigationCursor.Aiming, ValidPreview = validPreview, Played = _played,
                OrbAvailable = items.Any(i => i.In("items.orbs"))
            };
            if (_lesson.Observe(facts))
            {
                _played = false;
                if (_lesson.Step == Lesson.EndTurn) { _enemyPhase = false; _lesson.Turn = CurrentTurn(); }
                if (_lesson.Waiting || _lesson.Done) PublishObjective();
                Save();
            }
        }
        private static string Binding(string id) => ModSettingsScreen.ChordText(
            ModInput.GetActionBinding(id) ?? ModInput.GetActionBinding(id, 1));

        private static string Body(string kind = "lesson", string step = null)
        {
            string mode = Loc.T("tutorial.aim_" + (NavigationCursor.PolarMode ? "polar" : "grid"), new
            {
                left = Binding("CursorWest"), right = Binding("CursorEast"),
                up = Binding("CursorNorth"), down = Binding("CursorSouth")
            });
            return Loc.T("tutorial." + kind + "." + (step ?? _lesson.Step.ToString()), new
            {
                north = Binding("MoveNorth"), south = Binding("MoveSouth"), west = Binding("MoveWest"), east = Binding("MoveEast"),
                next = Binding("ScannerNextItem"), previous = Binding("ScannerPreviousItem"),
                travelNext = Binding("ScannerReviewNextTravel"),
                travelPrevious = Binding("ScannerReviewPreviousTravel"),
                charactersNext = Binding("ScannerReviewNextCharacters"), charactersPrevious = Binding("ScannerReviewPreviousCharacters"),
                enemiesNext = Binding("ScannerReviewNextEnemies"), enemiesPrevious = Binding("ScannerReviewPreviousEnemies"),
                itemsNext = Binding("ScannerReviewNextItems"), itemsPrevious = Binding("ScannerReviewPreviousItems"),
                exits = Loc.T("scanner.category.travel"),
                beginCombat = GameText.Key("InteractableData_interactableName-DgcyuPnQ-571141a4b11559245b9556096b6ef6bf"),
                guardian = GameText.Key("UnitData_unitName-fTyd4nyn-eaec4982ce3b0f44cbb503a67c5154be"),
                hub = GameText.Key("Stage_stageName-hT44YBMe-1702929278d56e64fbc6f912bb51baea"),
                categoryNext = Binding("ScannerNextCategory"), categoryPrevious = Binding("ScannerPreviousCategory"),
                subsetNext = Binding("ScannerNextSubcategory"), subsetPrevious = Binding("ScannerPreviousSubcategory"),
                home = Binding("ScannerMoveToTarget"), travel = Binding("CursorMove"), interact = Binding("WorldConfirm"),
                modeToggle = Binding("CursorModeToggle"),
                reset = Binding("CursorReset"), cursor = Binding("CursorReadPosition"), zones = Binding("CursorReadZones"),
                targetPosition = Binding("ScannerTargetPosition"),
                cursorNorth = Binding("CursorNorth"), cursorSouth = Binding("CursorSouth"),
                cursorWest = Binding("CursorWest"), cursorEast = Binding("CursorEast"),
                movement = Binding("ReadMovement"), will = Binding("ReadWill"),
                health = Binding("ReadHealth"), turn = Binding("ReadTurn"), anchor = Binding("ReadMovementAnchor"),
                back = Binding("ReturnMovementAnchor"), incoming = Binding("IncomingSummary"), details = Binding("IncomingDetails"),
                binding = Binding("AimAbility1"), preview = Binding("BindingReadPreview"), cancel = Binding("WorldCancel"),
                end = Binding("WorldEndTurn"), npc = _npcName ?? Loc.T("tutorial.opening_npc"), mode,
                units = Loc.T("scanner.category.units"), enemies = Loc.T("scanner.category.units.enemies"),
                characters = Loc.T("scanner.category.units.characters"), everything = Loc.T("scanner.everything"),
                items = Loc.T("scanner.category.items"), orbs = Loc.T("scanner.category.items.orbs"),
                healing = Loc.T("scanner.category.items.healing"),
                gameView = GameViewScreen.View.Label.Get(),
                equipment = GameViewScreen.Root.Find(w => w.Id == "equipment")?.Label.Get(),
                party = GameViewScreen.Root.Find(w => w.Id == "party")?.Label.Get(),
                menu = GameViewScreen.Root.Find(w => w.Id == "hudmenu")?.Label.Get(),
                bindings = GameViewScreen.Root.Find(w => w.Id == "equipment:bindings")?.Label.Get()
            });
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
            string objective = Body("objective", objectiveStep);
            if (objective == _lastObjective) return;
            Events.GameEventLog.Instruction(objective);
            _lastObjective = objective;
        }

        private static void Open()
        {
            if ((_lesson.Step == Lesson.FindNpc || _lesson.Step == Lesson.ApproachNpc)
                && !_npc.IsValid) return;
            var manager = UIManager.Instance;
            _owner = manager.ActiveRoot; _focus = manager.CaptureFocus(_owner);
            var rows = TutorialDialogContent.Create("modtutorial", Body());
            _dialog = Dialog.Make("modtutorial", new Dynamic<string>(() => _lesson.Step == Lesson.Walk
                ? GameViewScreen.View.Label.Get() : _lesson.Step == Lesson.Equipment
                ? GameViewScreen.Root.Find(w => w.Id == "equipment")?.Label.Get()
                : Loc.T("tutorial.heading." + _lesson.Step)), rows,
                new[] { new Button("modtutorial:continue", Acknowledge) { Label = new Dynamic<string>(() => Loc.T("tutorial.continue")) } });
            _dialog.Layer = Math.Max(80, _owner.GetLayer() + 1);
            _dialog.OnCancel.Subscribe(e => { if (e.When == EventWhen.Before) e.Prevent(); });
            _covered = false;
            manager.Add(_dialog, focusTarget: rows[0]);
        }

        private static void Acknowledge()
        {
            if (_dialog == null || UIManager.Instance?.ActiveRoot != _dialog || !WorldModel.Available) return;
            if (_lesson.Step == Lesson.Equipment) TutorialExplanations.AcknowledgeScreen("screen.equipment");
            var position = World.GetWorldBoardDBRo().GetEntityPosition(Player);
            _lesson.Acknowledge(position.X.ToFloat(), position.Y.ToFloat());
            if (_lesson.Practising || _lesson.Done) PublishObjective();
            _played = false;
            Close(); Save();
        }

        internal static void Close()
        {
            if (_dialog == null) return;
            var dialog = _dialog; _dialog = null;
            _covered = false;
            var manager = UIManager.Instance;
            bool restore = manager?.ActiveRoot == dialog;
            dialog.RemoveFromParent(destroy: true);
            if (restore && _owner?.Manager == manager && manager?.ActiveRoot == _owner)
                manager.RestoreFocus(_owner, _focus, announce: false);
            _owner = null; _focus = null;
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
            bool context = UpdateContext();
            _played = true;
            if (context && (GuardianCombat() || _lesson.Step >= Lesson.GuardianFight)
                && ev.WorldStateChange.AbilityData.CooldownTurnCount > 0) TutorialExplanations.Queue("cooldowns");
        });

        private static void QueueAimingExplanations(bool aiming)
        {
            if (aiming && GuardianCombat()) TutorialExplanations.Queue("bindingtargets");
            if (_lesson.ShouldOfferReview(aiming, _combat ? CurrentTurn() : 0))
                TutorialExplanations.Queue("reviewbuffers");
        }

        [HarmonyPostfix, HarmonyPatch(typeof(TutorialSystem), "HandleEventAbilityActivate")]
        private static void AimingStarted() => Guard(() =>
        {
            if (UpdateContext()) QueueAimingExplanations(true);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(TutorialSystem), "HandleEventOnUnitDamaged")]
        private static void Blight(EventOnUnitDamaged ev) => Guard(() =>
        {
            if (WorldModel.Available && ev.WorldStateChange.TargetUnitHandle == Player
                && World.GetScriptableObjectDBRo().TryGetGuid(ev.WorldStateChange.SourceEntityHandle, out string guid)
                && WorldModel.Application.AssetLibrary.TryGetData<Data.UnitData>(guid, out var unit) && unit.IsGroundGunk)
                TutorialExplanations.Queue(unit.IsCombatZoneBlight ? "creepingblight" : "groundeffects");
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

        [HarmonyPostfix, HarmonyPatch(typeof(TutorialSystem), "HandleEventLoadingFadeOutComplete")]
        private static void Multiplayer(EventLoadingFadeOutComplete ev) => Guard(() =>
        {
            if (WorldModel.Available && WorldGenerationHelper.IsCurrentWorldHub(World.GetWorldGenerationDBRo())
                && PlayerRecordQuerySystem.GetPlayerRecordVariableValue(Player, "19qMMUtK", WorldModel.Application.WorldClient.GetWorldEngineRo(),
                    World, WorldModel.Application.AssetLibrary).GetInt() > 0) TutorialExplanations.Queue("multiplayer");
        });
    }
}
