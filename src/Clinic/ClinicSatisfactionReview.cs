using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum SatisfactionReason
    {
        None = 0, PulseUnchecked = 1, PulseDelayed = 2, UnsupportedCirculation = 3, ActiveBleeding = 4,
        RecoveryDelayed = 5, ExamDelayed = 6, TransferRequestDelayed = 7, LocalCareDelayed = 8,
        UrgentReferralMaximum = 9, FixedDischarge = 10, SupportedWardTransfer = 11, ApprovedShuttle = 12,
        ChangedTransfer = 13, StaffedTakeover = 14, AssessmentMissingAtTakeover = 15, SupportMissingAtTakeover = 16,
        DeferredConsultation = 17, UnsuccessfulResuscitation = 18, PrimaryTreatmentFailed = 19,
        GlucoseReferral = 20, UndosedPack = 21, InfectionTakeover = 22, BurnAwaitingInfectionCare = 23,
        WoundAwaitingInfectionCare = 24, PackNoEffect = 25, BleedingNotControlled = 26, ExposureTransfer = 27, UnsafeTreatment = 28
    }

    internal sealed partial class ClinicCareJournal
    {
        private const int SatisfactionReasonLimit = 5;
        private SatisfactionReason[] _satisfactionReasons = Array.Empty<SatisfactionReason>();

        internal int? ReviewSatisfactionScore { get; private set; }
        internal IReadOnlyList<string> SatisfactionReasons { get; private set; } = Array.Empty<string>();
        internal bool HasUnsafeDeduction => Array.IndexOf(_satisfactionReasons,SatisfactionReason.UnsafeTreatment) >= 0;

        internal void RecordSatisfaction(int score,SatisfactionReason[] reasons)
        {
            if (IsLegacySummary || Disposition != VisitDisposition.Unknown || ReviewSatisfactionScore.HasValue) return;
            var applicable = new List<SatisfactionReason>(reasons.Length);
            foreach (var reason in reasons)
                if (reason != SatisfactionReason.None) applicable.Add(reason);
            SetSatisfactionReview(score,applicable.ToArray());
        }

        internal string EncodeSatisfaction()
        {
            if (!ReviewSatisfactionScore.HasValue || Disposition is VisitDisposition.Unknown or VisitDisposition.Practice) return "";
            var text = new StringBuilder("1,").Append(ReviewSatisfactionScore.Value.ToString(CultureInfo.InvariantCulture));
            foreach (var reason in _satisfactionReasons)
                text.Append(',').Append(((int)reason).ToString(CultureInfo.InvariantCulture));
            return text.ToString();
        }

        internal void RestoreSatisfaction(string text)
        {
            if (IsLegacySummary || Disposition is VisitDisposition.Unknown or VisitDisposition.Practice ||
                ReviewSatisfactionScore.HasValue || String.IsNullOrEmpty(text) || text.Length > 64) return;
            var fields = text.Split(',');
            if (fields.Length < 2 || fields.Length > SatisfactionReasonLimit+2 || fields[0] != "1" ||
                !ReadSatisfactionNumber(fields[1],out int score) || score > 100) return;
            var reasons = new SatisfactionReason[fields.Length-2];
            var seen = new HashSet<SatisfactionReason>();
            for (int i=0; i<reasons.Length; i++)
            {
                if (!ReadSatisfactionNumber(fields[i+2],out int code) || code == 0 ||
                    !Enum.IsDefined(typeof(SatisfactionReason),code) || !seen.Add((SatisfactionReason)code)) return;
                reasons[i] = (SatisfactionReason)code;
            }
            SetSatisfactionReview(score,reasons);
        }

        private static bool ReadSatisfactionNumber(string field,out int result) =>
            Int32.TryParse(field,NumberStyles.None,CultureInfo.InvariantCulture,out result);

        private void SetSatisfactionReview(int score,SatisfactionReason[] reasons)
        {
            ReviewSatisfactionScore = score;
            _satisfactionReasons = reasons;
            SatisfactionReasons = Array.AsReadOnly(Array.ConvertAll(reasons,SatisfactionReasonCaption));
        }

        private static string SatisfactionReasonCaption(SatisfactionReason reason) => reason switch
        {
            SatisfactionReason.UnsafeTreatment => "Unsafe care: minus 15 per incident, down to zero. See treatment log.",
            SatisfactionReason.PulseUnchecked => "The pulse was not checked.",
            SatisfactionReason.PulseDelayed => "The pulse check was delayed.",
            SatisfactionReason.UnsupportedCirculation => "Time without circulation support reduced the score.",
            SatisfactionReason.ActiveBleeding => "Time with active bleeding reduced the score.",
            SatisfactionReason.RecoveryDelayed => "Recovery started later in the visit.",
            SatisfactionReason.ExamDelayed => "The exam was delayed.",
            SatisfactionReason.TransferRequestDelayed => "The transfer request was delayed.",
            SatisfactionReason.LocalCareDelayed => "Rest and treatment started later in the visit.",
            SatisfactionReason.UrgentReferralMaximum => "This referral has a fixed maximum of 95.",
            SatisfactionReason.FixedDischarge => "Discharge after local observation is scored at 90.",
            SatisfactionReason.SupportedWardTransfer => "This supported ward transfer is scored at 87.",
            SatisfactionReason.ExposureTransfer => "This exposure transfer is scored at 84.",
            SatisfactionReason.ApprovedShuttle => "The approved shuttle was used.",
            SatisfactionReason.ChangedTransfer => "The staffed ward took over after the transfer plan changed.",
            SatisfactionReason.StaffedTakeover => "The crew took over at the bedside.",
            SatisfactionReason.AssessmentMissingAtTakeover => "No bedside assessment was recorded.",
            SatisfactionReason.SupportMissingAtTakeover => "Required support was missing at takeover.",
            SatisfactionReason.DeferredConsultation => "The consultation was deferred.",
            SatisfactionReason.UnsuccessfulResuscitation => "Resuscitation was unsuccessful.",
            SatisfactionReason.PrimaryTreatmentFailed => "The primary treatment had no effect.",
            SatisfactionReason.GlucoseReferral => "Stable for transfer. Medbay will check glucose.",
            SatisfactionReason.UndosedPack => ClinicSession.UndosedHandoverNote,
            SatisfactionReason.InfectionTakeover => "Medbay took over infection care. The infection still needs treatment.",
            SatisfactionReason.BurnAwaitingInfectionCare => "Burn covered. Medbay has the findings and will treat the infection.",
            SatisfactionReason.WoundAwaitingInfectionCare => "Wound dressed. Medbay has the findings and will treat the infection.",
            SatisfactionReason.PackNoEffect => "The crew took over after the pack had no effect.",
            SatisfactionReason.BleedingNotControlled => "Medbay took over before the bleeding was controlled.",
            _ => ""
        };
    }

    public sealed partial class ClinicSession
    {
        internal bool AssessmentOnlyHandover { get; private set; }
        internal Func<string,bool> HandoverStock { get; set; }

        // Read-only quote for a ready handover. The settlement still revalidates stock.
        internal bool LimitedHandoverQuote => TreatmentUnavailableAtHandover();

        private bool TreatmentUnavailableAtHandover()
        {
            if (AorticSurgeryVisit || _pulmonaryStockReferralAt >= 0 || _glucoseReferred)
                return true;
            if (CardiacArrhythmia && _cardiacTreatedAt < 0 && !_cardiacRhythmFiled &&
                !CriticalDevice(NeedsFor(CriticalAction.TwelveLead))) return true;
            if (HandoverStock == null) return false;
            if (_scanAtSource && !_repaired && CriticalHas(Care.Repair | Care.ChestRepair) &&
                (!CriticalDevice(CriticalGear.Surgery) || !HandoverStock("sterile")))
                return true;
            if (CoronaryCase && !CoronaryReperfused &&
                (!CoronaryTreatmentLicensed || !CriticalDevice(CriticalGear.Surgery | CriticalGear.TwelveLead) ||
                 !_heparinGiven && !HandoverStock("heparin"))) return true;
            if (PumpFailureVisit && CardiogenicShockVisit && !EcmoRunning && !CriticalDevice(CriticalGear.Ecmo))
                return true;
            if (BurnMedicinePending && !HandoverStock("broadguard")) return true;
            foreach (var record in CareJournal.Records)
            {
                if (!record.HandedOverWithoutDose) continue;
                string key = (CareMedicine)record.Value switch
                {
                    CareMedicine.BroadGuard => "broadguard",
                    CareMedicine.GlucoRescue => "glucorescue",
                    CareMedicine.ClearFlow => "clearflow",
                    CareMedicine.PulseLift => "pulselift",
                    _ => null
                };
                if (key != null && !HandoverStock(key)) return true;
            }
            return false;
        }

        // A declined or ineffective pack affects the service fee. Score only avoidable delays and recorded harm.
        private bool _limitedService;
        private void ScoreLimitedService()
        {
            _limitedService = true;
            double request = IsCriticalReferral ? _criticalCrew : _medbayCalledAt;
            double delay = Math.Max(0,request - 30);
            int penalty = (int)Math.Round(Math.Min(25,delay / 3));
            SetReviewedSatisfaction(100 - penalty,penalty > 0 ? SatisfactionReason.TransferRequestDelayed : SatisfactionReason.None);
        }

        internal int ReviewedScore(int score) => Manikin ? score : Math.Max(0, score - 15 * Math.Min(7, UnsafeCareCount));

        private void SetReviewedSatisfaction(int score,params SatisfactionReason[] reasons)
        {
            if (!Manikin && UnsafeCareCount > 0)
            {
                score = ReviewedScore(score);
                Array.Resize(ref reasons, reasons.Length + 1);
                reasons[reasons.Length - 1] = SatisfactionReason.UnsafeTreatment;
            }
            _view.SatisfactionScore = score;
            CareJournal.RecordSatisfaction(score,reasons);
        }
    }
}
