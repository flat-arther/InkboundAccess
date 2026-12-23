using System;
using System.Collections.Generic;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using Button = InkboundAccess.UI.Widgets.Button;
using Key = UnityEngine.InputSystem.Key;

namespace InkboundAccess.Screens
{
    /// <summary>
    /// The title screen. A panel holds the menu list (Play, Settings, Discord, Credits, Quit), the online/offline
    /// mode button, the DLC store button and the version text. Play may open the Resume Run panel (a dialog
    /// describing the saved run, with Resume and Abandon) or, for a new player, the character name dialog.
    /// </summary>
    [HarmonyPatch]
    public static class MainMenuScreen
    {
        public const float PanelLayer = 50;

        private static MainMenuScreenVisual _visual;
        private static Panel _root;
        private static Dialog _resume, _name;
        private static EditBox _nameBox;
        private static ResumeRunInfo.RunDescription _run;

        internal static bool CanReload => UIManager.Instance?.ActiveRoot == _root && _root != null && Usable(_visual)
            && !_visual.resumeRunUI.gameObject.activeSelf;

        internal static void RestoreAfterReload(MainMenuScreenVisual visual) => Build(visual);

        internal static void ShowPendingUpdate()
        {
            if (_visual != null) UpdateScreen.ShowWhenReady(_visual, _root);
        }

        private static void Build(MainMenuScreenVisual visual)
        {
            var manager = UIManager.Instance;
            if (manager == null) return;
            Teardown();
            _visual = visual;

            var menu = new ListWidget("mainmenu:menu");
            menu.Add(Item("play", visual.playButton, Play));
            menu.Add(Item("settings", visual.settingsButton));
            menu.Add(Item("discord", visual.discordButton));
            menu.Add(Item("credits", visual.creditsButton));
            menu.Add(Item("quit", visual.quitButton));

            _root = new Panel("mainmenu")
            {
                Label = new Dynamic<string>(() => Diagnostics.TutorialTestProfile.Active
                    ? Loc.T("tutorial.test_menu") : GameText.UI("UI_Pause_MainMenu")),
                Hidden = new Dynamic<bool>(() => !Usable(visual)),
            };
            _root.Add(menu);
            _root.Add(new Button("mainmenu:online", () => Run(() => GameButtons.Click(visual.onlineModeButton)))
            {
                Label = new Dynamic<string>(() => GameText.Of(visual.onlineModeLocEvent)),
            }.Mirror(visual.onlineModeButton));
            _root.Add(new Button("mainmenu:dlc", () => Run(() => GameButtons.Click(visual.dlcUpsellButton)))
            {
                Label = new Dynamic<string>(() => { string label = GameText.Label(visual.dlcUpsellButton);
                    return label.Length > 0 ? label : GameText.UI("UI_MainMenu_DLCUpsell"); }),
            }.Mirror(visual.dlcUpsellButton));
            _root.Add(new StaticText("mainmenu:version") { Label = new Dynamic<string>(() => GameText.Of(visual.versionLocEvent)) });
            ThanksScreen.TrackStartupDialogs(visual, _root);
            manager.Add(_root);
            Sync();
        }

        private static Button Item(string id, GameUIButton button, Action activate = null) =>
            new Button("mainmenu:" + id, () => Run(activate ?? (() => GameButtons.Click(button))))
            {
                Label = new Dynamic<string>(() => Fallback(GameText.Label(button), "main_menu." + id)),
            }.Mirror(button);

        /// <summary>Runs a deferred activation only while the menu it was built for is still up.</summary>
        private static void Run(Action action)
        {
            if (_visual == null) return;
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[MainMenuScreen] {e}"); }
        }

        private static void Play()
        {
            if (Diagnostics.TutorialTestProfile.Active && !Diagnostics.TutorialTestProfile.Ready)
            { ScreenReader.Say(Loc.T("tutorial.test_failed")); return; }
            // With the name field showing and empty, the game ignores Play; ask for the name instead, as a
            // sighted player would click into the field.
            if (_visual.inputHolder.activeSelf && _visual.inputFieldContainer.Text.Trim() == "")
            {
                ShowNameDialog();
                return;
            }
            GameButtons.Click(_visual.playButton);
        }

        private static void Teardown()
        {
            // Remove the underlying menu before its dialogs so focus cannot return to Play.
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            CloseResume();
            CloseNameDialog();
            _root = null;
            _visual = null;
        }

        /// <summary>
        /// Shown and taking input. The game makes a screen non-interactable while one above it blocks it, such
        /// as the loading screen fading out; the screen ignores input meanwhile, so the mod's widgets step aside.
        /// </summary>
        private static bool Usable(MainMenuScreenVisual visual) => visual != null && visual.IsVisible() && visual.IsInteractable();

        /// <summary>Follows native resume/name operations without polling visibility.</summary>
        internal static void Sync()
        {
            if (_visual == null) return;

            bool resumeOpen = _visual.IsVisible() && _visual.resumeRunUI.gameObject.activeSelf;
            if (resumeOpen && _resume == null) ShowResume();
            else if (!resumeOpen && _resume != null) CloseResume();
            if (_name != null && !_visual.inputHolder.activeSelf) CloseNameDialog();
        }

        // Resume Run panel.

        private static void ShowResume()
        {
            var manager = UIManager.Instance;
            var ui = _visual.resumeRunUI;
            var content = new List<Widget>
            {
                Text("resume:class", () => Named("resume.class", ui.characterClassIcon.CharacterClassData?.NameKey)),
                Text("resume:book1", () => Book(1, ui.bookIcon1, ui.mutator1)),
                Text("resume:book2", () => Book(2, ui.bookIcon2, ui.mutator2)),
                Text("resume:boss", () => Named("resume.boss", ui.bossIcon.VillainData?.NameKey)),
                Text("resume:progress", Progress),
            };
            var buttons = new List<Button>
            {
                new Button("resume:resume", () => Run(() => GameButtons.Click(ui.resumeRunButton)))
                {
                    Label = new Dynamic<string>(() => { string label = GameText.Label(ui.resumeRunButton);
                        return label.Length > 0 ? label : GameText.UI("UI_MainMenuScreen_ResumeRunUI_Resume"); }),
                }.Mirror(ui.resumeRunButton),
                new Button("resume:abandon", () => Run(() => GameButtons.Click(ui.abandonRunButton)))
                {
                    Label = new Dynamic<string>(() => { string label = GameText.Label(ui.abandonRunButton);
                        return label.Length > 0 ? label : GameText.UI("UI_MainMenuScreen_ResumeRunUI_Abandon"); }),
                }.Mirror(ui.abandonRunButton),
            };
            _resume = Dialog.Make("resume", new Dynamic<string>(() => GameText.Of(ui.inProgressLabelLocEvent)), content, buttons, 0);
            _resume.SetActionShortcuts(Key.R, Key.A);
            _resume.Layer = PanelLayer;
            _resume.Hidden = new Dynamic<bool>(() => !Usable(_visual));
            _resume.OnCancel.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                e.Prevent();
                // Press the panel's X button; failing that, do what the game's Escape does.
                Run(() =>
                {
                    if (GameButtons.Click(ui.xButton)) return;
                    ui.ToggleNavigation(navigationIsEnabled: false);
                    ui.gameObject.SetActive(false);
                    ui.OnExitedResumeRunUI?.Invoke();
                });
            });
            ScreenLifecycle.Track(_visual, _resume);
            manager.Add(_resume);
        }

        private static void CloseResume()
        {
            if (_resume != null && !_resume.Destroyed) _resume.RemoveFromParent(destroy: true);
            _resume = null;
        }

        private static StaticText Text(string id, Func<string> label) => new StaticText(id)
        {
            Label = new Dynamic<string>(label),
            Hidden = new Dynamic<bool>(() => label() == ""),
        };

        private static string Fallback(string text, string key) => text != "" ? text : Loc.T(key);

        private static string Named(string key, string nameKey)
        {
            var name = GameText.Key(nameKey);
            return name == "" ? "" : Loc.T(key, new { name });
        }

        private static string Book(int index, InventoryItemUI icon, StatusEffectUI mutatorUI)
        {
            var name = GameText.Key(icon.StageBookData?.TargetStage?.NameKey);
            if (name == "") return "";
            var mutator = mutatorUI.gameObject.activeSelf ? mutatorUI.StageMutatorData : null;
            if (mutator == null) return Loc.T("resume.book", new { index, name });
            return Loc.T("resume.book_mutator", new
            {
                index,
                name,
                mutator = GameText.Key(mutator.NameKey),
                description = GameText.Key(mutator.HelperData?.DescriptionKey),
            });
        }

        /// <summary>Where the run stands, following the panel's progress track.</summary>
        private static string Progress()
        {
            var run = _run;
            if (run == null) return "";
            int visited = run.NumStagesVisited;
            int cleared = Math.Max(0, run.NumChunksUnlocked - (run.HasClearedCurrentChunk ? 0 : 1));
            var args = new { cleared, total = run.NumChunksInStage };
            if (visited >= 5) return Loc.T(run.NumChunksUnlocked >= 2 ? "resume.progress_boss" : "resume.progress_book2_done");
            if (visited == 4) return Loc.T("resume.progress_book2", args);
            if (visited == 3) return Loc.T("resume.progress_book1_done");
            if (visited == 2) return Loc.T("resume.progress_book1", args);
            return Loc.T("resume.progress_start");
        }

        // Character name dialog.

        private static void ShowNameDialog()
        {
            var manager = UIManager.Instance;
            if (manager == null || _visual == null) return;
            if (_name != null)
            {
                _nameBox.Focus();
                return;
            }
            var container = _visual.inputFieldContainer;
            int limit = container.inputField.InputField.characterLimit;
            _nameBox = new EditBox("name:field")
            {
                Label = new Dynamic<string>(() => Fallback(GameText.Of(container.titleLocEvent), "main_menu.character_name")),
                AlwaysEdit = true,
                Multiline = false,
                EnterToCommit = false,
                MaxCharacters = limit > 0 ? limit : (int?)null,
            };
            _nameBox.SetText(container.Text);
            _nameBox.SetFocusSound(() => container.Button.PlayHoverAudio());
            var confirm = new Button("name:confirm", () => Run(ConfirmName))
            {
                Label = new Dynamic<string>(() => GameText.Label(_visual.playButton)),
            };
            confirm.SetFocusSound(() => _visual?.playButton.PlayHoverAudio());
            _name = Dialog.Make("name", new Dynamic<string>(() => Loc.T("main_menu.character_name")),
                new Widget[] { _nameBox }, new[] { confirm }, 0);
            _nameBox.QuickNav(Key.N);
            _name.SetActionShortcuts(Key.P);
            _name.Layer = PanelLayer;
            _name.Hidden = new Dynamic<bool>(() => !Usable(_visual));
            _name.OnCancel.Subscribe(e =>
            {
                if (e.When == EventWhen.Before) e.Prevent();
                CloseNameDialog();
            });
            ScreenLifecycle.Track(_visual, _name);
            manager.Add(_name);
        }

        private static void ConfirmName()
        {
            if (_name == null) return;
            var container = _visual.inputFieldContainer;
            // Setting the text runs the game's listener, which prunes characters names can't contain.
            container.Text = _nameBox.Buffer;
            if (_nameBox.Buffer != container.Text) _nameBox.SetText(container.Text);
            if (container.Text.Trim() == "")
            {
                ScreenReader.Say(Loc.T("main_menu.name_required"));
                return;
            }
            // Keep the dialog mounted through loading and available for retry on failure.
            _visual.InnerOnPlayerButtonSelected();
        }

        private static void CloseNameDialog()
        {
            if (_name != null && !_name.Destroyed) _name.RemoveFromParent(destroy: true);
            _name = null;
            _nameBox = null;
        }

        // Patches.

        // The error parameters disappear on entry to MainMenuTransitionIn. Remember only
        // a return from a transient network error, never an initial login or account error.
        private static bool _retrySignIn;

        [HarmonyPrefix, HarmonyPatch(typeof(GameFsmSystem), nameof(GameFsmSystem.SetNewGameSate))]
        private static void RememberDisconnect(GameFsmSystem.Components comps)
        {
            _retrySignIn = false;
            Guard("Disconnect", () =>
            {
                var previous = comps.gameFsm.GetGameStateCur();
                _retrySignIn = previous.gameState == GameState.ErrorTransitionOut
                    && comps.gameFsm.GetGameStateTarget().gameState == GameState.MainMenu
                    && previous.gameStateParams is GameStateParamsError error && !error.shouldExit
                    && (error.dialogType == DialogType.HttpError_InternetConnection
                        || error.dialogType == DialogType.HttpError_RequestTimeout);
            });
        }

        [HarmonyPrefix, HarmonyPatch(typeof(LoadWorldSystem), nameof(LoadWorldSystem.OnEnterState_MainMenuTransitionIn))]
        private static bool RetrySignIn(LoadWorldSystem __instance, LoadWorldSystem.Components comps)
        {
            if (!_retrySignIn) return true;
            _retrySignIn = false;
            bool deferred = false;
            Guard("Retry sign-in", () =>
            {
                var network = comps.network;
                if (!network.AuthTokenRetrievalFailed || !network.AnalyticsBootRequestSent
                    || network.AuthTokenRetrievalFailedReason != DialogType.NONE
                    || comps.offlineRo.IsOfflineMode() || network.HttpRequest?.Default == null
                    || string.IsNullOrEmpty(comps.playerAccount.PlayerId)) return;

                // NetworkSystem.Update owns authentication and routes failures back to Error.
                // Delay the native resume lookup until it can use the refreshed session.
                var callbacks = comps.loadWorldState.DeferredCallbacks;
                bool queued = false, resumed = false;
                comps.gameFsm.prolongingGameStateTransition.AddWait(new WaitForPredicate(
                    "RetryMainMenuSignIn", _ =>
                    {
                        if (network.AuthTokenRetrievalFailed || resumed) return true;
                        if (!queued && network.AuthTokenRetrievalComplete && !network.AuthTokenRetrievalInProgress)
                        {
                            queued = true;
                            callbacks.AddCallback(current =>
                            {
                                resumed = true;
                                if (current.gameFsm.GetGameState() == GameState.MainMenuTransitionIn
                                    && current.gameFsm.GetGameStateTarget().gameState == GameState.MainMenu)
                                    Guard("Resume lookup", () => __instance.OnEnterState_MainMenuTransitionIn(current));
                            });
                        }
                        return false;
                    }));
                network.AuthTokenRetrievalFailed = false;
                deferred = true;
            });
            return !deferred;
        }

        private static void Guard(string name, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[MainMenuScreen] {name}: {e}"); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ShinyShoe.MainMenuScreen), nameof(ShinyShoe.MainMenuScreen.OnRegisterVisual))]
        private static void RegisterPostfix(MainMenuScreenVisual visual, ShinyShoe.MainMenuScreen.Components comps) => Guard("Register", () =>
        {
            GameText.Localization = comps.localizationRo;
            Build(visual);
        });

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ShinyShoe.MainMenuScreen), nameof(ShinyShoe.MainMenuScreen.DeinitializeInternal))]
        private static void DeinitializePrefix() => Guard("Deinitialize", Teardown);

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MainMenuScreenVisual), nameof(MainMenuScreenVisual.OnDestroyInternal))]
        private static void DestroyPostfix(MainMenuScreenVisual __instance) => Guard("Destroy", () =>
        {
            if (__instance == _visual) Teardown();
        });

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MainMenuScreenVisual), nameof(MainMenuScreenVisual.CloseResumeRunUI))]
        private static void ResumeClosed(MainMenuScreenVisual __instance) => Guard("Resume closed", () =>
        {
            if (__instance == _visual) Sync();
        });

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MainMenuScreenVisual), nameof(MainMenuScreenVisual.ShowNameField))]
        private static void ShowNameFieldPostfix(MainMenuScreenVisual __instance) => Guard("ShowNameField", () =>
        {
            if (__instance == _visual) ShowNameDialog();
        });

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ResumeRunUI), nameof(ResumeRunUI.Set))]
        private static void ResumeSetPostfix(ResumeRunInfo.IReadonly resumeRunInfo) => Guard("ResumeSet", () =>
        {
            _run = resumeRunInfo?.Description;
        });

        /// <summary>
        /// While the mod's name dialog is up, the game's text field stays inactive: it would otherwise take the
        /// same keystrokes from the OS. The dialog writes the name into it on confirm.
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(InputFieldContainer), nameof(InputFieldContainer.ActivateInputField))]
        private static bool ActivateInputFieldPrefix(InputFieldContainer __instance)
        {
            return _name == null || _visual == null || _visual.inputFieldContainer != __instance;
        }
    }
}
