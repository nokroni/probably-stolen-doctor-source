namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private const double SevereHypoxia = 72;
        private const double HypoxiaWarningSeconds = 12;
        private const string DelayedHypoxiaWarning =
            "Breathing is too weak to maintain oxygen. Support breathing and check the cause now.";
        private const string DelayedHypoxicArrestWarning =
            "They're deteriorating after prolonged low oxygen. Recheck circulation and call Medbay.";
        private double _hypoxiaWarningAt = -1;
        private bool _complicationBreathingAssessed, _complicationPulseAssessed, _delayedHypoxicArrest;

        private void RecordComplicationBreathingCheck(BodyPart site)
        {
            if (site == BodyPart.Chest && CanObserve(site))
                _complicationBreathingAssessed = true;
        }

        private bool ComplicationBaselineAssessed => _complicationBreathingAssessed && _complicationPulseAssessed;
        private bool HypoxiaWarningActive => _hypoxiaWarningAt >= 0;
        private bool DelayedHypoxiaEligible => IsEquipmentEligible && !ChaseDispatch && !OneRideVisit &&
            !ElectricInjury && DiseaseComplicationDraw(AdmissionSample(_seed ^ 0x7d2185bb),4);

        internal string DelayedHypoxiaThought => HypoxiaWarningActive ? DelayedHypoxiaWarning :
            _delayedHypoxicArrest && !_hasPulse && !CrewBooked ? DelayedHypoxicArrestWarning : null;

        private void AdvanceDelayedHypoxia()
        {
            if (_delayedHypoxicArrest || !ComplicationBaselineAssessed || !DelayedHypoxiaEligible) return;
            // Probe readings can be absent or false. Use the patient's oxygen state and actual rise
            // from effective treatment or support, including repair of the underlying cause.
            if (!_hasPulse || CirculatingOxygen >= SevereHypoxia)
            {
                _hypoxiaWarningAt = -1;
                return;
            }
            if (!HypoxiaWarningActive)
            {
                _hypoxiaWarningAt = _time;
                CriticalFeedback(DelayedHypoxiaWarning);
                return;
            }
            if (_time - _hypoxiaWarningAt + 1e-8 < HypoxiaWarningSeconds) return;

            bool assisted = _view.AirwaySupported;
            _hypoxiaWarningAt = -1;
            _delayedHypoxicArrest = true;
            if (!CrewBooked && TransferBooked) _criticalCrew = _medbayCalledAt;
            bool ventricularRisk = CoronaryCase || DreamDustInfarction || ChestTrauma && _critical.MyocardialTrauma;
            ElectricalRhythm rhythm = !ventricularRisk ? ElectricalRhythm.Asystole :
                (AdmissionSample(_seed ^ 0x5b4c27ab) & 1) == 0 ? ElectricalRhythm.VentricularFibrillation : ElectricalRhythm.VT;
            BeginCriticalArrest(rhythm);
            _view.AirwaySupported = assisted;
            CriticalFeedback(DelayedHypoxicArrestWarning);
        }

        internal bool ComplicationCrewAvailable => IsEquipmentEligible &&
            (_delayedHypoxicArrest || DreamDustDeterioration && DreamDustFindingsRecorded);

        internal bool TryBookComplicationCrew()
        {
            if (!ComplicationCrewAvailable || CrewBooked) return false;
            // Upgrade a routine transport call in place if the crew is already on its way.
            if (TransferBooked) _criticalCrew = _medbayCalledAt;
            else
            {
                NoteCrewInsteadOfPack();
                RecordMedbayBooking(ref _criticalCrew);
            }
            return Accept("Medbay is sending a crew.");
        }

        private bool ComplicationCrewReady => ComplicationCrewAvailable && CrewBooked && CriticalCrewSeconds == 0;
        private bool ComplicationSupportReady => ComplicationCrewReady && _hasPulse && CirculatingOxygen >= 84 &&
            (IsCriticalReferral ? BreathReachesPatient : BreathingUnaided || _view.AirwaySupported || _ventRunning);
    }
}
