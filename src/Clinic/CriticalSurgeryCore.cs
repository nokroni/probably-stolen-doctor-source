using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string CaptureKey = "capturecassette", CouplerKey = "fingercoupler";
        internal const string CaptureCaption = "Capture in surgery core", CoreSealCaption = "Close with surgery core",
            CoreReplantCaption = "Seat finger in microscope cradle", FingerConsentCaption = "Check cassette and ask consent",
            DigitFlowCaption = "Check flow at finger", FingerDiagnosis = "Left index finger severance";
        internal const string RodCapturedCue = "The rod is out. The wound is still bleeding.",
            RodSealedCue = "The core seal is closed. Recheck pressure.",
            FingerSeatedCue = "The segment is seated. Check circulation at the finger.",
            FingerFlowPresent = "Color returns to the fingertip on this check.",
            FingerFlowPoor = "Fingertip flow is still weak. Tell the Medbay crew.",
            FingerSecondCheck = "Let the cradle settle, then check flow again.";
        private bool _rodCaptured, _fingerConsent, _fingerSeated;
        private double _rodSealAt = -1, _preSealSystolic, _preSealDiastolic;
        private double _fingerSeatedAt = -1, _fingerFlowEnd = -1, _fingerFlowAt = -1;
        private int _fingerFlowChecks;
        private string _digitFlowFinding = "";

        internal bool FingerReplantVisit => _criticalIndex == CriticalCatalog.GloveLeftBehind;
        internal bool RodCaptured => _rodCaptured;
        internal bool NeedsRodSeal => _rodCaptured && (SecondWorkOrderVisit ? !_workOrderThighSealed : !_repaired);
        private bool FragmentNeedsBrace => (PenetratingWound || WorkOrderThighFragment) && !_fragmentSecured && !_rodCaptured;
        private BodyPart FragmentSite => WorkOrderThighFragment ? BodyPart.LeftThigh : _critical.Site;
        internal BodyPart CoreSourceSite => WorkOrderThighFragment ? BodyPart.LeftThigh : BodyPart.Abdomen;
        internal bool ShowCoreCapture => !_rodCaptured && _transfused && (RodTrauma && !_repaired &&
            _repairEnd <= 0 && _scanAtSource || WorkOrderThighFragment && _workOrderThighScan);
        internal bool ShowCoreSeal => NeedsRodSeal;
        internal bool FingerConsent => _fingerConsent;
        internal bool FingerSeated => _fingerSeated;
        internal string DigitFlowFinding => _digitFlowFinding;
        internal double LastCoreLatch { get; private set; } = -1;
        internal BodyPart LastCoreSite { get; private set; }

        private string CoreSupportIssue()
        {
            if (!_hasPulse || !CriticalSupported) return "Establish circulation and breathing support first.";
            if (!RecentPressure) return BloodPressureCue;
            PatientPressure(out double systolic,out _);
            return systolic < 80 ? "Support circulation before using the surgery core." : null;
        }

        private string CoreProcedureIssue(CriticalAction action,BodyPart site)
        {
            if (site != (action == CriticalAction.CoreReplant ? BodyPart.LeftHand : CoreSourceSite))
                return "Select the affected area on the patient.";
            if (action == CriticalAction.CoreCapture && !ShowCoreCapture)
                return "Confirm the rod on ultrasound and complete blood replacement.";
            if (action == CriticalAction.CoreSeal && !NeedsRodSeal)
                return "There is no open capture site to close.";
            if (action == CriticalAction.CoreReplant)
            {
                if (!FingerReplantVisit || !_fingerConsent || _fingerSeated) return "Check the tissue cassette and ask consent first.";
                if (_time >= 190) return "The cassette's viability indicator expired. Dress and arrange transfer.";
            }
            return CoreSupportIssue();
        }

        private bool StartCoreProcedure(CriticalAction action,BodyPart site,Func<string,bool> hasStock,
            Func<string,DoseResult> administer,Func<CriticalGear,double,bool> spend,
            Func<CriticalGear,double,Func<bool>,bool> runPoweredOperation)
        {
            PartTreatment treatment = action == CriticalAction.CoreCapture ? PartTreatment.CoreCapture :
                action == CriticalAction.CoreSeal ? PartTreatment.CoreSeal : PartTreatment.CoreReplant;
            string key = StockFor(action);
            ActiveProcedure = new ProcedureGesture(site,treatment);
            _completeProcedure = () =>
            {
                string issue = CriticalActionIssue(action,site);
                if (issue != null) return Reject(issue);
                const string stockUnavailable = "The selected surgical stock is no longer available.";
                if (administer == null || hasStock == null || !hasStock(key)) return Reject(stockUnavailable);
                bool stockRejected = false;
                bool CommitStock()
                {
                    stockRejected = administer(key) != DoseResult.Responded;
                    return !stockRejected;
                }
                int cost = DeviceCost(action);
                bool committed = runPoweredOperation != null ? runPoweredOperation(CriticalGear.Surgery,cost,CommitStock) :
                    spend?.Invoke(CriticalGear.Surgery,cost) == true && CommitStock();
                if (!committed) return Reject(stockRejected ? stockUnavailable : "Not enough battery power.");
                if (action == CriticalAction.CoreCapture)
                {
                    SetRodCaptured();
                    return Accept(SecondWorkOrderVisit ? WorkOrderFinding(BodyPart.LeftThigh) : RodCapturedCue);
                }
                if (action == CriticalAction.CoreSeal)
                {
                    SetRodSealed();
                    return Accept(RodSealedCue);
                }
                SetFingerSeated();
                return Accept(FingerSeatedCue);
            };
            return Accept(treatment == PartTreatment.CoreCapture ? CaptureCaption :
                treatment == PartTreatment.CoreSeal ? CoreSealCaption : CoreReplantCaption);
        }

        private void SetRodCaptured(bool record = true)
        {
            if (_rodCaptured) return;
            _rodCaptured = true;
            _securedAt = _time;
            if (SecondWorkOrderVisit)
            {
                _workOrderThighScan = true;
                _workOrderBloodLoss = Clamp(_workOrderBloodLoss+.17,0,1);
                // Removing the fragment exposes fresh bleeding. Old cloth cannot seal it again.
                _pressurePrepared[(int)CoreSourceSite] = false;
                if (record && DressingLayersApplied(CoreSourceSite)>0) RemoveDressingLayers(CoreSourceSite);
                if ((InjuryAt(CoreSourceSite) & PartInjury.Dressed) != 0)
                {
                    _partInjuries[(int)CoreSourceSite] &= ~PartInjury.Dressed;
                    DressingsRemaining++;
                }
            }
            else
            {
                _scanAtSource = true;
                _scanTime = _time;
                ScanFinding = RodCapturedCue;
                AddInjury(BodyPart.Abdomen,PartInjury.Bleeding);
            }
            if (record) RecordCoreCommit(CareRecordKind.CoreCapture,CoreSourceSite);
        }

        private void SetRodSealed(bool record = true)
        {
            if (SecondWorkOrderVisit) _workOrderThighSealed = true;
            else
            {
                if (_repaired) return;
                CriticalPressure(out _preSealSystolic,out _preSealDiastolic);
                _rodSealAt = _time;
                _repaired = true;
            }
            if ((InjuryAt(CoreSourceSite) & PartInjury.Dressed) == 0)
                CompleteDressing(CoreSourceSite,record:false);
            _securedAt = _time;
            if (record) RecordCoreCommit(CareRecordKind.CoreSeal,CoreSourceSite);
        }

        private void BlendPressureAfterSeal(ref double s,ref double d)
        {
            if (_rodSealAt < 0 || _time - _rodSealAt >= 12) return;
            double recovery = Clamp((_time-_rodSealAt)/12,0,1);
            s = _preSealSystolic + (s-_preSealSystolic)*recovery;
            d = _preSealDiastolic + (d-_preSealDiastolic)*recovery;
        }

        private void SetFingerSeated(bool record = true)
        {
            _fingerSeated = true;
            _fingerConsent = true;
            _fingerSeatedAt = _time;
            if (record) RecordCoreCommit(CareRecordKind.FingerSeated,BodyPart.LeftHand);
        }

        private void RecordCoreCommit(CareRecordKind kind,BodyPart site)
        {
            LastCoreLatch = _time;
            LastCoreSite = site;
            CareJournal.Add(kind,_time,site);
            RecordEquipmentUse(ClinicEquipmentUse.Surgery,site,repeat:true);
            _assessmentRevision++;
            Emit(ClinicEventKind.CoreLatched,"");
        }

        private string FingerAtSite(BodyPart part)
        {
            if (!FingerReplantVisit || part != BodyPart.LeftHand || _criticalExam < 0) return "";
            if (!_fingerSeated) return _critical.Finding;
            return _digitFlowFinding.Length == 0 ? FingerSeatedCue : _digitFlowFinding;
        }

        private string DigitFlowIssue(BodyPart site)
        {
            if (!FingerReplantVisit || !_fingerSeated || site != BodyPart.LeftHand) return "Seat the finger before checking local flow.";
            if (_fingerFlowEnd >= 0) return "Checking fingertip flow.";
            if (_time - System.Math.Max(_fingerFlowAt,_fingerSeatedAt) < 7) return FingerSecondCheck;
            return null;
        }

        private void AdvanceDigitFlow()
        {
            if (_fingerFlowEnd < 0 || _time < _fingerFlowEnd) return;
            _fingerFlowEnd = -1;
            _fingerFlowAt = _time;
            _fingerFlowChecks++;
            PatientPressure(out double pressure,out _);
            _digitFlowFinding = _hasPulse && pressure >= 90 ? FingerFlowPresent : FingerFlowPoor;
            CareJournal.Add(CareRecordKind.DigitFlow,_time,BodyPart.LeftHand,value:_digitFlowFinding == FingerFlowPresent ? 1 : 0);
            CriticalFeedback(_digitFlowFinding);
        }

        private void RestoreCoreProcedure(Func<string,DoseResult> saved)
        {
            if ((RodTrauma || WorkOrderThighFragment) && saved(CaptureKey) == DoseResult.Responded)
            {
                SetRodCaptured(record:false);
                if (saved("sterile") == DoseResult.Responded) SetRodSealed(record:false);
            }
            if (FingerReplantVisit && saved(CouplerKey) == DoseResult.Responded) SetFingerSeated(record:false);
        }
    }
}
