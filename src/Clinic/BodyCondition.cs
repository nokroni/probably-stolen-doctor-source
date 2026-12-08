using System;

namespace ProbablyStolenDoctor.Clinic
{
    // Measures equivalent game seconds of inadequate delivery in one clock,
    // even when flow and oxygenation fail together.
    internal struct BrainOxygenDeficit
    {
        internal const double TerminalFloor = 185;
        private const double SevereDelivery = .20, NearZeroDelivery = .025;
        private const double SevereDwell = 5, RecoveryDwell = 10, RecoveryRate = .25;
        private double _severeSeconds, _adequateSeconds;
        internal double Seconds { get; private set; }

        internal bool Advance(double delivery, double elapsed)
        {
            _severeSeconds = delivery < SevereDelivery ? _severeSeconds + elapsed : 0;
            if (delivery < 1)
            {
                _adequateSeconds = 0;
                Seconds += elapsed * (delivery <= NearZeroDelivery ? 1 : 1 - delivery);
            }
            else
            {
                double recoverable = Math.Min(elapsed, Math.Max(0, _adequateSeconds + elapsed - RecoveryDwell));
                _adequateSeconds += elapsed;
                Seconds = Math.Max(0, Seconds - recoverable * RecoveryRate);
            }
            return Seconds + 1e-8 >= TerminalFloor && _severeSeconds + 1e-8 >= SevereDwell;
        }
    }

    public sealed partial class ClinicSession
    {
        private const double AdequatePerfusion = .72, AdequateOxygenation = .74;
        private const double RecoveryPressureSeconds = 18;
        private const double CompromisedHeartReserve = .75;
        private const double WeakPumpReserve = .50;
        private double _circulationRestoredAt = -1, _recoveryOxygenCeiling, _circulationPressureSeconds = RecoveryPressureSeconds;
        private double _postShockSupportWork;
        private bool _postShockPumpFailure;
        private double _escapeSupportedTime, _escapeUnsupportedTime;
        private bool _asystoleRecurrence;
        private double _synchronizedAt = -1, _synchronizedSystolic, _synchronizedDiastolic, _rhythmPressureSeconds;
        private BrainOxygenDeficit _brainDeficit;
        private OrganCondition _organs;
        private double _decompensationTime, _silvaOrganFailure, _otherBloodLoss;
        private double _silvaCrewArrival = -1;
        internal double BrainDeficitSeconds => _brainDeficit.Seconds;
        internal OrganCondition OrganReserves => _organs;
        internal double HeartHealth => _organs.Heart;
        private double HeartReserveDeficit => Math.Max(0, CompromisedHeartReserve - HeartHealth);
        private double PressureRecoveryDuration => RecoveryPressureSeconds + 80 * HeartReserveDeficit;
        private double LungOxygenLimit => 98 - 24 * Math.Max(0,.78 - _organs.Lungs);
        private bool RecoveredBreathingReserve => _hasPulse && _circulationRestoredAt >= 0 &&
            _time - _circulationRestoredAt >= 30 && HeartHealth >= .69 && _organs.Lungs >= .60 && _oxygen >= 87;

        private void InitializeOrganCondition()
        {
            if (CoronaryStElevation) _organs.AdjustHeart(CriticalCoronaryRisk ? -.39 : -.28);
            else if (CoronaryCase) _organs.AdjustHeart(-.13);
            if (_critical?.MyocardialTrauma == true) _organs.AdjustHeart(-.28);
            if (DialysisArrest) _organs.SetChronicKidneyReserve(.58);
        }

        private void AdvanceOrganCondition(double perfusion,double oxygenation)
        {
            // Disease processes supply local insults. The same organs and responses
            // are used in every living patient, including observation and recovery.
            double heartInsult = CoronaryCase && !CoronaryReperfused ? CoronaryStElevation ? .54 : .22 : 0;
            double lungInsult = EmbolismVisit ? .32*PulmonaryStrain :
                !ChestTrauma && !OneNameChestInjury && (CriticalHas(Care.Air | Care.Vent) || ScavengerVisit) &&
                oxygenation < .74 ? .20 : 0;
            double lungInjury = ChestTrauma && !_repaired ? .90 * (1 - PleuralDrainRecovery) :
                OneNameChestInjury ? .32 : 0;
            double kidneyInfection = KidneyVisit ? .90 * (1 - (_packAt < 0 ? 0 : Clamp((_time - _packAt) / 18,0,1))) : 0;
            double kidneyInsult = DialysisArrest ?
                .24 * (_saltsGiven ? Clamp(1 - (_time - _dialysisCorrectionAt) / 12,0,1) : 1) : 0;
            double liverInsult = Overdose && !_antidoteGiven ? .32 : 0;
            bool activeSystemicInfection = _medicalCase == MedicalCase.Infection && !InfectionResponding ||
                CriticalHas(Care.Infect) && CriticalHas(Care.Flow | Care.Vent) && !_packGiven;
            double infectionStress = activeSystemicInfection ? .2 * (1 - perfusion) : 0;
            double brainInsult = EarlyIschemicStroke ? StrokeInsult : CriticalHas(Care.Neuro) && !CriticalHas(Care.Glucose) ? .31 :
                _medicalCase == MedicalCase.LowGlucose ? .4 * GlucoseDeficit :
                CriticalHas(Care.Glucose) ? .4 * Clamp((StableGlucose - GlucoseAfterDose(2.5,5.2)) / (StableGlucose - 2.5),0,1) : 0;
            if (PressureInjury) brainInsult = Math.Max(brainInsult, .9 * Clamp((75 - (_time - _pressureInjuryAt)) / 55,0,1));
            if (_silva == SilvaEncounter.Farewell)
            {
                double sentinelInsult = .22 + .58 * _silvaOrganFailure;
                heartInsult += sentinelInsult;
                lungInsult += sentinelInsult;
                kidneyInsult += sentinelInsult;
                liverInsult += sentinelInsult;
            }
            _organs.Advance(Step,perfusion,oxygenation,heartInsult,lungInsult + infectionStress,
                kidneyInsult + infectionStress,liverInsult + infectionStress,
                _brainDeficit.Seconds,brainInsult,
                leftLungInsult: ChestInjuryOnRight ? 0 : lungInjury,
                rightLungInsult: ChestInjuryOnRight ? lungInjury : 0,
                leftKidneyInsult: KidneyInfectionOnRight ? 0 : kidneyInfection,
                rightKidneyInsult: KidneyInfectionOnRight ? kidneyInfection : 0);
        }

        private string ChemistryResult()
        {
            if (PotassiumChemistryResult() is string potassium) return potassium;
            if (NeedsElectrolyteCorrection) return ClearFlowTreatmentAction == CriticalAction.Pump ?
                "Electrolytes are abnormal. Check blood pressure before infusing ClearFlow." :
                "Electrolyte panel flagged. Correction pack eligible.";
            bool reducedFiltration = _organs.Kidneys < .68;
            bool liverStress = _organs.Liver < .68;
            if (reducedFiltration && liverStress) return "Electrolytes in range. Kidney and liver markers are high.";
            if (reducedFiltration) return "Electrolytes in range. Kidney markers are high.";
            if (liverStress) return "Electrolytes in range. Liver markers are high.";
            return "Electrolyte panel in range.";
        }
        internal bool SilvaCrewCalled => _silvaCrewArrival >= 0;
        internal int SilvaCrewSeconds => Math.Max(0, (int)Math.Ceiling(_silvaCrewArrival - _time));
        internal bool SilvaCrewReady => SilvaCrewCalled && SilvaCrewSeconds == 0;

        internal bool TryCallSilvaCrew()
        {
            if (_silva != SilvaEncounter.Farewell || IsTerminal || _view.Stage == ClinicStage.AwaitingAdmission || SilvaCrewCalled)
                return false;
            _silvaCrewArrival = _time + CrewWait;
            CareJournal.Add(CareRecordKind.CrewRequest,_time);
            return Accept("Medbay is sending a crew.");
        }

        internal bool TrySilvaCrewTakeover()
        {
            if (_silva != SilvaEncounter.Farewell || IsTerminal || !SilvaCrewReady) return false;
            CommitDisposition(VisitDisposition.CrewTakeover);
            _view.Stage = ClinicStage.HandedOver;
            StopPoweredCompressions();
            _view.CprActive = false;
            ActiveProcedure = null;
            _completeProcedure = null;
            ResetDefibrillator();
            Emit(ClinicEventKind.Disposition,"The crew has taken over Silva’s care.");
            return Accept("The crew has taken over Silva’s care.");
        }
        private bool ReversibleAsystoleWithoutPulse => !_hasPulse && _rhythm == ElectricalRhythm.Asystole &&
            CriticalHas(Care.Flat);

        private double RecoveryPressureProgress => _circulationRestoredAt < 0 ? 1 :
            Clamp((_time - _circulationRestoredAt) / _circulationPressureSeconds,0,1);

        private void StartCirculationRecovery(bool fromAsystole)
        {
            _circulationRestoredAt = _time;
            _circulationPressureSeconds = PressureRecoveryDuration;
            _recoveryOxygenCeiling = fromAsystole ? 79 + _ventricularShape : 85;
            _oxygen = Math.Min(_oxygen,_recoveryOxygenCeiling);
            _escapeSupportedTime = _escapeUnsupportedTime = 0;
            if (fromAsystole) _electricalPhase = 0;
        }

        private bool RecoveryBreathing => IsCriticalReferral ? BreathReachesPatient :
            _view.AirwaySupported || _ventRunning || BreathingUnaided;

        private bool AccumulatePumpSupport()
        {
            if (MechanicalCpr && RecoveryBreathing)
                _postShockSupportWork += Step * (.60 + .32 * HeartHealth + .95 * EpinephrineEffect);
            else _postShockSupportWork = Math.Max(0,_postShockSupportWork - .20 * Step);
            return _postShockSupportWork >= 11 && _oxygen >= 58;
        }

        private void ResolveNonPerfusingShockConversion()
        {
            _rhythm = ElectricalRhythm.Organized;
            if (!Manikin && (HeartHealth < WeakPumpReserve || _oxygen < 45))
            {
                _postShockPumpFailure = true;
                _postShockSupportWork = 0;
                return;
            }
            RestorePulseAfterResuscitation();
        }

        private void RestorePulseAfterResuscitation()
        {
            ReturnCirculation();
            if (IsCriticalReferral) _criticalConverted = true;
        }

        private void AdvancePostShockPumpSupport()
        {
            if (!_postShockPumpFailure || _hasPulse || !RhythmNeedsPumpSupport) return;
            if (AccumulatePumpSupport()) RestorePulseAfterResuscitation();
        }

        private void AdvanceNonShockableResuscitation(bool breathing, bool causeReady = true)
        {
            if (_hasPulse) return;
            bool compressing = MechanicalCpr;
            if (compressing) _cprSeconds += Step;
            else _unsupportedCirculationSeconds += Step;

            bool asystole = _rhythm == ElectricalRhythm.Asystole;
            double needed = asystole && !_asystoleRecurrence ? 18 : 10;
            if (NonShockableArrest && compressing && breathing && causeReady && (asystole || _oxygen >= 65) && _cprSeconds >= needed)
                RestorePulseAfterResuscitation();
        }

        private void AdvanceCirculationRecovery()
        {
            if (!_hasPulse || _circulationRestoredAt < 0) return;
            bool breathing = RecoveryBreathing;
            if (_recoveryOxygenCeiling < 98)
            {
                _recoveryOxygenCeiling = breathing ? Math.Min(98,_recoveryOxygenCeiling + .8 * Step) :
                    Math.Max(55,_recoveryOxygenCeiling - .55 * Step);
                _oxygen = Math.Min(_oxygen,_recoveryOxygenCeiling);
            }
            if (_rhythm != ElectricalRhythm.Escape) return;

            if (breathing)
            {
                _escapeSupportedTime += Step;
                _escapeUnsupportedTime = 0;
                if (_escapeSupportedTime >= 12 + 2 * _ventricularShape)
                    _rhythm = ElectricalRhythm.Sinus;
            }
            else
            {
                _escapeUnsupportedTime += Step;
                if (_escapeUnsupportedTime >= 20 && _oxygen < 77)
                {
                    _asystoleRecurrence = true;
                    BeginCriticalArrest(ElectricalRhythm.Asystole);
                }
            }
        }

        private void PatientPressure(out double systolic,out double diastolic) =>
            PatientPressure(out systolic,out diastolic,out _,out _);

        private void PatientPressure(out double systolic,out double diastolic,out double bridgePressure,out double bufferPressure,
            bool applyHeartReserve = true)
        {
            bridgePressure = bufferPressure = 0;
            if (!_hasPulse)
            {
                double flow = MechanicalCpr ? Math.Min(1,_linkedStrokes / 3.0) : 0;
                systolic = flow * (48 + 12 * EpinephrineEffect);
                diastolic = flow * (22 + 9 * EpinephrineEffect);
                return;
            }
            if (_recoveryMonitor) { systolic = 90 + (_oxygen - 79) * 1.25; diastolic = 56 + (_oxygen - 79) * .9; }
            else if (_silva == SilvaEncounter.Farewell) SilvaPressure(out systolic,out diastolic);
            else if (PressureLesson || IsCriticalReferral) CriticalPressure(out systolic,out diastolic);
            else if (IsMedicalReferral) MedicalPressure(out systolic,out diastolic);
            else GenericPressure(out systolic,out diastolic);
            ApplyCirculationPackPressure(ref systolic,ref diastolic);
            // Generic care already uses a pressure ramp based on the circulation return.
            if ((IsMedicalReferral || IsCriticalReferral) && _circulationRestoredAt >= 0)
            {
                double scale = .72 + .28 * RecoveryPressureProgress;
                systolic *= scale;
                diastolic *= scale;
            }
            if (_synchronizedAt >= 0)
            {
                double progress = Clamp((_time - _synchronizedAt) / _rhythmPressureSeconds,0,1);
                systolic = Math.Min(systolic,_synchronizedSystolic + progress * (systolic - _synchronizedSystolic));
                diastolic = Math.Min(diastolic,_synchronizedDiastolic + progress * (diastolic - _synchronizedDiastolic));
            }
            if (applyHeartReserve && HeartReserveDeficit > 0)
            {
                // Other causes can already leave pressure near the bottom of
                // its range. Weaken the output that remains above that range.
                systolic -= Math.Min(38 * HeartReserveDeficit, .67 * Math.Max(0, systolic - 55));
                diastolic -= Math.Min(24 * HeartReserveDeficit, .67 * Math.Max(0, diastolic - 35));
            }
            double blueBlood = CoronaryBlueBloodEffect;
            if (blueBlood > 0)
            {
                systolic += Math.Min(9,Math.Max(0,108 - systolic)) * blueBlood;
                diastolic += Math.Min(5,Math.Max(0,65 - diastolic)) * blueBlood;
            }
            ApplyCompoundPressure(ref systolic,ref diastolic,out bridgePressure,out bufferPressure);
            double epinephrine = EpinephrineEffect * RecoveryPressureProgress;
            if (epinephrine > 0 && !_epinephrineForPressure)
            {
                systolic += Math.Min(18,Math.Max(0,101 - systolic)) * epinephrine;
                diastolic += Math.Min(11,Math.Max(0,65 - diastolic)) * epinephrine;
            }
            ApplyExtraMedicinePressure(ref systolic,ref diastolic);
            ApplyInfarctComplicationPressure(ref systolic,ref diastolic);
            if (epinephrine > 0 && _epinephrineForPressure)
            {
                systolic += Math.Min(30,Math.Max(0,108 - systolic)) * epinephrine;
                diastolic += Math.Min(18,Math.Max(0,72 - diastolic)) * epinephrine;
            }
        }

        private double BodyPerfusion(double systolic)
        {
            return Math.Max(NativeBodyPerfusion(systolic), EcmoCirculationSupported ? AdequatePerfusion : 0);
        }

        private double NativeBodyPerfusion(double systolic)
        {
            if (_hasPulse)
            {
                double rhythmEfficiency = UnsynchronizedRhythm || _rhythm == ElectricalRhythm.SVT ? .72 :
                    _rhythm == ElectricalRhythm.AF ? 1 - .28 * Clamp((_nextAfRate - 105) / 55,0,1) : 1;
                return rhythmEfficiency * Clamp((systolic - 45) / 50,0,1);
            }
            return MechanicalCpr ? (.35 + .08 * EpinephrineEffect) * _view.CompressionDepth : 0;
        }

        private double BodyOxygenation(double oxygen)
        { return Clamp((Math.Max(oxygen,EcmoDeliveredOxygen) - 60) / 32, 0, 1); }

        private double BrainPerfusion(double bodyPerfusion)
        {
            if (EcmoCirculationSupported) return bodyPerfusion;
            if (!_hasPulse)
            {
                // A connected compressor or an armed manual CPR control does not
                // deliver flow. Count a linked cadence through its recoil interval.
                return MechanicalCpr ? (.30 + .07 * EpinephrineEffect) * Math.Min(1, _linkedStrokes / 3.0) : 0;
            }
            return bodyPerfusion;
        }

        private double BloodOxygenCapacity
        {
            get
            {
                double lostBlood = _abdominalBloodLoss + _otherBloodLoss;
                if (SecondWorkOrderVisit) lostBlood += _workOrderBloodLoss;
                if (MajorLimbLoss) lostBlood += _limbBloodLoss;
                if (RevolutionCompanionVisit) lostBlood += _revolutionBloodLoss;
                return 1 - .55 * Clamp(lostBlood - .75 * TransfusionProgress,0,1);
            }
        }

        private void AdvanceOrganPhysiology()
        {
            if (Manikin || IsTerminal) return;
            _oxygen = Math.Min(_oxygen,LungOxygenLimit);
            PatientPressure(out double systolic,out _);
            double flow = BodyPerfusion(systolic);
            double oxygenation = Clamp(BodyOxygenation(_oxygen) / AdequateOxygenation,0,1) * BloodOxygenCapacity;
            double brainDelivery = Clamp(BrainPerfusion(flow) / AdequatePerfusion,0,1) * oxygenation;
            bool sustainedCriticalDeficit = _brainDeficit.Advance(brainDelivery,Step);
            AdvanceOrganCondition(Clamp(flow / AdequatePerfusion,0,1),oxygenation);
            if (_recoveryMonitor || !sustainedCriticalDeficit)
            {
                _declineStarted = -1;
                return;
            }
            if (_declineStarted < 0)
            {
                _rateAtDecline = ElectricalRate;
                _terminalFlat = ReversibleAsystoleWithoutPulse;
                _declineStarted = _time;
            }
            AdvanceFinalDecline();
        }

        private void AdvanceSilvaCondition()
        {
            if (_hasPulse && _deathProgress >= 97) _view.SilvaSpoke = true;
            bool breathing = _view.AirwaySupported || _ventRunning;
            double held = SilvaSupportResponded ? Clamp(_silvaSupportAt + 20 - _time + Step, 0, Step) : 0;
            ChangeBurden((Step - held) * (breathing ? 10.0 / 58 : 10.0 / 54));
            if (_deathProgress > 97)
                _silvaOrganFailure = Clamp(_silvaOrganFailure + (Step - held) / 45, 0, 1);

            double oxygenCeiling = 97 - .18 * Math.Min(_time, 110) - (breathing ? 2 : 26) * _silvaOrganFailure;
            _oxygen = Clamp(_oxygen + (breathing ? 1.4 : -.22) * Step, 40, oxygenCeiling);
            SilvaPressure(out double systolic, out _);
            if (_hasPulse && systolic < 49) LosePulse();
        }

        private void SilvaPressure(out double systolic, out double diastolic)
        {
            double relief = SilvaSupportResponded ? Clamp(1 - (_time - _silvaSupportAt) / 30, 0, 1) : 0;
            systolic = 87 - 1.1 * (_deathProgress - 90) + 18 * relief - 41 * _silvaOrganFailure;
            diastolic = 55 - .65 * (_deathProgress - 90) + 10 * relief - 25 * _silvaOrganFailure;
        }

        // Inputs describe the patient and active disease processes. A monitor reading
        // or a completed checklist has no effect on the accumulated body injury.
        private void AdvanceBodyCondition(double perfusion, double oxygenation, double activeInsult = 0, double injuryScale = 1)
        {
            if (Manikin || _recoveryMonitor || _silva == SilvaEncounter.Farewell) return;
            double flowDeficit = Clamp(1 - perfusion / AdequatePerfusion, 0, 1);
            double oxygenDeficit = Clamp(1 - oxygenation / AdequateOxygenation, 0, 1);
            // Low saturation compounds poor circulation, with less additional
            // effect when there is already almost no blood carrying oxygen.
            double injury = 1.06 * flowDeficit + .52 * oxygenDeficit * (1 - .5 * flowDeficit) +
                .72 * Clamp(activeInsult, 0, 1);
            if (ReversibleAsystoleWithoutPulse) injuryScale *= .5;
            double recovery = .85 + .08 * _organs.Kidneys + .07 * _organs.Liver;
            ChangeBurden(Step * (injury > 0 ? injury * injuryScale : -.65 * recovery));
            if (IsTerminal) return;

            bool majorExternalBleed = NeedsNativeDressing && _seed != RevolutionWoundSeed ||
                _criticalIndex == CriticalCatalog.GateCrossfire && DressingsRemaining > 1;
            bool unresolvedChestBleed = ChestTrauma && !SecondWorkOrderVisit && PleuralBlood && !_repaired;
            if (majorExternalBleed || unresolvedChestBleed)
                _otherBloodLoss = Math.Min(1, _otherBloodLoss + Step / 140 * (unresolvedChestBleed ? 1 : ExternalBleedRateMultiplier));

            // An unresolved hemorrhage, shock or respiratory failure can cause
            // arrest before terminal eligibility. Smaller injuries and isolated
            // abnormal test results cannot take that path.
            bool criticalFlow = perfusion < .54 &&
                (activeInsult >= .35 || oxygenation < .20 || BloodOxygenCapacity < .55);
            _decompensationTime = _hasPulse && (criticalFlow || oxygenation < .10) ? _decompensationTime + Step : 0;
            if (_decompensationTime < (GuidingAbdominalBlood ? 25 : 16)) return;
            _decompensationTime = 0;
            if (ChaseDispatch) ChaseLoseOutput(_rhythm == ElectricalRhythm.VT ?
                ElectricalRhythm.VentricularFibrillation : ElectricalRhythm.Organized);
            else if (IsCriticalReferral) BeginCriticalArrest(ElectricalRhythm.Organized);
            else LosePulse();
        }
    }
}
