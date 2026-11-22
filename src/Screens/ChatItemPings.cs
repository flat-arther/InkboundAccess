using InkboundAccess.Buffers;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using ShinyShoe.Ares;
using ShinyShoe.EcsEventSystem;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    internal static partial class ChatScreen
    {
        private static bool CanPingFocusedItem => CanPingItem(UIManager.Instance?.FocusedWidget);

        internal static bool CanPingItem(Widget widget)
        {
            try { return NativePingSubject(widget) != null; }
            catch { return false; }
        }

        private static ItemBufferSources.Subject NativePingSubject(Widget widget)
        {
            var manager = UIManager.Instance;
            if (!WorldModel.Available || widget == null || widget.Manager != manager
                || widget.IsHidden() || !widget.IsEnabled()) return null;
            var root = widget;
            while (root.Parent != null) root = root.Parent;
            if (root != manager.ActiveRoot) return null;
            var subject = ItemBufferSources.ResolveForPing(widget);
            var player = NavigationCursor.Player;
            if (subject == null || subject.Owner != player) return null;
            var world = NavigationCursor.World;
            if (subject.Binding != null && subject.Handle.IsValid
                && world.GetAbilityDBRo().TryGetAbilityInUseDataId(player, subject.Handle, out var id)
                && id == subject.Binding.Guid) return subject;
            if (subject.Equipment != null && subject.Item.IsValid
                && InventoryDBHelper.TryGetItemData(subject.Item, world, WorldModel.Application.AssetLibrary, out Data.IItemable data, false)
                && data.Guid == subject.Equipment.Guid) return subject;
            return null;
        }

        private static void SendFocusedItemPing()
        {
            // Availability and dispatch both resolve current native data. Unsupported screens
            // expose no ping binding, and a disappearing item cannot redirect a pending key.
            var subject = NativePingSubject(UIManager.Instance?.FocusedWidget);
            if (subject == null) return;
            var app = WorldModel.Application;
            var player = NavigationCursor.Player;
            if (subject.Binding != null)
            {
                app.EventSystemState.AddEvent(EventInputPingAbilityHotbar.Create(player, subject.Handle, true));
                return;
            }
            app.EventSystemState.AddEvent(EventInputPingInventoryHotbar.Create(player, subject.Item, true));
        }

        private static string PingDescription(ItemBufferSources.Subject subject)
        {
            // Rarity normally lives in the row label, outside the shared tooltip renderer.
            var rarity = subject.Rarity ?? subject.Equipment?.Rarity;
            string label = rarity.HasValue ? EquipmentHud.RarityName(rarity.Value) : "";
            if (rarity.HasValue && string.IsNullOrWhiteSpace(label)) label = ItemBufferSources.RarityName(rarity.Value);
            return Message.Join("\n", Message.Raw(label), Message.Raw(ItemBufferSources.DescribeTooltip(subject))).Resolve();
        }
    }
}
