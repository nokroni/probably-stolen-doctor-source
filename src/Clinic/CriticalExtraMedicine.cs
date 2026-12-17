using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string ExtraMedicineNotice = "Extra use · no charge";
        internal const string ExtraMedicineConfirm = "Give anyway";
        internal const string PressorHarm = "A pressor drove the patient's blood pressure dangerously high.";
        internal const string SedationHarm = "The pain injector slowed the patient's breathing.";
        internal const string AnticoagulationHarm = "Heparin worsened active bleeding.";
        internal const string NewFocalChange = "New facial droop and slurred speech after a pressure spike.";
        private double _extraPressorAt = -1, _extraSedativeAt = -1, _extraHeparinAt = -1, _pressureInjuryAt = -1;
        private double _extraPressureRise, _extraSedativeOxygen, _extraPressureStress;

        internal static bool ExtraMedicineNeedsNeedle(string key) => IsCompoundKey(key) || key is
            "broadguard" or "glucorescue" or "clearflow" or "pulselift" or "heparin";

        private static bool UsesSyringe(string key) => ExtraMedicineNeedsNeedle(key) || key == "naloxgone" ||
            NativeMedicine.UsesForearmAccess(NativeMedicine.CareItem(key));

        internal static bool AllowsExtraDose(string key) => ExtraMedicineNeedsNeedle(key) ||
            key is "naloxgone" or "redblood" or "blueblood" ||
            NativeMedicine.CareItem(key) is string item && item != "doctor_sterile_kit";

        internal static CriticalGear ExtraMedicineDevice(string key) =>
            key is "redblood" or "blueblood" ? CriticalGear.BloodStation : CriticalGear.None;

        internal string ExtraMedicineIssue(string key,BodyPart site)
        {
            if (!AllowsExtraDose(key) || !IsEquipmentEligible) return "This action is unavailable now.";
            if (PowerNeedsIsolation) return "Isolate the damaged power connection before touching the patient.";
            if (HandsOccupied) return "Finish the current task first.";
            if (key is EpinephrineKey or RhythmBufferKey or "heparin" && _licenseTier < 4) return "Grade IV license required.";
            if (key == EpinephrineKey && EpinephrineRepeatIssue() is string repeatIssue) return repeatIssue;
            if (key=="heparin" && PulmonaryTransferVisit) return PulmonaryHeparinIssue() ?? "Action is unavailable.";
            if (key == PressorBridgeKey && _licenseTier < 3) return "Grade III license required.";
            if (key == "blueblood" && _licenseTier < 3) return "Blue Blood requires a Grade III license.";
            string native = NativeMedicine.CareItem(key);
            if (UsesSyringe(key) || key is "redblood" or "blueblood")
            {
                if (site != BodyPart.LeftForearm && site != BodyPart.RightForearm) return "Choose a forearm access port.";
                if (SiteAbsent(site)) return MissingSiteIssue;
                string access = ForearmAccessIssue(site);
                if (access != null) return access;
            }
            else
            {
                if (site == BodyPart.None) return "Select a site on the patient.";
                if (SiteAbsent(site)) return MissingSiteIssue;
                if (!_hasPulse || _view.CprActive) return "Restore circulation first.";
                if (native == NativeMedicine.Phagimycin && !BreathingUnaided) return "Support breathing and recheck the patient.";
            }
            if (native == NativeMedicine.Synaprest && DependenceFollowup)
                return NativeMedicineIssue(native,site) ?? "Use the agreed dose in the medicine tray.";
            if (native is NativeMedicine.Synaprest or NativeMedicine.FishRoe && _licenseTier < 3)
                return "Grade III license required.";
            if (native is NativeMedicine.Oxymore or NativeMedicine.Nomore or NativeMedicine.Phagimycin && _licenseTier < 2)
                return "Grade II license required.";
            if (!CriticalDevice(ExtraMedicineDevice(key))) return "Fit and power the licensed equipment.";
            if (key is "redblood" or "blueblood" && _bloodEnd > 0) return BloodRunningCue;
            return null;
        }

        internal bool TryExtraMedicine(string key,BodyPart site,Func<DoseResult> administer,
            Func<CriticalGear,double,Func<bool>,bool> runPowered)
        {
            string issue = ExtraMedicineIssue(key,site);
            if (issue != null) return Reject(issue);
            DoseResult dose = DoseResult.Unavailable;
            bool attempted = false;
            bool Commit()
            {
                attempted = true;
                dose = administer?.Invoke() ?? DoseResult.Unavailable;
                return dose != DoseResult.Unavailable;
            }
            CriticalGear gear = ExtraMedicineDevice(key);
            if (!(gear == CriticalGear.None ? Commit() : runPowered?.Invoke(gear,2,Commit) == true))
                return Reject(attempted ? "No eligible stock is reserved." : "Not enough battery power.");
            RecordDose(key,site,dose,DoseDelivery.OpenPack);
            if (IsCompoundKey(key))
                CareJournal.Add(CareRecordKind.CompoundDose,_time,site,value:key == PressorBridgeKey ? 0 : key == RhythmBufferKey ? 1 : 2,
                    secondaryValue:dose == DoseResult.Responded ? 1 : 0);
            if (dose == DoseResult.NoResponse) return Accept("This dose didn't help. Recheck the patient.");
            if (key == "naloxgone" && HasReversibleOpioidExposure && !_antidoteGiven)
            {
                _antidoteGiven = true;
                return Accept("Naloxgone given. Breathing is improving; continue observation.");
            }
            if (key == "glucorescue" && _glucoseDoseAt < 0 &&
                (_medicalCase == MedicalCase.LowGlucose || CriticalHas(Care.Glucose)))
            {
                _glucoseDoseAt = _time;
                if (IsCriticalReferral)
                {
                    _packGiven = true;
                    _responseAt = _time;
                }
                else _packAt = _time;
                return Accept("Pack given. Recheck the patient's response.");
            }

            if (key is EpinephrineKey or PressorBridgeKey or "pulselift")
            {
                if (key == EpinephrineKey && (!_hasPulse || CurrentSystolic < EpinephrinePressureLimit))
                {
                    StartEpinephrineEffect();
                    return Accept(_hasPulse ? "Epinephrine given. Watch the pressure and recheck circulation." :
                        "Epinephrine given. Keep compressions going and recheck circulation.");
                }
                double increase = key == EpinephrineKey ? 88 : key == PressorBridgeKey ? 53 : 40;
                double pressure = CurrentSystolic;
                if (_hasPulse && (pressure >= 105 && pressure + increase >= 160 || ExtraPressureEffect > .05))
                {
                    // Game response. A repeat during a spike adds to the active pressor load.
                    _extraPressureRise = Math.Min(140, _extraPressureRise * ExtraPressureEffect + increase);
                    _extraPressorAt = _time;
                    RecordUnsafeCare(PressorHarm,site);
                    return Accept(PressorHarm);
                }
            }
            if (key == NativeMedicine.CareKey(NativeMedicine.Oxymore) &&
                (!_hasPulse || !BreathingUnaided || _oxygen < 95 || QuietPurchaseVisit && CriticalCatalog.HasQuietPurchaseHistory(_seed)))
            {
                _extraSedativeAt = _time;
                _extraSedativeOxygen = _oxygen;
                RecordUnsafeCare(SedationHarm,site);
                return Accept(SedationHarm);
            }
            if (key == "heparin" && (DressingsRemaining > 0 || GuidingAbdominalBlood && !_repaired))
            {
                _extraHeparinAt = _time;
                RecordUnsafeCare(AnticoagulationHarm,site);
                return Accept(AnticoagulationHarm);
            }
            return Accept("Dose given outside the care plan. Recheck the patient.");
        }

        private double ExtraPressureEffect => CompoundWindow(_extraPressorAt,5,25,46);
        private double ExtraAnticoagulation => CompoundWindow(_extraHeparinAt,3,35,65);
        private double ExtraSedation => CompoundWindow(_extraSedativeAt,8,27,46);
        internal bool PressureInjury => _pressureInjuryAt >= 0;
        private bool NeedsPressureInjuryExam => PressureInjury && BodyExamAt <= _pressureInjuryAt;
        private bool PressorReactionUnsettled => _extraPressorAt >= 0 && _time - _extraPressorAt < 40;
        private bool SedativeReactionUnsettled => _extraSedativeAt >= 0 && _time - _extraSedativeAt < 40;
        private bool PressureInjuryUnsettled => _pressureInjuryAt >= 0 && _time - _pressureInjuryAt < 45;
        internal bool AdverseMedicationUnsettled => PressorReactionUnsettled || SedativeReactionUnsettled || PressureInjuryUnsettled;

        private void ApplyExtraMedicinePressure(ref double systolic,ref double diastolic)
        {
            double increase = _extraPressureRise * ExtraPressureEffect;
            systolic += increase;
            diastolic += increase * .5;
        }

        private void AdvanceExtraMedicineEffects()
        {
            double respiratoryEffect = ExtraSedation;
            if (respiratoryEffect > 0 && !(_ventRunning || _view.AirwaySupported))
                _oxygen = Math.Max(15,Math.Min(_oxygen,_extraSedativeOxygen - 17 * respiratoryEffect));
            if (!_hasPulse || PressureInjury || ExtraPressureEffect <= 0) return;
            _extraPressureStress = CurrentSystolic >= 195 ? _extraPressureStress + Step : 0;
            if (_extraPressureStress < 8) return;
            _pressureInjuryAt = _time;
            _view.ActionFeedback = NewFocalChange;
        }
    }
}
