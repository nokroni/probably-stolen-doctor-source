using System;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum ExposureBadgeHandoff { Unrecorded, Unread, AlarmRecord, Cracked }

    public sealed partial class ClinicSession
    {
        internal bool OneNameMissingVisit => _criticalIndex == CriticalCatalog.OneNameMissing;
        private bool OneNameChestInjury => OneNameMissingVisit && (_seed & 2) != 0;
        private bool OneNameBadgeDamaged => OneNameMissingVisit && (_seed & 1) != 0;
        internal ExposureBadgeHandoff OneNameBadgeRecord => !OneNameMissingVisit ? ExposureBadgeHandoff.Unrecorded :
            !_exposureChecked ? ExposureBadgeHandoff.Unread : OneNameBadgeDamaged ? ExposureBadgeHandoff.Cracked : ExposureBadgeHandoff.AlarmRecord;
        private const double OneNameTransportPressure = 85, OneNameVentTransportPressure = 72;
        private const string OneNameVentilationRecheck = "The ventilator lifts the chest, but the wrist pulse is faint.";
        private double _oneNameSupportLoad, _oneNamePressureFallAt = -1;
        private double _oneNamePriorPressure=double.NaN, _oneNamePriorOxygen=double.NaN;
        private bool _oneNameTradeoffRecorded;
        private bool OneNameCurrentPressureAvailable => _arterialConnected && _hasPulse ||
            _view.Systolic.Validity == MeasurementValidity.Reliable && _view.Systolic.Age <= 18 &&
            _view.Systolic.LastUpdated > _oneNamePressureFallAt;
        private bool OneNameSupportedCrewWatch => OneNameMissingVisit && _oneNamePressureFallAt >= 0 &&
            CrewBooked && CriticalCrewSeconds == 0 && _hasPulse && _ventRunning && BreathReachesPatient &&
            OneNameCurrentPressureAvailable;

        private void InitializeOneNameMissing()
        {
            CareJournal.Name(CriticalCatalog.OneNameMissingTitle);
            _oxygen = OneNameChestInjury ? 82 : 93;
        }

        private void AdvanceOneNameMissing(bool breathing)
        {
            // The ventilator helps gas exchange. In the already volume-depleted
            // variant, sustained machine support temporarily reduces delivery.
            _oneNameSupportLoad = Clamp(_oneNameSupportLoad + Step * (_ventRunning && breathing ? .10 : -.15),0,1);
            if (!breathing) _oxygen = Math.Min(_oxygen,OneNameChestInjury ? 87 : 95);
            if (!OneNameChestInjury || !_ventRunning || !breathing || _oneNameSupportLoad < .75 || _oneNamePressureFallAt >= 0) return;

            OneNamePressure(out double systolic,out _);
            if (systolic >= OneNameTransportPressure) return;

            _oneNamePressureFallAt = _time;
        }

        private string OneNamePressureAlert => OneNameMissingVisit && _oneNamePressureFallAt >= 0 &&
            _ventRunning && BreathReachesPatient && CurrentSystolic < OneNameTransportPressure ?
            "The chest is rising, but the wrist pulse is getting weaker." : null;

        private void OneNamePressure(out double systolic,out double diastolic)
        {
            double burden = Clamp(_deathProgress / 100,0,1);
            // The low-reserve draw tolerates the bag but may lose too much pressure under sustained machine support.
            double supportDrop = ((_seed & 4) != 0 ? 34 : 17) * _oneNameSupportLoad;
            systolic = OneNameChestInjury ? 101 - 15*burden - supportDrop : 115 - 7*burden;
            diastolic = OneNameChestInjury ? 69 - 9*burden - .62*supportDrop : 76 - 4*burden;
        }

        private void RecordOneNameCuff(BodyPart site)
        {
            if (!OneNameChestInjury || _view.OxygenSaturation.Validity != MeasurementValidity.Reliable ||
                _oneNameTradeoffRecorded) return;
            double pressure=_view.Systolic.Value, oxygen=_view.OxygenSaturation.Value;
            if (_oneNameSupportLoad < .1)
            {
                _oneNamePriorPressure=pressure;
                _oneNamePriorOxygen=oxygen;
            }
            else if (_ventRunning && _oneNameSupportLoad > .35 && pressure <= _oneNamePriorPressure - 8 &&
                oxygen >= _oneNamePriorOxygen + 4)
            {
                _oneNameTradeoffRecorded=true;
                CareJournal.Add(CareRecordKind.SupportedPressureTradeoff,_time,site,MeasurementValidity.Reliable,
                    _oneNamePriorPressure-pressure,oxygen-_oneNamePriorOxygen);
            }
        }

        private string OneNameExam(BodyPart site)
        {
            if (!OneNameMissingVisit || _criticalExam < 0) return "";
            if (site == BodyPart.RightThigh) return "There’s fresh bruising over the right hip. Moving the leg pulls at the same spot.";
            if (site != BodyPart.Chest) return "";
            if (!OneNameChestInjury) return "Both sides of the chest rise evenly. The ribs are not tender.";
            if (_oneNamePressureFallAt >= 0 && _ventRunning && BreathReachesPatient && CurrentSystolic < OneNameTransportPressure)
                return OneNameVentilationRecheck;
            return BreathReachesPatient ? "The right side lifts farther with support. The right ribs are still tender." :
                "The right ribs are tender, and that side of the chest barely lifts.";
        }

        private string ReadOneNameBadge()
        {
            CareJournal.Add(CareRecordKind.ExposureBadge,_time,value:(int)OneNameBadgeRecord);
            SampleFinding = OneNameBadgeDamaged ?
                "The badge display is cracked. Exposure is unknown. Send it with the witness account." :
                "The badge logged an alarm before the fall. It has no confirmed dose. Send the record with the crew.";
            return SampleFinding;
        }

        private string OneNameTransferIssue()
        {
            if (!CrewBooked) return "Call the Medbay crew.";
            if (CriticalCrewSeconds > 0) return "The Medbay crew is on its way.";
            if (_oneNamePressureFallAt < 0) return "";

            bool arterial = _arterialConnected && _hasPulse;
            var cuff = _view.Systolic;
            if (!OneNameCurrentPressureAvailable)
                return "Pressure fell on the ventilator. Take a current pressure before transport.";

            double supportedPressure = Math.Min(arterial ? ArtSystolic : cuff.Value,CurrentSystolic);
            if (_ventRunning)
                return supportedPressure >= OneNameVentTransportPressure ? "" :
                    "Pressure is too low on the ventilator. Switch to the bag and confirm recovery.";

            return BagMaskDelivering && supportedPressure >= OneNameTransportPressure ? "" :
                "Support breathing and confirm the pressure has recovered.";
        }

        private string OneNameLocalCareIssue()
        {
            if (BodyExamAt < 0) return "Use Body exam to check all sites.";
            if (OneNameChestInjury && !BreathReachesPatient) return "Support the chest rise for transport.";
            if (!_thermalCare) return "Seal the work kit before the crew moves the patient.";
            return WorkingDiagnosis == null ? "Select a working diagnosis for handover." : "";
        }

        private bool CompleteOneNameTransfer()
        {
            _view.Stage = ClinicStage.HandedOver;
            _view.CprActive = false;
            ActiveProcedure = null;
            _completeProcedure = null;
            ResetDefibrillator();
            SetReviewedSatisfaction(84,SatisfactionReason.ExposureTransfer);
            _view.FeeCredits = 150;
            _view.SettlementNote = OneNameBadgeRecord switch
            {
                ExposureBadgeHandoff.Unread => "The crew took over. The exposure is still unverified.",
                ExposureBadgeHandoff.Cracked => "The crew has the damaged badge and the injury notes.",
                _ => "The crew has the badge record and the injury notes."
            };
            if (OneNameBadgeRecord == ExposureBadgeHandoff.Unread)
                CareJournal.Add(CareRecordKind.ExposureBadge,_time,value:(int)ExposureBadgeHandoff.Unread);
            CommitDisposition(VisitDisposition.Transfer);
            Emit(ClinicEventKind.Disposition,_view.SettlementNote);
            return Accept(_view.SettlementNote);
        }
    }
}
