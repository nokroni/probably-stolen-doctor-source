using System;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum SentinelPatient { Practice, Shopkeeper, Mara }
    internal enum SentinelPhase { Implant, Airway, Calibrate, Observe, Reassess, FinalWatch, Sign, Cured, Aborted }
    internal enum RecoveryFault { LooseProbe, BreathingHandoff }

    // The pump waits at each bedside check. Only active, focused shop time advances it.
    internal sealed class SentinelProcedure
    {
        internal readonly SentinelPatient Patient;
        internal SentinelPhase Phase { get; private set; }
        internal double Seconds { get; private set; }
        internal int Remaining => (int)Math.Ceiling((Phase switch {
            SentinelPhase.Implant => 20, SentinelPhase.Calibrate => 40, SentinelPhase.Observe => 50,
            SentinelPhase.FinalWatch => 65, _ => Seconds }) - Seconds);
        internal bool Running { get { return Phase < SentinelPhase.Cured; } }
        internal readonly RecoveryFault Fault;
        internal readonly ClinicSession Monitor;
        internal bool Corrected { get; private set; }
        internal bool ChestChecked { get; private set; }
        internal string Finding { get; private set; } = "";
        private double recoveryCheck = -1;
        // A signed-off recovery reading belongs to the completed watch, not the time spent reading paperwork.
        private double filedAt = -1;
        private bool Supported => Monitor.View.AirwaySupported && Monitor.RecoveryProbeGood;
        internal bool Filed => Phase == SentinelPhase.Sign && filedAt >= 0 && Supported;
        internal bool FreshPressure { get { return recoveryCheck >= 0 && Monitor.LastCuffTime > recoveryCheck &&
            Monitor.FreshHandoverCuff; } }
        internal int PressureSecondsRemaining => FreshPressure ?
            Math.Max(1,(int)Math.Ceiling(ClinicSession.HandoverCuffLifetime - (Monitor.View.Time - Monitor.LastCuffTime))) : 0;
        internal bool CanConfirm { get { return Phase == SentinelPhase.Airway ? Corrected && ChestChecked && Monitor.PulseAssessed :
            Phase == SentinelPhase.Reassess ? ChestChecked && FreshPressure && Supported : Filed; } }
        internal SentinelProcedure(SentinelPatient patient,RecoveryFault fault=RecoveryFault.BreathingHandoff)
        {
            Patient = patient; Fault = fault; Monitor = ClinicSession.CreateRecoveryMonitor();
            Monitor.Emit(ClinicEventKind.CoreDriveEngaged,"");
        }
        internal string BodyExamIssue => Phase == SentinelPhase.Airway || Phase == SentinelPhase.Reassess ?
            Monitor.BodyExamIssue : "Finish the current operation phase.";
        internal bool TryStartBodyExam() => BodyExamIssue == null && Monitor.TryStartBodyExam();
        internal void Wrist()
        { if (Running) Monitor.TryAction(ClinicalAction.AssessPulse); }
        internal void Cuff()
        { if (Running) Monitor.TryAction(ClinicalAction.MeasureCuff); }
        internal void Correct(bool probe)
        {
            if (Phase != SentinelPhase.Airway || Corrected) return;
            Monitor.CancelBodyExam();
            if (probe != (Fault == RecoveryFault.LooseProbe))
            {
                Finding = probe ? "The clip is seated flat against the finger." : "Both sides of the chest rise evenly.";
                return;
            }
            Monitor.SetRecoverySupport(true,true);
            Monitor.Emit(probe ? ClinicEventKind.ProbeAttached : ClinicEventKind.DeviceLatched,"");
            Corrected = true;
            ChestChecked = false;
            Finding = probe ? "Clip seated. Watch for an optical wave." : "The chest rises with the bag. Check both sides.";
        }
        internal void Advance(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0) return;
            if (!Running) return;
            double lastExam = Monitor.BodyExamAt;
            Monitor.Advance(seconds);
            if (Monitor.BodyExamAt > lastExam)
            {
                ChestChecked = Monitor.View.AirwaySupported;
                Finding = Monitor.LastBodyFinding(BodyPart.Chest).Observation;
            }
            if (Phase == SentinelPhase.Sign || Phase == SentinelPhase.FinalWatch)
            {
                if (!Supported)
                {
                    filedAt = -1;
                    recoveryCheck = Monitor.View.Time;
                }
                else if (Phase == SentinelPhase.Sign && filedAt < 0 && FreshPressure) filedAt = Monitor.LastCuffTime;
            }
            double limit;
            switch (Phase)
            {
                case SentinelPhase.Implant: limit = 20; break;
                case SentinelPhase.Calibrate: limit = 40; break;
                case SentinelPhase.Observe: limit = 50; break;
                case SentinelPhase.FinalWatch: limit = 65; break;
                default: return;
            }
            Seconds = Math.Min(limit, Seconds + seconds);
            if (Seconds == limit)
            {
                Phase++;
                if (Phase == SentinelPhase.Airway)
                {
                    Monitor.Emit(ClinicEventKind.CotLatched,"");
                    Monitor.SetRecoverySupport(Fault != RecoveryFault.BreathingHandoff,Fault != RecoveryFault.LooseProbe);
                    Monitor.ResetRecoveryWrist(); ChestChecked = false;
                }
                if (Phase == SentinelPhase.Sign && Supported && FreshPressure) filedAt = Monitor.LastCuffTime;
                if (Phase == SentinelPhase.Observe) Monitor.Emit(ClinicEventKind.CoreLatched,"");
                if (Phase == SentinelPhase.Reassess) { recoveryCheck=Monitor.View.Time; ChestChecked=false; }
            }
        }
        internal bool Confirm(SentinelPhase expected)
        {
            if (Phase != expected || !CanConfirm) return false;
            Phase++;
            if (Phase == SentinelPhase.Calibrate) Monitor.Emit(ClinicEventKind.CoreDriveEngaged,"");
            return true;
        }
        internal void Abort() { if (Running) { Monitor.CancelBodyExam(); Phase = SentinelPhase.Aborted; } }
    }
    public sealed partial class ClinicSession
    {
        private bool _recoveryMonitor;
        internal static ClinicSession CreateRecoveryMonitor()
        {
            var monitor=new ClinicSession(100);
            monitor._recoveryMonitor=true; monitor._hasPulse=true; monitor._rhythm=ElectricalRhythm.Sinus;
            monitor._oxygen=96;
            monitor.TryAction(ClinicalAction.Admit); monitor.TryAction(ClinicalAction.AttachEcg);
            monitor.TryAction(ClinicalAction.AttachOximeter); monitor.SetRecoverySupport(true,true);
            monitor.TryAction(ClinicalAction.MeasureCuff);
            return monitor;
        }
        internal double LastCuffTime { get { return _cuffMeasuredAt; } }
        internal bool RecoveryWristChecked { get { return _pulseMeasuredAt >= 0; } }
        internal bool RecoveryProbeGood { get { return _oxGood; } }
        internal void ResetRecoveryWrist() { _pulseMeasuredAt=-1; _view.PulseFinding="Not assessed"; }
        internal void SetRecoverySupport(bool breathing,bool probe)
        {
            _view.AirwaySupported=breathing; _oxGood=probe;
            if (!probe) _pulseSignalSince=-1;
        }
    }
}
