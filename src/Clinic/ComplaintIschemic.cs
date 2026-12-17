using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string NstemiDiagnosis = "Non-ST-elevation myocardial infarction (NSTEMI)";
        internal const string UnstableAnginaDiagnosis = "Unstable angina";
        internal const string CardiacMarkerCue = "Sample cardiac markers at a forearm.";
        internal const string CardiacMarkerPendingCue = "The marker panel is running. Keep the patient monitored.";
        internal const string IschemicDiagnosisTooBroadCue = "The recorded coronary diagnosis is too broad for handover.";
        internal const string IschemicDiagnosisMismatchCue = "The recorded diagnosis does not fit the cardiac marker result.";
        private const string MarkerRecordedCue = "The cardiac marker result is already filed.";
        private const string IschemicHistory = "It felt like a weight on my chest when I was working. This time it came back while I was sitting down.";
        private const string IschemicExam = "Air moves evenly on both sides. The wrist pulses match. Pressing on the chest doesn't bring back the pressure.";
        private const string MarkerElevated = "Troponin rose on the short-interval panel.";
        private const string MarkerWithinRange = "Troponin stayed within range on the short-interval panel.";
        private const string IschemicHandoverNote = "Medbay received the chest findings for urgent coronary review.";
        private static readonly IReadOnlyList<string> IschemicEvidenceDifferential = Array.AsReadOnly(new[]
        { UncertainCardiac, "Coronary syndrome", NstemiDiagnosis, UnstableAnginaDiagnosis });

        private double _cardiacMarkerDue = -1;
        private bool _cardiacIschemicTrace;

        internal bool NonElevationAcsVisit => CardiacPresentation is CardiovascularPresentation.Nstemi or CardiovascularPresentation.UnstableAngina;
        internal int MarkerSeconds => _cardiacMarkerDue<0 ? 0 : Math.Max(1,(int)Math.Ceiling(_cardiacMarkerDue-_time));
        internal bool CardiacMarkerSamplePending => _cardiacMarkerDue >= 0;
        internal bool CardiacMarkerRecorded { get; private set; }
        private bool CardiacMarkerEquipped => CriticalDevice(CriticalGear.Laboratory);
        internal bool CardiacMarkerCanSample => NonElevationAcsVisit && CardiacMarkerEquipped && !CardiacMarkerRecorded && !CardiacMarkerSamplePending;

        private string CardiacMarkerIssue() => CardiacMarkerRecorded ? MarkerRecordedCue :
            CardiacMarkerSamplePending ? CardiacMarkerPendingCue : null;

        private bool StartCardiacMarker()
        {
            _cardiacMarkerDue = _time + 8;
            return Accept(CardiacMarkerPendingCue);
        }

        private void AdvanceCardiacMarker()
        {
            if (!CardiacMarkerSamplePending || _time < _cardiacMarkerDue) return;
            _cardiacMarkerDue = -1;
            CardiacMarkerRecorded = true;
            LastChemistryAt = _time;
            SampleFinding = CardiacPresentation == CardiovascularPresentation.Nstemi ? MarkerElevated : MarkerWithinRange;
            CareJournal.Filings.Add(ChartFilingKind.Laboratory);
            CareJournal.Add(CareRecordKind.CardiovascularCare,_time,diagnosis:SampleFinding);
            CriticalFeedback(SampleFinding,finding:true);
        }

        private string IschemicDispositionIssue()
        {
            if (!CardiacObservationsReady) return "Take the history and examine the chest.";
            if (!_cardiacIschemicTrace && _monitorChannelPowered && CriticalDevice(CriticalGear.TwelveLead))
                return MonitorReadable ? "Acquire a 12-lead for urgent coronary review." : "Connect ECG first.";
            if (CardiacMarkerSamplePending) return CardiacMarkerPendingCue;
            if (CardiacMarkerCanSample) return CardiacMarkerCue;

            bool diagnosisFits = CardiovascularDiagnosisEstablished ? WorkingDiagnosis == CardiacDiagnosis :
                WorkingDiagnosis is "Coronary syndrome" or UncertainCardiac;
            if (!diagnosisFits)
            {
                if (WorkingDiagnosis == null || !CardiovascularDiagnosisEstablished)
                    return "Record a working diagnosis for monitored transfer.";
                return WorkingDiagnosis is "Coronary syndrome" or UncertainCardiac ?
                    IschemicDiagnosisTooBroadCue : IschemicDiagnosisMismatchCue;
            }
            if (!TransferBooked) return "Request monitored transfer to Medbay.";
            return TransferSeconds > 0 ? "The Medbay crew is on its way." : "";
        }
    }
}
