namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string DialysisExamCue = "Read the filtration card at the left forearm.";
        internal const string DialysisChemistryCue = "Check chemistry at the left forearm while CPR continues.";
        internal const string DialysisTreatmentCue = "Electrolyte imbalance. Use ClearFlow at a forearm. Keep CPR going.";
        private double _dialysisCorrectionAt = -1;
        internal bool DialysisArrest => _criticalIndex == CriticalCatalog.NightDialysis;
        internal bool DialysisElectrolytesPending => DialysisArrest && _chemSampled && !_saltsGiven;
        internal bool DialysisCardChecked => DialysisArrest && _criticalExam >= 0;

        internal string DialysisCarePrompt
        {
            get
            {
                if (!DialysisArrest || _hasPulse || IsTerminal) return null;
                if (!CriticalSupported) return !PulseAssessed ? "Fit the bag at the head. Check the pulse at the wrist." : "Fit the bedside bag and mask at the head.";
                if (!CprEngaged)
                    return !ManualCompressionsAvailable ? CompressorCarePrompt :
                        !PulseAssessed ? "Check the wrist for a pulse." : "No pulse felt. Start CPR at the chest.";
                if (!DialysisCardChecked) return DialysisExamCue;
                if (!_chemSampled) return DialysisChemistryCue;
                if (!_saltsGiven) return DialysisTreatmentCue;
                return "ClearFlow is taking effect. Keep compressing and watch for a pulse.";
            }
        }

    }
}
