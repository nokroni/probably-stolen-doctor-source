using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string LeftBundlePrintFinding = "Left bundle branch block. ST changes are difficult to interpret.";
        internal const string RightHeartStrainPrintFinding = "Prominent S in I, Q and inverted T in III (S1Q3T3). Possible right heart strain.";

        internal const string DeWinterPrintFinding = "Upsloping ST depression with tall, symmetric T waves in V2–V5. Suspect acute coronary occlusion.";
        internal const string WellensPrintFinding = "Biphasic or deep inverted T waves in V2–V3 after the pain eased. Request urgent coronary review.";
        private enum AnteriorCoronaryPresentation { None, Elevation, DeWinter, Wellens }
        private readonly AnteriorCoronaryPresentation _anteriorCoronary;
        internal bool WellensVisit => _anteriorCoronary == AnteriorCoronaryPresentation.Wellens;
        internal bool PrintedDeWinter { get; private set; }
        internal bool PrintedWellens { get; private set; }
        internal bool PrintedDreamDustInfarction { get; private set; }
        internal const string WellensHistory = "Their chest felt tight while we were sitting down. It eased on the way here.";

        private static AnteriorCoronaryPresentation SelectAnteriorPresentation(int seed)
        {
            if (MedicalCaseForSeed(seed) != MedicalCase.Coronary || IsBuildingSecondOpinion(seed) ||
                AdmissionSample(seed ^ 0x3651ad71) % 3 != 0)
                return AnteriorCoronaryPresentation.None;
            uint variation = AdmissionSample(seed ^ 0x7aded537) % 100;
            if ((seed & 12) == 0)
                return variation < 6 ? AnteriorCoronaryPresentation.DeWinter : AnteriorCoronaryPresentation.Elevation;
            return (seed & 12) == 4 && variation < 5 ?
                AnteriorCoronaryPresentation.Wellens : AnteriorCoronaryPresentation.None;
        }

        private readonly struct AcquiredEcgSample
        {
            internal readonly float Phase, NarrowComplex, RightHeartStrain, AnteriorInjury, AnteriorRecovery;
            internal readonly bool Conducted, DreamDustInjury;
            internal readonly ElectricalRhythm Rhythm;

            internal AcquiredEcgSample(double phase,double narrowComplex,double strain,double anteriorInjury,double anteriorRecovery,bool dreamDustInjury,bool conducted,ElectricalRhythm rhythm)
            {
                Phase = (float)phase;
                NarrowComplex = (float)narrowComplex;
                RightHeartStrain = (float)strain;
                AnteriorInjury = (float)anteriorInjury;
                AnteriorRecovery = (float)anteriorRecovery;
                Conducted = conducted;
                DreamDustInjury = dreamDustInjury;
                Rhythm = rhythm;
            }
        }

        private readonly struct PrintEcgFrame
        {
            internal readonly double Raw, Inferior, Reciprocal;
            internal readonly AcquiredEcgSample Diagnostic;
            internal readonly bool Available;

            internal PrintEcgFrame(double raw,AcquiredEcgSample diagnostic,(double Inferior,double Reciprocal) change)
            {
                Raw = raw;
                Inferior = change.Inferior;
                Reciprocal = change.Reciprocal;
                Diagnostic = diagnostic;
                Available = !double.IsNaN(raw);
            }
        }

        private PrintEcgFrame[] _printEcgHistory;
        private readonly uint _ecgVariation;
        private readonly bool _leftBundleMorphology;
        private readonly bool _rightHeartStrainMorphology;
        private ElectricalRhythm _printedRhythm;
        internal bool PrintedLeftBundleBlock { get; private set; }
        internal bool PrintedRightHeartStrain { get; private set; }
        internal bool PrintedAtrialFibrillation => PrintedAt >= 0 && _printedRhythm == ElectricalRhythm.AF;
        internal bool PrintedSupraventricularTachycardia => PrintedAt >= 0 && _printedRhythm == ElectricalRhythm.SVT;

        // The chest leads progress from S-dominant to R-dominant. A patient's fixed
        // frontal axis and transition shift R, S and T independently at the same beat times.
        private static readonly double[] LeadProjection = { .80,.77,.66,-.65,.57,.73,.53,.62,.74,.82,.94,.88 };
        private static readonly double[] RProgression = { .04,0,-.10,0,-.16,-.04,-.34,-.19,0,.11,.19,.13 };
        private static readonly double[] SProgression = { -.03,0,.022,0,.04,0,-.48,-.37,-.21,-.12,0,.02 };

        // The clinical state changes on its own ticks. Evaluate the waveform model
        // directly between those ticks at times n/250. The half-open interval
        // leaves samples before a shock or rhythm change intact at its tick.
        private static long PrintSampleIndex(long tick) =>
            (tick * CareStrip.PrintSampleRate + WaveformSampleRate - 1) / WaveformSampleRate;

        private void AcquirePrintInterval()
        {
            if (_printEcgHistory == null && !MonitorReadable) return;
            _printEcgHistory ??= new PrintEcgFrame[CareStrip.PrintRhythmSamples];
            bool block = InfarctAvBlockActive;
            double rate = ElectricalRate / 60;
            long end = PrintSampleIndex(_ticks+1);
            for (long i = PrintSampleIndex(_ticks); i < end; i++)
            {
                int index = (int)(i % _printEcgHistory.Length);
                if (!MonitorReadable) { _printEcgHistory[index] = default; continue; }
                double time = i / (double)CareStrip.PrintSampleRate;
                double phase = block ? AvVentricularPhaseAt(time) : BeatPhase(_electricalPhase + (time - _time) * rate);
                bool artifact = ShockArtifactAt(time);
                double signal = ConditionEcg(SampleElectricalSignal(time,phase,0,block),time,artifact);
                var diagnostic = AcquireEcgSample(signal,time,phase,0,block,artifact);
                var change = CoronaryLeadChanges(signal,time,phase,block,artifact);
                _printEcgHistory[index] = new PrintEcgFrame(signal,diagnostic,change);
            }
        }

        private PrintEcgFrame PrintFrame(long index) => _printEcgHistory == null || index < 0 ?
            default : _printEcgHistory[(int)(index % _printEcgHistory.Length)];

        internal double[] FillPrintRhythm()
        {
            var samples = new double[CareStrip.PrintRhythmSamples];
            long first = PrintSampleIndex(_ticks) - samples.Length;
            for (int i = 0; i < samples.Length; i++)
            {
                var frame = PrintFrame(first+i);
                samples[i] = frame.Available ? ProjectMonitorLead(frame.Raw,frame.Diagnostic,frame.Inferior) : double.NaN;
            }
            return samples;
        }

        private double ProjectMonitorLead(double raw,AcquiredEcgSample sample,double inferior)
        {
            if (_monitorEcgHistory == null) return raw;
            if (_leftBundleMorphology)
                return sample.Conducted ? Clamp(LeftBundleLead(1,sample,raw) / LeadProjection[1],-1,1) : raw;
            return Clamp(raw + inferior,-1,1);
        }

        private double[] FillTwelveLeadPrint()
        {
            const int count = CareStrip.SamplesPerLead;
            var samples = new double[CareStrip.LeadCount * count];
            long first = PrintSampleIndex(_ticks) - count;
            for (int i = 0; i < count; i++)
            {
                var frame = PrintFrame(first+i);
                for (int lead = 0; lead < CareStrip.LeadCount; lead++)
                    samples[lead * count + i] = ProjectDiagnosticLead(lead,frame);
            }
            return samples;
        }

        private AcquiredEcgSample AcquireEcgSample(double ecg,double time,double phase,double phaseAdvance,bool block,bool artifact)
        {
            bool conducted = CanProjectConductedBeat(ecg,time,block,artifact);
            double rightHeartStrain = conducted && (_rightHeartStrainMorphology || _pulmonaryShockRecorded) ?
                1 - .85 * PulmonaryRecovery : 0;
            double sampledPhase = conducted ? SampleNarrowPhase(phase,phaseAdvance) : phase;
            // Use the same sub-tick Q/R/S maxima for lead-specific voltage and native
            // lead II. The much broader LBBB complex keeps the unquantized contour.
            double leadPhase = _leftBundleMorphology ? phase : sampledPhase;
            double injury = DreamDustInfarction ? 1 :
                _anteriorCoronary == AnteriorCoronaryPresentation.None ? 0 : RemainingStElevationAt(time);
            double recovery = _anteriorCoronary is AnteriorCoronaryPresentation.Elevation or AnteriorCoronaryPresentation.DeWinter &&
                CoronaryReperfused ? SmoothFraction((time-_reperfusedAt-3)/27) : 0;
            return new AcquiredEcgSample(leadPhase,_leftBundleMorphology && conducted ? Qrs(sampledPhase) : 0,
                rightHeartStrain,injury,recovery,DreamDustInfarction,conducted,_rhythm);
        }

        private double ProjectDiagnosticLead(int lead,PrintEcgFrame frame)
        {
            if (!frame.Available) return double.NaN;
            double raw = frame.Raw;
            double priorGain = lead == 3 ? -.72 : lead == 6 ? -.36 : .72 + .05 * (lead % 5);
            var sample = frame.Diagnostic;
            if (!sample.Conducted) return Clamp(priorGain * raw,-1,1);
            if (_leftBundleMorphology) return Clamp(LeftBundleLead(lead,sample,raw),-1,1);
            if (CoronaryCase && _anteriorCoronary == AnteriorCoronaryPresentation.None)
            {
                double offset = lead is 1 or 2 or 5 ? priorGain * frame.Inferior : lead == 4 ? frame.Reciprocal : 0;
                return Clamp(priorGain * raw + offset,-1,1);
            }

            double phase = sample.Phase;
            double axis = (int)(_ecgVariation % 5) - 2;
            double transition = (int)((_ecgVariation >> 4) % 5) - 2;
            double gain = LeadProjection[lead] + (lead is 0 or 4 ? -.065 * axis : lead is 2 or 5 ? .075 * axis : 0);
            double r = RProgression[lead] + (lead >= 6 ? Math.Max(0,1 - Math.Abs(lead - 8)/3.0) * .085 * transition : 0);
            double t = (lead is 6 or 7 ? -.12 : 0) + .026 * ((int)((_ecgVariation >> 8) % 5) - 2);
            double v = gain * raw + r * Gaussian(phase,RPeakPhase,.018) +
                SProgression[lead] * Gaussian(phase,.328,.017) + t * Gaussian(phase,.54,.06);
            if (lead == 0)
                v -= .57 * sample.RightHeartStrain * Gaussian(phase,.331,.014);
            else if (lead == 2)
                v -= sample.RightHeartStrain * (.46 * Gaussian(phase,.274,.012) + .64 * Gaussian(phase,.54,.065));
            return Clamp(v + AnteriorLeadChange(lead,sample),-1,1);
        }

        private double AnteriorLeadChange(int lead,AcquiredEcgSample sample)
        {
            if (lead < 7 || lead > 10 || sample.AnteriorInjury <= 0 && sample.AnteriorRecovery <= 0) return 0;
            double phase = sample.Phase;
            double weight = lead is 7 or 8 ? 1 : .70;
            double st = SmoothFraction((phase-.34)/.035) * (1-SmoothFraction((phase-.38)/.13));
            double t = Gaussian(phase,.54,.065);
            var presentation = sample.DreamDustInjury ? AnteriorCoronaryPresentation.Elevation : _anteriorCoronary;
            double change = presentation switch
            {
                AnteriorCoronaryPresentation.Elevation => .46*st + .19*t,
                AnteriorCoronaryPresentation.DeWinter => -.32*st + .46*t,
                AnteriorCoronaryPresentation.Wellens when (_ecgVariation & 1) != 0 =>
                    .19*Gaussian(phase,.49,.034) - .46*Gaussian(phase,.57,.041),
                AnteriorCoronaryPresentation.Wellens => -.56*t,
                _ => 0
            };
            if (WellensVisit && lead > 8) weight *= .25;
            return weight * (sample.AnteriorInjury * change - .62*sample.AnteriorRecovery*t);
        }

        private static double LeftBundleLead(int lead,AcquiredEcgSample sample,double raw)
        {
            double phase = sample.Phase;
            double gain = LeadProjection[lead];
            double atrialAndNoise = gain * (raw - sample.NarrowComplex + .12 * Gaussian(phase,.12,.025));
            if (lead is 3 or 6 or 7)
                return atrialAndNoise + .18 * Gaussian(phase,.27,.019) - .83 * Gaussian(phase,.337,.042) + .30 * Gaussian(phase,.56,.065);
            double weight = lead is 0 or 4 or 10 or 11 ? 1 : .62;
            return atrialAndNoise + weight * (.69 * Gaussian(phase,.286,.028) + .72 * Gaussian(phase,.359,.032) -
                .19 * Gaussian(phase,.321,.011) - .31 * Gaussian(phase,.56,.066));
        }

        private void RecordPrintedEcgInterpretation()
        {
            var sample = PrintFrame(PrintSampleIndex(_ticks)-1).Diagnostic;
            _printedRhythm = sample.Conducted ? sample.Rhythm : ElectricalRhythm.Asystole;
            PrintedLeftBundleBlock = sample.Conducted && _leftBundleMorphology;
            PrintedRightHeartStrain = sample.RightHeartStrain >= .65f;
            if (PrintedLeftBundleBlock) PrintFinding = LeftBundlePrintFinding;
            else if (PrintedRightHeartStrain) PrintFinding = RightHeartStrainPrintFinding;
            PrintedDeWinter = sample.Conducted && sample.AnteriorInjury > .5f &&
                _anteriorCoronary == AnteriorCoronaryPresentation.DeWinter;
            PrintedWellens = sample.Conducted && WellensVisit;
            PrintedDreamDustInfarction = sample.Conducted && sample.DreamDustInjury;
            PrintRaised |= PrintedDreamDustInfarction;
            if (PrintedDeWinter) PrintFinding = DeWinterPrintFinding;
            else if (PrintedWellens) PrintFinding = WellensPrintFinding;
            else if (PrintedDreamDustInfarction || sample.Conducted && sample.AnteriorInjury > .5f &&
                _anteriorCoronary == AnteriorCoronaryPresentation.Elevation)
                PrintFinding = "ST elevation in V2–V5. Compare with the chest pain history.";
            if (sample.Conducted && CoronaryReperfused &&
                _anteriorCoronary is AnteriorCoronaryPresentation.Elevation or AnteriorCoronaryPresentation.DeWinter)
                PrintFinding = sample.AnteriorRecovery > .65f ?
                    "The anterior ST change has eased. T waves are inverted in V2–V5." :
                    "The anterior ST change is settling after reperfusion.";
        }

        private readonly bool _convexInferior;
        private bool HasConductedEcgRhythm =>
            _rhythm is ElectricalRhythm.Sinus or ElectricalRhythm.Organized or ElectricalRhythm.AF or ElectricalRhythm.SVT;
        private bool CoronaryBeatReadable => HasConductedEcgRhythm && !MechanicalCpr && !ShockArtifact;

        // Electrical morphology persists in PEA and remains under the compression artifact.
        private bool CanProjectConductedBeat(double ecg,double time,bool block,bool shockArtifact) =>
            HasConductedEcgRhythm && !double.IsNaN(ecg) && !shockArtifact && (!block || AvVentricularBeatAt(time));

        private static double SmoothFraction(double fraction)
        {
            double t = Clamp(fraction,0,1);
            return t*t*(3-2*t);
        }

        // Game time is compressed. In the severe pattern the ST dome falls before the T wave
        // reaches its lasting negative polarity. Both changes follow restoration of flow.
        private double RemainingStElevation => RemainingStElevationAt(_time);
        private double RemainingStElevationAt(double time) => !CoronaryReperfused ? 1 :
            1 - SmoothFraction((time-_reperfusedAt)/(_convexInferior ? 24 : 18));

        private (double Inferior, double Reciprocal) CoronaryLeadChanges(double ecg,double time,double phase,bool block,bool artifact)
        {
            if (_anteriorCoronary != AnteriorCoronaryPresentation.None || !CoronaryStElevation ||
                !CanProjectConductedBeat(ecg,time,block,artifact)) return default;
            double remaining = RemainingStElevationAt(time);
            if (!_convexInferior)
            {
                double st = .22 * Math.Min(Clamp((phase-.35)/.04,0,1),Clamp((.63-phase)/.12,0,1)) * remaining;
                return (st,-.68*st);
            }

            // The inferior QRS loses height and merges into a domed ST-T complex.
            // Avoid changing the reciprocal lead's depolarization when reducing the inferior R wave.
            double qrsWindow = SmoothFraction((phase-.25)/.025) * (1-SmoothFraction((phase-.337)/.03));
            double dome = .84 * SmoothFraction((phase-.297)/.095) * (1-SmoothFraction((phase-.395)/.31));
            double normalT = .26 * Gaussian(phase,.54,.06);
            double stT = (dome-normalT) * remaining;
            if (CoronaryReperfused)
            {
                double inversion = SmoothFraction((time-_reperfusedAt-3)/27);
                stT -= .58 * inversion * Gaussian(phase,.546,.058);
            }
            return (stT-.80*ecg*qrsWindow*remaining,-.62*stT);
        }
    }
}
