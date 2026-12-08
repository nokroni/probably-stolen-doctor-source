using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string WorkOrderAirDiagnosis = "Right chest air and left thigh bleeding";
        internal const string WorkOrderBloodDiagnosis = "Right chest blood and left thigh bleeding";
        internal const string WorkOrderUndetermined = "Chest and thigh trauma, source under review";
        internal const string WorkOrderJacketCue = "Open the jacket and examine the right chest.";
        internal const string WorkOrderThighCue = "Check the left thigh. The trouser leg is wet.";
        internal const string WorkOrderPressureCue = "Oxygen is only one reading. Check pressure again.";
        internal const string WorkOrderReportCue = "Open the handover record and choose what to send with the patient.";
        internal const string WorkOrderDiagnosisCue = "Select a working diagnosis that fits the chest and thigh findings.";
        internal const string WorkOrderLocalPressureCue = "Control bleeding at the left thigh.";
        internal const string WorkOrderBraceCue = "Brace the object at the left thigh or use the core after imaging.";
        internal const string WorkOrderAskCaption = "Ask the clerk";
        internal const string WorkOrderJacketCaption = "Open jacket";
        internal const string WorkOrderCompareCaption = "Compare oxygen and pressure";
        internal const string WorkOrderFactsCaption = "Send medical findings only";
        internal const string WorkOrderSignCaption = "Sign employer's copy";
        internal const string WorkOrderClerkAccount =
            "I helped lift her out. The foreman wrote 'employee slipped' on his form. The apprentice saw the impact. I didn't.";

        internal bool SecondWorkOrderVisit => _criticalIndex == CriticalCatalog.SecondWorkOrder;
        internal bool WorkOrderChestBlood => SecondWorkOrderVisit && (_seed & 1) != 0;
        internal bool WorkOrderThighFragment => SecondWorkOrderVisit && (_seed & 2) != 0;
        private bool _workOrderJacket, _workOrderWitness, _workOrderThighScan, _workOrderThighSealed, _workOrderThighChecked;
        private int _workOrderReport;
        private bool _workOrderCompared;
        private double _workOrderBloodLoss = .16, _workOrderRebleedAt = -1;
        private bool WorkOrderRelapseDraw => WorkOrderChestBlood && (_seed & 4) != 0;
        private const string WorkOrderRebleedNote = "Fresh blood is collecting in the chest drain again.";
        private const double WorkOrderBleedingTransportPressure = 76;
        private string WorkOrderRebleedAlert => SecondWorkOrderVisit && _workOrderRebleedAt >= 0 && !_repaired ? WorkOrderRebleedNote : null;
        private bool WorkOrderSupportedCrewWatch => SecondWorkOrderVisit && _workOrderRebleedAt >= 0 && !_repaired &&
            CrewBooked && CriticalCrewSeconds == 0 && _hasPulse && BreathReachesPatient &&
            (_ventRunning || BagMaskDelivering) && WorkOrderPressureAfterRebleed;

        internal int WorkOrderReport => _workOrderReport;
        internal bool WorkOrderJacketOpen => _workOrderJacket;
        internal bool WorkOrderWitnessRead => _workOrderWitness;
        internal bool WorkOrderChestScanned => _scanAtSource;
        internal bool WorkOrderThighScanned => _workOrderThighScan;
        internal bool WorkOrderThighObserved => SecondWorkOrderVisit && _workOrderThighChecked;
        internal bool WorkOrderTransfusionReady => SecondWorkOrderVisit && !_transfused && _bloodEnd <= 0 &&
            WorkOrderThighObserved && LowPressureObserved;
        internal bool WorkOrderNeedsThigh => SecondWorkOrderVisit && WorkOrderThighObserved &&
            (DressingsRemaining > 0 || WorkOrderThighFragment && !_workOrderThighScan);
        internal bool WorkOrderNeedsChest => SecondWorkOrderVisit && (!_workOrderJacket || _criticalExam < 0);
        internal bool WorkOrderNeedsPressure => SecondWorkOrderVisit && WorkOrderThighObserved &&
            (!RecentPressure || _workOrderRebleedAt >= 0 && !WorkOrderPressureAfterRebleed);

        private void PrepareWorkOrder()
        {
            if (!SecondWorkOrderVisit) return;
            CareJournal.Name(_critical.Title);
            _partInjuries = new PartInjury[(int)BodyPart.LeftFoot + 1];
            DressingsRemaining = 0;
            AddInjury(BodyPart.LeftThigh,PartInjury.Bleeding);
        }

        private void ObserveWorkOrder()
        {
            if (!SecondWorkOrderVisit) return;
            if (CanObserve(BodyPart.Chest)) _workOrderJacket = true;
            _workOrderThighChecked = true;
        }

        private string WorkOrderFinding(BodyPart part)
        {
            if (!SecondWorkOrderVisit) return "";
            if (part == BodyPart.Chest)
            {
                if (!_workOrderJacket) return "The right side of the jacket has a deep crease. Open it to see the chest.";
                if (ChestDrainPlaced && PleuralDrainRecovery >= .6)
                    return WorkOrderRebleedAlert ?? "The right side rises more evenly. Recheck circulation.";
                return "A fresh bruise under the jacket. The right side lags when the patient breathes.";
            }
            if (part != BodyPart.LeftThigh || !WorkOrderThighObserved) return "";
            if (WorkOrderThighFragment && !_rodCaptured)
                return _fragmentSecured ? "The brace is holding the object at the left thigh." :
                    "A metal piece projects from the left thigh. Blood is pooling beneath the leg.";
            if ((InjuryAt(part) & PartInjury.Dressed) != 0)
                return "The left thigh dressing is holding.";
            return _rodCaptured ? "The metal is out. The thigh is still bleeding." :
                "The left thigh has a deep cut with steady bleeding.";
        }

        private string WorkOrderChestScan() => WorkOrderChestBlood ?
            "Sliding is reduced on the right. Fluid has collected at the right base." :
            "Sliding stops at the bruised right chest. No fluid is visible at the base.";

        internal string WorkOrderThighScan() => _rodCaptured ?
            "The object is no longer in the left thigh. Recheck the surrounding wound." :
            "The scan maps a contained object at the left thigh. The surgery core has a clear capture path.";

        private void AdvanceWorkOrder()
        {
            if (!SecondWorkOrderVisit) return;
            bool thighOpen = (InjuryAt(BodyPart.LeftThigh) & PartInjury.Dressed) == 0;
            double thighLoss = thighOpen ? (_rodCaptured ? .0075 : WorkOrderThighFragment ? .0025 : .0055) *
                ExternalBleedRateMultiplier : 0;
            double chestLoss = WorkOrderChestBlood && !_repaired ? .00125 * (1 - PleuralDrainRecovery) : 0;
            if (WorkOrderRelapseDraw && ChestDrainPlaced && !_repaired)
            {
                if (_workOrderRebleedAt < 0 && _time - _pleuralDrainAt >= 22 + (uint)(_seed >> 3) % 7)
                    _workOrderRebleedAt = _time;
                if (_workOrderRebleedAt >= 0)
                    chestLoss += _time - _workOrderRebleedAt < 17 ? .0122 : .00025;
            }
            _workOrderBloodLoss = Clamp(_workOrderBloodLoss + Step * (thighLoss+chestLoss),0,1);
        }

        private void WorkOrderPressure(out double s,out double d)
        {
            double loss = Math.Max(0,_workOrderBloodLoss - .33 * TransfusionProgress);
            s = 117 - 72 * loss - 7 * (1-PleuralDrainRecovery);
            d = 74 - 47 * loss - 4 * (1-PleuralDrainRecovery);
        }

        private double WorkOrderInsult => .46 * Math.Max(0,_workOrderBloodLoss-.33*TransfusionProgress) +
            .16 * (1-PleuralDrainRecovery) + (DressingsRemaining > 0 ? .15 : 0);

        private string WorkOrderBloodIssue()
        {
            if (_bloodEnd > 0) return BloodRunningCue;
            if (_transfused) return "Replacement blood is already recorded.";
            if (!_hasPulse) return "Reassess circulation before giving blood.";
            if (!WorkOrderThighObserved) return WorkOrderThighCue;
            if (!RecentPressure) return BloodPressureCue;
            return LowPressureObserved ? null : "Pressure is not low. Recheck before giving blood.";
        }

        private string RecordWorkOrderChestRescan()
        {
            if (!WorkOrderChestBlood || PleuralDrainRecovery < .6 || _repaired) return null;
            return _workOrderRebleedAt >= 0 ? "New blood has collected above the right drain." :
                "The fluid pocket at the right base is smaller.";
        }

        private bool WorkOrderPressureAfterRebleed => _arterialConnected && _hasPulse ||
            RecentPressure && _view.Systolic.LastUpdated >= _workOrderRebleedAt;

        private bool WorkOrderDiagnosisFits =>
            WorkingDiagnosis == (WorkOrderChestBlood ? WorkOrderBloodDiagnosis : WorkOrderAirDiagnosis) ||
            WorkingDiagnosis == WorkOrderUndetermined && !ChestDrainPlaced;

        private string WorkOrderCauseIssue(bool onCircuit=false)
        {
            if (!_workOrderJacket || _criticalExam < 0 || !WorkOrderThighObserved) return WorkOrderJacketCue;
            if (WorkOrderThighFragment && !_fragmentSecured && !_rodCaptured) return WorkOrderBraceCue;
            if (DressingsRemaining > 0) return WorkOrderLocalPressureCue;
            if (!_hasPulse && !(onCircuit && EcmoCirculationSupported)) return "Recheck the wrist and compare it with the rhythm.";
            if (onCircuit ? CirculatingOxygen < 78 : !CriticalSupported || _oxygen < 78)
                return "Support breathing and check the injured chest.";
            if (_workOrderRebleedAt >= 0 && !_repaired && !WorkOrderPressureAfterRebleed)
                return "The drain is filling with blood again. Check the current pressure.";
            if (!RecentPressure) return WorkOrderPressureCue;
            if (_workOrderReport == 0) return WorkOrderDiagnosisFits ? WorkOrderReportCue : WorkOrderDiagnosisCue;
            return "";
        }

        private bool WorkOrderObservationsReady => _view.OxygenSaturation.Validity == MeasurementValidity.Reliable &&
            _view.OxygenSaturation.Age <= 12 && RecentPressure;
        private bool WorkOrderReportMeasurementsReady => _criticalExam >= 0 && WorkOrderThighObserved && RecentPressure;

        private string WorkOrderActionIssue(CriticalAction action,BodyPart site)
        {
            if (!SecondWorkOrderVisit) return "Action is unavailable.";
            switch (action)
            {
                case CriticalAction.WorkOrderJacket:
                    return site == BodyPart.Chest && !_workOrderJacket ? null : "Select the chest while the jacket is fastened.";
                case CriticalAction.WorkOrderWitness:
                    return _workOrderWitness ? "The clerk's account has been recorded." : null;
                case CriticalAction.WorkOrderCompare:
                    return WorkOrderObservationsReady ? null : "Connect the finger probe and take a fresh pressure.";
                case CriticalAction.WorkOrderSign:
                    if (!_workOrderWitness) return "Ask what the clerk saw before signing.";
                    goto case CriticalAction.WorkOrderFacts;
                case CriticalAction.WorkOrderFacts:
                    if (_workOrderReport != 0) return "The handover record is filed.";
                    if (!WorkOrderReportMeasurementsReady) return "Examine both sites and take a current pressure.";
                    if (!WorkOrderDiagnosisFits) return WorkOrderDiagnosisCue;
                    return null;
                default:
                    return "Action is unavailable.";
            }
        }

        private bool DoWorkOrderAction(CriticalAction action)
        {
            switch (action)
            {
                case CriticalAction.WorkOrderJacket:
                    _workOrderJacket = true;
                    return Accept(WorkOrderFinding(BodyPart.Chest));
                case CriticalAction.WorkOrderWitness:
                    RecordHistory(ref _workOrderWitness);
                    return Accept(WorkOrderClerkAccount);
                case CriticalAction.WorkOrderCompare:
                    _workOrderCompared = true;
                    double pressure = _arterialConnected ? ArtSystolic : _view.Systolic.Value;
                    double oxygen = _view.OxygenSaturation.Value;
                    CareJournal.Add(CareRecordKind.WorkOrderComparison,_time,BodyPart.Chest,value:pressure,secondaryValue:oxygen);
                    return Accept(oxygen >= 90 && pressure < 96 ?
                        "Oxygen is holding. The pressure is still low." : "Both readings are in the handover record.");
                case CriticalAction.WorkOrderSign:
                case CriticalAction.WorkOrderFacts:
                    _workOrderReport = action == CriticalAction.WorkOrderSign ? 2 : 1;
                    CareJournal.Add(CareRecordKind.WorkOrderReport,_time,value:_workOrderReport);
                    return Accept(_workOrderReport == 2 ? "The employer's copy is signed." : "Only the medical findings go with the crew.");
                default:
                    return false;
            }
        }
    }
}
