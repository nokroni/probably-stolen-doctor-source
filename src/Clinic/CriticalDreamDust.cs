using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum DreamDustOutcome { None, Hyperthermia, Infarction, Stroke }

    public sealed partial class ClinicSession
    {
        private const string DreamDustHeatFinding = "Their face is flushed and their skin is much hotter than on arrival.";
        private const string DreamDustChestFinding = "They clutch their chest and look suddenly pale.";
        private const string DreamDustChestUnresponsive = "They have gone pale and are sweating in spite of the cool room.";
        private const string DreamDustFaceFinding = "The left side of their mouth has started to droop.";
        private const string DreamDustArmFinding = "Their left arm drops when they try to hold it up.";
        private static readonly IReadOnlyList<string> DreamDustDiagnoses = Array.AsReadOnly(new[] {
            "Drug reaction", "Breathing failure", "Heat illness", "Coronary syndrome", "Myocardial infarction", "Suspected stroke"
        });
        private double _dreamDustOnsetAt = -1, _dreamDustFindingAt = -1;
        private DreamDustOutcome _dreamDustOutcome;

        private bool UnlabeledDreamDust => _criticalIndex == 24 && CriticalCatalog.IsUnlabeledDreamDust(_seed);
        private bool LockerDreamDust => StockRoomExposure && CriticalCatalog.NativeMedicineVariant(_seed) == 0;
        private bool DreamDustCanAnswer => BreathingUnaided && _organs.Brain >= AlertBrainReserve;
        private bool DreamDustDeterioration => _dreamDustOutcome != DreamDustOutcome.None;
        internal bool DreamDustInfarction => _dreamDustOutcome == DreamDustOutcome.Infarction;
        internal bool DreamDustHyperthermia => _dreamDustOutcome == DreamDustOutcome.Hyperthermia;
        private bool DreamDustFindingsRecorded => _dreamDustFindingAt >= 0 ||
            DreamDustInfarction && PrintedDreamDustInfarction;

        internal static DreamDustOutcome DreamDustDraw(uint draw, bool highRisk)
        {
            uint scale = highRisk ? 2u : 1u;
            uint roll = draw % 100;
            if (roll < 6 * scale) return DreamDustOutcome.Hyperthermia;
            if (roll < 9 * scale) return DreamDustOutcome.Infarction;
            return roll < 10 * scale ? DreamDustOutcome.Stroke : DreamDustOutcome.None;
        }

        private void AdvanceDreamDustDeterioration()
        {
            if (_dreamDustOnsetAt >= 0 || _time < 24 || !IsEquipmentEligible || !_hasPulse ||
                !ComplicationBaselineAssessed || !(UnlabeledDreamDust || LockerDreamDust)) return;

            _dreamDustOnsetAt = _time;
            _dreamDustOutcome = DreamDustDraw(AdmissionSample(_seed ^ 0x3e51ac79), _doubleDiseaseComplications);
            if (DreamDustThought is string warning) CriticalFeedback(warning);
        }

        internal string DreamDustThought
        {
            get
            {
                if (!DreamDustDeterioration || !_hasPulse || ComplicationCrewReady) return null;
                if (DreamDustFindingsRecorded) return CrewBooked ? null : "I'll call Medbay and send my new findings with the patient.";
                return _dreamDustOutcome == DreamDustOutcome.Hyperthermia ? "They're flushed and getting hotter. I'll recheck them." :
                    DreamDustInfarction ? (DreamDustCanAnswer ?
                        "They've gone pale and grabbed their chest. I'll check them again." :
                        "They've gone pale and started sweating. I'll check them again.") :
                    "One side of their mouth has drooped. I'll repeat the exam and note when it changed.";
            }
        }

        private string DreamDustFinding(BodyPart site)
        {
            if (!_hasPulse) return null;
            if (DreamDustHyperthermia && site == BodyPart.Head) return DreamDustHeatFinding;
            if (DreamDustInfarction && site == BodyPart.Chest)
                return DreamDustCanAnswer ? DreamDustChestFinding : DreamDustChestUnresponsive;
            if (_dreamDustOutcome != DreamDustOutcome.Stroke) return null;
            if (site == BodyPart.Head) return DreamDustFaceFinding;
            return site == BodyPart.LeftUpperArm && _organs.Brain >= AlertBrainReserve ? DreamDustArmFinding : null;
        }

        private void RecordDreamDustFinding(BodyPart site)
        {
            if (_dreamDustFindingAt < 0 && DreamDustFinding(site) != null)
                _dreamDustFindingAt = _time;
        }

        private CaseSymptom DreamDustSymptoms()
        {
            if (DreamDustHyperthermia && CurrentTemperature() >= 38) return CaseSymptom.Hyperthermia;
            if (DreamDustInfarction && DreamDustCanAnswer) return CaseSymptom.ChestPressure;
            return _dreamDustOutcome == DreamDustOutcome.Stroke && _dreamDustFindingAt >= 0 ?
                CaseSymptom.Stroke : CaseSymptom.None;
        }

        private string DreamDustHandoverIssue => !DreamDustDeterioration ? "" :
            !DreamDustFindingsRecorded ? "Recheck the new findings before handover." :
            !CrewBooked ? "Call the Medbay crew." :
            CriticalCrewSeconds > 0 ? "The Medbay crew is on its way." : "Ask crew to take over";
    }
}
