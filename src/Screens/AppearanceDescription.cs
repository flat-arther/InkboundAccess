using System.Collections.Generic;
using System.Linq;
using FixedPointy;
using InkboundAccess.Localization;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
using UnityEngine;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    internal static class AppearanceDescription
    {
        private const string CrossEyes = "GwshSaBP";
        private const string ChefHat = "AFTNd5Nz";
        private const string ValkyrieHelm = "Y5ULJQ8v";
        private const string ScribeMask = "SLNjevxO";

        private static readonly HashSet<string> CheckedEyeDesigns = new HashSet<string>
        {
            CrossEyes, "JhNTyRH0", "PgLCEkhP", "KEL6wqGd", "4pooFEcS", "LmOWdTxu", "RN7J5Dr8", "4jNMrzKY",
            "hmhn1PWF", "lwbe7eqP", "wW11Vr33", "Fq3purt8", "goRKWub3", "A6sSDAm6", "5F6kdwgC", "4sBkjajl",
        };

        // Both neutral crosses are recognizable in the saved worn renders for these items.
        private static readonly HashSet<string> CrossesVisible = new HashSet<string>
        {
            "Ubzzvda9", "cOrJtSIy", "fqX2Q9cd", "42CIWVDY", "Lfur2Fd6", "UX4SpjS1",
            "VjMv2hW1", "sWMofhPX", "Iy7XBtSw", "qAsxPm4p", "Q1WwAxjQ", "G32rqO6v",
            "s2kfxDUY", "Xt7kmDfH", "XIRQN2AP",
        };

        internal static string HairStyle(Data.EquipmentData hair)
        {
            if (hair == null) return "";
            string key = "appearance.hair_description." + hair.Guid;
            return Loc.Has(key) ? Loc.T(key) : "";
        }

        // Decal placement is in the same UI coordinates for both readers.
        internal static string Describe(string name, Color skinTint, Data.IEquipmentVisual head, Color primary, Color secondary,
            IReadOnlyList<CharacterFaceDecalPlacement> paint, AssetLibrary library, string clothing = null)
        {
            string subject = Loc.T(string.IsNullOrWhiteSpace(name) ? "appearance.summary.they_have" : "appearance.summary.name_has", new { name });
            string skin = AppearanceColors.Describe(skinTint);
            if (head != null && !(head is Data.EquipmentData))
            {
                return Message.Join("\n", Message.Raw(Loc.T("appearance.summary.skin", new { subject, skin })),
                    Message.Raw(clothing ?? Worn(head, "headwear")), Message.Raw(PaintUnderHeadwear(head.Guid, paint, library))).Resolve();
            }

            var hair = head as Data.EquipmentData;
            string skinAndHair = hair == null ? Loc.T("appearance.summary.bald", new { subject, skin }) :
                Loc.T("appearance.summary.hair", new { subject, skin, hair = AppearanceColors.Describe(primary) });
            string accentKey = "appearance.summary.accent." + hair?.Guid;
            string accent = hair != null && Loc.Has(accentKey) ?
                Loc.T(accentKey, new { color = AppearanceColors.Describe(secondary) }) : "";
            string styleKey = "appearance.summary.hairstyle." + hair?.Guid;
            string style = hair != null && Loc.Has(styleKey) ? Loc.T(styleKey) : HairStyle(hair);
            return Message.Join("\n", Message.Raw(skinAndHair), Message.Raw(style),
                Message.Raw(accent), Message.Raw(Paint(paint, library))).Resolve();
        }

        private static string WornKey(Data.IEquipmentVisual item)
        {
            // The starter placeholder supplies the base body without visible clothing.
            return item == null || string.IsNullOrEmpty(item.AssetAddress) || item.Guid == "SzTSshnr"
                ? null : "appearance.worn." + item.Guid;
        }

        private static string WornDetail(string key)
            => Loc.Has(key + ".detail") ? Loc.T(key + ".detail") : "";

        internal static string CombinedClothing(Data.IEquipmentVisual head, Data.CosmeticData outfit)
        {
            string headKey = WornKey(head), outfitKey = WornKey(outfit);
            if (headKey == null || outfitKey == null || !Loc.Has(headKey + ".wear") || !Loc.Has(outfitKey + ".wear"))
                return null;
            string line = Loc.T("appearance.summary.wear_combined",
                new { headwear = Loc.T(headKey + ".wear"), outfit = Loc.T(outfitKey + ".wear") });
            return Message.Join("\n", Message.Raw(line),
                Message.Raw(WornDetail(headKey)), Message.Raw(WornDetail(outfitKey))).Resolve();
        }

        internal static string Worn(Data.IEquipmentVisual item, string slot)
        {
            string key = WornKey(item);
            if (key == null) return "";
            if (Loc.Has(key + ".wear"))
                return Message.Join("\n",
                    Message.Raw(Loc.T("appearance.summary.wear", new { item = Loc.T(key + ".wear") })),
                    Message.Raw(WornDetail(key))).Resolve();
            if (Loc.Has(key)) return Loc.T(key);
            string name = GameText.Key(item.NameKey);
            return string.IsNullOrWhiteSpace(name)
                ? (slot == "headwear" ? Loc.T("appearance.summary.headwear_unknown") : "")
                : Loc.T("appearance.summary." + slot, new { name });
        }

        internal static string Effect(Data.CosmeticData effect)
        {
            if (effect == null) return "";
            string key = "appearance.effect." + effect.Guid;
            if (Loc.Has(key)) return Loc.T(key);
            string name = GameText.Key(effect.NameKey);
            if (string.IsNullOrWhiteSpace(name)) return "";
            string template;
            switch (effect.CosmeticSlotType)
            {
                case CosmeticSlotType.Kwill: template = "appearance.summary.kwill"; break;
                case CosmeticSlotType.HeadVfx: template = "appearance.summary.head_effect"; break;
                case CosmeticSlotType.BackVfx: template = "appearance.summary.back_effect"; break;
                case CosmeticSlotType.FeetVfx: template = "appearance.summary.trail"; break;
                default: return "";
            }
            return Loc.T(template, new { name });
        }

        private static bool AtNeutralEyes(CharacterFaceDecalPlacement layer, AssetLibrary library)
        {
            // Native placement round-trips through fixed-point UVs. Match the sliders' precision.
            return library.TryGetData<Data.CharacterFaceDecalData>(layer.DataId, out var data, false) &&
                data.DecalType == Data.CharacterFaceDecalType.Eyes &&
                Mathf.RoundToInt(layer.NormalizedPosition.X.ToFloat() * 100) == 50 &&
                Mathf.RoundToInt(layer.NormalizedPosition.Y.ToFloat() * 100) == 50 &&
                layer.NormalizedScale == Fix.One && (layer.RotationInDegrees == Fix.Zero || layer.RotationInDegrees == new Fix(360));
        }

        private static string PaintUnderHeadwear(string headwear, IReadOnlyList<CharacterFaceDecalPlacement> paint, AssetLibrary library)
        {
            if (paint.Count != 1 || paint[0].IsMirrored || !CheckedEyeDesigns.Contains(paint[0].DataId) ||
                !AtNeutralEyes(paint[0], library)) return "";
            var layer = paint[0];
            string color = AppearanceColors.Describe(layer.DecalTint.ToColor());
            if (layer.DataId == CrossEyes && (headwear == ValkyrieHelm || CrossesVisible.Contains(headwear)))
                return Loc.T("appearance.summary.visible_crosses", new { color });
            // These two tall designs reach the chef hat's rim.
            if (headwear == ChefHat && layer.DataId != "LmOWdTxu" && layer.DataId != "Fq3purt8") return Paint(paint, library);
            if (headwear == ChefHat || headwear == ValkyrieHelm || headwear == ScribeMask)
                return Loc.T("appearance.summary.visible_eye_paint", new { color });
            return "";
        }

        private static string Paint(IReadOnlyList<CharacterFaceDecalPlacement> paint, AssetLibrary library)
        {
            if (paint.Count == 0) return "";

            var layers = paint.Select((layer, index) => new { Layer = layer, Order = layer.SortIndex == 0 ? index + 1 : layer.SortIndex })
                .OrderByDescending(entry => entry.Order).Select(entry => entry.Layer).ToArray();
            var designs = new List<string>(layers.Length);
            for (int start = 0; start < layers.Length;)
            {
                string id = layers[start].DataId;
                string groupKey = "appearance.summary.repeated_design." + id;
                int end = start + 1;
                if (Loc.Has(groupKey))
                    while (end < layers.Length && layers[end].DataId == id) end++;
                if (end - start == 1)
                {
                    string key = "appearance.summary.design." + id;
                    designs.Add(Loc.T(Loc.Has(key) ? key : "appearance.summary.design_unknown",
                        new { color = AppearanceColors.Describe(layers[start].DecalTint.ToColor()) }));
                }
                else
                {
                    var colors = layers.Skip(start).Take(end - start)
                        .Select(layer => AppearanceColors.Describe(layer.DecalTint.ToColor())).Distinct().ToArray();
                    designs.Add(Loc.T(groupKey, new { count = end - start, colors = PaintList(colors) }));
                }
                start = end;
            }

            if (paint.Count == 1 && AtNeutralEyes(paint[0], library))
                return Loc.T("appearance.summary.paint_eyes", new { design = designs[0] });
            return Loc.T("appearance.summary.paint", new { designs = PaintList(designs) });
        }

        private static string PaintList(IReadOnlyList<string> parts)
        {
            if (parts.Count == 1) return parts[0];
            return Loc.T(parts.Count == 2 ? "log.list_pair" : "log.list_last", new
            {
                head = Message.Join(", ", parts.Take(parts.Count - 1).Select(part => Message.Raw(part)).ToArray()),
                tail = parts[parts.Count - 1],
            });
        }
    }
}
