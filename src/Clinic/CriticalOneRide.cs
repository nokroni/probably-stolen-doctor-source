using System;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum RideRoute { None, StaffedWard, ApprovedShuttle }

    public sealed partial class ClinicSession
    {
        internal const string RideRepeatTracingCue = "The chest pressure is back. Compare a new tracing.";
        private const string RideRepeatPressureCue = "Recheck blood pressure after the chest pressure returned.";
        private RideRoute _rideRoute;
        private double _rideFlareAt = -1;
        private double _rideUnassistedIschemia;
        private bool _rideShuttleCanceled, _rideCrewRecorded;
        internal bool OneRideVisit => _criticalIndex == CriticalCatalog.OneRideApproved;
        internal RideRoute CurrentRide => _rideRoute;
        internal bool RideFlare => OneRideVisit && _rideFlareAt >= 0;
        internal bool RideRepeatTracingDue => RideFlare && PrintedAt <= _rideFlareAt;
        private bool RidePressureCurrent => _monitorChannelPowered && !Double.IsNaN(ArtSystolic) ||
            FreshHandoverCuff && _cuffMeasuredAt > Math.Max(_rideFlareAt,_coronaryPulseRestored);
        private bool RideSymptomsUnsettled => RideFlare && !CoronaryReperfused && !CoronarySettled;
        // A staffed crew can continue care at this bed while poor perfusion
        // still prevents the patient from completing observation for transport.
        private bool OneRideStaffedTakeoverReady => RideFlare && _rideRoute == RideRoute.StaffedWard &&
            ObservationInterrupted && _hasPulse && _rhythm == ElectricalRhythm.Sinus && !_hypoxicBradycardia &&
            !_view.CprActive && BreathReachesPatient && _oxygen >= StabilityObservation.RecoveryFloor &&
            !AdverseMedicationUnsettled && !NeedsPressureInjuryExam && !CoronaryTreatmentRunning &&
            RidePressureCurrent && OneRideLocalCareIssue().Length == 0;
        internal bool RidePlanCanceled => _rideShuttleCanceled;
        internal bool RideCanDiscussPayment => OneRideVisit && !IsTerminal && _hasPulse && _oxygen >= 78 && !_view.CprActive;
        internal static bool RideStableCourse(int seed) => RideStableCourse(seed,false);
        // Two of three courses ordinarily flare; doubling that probability covers all three.
        internal static bool RideStableCourse(int seed,bool doubleDiseaseComplications) =>
            !doubleDiseaseComplications && (uint)seed % 3 == 0;
        private bool RideVulnerable => OneRideVisit && !RideStableCourse(_seed,_doubleDiseaseComplications);
        private double RideFlareThreshold => 27 + (uint)_seed % 12;
        private double RideWait => _rideRoute == RideRoute.StaffedWard ? 18 : 20;
        private double RideIschemiaRate => (RideVulnerable ? 1 + .9 * PressorBridgeEffect : 1) *
            (RideFlare ? 1 - .72 * CoronaryObservationProgress : 1);

        private void OneRidePressure(out double systolic,out double diastolic)
        {
            double pressureLoss = !RideFlare ? 0 : Math.Min(16,1.2 * (_time-_rideFlareAt));
            if (RideFlare) pressureLoss *= 1 - .65 * CoronaryObservationProgress;
            systolic = (RideVulnerable ? 93 : 108) - pressureLoss;
            diastolic = (RideVulnerable ? 63 : 72) - .6*pressureLoss;
            if (CoronaryReperfused) { systolic += 10; diastolic += 5; }
        }

        private void AdvanceRideCondition()
        {
            if (_hasPulse && !CoronaryReperfused) _rideUnassistedIschemia += Step;
            if (CrewBooked && CriticalCrewSeconds == 0 && !_rideCrewRecorded)
            {
                _rideCrewRecorded = true;
                RecordCrewArrival(_criticalCrew);
            }
            if (!RideFlare && RideVulnerable && _ischemiaTime >= RideFlareThreshold && !CoronaryReperfused)
            {
                _rideFlareAt = _time;
                if (_bridgeDoseRecord > 0 && _rideUnassistedIschemia < RideFlareThreshold)
                    CareJournal.Add(CareRecordKind.RidePressureTradeoff,_time,BodyPart.Chest,
                        value:_rideUnassistedIschemia,secondaryValue:_bridgeDoseRecord);
                CriticalFeedback(RideRepeatTracingCue);
            }
            if (_rideRoute != RideRoute.ApprovedShuttle || !RideFlare && _hasPulse) return;
            _rideRoute = RideRoute.None;
            _criticalCrew = -1;
            _rideShuttleCanceled = true;
            CareJournal.Add(CareRecordKind.RidePlanCanceled,_time,value:1);
            CriticalFeedback("The shuttle cannot monitor this change. Call the staffed ward.");
        }

        internal string RideShuttleIssue()
        {
            if (!OneRideVisit || IsTerminal || !_hasPulse || RideFlare || _rideShuttleCanceled)
                return "The shuttle cannot monitor this change. Call the staffed ward.";
            if (CrewBooked) return "A transfer is already on its way.";
            if (BodyExamAt < 0) return "Use Body exam to check all sites.";
            if (!MonitorReadable || PreviousPrintTime < 0 || PrintedAt - PreviousPrintTime < 8 || PrintRaised)
                return "Compare two current tracings before confirming the shuttle.";
            if (!RecentPressure || ObservedSystolic < 90) return "Take a current pressure before confirming the shuttle.";
            if (WorkingDiagnosis != "Coronary syndrome" && WorkingDiagnosis != "Myocardial infarction")
                return "Record a coronary diagnosis first.";
            return null;
        }

        private string OneRideLocalCareIssue()
        {
            if (BodyExamAt < 0) return "Use Body exam to check all sites.";
            if (!MonitorReadable || PrintedAt < 0)
                return "Acquire the diagnostic tracing.";
            if (RideRepeatTracingDue) return RideRepeatTracingCue;
            if (WorkingDiagnosis != "Coronary syndrome" && WorkingDiagnosis != "Myocardial infarction")
                return "Record a coronary diagnosis first.";
            if (!CoronaryCareBeforeTransfer)
                return CoronaryObservationCue;
            return "";
        }

        internal bool BookOneRide(RideRoute route)
        {
            if (!OneRideVisit || IsTerminal || route == RideRoute.None) return false;
            if (route == RideRoute.ApprovedShuttle)
            {
                string issue = RideShuttleIssue();
                if (issue != null) return Reject(issue);
            }
            else if (_rideRoute == RideRoute.StaffedWard) return Reject("Crew called");
            if (_rideRoute == RideRoute.ApprovedShuttle)
            {
                _rideShuttleCanceled = true;
                CareJournal.Add(CareRecordKind.RidePlanCanceled,_time,value:0);
            }
            _rideRoute = route;
            _criticalCrew = _time;
            _rideCrewRecorded = false;
            CareJournal.Add(CareRecordKind.CrewRequest,_time);
            return Accept(route == RideRoute.StaffedWard ? "The staffed cardiac ward is sending its crew." :
                "The approved shuttle is coming. Keep the ECG connected.");
        }

        private string OneRideTransferIssue()
        {
            if (!CrewBooked) return _rideShuttleCanceled ? "The shuttle cannot monitor this change. Call the staffed ward." : "Call the Medbay crew.";
            if (RideFlare && !RidePressureCurrent) return RideRepeatPressureCue;
            if (CriticalCrewSeconds > 0) return _rideRoute == RideRoute.ApprovedShuttle ?
                "The approved shuttle is on its way." : "The Medbay crew is on its way.";
            if (_rideRoute == RideRoute.ApprovedShuttle && (!_hasPulse || !MonitorReadable || !RecentPressure))
                return "Recheck the current tracing and pressure before the shuttle leaves.";
            return "";
        }

        private bool CompleteOneRideHandover()
        {
            _view.Stage = ClinicStage.HandedOver;
            _view.CprActive = false;
            ActiveProcedure = null;
            _completeProcedure = null;
            ResetDefibrillator();
            bool honoredPlan = _rideRoute == RideRoute.ApprovedShuttle;
            SetReviewedSatisfaction(honoredPlan ? 94 : 88,
                honoredPlan ? SatisfactionReason.ApprovedShuttle : SatisfactionReason.ChangedTransfer);
            _view.FeeCredits = honoredPlan ? 200 : 150;
            _view.SettlementNote = _rideRoute == RideRoute.ApprovedShuttle ? "The approved shuttle has the patient and both tracings." :
                "The staffed ward has the patient and the clinic's findings.";
            CommitDisposition(VisitDisposition.Transfer);
            Emit(ClinicEventKind.Disposition,_view.SettlementNote);
            return Accept(_view.SettlementNote);
        }
    }
}
