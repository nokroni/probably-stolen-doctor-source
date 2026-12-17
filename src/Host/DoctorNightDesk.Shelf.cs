using System;
using System.Collections.Generic;
using System.Text;
using ProbablyStolenDoctor.Clinic;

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

        internal static bool RareSupply(string id) => id is DoctorKit.BlueBlood or "doctor_capture_cassette" or "doctor_finger_coupler";
        internal static string RareLot(string run,int day,int market)
        {
            var random=new Random(ClinicSession.ReferralSeed(day,run+"/relief-lots"));
            if (random.Next(100)>=(market>0 ? 10 : market<0 ? 50 : 30)) return null;
            return random.Next(3) switch {0=>DoctorKit.BlueBlood,1=>"doctor_capture_cassette",_=>"doctor_finger_coupler"};
        }
        internal static string AvailableRareLot(string run,int day)
        {
            if (Number("supplier-rare-day")==day ||
                (ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.supplier-stock-day",0)==day &&
                Array.Exists(ModHelper.GetModData(DoctorMod.ModId,"clinic.supplier-stock","").Split('|'),RareSupply)) ||
                Saved(ShelfKey).StartsWith(day+"|",StringComparison.Ordinal)) return null;
            var pressure=MarketPressure();
            return RareLot(run,day,pressure==StockPressure.Shortage ? 1 : pressure==StockPressure.Surplus ? -1 : 0);
        }
        internal static void MarkDayLot(int day) => Number("supplier-rare-day",day);

        internal static Dictionary<string,int> ExpectedStock(int day)
        {
            var stock=new Dictionary<string,int>();
            void Need(string item) => stock[item]=stock.TryGetValue(item,out int n) ? n+1 : 1;
            foreach (string field in new[]{"clinic.dispatch-seed","clinic.area-dispatch-seed"})
            {
                if (field=="clinic.dispatch-seed" && DoctorHost.OrderedDispatch==0) continue;
                int due=ModHelper.GetModDataInt(DoctorMod.ModId,field.Replace("-seed","-due"),0);
                if (due>day+2) continue;
                int seed=ModHelper.GetModDataInt(DoctorMod.ModId,field,0);
                if (seed==0) continue;
                int chart=CriticalCatalog.IndexForSeed(seed);
                if (chart<0 || chart>CriticalCatalog.DoubleShift) continue;
                var kit=new HashSet<string>();
                if (CriticalCatalog.Get(chart).Has(Care.Repair|Care.ChestRepair)) kit.Add(SterileKit);
                if (CriticalCatalog.Get(chart).Has(Care.Wound)) kit.Add(Dressing);
                foreach (string key in CriticalCatalog.RequiredStock(chart))
                {
                    if (SponsoredSeed(day)==seed && SponsoredDrug(seed)==key) continue;
                    kit.Add(key switch { "redblood"=>DoctorKit.Blood,"sterile" or "pleuraldrain"=>SterileKit,
                        "blueblood"=>DoctorKit.BlueBlood, "heparin"=>DoctorSupplies.Heparin, _=>"doctor_"+key });
                    if (key is "broadguard" or "glucorescue" or "clearflow" or "pulselift") Need(DoctorSupplies.Syringe);
                }
                foreach (string id in kit) Need(id);
            }
            if (DoctorSentinel.Get("mara.appointment")>0 && DoctorSentinel.Get("mara.appointment")<=day+2 && DoctorSentinel.Get("mara.cured")==0) Need(SterileKit);
            return stock;
        }

        internal static string BookingNeeds(int day)
        {
            var lines=new List<string>();
            foreach (var pair in ExpectedStock(day))
            {
                int have=DoctorSupplies.NightShelfUnits(pair.Key);
                if (have>=pair.Value) continue;
                string name=pair.Key switch {
                    SterileKit=>"Sterile kit", DoctorKit.Blood=>"Blood Bag",DoctorKit.BlueBlood=>"Blue Blood",
                    Dressing=>"Basic Bandage",DoctorSupplies.Syringe=>"Sterile syringe",DoctorSupplies.Heparin=>"Heparin",
                    "doctor_broadguard"=>"BroadGuard","doctor_clearflow"=>"ClearFlow","doctor_pulselift"=>"PulseLift",
                    "doctor_glucorescue"=>"GlucoRescue",_=>pair.Key };
                // A desk reservation still needs pickup and payment. Never count it as owned.
                bool reserved=RequestedFamily!=ReserveFamily.None && ReserveItem(RequestedFamily)==pair.Key;
                lines.Add(string.Format(Texts.T("{0} · stock {1}/{2} · short {3}"),Texts.T(name),have,pair.Value,pair.Value-have)+
                    (reserved ? Texts.T(" · pickup pending") : ""));
            }
            return string.Join(" / ",lines);
        }

        internal static int RecentDemand(int day,string id)
        {
            int packed=Number("use5."+id);
            if (packed==0)
            {
                int used=Number("used."+id); // Includes older saves and loose supplies.
                return used>0 && day>=used && day-used<=3 ? 1 : 0;
            }
            int age=day-(packed>>10);
            if (age<0 || age>=5) return 0;
            int total=0;
            for (int n=age;n<5 && total<3;n++,packed>>=2) total+=packed&3;
            return Math.Min(3,total);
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
            var promised=ExpectedStock(day);
            var rare=AvailableRareLot(store.runID,day);
            var related=new HashSet<string>();
            foreach (var evt in DoctorCalendar.Current(visibleOnly:true))
                switch (evt.Group)
                {
                    case DoctorCalendar.Cohort.Food: related.Add("doctor_glucorescue"); break;
                    case DoctorCalendar.Cohort.Medical: related.Add("doctor_broadguard"); break;
                    case DoctorCalendar.Cohort.Construction: case DoctorCalendar.Cohort.Violence:
                        related.Add(Dressing); related.Add(SterileKit); break;
                    case DoctorCalendar.Cohort.Water: related.Add("doctor_clearflow"); break;
                }
            foreach (var good in ShelfGoods)
            {
                // The original order and balances include sold-out rows. Append only
                // previously unoffered products on the first visit after upgrading.
                if (grade<good.Grade || shelf.Lots.Exists(lot=>lot.Item==good.Item) || Quote(good.Item)<=0) continue;
                if (RareSupply(good.Item))
                {
                    if (rare==good.Item && !shelf.Lots.Exists(x=>RareSupply(x.Item))) shelf.Lots.Add((good.Item,1));
                    continue;
                }
                int have=DoctorSupplies.NightShelfUnits(good.Item);
                int extra=RecentDemand(day,good.Item)+(related.Contains(good.Item) ? 1 : 0);
                int ordinary=1+Math.Max(0,good.Target+extra-have);
                int quantity=shelf.Pressure==StockPressure.Shortage ? Math.Max(1,ordinary/2) :
                    shelf.Pressure==StockPressure.Surplus ? ordinary+1 : ordinary;
                if (promised.TryGetValue(good.Item,out int needed)) quantity=Math.Max(quantity,good.Target+needed-have);
                shelf.Lots.Add((good.Item,Math.Min(good.Target+2,quantity)));
            }
            Saved(ShelfKey,shelf.Encode());
            return shelf;
        }
    }
}
