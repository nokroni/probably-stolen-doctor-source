using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private readonly int _licenseTier;
        private bool _heparinGiven, _ischemicArrest, _reperfusionArrest, _coronaryWardRequested;
        private double _ischemiaTime, _reperfusionWork, _reperfusedAt = -1, _coronaryPulseRestored = -1;
        private double _coronaryArrestAt = -1;
        private double _coronaryBlueBloodAt = -1;
        internal bool IsCoronaryReferral => _medicalCase == MedicalCase.Coronary;
        internal bool CoronaryCase => IsCoronaryReferral || CriticalHas(Care.ST | Care.ACS);
        internal bool CoronaryStElevation => CriticalHas(Care.ST) || RideFlare ||
            IsCoronaryReferral && (_seed & 12) == 0 && _anteriorCoronary != AnteriorCoronaryPresentation.DeWinter;
        internal bool CoronaryReperfused => _reperfusedAt >= 0;
        internal bool CanRequestCoronaryWard => !ChaseDispatch && !_coronaryWardRequested &&
            (CoronaryReperfused || InfarctNeedsCardiacCrew && !(IsCriticalReferral ? CrewBooked : TransferBooked));
        internal bool CoronaryTreatmentLicensed => CoronaryCase && _licenseTier >= 4;
        internal bool CoronaryArrest => _ischemicArrest || _reperfusionArrest;
        internal bool CoronaryTreatmentRunning => _reperfusionWork > 0;
        private bool CriticalCoronaryRisk => CriticalHas(Care.Recur);
        private uint CoronaryRoll => AdmissionSample(_seed);
        private bool DiseaseComplicationDraw(uint draw,int percent) =>
            draw % 100 < (_doubleDiseaseComplications ? Math.Min(100,2*percent) : percent);
        private bool CoronaryRecheckDue => _lastPrint <= Math.Max(Math.Max(_reperfusedAt,_coronaryPulseRestored),_tamponadeRepairedAt);
        private double CoronaryInsult => CoronaryReperfused || !_hasPulse || WellensVisit ? 0 :
            (_coronaryPulseRestored >= 0 && _view.AirwaySupported && _time - _coronaryPulseRestored < 40 ? .14 : .40) *
            (1 - .55 * MedicineBridgeEffect(_coronaryBlueBloodAt));
        internal bool ShowCoronaryBlueBlood => CoronaryCase && _licenseTier >= 3 && PrintRaised && !CoronaryReperfused;
        private double CoronaryBlueBloodEffect => MedicineBridgeEffect(_coronaryBlueBloodAt);
        internal const string CoronaryBlueBloodNote = "Blue Blood is supporting circulation. Continue coronary care.";

        private string CoronaryBlueBloodIssue()
        {
            if (_licenseTier < 3) return "Blue Blood requires a Grade III license.";
            if (_coronaryBlueBloodAt >= 0) return "Blue Blood has already been given.";
            if (!_hasPulse || _view.CprActive) return "Restore circulation first.";
            if (ChaseDispatch && !ChaseOrganized) return "Compare wrist, rhythm and pressure before choosing a mode.";
            if (CoronaryReperfused) return "Action is unavailable.";
            if (!PrintRaised) return "Blue Blood needs documented regional ST elevation.";
            return !MonitorReadable ? "Connect ECG first." : null;
        }

        private string CoronaryActionIssue(CriticalAction action, BodyPart site)
        {
            if (!CoronaryTreatmentLicensed) return "Grade IV license required.";
            if (!_hasPulse || _view.CprActive) return "Restore circulation first.";
            if (ChaseDispatch && !ChaseOrganized) return "Compare wrist, rhythm and pressure before choosing a mode.";
            if ((IsCoronaryReferral ? _examAt : _criticalExam) < 0) return "Examine the patient first.";
            if (_lastPrint < 0) return "Acquire the diagnostic tracing.";
            if (ChaseDispatch && !_chaseConfirmedStemi) return "Acquire the diagnostic tracing.";
            if (WellensVisit) return WellensPrintFinding;
            if (CoronaryReperfused || CoronaryTreatmentRunning) return "Action is unavailable.";
            if (action == CriticalAction.GiveHeparin)
                return _heparinGiven ? "Heparin recorded." : null;
            if (site != BodyPart.Chest) return "Select the chest.";
            if (!_heparinGiven) return "Prepare heparin at a forearm.";
            if (!_defibAvailable) return "Fit a defibrillator before reperfusion.";
            if (!MonitorReadable) return "Connect ECG first.";
            return null;
        }

        private void AdvanceCoronaryRisk()
        {
            if (!ChaseDispatch && !WellensVisit && _hasPulse && !CoronaryReperfused)
            {
                _ischemiaTime += Step * RideIschemiaRate * PlatformIschemiaRate;
                // One deterministic risk draw per phase. The diagnostic strip never triggers the arrest.
                bool vulnerable = OneRideVisit ? RideVulnerable : CriticalCoronaryRisk || _licenseTier >= 3 && DiseaseComplicationDraw(CoronaryRoll,12);
                uint onsetRoll = CoronaryRoll >> 21;
                double onset = OneRideVisit ? RideFlareThreshold + 16 : PlatformCall ? PlatformIschemicOnset :
                    CriticalCoronaryRisk ? 32 + onsetRoll % 6 : 150;
                if (vulnerable && !_ischemicArrest && _ischemiaTime >= onset)
                    StartCoronaryArrest(false);
            }
            if (_reperfusionWork > 0)
            {
                if (!_hasPulse || ChaseDispatch && !ChaseOrganized || !MonitorReadable || !_monitorChannelPowered ||
                    !CriticalDevice(CriticalGear.Surgery))
                {
                    _reperfusionWork = 0;
                    Emit(ClinicEventKind.CarriageInterrupted,"");
                    CriticalFeedback("Reperfusion interrupted. Recheck the patient and equipment.");
                }
                else if ((_reperfusionWork -= Step) <= 0)
                {
                    _reperfusionWork = 0;
                    _reperfusedAt = _time;
                    Emit(ClinicEventKind.CarriageParked,"");
                    RecordBillableTreatment(ClinicEquipmentUse.Surgery,BodyPart.Chest);
                    if (ChaseDispatch) _chaseRecurrenceLoad = 0;
                    CriticalFeedback("Flow restored. Continue ECG observation.");
                }
            }
            AdvanceInfarctComplications();
            if (ChaseDispatch || !_hasPulse || !CoronaryReperfused || _reperfusionArrest || TamponadePending) return;
            if (ReperfusionArrestDraw && _time - _reperfusedAt >= ReperfusionArrestOnset)
                StartCoronaryArrest(true);
        }

        private double ReperfusionArrestOnset => 6 + (CoronaryRoll >> 16) % 8;
        private bool ReperfusionArrestDraw => DiseaseComplicationDraw(CoronaryRoll >> 8,
            PlatformCall ? 90 : CriticalCoronaryRisk ? 65 : CoronaryStElevation ? 24 : 12);

        private void StartCoronaryArrest(bool afterReperfusion)
        {
            _coronaryArrestAt = _time;
            if (afterReperfusion) _reperfusionArrest = true;
            else _ischemicArrest = true;
            BeginCriticalArrest(((CoronaryRoll >> (afterReperfusion ? 24 : 4)) & 1) == 0 ?
                ElectricalRhythm.VT : ElectricalRhythm.VentricularFibrillation);
        }

        // A witnessed collapse begins with oxygenated tissue. The no-flow injury
        // rate ramps as that reserve runs out, giving the player time to react.
        private double AcuteCoronaryInjuryScale => _hasPulse || _coronaryArrestAt < 0 ? 1 :
            .55 + .45 * Clamp((_time - _coronaryArrestAt - 15) / 15,0,1);

        private string CoronaryDispositionIssue()
        {
            if (CoronaryTreatmentRunning) return "Reperfusion underway. Keep the ECG connected.";
            if (!_hasPulse) return "Recheck the wrist and compare it with the rhythm.";
            if (CoronaryArrest && (!(_view.AirwaySupported || _ventRunning) || _oxygen < 84))
                return "Support breathing and watch for recovery.";
            if (!CoronaryReperfused || _coronaryWardRequested) return CoronaryArrest && _time - _coronaryPulseRestored < 10 ?
                "Observe the patient a little longer." : "";
            if (_time - _reperfusedAt < 24 || CoronaryArrest && _time - _coronaryPulseRestored < 35)
                return "Monitor for rhythm changes after reperfusion.";
            if (CoronaryRecheckDue) return "Take a repeat 12-lead after reperfusion.";
            if (!MonitorReadable || _oxygen < 84) return "Keep monitoring until the patient is stable.";
            return "";
        }

        private void ScoreCoronaryDischarge()
        {
            SetReviewedSatisfaction(90,SatisfactionReason.FixedDischarge);
            _view.SettlementNote = ChaseDispatch ? "Coronary flow restored. Rhythm stayed stable through observation. Follow-up arranged with the shift clinic." :
                "Flow restored. The repeat ECG was filed and follow-up arranged.";
        }

        internal void RestoreCoronaryDose(Func<string,DoseResult> saved)
        {
            if (!CoronaryCase || saved == null) return;
            if (CoronaryTreatmentLicensed) _heparinGiven = saved("heparin") == DoseResult.Responded;
            if (_licenseTier >= 3 && CoronaryStElevation && _coronaryBlueBloodAt < 0 &&
                saved("blueblood") == DoseResult.Responded) _coronaryBlueBloodAt = _time;
        }
    }
}
