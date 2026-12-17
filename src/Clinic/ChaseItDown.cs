using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const double ChaseStableFollowupWindow = 60;
        internal const int ChaseReperfusionRuns = 3;
        internal const string ChaseNoTransfer = "Security has a hold at Medbay. Treat Luo here.";
        internal const string ChaseObservationCue = "Watch for another rhythm change before discharge.";
        internal const string ChaseEpinephrineCue = "Keep compressions going. Use epinephrine from the forearm tray.";
        internal const string ChaseSupportCue = "Keep ventilating and compressing until blood flow returns.";
        private const string ChaseSealScanFinding = "The repeat ultrasound shows the heart filling freely.";
        private double _chaseFastSince = -1, _chaseConvertedAt = -1, _chaseTwistingSince = -1;
        private double _chaseRecurrenceLoad, _chaseFastLoad, _chaseObservationStarted = -1, _chaseRecoveryPrintAt = -1;
        private double _chaseEctopyAt = -1;
        private int _chaseReperfusionEpisodes;
        private bool _chaseIschemicEpisode, _chaseReferralReviewed, _chaseConfirmedStemi, _chaseSealScanned;

        internal bool ChaseDispatch => CriticalCatalog.IsChase(_criticalIndex);
        internal bool ChaseSealScanDue => ChaseDispatch && _tamponadeRepairedAt >= 0 && !_chaseSealScanned;

        private bool RecordChaseSealScan()
        {
            if (!ChaseDispatch || _tamponadeRepairedAt < 0 || _scanSite != BodyPart.Chest) return false;
            _chaseSealScanned = true;
            return true;
        }
        private bool ChaseIncessant => _criticalIndex == CriticalCatalog.ChaseIncessant;
        internal bool ChaseElectrolyteDriver => ChaseIncessant;
        internal int ChasePriorStripCount => ChaseIncessant ? 1 : 2;
        internal int ChaseFiledPriorStrips => _chaseReferralReviewed ? ChasePriorStripCount : 0;
        private bool ChaseOrganized => _hasPulse && (_rhythm == ElectricalRhythm.Sinus || _rhythm == ElectricalRhythm.Organized);
        private bool ChaseBreathes => ChaseOrganized && RecoveredBreathingReserve;
        internal bool ChaseHasOutput => _hasPulse;
        internal bool ChaseVentricularRhythm => _rhythm == ElectricalRhythm.VT || _rhythm == ElectricalRhythm.VentricularFibrillation;
        internal double ChaseObservationRemaining => _chaseObservationStarted < 0 ? double.NaN :
            Math.Max(0,ChaseStableFollowupWindow - (_time - _chaseObservationStarted));
        internal bool ChaseObservedStableAfterConversion
        {
            get
            {
                if (!ChaseDispatch || _chaseReperfusionEpisodes != ChaseReperfusionRuns || _chaseObservationStarted < 0 ||
                    ChaseObservationRemaining > .01) return false;
                PatientPressure(out double systolic,out _);
                return ChaseVitalsStable(systolic);
            }
        }
        private bool ChasePolymorphic => ChaseDispatch && _rhythm == ElectricalRhythm.VT && _chaseTwistingSince >= 0;

        internal string ChaseReferralEvidence => ChaseIncessant ?
            "Referring clinic · a fast rhythm returned shortly after it slowed. Last cuff reading 133/92, taken before transport." :
            "Referring clinic · two earlier episodes, 10:14 and 11:48. Last cuff reading 133/92, taken before transport.";

        internal string ChasePriorRhythms => ChaseIncessant ?
            "The referring strip shows broad complexes returning after a brief organized interval." :
            "The referring strips document two separately treated runs of broad complexes, with a pause before the second.";

        internal string ChaseChartNote => ChaseIncessant ?
            "The shift clinic could only print a single lead. Luo's chest pressure never went away." :
            "The shift clinic noted sweating and pressure behind the breastbone. It couldn't print a 12-lead.";

        internal void ReadChaseReferral()
        {
            if (!ChaseDispatch || _chaseReferralReviewed) return;
            _chaseReferralReviewed = true;
            NoteRecurrentRhythmEvidence();
            int ordinal = CareJournal.Add(CareRecordKind.ReferringChart,_time,value:ChasePriorStripCount);
            var paper = new double[CareStrip.PrintRhythmSamples];
            for (int i=0; i<ChasePriorStripCount; i++)
            {
                CopyChasePriorStrip(paper,i);
                CareJournal.SaveStrip(CareStripKind.ReferringClinic,ordinal,_time,paper,i+1);
            }
        }

        private void InitializeChase()
        {
            CareJournal.Name(CriticalCatalog.ChaseTitle);
            _view.PatientName = "Luo Ming";
            _rhythm = ElectricalRhythm.Sinus;
            _oxygen = 83;
        }

        internal void CopyChasePriorStrip(double[] into,int strip)
        {
            for (int i = 0; i < into.Length; i++)
            {
                double seconds = CareStrip.RhythmSeconds * i / (double)into.Length;
                bool organized = ChaseIncessant ? seconds >= 2.4 && seconds < 4 : seconds >= (strip == 0 ? 3.5 : 4.3);
                double beats = seconds * (organized ? 86 : strip == 0 ? 178 : 187) / 60;
                double phase = beats - Math.Floor(beats);
                into[i] = organized ? Qrs(phase) : VentricularTachycardiaComplex(phase);
            }
        }

        private void RecordChaseConversion()
        {
            _chaseConvertedAt = _time;
            _chaseTwistingSince = _chaseFastSince = -1;
            _chaseEctopyAt = -1;
            _chaseRecurrenceLoad = _chaseFastLoad = 0;
            _chaseObservationStarted = -1;
        }

        private void AdvanceChase()
        {
            // Rhythm and pump reserve can worsen together. They recover on separate clocks.
            double rate = 1 + .47 * PressorBridgeEffect - .55 * RhythmBufferEffect;
            if (ChaseElectrolyteDriver && _saltsGiven)
                rate *= 1 - .36 * Clamp((_time - _chaseSaltsAt) / 12,0,1);
            if (ChaseOrganized)
            {
                if (CoronaryReperfused)
                {
                    if (_chaseReperfusionEpisodes >= ChaseReperfusionRuns && _tamponadeAt < 0)
                        StartInfarctTamponade();
                    AdvanceChaseObservation();
                    if (_chaseReperfusionEpisodes >= ChaseReperfusionRuns) return;
                }
                else if (_chaseIschemicEpisode) return;

                double window = !CoronaryReperfused ? 70 + (uint)_seed % 11 :
                    _chaseReperfusionEpisodes == 0 ? 12 : (ChaseIncessant ? 25 : 34) + (uint)_seed % 6;
                _chaseRecurrenceLoad += Step * rate;
                if (_chaseEctopyAt < 0 && _chaseRecurrenceLoad >= window - 4.5) _chaseEctopyAt = _time;
                if (_chaseRecurrenceLoad + 1e-9 >= window)
                {
                    if (CoronaryReperfused) _chaseReperfusionEpisodes++;
                    else _chaseIschemicEpisode = true;
                    StartChaseEpisode(ChaseIncessant && _chaseReperfusionEpisodes == 2);
                }
                return;
            }
            _chaseObservationStarted = -1;
            if (_rhythm != ElectricalRhythm.VT) return;
            _chaseFastLoad += Step * rate;
            if (_hasPulse && _chaseFastLoad >= 4)
                ChaseLoseOutput(ElectricalRhythm.VT);
            if (_chaseFastLoad >= (ChasePolymorphic ? 21 : 31 + (uint)_seed % 8))
                ChaseLoseOutput(ElectricalRhythm.VentricularFibrillation);
        }

        private void ChaseLoseOutput(ElectricalRhythm rhythm)
        {
            if (_hasPulse)
            {
                _coronaryArrestAt = _time;
                LosePulse(keepUnsynchronizedCharge:true);
                _criticalArrested = true;
                _criticalStable = -1;
            }
            _rhythm = rhythm;
        }

        private void AdvanceChaseOxygen(bool breathing)
        {
            double target = Math.Min(LungOxygenLimit,_hasPulse ? 80 + 18 * HeartHealth : MechanicalCpr ? 78 : 55);
            if (!breathing) target = Math.Min(target,43);
            double rate = target > _oxygen ? 1.05 : _hasPulse ? .72 : 1.5;
            _oxygen = Clamp(_oxygen + Clamp(target - _oxygen,-rate * Step,rate * Step),27,98);
        }

        private void StartChaseEpisode(bool polymorphic)
        {
            // Recurrent ischemic/reperfusion injury supplies local heart damage.
            // The ordinary pump-reserve rule decides whether a shock restores output.
            _organs.AdjustHeart(-.18);
            _rhythm = ElectricalRhythm.VT;
            _chaseFastSince = _time;
            _chaseTwistingSince = polymorphic ? _time : -1;
            _chaseEctopyAt = -1;
            _chaseFastLoad = _chaseRecurrenceLoad = 0;
            _chaseObservationStarted = -1;
            _criticalConverted = false;
            _criticalStable = -1;
            _pulseMeasuredAt = -1;
            ClearEpinephrineCirculationEvidence();
            _view.PulseFinding = "Earlier finding is stale - reassess circulation";
            _view.Stage = ClinicStage.Active;
            if (MonitorReadable)
            {
                NoteRecurrentRhythmEvidence();
                CareJournal.Add(CareRecordKind.RecurrentEcg,_time,BodyPart.Chest,MeasurementValidity.Reliable);
            }
        }

        private void AdvanceChaseObservation()
        {
            PatientPressure(out double systolic,out _);
            if (!ChaseVitalsStable(systolic)) _chaseObservationStarted = -1;
            else if (_chaseObservationStarted < 0) _chaseObservationStarted = _time;
        }

        private bool ChaseVitalsStable(double systolic) => ChaseOrganized && !_view.CprActive && !_ventRunning &&
            (_chaseReperfusionEpisodes < ChaseReperfusionRuns || _tamponadeRepairedAt >= 0) &&
            ChaseBreathes && _oxygen >= 90 && systolic >= 94 && MonitorReadable && _monitorChannelPowered;

        private double _chaseSaltsAt = -1;
        private bool NeedsElectrolyteCorrection => (ChaseElectrolyteDriver || CriticalHas(Care.Salts)) && !_saltsGiven;

        private void ChaseVentricularPressure(out double systolic,out double diastolic)
        {
            double fall = Clamp((_time - _chaseFastSince) / 4,0,1);
            systolic = 85 - 24 * fall;
            diastolic = 51 - 15 * fall;
        }

        private double ChaseEctopySignal(double time,double phase)
        {
            if (_chaseEctopyAt < 0 || !ChaseOrganized || ((int)((time - _chaseEctopyAt) * 1.4) & 1) != 0) return 0;
            // A wide early complex falls across the preceding beat's T wave.
            return -.83 * Gaussian(phase,.51,.027) + .55 * Gaussian(phase,.59,.040);
        }

        private double ChaseVentricularWave(double time,double phase)
        {
            if (!ChasePolymorphic) return VentricularTachycardiaComplex(phase);
            double changingAxis = Math.Sin(2.3 * (time - _chaseTwistingSince));
            return Clamp(VentricularComplex(phase) * changingAxis + .09 * Math.Sin(11 * time),-1,1);
        }

        private string ChaseDispositionIssue()
        {
            if (!BreathReachesPatient) return "Luo isn't breathing. Support ventilation.";
            string signalIssue = !_monitorChannelPowered ? "Fit and power the licensed equipment." : ManualEcgIssue;
            if (!_hasPulse)
            {
                if (signalIssue != null) return signalIssue;
                if (ShockArtifact && !ObservedArrestForEpinephrine)
                    return "Wait for the ECG to clear after the shock.";
                if (!ShockArtifact && ChaseVentricularRhythm)
                    return "Shock the ventricular rhythm in unsynchronized mode.";
                if (!MechanicalCpr)
                {
                    if (!ManualCompressionsAvailable) return CompressorCarePrompt;
                    if (!ShockArtifact && _rhythm == ElectricalRhythm.Organized)
                        return "The rhythm changed. There's still no pulse. Resume CPR.";
                    return ObservedArrestForEpinephrine ? "No pulse felt. Start CPR at the chest." : "Check the wrist for a pulse.";
                }
                return ChaseEpinephrineGiven ? ChaseSupportCue : ChaseEpinephrineCue;
            }
            if (_view.CprActive) return "Stop CPR";
            if (HandsOccupied) return "Your hands are busy. Finish the current task first.";
            if (signalIssue != null) return signalIssue;
            if (!ChaseOrganized) return ShockArtifact ? "Wait for the ECG to clear after the shock." :
                "Shock the ventricular rhythm in unsynchronized mode.";
            if (_criticalExam < 0) return CompressorAttached ? CompressorClearChest : "Examine the chest.";
            if (!_chaseConfirmedStemi) return "Acquire the diagnostic tracing.";
            if (!_heparinGiven) return "Prepare heparin at a forearm.";
            if (!CoronaryReperfused) return CoronaryTreatmentRunning ? "Reperfusion underway. Keep the ECG connected." :
                "Use the surgery core to restore coronary flow.";
            if (TamponadePending) return InfarctComplicationDispositionIssue();
            if (!ChaseBreathes || _oxygen < 90) return "Support breathing and watch for recovery.";
            if (_ventRunning) return "Luo is breathing again. Stop the ventilator and watch.";
            if (!ChaseObservedStableAfterConversion) return ChaseObservationCue;
            double lastIntervention = Math.Max(_chaseConvertedAt,_tamponadeRepairedAt);
            if (_chaseRecoveryPrintAt <= lastIntervention) return "Take a repeat 12-lead after reperfusion.";
            if (MonitorPulse!=true && (_pulseMeasuredAt <= lastIntervention || _time - _pulseMeasuredAt > 45))
                return "Check the wrist for a pulse.";
            if (!RecentPressure || _cuffMeasuredAt <= lastIntervention && !_arterialConnected)
                return "Recheck Luo's pressure before discharge.";
            if (WorkingDiagnosis != "Myocardial infarction") return "Record myocardial infarction on the chart.";
            return "";
        }
    }
}
