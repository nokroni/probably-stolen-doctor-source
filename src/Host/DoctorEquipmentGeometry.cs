using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorKit
    {
        private const string HousingSuffix = "_equipment_v2", OldHousingSuffix = "_housing";
        private const string TallRackSuffix = "_equipment_v3";

        // Keep the original Grade IV positions and rows 13–15 for the earlier equipment.
        // The six new columns leave room to move even a five-cell-wide machine.
        private static readonly Dictionary<string,(int Width, int Height, int X, int Y)> EquipmentHousing = new()
        {
            [Rack] = (4,6,-1,-1), [DoctorMedicineCabinet.Id] = (4,3,-1,-1), [DoctorSupplies.Bench] = (4,3,-1,-1),
            [Monitor] = (4,3,0,MainRackHeight), [Monitor3] = (4,3,5,MainRackHeight), [Monitor4] = (4,3,10,0),
            [Aed] = (3,3,10,MainRackHeight), [ManualDefib] = (4,3,10,3), [Station] = (4,3,14,3),
            [Probe] = (2,2,8,4), [Cuff] = (2,2,6,10), [BagMask] = (3,2,12,6),
            [Thermometer] = (1,2,14,MainRackHeight), [DigitalThermometer] = (2,2,16,MainRackHeight),
            [ThermalMonitor] = (3,2,12,8),
            [DoctorSupplies.Meter] = (2,2,12,10), [DoctorSupplies.Tray] = (3,2,15,6),
            ["doctor_ecg_cart"] = (4,3,14,0), ["doctor_art_line"] = (2,2,14,10),
            ["doctor_infusion_pump"] = (3,2,15,8), ["doctor_ventilator"] = (4,3,0,4),
            ["doctor_blood_station"] = (3,2,3,10), ["doctor_ultrasound"] = (4,3,4,4),
            ["doctor_surgery_core"] = (5,4,0,0), ["doctor_microsurgery_cradle"] = (4,3,8,6),
            ["doctor_bedside_lab"] = (4,3,0,7), ["doctor_second_bed"] = (5,4,5,0),
            ["doctor_immune_regulator"] = (3,2,0,10), [Compressor] = (4,3,4,7), [PowerHub] = (4,3,8,9),
            ["doctor_ecmo"] = (4,3,0,15)
        };

        internal static void FitEquipmentHousing(GameItem item, string id)
        {
            if (!EquipmentHousing.TryGetValue(id, out var size))
            {
                item.SetSpriteAndShapeFromMod(DoctorMod.ModId, id);
                return;
            }
            // The decoder restores the saved sprite names and shapes after creating the item.
            if (DoctorPower.Supports(id) && id != "doctor_infusion_pump")
                HousingSprite(id, 3, 3, OldHousingSuffix);
            if (id == Rack) HousingSprite(id, 4, 3, HousingSuffix);
            item.SetSpriteAndShapeFromMod(DoctorMod.ModId, CurrentHousingSprite(id));
            item.SetShape(new GridShapeBuilder(size.Width, size.Height).SetDataFill(1).Build());
        }

        private static string CurrentHousingSprite(string id) => id == Rack ?
            HousingSprite(id, 4, 6, TallRackSuffix, "doctor_bedside_rack_tall") : id + HousingSuffix;

        private static string HousingSprite(string id, int width, int height, string suffix, string source = null)
        {
            foreach (var mod in ModLoader.Mods)
            {
                if (mod.Manifest?.ID != DoctorMod.ModId || mod.Sprites == null ||
                    !mod.Sprites.TryGetValue(source ?? id, out Sprite sprite)) continue;
                string art = id + suffix;
                if (!mod.Sprites.ContainsKey(art))
                {
                    float grid = UISettings.current.gridSize;
                    float scale = Math.Max(sprite.rect.width / (width * grid), sprite.rect.height / (height * grid));
                    mod.Sprites[art] = Sprite.Create(sprite.texture, sprite.rect, new Vector2(.5f,.5f),
                        sprite.pixelsPerUnit * scale, 0, SpriteMeshType.FullRect);
                }
                return art;
            }
            return id;
        }

        // Run after native decoding has attached each item to its final storage grid.
        internal static void UpgradeSavedEquipment()
        {
            foreach (GameItem item in StockItems())
            {
                if (!CanResize(item)) continue;
                if (item.identifier == Rack && RackGrid(item) is GameGridInventory rack)
                {
                    var savedSize = rack.inventoryShape;
                    if (savedSize.width < RackWidth || savedSize.height < RackHeight)
                    {
                        rack.SetShape(Math.Max(savedSize.width, RackWidth), Math.Max(savedSize.height, RackHeight));
                        item.contentWindow.Validate();
                    }
                    UpgradeFittedEquipment(rack);
                }
                if (item.parentInventory is GameGridInventory shelf && shelf.GetParentItem()?.identifier != Rack)
                    UpgradeInPlace(shelf, item);
            }
        }

        private static bool CanResize(GameItem item) => item != null && EquipmentHousing.ContainsKey(item.identifier) &&
            item.useSpriteFromMod && item.spriteAtlasPath == DoctorMod.ModId &&
            (item.spritePath == item.identifier || item.spritePath == item.identifier + OldHousingSuffix ||
             item.spritePath == item.identifier + HousingSuffix || item.identifier == Rack && item.spritePath == Rack + TallRackSuffix) &&
            !GeneralHelper.IsItemLocked(item) &&
            (item.contentWindow == null || !item.contentWindow.IsVisible());

        private static bool NeedsHousing(GameItem item)
        {
            var size = EquipmentHousing[item.identifier];
            return item.shape.width != size.Width || item.shape.height != size.Height;
        }

        private static void UpgradeFittedEquipment(GameGridInventory rack)
        {
            var units = rack.childItems.FindAll(item => item.parentInventory == rack && AccessibleStock(item) && CanResize(item));
            if (!units.Exists(NeedsHousing)) return;
            var plan = PlanHousing(rack, units, false) ?? PlanHousing(rack, units, true);
            if (plan != null) ApplyHousing(rack, units, plan);
            else foreach (GameItem item in units) UpgradeInPlace(rack, item);
        }

        private static void UpgradeInPlace(GameGridInventory grid, GameItem item)
        {
            if (!NeedsHousing(item)) return;
            var units = new List<GameItem> { item };
            var plan = PlanHousing(grid, units, false);
            if (plan != null) ApplyHousing(grid, units, plan);
        }

        private static List<GridShape> PlanHousing(GameGridInventory grid, List<GameItem> units, bool arranged)
        {
            var result = new List<GridShape>(units.Count);
            foreach (GameItem item in units)
            {
                var size = EquipmentHousing[item.identifier];
                var old = item.modifiedShape;
                var next = new GridShapeBuilder(size.Width, size.Height).SetDataFill(1)
                    .SetTransform(arranged ? size.X : old.minX, arranged ? size.Y : old.minY,
                        old.flipped, arranged ? 0 : old.orientation).Build();
                if (!grid.CheckShapePlacement(item, next, units) || result.Exists(other => next.Intersects(other, null)))
                    return null;
                result.Add(next);
            }
            return result;
        }

        private static void ApplyHousing(GameGridInventory grid, List<GameItem> units, List<GridShape> plan)
        {
            var original = new (GridShape Shape, GridShape Placed, string Sprite)[units.Count];
            for (int i = 0; i < units.Count; i++)
                original[i] = (units[i].shape, units[i].modifiedShape, units[i].spritePath);

            try
            {
                for (int i = 0; i < units.Count; i++)
                {
                    var item = units[i];
                    var size = EquipmentHousing[item.identifier];
                    item.shape = new GridShapeBuilder(size.Width, size.Height).SetDataFill(1).Build();
                    item.modifiedShape = plan[i];
                    item.SetSprite(DoctorMod.ModId, CurrentHousingSprite(item.identifier));
                }
                foreach (GameItem item in units) item.ValidateShapeState();
                // The native check reads the exclusion list for every other item.
                var noExclusions = new List<GameItem>();
                for (int i = 0; i < units.Count; i++)
                {
                    var item = units[i];
                    var actual = item.modifiedShape;
                    var intended = plan[i];
                    if (item.parentInventory != grid || actual.minX != intended.minX || actual.minY != intended.minY ||
                        actual.globalWidth != intended.globalWidth || actual.globalHeight != intended.globalHeight ||
                        actual.orientation != intended.orientation || actual.flipped != intended.flipped ||
                        !grid.CheckShapePlacement(item, actual, noExclusions))
                        throw new InvalidOperationException("Native validation changed an equipment placement.");
                }
            }
            catch (Exception error)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    units[i].shape = original[i].Shape;
                    units[i].modifiedShape = original[i].Placed;
                    units[i].SetSprite(DoctorMod.ModId, original[i].Sprite);
                }
                foreach (GameItem item in units)
                {
                    try { item.ValidateShapeState(); }
                    catch (Exception redraw) { Debug.LogWarning("[Doctor] Could not redraw restored equipment: " + redraw.Message); }
                }
                Debug.LogWarning("[Doctor] Kept the saved equipment layout: " + error.Message);
            }
        }
    }
}
