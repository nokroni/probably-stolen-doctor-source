using System;
using System.Collections.Generic;
using System.Text;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorNightDesk
    {
        private const string ShelfKey = "shelf-lots-v2", PreviousShelfKey = "shelf-lots-v1";
        private const string SterileKit = "doctor_sterile_kit", Topical = "topical_bandage_item";
        // All dispensing stock follows its regular supplier's license grade. A reserved
        // restricted allocation and the clinic-only manufacturing products stay separate.
        // Each product has a permanent column range on its shelf. Keep the stock ledger's
        // original order so reopening a saved night does not change its assortment.
        private enum ShelfRow { Dressings, Medicines, Resuscitation }
        private static readonly (string Item,int Target,int Grade,ShelfRow Row,int X,int Width)[] ShelfGoods = {
            (Dressing,4,1,ShelfRow.Dressings,0,2), (Hemostatic,3,1,ShelfRow.Dressings,2,2),
            (Topical,2,1,ShelfRow.Dressings,4,2), (Antibiotic,3,1,ShelfRow.Medicines,0,4),
            (DoctorSupplies.Syringe,4,1,ShelfRow.Dressings,6,2), ("doctor_painease",2,1,ShelfRow.Medicines,4,3),
            ("doctor_broadguard",3,1,ShelfRow.Medicines,7,4), ("doctor_glucorescue",2,1,ShelfRow.Resuscitation,0,2),
            ("doctor_clearflow",3,1,ShelfRow.Resuscitation,2,2), ("doctor_pulselift",2,1,ShelfRow.Resuscitation,4,2),
            (SterileKit,3,3,ShelfRow.Dressings,8,2), (DoctorKit.Blood,2,3,ShelfRow.Resuscitation,6,4),
            (DoctorSupplies.Heparin,2,DoctorSupplies.HeparinSaleGrade,ShelfRow.Medicines,11,3),
            (DoctorKit.BlueBlood,2,4,ShelfRow.Resuscitation,10,4), ("doctor_capture_cassette",2,4,ShelfRow.Dressings,10,2),
            ("doctor_finger_coupler",2,4,ShelfRow.Dressings,12,2)
        };

        private sealed class NightShelf
        {
            internal readonly int Day;
            internal readonly StockPressure Pressure;
            internal readonly List<(string Item,int Left)> Lots = new();
            internal NightShelf(int day,StockPressure pressure) { Day=day; Pressure=pressure; }
            internal bool TryRemove(IReadOnlyDictionary<string,int> basket)
            {
                if (basket==null || basket.Count==0) return false;
                foreach (var line in basket)
                {
                    int index=Lots.FindIndex(lot=>lot.Item==line.Key);
                    if (index<0 || line.Value<=0 || line.Value>Lots[index].Left) return false;
                }
                for (int i=0;i<Lots.Count;i++)
                {
                    var lot=Lots[i];
                    if (basket.TryGetValue(lot.Item,out int sold)) Lots[i]=(lot.Item,lot.Left-sold);
                }
                return true;
            }

            internal string Encode()
            {
                var text=new StringBuilder().Append(Day).Append('|').Append((int)Pressure);
                foreach (var lot in Lots) text.Append('|').Append(lot.Item).Append(',').Append(lot.Left);
                return text.ToString();
            }
        }

        // True means this receipt belongs to today. A null shelf then identifies
        // a damaged receipt: issuing a replacement could resell a paid unit.
        private static bool ReadShelf(string saved,int day,int maxLines,out NightShelf shelf)
        {
            shelf=null;
            var fields=saved.Split('|');
            if (!int.TryParse(fields[0],out int savedDay) || savedDay!=day) return false;
            if (fields.Length<2 || fields.Length>maxLines+2 || !int.TryParse(fields[1],out int pressure) ||
                pressure<0 || pressure>(int)StockPressure.Surplus) return true;
            var restored=new NightShelf(day,(StockPressure)pressure);
            var distinct=new HashSet<string>();
            for (int i=2;i<fields.Length;i++)
            {
                var lot=fields[i].Split(',');
                if (lot.Length!=2 || !Array.Exists(ShelfGoods,g=>g.Item==lot[0]) || !distinct.Add(lot[0]) ||
                    !int.TryParse(lot[1],out int left) || left<0 || left>6) return true;
                restored.Lots.Add((lot[0],left));
            }
            shelf=restored;
            return true;
        }

        private static NightShelf DailyShelf(PlayerStore store,int day)
        {
            var empty=new NightShelf(day,StockPressure.Ordinary);
            if (store==null || store!=DoctorRack.ActiveStore) return empty;
            if (ReadShelf(Saved(ShelfKey),day,ShelfGoods.Length,out var shelf)) return shelf ?? empty;
            if (DeskClosed()) return empty;
            if (ReadShelf(Saved(PreviousShelfKey),day,4,out shelf))
            {
                if (shelf==null) return empty;
            }
            else if (Number("shelf-day")==day || Number("shelf-claimed")==day)
            {
                int pressure=Number("shelf-pressure");
                if (pressure<0 || pressure>(int)StockPressure.Surplus) return empty;
                shelf=new NightShelf(day,(StockPressure)pressure);
                string item=Saved("shelf-item");
                if (item=="" && shelf.Pressure==StockPressure.Shortage) item=Dressing;
                if (Array.Exists(ShelfGoods,g=>g.Item==item))
                    shelf.Lots.Add((item,Number("shelf-claimed")==day ? 0 : 1));
                else if (item!="" || Number("shelf-claimed")==day) return empty;
            }
            else shelf=new NightShelf(day,MarketPressure());
            int grade=DoctorRack.Tier;
            foreach (var good in ShelfGoods)
            {
                // The original order and balances include sold-out rows. Append only
                // previously unoffered products on the first visit after upgrading.
                if (grade<good.Grade || shelf.Lots.Exists(lot=>lot.Item==good.Item) || Quote(good.Item)<=0) continue;
                int ordinary=1+Math.Max(0,good.Target-DoctorSupplies.NightShelfUnits(good.Item));
                int quantity=shelf.Pressure==StockPressure.Shortage ? Math.Max(1,ordinary/2) :
                    shelf.Pressure==StockPressure.Surplus ? ordinary+1 : ordinary;
                shelf.Lots.Add((good.Item,quantity));
            }
            Saved(ShelfKey,shelf.Encode());
            return shelf;
        }
    }
}
