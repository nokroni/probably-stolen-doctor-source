using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string PatrolWristDiagnosis = "Wrist sprain";
        internal const string PatrolWitnessAccount = "We were checking passes just before the lights went out. He read them out to me. He was speaking normally then.";
        private static readonly IReadOnlyList<string> PatrolDiagnoses = Array.AsReadOnly(new[]
        {
            PatrolWristDiagnosis, "Suspected stroke", "Low blood sugar", "Drug reaction"
        });

        internal bool PatrolVisit => _criticalIndex == CriticalCatalog.PatrolBlackout;
        private bool PatrolFocalSigns => (_seed & 1) != 0;
        private string PatrolDiagnosis => PatrolFocalSigns ? "Suspected stroke" : PatrolWristDiagnosis;

        private string PatrolFinding(BodyPart site)
        {
            if (!PatrolVisit || _criticalExam < 0 || !_hasPulse) return null;
            if (site == BodyPart.Head) return PatrolFocalSigns ?
                "The right side of the mouth droops. His speech is slurred." :
                "His smile is even and he speaks clearly.";
            if (site == BodyPart.RightForearm && !PatrolFocalSigns)
                return "The wrist is tender. Bending it brings on the same pain.";
            if (site == BodyPart.RightHand) return PatrolFocalSigns ?
                "The right hand cannot hold the pass, even without pain." :
                "He can squeeze with the right hand, but stops when the wrist hurts.";
            if (site == BodyPart.LeftHand) return "The left hand grips firmly.";
            return null;
        }

        private string PatrolAssessmentIssue()
        {
            if (!_hasPulse) return "Recheck the wrist and compare it with the rhythm.";
            if (!CriticalSupported) return "Pulse felt. Support breathing.";
            if (_criticalExam < 0) return "Check the patient's speech and movement.";
            if (!_heardWitness) return "Ask the patrol partner when the officer last spoke clearly.";
            if (PatrolFocalSigns && _glucoseTime < 0 && !_glucoseReferred) return "Check glucose at a fingertip.";
            return "";
        }
    }
}
