using System;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum EcmoMode { Clamped, VenoVenous, VenoArterial }
    internal enum EcmoEvent { Weaned, Vv, Va, PowerLost, StoppedWhileDependent, CrewVv, CrewVa }

    public sealed partial class ClinicSession
    {
        private const double EcmoPowerPeriod = 10;
        private const double EcmoMinimumNativePerfusion = .54;
        private EcmoMode _ecmoMode;
        private Func<double,bool> _ecmoPower;
        private double _ecmoPaidUntil, _ecmoOxygen;
        private bool _ecmoPowerLost, _ecmoStoppedWhileDependent;
        internal const string EcmoCrewCaption = "Hand over on ECMO";
        internal const string EcmoCrewNote = "Medbay took over with ECMO running. The chest injury still needs treatment.";

        internal bool EcmoRunning => _ecmoMode != EcmoMode.Clamped && !IsTerminal;
        internal bool EcmoCirculationSupported => EcmoRunning && _ecmoMode == EcmoMode.VenoArterial;
        private double EcmoDeliveredOxygen => EcmoRunning && (EcmoCirculationSupported || _hasPulse) ? _ecmoOxygen : 0;
        internal double CirculatingOxygen => Math.Max(_oxygen,EcmoDeliveredOxygen);
        internal double EcmoOutletOxygen => _ecmoOxygen;
        internal string EcmoStatus => _ecmoPowerLost ? "ECMO power lost" :
            _ecmoMode == EcmoMode.VenoArterial ? "VA circulation support" :
            _ecmoMode == EcmoMode.VenoVenous ? "VV oxygen support" : "ECMO disconnected";

        internal static string EcmoRecordText(int value) => (EcmoEvent)value switch
        {
            EcmoEvent.Vv => "VV oxygen support",
            EcmoEvent.Va => "VA circulation support",
            EcmoEvent.PowerLost => "ECMO power lost",
            EcmoEvent.StoppedWhileDependent => "ECMO stopped while the patient still needed support",
            EcmoEvent.CrewVv => "Crew assumed VV ECMO support",
            EcmoEvent.CrewVa => "Crew assumed VA ECMO support",
            _ => "ECMO support weaned"
        };

        private string NativeEcmoWeanIssue()
        {
            if (!_hasPulse) return "No native pulse. Circulation support is still needed.";
            if (CardiogenicShockVisit) return "The patient’s own circulation is still too weak.";
            if (PulmonaryEmbolismShock) return "The embolism is still causing shock.";
            PatientPressure(out double systolic,out _);
            if (NativeBodyPerfusion(systolic) < EcmoMinimumNativePerfusion) return "The patient’s own circulation is still too weak.";
            return _oxygen < 85 ? "Oxygenation is still too low without ECMO." : null;
        }

        private bool EcmoChestReferral
        {
            get
            {
                if (!EcmoRunning || !ChestTrauma || !PleuralBlood || _repaired) return false;
                PatientPressure(out double systolic,out _);
                return systolic < 100 || NativeEcmoWeanIssue() != null;
            }
        }

        private string EcmoChestCrewIssue()
        {
            if (!CrewBooked) return "Call Medbay for chest care.";
            if (AdverseMedicationUnsettled) return "Recheck the patient after the medicine reaction.";
            if (NeedsPressureInjuryExam) return "Repeat the body exam after the new speech or facial changes.";
            if (!MonitorReadable || !_monitorChannelPowered) return "Connect ECG first.";
            if (_criticalExam < 0) return "Examine the patient first.";
            if (!_scanAtSource) return "Scan the region that was tender on exam.";
            if (!PleuralDiagnosisMatches) return SecondWorkOrderVisit ?
                "Compare the chest scan with the chest and thigh diagnosis." : PleuralDiagnosisIssue;
            if (!RecentPressure) return "Check blood pressure with the cuff or arterial line.";
            if (SecondWorkOrderVisit)
            {
                string issue = WorkOrderCauseIssue(onCircuit:true);
                if (issue.Length != 0) return issue;
            }
            PatientPressure(out double systolic,out _);
            if (!EcmoCirculationSupported && (!_hasPulse || NativeBodyPerfusion(systolic) < EcmoMinimumNativePerfusion))
                return "VV supports oxygen only. Circulation still needs support.";
            if (CirculatingOxygen < 78) return "Support breathing and check the injured chest.";
            if (_repairEnd > 0 || ActiveProcedure != null || HandsOccupied) return "Your hands are busy. Finish the current task first.";
            return CriticalCrewSeconds > 0 ? "The Medbay crew is on its way." : null;
        }

        internal bool EcmoChestTakeoverReady => EcmoChestReferral && EcmoChestCrewIssue() == null;

        internal string EcmoIssue(EcmoMode mode)
        {
            if (mode == EcmoMode.Clamped)
                return EcmoRunning ? NativeEcmoWeanIssue() : EcmoStatus;
            if (!IsEquipmentEligible) return "Admit the patient before bedside actions.";
            if (!CriticalDevice(CriticalGear.Ecmo)) return "Fit and power the ECMO console.";
            if (_ecmoMode == mode) return EcmoStatus;
            if (mode == EcmoMode.VenoVenous && !_hasPulse) return "Native circulation required for VV support.";
            return null;
        }

        internal bool TryEcmo(EcmoMode mode,Func<double,bool> draw)
        {
            string issue = EcmoIssue(mode);
            if (issue != null) return Reject(issue);
            if (mode == EcmoMode.Clamped)
            {
                ClampEcmo(false);
                CareJournal.Add(CareRecordKind.EcmoSupport,_time,value:(int)EcmoEvent.Weaned);
                return Accept(EcmoRecordText((int)EcmoEvent.Weaned));
            }
            if (!EcmoRunning)
            {
                if (draw == null || !draw(1)) return Reject("Not enough battery power.");
                _ecmoPower = draw;
                _ecmoPaidUntil = _time + EcmoPowerPeriod;
                _ecmoOxygen = _oxygen;
            }
            _ecmoPowerLost = false;
            _ecmoStoppedWhileDependent = false;
            _ecmoMode = mode;
            CareJournal.Add(CareRecordKind.EcmoSupport,_time,value:(int)(mode == EcmoMode.VenoVenous ? EcmoEvent.Vv : EcmoEvent.Va));
            PatientPressure(out double systolic,out _);
            if (BreathingSupportIndicated || NativeBodyPerfusion(systolic) < AdequatePerfusion)
                RecordEquipmentUse(ClinicEquipmentUse.Ecmo);
            return Accept(EcmoStatus);
        }

        internal bool TryWithdrawEcmo()
        {
            if (!EcmoRunning || NativeEcmoWeanIssue() == null) return false;
            _ecmoStoppedWhileDependent = true;
            ClampEcmo(false);
            string message = EcmoRecordText((int)EcmoEvent.StoppedWhileDependent);
            CareJournal.Add(CareRecordKind.EcmoSupport,_time,value:(int)EcmoEvent.StoppedWhileDependent);
            Emit(ClinicEventKind.ClinicalAlert,message);
            return Accept(message);
        }

        private void ClampEcmo(bool powerLost)
        {
            _ecmoMode = EcmoMode.Clamped;
            _ecmoPowerLost = powerLost;
            _ecmoPower = null;
            _ecmoOxygen = _ecmoPaidUntil = 0;
        }

        private void LoseEcmoPower()
        {
            if (!EcmoRunning) return;
            _ecmoStoppedWhileDependent = NativeEcmoWeanIssue() != null;
            ClampEcmo(true);
            CareJournal.Add(CareRecordKind.EcmoSupport,_time,value:(int)EcmoEvent.PowerLost);
            _view.ActionFeedback = EcmoStatus;
            Emit(ClinicEventKind.ClinicalAlert,EcmoStatus);
        }

        private void AdvanceEcmo()
        {
            if (!EcmoRunning)
            {
                if (_ecmoStoppedWhileDependent && NativeEcmoWeanIssue() == null) _ecmoStoppedWhileDependent = false;
                return;
            }
            if (_time + 1e-8 >= _ecmoPaidUntil)
            {
                if (!_ecmoPower(1)) { LoseEcmoPower(); return; }
                _ecmoPaidUntil += EcmoPowerPeriod;
            }
            // Blood leaving the circuit approaches its target over successive game ticks.
            // Native oxygen and perfusion remain available for testing an independent wean.
            _ecmoOxygen = Math.Min(96,_ecmoOxygen + 3.2 * Step);
        }
    }
}
