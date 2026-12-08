using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private double _lastStroke = -100;
        private double _lastEstablishedCompression = double.NegativeInfinity;
        private int _linkedStrokes, _perfusingStrokes;
        private const double CompressorFittingTime = 1.5, PoweredStrokeInterval = .55, PowerSliceSeconds = 10;
        private const double CompressionPulseCheckLifetime = 10, AdequateSystolicPressure = 90;
        private double _adequateWristPulseAt = -1;
        private double _compressorFitUntil, _nextPoweredStroke, _compressorSecondsLeft;
        private Func<bool> _spendCompressorCycle;
        private int _compressorIdentity;
        private bool _compressorNeedsPower;
        internal const string UsePoweredCompressions = "Use the chest compressor for compressions.";
        internal const string CompressorPowerRecovery = "Restore power to the chest compressor, then restart it.";
        internal const string CompressorClearChest = "Remove the compressor frame to access the chest.";
        internal bool CompressorAttached => _view.CompressorAttached;
        internal bool CompressorNeedsPower => _compressorNeedsPower && !_hasPulse;
        internal bool ManualCompressionsAvailable => _compressorIdentity == 0 && !CompressorAttached && !CompressorFitting;
        private bool ManualCprActive => _view.CprActive && !_view.PoweredCprActive;
        internal bool CompressorHasPrepaidTime => _compressorSecondsLeft >= Step - 1e-9;
        internal bool CompressorFitting => _compressorFitUntil > 0;
        internal double CompressorFitProgress => !CompressorFitting ? 0 :
            Clamp(1 - (_compressorFitUntil - _time) / CompressorFittingTime,0,1);
        private string CompressorCarePrompt => CompressorNeedsPower || _spendCompressorCycle == null ? CompressorPowerRecovery :
            CompressorFitting ? "Fitting the compressor frame." :
            CompressorAttached ? "Frame fitted. Start the motor." : "Fit the frame, then start the motor.";
        public int CompressionCount { get; private set; }
        public double SecondsSinceCompression { get { return _time - _lastStroke; } }
        private bool MechanicalCpr { get { return _view.CprActive && SecondsSinceCompression < .85 && _linkedStrokes > 0; } }
        private bool HasAdequateSpontaneousCirculation
        {
            get
            {
                if (!_hasPulse) return false;
                double pressure = CurrentSystolic;
                return pressure >= AdequateSystolicPressure && BodyPerfusion(pressure) >= AdequatePerfusion;
            }
        }

        private bool CompressionAgainstConfirmedCirculation => IsEquipmentEligible && _adequateWristPulseAt >= 0 &&
            _time - _adequateWristPulseAt <= CompressionPulseCheckLifetime && HasAdequateSpontaneousCirculation;
        // The bedside chemistry sample can run alongside manual or powered CPR.
        private bool CompressionBlockedByTask => HandsOccupied &&
            ActiveProcedure?.Treatment != PartTreatment.CollectChemistrySample;

        public bool TryCompression()
        {
            if (!ManualCompressionsAvailable || !ManualCprActive || CompressionBlockedByTask || IsTerminal || _view.Stage == ClinicStage.AwaitingAdmission ||
                _view.DefibCharging && _view.ChargedJoules > 0 || _waitingForR) return false;
            return RecordCompression();
        }

        private bool RecordCompression()
        {
            double interval = SecondsSinceCompression;
            if (interval < .28)
            {
                if (!_view.PoweredCprActive) _view.CompressionFeedback = "Release fully before the next press.";
                return false;
            }
            _linkedStrokes = interval > 1.05 ? 1 : _linkedStrokes + 1;
            _lastStroke = _time; CompressionCount++;
            if (!_hasPulse && _linkedStrokes >= 3)
            {
                _lastEstablishedCompression = _time;
                RecordBillableCompressions();
            }
            if (CompressionAgainstConfirmedCirculation)
            {
                _perfusingStrokes = interval > 1.05 ? 1 : _perfusingStrokes + 1;
                if (_perfusingStrokes == 3)
                {
                    _organs.AdjustHeart(-.06);
                    ChangeBurden(2);
                    RecordUnsafeCare("Chest compressions injured a patient with a pulse.",BodyPart.Chest);
                }
            }
            else _perfusingStrokes = 0;
            if (!_view.PoweredCprActive) Emit(ClinicEventKind.CompressionTap,"");
            _view.CompressionFeedback = _view.PoweredCprActive ? "Chest compressor running." :
                _perfusingStrokes >= 3 ? "A pulse is present. Stop chest compressions." :
                _linkedStrokes >= 3 ? "Steady rhythm" : "Press again on the beat";
            return true;
        }

        internal void ConfigureCompressor(int deviceIdentity, bool connected, Func<bool> spendCycle)
        {
            bool replaced = deviceIdentity != _compressorIdentity;
            if (replaced || !connected)
            {
                bool engaged = _view.PoweredCprActive;
                StopPoweredCompressions();
                _compressorSecondsLeft = _compressorFitUntil = 0;
                if (replaced)
                {
                    _view.CompressorAttached = false;
                    _compressorNeedsPower = false;
                }
                else if (engaged) CompressorLostPower();
            }
            _compressorIdentity = deviceIdentity;
            _spendCompressorCycle = connected ? spendCycle : null;
            if (!ManualCompressionsAvailable)
            {
                _resumeCprAfterAnalysis = _resumeCprAfterPulse = _resumeCprAfterAirway = false;
                if (ManualCprActive) ClearActiveCompressions();
            }
        }

        internal string CompressorStartIssue => _silva != SilvaEncounter.None || _recoveryMonitor ||
            IsTerminal || _view.Stage == ClinicStage.AwaitingAdmission || PowerNeedsIsolation ? "Action is unavailable." :
            _hasPulse ? "A pulse is present. The compressor stays off." :
            CompressorFitting || !CompressorAttached && HandsOccupied || ActiveProcedure?.Part == BodyPart.Chest ?
            "Wait until the patient is clear of the current procedure." : null;

        internal string CompressorRemovalIssue => IsTerminal || PowerNeedsIsolation ||
            !CompressorAttached && !CompressorFitting ? "Action is unavailable." : null;

        internal bool TryRemoveCompressor()
        {
            string issue = CompressorRemovalIssue;
            if (issue != null) return Reject(issue);
            StopPoweredCompressions();
            _compressorFitUntil = 0;
            if (CompressorAttached) Emit(ClinicEventKind.SensorReleased,"");
            _view.CompressorAttached = false;
            return Accept("Compressor frame removed.");
        }

        internal bool TryFitCompressor()
        {
            string issue = CompressorStartIssue;
            if (issue != null) return Reject(issue);
            if (_compressorIdentity == 0 || _spendCompressorCycle == null) return Reject("Fit a powered chest compressor to the rack.");
            if (CompressorAttached) return false;
            _view.CprActive = false;
            _compressorFitUntil = _time + CompressorFittingTime;
            return Accept("Fitting the compressor frame.");
        }

        internal bool TryStartCompressor()
        {
            string issue = CompressorStartIssue;
            if (issue != null) return Reject(issue);
            if (!CompressorAttached) return Reject("Fit the compressor frame to the chest first.");
            if (_view.PoweredCprActive) return false;
            if (!EnsureCompressorPower()) return Reject(CompressorPowerRecovery);
            StartPoweredCompressions();
            return Accept(_view.CompressionFeedback);
        }

        private void StartPoweredCompressions()
        {
            _compressorNeedsPower = false;
            _nextPoweredStroke = _time;
            _view.CprActive = _view.PoweredCprActive = true;
            _view.CompressionFeedback = "Chest compressor running.";
        }

        private bool EnsureCompressorPower()
        {
            if (_spendCompressorCycle == null) return false;
            if (CompressorHasPrepaidTime) return true;
            if (!_spendCompressorCycle()) return false;
            _compressorSecondsLeft = PowerSliceSeconds;
            return true;
        }

        private void StopPoweredCompressions()
        {
            if (_view.PoweredCprActive) ClearActiveCompressions();
        }

        private void ClearActiveCompressions()
        {
            _view.CprActive = _view.PoweredCprActive = false;
            _view.CompressionDepth = 0;
            _linkedStrokes = _perfusingStrokes = 0;
            _lastStroke = -100;
        }

        private void CompressorLostPower()
        {
            _compressorNeedsPower = true;
            _view.ActionFeedback = CompressorPowerRecovery;
            _view.CompressionFeedback = _view.ActionFeedback;
            Emit(ClinicEventKind.TechnicalAlert,_view.ActionFeedback);
        }

        private void AdvancePoweredCompressions()
        {
            if (CompressorFitting && _time + 1e-9 >= _compressorFitUntil)
            {
                _compressorFitUntil = 0;
                _view.CompressorAttached = !_hasPulse;
                if (_view.CompressorAttached) Emit(ClinicEventKind.DeviceLatched, "");
            }
            if (!_view.PoweredCprActive) return;
            if (_hasPulse || !_view.CprActive || ActiveProcedure?.Part == BodyPart.Chest)
            {
                StopPoweredCompressions();
                return;
            }
            if (!EnsureCompressorPower())
            {
                StopPoweredCompressions();
                CompressorLostPower();
                return;
            }
            _compressorSecondsLeft -= Step;
            if (_time + 1e-9 < _nextPoweredStroke) return;
            RecordCompression();
            _nextPoweredStroke = _time + PoweredStrokeInterval;
        }

        private void UpdateCompression()
        {
            AdvancePoweredCompressions();
            _view.CompressionDepth = _view.CprActive && SecondsSinceCompression < .38 ?
                Math.Sin(SecondsSinceCompression / .38 * Math.PI) : 0;
            if (!_view.CprActive) { _linkedStrokes = _perfusingStrokes = 0; _lastStroke = -100; }
            if (ManualCprActive && SecondsSinceCompression >= 1.05) _view.CompressionFeedback = "Tap Space for each compression.";
        }
    }
}

