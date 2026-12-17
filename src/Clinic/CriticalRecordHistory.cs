namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal bool PatientCanAnswerHistory =>
            !Manikin && _hasPulse && _organs.Brain >= AlertBrainReserve && (!Overdose || CriticalBreathes);

        private bool ChartActionsAvailable => _view.Stage != ClinicStage.AwaitingAdmission && !IsTerminal && !_recoveryMonitor && !HandsOccupied;

        internal bool ChartActionPending => _view.Stage == ClinicStage.AwaitingAdmission ||
            ChartDiagnosisPending || ChartHistoryActionsPending || ChartExposurePending;

        internal bool ChartHistoryActionsPending => ChartHistoryPending || ChartFirstAidPending || ChartTransferScanPending ||
            ChartWorkOrderActionPending(CriticalAction.WorkOrderCompare) || ChartWorkOrderActionPending(CriticalAction.WorkOrderFacts);

        internal bool ChartHistoryPending
        {
            get
            {
                if (!ChartActionsAvailable) return false;
                if (HasWitnessSlip)
                    return !_heardWitness && CriticalActionIssue(CriticalAction.AskWitness,BodyPart.None) == null;
                if (SecondWorkOrderVisit) return ChartWorkOrderActionPending(CriticalAction.WorkOrderWitness);
                if (!StockRoomExposure && !PatientCanAnswerHistory) return false;
                if (IsNativeMedicineChart) return IsCriticalAlive && (_nativeHistoryAt < 0 || CanDiscussRecovery || RecoveryDosePending ||
                    QuietPurchaseRecheck && !_shoulderRechecked && QuietPurchaseRecheckIssue == null ||
                    FaintingFollowup && !_faintingRechecked && FaintingRecheckIssue == null);
                return !_view.CprActive && (BuildingSecondOpinionVisit && !_buildingHistoryTaken ||
                    LaundryVisit && IsCriticalAlive && !_laundryHistoryTaken ||
                    IsComplaintVisit && string.IsNullOrEmpty(ComplaintHistoryFinding));
            }
        }

        internal bool ChartFirstAidPending => ChartActionsAvailable && CanAskFaintingFirstAid && IsCriticalAlive && PatientCanAnswerHistory;
        internal bool ChartExposurePending => ChartActionsAvailable && !SecondWorkOrderVisit && HasExposureClue && !_exposureChecked &&
            CriticalActionIssue(CriticalAction.InspectExposure,BodyPart.None) == null;
        internal bool ChartTransferScanPending => CanReadEsophagealTransferScan ||
            ChartActionsAvailable && !_pulmonaryScanRead && CanReadPulmonaryScan && MedicalHandsFree;

        internal bool ChartWorkOrderActionPending(CriticalAction action) => ChartActionsAvailable && SecondWorkOrderVisit &&
            (action != CriticalAction.WorkOrderCompare || !_workOrderCompared) && CriticalActionIssue(action,BodyPart.None) == null;
    }
}
