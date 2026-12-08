using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private const int EsophagealSeedBase = 73700000, EsophagealSeedCount = 10000;
        internal const string EsophagealRupturePracticeTitle = "After the canteen closed";
        internal const string EsophagealSuspected = "Suspected esophageal rupture";
        internal const string EsophagealConfirmed = "Esophageal rupture (CT confirmed)";
        internal const string EsophagealSurgeryCue = "Call Medbay for urgent surgical review.";
        private const string EsophagealHistory = "I threw up hard. On the last heave, this sharp pain hit my chest and back.";
        private const string EsophagealExam = "Breath sounds are reduced on the left. The skin above the collarbone crackles under the fingers.";
        private const string EsophagealScan = "Transfer CT shows contrast leaking from the lower esophagus.";

        private static readonly IReadOnlyList<string> EsophagealSuspectedDifferential = EsophagealDifferential(EsophagealSuspected);
        private static readonly IReadOnlyList<string> EsophagealConfirmedDifferential = EsophagealDifferential(EsophagealConfirmed);
        private static IReadOnlyList<string> EsophagealDifferential(string diagnosis) => Array.AsReadOnly(new[]
        { ChestPainUnclear, RefluxDiagnosis, "Chest wall strain", "Coronary syndrome", "Myocardial infarction", EmbolismDiagnosis, "Pneumonia", diagnosis });

        private bool _esophagealScanRead;

        internal static int NewEsophagealRuptureSeed(int draw) => EsophagealSeedBase + (int)((uint)draw % EsophagealSeedCount);
        internal static bool IsEsophagealRuptureSeed(int seed) => seed >= EsophagealSeedBase && seed < EsophagealSeedBase + EsophagealSeedCount;
        internal bool EsophagealRuptureVisit => ChestComplaintVisit && IsEsophagealRuptureSeed(_seed);
        internal bool EsophagealSurgicalReferralReady => EsophagealRuptureVisit && _examAt >= 0 &&
            (_chestComplaintHistoryTaken || _esophagealScanRead || !PatientCanAnswerHistory);
        internal bool EsophagealTransferScanAvailable => EsophagealRuptureVisit && (_seed & 1) == 0;
        internal bool EsophagealTransferScanRead => _esophagealScanRead;
        internal bool CanReadEsophagealTransferScan => EsophagealTransferScanAvailable && !_esophagealScanRead &&
            EsophagealSurgicalReferralReady && MedicalHandsFree;
        internal string EsophagealTransferScanFinding => _esophagealScanRead ? EsophagealScan : null;
        private IReadOnlyList<string> EsophagealDiagnoses => !EsophagealSurgicalReferralReady ? ChestComplaintDiagnoses :
            _esophagealScanRead ? EsophagealConfirmedDifferential : EsophagealSuspectedDifferential;

        internal bool ReadEsophagealTransferScan()
        {
            if (!CanReadEsophagealTransferScan) return false;
            _esophagealScanRead = true;
            CareJournal.Filings.Add(ChartFilingKind.Imaging);
            CareJournal.Add(CareRecordKind.CardiovascularCare,_time,BodyPart.Chest,diagnosis:EsophagealScan);
            if (WorkingDiagnosis == EsophagealSuspected) SelectWorkingDiagnosis(EsophagealConfirmed);
            return Accept(EsophagealScan,finding:true);
        }

        private string EsophagealDispositionIssue()
        {
            if (!_chestComplaintHistoryTaken && !_esophagealScanRead && PatientCanAnswerHistory) return "Ask when the chest pain started.";
            if (_examAt < 0) return "Examine the chest.";
            if (!TransferBooked) return EsophagealSurgeryCue;
            if (TransferSeconds > 0) return "The Medbay crew is on its way.";
            return WorkingDiagnosis is EsophagealSuspected or EsophagealConfirmed ? "" : "Select a working diagnosis for handover.";
        }

        private double EsophagealDeterioration => Clamp(_time / 100,0,1);
        private double EsophagealHeartRate => 103 + 20 * EsophagealDeterioration;
        private void EsophagealPressure(out double systolic,out double diastolic)
        {
            systolic = 113 - 21 * EsophagealDeterioration;
            diastolic = 72 - 13 * EsophagealDeterioration;
        }

        private void AdvanceEsophagealComplaint()
        {
            _oxygen = Clamp(95 - 7 * EsophagealDeterioration + (_view.AirwaySupported || _ventRunning ? 3 : 0),88,97);
        }
    }
}
