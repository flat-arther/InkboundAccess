using System.Collections.Generic;
using System.Linq;
using ShinyShoe.Ares.Networking;
using InkboundAccess.Exploration;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Tutorials;
using InkboundAccess.UI;

namespace InkboundAccess.Screens
{
    // One source of text for guided dialogs, popups and Help. Concepts use the game's
    // own tutorial text when it makes sense without seeing the screen or using a mouse. Mod rows cover
    // the rest, with current controls. A tutorial can have either part or both.
    internal static class TutorialText
    {
        private const string Prefix = "TutorialStateMachineData_";
        private const string Combat = "-8b19e0c90c2d142438485a21defaf631";

        private sealed class Native
        {
            internal string Title, Text;
            internal bool UiTitle;
            // The last paragraph of these gives mouse instructions in every language.
            internal bool DropLast;
        }

        private static readonly Dictionary<string, Native> NativeText = new Dictionary<string, Native>
        {
            ["CombatIntro"] = new Native { Title = "wKkxRsR7" + Combat, Text = "MkbDmVl9" + Combat },
            ["Movement"] = new Native { Title = "6DrJsFcR" + Combat },
            ["Equipment"] = new Native { Title = "xhMjw4B3" + Combat },
            // The game reuses the previous title here, so the mod supplies a distinct one.
            ["Will"] = new Native { Text = "RmWI2bSq" + Combat },
            ["EndTurn"] = new Native { Title = "j7H7m40N" + Combat },
            ["WatchHealth"] = new Native { Title = "rKmz6ewn" + Combat, Text = "zgpO6nTn" + Combat },
            ["CollectOrb"] = new Native { Title = "0A6UwuJR" + Combat },
            ["FinishCombat"] = new Native { Title = "bArr0ute" + Combat, Text = "KuIfOmRl" + Combat },
            ["crit"] = new Native { Title = "qTn0z6Ru-0a9537a30fb436e42be0fa0e29f24c61" },
            ["fish"] = new Native { Title = "mLGulyIb-693fce06fe107c040bed7caca5a197c4" },
            ["vestiges"] = new Native { Title = "uB8eqWFz-801d06349729b8f4da57d5e3059b7507",
                Text = "X2nhr3pF-801d06349729b8f4da57d5e3059b7507", DropLast = true },
            ["stats"] = new Native { Title = "glrdDp8w-505da73d2cb5daa47ba08ab099c30aa9",
                Text = "tPmV1RA4-505da73d2cb5daa47ba08ab099c30aa9", DropLast = true },
            ["multiplayer"] = new Native { Title = "k4MF5CxG-25f880104a853e04d882c741ab7414b4",
                Text = "h2lbVEcP-25f880104a853e04d882c741ab7414b4", DropLast = true },
            ["progression"] = new Native { Title = "UI_Logbook_SeasonTab", UiTitle = true },
            ["victoryboard"] = new Native { Title = "UI_Logbook_VictoryBoardTab", UiTitle = true },
        };

        // How many lines come before the sonar sounds, so they follow the text about scanning.
        private static readonly Dictionary<string, int> SonarPosition = new Dictionary<string, int>
        {
            [nameof(Lesson.FindNpc)] = 2, [nameof(Lesson.FindExit)] = 3, [nameof(Lesson.FindEnemy)] = 1, [nameof(Lesson.CollectOrb)] = 2,
        };

        internal static string Binding(string id) => UIManager.ChordText(
            ModInput.GetActionBinding(id) ?? ModInput.GetActionBinding(id, 1));

        internal static string Title(string id) => NativeText.TryGetValue(id, out var native) && native.Title != null
            ? Or(native.UiTitle ? GameText.UI(native.Title) : Game("title", native.Title), "tutorial.fallback." + id)
            : Loc.T("tutorial.title." + id);

        // Help can open before the game has loaded its own text.
        private static string Or(string text, string fallback) => string.IsNullOrEmpty(text) ? Loc.T(fallback) : text;

        internal static List<TutorialRow> Rows(string id)
        {
            string concept = null;
            if (NativeText.TryGetValue(id, out var native) && native.Text != null)
            {
                var paragraphs = TutorialDialogContent.Lines(Game("description", native.Text));
                int count = native.DropLast && paragraphs.Length > 1 ? paragraphs.Length - 1 : paragraphs.Length;
                concept = string.Join("\n", paragraphs.Take(count));
            }
            var rows = new List<TutorialRow>();
            if (concept != null) rows.AddRange(TutorialRow.Text(concept));
            string key = "tutorial.text." + id;
            if (id == "hazardaudio") rows.AddRange(HazardAudioSystem.TutorialRows());
            else if (id == TutorialCatalog.Welcome && Loc.Has(key)) rows.AddRange(TutorialRow.Text(Loc.T(key)));
            else if (Loc.Has(key)) rows.AddRange(TutorialRow.Text(Loc.T(key, Arguments())));
            if (id == nameof(Lesson.Walk))
            {
                rows.AddRange(TutorialRow.Text(Loc.T("tutorial.walltones", Arguments())));
                rows.Add(WallToneSystem.TutorialSound());
            }
            if (SonarPosition.TryGetValue(id, out int position))
                rows.InsertRange(System.Math.Min(position, rows.Count), SonarSystem.TutorialRows(id));
            return rows;
        }

        /// <summary>The objective under its header, for Events and the tracked quests key.</summary>
        internal static string Objective(string step)
        {
            string objective = Loc.T("tutorial.objective." + step, Arguments());
            // Finishing the prologue is a result, not something to do.
            return step == nameof(Lesson.Complete) ? objective : Loc.T("tutorial.current_objective", new { objective });
        }

        internal static string EndTurnLocked() => Loc.T("tutorial.end_turn_binding", Arguments());

        private static string Game(string kind, string id)
        {
            if (WorldModel.Application != null) GameText.Localization = WorldModel.Application.GetLocalizationRo();
            return GameText.Key(Prefix + kind + "-" + id);
        }

        internal static object Arguments() => new
        {
            npc = ModTutorialScreen.NpcName ?? Loc.T("tutorial.opening_npc"),
            beginCombat = Or(GameText.Key("InteractableData_interactableName-DgcyuPnQ-571141a4b11559245b9556096b6ef6bf"), "tutorial.fallback.beginCombat"),
            guardian = Or(GameText.Key("UnitData_unitName-fTyd4nyn-eaec4982ce3b0f44cbb503a67c5154be"), "tutorial.fallback.guardian"),
            hub = Or(GameText.Key("Stage_stageName-hT44YBMe-1702929278d56e64fbc6f912bb51baea"), "tutorial.fallback.hub"),
            north = Binding("MoveNorth"), south = Binding("MoveSouth"), west = Binding("MoveWest"), east = Binding("MoveEast"),
            cursorNorth = Binding("CursorNorth"), cursorSouth = Binding("CursorSouth"),
            cursorWest = Binding("CursorWest"), cursorEast = Binding("CursorEast"),
            fineNorth = Binding("CursorNorthFine"), fineSouth = Binding("CursorSouthFine"),
            fineWest = Binding("CursorWestFine"), fineEast = Binding("CursorEastFine"),
            beacon = Binding("ScannerBeacon"), toggleTracking = Binding("ScannerToggleTracking"),
            loopEnemies = Binding("ScannerLoopEnemies"), loopAllies = Binding("ScannerLoopAllies"),
            loopLoot = Binding("ScannerLoopLoot"), loopCharacters = Binding("ScannerLoopCharacters"),
            loopTravel = Binding("ScannerLoopTravel"), loopQuests = Binding("ScannerLoopQuestObjectives"),
            next = Binding("ScannerNextItem"), previous = Binding("ScannerPreviousItem"),
            categoryNext = Binding("ScannerNextCategory"), categoryPrevious = Binding("ScannerPreviousCategory"),
            subsetNext = Binding("ScannerNextSubcategory"), subsetPrevious = Binding("ScannerPreviousSubcategory"),
            enemiesNext = Binding("ScannerReviewNextEnemies"),
            playersNext = Binding("ScannerReviewNextPlayers"), combatNext = Binding("ScannerReviewNextCombat"),
            charactersNext = Binding("ScannerReviewNextCharacters"), itemsNext = Binding("ScannerReviewNextItems"),
            travelNext = Binding("ScannerReviewNextTravel"),
            playersPrevious = Binding("ScannerReviewPreviousPlayers"), enemiesPrevious = Binding("ScannerReviewPreviousEnemies"),
            charactersPrevious = Binding("ScannerReviewPreviousCharacters"), itemsPrevious = Binding("ScannerReviewPreviousItems"),
            travelPrevious = Binding("ScannerReviewPreviousTravel"), combatPrevious = Binding("ScannerReviewPreviousCombat"),
            home = Binding("ScannerMoveToTarget"), targetPosition = Binding("ScannerTargetPosition"),
            travel = Binding("CursorMove"), reset = Binding("CursorReset"),
            cursorPosition = Binding("CursorReadPosition"), listener = Binding("ListenerToggle"),
            confirm = Binding("WorldConfirm"), castHere = Binding("CastFromHere"), cancel = Binding("WorldCancel"), end = Binding("WorldEndTurn"),
            modeToggle = Binding("CursorToggle"), fineToggle = Binding("CursorToggleFine"),
            rotateLeft = Binding("CursorRotateLeft"), rotateRight = Binding("CursorRotateRight"),
            rotateLeftFine = Binding("CursorRotateLeftFine"), rotateRightFine = Binding("CursorRotateRightFine"),
            readBinding = Binding("ReadBinding1"), readLastBinding = Binding("ReadBinding5"),
            readConsumable = Binding("ReadConsumable1"), readSecondConsumable = Binding("ReadConsumable2"),
            binding = Binding("AimAbility1"), lastBinding = Binding("AimAbility5"),
            consumable = Binding("UseConsumable1"), secondConsumable = Binding("UseConsumable2"),
            preview = Binding("BindingReadPreview"), previewDetails = Binding("BindingReadDetailedPreview"),
            zones = Binding("CursorReadZones"),
            zonesDetailed = Binding("CursorReadZonesDetailed"),
            incoming = Binding("IncomingSummary"), details = Binding("IncomingDetails"),
            movement = Binding("ReadMovement"), anchor = Binding("ReadMovementAnchor"), back = Binding("ReturnMovementAnchor"),
            will = Binding("ReadWill"), health = Binding("ReadHealth"), effects = Binding("ReadEffects"),
            turn = Binding("ReadTurn"), stats = Binding("OpenPlayerStats"),
            quests = Binding("ReadTrackedQuests"),
            hazardToggle = Binding("HazardAudioToggle"), wallToggle = Binding("WallTonesToggle"),
            chat = Binding("OpenChat"), partyChat = Binding("OpenPartyChat"),
            localChannel = Or(ChatScreen.ChannelName(WebSocketMessage.ChatMode.Local), "tutorial.fallback.localChannel"),
            partyChannel = Or(ChatScreen.ChannelName(WebSocketMessage.ChatMode.Party), "tutorial.fallback.partyChannel"),
            gameView = GameViewScreen.View?.Label.Get(),
            party = Label("party"), equipment = Label("equipment"), menu = Label("hudmenu"),
            pingItem = Binding("PingEquipment"), pingCharacter = Binding("PingCharacter"),
            pingCursor = Binding("PingCursor"), pingScanner = Binding("PingScanner"),
            bindings = Label("equipment:bindings"), consumables = Label("equipment:consumables"),
            vestiges = Label("equipment:vestiges"),
            invite = PartyHud.InviteLabel
        };

        private static string Label(string id) => GameViewScreen.Root?.Find(w => w.Id == id)?.Label.Get();
    }
}
