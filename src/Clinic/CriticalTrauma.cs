namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string TraumaDiagnosisCue = "Update the working diagnosis to match the injury.";
        internal const string PenetratingAbdominalDiagnosis = "Penetrating abdominal injury";
        internal const string CartTraumaDiagnosis = "Abdominal injury with thigh fracture";
        private bool RodTrauma => _criticalIndex == CriticalCatalog.FallenSupportRod;
        private bool CartTrauma => _criticalIndex == CriticalCatalog.MaintenanceCart;
        internal bool DetailedTrauma => CriticalCatalog.IsNewTrauma(_criticalIndex);
        internal string TraumaDiagnosis => MajorLimbLoss ? AmputationDiagnosis : FingerReplantVisit ? FingerDiagnosis :
            RodTrauma ? PenetratingAbdominalDiagnosis :
            CartTrauma ? CartTraumaDiagnosis :
            _criticalIndex == CriticalCatalog.ServiceRailFall ? "Fracture" :
            _criticalIndex == CriticalCatalog.GateCrossfire ? "External wound" : "Internal injury";
        private string DetailedTraumaDiagnosisCue => CartTrauma
            ? "Record both the abdominal injury and the thigh fracture."
            : TraumaDiagnosisCue;
        private double _bleedingControlledAt = -1, _pressureAtBleedingControl;

        private void PrepareCriticalTrauma()
        {
            if (!DetailedTrauma && !RedTagVisit) return;
            _partInjuries = new PartInjury[(int)BodyPart.LeftFoot + 1];
            DressingsRemaining = 0;
            switch (_criticalIndex)
            {
                case CriticalCatalog.ServiceRailFall:
                    AddInjury(BodyPart.LeftLowerLeg,PartInjury.Fracture);
                    AddInjury(BodyPart.RightHand,PartInjury.Fracture);
                    break;
                case CriticalCatalog.MaintenanceCart:
                    AddInjury(BodyPart.LeftThigh,PartInjury.Bleeding | PartInjury.Fracture);
                    break;
                case CriticalCatalog.GateCrossfire:
                    AddInjury(BodyPart.RightForearm,PartInjury.Bleeding);
                    AddInjury(BodyPart.LeftThigh,PartInjury.Bleeding);
                    AddInjury(BodyPart.RightLowerLeg,PartInjury.Bleeding);
                    break;
                case CriticalCatalog.FallenSupportRod:
                    AddInjury(BodyPart.RightForearm,PartInjury.Bleeding);
                    break;
                case CriticalCatalog.SpareStamp:
                    AddInjury(BodyPart.RightForearm,PartInjury.Bleeding);
                    break;
                case CriticalCatalog.ServiceStepsBoot:
                    AddInjury(BodyPart.LeftLowerLeg,PartInjury.Bleeding);
                    AddInjury(BodyPart.LeftThigh,PartInjury.Bleeding);
                    break;
                case CriticalCatalog.GloveLeftBehind:
                    AddInjury(BodyPart.LeftHand,PartInjury.Bleeding);
                    break;
                case CriticalCatalog.RedTag:
                    AddInjury(BodyPart.RightForearm,PartInjury.Bleeding);
                    break;
            }
        }

        private double TraumaPressureLoss => 12 + .24 * _deathProgress + 3 * DressingsRemaining;

        private void RecordTraumaDressing()
        {
            if (RevolutionCompanionVisit && DressingsRemaining == 1) _revolutionThighDressedAt = _time;
            if (MajorLimbLoss && DressingsRemaining == 1) _limbControlAt = _time;
            if (_criticalIndex != CriticalCatalog.GateCrossfire || DressingsRemaining != 1) return;
            _bleedingControlledAt = _time;
            _pressureAtBleedingControl = TraumaPressureLoss;
        }

        private double ExternalBleedingPressureLoss()
        {
            if (_criticalIndex != CriticalCatalog.GateCrossfire) return 0;
            if (_bleedingControlledAt < 0) return TraumaPressureLoss;
            return _pressureAtBleedingControl * Clamp(1 - (_time - _bleedingControlledAt) / 17,0,1);
        }

        private string TraumaCareIssue()
        {
            if (!DetailedTrauma) return "";
            if (MajorLimbLoss) return LimbLossHandoverIssue();
            if (SplintsRemaining > 0) return "Splint the injured limbs before handover.";
            if (RodTrauma && (!_arterialConnected && _cuffMeasuredAt <= _securedAt)) return "Repeat the cuff pressure before handover.";
            if (FingerReplantVisit && _fingerSeated && _fingerFlowChecks < 2)
                return _fingerFlowChecks == 0 ? FingerSeatedCue : FingerSecondCheck;
            return "";
        }
    }
}
