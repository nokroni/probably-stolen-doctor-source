using System;
using System.Globalization;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static class ClinicInvoice
    {
        internal const string OverflowPayer = "Station ward overflow fund";
        internal const string SponsoredPayer = "Night Desk relief fund";
        internal const string OutcomeEvidence = ".clinical-disposition-v1";
        internal const int BuildingVoucherCap = 285, BuildingSelfPayCap = 120;
        internal const int RideVoucherCap = 360, RideSelfPayCap = 320;
        internal static int? FinanceBudget(int buildingFinance,int rideFinance) =>
            buildingFinance == 2 ? BuildingSelfPayCap : rideFinance == 1 ? RideVoucherCap :
            rideFinance == 2 ? RideSelfPayCap : (int?)null;
        private const string BuildingSlipKey = ".building-charge-v1";
        private const string ServiceBaseKey = ".service-base-v1";
        private const string PatrolConsentKey = ".patrol-attendance-slip";
        private static readonly int[] BaseFeeByGrade = { 30, 75, 130, 210 };
        internal const int AdvancedCaseAllowance = 20, SpecialistCaseAllowance = 35;
        internal const int MaxSatisfactionBonus = 15;
        internal const int FirstCourierTariff = -1;
        internal const string ScoredBillKey = ".scored-bill-v1";

        internal static void RecordBuildingCharge(string receipt,int day,int charge) =>
            ModHelper.SetModData(DoctorMod.ModId,receipt+BuildingSlipKey,
                day == 0 ? "" : string.Format(CultureInfo.InvariantCulture,"{0},{1}",day,charge));

        internal static (int Day,int Charge) ReadBuildingCharge(string receipt)
        {
            string[] fields = ModHelper.GetModData(DoctorMod.ModId,receipt+BuildingSlipKey,"").Split(',');
            int seed = ModHelper.GetModDataInt(DoctorMod.ModId,receipt+".seed",0);
            int cap = CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.OneRideApproved ? RideVoucherCap : BuildingVoucherCap;
            return fields.Length == 2 && int.TryParse(fields[0],NumberStyles.None,CultureInfo.InvariantCulture,out int day) &&
                day > 0 && int.TryParse(fields[1],NumberStyles.None,CultureInfo.InvariantCulture,out int charge) && charge <= cap ?
                (day,charge) : default;
        }

        internal static VisitDisposition ReadRecordedOutcome(string receipt)
        {
            int observed = ModHelper.GetModDataInt(DoctorMod.ModId, receipt + OutcomeEvidence, 0);
            return Enum.IsDefined(typeof(VisitDisposition), observed) ? (VisitDisposition)observed : VisitDisposition.Unknown;
        }

        internal static void RecordOutcome(string receipt, VisitDisposition observed)
        {
            ModHelper.SetModDataInt(DoctorMod.ModId, receipt + OutcomeEvidence, (int)observed);
        }

        internal static bool? PatrolSlipConsent(string visit) =>
            ModHelper.GetModDataInt(DoctorMod.ModId,visit+PatrolConsentKey,0) switch
            {
                1 => false,
                2 => true,
                _ => null
            };

        internal static void KeepNewPatrolSlipPrivate(string visit)
        {
            if (!PatrolSlipConsent(visit).HasValue)
                ModHelper.SetModDataInt(DoctorMod.ModId,visit+PatrolConsentKey,1);
        }

        internal static int UnsafeCareCount(string encounter) =>
            ModHelper.GetModDataInt(DoctorMod.ModId,encounter + ".unsafe-care",0);

        internal static void RecordUnsafeCare(string encounter,int count) =>
            ModHelper.SetModDataInt(DoctorMod.ModId,encounter + ".unsafe-care",count);

        internal static int UnsafeCareStandingChange(string encounter) =>
            -3 * Math.Min(Math.Max(0,UnsafeCareCount(encounter)),1000);

        // The first courier and later patients declare their budget at the window.
        internal static int Budget(int seed,int tier,bool overflow=false,bool legacy=false)
        {
            if (overflow) return 550;
            if (ClinicSession.IsBuildingSecondOpinion(seed)) return BuildingVoucherCap;
            if (seed == ClinicSession.RevolutionWoundSeed) return 120;
            if (seed == ClinicSession.CourierWoundSeed) return 200;
            if (seed == ClinicSession.SickScavengerSeed) return 150;
            if (seed == ClinicSession.SickLowerCitizenSeed) return 100;
            int chart=CriticalCatalog.IndexForSeed(seed);
            if (chart == CriticalCatalog.RevolutionCompanion) return 235;
            if (chart==CriticalCatalog.EastSurface || chart==CriticalCatalog.EastDeep) return 315;
            if (chart==CriticalCatalog.NightProbe || chart==CriticalCatalog.NightBreathing) return 295;
            if (chart == CriticalCatalog.SpareStamp) return 195;
            if (chart == CriticalCatalog.ServiceStepsBoot) return 325;
            var origin = ClinicSession.PatientOrigin(seed,tier);
            int floor = origin == ReferralOrigin.UpperLevelResident ? (legacy ? 185 : 250) :
                origin == ReferralOrigin.SecurityPatrol ? 165 : 115;
            int quoteSeed = ClinicSession.IsComplaintSeed(seed) ||
                chart is CriticalCatalog.PatrolBlackout or CriticalCatalog.LaundryQueue or CriticalCatalog.QuietPurchase ? seed & ~1 : seed;
            uint noise = unchecked((uint)quoteSeed * 2654435761u);
            return floor + 10 * (int)((noise ^ noise >> 16) % 8u) + 35 * Math.Max(0,Math.Min(4,tier)-1);
        }
        internal static string Payer(int seed,int tier,bool overflow=false)
        {
            if (overflow) return OverflowPayer;
            int chart=CriticalCatalog.IndexForSeed(seed);
            if (chart==CriticalCatalog.EastSurface || chart==CriticalCatalog.EastDeep) return "East freight fund";
            if (chart==CriticalCatalog.NightProbe || chart==CriticalCatalog.NightBreathing) return "Night ward";
            if (chart == CriticalCatalog.SpareStamp) return "Print-room voucher";
            if (chart == CriticalCatalog.ServiceStepsBoot) return "Lift crew fund";
            if (ClinicSession.IsSelfPresenting(seed)) return "Clinic patient";
            if (seed==ClinicSession.CourierWoundSeed) return "Clinic patient";
            switch (ClinicSession.PatientOrigin(seed,tier))
            {
                case ReferralOrigin.SecurityPatrol: return "Patrol voucher";
                case ReferralOrigin.UpperLevelResident: return "Building medical voucher";
                default: return "Clinic patient";
            }
        }
        internal static int ServiceBase(int grade,int caseAllowance) =>
            BaseFeeByGrade[Math.Max(1,Math.Min(4,grade)) - 1] + caseAllowance;

        internal static int CaseAllowance(int seed)
        {
            int chart = CriticalCatalog.IndexForSeed(seed);
            if (CriticalCatalog.IsAppointment(chart) || CriticalCatalog.IsNewTrauma(chart) ||
                CriticalCatalog.IsRevolutionSeed(seed))
                return SpecialistCaseAllowance;
            // Use the chart family, never the concealed severity roll. Keep paired
            // opening complaints on the same rate before their workup diverges.
            if (ClinicSession.IsBuildingSecondOpinion(seed) ||
                chart is CriticalCatalog.BreakerPulse or CriticalCatalog.BreakerLoss or
                    CriticalCatalog.PalletSurface or CriticalCatalog.PalletDeep or
                    CriticalCatalog.RanchLocal or CriticalCatalog.RanchRelapse ||
                chart >= 0 && CriticalCatalog.Tier(chart) >= 3)
                return AdvancedCaseAllowance;
            return 0;
        }

        internal static void RecordServiceBase(string visit,int grade,int caseAllowance) =>
            ModHelper.SetModDataInt(DoctorMod.ModId,visit+ServiceBaseKey,ServiceBase(grade,caseAllowance));

        internal static void RecordCourierTariff(string visit) =>
            ModHelper.SetModDataInt(DoctorMod.ModId,visit+ServiceBaseKey,FirstCourierTariff);

        // An offer saved before the tiered tariff keeps its original service fee.
        internal static int SavedServiceBase(string visit) =>
            ModHelper.GetModDataInt(DoctorMod.ModId,visit+ServiceBaseKey,0);

        internal static int ServiceFee(int fee,string payer,int serviceBase=0)
        {
            if (fee <= 0) return fee;
            // The existing outcome credits also identify the three grades of paid care.
            int service = serviceBase > 0 ? serviceBase + (fee >= 200 ? 15 : fee >= 150 ? 8 : 0) : fee;
            return service + PayerSupplement(payer);
        }
        private static int PayerSupplement(string payer) => payer==OverflowPayer || payer==SponsoredPayer ? 150 : 0;
        internal static int Pay(int fee,int supplies,int budget)
        {
            if (fee <= 0) return 0;
            return (int)Math.Min(Math.Max(0,budget),(long)fee + Math.Max(0,supplies));
        }

        // Only the medicine itself is eligible. Extra procedures cannot displace patient money into the fund.
        internal static int RecoveryGrant(int shot,int fee,int budget,int expenses,int ceiling)
        {
            if (shot<=0 || fee<=0 || expenses<shot || ceiling<=0) return 0;
            int initial=Math.Max(0,shot-Math.Max(0,budget-fee));
            int gap=Math.Max(0,Math.Min(shot,fee+expenses-budget));
            return Math.Min(Math.Min(initial,gap),Math.Min(80,ceiling));
        }
        internal static int UrgentGrant(int fee,int budget,int supplies,int first)
        {
            if (fee<=0 || first<=0 || first>supplies) return 0;
            return Math.Min(45,Math.Max(0,first-Math.Max(0,budget-fee)));
        }
        internal static int PostedGrant(string visit,string encounter,int fee,int budget,int expenses)
        {
            if (String.IsNullOrEmpty(visit) || String.IsNullOrEmpty(encounter)) return 0;
            if (ModHelper.GetModDataInt(DoctorMod.ModId,visit+".eligible-aid",0)==0)
                return ModHelper.GetModDataInt(DoctorMod.ModId,visit+".urgent-cover",0)==1 ?
                    UrgentGrant(fee,budget,expenses,ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.expense."+encounter+".first-unit",0)) : 0;
            int shot=ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.expense."+encounter+".shot",0);
            return RecoveryGrant(shot,fee,budget,expenses,ModHelper.GetModDataInt(DoctorMod.ModId,visit+".aid-ceiling",0));
        }

        internal static int EarnedBonus(int satisfaction,bool assessmentOnly)
        {
            int earned = MaxSatisfactionBonus * Math.Min(100,Math.Max(0,satisfaction)) / 100;
            return assessmentOnly ? earned/2 : earned;
        }

        internal static (int Fee,int? Bonus,int Paid) ScoredPayment(int credits,int satisfaction,string payer,
            int serviceBase,int expenses,int budget,bool assessmentOnly = false)
        {
            // A flat-fee offer predating the grade tariff keeps its original terms.
            if (serviceBase == 0)
            {
                int flatFee = ServiceFee(credits,payer);
                if (assessmentOnly && flatFee > 0) flatFee = Math.Max(1,flatFee / 2);
                return (flatFee,null,Pay(flatFee,expenses,budget));
            }
            int baseFee = serviceBase == FirstCourierTariff ? Math.Max(0,credits-MaxSatisfactionBonus) : serviceBase;
            int fee = credits > 0 ? baseFee + PayerSupplement(payer) : 0;
            if (assessmentOnly && fee > 0) fee = Math.Max(1,fee / 2);
            int ordinary = Pay(fee,expenses,budget);
            int earned = fee > 0 ? EarnedBonus(satisfaction,assessmentOnly) : 0;
            int bonus = Math.Min(earned,Math.Max(0,budget-ordinary));
            return (fee,bonus,ordinary+bonus);
        }

        internal static void RecordScoredBill(string receipt,int fee,int? bonus,int supplies,int budget,
            bool assessmentOnly = false)
        {
            if (!bonus.HasValue && !assessmentOnly) return;
            string bonusField = bonus?.ToString(CultureInfo.InvariantCulture) ?? "-";
            ModHelper.SetModData(DoctorMod.ModId,receipt+ScoredBillKey,
                string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3}{4}",fee,bonusField,supplies,budget,
                    assessmentOnly ? ",assessment" : ""));
        }
    }
}
