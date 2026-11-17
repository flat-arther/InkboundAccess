using System;
using System.Collections.Generic;
using System.Linq;
using FixedPointy;
using HarmonyLib;
using InkboundAccess.Buffers;
using InkboundAccess.Exploration;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Networking;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.EcsEventSystem;
using UnityEngine;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    internal static partial class ChatScreen
    {
        private sealed class PingLocation
        {
            internal Vector3 Position;
            internal string Context, AtReceipt;
            internal string Read()
            {
                if (!WorldModel.Available || GameBufferSources.Context != Context) return AtReceipt;
                var origin = NavigationCursor.ScannerOrigin();
                return Loc.T("scanner.target_position", new
                {
                    direction = Spatial.Direction(Position.x - origin.x, Position.z - origin.z),
                    distance = Spatial.Meters(Spatial.Distance(Position.x - origin.x, Position.z - origin.z)),
                });
            }
        }

        private static void InitializePings()
        {
            for (int i = 0; i < 3; i++)
            {
                int source = i;
                string id = new[] { "PingCharacter", "PingCursor", "PingScanner" }[i];
                ModInput.RegisterGameAction(new InputBinding
                {
                    Id = id, Key = Key.J, Shift = i == 1, Alt = i == 2, AllowRepeat = false,
                    Description = "ping.action." + id,
                    When = e => CanPing,
                    Action = e => { e.Prevent(); Guard(() => SendWorldPing(source)); },
                });
                GameViewScreen.Root.BindGameAction(id);
            }
        }

        private static bool CanPing => WorldModel.Available && UIManager.Instance?.ActiveRoot == GameViewScreen.Root
            && GameViewScreen.View.IsEnabled();

        private static bool EntityPingable(ScanItem item, WorldState.IReadonly world)
        {
            if (item == null || item.Id < 0 || item.IsZone) return false;
            var handle = new EntityHandle(item.Id);
            if (!world.GetEntityDBRo().GetHasEntity(handle)) return false;
            var type = world.GetEntityDBRo().GetEntityType(handle);
            return type == EntityType.Unit || type == EntityType.Interactable || type == EntityType.Loot || type == EntityType.Pickup;
        }

        private static void SendWorldPing(int source)
        {
            if (!CanPing) return;
            var app = WorldModel.Application;
            var player = NavigationCursor.Player;
            var world = NavigationCursor.World;
            FixVec2 position = NavigationCursor.PlayerPosition;
            ScanItem item = null;
            if (source == 1)
            {
                if (!NavigationCursor.InitializedForWorld) NavigationCursor.Place(position);
                position = NavigationCursor.Position;
                item = NavigationCursor.Hit();
            }
            else if (source == 2)
            {
                int? id = Scanner.SelectedId;
                item = id.HasValue ? WorldModel.Collect(out var unused, includeTelegraphs: true).Find(x => x.Id == id.Value) : null;
                if (item == null) { ScreenReader.Say(Loc.T("scanner.no_target")); return; }
                position = item.Position.ToFixVec2();
            }
            if (EntityPingable(item, world) && item.Id != player.Handle)
                app.EventSystemState.AddEvent(EventInputPingTargetEntity.Create(player, new EntityHandle(item.Id), setWasInstigator: true));
            else
                app.EventSystemState.AddEvent(EventInputPingWorldPosition.Create(player, position, setWasInstigator: true));
        }

        // Mirror native party/local-instigator delivery. The local authoritative echo must not
        // create a second entry, and unrelated players in the hub must not enter party history.
        private static bool CapturePing(EntityHandle source, bool instigator, VisualEffectsSystem.Components comps)
        {
            if (!WorldModel.Available) return false;
            bool local = source == comps.networkSystemRo.LocalEntityHandleInWorld;
            return ShouldCapturePing(true, local, instigator, !local && comps.partySystemRo.IsPartyMember(source, comps.unitCombatDbRo));
        }

        private static bool ShouldCapturePing(bool available, bool local, bool instigator, bool partyMember) =>
            available && (local ? instigator : partyMember);

        // These helpers take copied value types; their properties are not Harmony injections.
#pragma warning disable Harmony003
        private static void RecordPing(EntityHandle source, string name, IReadOnlyList<ReviewBuffer> buffers,
            Vector3? position = null, string tooltip = null)
        {
            var app = WorldModel.Application;
            var world = NavigationCursor.World;
            GameText.Localization = app.GetLocalizationRo();
            string sender = TextUtil.StripRichText(world.GetUnitCombatDBRo().GetDisplayName(source));
            string heading = TextUtil.StripRichText(app.GetLocalizationRo().Localize(MsgLocalizedText.Create(MsgLocKey.Pinged,
                MsgLocalizedTextArg.CreateArg(MsgLocArg.PlayerName, sender),
                MsgLocalizedTextArg.CreateArg(MsgLocArg.AbilityName, name))));
            PingLocation location = null;
            if (position.HasValue)
            {
                location = new PingLocation { Position = position.Value, Context = GameBufferSources.Context };
                location.AtReceipt = location.Read();
            }
            Func<string> read = () => Message.Join("\n", Message.Raw(heading), Message.Raw(location?.Read())).Resolve();
            string text = read();
            Record(Category.Pings, text, new ChatUIEntry());
            var entry = History[History.Count - 1];
            entry.ReadText = read;
            entry.Tooltip = tooltip;
            entry.Buffers = buffers.Select((buffer, index) =>
            {
                var lines = buffer.GetLines().ToArray();
                return new ReviewBuffer("chat:ping:" + entry.Id + ":" + index, buffer.Label,
                    () => location == null ? lines : new[] { location.Read() }.Concat(lines).ToArray());
            }).ToArray();
            if (Spoken(Category.Pings)) ScreenReader.Say(text);
        }

        private static void RecordLocationPing(EntityHandle source, Vector3 position, int? target = null)
        {
            var items = WorldModel.Collect(out var unused, includeLocal: true);
            ScanItem item;
            if (target.HasValue) item = items.Find(x => x.Id == target.Value);
            else
            {
                var world = NavigationCursor.World;
                item = NavigationCursor.HitAt(position.ToFixVec2(), items.Where(x => x.Id != source.Handle && EntityPingable(x, world)));
            }
            string name = item?.Name ?? Loc.T("ping.ground");
            var worldState = NavigationCursor.World;
            if (item != null && item.Id >= 0)
            {
                var handle = new EntityHandle(item.Id);
                if (worldState.GetEntityDBRo().GetEntityType(handle) == EntityType.Loot
                    && WorldModel.Application.AssetLibrary.TryGetData<Data.EquipmentData>(worldState.GetLootDBRo().GetItemDataId(handle), out var equipment))
                {
                    RecordEquipmentPing(source, NavigationCursor.Player, handle, equipment, position);
                    return;
                }
            }
            // Copy while the native event is being handled; never retain Components, world or UI.
            var lines = item == null ? new[] { name } : GameBufferSources.ObjectLines(item, false).ToArray();
            RecordPing(source, name, new[] { new ReviewBuffer("location", name, () => lines) }, position,
                Message.Join("\n", lines.Skip(1).Select(line => Message.Raw(line)).ToArray()).Resolve());
        }

        private static void RecordEquipmentPing(EntityHandle source, EntityHandle owner, EntityHandle item,
            Data.IItemable data, Vector3? position = null)
        {
            var subject = new ItemBufferSources.Subject { Owner = owner, Item = item, Equipment = data as Data.EquipmentData };
            // Equipment puts rarity in its row label, outside the shared description renderer.
            // Ping labels contain only sender/name, so retain that information in the tooltip.
            string rarity = EquipmentHud.RarityName(data.Rarity);
            if (string.IsNullOrWhiteSpace(rarity)) rarity = ItemBufferSources.RarityName(data.Rarity);
            RecordPing(source, GameText.Key(data.NameKey), ItemBufferSources.Snapshot(subject), position,
                Message.Join("\n", Message.Raw(rarity), Message.Raw(ItemBufferSources.DescribeTooltip(subject))).Resolve());
        }
#pragma warning restore Harmony003

        [HarmonyPostfix, HarmonyPatch(typeof(VisualEffectsSystem), "HandleEventInputPingWorldPosition")]
        private static void GroundPing(EventInputPingWorldPosition ev, VisualEffectsSystem.Components comps) => Guard(() =>
        {
            if (CapturePing(ev.SourceEntityHandle, ev.WasInstigator, comps))
                RecordLocationPing(ev.SourceEntityHandle, ev.WorldPosition.FixVec2ToVector3());
        });

        [HarmonyPostfix, HarmonyPatch(typeof(VisualEffectsSystem), "HandleEventInputPingTargetEntity")]
        private static void ObjectPing(EventInputPingTargetEntity ev, VisualEffectsSystem.Components comps) => Guard(() =>
        {
            if (!CapturePing(ev.SourceEntityHandle, ev.WasInstigator, comps)) return;
            var world = NavigationCursor.World;
            if (!world.GetEntityDBRo().GetHasEntity(ev.TargetEntityHandle)) return;
            RecordLocationPing(ev.SourceEntityHandle,
                world.GetWorldBoardDBRo().GetEntityPosition(ev.TargetEntityHandle).FixVec2ToVector3(), ev.TargetEntityHandle.Handle);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(VisualEffectsSystem), "HandleEventInputPingAbilityHotbar")]
        private static void BindingPing(EventInputPingAbilityHotbar ev, VisualEffectsSystem.Components comps) => Guard(() =>
        {
            if (!CapturePing(ev.SourceEntityHandle, ev.WasInstigator, comps)) return;
            var world = NavigationCursor.World;
            var abilities = world.GetAbilityDBRo();
            if (!abilities.GetHasEntity(ev.SourceEntityHandle)) return;
            if (!abilities.TryGetAbilityInUseDataId(ev.SourceEntityHandle, ev.AbilityHandle, out var id)
                || string.IsNullOrEmpty(id) || !WorldModel.Application.AssetLibrary.TryGetData<Data.AbilityData>(id, out var data)) return;
            var subject = new ItemBufferSources.Subject { Owner = ev.SourceEntityHandle, Binding = data, Handle = ev.AbilityHandle,
                Alternate = BindingArtwork.Alternate(data, ev.SourceEntityHandle, world) };
            bool critical = abilities.TryGetAbilityInUseWillCrit(ev.SourceEntityHandle, ev.AbilityHandle, out var charged) && charged;
            var buffers = ItemBufferSources.Snapshot(subject).ToList();
            if (abilities.GetAbilityAscended(ev.SourceEntityHandle, ev.AbilityHandle) && buffers.Count > 0)
            {
                var first = buffers[0];
                var lines = first.GetLines().Concat(new[] { Loc.T("hud.ascended") }).ToArray();
                buffers[0] = new ReviewBuffer(first.Key, first.Label, () => lines);
            }
            foreach (var upgrade in abilities.GetUpgrades(ev.SourceEntityHandle, ev.AbilityHandle))
                if (WorldModel.Application.AssetLibrary.TryGetData<Data.AbilityUpgradeData>(upgrade.GetAbilityUpgradeGuid(), out var augment))
                    buffers.AddRange(ItemBufferSources.Snapshot(new ItemBufferSources.Subject
                    {
                        Owner = ev.SourceEntityHandle, Effect = augment.StatusEffect, Rarity = upgrade.GetRarity(),
                        ArtworkAddress = data.AssetAddressIconLarge,
                    }));
            RecordPing(ev.SourceEntityHandle, GameText.BindingName(GameText.Key(data.NameKey), critical), buffers,
                tooltip: ItemBufferSources.DescribeTooltip(subject));
        });

        [HarmonyPostfix, HarmonyPatch(typeof(VisualEffectsSystem), "HandleEventInputPingInventoryHotbar")]
        private static void InventoryPing(EventInputPingInventoryHotbar ev, VisualEffectsSystem.Components comps) => Guard(() =>
        {
            if (!CapturePing(ev.SourceEntityHandle, ev.WasInstigator, comps)) return;
            if (!InventoryDBHelper.TryGetItemData(ev.ItemHandle, NavigationCursor.World, WorldModel.Application.AssetLibrary,
                out Data.IItemable data, expectToFind: false)) return;
            RecordEquipmentPing(ev.SourceEntityHandle, ev.SourceEntityHandle, ev.ItemHandle, data);
        });
    }
}
