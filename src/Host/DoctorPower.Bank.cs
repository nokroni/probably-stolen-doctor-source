using System;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorPower
    {
        internal const int HubSocketCount = 4;

        private static int SocketCount(GameItem device) => device == null ? 0 :
            device.identifier == DoctorKit.PowerHub ? HubSocketCount : 1;

        private static GameSlotInventory PowerSocket(GameItem device,int index) => device == null ? null :
            MachineHelper.GetBodyStorage(device,index) as GameSlotInventory;

        private static GameItem ConverterIn(GameItem device)
        {
            for (int i=0; i<SocketCount(device); i++)
            {
                GameItem item = Source(device,i);
                if (CurrentConverterHelper.IsCurrentConverter(item)) return item;
            }
            return null;
        }

        // Each generator supplies one complete native draw. Installing a second one
        // does not sum the two ratings, nor does a generator join a stored-cell bank.
        private static GameItem RatedIn(GameItem device)
        {
            GameItem best = null;
            int highest = -1;
            for (int i=0;i<SocketCount(device);i++)
            {
                var item = Source(device,i);
                if (!IsRated(item)) continue;
                int output = HypertechBatteryHelper.GetOutput(item);
                if (output<=highest) continue;
                best = item;
                highest = output;
            }
            return best;
        }

        private static bool CanRunRated(GameItem item,double cost)
        {
            int draw = WholeDraw(cost);
            return item != null && draw>0 && PowerHelper.CanDrawPowerSource(item,draw);
        }

        private static GameItem CoveringRatedBank(GameItem shared,GameItem local,double cost,out GameItem unit)
        {
            unit=RatedIn(shared);
            if (CanRunRated(unit,cost)) return shared;
            unit=RatedIn(local);
            if (CanRunRated(unit,cost)) return local;
            unit=null;
            return null;
        }

        private static int BankCapacity(GameItem device)
        {
            int capacity = 0;
            for (int i=0; i<SocketCount(device); i++)
            {
                GameItem item = Source(device,i);
                if (CompatibleCell(item)) capacity += item.GetTagReadonly(MaxEnergyTag).GetInt();
            }
            return capacity;
        }

        private static int BankChargeMilli(GameItem device)
        {
            int amount = 0;
            for (int i=0; i<SocketCount(device); i++) amount += StoredMilli(Source(device,i));
            return amount;
        }

        private static int BankIdentity(GameItem device,bool includeConverter = false)
        {
            int token = 0;
            for (int i=0; i<SocketCount(device); i++)
            {
                GameItem source = Source(device,i);
                if (source == null || !includeConverter && !CompatibleCell(source)) continue;
                token = unchecked(token * 397 ^ source.GetUniqueID());
            }
            return token;
        }

        private static bool DrawCellBank(GameItem device,double cost,out Action refund)
        {
            refund = null;
            var cells = new CellDebit[SocketCount(device)];
            int available = 0;
            for (int i=0; i<cells.Length; i++)
            {
                GameItem cell = Source(device,i);
                int amount = StoredMilli(cell);
                cells[i] = new CellDebit { Item = cell, Before = amount, After = amount };
                available += amount;
            }
            if (!TryDebit(available,cost,out int unused)) return false;
            DivideDraw(cells,available-unused);

            try
            {
                foreach (var cell in cells)
                {
                    if (cell.Before == cell.After) continue;
                    int whole = cell.Before / 1000 - cell.After / 1000;
                    if (whole > 0 && !PowerHelper.DrawPowerSource(cell.Item,whole))
                    {
                        Restore();
                        return false;
                    }
                    KeepChange(cell.Item,cell.After % 1000);
                }
            }
            catch
            {
                Restore();
                throw;
            }
            refund = Restore;
            return true;

            void Restore()
            {
                foreach (var cell in cells)
                {
                    if (cell.Before == cell.After) continue;
                    PowerHelper.SetPowerSourceAt(cell.Item,cell.Before / 1000);
                    KeepChange(cell.Item,cell.Before % 1000);
                }
            }
        }

        private static void DivideDraw(CellDebit[] cells,int amount)
        {
            while (amount > 0)
            {
                int count = 0, smallest = int.MaxValue, total = 0;
                foreach (var cell in cells)
                {
                    if (cell.After == 0) continue;
                    count++;
                    smallest = Math.Min(smallest,cell.After);
                    total += cell.After;
                }
                int share = amount / count;
                if (smallest <= share)
                {
                    // Exhaust cells that cannot cover a full share, then divide the rest again.
                    for (int i=0; i<cells.Length; i++)
                    {
                        if (cells[i].After > share) continue;
                        amount -= cells[i].After;
                        cells[i].After = 0;
                    }
                    continue;
                }
                int remainder = amount % count;
                // The bank balance advances the rounding offset on repeat draws.
                int offset = total % count, rank = 0;
                for (int i=0; i<cells.Length; i++)
                {
                    if (cells[i].After == 0) continue;
                    cells[i].After -= share;
                    if ((rank - offset + count) % count < remainder) cells[i].After--;
                    rank++;
                }
                return;
            }
        }

        private struct CellDebit
        {
            internal GameItem Item;
            internal int Before, After;
        }
    }
}
