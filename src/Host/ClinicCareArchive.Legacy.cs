using System;
using System.Collections.Generic;
using System.Globalization;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class ClinicCareArchive
    {
        private const string SilvaChart = DoctorHost.FarewellCareRecord;

        internal sealed class PostedInvoice
        {
            internal string Heading, Payer;
            internal int Aid, Day, Paid, Equipment, Uncovered, Total, VisitNumber;
            internal int? Fee, Supplies, Budget, SatisfactionBonus;
            internal bool AssessmentOnly;
        }

        private static void RestoreScoredBill(PostedInvoice bill,string saved)
        {
            var fields = saved.Split(',');
            bool assessmentOnly = fields.Length == 5 && fields[4] == "assessment";
            if (fields.Length != 4 && !assessmentOnly) return;
            int bonus = 0;
            bool legacyFlatFee = assessmentOnly && fields[1] == "-";
            if (!Int32.TryParse(fields[0],NumberStyles.None,CultureInfo.InvariantCulture,out int fee) ||
                !legacyFlatFee && !Int32.TryParse(fields[1],NumberStyles.None,CultureInfo.InvariantCulture,out bonus) ||
                !Int32.TryParse(fields[2],NumberStyles.None,CultureInfo.InvariantCulture,out int supplies) ||
                !Int32.TryParse(fields[3],NumberStyles.None,CultureInfo.InvariantCulture,out int budget) ||
                bonus > ClinicInvoice.MaxSatisfactionBonus || (long)fee+bonus+supplies+bill.Equipment != bill.Total ||
                (long)ClinicInvoice.Pay(fee,supplies+bill.Equipment,budget)+bonus+bill.Aid != bill.Paid ||
                bill.Paid-bill.Aid > budget || bill.Aid>supplies || bill.Aid>80 || (fee == 0 && bonus != 0)) return;
            bill.Fee = fee;
            bill.SatisfactionBonus = legacyFlatFee ? (int?)null : bonus;
            bill.AssessmentOnly = assessmentOnly;
            bill.Supplies = supplies;
            bill.Budget = budget;
        }

        internal static string VisitHeading(string key,out int day,out int visitNumber)
        {
            visitNumber = 0;
            day = 0;
            if (String.IsNullOrEmpty(key) || !TryLegacyDay(key,out day) || day == 0) return null;
            if (key.StartsWith(DoctorStory.Prefix,StringComparison.Ordinal))
            {
                if (!key.Contains(".spacer.")) return "Day {0} · Clinic visit";
                visitNumber = Int32.Parse(key.Substring(key.LastIndexOf('.')+1),CultureInfo.InvariantCulture);
                return "Day {0} · Clinic visit #{1}";
            }
            return key.Substring(key.IndexOf('.')+1) switch {
                "dispatch" => "Day {0} · Dispatch referral", "area-dispatch" => "Day {0} · Area transfer",
                "courier" => "Day {0} · Courier visit",
                "late-patient" => "Day {0} · Extra patient", _ => "Day {0} · Counter visit"
            };
        }

        internal static PostedInvoice ReadInvoice(ClinicCareJournal journal)
        {
            string key = journal.ArchiveReceiptKey;
            string heading = VisitHeading(key,out int day,out int visitNumber);
            if (heading == null || !LegacySettled(key,false) ||
                journal.Disposition == VisitDisposition.Unknown || ReadLegacyOutcome(key) != journal.Disposition) return null;
            string payer = ModHelper.GetModData(DoctorMod.ModId,key+".payer","");
            int paid = ReadLegacyNumber(key,".paid"), equipment = ReadLegacyNumber(key,".equipment-charge");
            int uncovered = ReadLegacyNumber(key,".uncovered");
            long total = (long)paid+uncovered;
            if (String.IsNullOrWhiteSpace(payer) || paid < 0 || equipment < 0 || uncovered < 0 ||
                total > Int32.MaxValue || equipment > total) return null;
            var bill = new PostedInvoice { Aid=Math.Max(0,ReadLegacyNumber(key,".aid-paid")),Day=day, Payer=payer, Paid=paid, Equipment=equipment,
                Uncovered=uncovered, Total=(int)total, Heading=heading, VisitNumber=visitNumber };
            bool story = key.StartsWith(DoctorStory.Prefix,StringComparison.Ordinal);
            string scored = ModHelper.GetModData(DoctorMod.ModId,key+ClinicInvoice.ScoredBillKey,"");
            if (scored.Length > 0)
            {
                RestoreScoredBill(bill,scored);
                return bill;
            }
            // Historical story settlements did not post the supply ledger or tariff under this receipt.
            if (story) return bill;
            var store = PlayerStore.Instance;
            if (store == null || String.IsNullOrEmpty(store.runID)) return bill;
            string encounter = store.runID + "/" + store.saveSlotId + "/" + key;
            string expense = ModHelper.GetModData(DoctorMod.ModId,"clinic.expense."+encounter,"");
            int otherCharges = bill.Total-equipment;
            if (Int32.TryParse(expense,NumberStyles.None,CultureInfo.InvariantCulture,out int supplies) && supplies <= otherCharges)
            {
                bill.Supplies = supplies;
                bill.Fee = otherCharges-supplies;
            }
            else if (expense.Length == 0)
            {
                // A zero supply purchase did not create an expense entry. Require the original
                // outcome tariff to account for the entire remainder before showing zero.
                var fields = ModHelper.GetModData(DoctorMod.ModId,key,"").Split('/');
                int credits = Int32.Parse(fields[1],CultureInfo.InvariantCulture);
                int tariff = ClinicInvoice.ServiceFee(credits,payer,Math.Max(0,ReadLegacyNumber(key,".service-base-v1")));
                if (tariff == otherCharges) { bill.Fee = tariff; bill.Supplies = 0; }
            }
            int budget = ClinicInvoice.FinanceBudget(ReadLegacyNumber(key,".building-finance"),
                ReadLegacyNumber(key,".ride-finance")) ?? ReadLegacyNumber(key,".budget");
            if (budget >= 0 && (bill.Fee is int fee ? ClinicInvoice.Pay(fee,bill.Total-fee,budget) == paid :
                paid > 0 && Math.Min(bill.Total,budget) == paid)) bill.Budget = budget;
            return bill;
        }

        internal static ClinicCareJournal[] ReadRecent()
        {
            var reports = new List<ClinicCareJournal>(Limit);
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (string receipt in Recent())
            {
                if (reports.Count == Limit) break;
                if (known.Add(receipt)) reports.Add(Read(receipt,indexed:true));
            }
            if (reports.Count == Limit) return reports.ToArray();

            var earlier = new List<(string Receipt,int Day)>();
            var keys = new HashSet<string>(ModHelper.GetModDataKeys(DoctorMod.ModId),StringComparer.Ordinal);
            foreach (string receipt in keys)
                if (!known.Contains(receipt) && !keys.Contains(ReportKey(receipt)) &&
                    TryLegacyDay(receipt,out int day) && LegacySettled(receipt,false)) earlier.Add((receipt,day));
            if (!known.Contains(SilvaChart) && !keys.Contains(ReportKey(SilvaChart)) && LegacySettled(SilvaChart,false))
                earlier.Add((SilvaChart,0));
            earlier.Sort((a,b) => a.Day == b.Day ? StringComparer.Ordinal.Compare(a.Receipt,b.Receipt) : b.Day.CompareTo(a.Day));
            foreach (var item in earlier)
            {
                if (reports.Count == Limit) break;
                reports.Add(Read(item.Receipt));
            }
            return reports.ToArray();
        }

        private static bool TryLegacyDay(string receipt,out int day)
        {
            const string story = DoctorStory.Prefix + "receipt.";
            day=0;
            if (receipt == SilvaChart) return true;
            if (receipt.StartsWith(story,StringComparison.Ordinal))
            {
                int split=receipt.IndexOf('.',story.Length);
                if (split<0) return ReadPositiveDay(receipt.Substring(story.Length),out day);
                const string spacer = ".spacer.";
                string tail=receipt.Substring(split);
                return tail.StartsWith(spacer,StringComparison.Ordinal) &&
                    ReadPositiveDay(tail.Substring(spacer.Length),out _) &&
                    ReadPositiveDay(receipt.Substring(story.Length,split-story.Length),out day);
            }
            if (!receipt.StartsWith("day",StringComparison.Ordinal)) return false;
            int dot=receipt.IndexOf('.',3);
            if (dot<4) return false;
            string suffix=receipt.Substring(dot+1);
            if (suffix == "courier") { day=1; return receipt=="day1.courier"; }
            return suffix is "counter-patient" or "late-patient" or "dispatch" or "area-dispatch" &&
                ReadPositiveDay(receipt.Substring(3,dot-3),out day);
        }

        private static bool ReadPositiveDay(string number,out int day) =>
            Int32.TryParse(number,NumberStyles.None,CultureInfo.InvariantCulture,out day) && day>0;

        private static bool LegacySettled(string receipt,bool indexed)
        {
            if (receipt == SilvaChart)
                return ReadLegacyOutcome(receipt) is VisitDisposition.Death or VisitDisposition.CrewTakeover;
            string state=ModHelper.GetModData(DoctorMod.ModId,receipt,"");
            if (indexed && state.Length == 0) return true;
            if (receipt.StartsWith(DoctorStory.Prefix,StringComparison.Ordinal)) return state == "1";
            var fields=state.Split('/');
            return fields.Length == 3 && fields[0] == "settled" &&
                fields[1] is "0" or "100" or "150" or "200" &&
                Int32.TryParse(fields[2],NumberStyles.None,CultureInfo.InvariantCulture,out int satisfaction) && satisfaction <= 100;
        }

        private static int ReadLegacyNumber(string receipt,string suffix) =>
            Int32.TryParse(ModHelper.GetModData(DoctorMod.ModId,receipt+suffix,""),NumberStyles.None,CultureInfo.InvariantCulture,out int number) ?
                number : -1;

        private static void RestoreArchivedSatisfactionScore(string receipt,ClinicCareJournal journal)
        {
            if (!LegacySettled(receipt,false) || ReadLegacyOutcome(receipt) != journal.Disposition) return;
            var fields = ModHelper.GetModData(DoctorMod.ModId,receipt,"").Split('/');
            if (fields.Length == 3 && fields[0] == "settled")
                journal.RestoreSatisfaction("1," + fields[2]);
        }

        private static VisitDisposition ReadLegacyOutcome(string receipt)
        {
            int disposition=ReadLegacyNumber(receipt,".clinical-disposition-v1");
            return disposition != (int)VisitDisposition.Practice && Enum.IsDefined(typeof(VisitDisposition),disposition) ?
                (VisitDisposition)disposition : VisitDisposition.Unknown;
        }

        private static ClinicCareJournal ReadLegacy(string receipt,bool indexed)
        {
            if (!TryLegacyDay(receipt,out int day) || !LegacySettled(receipt,indexed)) return null;
            int systolic=ReadLegacyNumber(receipt,".systolic"), diastolic=ReadLegacyNumber(receipt,".diastolic");
            int pressureAt=ReadLegacyNumber(receipt,".pressure-at");
            var archive=ClinicCareJournal.CreateLegacy(day,receipt==SilvaChart ? "Dr. Silva" : "",ReadLegacyOutcome(receipt),
                pressureAt>=0 && systolic>=diastolic && diastolic>0 ?
                new CareRecord(0,CareRecordKind.CuffReading,pressureAt,BodyPart.None,MeasurementValidity.Reliable,systolic,diastolic) : (CareRecord?)null);
            archive.RestoreLegacyStrip(ReadLegacyPaper(receipt),ReadLegacyNumber(receipt,".strip-at"));
            return archive;
        }
    }
}
