using System;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum DefibAttempt { Charge = 1, Deliver, Synchronized }

    internal enum CareBlocker
    {
        None, ChargeSettings, Battery, Uncharged, Compressions, Confirmation, RhythmChanged,
        DefibUnavailable, LeadsOff, LeadsUnreadable, SyncMarkers, Infection, PulsePending, PulseNeeded,
        Pulseless, TraceNeeded, PulseAfterTrace, CuffPending, CuffNeeded, PressureAdequate,
        CaseEnded, ProcedureClosed, CirculationChanged, SupplyUnavailable, HandsBusy, Isolation, UnsynchronizedRhythm
    }

    internal enum CareMedicine
    {
        None, BroadGuard, GlucoRescue, ClearFlow, PulseLift, BloodBag, BlueBlood, Naloxgone, Heparin,
        Salve, Alcohol, FishRoe, Oxymore, Nomore, Phagimycin, Synaprest
    }

    internal static class CareDecisions
    {
        internal static string BlockerText(CareBlocker reason) => reason switch
        {
            CareBlocker.ChargeSettings => "Check the rhythm and energy before charging.",
            CareBlocker.Battery => "Not enough battery power.",
            CareBlocker.Uncharged => "Charge the defibrillator before delivery.",
            CareBlocker.Compressions => "Stop compressions and stand clear before shock.",
            CareBlocker.Confirmation => ClinicSession.ManualShockWarning,
            CareBlocker.RhythmChanged => "Recheck the ECG rhythm.",
            CareBlocker.DefibUnavailable => "No defibrillator connected.",
            CareBlocker.LeadsOff => "Attach the ECG at the chest.",
            CareBlocker.LeadsUnreadable => "ECG signal lost - check leads.",
            CareBlocker.SyncMarkers => "No reliable SYNC markers. Reassess rhythm and circulation.",
            CareBlocker.Infection => "Support breathing and treat the infection.",
            CareBlocker.PulsePending => "Give the wrist check a moment.",
            CareBlocker.PulseNeeded => "Check the wrist for a pulse.",
            CareBlocker.Pulseless => "No definite pulse felt",
            CareBlocker.TraceNeeded => "Acquire a 12-lead ECG.",
            CareBlocker.PulseAfterTrace => "Recheck the wrist after the ECG.",
            CareBlocker.CuffPending => "Wait for the cuff reading.",
            CareBlocker.CuffNeeded => ClinicSession.SyncPressureNeeded,
            CareBlocker.PressureAdequate => "BP is not low.",
            CareBlocker.CaseEnded => "The case ended during this action.",
            CareBlocker.ProcedureClosed => "The procedure window was closed before completion.",
            CareBlocker.CirculationChanged => "The patient's circulation changed during care.",
            CareBlocker.SupplyUnavailable => "No eligible stock is reserved.",
            CareBlocker.HandsBusy => "Your hands are busy. Finish the current task first.",
            CareBlocker.Isolation => "Isolate the damaged power connection before touching the patient.",
            CareBlocker.UnsynchronizedRhythm => ClinicSession.UnsynchronizedRhythmCue,
            _ => null
        };

        internal static CareMedicine MedicineFor(string stockKey) => stockKey switch
        {
            "broadguard" => CareMedicine.BroadGuard, "glucorescue" => CareMedicine.GlucoRescue,
            "clearflow" => CareMedicine.ClearFlow, "pulselift" => CareMedicine.PulseLift,
            "redblood" => CareMedicine.BloodBag, "blueblood" => CareMedicine.BlueBlood,
            "naloxgone" => CareMedicine.Naloxgone, "heparin" => CareMedicine.Heparin,
            _ => NativeMedicine.CareItem(stockKey) switch
            {
                NativeMedicine.Salve => CareMedicine.Salve, NativeMedicine.Alcohol => CareMedicine.Alcohol,
                NativeMedicine.FishRoe => CareMedicine.FishRoe, NativeMedicine.Oxymore => CareMedicine.Oxymore,
                NativeMedicine.Nomore => CareMedicine.Nomore, NativeMedicine.Phagimycin => CareMedicine.Phagimycin,
                NativeMedicine.Synaprest => CareMedicine.Synaprest, _ => CareMedicine.None
            }
        };

        internal static string MedicineName(CareMedicine medicine) => medicine switch
        {
            CareMedicine.BroadGuard => "BroadGuard", CareMedicine.GlucoRescue => "GlucoRescue",
            CareMedicine.ClearFlow => "ClearFlow", CareMedicine.PulseLift => "PulseLift",
            CareMedicine.BloodBag => "Blood Bag", CareMedicine.BlueBlood => "Blue Blood",
            CareMedicine.Naloxgone => "Naloxgone", CareMedicine.Heparin => "Heparin",
            CareMedicine.Salve => NativeMedicine.MedicalName(NativeMedicine.Salve),
            CareMedicine.Alcohol => NativeMedicine.MedicalName(NativeMedicine.Alcohol),
            CareMedicine.FishRoe => NativeMedicine.MedicalName(NativeMedicine.FishRoe),
            CareMedicine.Oxymore => NativeMedicine.MedicalName(NativeMedicine.Oxymore),
            CareMedicine.Nomore => NativeMedicine.MedicalName(NativeMedicine.Nomore),
            CareMedicine.Phagimycin => NativeMedicine.MedicalName(NativeMedicine.Phagimycin),
            CareMedicine.Synaprest => NativeMedicine.MedicalName(NativeMedicine.Synaprest), _ => null
        };
    }

    internal sealed partial class ClinicCareJournal
    {
        private static bool WholeEnum<T>(double value) where T : Enum =>
            value >= 0 && value <= Int32.MaxValue && value == (int)value && Enum.IsDefined(typeof(T),(int)value);

        private static bool EarlierOrdinal(double value,int ordinal) => value > 0 && value < ordinal && value == (int)value;

        private static bool ValidDecision(CareRecordKind kind,int ordinal,double value,double detail) => kind switch
        {
            CareRecordKind.DefibBlocked => WholeEnum<DefibAttempt>(value) && WholeEnum<CareBlocker>(detail) && detail > 0,
            CareRecordKind.SyncRequested => value == 100 || value == 150 || value == 200 || value == 300 || value == 360,
            CareRecordKind.SyncInterrupted => WholeEnum<CareBlocker>(value) && value > 0 && EarlierOrdinal(detail,ordinal),
            CareRecordKind.MedicineDose => WholeEnum<CareMedicine>(value) && value > 0 && WholeEnum<DoseResult>(detail),
            CareRecordKind.ProcedureInterrupted => WholeEnum<PartTreatment>(value) && WholeEnum<CareBlocker>(detail) && detail > 0,
            CareRecordKind.ProcedureCompleted => WholeEnum<PartTreatment>(value) && (PartTreatment)value is
                PartTreatment.Splint or PartTreatment.Reduce or PartTreatment.MarkScar or PartTreatment.SecureFragment or
                PartTreatment.ChestDrain or PartTreatment.CollectChemistrySample or PartTreatment.SurfaceRevision,
            CareRecordKind.ShockComplication => EarlierOrdinal(value,ordinal),
            CareRecordKind.PulseReviewWindow => EarlierOrdinal(value,ordinal) && detail >= ClinicSession.MinimumPulseReviewWindow,
            _ => true
        };
    }

    public sealed partial class ClinicSession
    {
        private int _syncRequestRecord;
        internal const double MinimumPulseReviewWindow = 8;
        private int _latestCuffRecord, _windowCuffRecord, _lastSeenCuffRecord;
        private double _pulseReviewWindowStart;
        private bool _pulseReviewSuggested;
        private bool _pulseReviewAccessible = true;

        internal void SetPulseReviewAccess(bool accessible)
        {
            _pulseReviewAccessible = accessible;
            if (!accessible) ClosePulseReviewWindow();
        }

        private void TrackPulseReviewWindow()
        {
            // Use the bedside's actual cuff result and the same action gate used by a wrist check.
            if (!ChaseDispatch || _pulseReviewSuggested) return;
            BodyPart site = PreferredFinger;
            bool eligible = _pulseReviewAccessible && IsCriticalAlive && !PowerNeedsIsolation && !HandsOccupied && !CprEngaged && !MonitorPulse.HasValue &&
                _latestCuffRecord != 0 && _latestCuffRecord != _lastSeenCuffRecord &&
                _view.CuffLastAttemptSucceeded && _view.Systolic.Validity == MeasurementValidity.Reliable &&
                _view.Systolic.Age <= 30 && _view.Systolic.Value < 80 &&
                ClinicalSiteIssue(ClinicalAction.AssessPulse,site) == null && (!CrewBooked || CriticalCrewSeconds > 0);
            if (_windowCuffRecord != 0 && (!eligible || _windowCuffRecord != _latestCuffRecord))
                ClosePulseReviewWindow();
            if (!eligible || _pulseReviewSuggested || _windowCuffRecord != 0) return;
            _windowCuffRecord = _latestCuffRecord;
            _pulseReviewWindowStart = _time;
        }

        private void ClosePulseReviewWindow(bool used = false)
        {
            if (used) _lastSeenCuffRecord = _latestCuffRecord;
            if (_windowCuffRecord == 0) return;
            double duration = _time - _pulseReviewWindowStart;
            if (!used && duration >= MinimumPulseReviewWindow)
            {
                CareJournal.Add(CareRecordKind.PulseReviewWindow,_time,PreferredFinger,
                    value:_windowCuffRecord,secondaryValue:duration);
                _pulseReviewSuggested = true;
            }
            _windowCuffRecord = 0;
        }

        private bool RejectAction(ClinicalAction action,CareBlocker reason,string message)
        {
            if (action == ClinicalAction.ChargeDefibrillator) return BlockDefib(DefibAttempt.Charge,reason,message);
            if (action == ClinicalAction.Shock || action == ClinicalAction.ConfirmManualShock)
                return BlockDefib(_sync ? DefibAttempt.Synchronized : DefibAttempt.Deliver,reason,message);
            return Reject(message);
        }

        private bool BlockDefib(DefibAttempt attempt,CareBlocker reason,string message = null)
        {
            if (!IsTerminal && _view.Stage != ClinicStage.AwaitingAdmission)
                CareJournal.Add(CareRecordKind.DefibBlocked,_time,BodyPart.Chest,value:(int)attempt,secondaryValue:(int)reason);
            return Reject(message ?? CareDecisions.BlockerText(reason));
        }

        private void RecordSyncRequest(int energy) => _syncRequestRecord =
            CareJournal.Add(CareRecordKind.SyncRequested,_time,BodyPart.Chest,value:energy);

        private void InterruptSync(CareBlocker reason)
        {
            if (_syncRequestRecord != 0)
            {
                CareJournal.Add(CareRecordKind.SyncInterrupted,_time,BodyPart.Chest,value:(int)reason,secondaryValue:_syncRequestRecord);
                if (!IsTerminal && reason != CareBlocker.CaseEnded) Emit(ClinicEventKind.CapacitorDisarmed,"");
            }
            _syncRequestRecord = 0;
            _waitingForR = false;
            _syncDeadline = 0;
        }

        private enum DoseDelivery { Bedside, OpenPack, InfusionPump }

        // A spent pack and its clinical response are resolved by the same synchronous action.
        // An unavailable pack, a preview and a take-home prescription never start this receipt.
        private bool _doseAwaitingOutcome;
        internal string FindingAfterDose { get; private set; }
        internal double LastDoseAt { get; private set; } = -1;

        private void ShowSpentDose(string key,BodyPart site,DoseResult result,DoseDelivery delivery)
        {
            if (result != DoseResult.Responded && result != DoseResult.NoResponse) return;
            LastDoseAt = _time;
            _doseAwaitingOutcome = CareDecisions.MedicineFor(key) != CareMedicine.None || IsCompoundKey(key);
            if (delivery != DoseDelivery.InfusionPump && UsesSyringe(key) &&
                (site == BodyPart.LeftForearm || site == BodyPart.RightForearm) && !SiteAbsent(site))
                Emit(ClinicEventKind.SyringeInjected,"",site);
            else if (delivery != DoseDelivery.Bedside) Emit(ClinicEventKind.DoseOpened,"");
        }

        private int RecordDose(string key,BodyPart site,DoseResult result,DoseDelivery delivery = DoseDelivery.Bedside)
        {
            ShowSpentDose(key,site,result,delivery);
            var medicine = CareDecisions.MedicineFor(key);
            if (medicine != CareMedicine.None && !IsTerminal && _view.Stage != ClinicStage.AwaitingAdmission)
                return CareJournal.Add(CareRecordKind.MedicineDose,_time,site,value:(int)medicine,secondaryValue:(int)result);
            return 0;
        }

        private void RecordProcedureInterruption(CareBlocker reason)
        {
            var procedure = ActiveProcedure;
            if (procedure == null) return;
            // Removing the last chip switches the same canvas to the pressure step.
            // The final chip still belongs to debris removal if its kit debit failed.
            var step = procedure.Treatment == PartTreatment.ClearDebris && _grateDebrisRemoved == ProcedureGesture.AllDebris
                ? PartTreatment.HoldPressure : procedure.Treatment;
            CareJournal.Add(CareRecordKind.ProcedureInterrupted,_time,procedure.Part,
                value:(int)step,secondaryValue:(int)reason);
        }
    }
}
