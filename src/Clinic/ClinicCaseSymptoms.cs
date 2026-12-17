using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ProbablyStolenDoctor.Clinic
{
    [Flags]
    internal enum CaseSymptom
    {
        None = 0, VT = 1 << 0, VF = 1 << 1, Asystole = 1 << 2, AF = 1 << 3,
        SVT = 1 << 4, EscapeRhythm = 1 << 5, NoPulse = 1 << 6,
        NoSpontaneousBreathing = 1 << 7, HypoxicBradycardia = 1 << 8, Bleeding = 1 << 9,
        LowGlucose = 1 << 10, ChestPressure = 1 << 11, MedicationReaction = 1 << 12,
        AbdominalPain = 1 << 13, Headache = 1 << 14, ChestDiscomfort = 1 << 15, PEA = 1 << 16,
        PulmonaryShock = 1 << 17, Dyspnea = 1 << 18, Infarction = 1 << 19, Stroke = 1 << 20,
        PulmonaryEmbolism = 1 << 21, AorticDissection = 1 << 22, AorticRupture = 1 << 23, PumpFailure = 1 << 24,
        Fracture = 1 << 25, Dislocation = 1 << 26, AtrialRapidRate = 1 << 27,
        CardiacTamponade = 1 << 28, AtrioVentricularBlock = 1 << 29, Hyperthermia = 1 << 30
    }

    internal enum CaseSymptomEnd { Corrected = 1, Changed = 2, Unresolved = 3 }

    internal readonly struct CaseSymptomInterval
    {
        internal readonly CaseSymptom Kind;
        internal readonly double Start, End;
        internal readonly CaseSymptomEnd EndState;

        internal CaseSymptomInterval(CaseSymptom kind,double start,double end,CaseSymptomEnd endState)
        {
            Kind = kind;
            Start = start;
            End = end;
            EndState = endState;
        }

        internal bool IsRhythm => Kind is CaseSymptom.PEA or CaseSymptom.AtrioVentricularBlock ||
            Kind >= CaseSymptom.VT && Kind <= CaseSymptom.EscapeRhythm;

        internal string KindLabel => Kind switch {
            CaseSymptom.VT => "VT",
            CaseSymptom.VF => "VF",
            CaseSymptom.Asystole => "Asystole",
            CaseSymptom.AF => "AF",
            CaseSymptom.SVT => "SVT",
            CaseSymptom.EscapeRhythm => "Escape rhythm",
            CaseSymptom.PEA => "Pulseless electrical activity",
            CaseSymptom.NoPulse => "Absent pulse",
            CaseSymptom.NoSpontaneousBreathing => "No spontaneous breathing",
            CaseSymptom.HypoxicBradycardia => "Hypoxic bradycardia",
            CaseSymptom.Bleeding => "Active bleeding",
            CaseSymptom.LowGlucose => "Low blood sugar",
            CaseSymptom.ChestPressure => "Chest pressure",
            CaseSymptom.MedicationReaction => "Medication reaction",
            CaseSymptom.AbdominalPain => "Abdominal pain",
            CaseSymptom.Headache => "Headache",
            CaseSymptom.ChestDiscomfort => "Chest discomfort",
            CaseSymptom.PulmonaryShock => "Obstructive shock",
            CaseSymptom.Dyspnea => "Difficulty breathing",
            CaseSymptom.Infarction => "Myocardial infarction",
            CaseSymptom.Stroke => "Stroke",
            CaseSymptom.PulmonaryEmbolism => "Pulmonary embolism",
            CaseSymptom.AorticDissection => "Aortic dissection",
            CaseSymptom.AorticRupture => "Aortic rupture",
            CaseSymptom.PumpFailure => "Heart failure",
            CaseSymptom.Fracture => "Fracture",
            CaseSymptom.Dislocation => "Shoulder dislocation",
            CaseSymptom.AtrialRapidRate => "Fast ventricular rate",
            CaseSymptom.CardiacTamponade => "Cardiac tamponade",
            CaseSymptom.AtrioVentricularBlock => "AV block",
            CaseSymptom.Hyperthermia => "Hyperthermia",
            _ => ""
        };
    }

    internal sealed partial class ClinicCareJournal
    {
        private const int SymptomLimit = 128;
        private static readonly CaseSymptom[] SymptomKinds = (CaseSymptom[])Enum.GetValues(typeof(CaseSymptom));
        private readonly Dictionary<CaseSymptom,double> _symptomStarts = new Dictionary<CaseSymptom,double>();
        private readonly List<CaseSymptomInterval> _symptomIntervals = new List<CaseSymptomInterval>();
        private CaseSymptom _symptomRhythm, _symptomSigns;

        internal IReadOnlyList<CaseSymptomInterval> SymptomIntervals { get; }
        internal bool HasSymptomHistory { get; private set; }
        internal bool EarlierSymptomsOmitted { get; private set; }

        internal void ObserveSymptoms(double time,CaseSymptom rhythm,CaseSymptom signs)
        {
            if (Disposition != VisitDisposition.Unknown) return;
            HasSymptomHistory = true;
            if (rhythm != _symptomRhythm)
            {
                if (_symptomRhythm != CaseSymptom.None)
                    CloseSymptom(_symptomRhythm,time,rhythm == CaseSymptom.None ? CaseSymptomEnd.Corrected : CaseSymptomEnd.Changed);
                if (rhythm != CaseSymptom.None) _symptomStarts.Add(rhythm,time);
                _symptomRhythm = rhythm;
            }

            CaseSymptom changed = signs ^ _symptomSigns;
            if (changed == CaseSymptom.None) return;
            foreach (var kind in SymptomKinds)
            {
                if ((changed & kind) == 0) continue;
                if ((signs & kind) != 0) _symptomStarts.Add(kind,time);
                else CloseSymptom(kind,time,CaseSymptomEnd.Corrected);
            }
            _symptomSigns = signs;
        }

        private void CloseSymptom(CaseSymptom kind,double time,CaseSymptomEnd state)
        {
            double start = _symptomStarts[kind];
            _symptomStarts.Remove(kind);
            // Intermediate states in a single action cannot form a visible episode.
            // Preserve a problem present at disposition, even in an immediate handoff.
            if (time == start && state != CaseSymptomEnd.Unresolved) return;
            if (_symptomIntervals.Count == SymptomLimit)
            {
                _symptomIntervals.RemoveAt(0);
                EarlierSymptomsOmitted = true;
            }
            _symptomIntervals.Add(new CaseSymptomInterval(kind,start,time,state));
        }

        private void FinishSymptoms(double time)
        {
            foreach (var kind in SymptomKinds)
                if (_symptomStarts.ContainsKey(kind)) CloseSymptom(kind,time,CaseSymptomEnd.Unresolved);
        }

        internal string EncodeSymptoms()
        {
            if (!HasSymptomHistory || Disposition is VisitDisposition.Unknown or VisitDisposition.Practice) return "";
            var report = new StringBuilder(EarlierSymptomsOmitted ? "1,1" : "1,0");
            var culture = CultureInfo.InvariantCulture;
            foreach (var interval in _symptomIntervals)
                report.Append('\n').Append(((int)interval.Kind).ToString(culture))
                    .Append(',').Append(interval.Start.ToString("R",culture)).Append(',').Append(interval.End.ToString("R",culture))
                    .Append(',').Append(((int)interval.EndState).ToString(culture));
            return report.ToString();
        }

        internal void RestoreSymptoms(string text)
        {
            if (HasSymptomHistory || Disposition is VisitDisposition.Unknown or VisitDisposition.Practice ||
                String.IsNullOrEmpty(text) || text.Length > 9000) return;
            string[] rows = text.Split('\n');
            if (rows.Length > SymptomLimit + 1 || (rows[0] != "1,0" && rows[0] != "1,1")) return;
            double finish = Records[Records.Count-1].Time, lastEnd = 0;
            var intervals = new List<CaseSymptomInterval>(rows.Length-1);
            var priorEndByKind = new Dictionary<CaseSymptom,double>();
            var culture = CultureInfo.InvariantCulture;
            for (int i=1; i<rows.Length; i++)
            {
                var cells = rows[i].Split(',');
                if (cells.Length != 4 ||
                    !Int32.TryParse(cells[0],NumberStyles.None,culture,out int kind) || kind == 0 ||
                    !Enum.IsDefined(typeof(CaseSymptom),kind) ||
                    !Double.TryParse(cells[1],NumberStyles.Float,culture,out double start) ||
                    !Double.TryParse(cells[2],NumberStyles.Float,culture,out double end) ||
                    !(start >= 0 && end >= start && end >= lastEnd && end <= finish) ||
                    !Int32.TryParse(cells[3],NumberStyles.None,culture,out int state) ||
                    !Enum.IsDefined(typeof(CaseSymptomEnd),state)) return;
                var interval = new CaseSymptomInterval((CaseSymptom)kind,start,end,(CaseSymptomEnd)state);
                if (interval.EndState == CaseSymptomEnd.Unresolved ? end != finish : end == start) return;
                if (interval.EndState == CaseSymptomEnd.Changed && !interval.IsRhythm ||
                    priorEndByKind.TryGetValue(interval.Kind,out double priorEnd) && start < priorEnd) return;
                priorEndByKind[interval.Kind] = lastEnd = end;
                intervals.Add(interval);
            }
            _symptomIntervals.AddRange(intervals);
            HasSymptomHistory = true;
            EarlierSymptomsOmitted = rows[0] == "1,1";
        }
    }

    public sealed partial class ClinicSession
    {
        private bool _coronaryInfarctDocumented;

        private CaseSymptom CurrentRhythm => InfarctAvBlockActive ? CaseSymptom.AtrioVentricularBlock : _rhythm switch {
                ElectricalRhythm.VT => CaseSymptom.VT,
                ElectricalRhythm.VentricularFibrillation => CaseSymptom.VF,
                ElectricalRhythm.Asystole => CaseSymptom.Asystole,
                ElectricalRhythm.AF => CaseSymptom.AF,
                ElectricalRhythm.SVT => CaseSymptom.SVT,
                ElectricalRhythm.Escape => CaseSymptom.EscapeRhythm,
                ElectricalRhythm.Organized when !_hasPulse => CaseSymptom.PEA,
                _ => CaseSymptom.None
            };

        private CaseSymptom CurrentSigns()
        {
            var signs = CaseSymptom.None;
            if (!_hasPulse) signs |= CaseSymptom.NoPulse;
            if (!BreathingUnaided) signs |= CaseSymptom.NoSpontaneousBreathing;
            if (_hypoxicBradycardia) signs |= CaseSymptom.HypoxicBradycardia;
            if (BleedAlert || DressingsRemaining > 0 || ActiveInternalBleeding && (!SecondWorkOrderVisit || _internalBloodSeen))
                signs |= CaseSymptom.Bleeding;
            if (_medicalCase == MedicalCase.LowGlucose && OrdinaryGlucose < StableGlucose ||
                IsCriticalReferral && CriticalHas(Care.Glucose) && GlucoseAfterDose(2.5,5.2) < StableGlucose)
                signs |= CaseSymptom.LowGlucose;
            if (RideSymptomsUnsettled) signs |= CaseSymptom.ChestPressure;
            if (AdverseMedicationUnsettled) signs |= CaseSymptom.MedicationReaction;
            if (_medicalCase == MedicalCase.AbdominalPain && !AbdominalRecovered) signs |= CaseSymptom.AbdominalPain;
            if (_medicalCase == MedicalCase.Headache && !HeadacheRestComplete) signs |= CaseSymptom.Headache;
            if (AorticSurgeryVisit || ChestComplaintVisit && !CardiovascularVisit &&
                (PulmonaryTransferVisit ? !PulmonaryFlowRestored || !_pulmonaryRechecked : !RefluxSettled))
                signs |= CaseSymptom.ChestDiscomfort;
            if (PulmonaryEmbolismShock) signs |= CaseSymptom.PulmonaryShock;
            if (PulmonaryRightHeartFailure) signs |= CaseSymptom.PumpFailure;
            if (PneumoniaDyspnea || BreathingUnaided && _oxygen < 90) signs |= CaseSymptom.Dyspnea;
            if (CoronaryCase && _lastPrint >= 0 &&
                (PrintRaised || PrintedDeWinter || PrintedLeftBundleBlock && WorkingDiagnosis == "Myocardial infarction"))
                _coronaryInfarctDocumented = true;
            if (_coronaryInfarctDocumented && !CoronaryReperfused || PrintedDreamDustInfarction && DreamDustInfarction)
                signs |= CaseSymptom.Infarction;
            if (EarlyIschemicStroke && StrokeReviewComplete) signs |= CaseSymptom.Stroke;
            if (_pulmonaryScanRead && !PulmonaryFlowRestored) signs |= CaseSymptom.PulmonaryEmbolism;
            if (TamponadePending) signs |= CaseSymptom.CardiacTamponade;
            return signs | CardiovascularFindings() | DreamDustSymptoms() | FoundInjuries();
        }

        private CaseSymptom FoundInjuries()
        {
            if (BodyExamAt < 0) return CaseSymptom.None;
            var findings = CaseSymptom.None;
            foreach (BodyPart part in BodyExamOrder)
            {
                var injury = InjuryAt(part);
                if ((injury & (PartInjury.Fracture | PartInjury.Splinted)) == PartInjury.Fracture)
                    findings |= CaseSymptom.Fracture;
                if ((injury & (PartInjury.Dislocation | PartInjury.Reduced)) == PartInjury.Dislocation)
                    findings |= CaseSymptom.Dislocation;
            }
            return findings;
        }

        private CaseSymptom CardiovascularFindings()
        {
            if (!CardiovascularDiagnosisEstablished) return CaseSymptom.None;
            if (AorticRuptureVisit) return CaseSymptom.AorticRupture;
            if (AorticSurgeryVisit) return CaseSymptom.AorticDissection;
            if (PumpFailureVisit) return CaseSymptom.PumpFailure;
            if (StableAfVisit && !CardiovascularRateControlled && _rhythm == ElectricalRhythm.AF)
                return CaseSymptom.AtrialRapidRate;
            return CaseSymptom.None;
        }

        private void RecordCaseSymptoms()
        {
            if (_view.Stage == ClinicStage.AwaitingAdmission || IsTerminal) return;
            var rhythm = CurrentRhythm;
            var signs = CurrentSigns();
            CareJournal.ObserveSymptoms(_time,rhythm,signs);
            UpdateBedsideFindings(rhythm,signs);
        }
    }
}
