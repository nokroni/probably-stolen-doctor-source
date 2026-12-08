namespace ProbablyStolenDoctor.Clinic
{
    internal enum ChestTriageStep
    {
        None, BreathingSupport, CallMedbay, AttachEcg, RecordEcg, WaitForEcg, Pressure, Oximeter, History, Exam
    }

    public sealed partial class ClinicSession
    {
        internal bool ChestTriageVisit => ChestComplaintVisit || IsCoronaryReferral || ChestWallVisit || ChestTrauma;
        internal bool ChestResuscitationNeeded => ChestTriageVisit && ChestCareInProgress && !_hasPulse;

        private bool ChestOxygenLow => _view.OxygenSaturation.Validity == MeasurementValidity.Reliable &&
            _view.OxygenSaturation.Value < 88;

        private bool ChestPressureLow => RecentPressure && ObservedSystolic < 90;

        private bool ChestNeedsBreathingSupport => !BreathReachesPatient && !EcmoCirculationSupported &&
            (ChestOxygenLow || CardiogenicShockVisit || PulmonaryEmbolismShock && _oxygen < 86);

        // These findings allow booking transport while the local workup is in progress.
        // The case still owns the actual handover and treatment prerequisites.
        private bool ChestCrewUrgent => ChestComplaintVisit && _hasPulse &&
            (ChestPressureLow || ChestOxygenLow || CardiogenicShockVisit || PulmonaryEmbolismShock || EsophagealSurgicalReferralReady ||
             AorticRuptureVisit && _examAt >= 0 || AorticSurgeryVisit && CardiacObservationsReady);

        internal bool ComplaintCanBookTransport => ComplaintMayTransfer || ChestCrewUrgent;

        internal ChestTriageStep GetChestTriageStep(bool ecg,bool recorder,bool cuff,bool probe,bool breathingSupport)
        {
            if (!ChestTriageVisit || !ChestCareInProgress || !_hasPulse || HandsOccupied || BodyExamRunning || _view.CprActive)
                return ChestTriageStep.None;
            if (ChestNeedsBreathingSupport && breathingSupport) return ChestTriageStep.BreathingSupport;
            if (ChestCrewUrgent && !TransferBooked) return ChestTriageStep.CallMedbay;

            // Scoped complication care and observation keep their own next step.
            if (TamponadePending || ChestTrauma || ChaseDispatch || OneRideVisit || _view.CanHandover ||
                _view.HandoverReason is "Observe the patient a little longer." or ObservationPaused ||
                IsChartDiagnosisCue(_view.HandoverReason) || ChestLocalRestStarted || _cardiacTreatedAt >= 0 ||
                PulmonaryScanRead || EsophagealTransferScanRead || _cardiacCtRead || CardiacMarkerSamplePending || CardiacMarkerRecorded ||
                _view.Stage == ClinicStage.Recovery && CoronaryArrest)
                return ChestTriageStep.None;

            bool history = PatientCanAnswerHistory && (ChestComplaintVisit && !_chestComplaintHistoryTaken ||
                BuildingSecondOpinionVisit && !_buildingHistoryTaken);
            bool exam = _examAt < 0;
            if (recorder && _lastPrint < 0)
            {
                if (!_view.EcgConnected) return ChestTriageStep.AttachEcg;
                if (MachineSeconds(CriticalAction.TwelveLead) > 0)
                    return history ? ChestTriageStep.History : exam ? ChestTriageStep.Exam : ChestTriageStep.WaitForEcg;
                return ChestTriageStep.RecordEcg;
            }
            if (ecg && !_view.EcgConnected && (CardiovascularVisit || IsCoronaryReferral || UrgentComplaintVisit))
                return ChestTriageStep.AttachEcg;
            if (cuff && !_hasSuccessfulCuff && !_arterialConnected && !_view.CuffMeasuring) return ChestTriageStep.Pressure;
            if (probe && !_view.OximeterConnected) return ChestTriageStep.Oximeter;
            if (history) return ChestTriageStep.History;
            return exam ? ChestTriageStep.Exam : ChestTriageStep.None;
        }

        private bool ChestCareInProgress => _view.Stage != ClinicStage.AwaitingAdmission && !IsTerminal;
        private bool ChestLocalRestStarted => _recoveryStarted >= 0 &&
            (ChestWallVisit || ChestComplaintVisit && !UrgentComplaintVisit && !CardiovascularVisit);
    }
}
