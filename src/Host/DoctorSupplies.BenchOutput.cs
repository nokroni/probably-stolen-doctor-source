using System.Collections.Generic;
using HarmonyLib;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorSupplies
    {
        private static void SetupBenchOutput(GameItem bench, MachineryPanelRow panels, PixelWindow window)
        {
            var legacy = panels?.GetPanel("output");
            if (!(DoctorBenchCraftOutput.Inventory(legacy) is GameSlotInventory slot) ||
                !(DoctorBenchCraftOutput.Inventory(panels.GetPanel("input")) is GameGridInventory ingredients)) return;

            var shape = ingredients.inventoryShape;
            var tray = new GameGridInventory(shape.width, shape.height).SetMachineryStyle();
            tray.mayInventoryAddItemFunc = (_, _) => false;
            var finished = MachineHelper.Panel(Texts.T("Finished stock"), tray, DoctorBenchCraftOutput.TrayRole);
            panels.Add(finished);

            // Keep the native slot at its original save index. The native craft callback
            // still writes into this slot before the result is moved to the larger tray.
            legacy.SetHidden(true);
            slot.onSlotRemoveItemEndFunc += (_, _, _) => legacy.SetHidden(slot.childItem == null);
            tray.onSlotRemoveItemEndFunc += (_, _, _) =>
            {
                if (slot.childItem != null) DoctorBenchCraftOutput.MoveResultToTray(bench);
            };
            bench.onLoaded += DoctorBenchCraftOutput.MoveResultToTray;
            window.openCallback += () =>
            {
                finished.SetLabel(Texts.T("Finished stock"));
                DoctorBenchCraftOutput.MoveResultToTray(bench);
            };
        }
    }

    [HarmonyPatch(typeof(CraftingRecipe), nameof(CraftingRecipe.TryCraftInside))]
    internal static class DoctorBenchCraftOutput
    {
        internal const string TrayRole = "finished_stock";

        // Native machine panels wrap their inventory in a MachineryIntake.
        internal static GameInventory Inventory(MachineryPanel panel) =>
            (panel?.content is MachineryIntake intake ? intake.content : panel?.content) as GameInventory;

        [HarmonyPrefix]
        internal static bool BeforeCraft(GraphNodeStorage __1, ref List<GameItem> __result, out GameItem __state)
        {
            __state = null;
            if (!(__1 is GameSlotInventory slot)) return true;
            var bench = slot.GetParentItem();
            if (bench?.identifier != DoctorSupplies.Bench ||
                !(bench.contentWindow?.childElement is MachineryPanelRow row) ||
                Inventory(row.GetPanel("output")) != slot ||
                !(Inventory(row.GetPanel(TrayRole)) is GameGridInventory tray))
                return true;

            if (slot.childItem != null) MoveResultToTray(bench);
            if (slot.childItem == null && tray.HasFreeCell())
            {
                __state = bench;
                return true;
            }

            // The native method consumes the ingredients before trying to place the result.
            __result = new List<GameItem>();
            var overlay = OverlayHandler.current;
            if (overlay != null && overlay.logElement != null)
                overlay.AppendLog(Texts.T("The finishing bench output is full. Collect the finished stock."), true);
            return false;
        }

        [HarmonyPostfix]
        internal static void AfterCraft(GameItem __state)
        {
            if (__state != null) MoveResultToTray(__state);
        }

        internal static void MoveResultToTray(GameItem bench)
        {
            var row = bench.contentWindow?.childElement as MachineryPanelRow;
            var legacy = row?.GetPanel("output");
            if (!(Inventory(legacy) is GameSlotInventory slot) ||
                !(Inventory(row.GetPanel(TrayRole)) is GameGridInventory tray)) return;

            if (slot.childItem is GameItem result && tray.HasFreeCell())
            {
                var locked = tray.mayInventoryAddItemFunc;
                try
                {
                    tray.mayInventoryAddItemFunc = null;
                    GraphUtils.TryAcceptAll(tray, result, -1);
                }
                finally
                {
                    tray.mayInventoryAddItemFunc = locked;
                }
            }
            // If the move could not fit, the original result stays accessible for pickup.
            legacy.SetHidden(slot.childItem == null);
        }
    }
}
