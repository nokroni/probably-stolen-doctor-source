using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum CareStripKind { Monitor = 1, TwelveLead, ReferringClinic, BeforeShock, Legacy }

    internal sealed class CareStrip
    {
        internal const int PrintSampleRate = 250, LeadSeconds = 5, RhythmSeconds = 6, LeadCount = 12;
        internal const int SamplesPerLead = LeadSeconds * PrintSampleRate, PrintRhythmSamples = RhythmSeconds * PrintSampleRate;
        internal const int RhythmSamples = 360;
        private const int PriorSamplesPerLead = 180, LiveRateSamplesPerLead = LeadSeconds * ClinicSession.WaveformSampleRate;
        internal readonly CareStripKind Kind;
        internal readonly int EventOrdinal, Number, SampleCount;
        internal readonly double Time;
        internal readonly string Paper, Finding;
        internal readonly int HeartRate;

        internal CareStrip(CareStripKind kind,int ordinal,int number,double time,int sampleCount,string paper,
            string finding = "",int heartRate = -1)
        {
            Kind = kind; EventOrdinal = ordinal; Number = number; Time = time;
            SampleCount = sampleCount; Paper = paper;
            Finding = finding ?? ""; HeartRate = heartRate;
        }

        internal bool TwelveLead => SampleCount is LeadCount * SamplesPerLead or LeadCount * LiveRateSamplesPerLead or LeadCount * PriorSamplesPerLead;
        internal int LeadSamples => TwelveLead ? SampleCount/LeadCount : SampleCount;
        // The oldest pages selected 180 existing monitor samples over five seconds.
        // Their 36 Hz paper density is nominal.
        internal int SampleRate => LeadSamples / (TwelveLead ? LeadSeconds : RhythmSeconds);
        internal double DurationSeconds => TwelveLead ? LeadSeconds : RhythmSeconds;
        internal bool Calibrated => SampleRate == PrintSampleRate;
        internal double[] ReadSamples() => ClinicSession.ReadStrip(Paper,SampleCount);

        internal static bool ContainsSignal(double[] samples) => samples != null &&
            Array.Exists(samples,sample => !Double.IsNaN(sample) && !Double.IsInfinity(sample));

        internal static int CountFor(CareStripKind kind) => kind == CareStripKind.TwelveLead ? LeadCount*SamplesPerLead : PrintRhythmSamples;

        internal static double[] ReadStoredSamples(CareStripKind kind,string paper,bool allowCalibrated)
        {
            // Each format stores one byte per sample. Supported formats have distinct Base64 lengths.
            int count = paper.Length switch
            {
                4*((RhythmSamples+2)/3) when kind != CareStripKind.TwelveLead => RhythmSamples,
                4*((LeadCount*PriorSamplesPerLead+2)/3) when kind is CareStripKind.Legacy or CareStripKind.TwelveLead => LeadCount*PriorSamplesPerLead,
                4*((LeadCount*LiveRateSamplesPerLead+2)/3) when kind is CareStripKind.Legacy or CareStripKind.TwelveLead => LeadCount*LiveRateSamplesPerLead,
                4*((PrintRhythmSamples+2)/3) when allowCalibrated && kind != CareStripKind.TwelveLead => PrintRhythmSamples,
                4*((LeadCount*SamplesPerLead+2)/3) when allowCalibrated && kind is (CareStripKind.Legacy or CareStripKind.TwelveLead) => LeadCount*SamplesPerLead,
                _ => 0
            };
            return count == 0 ? null : ClinicSession.ReadStrip(paper,count);
        }
    }

    internal sealed partial class ClinicCareJournal
    {
        private readonly List<CareStrip> _strips = new List<CareStrip>();
        internal IReadOnlyList<CareStrip> Strips { get; }

        internal void SaveStrip(CareStripKind kind,int ordinal,double time,double[] samples,int number = 1,
            string finding = "",int heartRate = -1)
        {
            bool supported = samples?.Length == CareStrip.CountFor(kind) ||
                kind != CareStripKind.TwelveLead && samples?.Length == CareStrip.RhythmSamples;
            if (Disposition != VisitDisposition.Unknown || ordinal <= 0 || !supported ||
                !CareStrip.ContainsSignal(samples)) return;
            // Repeated automatic discharges keep onset and latest evidence. Every deliberate recording keeps its page.
            if (kind == CareStripKind.BeforeShock)
            {
                int first = _strips.FindIndex(strip => strip.Kind == kind);
                int latest = _strips.FindLastIndex(strip => strip.Kind == kind);
                if (latest != first) _strips.RemoveAt(latest);
            }
            _strips.Add(new CareStrip(kind,ordinal,number,time,samples.Length,ClinicSession.EncodeStrip(samples),finding,heartRate));
            if (kind != CareStripKind.BeforeShock) Filings.Add(ChartFilingKind.Ecg);
        }

        internal string EncodeStrips()
        {
            if (Disposition == VisitDisposition.Unknown || _strips.Count == 0) return "";
            bool hasSampleRate = _strips.Exists(strip => strip.Calibrated);
            bool hasHeader = hasSampleRate || _strips.Exists(strip => strip.HeartRate >= 0 || strip.Finding.Length > 0);
            var text = new StringBuilder(hasSampleRate ? "3\n" : hasHeader ? "2\n" : "1\n");
            foreach (var strip in _strips)
            {
                text.AppendFormat(CultureInfo.InvariantCulture,"{0},{1},{2:R},{3},{4}",
                    (int)strip.Kind,strip.EventOrdinal,strip.Time,strip.Number,strip.Paper);
                if (hasSampleRate) text.AppendFormat(CultureInfo.InvariantCulture,",{0}",strip.SampleRate);
                if (hasHeader) text.AppendFormat(CultureInfo.InvariantCulture,",{0},{1}",strip.HeartRate,strip.Finding);
                text.Append('\n');
            }
            return text.ToString();
        }

        internal void RestoreStrips(string text)
        {
            if (Disposition == VisitDisposition.Unknown || _strips.Count != 0 || String.IsNullOrEmpty(text)) return;
            using var reader = new StringReader(text);
            string version = reader.ReadLine();
            if (version is not ("1" or "2" or "3")) return;
            bool hasSampleRate = version == "3";
            bool hasHeader = version != "1";
            int fieldCount = hasSampleRate ? 8 : hasHeader ? 7 : 5;
            var restored = new List<CareStrip>();
            string row;
            while ((row = reader.ReadLine()) != null)
            {
                // Encoded samples plus the bounded finding, rate, timestamp, and remaining fields.
                const int maxRowLength = 4*((CareStrip.LeadCount*CareStrip.SamplesPerLead+2)/3)+340;
                if (row.Length > maxRowLength || row.Length == 0) return;
                // The final field is the original translation key and may contain commas.
                var fields = row.Split(new[]{','},fieldCount);
                if (fields.Length != fieldCount || !ReadInt(fields[0],out int kind) || kind < 1 || kind > (int)CareStripKind.BeforeShock ||
                    !ReadInt(fields[1],out int ordinal) || ordinal <= 0 || ordinal >= _nextOrdinal ||
                    !ReadNumber(fields[2],out double time) || Double.IsNaN(time) || time < 0 || time > _records[_records.Count-1].Time ||
                    !ReadInt(fields[3],out int number) || number < 1 || number > 2) return;
                var source = (CareStripKind)kind;
                var evidence = _records.Find(record=>record.Ordinal == ordinal);
                // A bounded timeline can omit an earlier marker. Retained markers must agree with the recording.
                if (evidence.Ordinal > 0 && (evidence.Time != time || !MatchesStrip(evidence,source,number))) return;
                var samples = CareStrip.ReadStoredSamples(source,fields[4],hasSampleRate);
                if (!CareStrip.ContainsSignal(samples)) return;
                int heartRate = -1, headerIndex = hasSampleRate ? 6 : 5;
                string finding = hasHeader ? fields[headerIndex+1] : "";
                if (hasHeader && ((fields[headerIndex] != "-1" && !ReadInt(fields[headerIndex],out heartRate)) || heartRate > 1000 ||
                    finding.Length > 256 || finding.IndexOfAny(new[]{'\r','<','>'}) >= 0)) return;
                var strip = new CareStrip(source,ordinal,number,time,samples.Length,fields[4],finding,heartRate);
                if (hasSampleRate && (!ReadInt(fields[5],out int sampleRate) || sampleRate != strip.SampleRate)) return;
                restored.Add(strip);
            }
            _strips.AddRange(restored);
        }

        internal void RestoreLegacyStrip(string paper,int timestamp)
        {
            if (_strips.Count != 0 || timestamp < 0 || _records.Count > 0 && timestamp > _records[_records.Count-1].Time ||
                String.IsNullOrEmpty(paper)) return;
            var samples = CareStrip.ReadStoredSamples(CareStripKind.Legacy,paper,allowCalibrated:true);
            if (CareStrip.ContainsSignal(samples))
                _strips.Add(new CareStrip(CareStripKind.Legacy,0,1,timestamp,samples.Length,paper));
        }

        private static bool MatchesStrip(CareRecord evidence,CareStripKind source,int number) => source switch
        {
            CareStripKind.ReferringClinic => evidence.Kind == CareRecordKind.ReferringChart && number <= evidence.Value,
            CareStripKind.BeforeShock => evidence.Kind == CareRecordKind.ShockDelivery && number == 1,
            _ => evidence.Kind == CareRecordKind.RhythmStrip && evidence.Value == (int)source && number == 1
        };
    }

    public sealed partial class ClinicSession
    {
        internal bool RecordMonitorStrip() => RecordMonitorStrip(FillPrintRhythm());

        internal bool RecordMonitorStrip(double[] samples)
        {
            if (samples?.Length != CareStrip.PrintRhythmSamples && samples?.Length != CareStrip.RhythmSamples) return false;
            bool previous = false;
            foreach (double sample in samples)
            {
                bool finite = !Double.IsNaN(sample) && !Double.IsInfinity(sample);
                if (previous && finite) return RecordDiagnosticStrip(CareStripKind.Monitor,samples);
                previous = finite;
            }
            return false;
        }

        private bool RecordDiagnosticStrip(CareStripKind kind,double[] samples)
        {
            if (!CareStrip.ContainsSignal(samples)) return false;
            int ordinal = CareJournal.Add(CareRecordKind.RhythmStrip,_time,BodyPart.Chest,value:(int)kind);
            if (ordinal == 0) return false;
            var rate = _view.HeartRate;
            CareJournal.SaveStrip(kind,ordinal,_time,samples,finding:kind == CareStripKind.TwelveLead ? PrintFinding : "",
                heartRate:rate.Validity == MeasurementValidity.Reliable && rate.Value >= 0 && rate.Value <= 1000 ? (int)Math.Round(rate.Value) : -1);
            return true;
        }

        private int RecordShockEvidence(int energy,bool synchronized)
        {
            int ordinal = CareJournal.Add(CareRecordKind.ShockDelivery,_time,BodyPart.Chest,value:energy,
                secondaryValue:synchronized ? 1 : double.NaN);
            if (!MonitorReadable || ordinal <= 0) return ordinal;
            CareJournal.SaveStrip(CareStripKind.BeforeShock,ordinal,_time,FillPrintRhythm());
            return ordinal;
        }
    }
}
