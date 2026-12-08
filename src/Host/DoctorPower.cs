using System;
using System.Collections.Generic;
using System.Reflection;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorPower
    {
        public const string Battery = "energy_credit";
        public const string Performance = "system_module_performance";
        public const string Efficiency = "system_module_efficiancy";
        public const string Quality = "system_module_quality";
        public const string Overclock = "system_module_overclock";
        public const string CappedCore = "system_capped_neural_core";
        public const string UncappedCore = "system_uncapped_neural_core";
        internal const string NeedCell = "Fit a charged Energy Cell.";
        private const string AboveOutput = "This draw exceeds the Hypertech cell's output per cycle.";
        private const string ConverterOff = "Switch on the current converter.";
        private const string ConverterBlackout = "The current converter loses power during a blackout.";
        private const string ConverterCredit = "Not enough Credits for the current converter.";
        private const string ConverterNightService = "Turn on the current converter's night service.";
        private const string GrantKey = "power-kit-issued-v1";
        private const string EnergyRemainder = "PS_DOCTOR_CELL_CREDIT_MILLI";
        private const string MaxEnergyTag = "power_source_item_max_energy";
        private const string PerformanceBonus = "TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT";
        private const string EfficiencyBonus = "TOTAL_PERCENTAGE_POWER_BONUS_INT";
        private const string QualityBonus = "TOTAL_PERCENTAGE_QUALITY_BONUS_INT";
        private static readonly string[] StarterDevices = { DoctorKit.Monitor, DoctorKit.Aed };
        private const BindingFlags ReactorMethods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        // Rev13 has reactors but no stored kJ. Bind only exact game members when storage is present.
        private static readonly Func<int> ReadStoreReactorEnergy =
            typeof(ReactorHelper).GetMethod("GetStoreEnergy",ReactorMethods) == null ? null :
            ModReflect.StaticMethod<Func<int>>(typeof(ReactorHelper),"GetStoreEnergy");
        private static readonly Func<GameItem,int> ReadReactorEnergy =
            typeof(ReactorHelper).GetMethod("GetEnergy",ReactorMethods) == null ? null :
            ModReflect.StaticMethod<Func<GameItem,int>>(typeof(ReactorHelper),"GetEnergy");
        private static readonly Action<GameItem,int> RestoreReactorEnergy =
            typeof(ReactorHelper).GetMethod("SetEnergy",ReactorMethods) == null ? null :
            ModReflect.StaticMethod<Action<GameItem,int>>(typeof(ReactorHelper),"SetEnergy");

        internal static bool Supports(string key)
        {
            return key == DoctorKit.Monitor || key == DoctorKit.Monitor3 || key == DoctorKit.Monitor4 ||
                key == DoctorKit.Aed || key == DoctorKit.ManualDefib || key == DoctorKit.Station || CriticalDevice.HasCell(key);
        }

        internal static bool SupportsModules(string key)
        {
            return key == DoctorKit.Monitor4 || key == DoctorKit.ManualDefib || key == DoctorKit.Station;
        }

        internal static bool IsModule(string key)
        {
            return key == Performance || key == Efficiency || key == Quality || key == Overclock ||
                key == CappedCore || key == UncappedCore || key == "system_module_eco" ||
                key == "system_module_streamlining" || key == "system_module_fineness" ||
                key == "system_module_ruined" || key == "system_module_corrupt" ||
                key == "node_small" || key == "node_medium";
        }

        internal static void BuildSockets(GameItem device)
        {
            // Native containers check machine nesting before their item allowlist.
            AllowRackPlacement(device);
            device.onLoaded += AllowRackPlacement;
            var cell = MakePowerSocket(device);
            var powerPanel = MachineHelper.PowerPanel(cell);
            if (device.identifier == DoctorKit.PowerHub)
            {
                // Keep the original socket at storage index zero for saved hubs.
                var panels = new MachineryPanel[HubSocketCount];
                panels[0] = powerPanel;
                for (int i = 1; i < panels.Length; i++) panels[i] = MachineHelper.PowerPanel(MakePowerSocket(device));
                device.SetContentWindow(MachineHelper.CreateMachineryWindow(true,panels));
            }
            else if (SupportsModules(device.identifier))
            {
                // Match the Furnace's expandable seven-column module board.
                var modules = new GameGridInventory("10000010001000001110000010001000001", 7).SetMachineryStyle();
                device.EnableTag("STANDARD_MACHINE_TAG");
                device.SetContentWindow(MachineHelper.CreateMachineryWindow(true, powerPanel,
                    MachineHelper.Panel(Texts.T("Modules"), modules, "modules")));
                MachineHelper.SetupModuleBay(modules, device, null, new[] { "MODULE_TYPE_UNIVERSAL" });
                device.onLoaded += RefreshModulesAfterLoad;
            }
            else if (SaveManager.IsDecoding)
            {
                // SaveManager restores children by storage index, even if all shop shelves
                // are full. Keep index 1 available to decode the player's original pieces.
                var recovery = new GameGridInventory(7, 5).SetMachineryStyle();
                var panel = MachineHelper.Panel(Texts.T("Remove old modules"), recovery, "recovery");
                device.SetContentWindow(MachineHelper.CreateMachineryWindow(true, powerPanel, panel));
                recovery.mayInventoryAddItemFunc = (item, inventory) => false;
                panel.SetHidden(true);
                // The game's unchecked save reader fires add-end after restoring each
                // original item. Regular inventory transfers cannot insert anything.
                recovery.onSlotAddItemEndFunc += (item, inventory, slot) => panel.SetHidden(false);
                recovery.onSlotRemoveItemEndFunc += (item, inventory, slot) => panel.SetHidden(recovery.childItems.Count == 0);
                device.onLoaded += ClearLegacyModuleStats;
            }
            else device.SetContentWindow(MachineHelper.CreateMachineryWindow(true, powerPanel));
            if (device.identifier == DoctorKit.Monitor4)
                device.contentWindow.openCallback += () => device.contentWindow.SetTitle(Texts.T("M4 monitor"));
        }

        private static void AllowRackPlacement(GameItem device) => device.EnableTag(ContainerHelper.NESTABLE_DEVICE_TAG);

        private static GameSlotInventory MakePowerSocket(GameItem device)
        {
            var cell = new GameSlotInventory(2,2,false,false).SetMachineryStyle();
            MachineHelper.SetupBatterySlot(cell, device);
            void RefreshRack(GameItem source,GameInventory inventory,SlotMarker slot)
            {
                DoctorKit.ShowFittedDevice(device.parentInventory?.GetParentItem(),device);
            }
            cell.onSlotAddItemEndFunc += RefreshRack;
            cell.onSlotRemoveItemEndFunc += RefreshRack;
            cell.mayInventoryAddItemFunc = (item, inventory) => CompatibleSource(item) && GeneralHelper.IsItemOwned(item) &&
                (!CurrentConverterHelper.IsCurrentConverter(item) || ConverterIn(device) is not GameItem fitted || fitted == item);
            return cell;
        }

        private static void ClearLegacyModuleStats(GameItem device)
        {
            device.DisableTag("STANDARD_MACHINE_TAG"); // The native bay expansion kit checks this.
            if (!device.IsTag("MACHINE_RECHARGABLE_TAG")) device.EnableTag("MACHINE_RECHARGABLE_TAG");
            device.ModifyTag("IS_RECEIVING_BONUS_FROM_MODULE_BOOL", tag => tag.SetBool(false));
            device.ModifyTag(PerformanceBonus, tag => tag.SetInt(0));
            device.ModifyTag(EfficiencyBonus, tag => tag.SetInt(0));
            device.ModifyTag(QualityBonus, tag => tag.SetInt(0));
        }

        private static void RefreshModulesAfterLoad(GameItem device)
        {
            var modules = MachineHelper.GetModuleInv(device);
            if (modules == null) return;
            // Save decoding inserts children unchecked. Rebuild machine-level
            // data, including for 0.3 saves made with the older module rack.
            if (!device.IsTag("STANDARD_MACHINE_TAG")) device.EnableTag("STANDARD_MACHINE_TAG");
            if (!device.IsTag("MACHINE_RECHARGABLE_TAG")) device.EnableTag("MACHINE_RECHARGABLE_TAG");
            ModuleEffectHelper.ComputeAllModuleTempStat(modules.childItems);
            ModuleHelper.ComputeModuleEffect(modules, null, device);
            ModuleHelper.ApplyBasicModuleEffect(modules, null, device);
        }

        internal static bool GrantStarterCells(PlayerStore store)
        {
            int issued = ModHelper.GetModDataInt(DoctorMod.ModId, GrantKey, 0);
            if (issued < 0) return false;
            // A briefly available build issued a spare at cursor 3. Existing saves
            // keep their inventory and never reissue or reclaim a starting cell.
            for (; issued < StarterDevices.Length; issued++)
            {
                string intended = StarterDevices[issued];
                GameItem cell = PreBuiltItemHelper.EnergyCredit(100);
                ModHelper.SetItemOwnerShip(cell, true);
                bool inserted = InsertStarterCell(DoctorKit.MountedItem(store, intended), cell);
                if (!inserted)
                {
                    foreach (GameItem candidate in DoctorKit.StockItems())
                    {
                        if (candidate.identifier == intended && InsertStarterCell(candidate, cell))
                        {
                            inserted = true;
                            break;
                        }
                    }
                }
                if (!inserted && !DoctorKit.PlaceInStock(cell))
                {
                    GraphUtils.DestroyIfUnplaced(cell, null);
                    return false;
                }
                ModHelper.SetModDataInt(DoctorMod.ModId, GrantKey, issued + 1);
            }
            return true;
        }

        private static bool InsertStarterCell(GameItem device, GameItem cell)
        {
            GameSlotInventory socket = device == null ? null : MachineHelper.GetBatterySlot(device);
            return socket != null && socket.childItem == null && DoctorKit.TryPlace(socket, cell);
        }

        private static bool CompatibleCell(GameItem item)
        {
            return item != null && item.IsTag("power_source_item") && item.GetTagReadonly(MaxEnergyTag).GetInt() > 0;
        }

        private static bool IsRated(GameItem item) => item != null && HypertechBatteryHelper.IsHypertechBattery(item);

        private static bool CompatibleSource(GameItem item) => CompatibleCell(item) || IsRated(item) || CurrentConverterHelper.IsCurrentConverter(item);

        private static GameItem Device(PlayerStore store, string key)
        { return Supports(key) ? DoctorKit.MountedItem(store, key) : null; }

        private static GameItem Source(GameItem device,int index)
        {
            GameItem cell = PowerSocket(device,index)?.childItem;
            return CompatibleSource(cell) && GeneralHelper.IsItemOwned(cell) ? cell : null;
        }

        private static GameItem Hub(GameItem device) =>
            device != null && device.identifier != DoctorKit.PowerHub ? DoctorKit.FittedAlongside(device,DoctorKit.PowerHub) : null;

        private static GameGridInventory ModuleBay(GameItem device)
        {
            return device != null && SupportsModules(device.identifier) ? MachineHelper.GetModuleInv(device) : null;
        }

        // An integer unit drawn by another native machine remains a whole unit.
        // Clinic change is carried in the physical cell's saved tag at 0.001 resolution.
        private static int StoredMilli(GameItem cell)
        {
            if (!CompatibleCell(cell)) return 0;
            int whole = PowerHelper.GetAvailableEnergyFromItem(cell, false);
            int max = cell.GetTagReadonly(MaxEnergyTag).GetInt();
            int change = cell.IsTag(EnergyRemainder)
                ? Math.Max(0, Math.Min(999, cell.GetTagReadonly(EnergyRemainder).GetInt())) : 0;
            // The native Recharger adds whole units. A partially charged cell
            // retains its fraction until the native host reaches its capacity.
            if (whole >= max && change > 0)
            {
                change = 0;
                KeepChange(cell, 0);
            }
            return Math.Min(max * 1000, whole * 1000 + change);
        }

        internal readonly struct Supply
        {
            private readonly PlayerStore store;
            private readonly GameItem device, hub;

            internal Supply(PlayerStore store,GameItem device)
            {
                this.store = store;
                this.device = device;
                hub = Hub(device);
            }

            private GameItem Shared() =>
                hub != null && hub.parentInventory == device.parentInventory && DoctorKit.StaysFitted(hub) ? hub : null;

            private GameItem Local() => DoctorKit.StaysFitted(device) ? device : null;

            private GameItem Preferred(GameItem shared,out GameItem externalSource)
            {
                GameItem local = Local();
                double cost = AdjustedEnergy(device,1);
                GameItem ratedBank=CoveringRatedBank(shared,local,cost,out externalSource);
                if (ratedBank!=null) return ratedBank;
                if (HasActiveSource(shared,cost,out externalSource)) return shared;
                if (HasActiveSource(local,cost,out externalSource)) return local;
                GameItem source = BankCapacity(local) > 0 || ConverterIn(local) != null || RatedIn(local) != null ? local : shared;
                externalSource = BankCapacity(source) > 0 ? null : ConverterIn(source) ?? RatedIn(source);
                return source;
            }

            private bool HasActiveSource(GameItem source,double cost,out GameItem externalSource)
            {
                bool charged = BankChargeMilli(source) > 0;
                externalSource = charged ? null : ConverterIn(source);
                return charged || externalSource != null && SourceIssue(store,externalSource,cost) == null;
            }

            internal double Charge
            {
                get
                {
                    GameItem source = Preferred(Shared(),out GameItem externalSource);
                    return externalSource != null ? 0 : BankChargeMilli(source) / 1000.0;
                }
            }
            internal int Capacity
            {
                get
                {
                    GameItem source = Preferred(Shared(),out GameItem externalSource);
                    return externalSource != null ? 0 : BankCapacity(source);
                }
            }
            internal int Identity
            {
                get
                {
                    GameItem source = Preferred(Shared(),out GameItem externalSource);
                    return externalSource?.GetUniqueID() ?? BankIdentity(source);
                }
            }
            internal int IdentityFor(double units)
            {
                GameItem source = ActionSource(AdjustedEnergy(device,units),out GameItem externalSource,out _);
                return externalSource?.GetUniqueID() ?? BankIdentity(source);
            }
            internal bool IsConverter
            {
                get { Preferred(Shared(),out GameItem source); return CurrentConverterHelper.IsCurrentConverter(source); }
            }
            internal int RatedOutput
            {
                get { Preferred(Shared(),out GameItem source); return IsRated(source) ? HypertechBatteryHelper.GetOutput(source) : -1; }
            }
            internal bool IsShared
            {
                get
                {
                    GameItem shared = Shared();
                    return shared != null && shared == Preferred(shared,out _);
                }
            }

            internal string Issue(double units = 0)
            {
                double cost = AdjustedEnergy(device,units);
                if (units == 0)
                {
                    GameItem source = Preferred(Shared(),out GameItem externalSource);
                    return externalSource == null && BankCapacity(source) > 0 ? null : SourceIssue(store,externalSource,0);
                }
                ActionSource(cost,out _,out string issue);
                return issue;
            }

            private GameItem ActionSource(double cost,out GameItem externalSource,out string issue)
            {
                GameItem shared = Shared();
                GameItem local = Local();
                GameItem ratedBank=CoveringRatedBank(shared,local,cost,out externalSource);
                if (ratedBank!=null) { issue=null; return ratedBank; }
                string sharedIssue = BankIssue(store,shared,cost,out externalSource);
                if (sharedIssue == null) { issue = null; return shared; }
                issue = BankIssue(store,local,cost,out externalSource);
                if (issue == null) return local;
                if (issue == NeedCell) issue = sharedIssue;
                return null;
            }
        }

        private static string BankIssue(PlayerStore store,GameItem source,double cost,out GameItem externalSource)
        {
            externalSource = null;
            if (!(cost > 0)) return NeedCell;
            if (TryDebit(BankChargeMilli(source),cost,out _)) return null;
            externalSource = ConverterIn(source);
            string issue = SourceIssue(store,externalSource ?? RatedIn(source),cost);
            if (issue != null) externalSource = null;
            return issue;
        }

        private static string SourceIssue(PlayerStore store,GameItem source,double cost)
        {
            if (source == null) return NeedCell;
            if (IsRated(source)) return cost==0 || CanRunRated(source,cost) ? null : AboveOutput;
            if (!CurrentConverterHelper.IsOn(source)) return ConverterOff;
            if (CurrentConverterHelper.IsBlackedOut()) return ConverterBlackout;
            if (CurrentConverterHelper.isNightCycle && !CurrentConverterHelper.IsServiceActive()) return ConverterNightService;
            if (cost == 0) return null;
            int draw = WholeDraw(cost);
            return draw > 0 && store == PlayerStore.Instance && PowerHelper.CanDrawPowerSource(source,draw)
                ? null : ConverterCredit;
        }

        internal static Supply ReadSupply(PlayerStore store,string key) => new Supply(store,Device(store,key));
        public static double Charge(PlayerStore store,string key) => ReadSupply(store,key).Charge;
        public static int BatteryIdentity(PlayerStore store,string key) => ReadSupply(store,key).Identity;
        public static int MaxCharge(PlayerStore store,string key) => ReadSupply(store,key).Capacity;
        public static bool Ready(PlayerStore store, string key)
        {
            int credits = store == null ? 0 : store.playerCash;
            return TryReserve(store,key,4,2,ref credits);
        }
        public static bool MonitorReady(PlayerStore store, string key)
        {
            int credits = store == null ? 0 : store.playerCash;
            return TryReserve(store,key,1,4,ref credits);
        }

        internal static bool UsesConverter(PlayerStore store,string key) => ReadSupply(store,key).IsConverter;

        internal static string SupplyIssue(PlayerStore store,string key,double units = 0) => ReadSupply(store,key).Issue(units);

        internal static bool TryReserve(PlayerStore store, string key, double units, int uses, ref int credits)
        {
            var reservation = new Reservation(store,credits);
            if (!reservation.TryAdd(key,units,uses)) return false;
            credits = reservation.Credits;
            return true;
        }

        internal readonly struct Draw
        {
            internal readonly string Key;
            internal readonly double Units;
            internal readonly int Uses;

            internal Draw(string key,double units,int uses)
            {
                Key = key;
                Units = units;
                Uses = uses;
            }
        }

        internal static bool CanRunInAnyOrder(PlayerStore store,IReadOnlyList<Draw> draws)
        {
            var sharedCosts = new Dictionary<GameItem,double>();
            foreach (Draw draw in draws)
            {
                GameItem device = Device(store,draw.Key);
                GameItem shared = Hub(device);
                if (shared == null) continue;
                sharedCosts.TryGetValue(shared,out double previous);
                double cost = AdjustedEnergy(device,draw.Units);
                sharedCosts[shared] = previous + (CoveringRatedBank(shared,device,cost,out _)!=null ? 0 : cost * draw.Uses);
            }

            bool foundSharedConverter = false;
            if (Forecast(useGrid: true)) return true;
            // An underfunded hub can spend Credits before a grid-dependent device gets its turn.
            // A second forecast is safe only if every operation can also run without those Credits.
            return foundSharedConverter && Forecast(useGrid: false);

            bool Forecast(bool useGrid)
            {
                var reservation = new Reservation(store,useGrid ? store.playerCash : 0,useReactor: useGrid);
                bool complete = true;
                foreach (Draw draw in draws)
                {
                    GameItem device = Device(store,draw.Key);
                    GameItem shared = Hub(device);
                    double cost = AdjustedEnergy(device,draw.Units);
                    if (device != null && draw.Uses>0 && CoveringRatedBank(shared,device,cost,out _)!=null) continue;
                    // A bank must be able to cover the entire forecast in any order.
                    bool sharedCells = shared != null && TryDebit(BankChargeMilli(shared),
                        Math.Round(sharedCosts[shared],3,MidpointRounding.AwayFromZero),out _);
                    bool grid = !sharedCells && SourceIssue(store,ConverterIn(shared),cost) == null;
                    foundSharedConverter |= grid;
                    if (!reservation.TryAdd(draw.Key,draw.Units,draw.Uses,
                        useHub: sharedCells || useGrid && grid,requireShared: useGrid && grid,useSharedCells: sharedCells))
                        complete = false;
                }
                return complete && reservation.CoversAnyConverterOrder;
            }
        }

        // Keep a temporary balance per machine's socket bank. All devices fed by the hub
        // share that one balance, while all native converters share Credits and reactor kJ.
        internal sealed class Reservation
        {
            private readonly PlayerStore store;
            private readonly Dictionary<GameItem,int> cells = new Dictionary<GameItem,int>();
            private readonly int startingCredits, startingReactorEnergy;
            private GridReserve grid;
            internal int Credits => grid.Credits;

            internal Reservation(PlayerStore store,int credits,bool useReactor = true)
            {
                this.store = store;
                startingCredits = credits;
                startingReactorEnergy = useReactor ? StoreReactorEnergy(store) : 0;
                grid = new GridReserve { Credits=credits, ReactorEnergy=startingReactorEnergy, LowestRate=float.PositiveInfinity };
            }

            // A cheaper draw can consume kJ before an expensive one. Count only the minimum
            // guaranteed credit saving when some planned grid draws will still need cash.
            internal bool CoversAnyConverterOrder => startingReactorEnergy == 0 || Credits == startingCredits || grid.UniformDraw > 0 ||
                grid.FullPrice - Math.Floor((startingReactorEnergy-grid.ReactorEnergy)*(double)grid.LowestRate) <= startingCredits;

            private struct GridReserve
            {
                internal int Credits, ReactorEnergy, UniformDraw;
                internal long FullPrice;
                internal float LowestRate;
            }

            internal bool TryAdd(string key,double units,int uses = 1,bool useHub = true,bool requireShared = false,bool useSharedCells = true)
            {
                GameItem device = Device(store,key);
                if (device == null || uses <= 0) return false;
                double cost = AdjustedEnergy(device,units);
                if (!(cost > 0)) return false;
                GameItem shared = useHub ? Hub(device) : null;
                if (CoveringRatedBank(shared,requireShared ? null : device,cost,out _)!=null) return true;
                int sharedLeft = useSharedCells ? Remaining(shared) : 0, localLeft = Remaining(device);
                GameItem sharedConverter = ConverterIn(shared), localConverter = ConverterIn(device);
                var gridLeft = grid;
                for (int i=0; i<uses; i++)
                {
                    if (ReserveDraw(sharedConverter,cost,ref sharedLeft,ref gridLeft)) continue;
                    if (requireShared || !ReserveDraw(localConverter,cost,ref localLeft,ref gridLeft)) return false;
                }
                if (shared != null && useSharedCells) cells[shared] = sharedLeft;
                cells[device] = localLeft;
                grid = gridLeft;
                return true;
            }

            private bool ReserveDraw(GameItem converter,double cost,ref int bankLeft,ref GridReserve gridLeft)
            {
                if (TryDebit(bankLeft,cost,out int remaining))
                {
                    bankLeft = remaining;
                    return true;
                }
                if (SourceIssue(store,converter,cost) != null) return false;
                if (CurrentConverterHelper.isNightCycle) return true;
                int draw = WholeDraw(cost), fromReactor = Math.Min(draw,gridLeft.ReactorEnergy);
                float rate = CurrentConverterHelper.GetRate(converter);
                int price = CurrentConverterHelper.ToCredits(draw-fromReactor,rate);
                if (price < 0 || price > gridLeft.Credits) return false;
                gridLeft.Credits -= price;
                gridLeft.ReactorEnergy -= fromReactor;
                gridLeft.FullPrice += CurrentConverterHelper.ToCredits(draw,rate);
                if (gridLeft.UniformDraw == 0) gridLeft.UniformDraw = draw;
                else if (gridLeft.UniformDraw != draw || gridLeft.LowestRate != rate) gridLeft.UniformDraw = -1;
                gridLeft.LowestRate = Math.Min(gridLeft.LowestRate,rate);
                return true;
            }

            private int Remaining(GameItem bank) =>
                bank == null ? 0 : cells.TryGetValue(bank,out int balance) ? balance : BankChargeMilli(bank);
        }

        private static int WholeDraw(double units)
        {
            // Native grid and generator calls take whole units. Stored cells retain exact change.
            return units > 0 && units <= int.MaxValue ? (int)Math.Ceiling(units) : 0;
        }

        public static double EnergyCost(PlayerStore store, string key, double baseUnits)
        {
            return AdjustedEnergy(Device(store, key), baseUnits);
        }

        private static double AdjustedEnergy(GameItem device, double baseUnits)
        {
            // Use the furnace's percentage calculation at hundredth-unit scale.
            // A fully efficient grid still needs power to perform work.
            double percent = Math.Max(1, 100.0 - Stat(device, EfficiencyBonus));
            return Math.Round(baseUnits * percent / 100.0, 3, MidpointRounding.AwayFromZero);
        }

        public static bool TrySpendEnergy(PlayerStore store, string key, double units)
        {
            GameItem device = Device(store, key);
            double cost = AdjustedEnergy(device,units);
            if (!DrawForOperation(store,device,cost,false,out _)) return false;
            NotifyMachineAction(device);
            return true;
        }

        internal static bool TryRunPoweredOperation(PlayerStore store,string key,double units,Func<bool> commit)
        {
            if (commit == null) return false;
            GameItem device = Device(store,key);
            double cost = AdjustedEnergy(device,units);
            if (!DrawForOperation(store,device,cost,true,out Action refund)) return false;

            bool accepted = false;
            try { accepted = commit(); }
            finally { if (!accepted) refund(); }
            if (!accepted) return false;
            NotifyMachineAction(device);
            return true;
        }

        private static bool DrawForOperation(PlayerStore store,GameItem device,double cost,bool reversible,out Action refund)
        {
            refund = null;
            if (device == null || !(cost > 0)) return false;
            var shared = Hub(device);
            int draw = WholeDraw(cost);
            if (CoveringRatedBank(shared,device,cost,out var rated)!=null && PowerHelper.DrawPowerSource(rated,draw))
            {
                refund = NoRefund;
                return true;
            }
            return DrawStoredOrGrid(store,shared,cost,reversible,out refund) ||
                DrawStoredOrGrid(store,device,cost,reversible,out refund);
        }

        private static void NoRefund() { }

        private static bool DrawStoredOrGrid(PlayerStore store,GameItem device,double cost,bool reversible,out Action refund)
        {
            refund=null;
            if (device==null) return false;
            if (DrawCellBank(device,cost,out refund)) return true;
            GameItem converter = ConverterIn(device);
            int draw = WholeDraw(cost);
            if (converter == null || draw == 0 || store != PlayerStore.Instance) return false;
            int before = store.playerCash;
            var reactors = reversible && StoreReactorEnergy(store)>0 ? SnapshotReactors() : null;
            if (!PowerHelper.DrawPowerSource(converter,draw)) return false;
            if (!reversible) return true;
            int paid = before - store.playerCash;
            if (reactors != null)
                for (int i=0; i<reactors.Count; i++)
                {
                    var (item,charge) = reactors[i];
                    reactors[i] = (item,charge-ReadReactorEnergy(item));
                }
            refund = () =>
            {
                store.playerCash += paid;
                if (reactors == null) return;
                foreach (var (item,spent) in reactors)
                    if (spent>0) RestoreReactorEnergy(item,ReadReactorEnergy(item)+spent);
            };
            return true;
        }

        private static int StoreReactorEnergy(PlayerStore store) => store != null && store == PlayerStore.Instance &&
            !CurrentConverterHelper.isNightCycle ? ReadStoreReactorEnergy?.Invoke() ?? 0 : 0;

        private static List<(GameItem Item,int Charge)> SnapshotReactors()
        {
            if (EmporiumEntry.Instance == null || ReadReactorEnergy == null || RestoreReactorEnergy == null) return null;
            var reactors = new List<(GameItem,int)>();
            foreach (var item in EmporiumEntry.Instance.GetAllItems())
                if (ReactorHelper.IsReactor(item) && GeneralHelper.IsItemOwned(item))
                {
                    int charge = ReadReactorEnergy(item);
                    if (charge>0) reactors.Add((item,charge));
                }
            return reactors;
        }

        private static void NotifyMachineAction(GameItem device)
        {
            var modules = ModuleBay(device);
            if (modules != null && modules.childItems.Count > 0) MachineHelper.OnMachineActioned(device, modules);
        }

        internal static bool TryDebit(int availableMilli, double units, out int left)
        {
            left = availableMilli;
            if (double.IsNaN(units) || double.IsInfinity(units) || units <= 0 || units > availableMilli / 1000.0) return false;
            double milli = units * 1000;
            int cost = (int)Math.Round(milli);
            if (cost <= 0 || Math.Abs(milli - cost) > .00001) return false;
            left -= cost;
            return true;
        }

        private static void KeepChange(GameItem cell, int milli)
        {
            cell.ModifyTag(EnergyRemainder, tag => tag.SetInt(milli).SetEnabled(milli != 0));
        }

        private static int Stat(GameItem device, string tag)
        {
            return device != null && SupportsModules(device.identifier) ? device.GetTagReadonly(tag).GetInt() : 0;
        }
        public static int PerformancePercent(PlayerStore store, string key) { return Stat(Device(store,key), PerformanceBonus); }
        public static int EfficiencyPercent(PlayerStore store, string key) { return Stat(Device(store,key), EfficiencyBonus); }
        public static int QualityPercent(PlayerStore store, string key) { return Stat(Device(store,key), QualityBonus); }
        public static int ModuleCount(PlayerStore store, string key)
        {
            var bay = ModuleBay(Device(store, key));
            return bay == null ? 0 : bay.childItems.Count;
        }
        public static string ModuleName(PlayerStore store, string key, int index)
        {
            var bay = ModuleBay(Device(store, key));
            if (bay == null || index < 0) return "";
            var items = bay.childItems;
            return index < items.Count ? items[index].name : "";
        }

        public static int Identity(PlayerStore store, string key)
        {
            GameItem device = Device(store, key);
            if (device == null) return 0;
            unchecked
            {
                int hash = device.GetUniqueID();
                hash = hash * 397 ^ BankIdentity(device,includeConverter:true);
                int shared = BankIdentity(Hub(device),includeConverter:true);
                if (shared != 0) hash = hash * 397 ^ shared;
                var bay = ModuleBay(device);
                if (bay != null)
                    foreach (GameItem fitted in bay.childItems) hash = hash * 397 ^ fitted.GetUniqueID();
                return hash;
            }
        }

        private static bool AvailablePart(GameItem item)
        {
            GameInventory grid = item.parentInventory;
            if (grid == null) return false;
            GameItem owner = grid.GetParentItem();
            if (owner == null) return true;
            // An installed component in another native machine cannot be
            // borrowed merely because that machine is in the same shop.
            for (int i=0; i<SocketCount(owner); i++)
                if (grid == PowerSocket(owner,i)) return false;
            return !MachineHelper.IsModuleBay(grid);
        }

        public static bool HasStockPart(PlayerStore store, string part)
        {
            if (store == null || EmporiumEntry.Instance == null || (part != Battery && !IsModule(part))) return false;
            foreach (GameItem item in DoctorKit.StockItems())
                if ((part == Battery ? CompatibleCell(item) || IsRated(item) : item.identifier == part) && AvailablePart(item)) return true;
            return false;
        }

        public static bool FitBattery(PlayerStore store, string key)
        {
            GameItem device = Device(store, key);
            GameSlotInventory slot = null;
            for (int i=0; i<SocketCount(device); i++)
            {
                var candidate = PowerSocket(device,i);
                if (candidate == null || candidate.childItem != null) continue;
                slot = candidate;
                break;
            }
            if (slot == null) return false;
            GameItem best = null;
            GameItem rated = null;
            int bestCharge = -1;
            foreach (GameItem item in DoctorKit.StockItems())
            {
                if (IsRated(item) && AvailablePart(item) && GeneralHelper.IsItemOwned(item))
                {
                    if (rated==null || HypertechBatteryHelper.GetOutput(item)>HypertechBatteryHelper.GetOutput(rated)) rated=item;
                    continue;
                }
                if (!CompatibleCell(item) || !AvailablePart(item)) continue;
                int charge = StoredMilli(item);
                if (charge > bestCharge) { bestCharge = charge; best = item; }
            }
            GameItem choice = bestCharge>0 ? best : rated ?? best;
            return choice != null && DoctorKit.TryPlace(slot,choice);
        }

        public static bool RemoveBattery(PlayerStore store, string key)
        {
            GameItem device = Device(store,key);
            for (int i=0; i<SocketCount(device); i++)
            {
                var cell = Source(device,i);
                if (cell != null) return DoctorKit.PlaceInStock(cell);
            }
            return false;
        }


    }
}
