using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string LaundryLocalDiagnosis = "Cough-related chest wall pain";
        private static readonly IReadOnlyList<string> LaundryDiagnoses = Array.AsReadOnly(new[]
        {
            LaundryLocalDiagnosis, "Pneumonia", "Respiratory illness", "Asthma exacerbation", ChestPainUnclear
        });
        private bool _laundryHistoryTaken;
        private double _pneumoniaWorseAt = -1;
        private bool SeverePneumonia => LaundryVisit && LaundryNeedsWard || _criticalIndex == CriticalCatalog.BunkhousePneumonia;
        private bool PneumoniaDyspnea => SeverePneumonia && _hasPulse && !PneumoniaBreathingSettled;
        private bool PneumoniaReceivingSupport => BagMaskDelivering || _ventRunning && BreathReachesPatient;
        private bool PneumoniaBreathingSettled => (PneumoniaReceivingSupport || _packGiven && _time >= _responseAt+7) && _oxygen >= 93;

        private void AdvancePneumoniaBreathing()
        {
            if (!SeverePneumonia || !_hasPulse || _criticalIndex == CriticalCatalog.BunkhousePneumonia && _packGiven) return;
            if (_pneumoniaWorseAt < 0 && !PneumoniaReceivingSupport && _criticalExam >= 0 && _time >= Math.Max(25,_criticalExam+8) &&
                DiseaseComplicationDraw(AdmissionSample(_seed ^ 0x305fa619),12))
            {
                _pneumoniaWorseAt = _time;
                CriticalFeedback("Breathing is getting harder and oxygen is falling.",finding:true);
            }
            if (_pneumoniaWorseAt >= 0 && !PneumoniaReceivingSupport)
                _oxygen = Math.Min(_oxygen,Math.Max(69,93-.85*(_time-_pneumoniaWorseAt)));
        }

        internal bool LaundryVisit => _criticalIndex == CriticalCatalog.LaundryQueue;
        private bool LaundryNeedsWard => (_seed & 1) != 0;
        private bool LaundryDiagnosisMatches => LaundryNeedsWard ? WorkingDiagnosis == "Pneumonia" ||
            WorkingDiagnosis == ChestPainUnclear : WorkingDiagnosis == LaundryLocalDiagnosis;
        internal string LaundryHistoryFinding => !_laundryHistoryTaken ? "" : LaundryNeedsWard ?
            "I've been coughing up thick yellow stuff since yesterday. I got winded just walking from the lift." :
            "Dry cough. It started when I shook out the dusty sheets. I can walk fine. It only hurts when I cough or twist right.";

        internal bool AskLaundryHistory()
        {
            if (!LaundryVisit || !IsCriticalAlive || HandsOccupied || _view.CprActive) return false;
            RecordHistory(ref _laundryHistoryTaken);
            if (PneumoniaDyspnea) _examFindings |= CaseSymptom.Dyspnea;
            return Accept(LaundryHistoryFinding);
        }

        private string LaundryFinding(BodyPart site)
        {
            if (!LaundryVisit || _criticalExam < 0 || !_hasPulse || site != BodyPart.Chest) return null;
            return LaundryNeedsWard ?
                "Breathing is fast at rest. There are coarse sounds low on the right. Pressing the ribs does not reproduce the pain." :
                "Air moves evenly. Pressing one spot over the right ribs brings back the same pain.";
        }

        private string LaundryAssessmentIssue()
        {
            if (!_hasPulse) return "Recheck the wrist and compare it with the rhythm.";
            if (!CriticalSupported) return "Pulse felt. Support breathing.";
            if (_criticalExam < 0) return "Examine the chest.";
            if (!_laundryHistoryTaken) return "Ask the patient about their cough and breathing.";
            if (_pneumoniaWorseAt >= 0 && _oxygen < 84 && !PneumoniaReceivingSupport) return "Support breathing before monitored transfer.";
            if (!LaundryNeedsWard && TemperatureMode != ThermometerMode.None && _temperatureTakenAt < 0)
                return "Measure temperature before clearing the patient to go home.";
            return "";
        }
    }
}
