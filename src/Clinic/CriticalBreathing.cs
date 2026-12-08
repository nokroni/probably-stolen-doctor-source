using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private enum MaskFit { Secure, WorkingLoose, Leaking, Reseated, Checked }
        private MaskFit _maskFit;
        private const double BreathPeriod = 60.0 / 14;
        private const double EarliestExpirationPhase = .34, EndTidalPhase = .8;
        private const double BagMaskRate = 12;
        internal const double CapnogramFullScale = 80;
        private double _ventStarted = -1;
        private int _priorMaskBreaths, _firstSealedBreath;
        private double _lastExhalation = -1, _measuredCo2 = double.NaN, _measuredBreaths = double.NaN;
        private double _breathRateSampleAt = -1;
        private double _capnographyConnectedAt = -1;
        private double _spontaneousCycles, _retainedCo2;
        private string _capnogramFinding = "";
        private int _profileBreath = -1;
        private ExpirationProfile _expiration;
        private int _sampledBaselineBreath = -1;
        private bool _capnographyLineAttached, _capnographyFittedIndependently;
        private bool _bagMaskWasDelivering;
        private bool _audibleMaskLeakObserved;
        internal const string CompareBreaths = "Compare chest rise with the breath trace.";
        internal const string RecheckMask = "Watch a full breath, then examine the chest again.";
        internal bool SmokeReferral { get { return _criticalIndex == CriticalCatalog.VentSmoke; } }
        private bool MaskLeaks { get { return _maskFit == MaskFit.Leaking; } }
        internal bool BreathingSupportIndicated => !BreathingUnaided || _oxygen < 90 ||
            SpontaneousBreathRate < 10 || PneumoniaDyspnea || CriticalHas(Care.Vent) || OxymoreRespiratorySuppression > .25 ||
            PlatformCirculatoryWarning;
        private double VentCycles { get { return _ventRunning ? (_time - _ventStarted) / BreathPeriod : 0; } }
        private bool SealedBreathComplete { get { return _ventRunning && VentCycles >= _firstSealedBreath + 1; } }
        private bool LeakDuring(int breath)
        { return MaskLeaks || _maskFit == MaskFit.Reseated && breath < _firstSealedBreath; }
        private bool BreathReachesPatient { get { return CriticalSupported && !LeakDuring((int)VentCycles) && (!CriticalHas(Care.Circuit) || _circuitServiced); } }
        internal bool CapnographyConnected => _capnographyLineAttached && _monitorChannelPowered && IsEquipmentEligible;
        internal bool CapnographyLineAttached => _capnographyLineAttached;
        internal string CapnographyLineIssue => !IsEquipmentEligible ? "Action is unavailable." :
            PowerNeedsIsolation ? "Isolate the damaged power connection before touching the patient." :
            !_monitorChannelPowered || !CriticalDevice(NeedsFor(CriticalAction.Ventilate)) ? "Fit and power the licensed equipment." :
            HandsOccupied ? "Your hands are busy. Finish the current task first." : null;

        internal bool SetCapnographyLine(bool attached)
        {
            if (CapnographyLineIssue != null || _capnographyLineAttached == attached) return false;
            _capnographyLineAttached = attached;
            Emit(attached ? ClinicEventKind.DeviceLatched : ClinicEventKind.SensorReleased, "");
            if (!_ventRunning || !attached) _capnographyFittedIndependently = attached;
            ClearBreathReadings();
            RefreshView();
            return true;
        }

        private void RemoveCapnographyLine()
        {
            if (!_capnographyLineAttached && !_capnographyFittedIndependently) return;
            _capnographyLineAttached = _capnographyFittedIndependently = false;
            ClearBreathReadings();
        }

        private double SpontaneousBreathRate
        {
            get
            {
                bool apnea = ChaseDispatch ? !ChaseBreathes : _criticalArrested && !RecoveredBreathingReserve;
                if (!_hasPulse || apnea) return 0;
                if (Overdose && !_antidoteGiven) return 8;
                double respiratoryStress = Math.Max(ExpiratoryResistance,Clamp((95 - _oxygen) / 15,0,1));
                respiratoryStress = Math.Max(respiratoryStress,ChestRestriction(false));
                if (EmbolismVisit) respiratoryStress = Math.Max(Math.Min(1,.75*PulmonaryStrain),respiratoryStress);
                if (PneumoniaDyspnea) respiratoryStress = Math.Max(.65,respiratoryStress);
                return (16 + 12 * respiratoryStress) * (1 - .56 * OxymoreRespiratorySuppression);
            }
        }

        private double CapnographyPeriod
        {
            get
            {
                if (_ventRunning) return BreathPeriod;
                double rate = UnpoweredBreathRate;
                if (rate > 0) return 60 / rate;
                return _measuredBreaths > 0 ? 60 / _measuredBreaths : BreathPeriod;
            }
        }

        private bool FreshExhalation => CapnographyConnected && _lastExhalation >= 0 &&
            _time - _lastExhalation < 2.5 * CapnographyPeriod;
        public double ExpiredCO2 { get { return FreshExhalation ? _measuredCo2 : double.NaN; } }
        public double MeasuredBreathRate { get { return FreshExhalation ? _measuredBreaths : double.NaN; } }
        public double SetBreathRate { get { return _ventRunning ? 14 : 0; } }
        internal string CapnogramFinding => FreshExhalation ? _capnogramFinding : "";

        private void ClearBreathReadings()
        {
            _capnographyConnectedAt = CapnographyConnected ? _time : -1;
            _lastExhalation = -1;
            _breathRateSampleAt = -1;
            _measuredCo2 = _measuredBreaths = double.NaN;
            _capnogramFinding = "";
            _sampledBaselineBreath = -1;
            ClearSignalHistory(_co2History);
        }
        private void SetVentilation(bool running)
        {
            if (_ventRunning == running) return;
            if (!running && _maskFit == MaskFit.WorkingLoose) _priorMaskBreaths += (int)VentCycles;
            _ventRunning = running;
            if (running)
            {
                CloseBagMaskSupport();
                RecordEquipmentUseIf(ClinicEquipmentUse.Ventilator,BreathingSupportIndicated || CriticalHas(Care.Vent));
            }
            _capnographyLineAttached = running || _capnographyFittedIndependently;
            _ventStarted = running ? _time : -1;
            _spontaneousCycles = 0;
            _bagMaskWasDelivering = false;
            _firstSealedBreath = 0;
            _profileBreath = -1;
            ClearBreathReadings();
        }

        private bool BagMaskDelivering => _view.AirwaySupported && !_ventRunning && !IsTerminal &&
            (IsCriticalReferral ? BreathReachesPatient : IsMedicalReferral || _recoveryMonitor ||
                _silva == SilvaEncounter.Farewell || AirwayDeliveryUninterrupted);
        private double UnpoweredBreathRate => BagMaskDelivering ? BagMaskRate : SpontaneousBreathRate;

        private double ChestRestriction(bool supported)
        {
            if (ServiceWardVentilationLimited) return supported ? .55 : .72;
            double pleuralRestriction = ChestTrauma && !_repaired ? .95 * (1 - PleuralDrainRecovery) :
                OneNameChestInjury ? .55 : 0;
            double infectionRestriction = SevereChestInfection ? .75 *
                (!_packGiven || _responseAt < 0 ? 1 : Clamp(1 - (_time - _responseAt) / 30,0,1)) :
                LaundryVisit && LaundryNeedsWard ? .68 : 0;
            double shallowUnaided = !supported && CriticalHas(Care.Air | Care.Vent) && !CriticalBreathes &&
                ExpiratoryResistance < .5 && !Overdose ? .5 : 0;
            return Math.Max(Math.Max(pleuralRestriction,infectionRestriction),Math.Max(shallowUnaided,1 - _organs.Lungs));
        }

        private double ExhaledPlateau(double shallow,double rate)
        {
            if (!_hasPulse)
            {
                double compressionFlow = MechanicalCpr ? Math.Min(1,_linkedStrokes / 3.0) : 0;
                return 4 + compressionFlow * (8 + 7 * EpinephrineEffect);
            }
            PatientPressure(out double systolic,out _);
            // The cuff reflects pressure, while pulmonary delivery also needs a
            // functioning pump and open lung circulation. CPR below takes its own path.
            double flow = Clamp(BodyPerfusion(systolic) / .97,0,1) * Math.Min(1,HeartHealth / .82);
            flow *= Math.Min(1,systolic / 110);
            if (EmbolismVisit) flow *= PulmonaryTransferVisit ? Clamp(1-.47*PulmonaryStrain,.30,1) : .55;
            double ventilation = _ventRunning || BagMaskDelivering ? 1 :
                Clamp(1 - .012 * (rate - 16) * (1 - ExpiratoryResistance),.79,1.18);
            double gasDelivery = (4 + 32 * flow) * (1 - .16 * shallow);
            double slowBreathRetention = rate > 0 && rate < BagMaskRate ? 1.5 * (BagMaskRate - rate) : 0;
            return Math.Round(Clamp(gasDelivery * ventilation + (_retainedCo2 + slowBreathRetention) * flow,1,CapnogramFullScale));
        }

        private double ExpiratoryResistance => !CriticalHas(Care.Bronch | Care.Allergy) ? 0 :
            (!_packGiven || _responseAt < 0 ? 1 : Clamp(1 - (_time - _responseAt) / 12,0,1)) *
                (CriticalHas(Care.Bronch) ? 1 : .8);

        private double CapnogramSample()
        {
            if (!CapnographyConnected) return double.NaN;
            if (!ExhalationPossible(_ventRunning ? 14 : UnpoweredBreathRate)) return 0;
            double cycle = _ventRunning ? VentCycles : _spontaneousCycles;
            int breath = (int)Math.Floor(cycle);
            return breath == _profileBreath ? _expiration.Sample(cycle - breath) : 0;
        }

        private bool ExhalationPossible(double rate) => rate > 0 &&
            (!_ventRunning || !CriticalHas(Care.Circuit) || _circuitServiced);

        private readonly struct ExpirationProfile
        {
            internal readonly double Peak, Resistance, Restriction;
            internal readonly bool Leak;
            private readonly double _start;

            internal ExpirationProfile(double peak,double resistance,double restriction,bool leak,double start)
            { Peak = peak; Resistance = resistance; Restriction = restriction; Leak = leak; _start = start; }

            internal double Sample(double phase)
            {
                if (phase <= _start || Peak <= 0) return 0;
                double shoulder = _start + .09 + .22 * Resistance;
                double shoulderHeight = .96 - .41 * Resistance;
                double inspiration = Leak ? .805 : .89 - .085 * Restriction + .03 * Resistance;
                double contour;
                if (phase < shoulder)
                {
                    double rise = (phase - _start) / (shoulder - _start);
                    contour = shoulderHeight * rise * (1 + (1 - Resistance) * (1 - rise));
                }
                else if (phase < EndTidalPhase)
                    contour = shoulderHeight + (1 - shoulderHeight) * (phase - shoulder) / (EndTidalPhase - shoulder);
                else
                {
                    double fall = Clamp((phase - inspiration) / (Leak ? .04 : .075),0,1);
                    contour = 1 - fall * fall * (3 - 2 * fall);
                }
                return Peak / CapnogramFullScale * contour;
            }
        }

        private void AdvanceBreathing()
        {
            if (!IsEquipmentEligible) return;
            double rate = _ventRunning ? 14 : UnpoweredBreathRate;
            bool exhaling = ExhalationPossible(rate);
            // Gas clears with delivered ventilation, including when the sampler is off.
            // The modeled leak delivers only a fraction of the commanded breaths.
            double deliveredRate = !exhaling ? 0 : MaskLeaks && _ventRunning ? .45 * rate : rate;
            double retention = 7 * Math.Max(0,BagMaskRate - deliveredRate);
            _retainedCo2 += (retention - _retainedCo2) * Step / (retention > _retainedCo2 ? 24 : 13);
            if (!_ventRunning)
            {
                bool bagMask = BagMaskDelivering;
                if (bagMask != _bagMaskWasDelivering)
                {
                    _spontaneousCycles = Math.Ceiling(_spontaneousCycles);
                    _bagMaskWasDelivering = bagMask;
                    _breathRateSampleAt = -1;
                    _measuredBreaths = double.NaN;
                    _profileBreath = -1;
                    _sampledBaselineBreath = -1;
                }
                if (rate <= 0)
                {
                    _spontaneousCycles = Math.Ceiling(_spontaneousCycles);
                    _profileBreath = -1;
                    _sampledBaselineBreath = -1;
                    return;
                }
                int previousBreath = (int)_spontaneousCycles;
                _spontaneousCycles += Step * rate / 60;
                if ((int)_spontaneousCycles != previousBreath && (bagMask || !Manikin))
                    Emit(bagMask ? ClinicEventKind.BagBreath : ClinicEventKind.SpontaneousBreath, "");
            }
            double cycles = _ventRunning ? VentCycles : _spontaneousCycles;
            int breath = (int)Math.Floor(cycles);
            if (_ventRunning && _maskFit == MaskFit.WorkingLoose && _priorMaskBreaths + breath >= 3) _maskFit = MaskFit.Leaking;
            if (!CapnographyConnected || !exhaling)
            {
                _sampledBaselineBreath = -1;
                return;
            }
            double phase = cycles - breath;
            if (breath != _profileBreath)
            {
                // A line plugged in after the baseline can show the tail of
                // an exhalation without turning it into a measured breath.
                if (phase < EarliestExpirationPhase) { _sampledBaselineBreath = breath; return; }
                bool leak = _ventRunning && LeakDuring(breath);
                double restriction = ChestRestriction(_ventRunning || BagMaskDelivering);
                double resistance = leak ? 0 : ExpiratoryResistance;
                // Reduced excursion shortens the exhaled portion. Obstruction
                // takes longer to empty and can still produce a high end value.
                double start = EarliestExpirationPhase + .15 * restriction * (1 - resistance);
                if (phase < start) { _sampledBaselineBreath = breath; return; }
                double peak = leak ? ((breath & 1) == 1 ? 8 : 0) : ExhaledPlateau(restriction,rate);
                _expiration = new ExpirationProfile(peak,resistance,restriction,leak,start);
                _profileBreath = breath;
            }
            if (_sampledBaselineBreath != breath || phase < EndTidalPhase) return;
            _sampledBaselineBreath = -1;
            double plateau = _expiration.Peak;
            if (plateau <= 0) return;
            if (_ventRunning && MaskLeaks && !_audibleMaskLeakObserved)
            {
                _audibleMaskLeakObserved = true;
                Emit(ClinicEventKind.ObservedMaskLeak, "");
            }
            _measuredCo2 = plateau;
            _measuredBreaths = _breathRateSampleAt < 0 ? double.NaN : Math.Round(60 / (_time - _breathRateSampleAt));
            _breathRateSampleAt = _time;
            _capnogramFinding = _expiration.Leak ? "The breath trace is weak. Check the mask seal." : _expiration.Resistance >= .5 ?
                "CO₂ rises slowly. Compare chest movement and breath sounds." : _expiration.Restriction >= .45 ?
                "The breath trace is short. Compare how both sides of the chest rise." : plateau <= 23 && _measuredBreaths >= 12 ?
                "CO₂ is low on complete breaths. Check the pulse and listen to the chest." : !_ventRunning && _measuredBreaths < 10 ?
                "Breaths are far apart. Check breathing at the bedside." : !_ventRunning && _measuredBreaths >= 24 ?
                "The breath trace is fast. Compare it with the chest exam." : "";
            _lastExhalation = _time;
            RecordEquipmentUseIf(ClinicEquipmentUse.Capnography,NeedsOxygenWorkup);
        }
        private string MaskFinding(BodyPart site)
        {
            if (MaskLeaks && site == BodyPart.Head) return "Air escapes at the edge of the mask.";
            if (MaskLeaks && site == BodyPart.Chest) return "The ventilator cycles. The chest barely moves.";
            if ((_maskFit == MaskFit.Reseated || _maskFit == MaskFit.Checked) && site == BodyPart.Head)
                return "The mask sits flat against the cheek.";
            if (site == BodyPart.Chest && _ventRunning)
                return _maskFit == MaskFit.Reseated && !SealedBreathComplete ? RecheckMask : "The chest rises evenly with each machine breath.";
            return "";
        }
        private void RefitMask()
        {
            _maskFit = MaskFit.Reseated;
            // Replacing the mask during expiration cannot change the breath already delivered.
            _firstSealedBreath = (int)Math.Ceiling(VentCycles - 1e-9);
        }
        private double StoryBreathPhase(double time) => time * (LaundryVisit && LaundryNeedsWard ? 2.55 : 1.75);

        private void SoundStoryBreath()
        {
            // The S-17 cot, Silva and the training shell animate from this clock.
            if (_view.Stage == ClinicStage.AwaitingAdmission || ChestMotionStrength <= 0 ||
                (Manikin && !_view.AirwaySupported)) return;
            if ((int)(StoryBreathPhase(_time)/(2*Math.PI)) != (int)(StoryBreathPhase(_time-Step)/(2*Math.PI)))
                Emit(_view.AirwaySupported ? ClinicEventKind.BagBreath : ClinicEventKind.SpontaneousBreath,"");
        }

        private double ChestExcursion(double strength)
        {
            if (!_ventRunning && !IsEquipmentEligible)
                return strength * Math.Max(0,Math.Sin(StoryBreathPhase(_time)));
            if (!_ventRunning && UnpoweredBreathRate <= 0) return 0;
            double phase = (_ventRunning ? VentCycles : _spontaneousCycles) % 1;
            return phase < .46 ? strength * Math.Sin(Math.PI * phase / .46) : 0;
        }
    }
}
