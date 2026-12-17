using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum ChartFilingKind { Ecg, Observation, Exam, History, Exposure, Diagnosis, Laboratory, Imaging, Treatment, Handover, BedsideTest }

    // Presentation receipts are transient. Deserializing a chart never increments them.
    internal sealed class ChartFilings
    {
        internal const int KindCount = (int)ChartFilingKind.BedsideTest + 1;
        private readonly int[] _counts = new int[KindCount];
        internal void Add(ChartFilingKind kind) => _counts[(int)kind]++;

        internal void Read(int[] seen,Action<ChartFilingKind,int> notify)
        {
            for (int i=0; i<_counts.Length; i++)
            {
                int change = _counts[i]-seen[i];
                seen[i] = _counts[i];
                if (change > 0) notify?.Invoke((ChartFilingKind)i,change);
            }
        }
    }

    internal enum CareRecordKind
    {
        Admission, BodyExam, PulseCheck, CuffReading, ShockDelivery, Disposition,
        ManualCompressions, PoweredCompressions, Ventilation, CrewRequest, CrewArrival,
        Pressure, DebrisRemoval, Dressing, TissueCustody, CompoundDose, BridgePressure, BufferPressure,
        CoreCapture, CoreSeal, FingerConsent, FingerSeated, DigitFlow,
        ReferringChart, RecurrentEcg, SupportedPressureTradeoff, WorkOrderComparison, WorkOrderReport,
        MonitorNotice, RidePlanCanceled, RidePressureTradeoff,
        DefibBlocked, SyncRequested, SyncInterrupted, MedicineDose, ProcedureInterrupted, ShockComplication,
        PulseReviewWindow, RhythmStrip = 80, PatrolWitness = 81, ExposureBadge = 82, AudibleAlarm = 83,
        ProcedureCompleted = 84, WorkingDiagnosis = 85, ShockNoConversion = 86, BagMaskSupport = 87, Rest = 88,
        RedTagFluidTradeoff = 89, UnsafeCare = 90, PulmonaryCare = 91, EcmoSupport = 92, CardiovascularCare = 93,
        TemperatureReading = 94, ThermalCare = 95
    }

    internal readonly struct CareRecord
    {
        internal readonly int Ordinal;
        internal readonly CareRecordKind Kind;
        internal readonly double Time;
        internal readonly BodyPart Site;
        internal readonly MeasurementValidity Validity;
        internal readonly double Value, SecondaryValue;
        internal readonly string Diagnosis;
        private readonly int _linkedOrdinal;
        // A primary pack the crew took the patient without is filed at handover with no access site.
        // A primary pack blocked by missing stock always names the forearm it was tried at.
        internal bool HandedOverWithoutDose => Kind == CareRecordKind.MedicineDose && Site == BodyPart.None &&
            SecondaryValue == (int)DoseResult.Unavailable && (CareMedicine)(int)Value is CareMedicine.BroadGuard or
            CareMedicine.GlucoRescue or CareMedicine.ClearFlow or CareMedicine.PulseLift;
        internal double Duration => Kind == CareRecordKind.ManualCompressions || Kind == CareRecordKind.PoweredCompressions ||
            Kind == CareRecordKind.Ventilation || Kind == CareRecordKind.BagMaskSupport || Kind == CareRecordKind.Pressure ||
            Kind == CareRecordKind.PulseReviewWindow || Kind == CareRecordKind.CrewArrival && SecondaryValue > 0 ? SecondaryValue : 0;
        internal int EvidenceOrdinal => Kind switch
        {
            CareRecordKind.BridgePressure or CareRecordKind.BufferPressure or CareRecordKind.RidePressureTradeoff or
                CareRecordKind.SyncInterrupted => (int)SecondaryValue,
            CareRecordKind.ShockComplication or CareRecordKind.ShockNoConversion or CareRecordKind.PulseReviewWindow => (int)Value,
            CareRecordKind.RedTagFluidTradeoff => _linkedOrdinal,
            _ => 0
        };

        internal CareRecord(int ordinal, CareRecordKind kind, double time, BodyPart site,
            MeasurementValidity validity, double value, double secondaryValue, string diagnosis = null, int linkedOrdinal = 0)
        {
            Ordinal = ordinal;
            Kind = kind;
            Time = time;
            Site = site;
            Validity = validity;
            Value = value;
            SecondaryValue = secondaryValue;
            Diagnosis = diagnosis;
            _linkedOrdinal = linkedOrdinal;
        }
    }

    internal sealed partial class ClinicCareJournal
    {
        internal const int RecordLimit = 256;
        private readonly List<CareRecord> _records = new List<CareRecord>();
        private const int ExamLimit = 8;
        private readonly Dictionary<int,BodyExamSnapshot> _exams = new Dictionary<int,BodyExamSnapshot>();
        private int _nextOrdinal;

        internal IReadOnlyList<CareRecord> Records { get; }
        internal ChartFilings Filings { get; } = new ChartFilings();
        internal string Title { get; private set; } = "";
        internal VisitDisposition Disposition { get; private set; }
        internal bool EarlierDetailOmitted { get; private set; }
        internal bool IsLegacySummary { get; private set; }
        internal int LegacyDay { get; private set; }
        internal CareRecord? LegacyPressure { get; private set; }
        internal string SignedWardUpdate { get; private set; }
        internal string ArchiveReceiptKey { get; set; }

        internal ClinicCareJournal()
        {
            Records = _records.AsReadOnly();
            Strips = _strips.AsReadOnly();
            SymptomIntervals = _symptomIntervals.AsReadOnly();
        }

        internal void Name(string title) { if (_records.Count == 0) Title = title; }

        internal static ClinicCareJournal CreateLegacy(int day,string title,VisitDisposition disposition,CareRecord? pressure) =>
            new ClinicCareJournal { IsLegacySummary=true, LegacyDay=day, Title=title, Disposition=disposition, LegacyPressure=pressure };

        internal void RecordExam(BodyExamSnapshot exam)
        {
            int ordinal = Add(CareRecordKind.BodyExam,exam.Time);
            if (ordinal <= 0) return;
            if (_exams.Count == ExamLimit)
            {
                int oldest = Int32.MaxValue;
                foreach (int stored in _exams.Keys) oldest = Math.Min(oldest,stored);
                _exams.Remove(oldest);
            }
            _exams.Add(ordinal,exam);
        }

        internal BodyExamSnapshot ExamAt(int ordinal) => _exams.TryGetValue(ordinal,out var exam) ? exam : null;

        internal string EncodeExams()
        {
            if (Disposition == VisitDisposition.Unknown || _exams.Count == 0) return "";
            var text = new StringBuilder("1\n");
            foreach (var marker in _records)
                if (ExamAt(marker.Ordinal) is BodyExamSnapshot exam)
                    text.Append(marker.Ordinal.ToString(CultureInfo.InvariantCulture)).Append(',')
                        .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(exam.Encode()))).Append('\n');
            return text.ToString();
        }

        internal void RestoreExams(string text)
        {
            if (Disposition == VisitDisposition.Unknown || _exams.Count != 0 || String.IsNullOrEmpty(text) ||
                text.Length > ExamLimit * 22000) return;
            var lines = text.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2 || lines.Length > ExamLimit+1 || lines[0] != "1") return;
            var restored = new Dictionary<int,BodyExamSnapshot>();
            for (int i=1; i<lines.Length; i++)
            {
                int comma = lines[i].IndexOf(',');
                if (comma <= 0 || !ReadInt(lines[i].Substring(0,comma),out int ordinal) || restored.ContainsKey(ordinal)) return;
                var marker = _records.Find(record => record.Ordinal == ordinal && record.Kind == CareRecordKind.BodyExam);
                if (marker.Ordinal <= 0) return;
                BodyExamSnapshot exam;
                try { exam = BodyExamSnapshot.Decode(Encoding.UTF8.GetString(Convert.FromBase64String(lines[i].Substring(comma+1)))); }
                catch (FormatException) { return; }
                if (exam == null || exam.Time != marker.Time) return;
                restored.Add(ordinal,exam);
            }
            foreach (var entry in restored) _exams.Add(entry.Key,entry.Value);
        }

        internal void AttachSignedWardUpdate(string line)
        {
            if (Disposition == VisitDisposition.Transfer || Disposition == VisitDisposition.CrewTakeover)
                SignedWardUpdate = line;
        }

        internal void RecordRedTagTradeoff(double time,BodyPart site,double pressureRise,double oxygenFall,int doseOrdinal)
        {
            // The evidence may have aged out of a very busy chart before this recheck.
            if (HasPriorClearFlowDose(doseOrdinal,time))
                Add(CareRecordKind.RedTagFluidTradeoff,time,site,MeasurementValidity.Reliable,
                    pressureRise,oxygenFall,linkedOrdinal:doseOrdinal);
        }

        private bool HasPriorClearFlowDose(int ordinal,double time) =>
            _records.Exists(record => record.Ordinal == ordinal && record.Time < time &&
                record.Kind == CareRecordKind.MedicineDose && record.Value == (int)CareMedicine.ClearFlow &&
                record.SecondaryValue == (int)DoseResult.Responded);

        internal int Add(CareRecordKind kind, double time, BodyPart site = BodyPart.None,
            MeasurementValidity validity = MeasurementValidity.NotMeasured, double value = double.NaN,
            double secondaryValue = double.NaN, string diagnosis = null, int linkedOrdinal = 0)
        {
            if (IsLegacySummary || Disposition != VisitDisposition.Unknown) return 0;
            var incoming = new CareRecord(++_nextOrdinal,kind,time,site,validity,value,secondaryValue,diagnosis,linkedOrdinal);
            if (_records.Count == RecordLimit) EvictEarlierDetail(incoming.EvidenceOrdinal);
            _records.Add(incoming);
            if (FilingFor(incoming) is ChartFilingKind filing) Filings.Add(filing);
            return _nextOrdinal;
        }

        // Only a completed chart entry gets a receipt. Waveform samples, alarms, blocked
        // inputs and automatically inferred consequences stay on the clinical timeline.
        private static ChartFilingKind? FilingFor(CareRecord record) => record.Kind switch
        {
            CareRecordKind.BodyExam => ChartFilingKind.Exam,
            CareRecordKind.PulseCheck or CareRecordKind.CuffReading when record.Validity == MeasurementValidity.Reliable =>
                ChartFilingKind.Observation,
            CareRecordKind.DigitFlow or CareRecordKind.WorkOrderComparison or CareRecordKind.TemperatureReading =>
                ChartFilingKind.Observation,
            CareRecordKind.FingerConsent or CareRecordKind.PatrolWitness => ChartFilingKind.History,
            CareRecordKind.ExposureBadge when record.Value != (int)ExposureBadgeHandoff.Unread => ChartFilingKind.Exposure,
            CareRecordKind.WorkingDiagnosis => ChartFilingKind.Diagnosis,
            CareRecordKind.MedicineDose when record.SecondaryValue != (int)DoseResult.Unavailable => ChartFilingKind.Treatment,
            CareRecordKind.ProcedureCompleted when record.Value == (int)PartTreatment.CollectChemistrySample => null,
            CareRecordKind.CompoundDose or CareRecordKind.Dressing or CareRecordKind.ProcedureCompleted or
                CareRecordKind.ShockDelivery or CareRecordKind.CoreCapture or CareRecordKind.CoreSeal or
                CareRecordKind.FingerSeated or CareRecordKind.DebrisRemoval or CareRecordKind.Pressure or
                CareRecordKind.ManualCompressions or CareRecordKind.PoweredCompressions or CareRecordKind.Ventilation or
            CareRecordKind.BagMaskSupport or CareRecordKind.Rest or CareRecordKind.ThermalCare => ChartFilingKind.Treatment,
            CareRecordKind.WorkOrderReport => ChartFilingKind.Handover,
            CareRecordKind.Disposition when record.Value != (int)VisitDisposition.Death => ChartFilingKind.Handover,
            _ => null
        };

        private void EvictEarlierDetail(int incomingEvidence)
        {
            var protectedEvidence = new HashSet<int> { incomingEvidence };
            foreach (var record in _records)
                if (record.EvidenceOrdinal > 0) protectedEvidence.Add(record.EvidenceOrdinal);

            // Prefer disposable observations and failed inputs. Keep the evidence for retained review links.
            int index = _records.FindIndex(1,record => !protectedEvidence.Contains(record.Ordinal) && record.Kind is
                CareRecordKind.PulseCheck or CareRecordKind.CuffReading or CareRecordKind.BodyExam or CareRecordKind.DefibBlocked);
            if (index < 0) index = _records.FindIndex(1,record => !protectedEvidence.Contains(record.Ordinal));
            _records.RemoveAt(index < 0 ? 1 : index);
            EarlierDetailOmitted = true;
        }

        internal void Finish(VisitDisposition disposition,double time)
        {
            if (IsLegacySummary || disposition == VisitDisposition.Unknown || Disposition != VisitDisposition.Unknown) return;
            FinishSymptoms(time);
            Add(CareRecordKind.Disposition,time,value:(int)disposition);
            Disposition = disposition;
        }

        internal string Encode()
        {
            if (IsLegacySummary || Disposition == VisitDisposition.Unknown) return "";
            var text = new StringBuilder(EarlierDetailOmitted ? "1,1" : "1,0");
            if (Title == CriticalCatalog.ChaseTitle) text.Append(",chase");
            else if (Title == CriticalCatalog.SpareStampTitle) text.Append(",spare-stamp");
            else if (Title == CriticalCatalog.ServiceStepsBootTitle) text.Append(",service-steps");
            else if (Title == CriticalCatalog.GloveLeftBehindTitle) text.Append(",glove");
            else if (Title == CriticalCatalog.SecondWorkOrderTitle) text.Append(",work-order");
            else if (Title == CriticalCatalog.RevolutionCompanionTitle) text.Append(",revolution-companion");
            else if (Title == CriticalCatalog.RedTagTitle) text.Append(",red-tag");
            else if (Title == CriticalCatalog.OneNameMissingTitle) text.Append(",missing-name");
            else if (Title == CriticalCatalog.OneRideApprovedTitle) text.Append(",one-ride");
            else if (Title == CriticalCatalog.LaundryQueueTitle) text.Append(",laundry");
            else if (Title == CriticalCatalog.PatrolTitle) text.Append(",patrol");
            text.Append('\n');
            foreach (var record in _records)
            {
                text.AppendFormat(CultureInfo.InvariantCulture,"{0},{1},{2:R},{3},{4},{5:R},{6:R}",
                    record.Ordinal,(int)record.Kind,record.Time,(int)record.Site,(int)record.Validity,record.Value,record.SecondaryValue);
                if (record.Kind is CareRecordKind.WorkingDiagnosis or CareRecordKind.UnsafeCare or CareRecordKind.CardiovascularCare)
                    text.Append(',').Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(record.Diagnosis)));
                else if (record.Kind == CareRecordKind.RedTagFluidTradeoff)
                    text.Append(',').Append(record.EvidenceOrdinal.ToString(CultureInfo.InvariantCulture));
                text.Append('\n');
            }
            return text.ToString();
        }

        internal static ClinicCareJournal Decode(string text)
        {
            if (String.IsNullOrEmpty(text) || text.Length > RecordLimit * 256) return null;
            var lines = text.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2 || lines.Length > RecordLimit+1) return null;
            var header = lines[0].Split(',');
            if (header.Length < 2 || header.Length > 3 || header[0] != "1" || header[1] != "0" && header[1] != "1") return null;
            string title = header.Length < 3 ? "" : header[2] switch
            {
                "chase" => CriticalCatalog.ChaseTitle,
                "spare-stamp" => CriticalCatalog.SpareStampTitle,
                "service-steps" => CriticalCatalog.ServiceStepsBootTitle,
                "glove" => CriticalCatalog.GloveLeftBehindTitle,
                "work-order" => CriticalCatalog.SecondWorkOrderTitle,
                "revolution-companion" => CriticalCatalog.RevolutionCompanionTitle,
                "red-tag" => CriticalCatalog.RedTagTitle,
                "missing-name" => CriticalCatalog.OneNameMissingTitle,
                "one-ride" => CriticalCatalog.OneRideApprovedTitle,
                "laundry" => CriticalCatalog.LaundryQueueTitle,
                "patrol" => CriticalCatalog.PatrolTitle,
                _ => null
            };
            if (title == null) return null;
            var journal = new ClinicCareJournal { EarlierDetailOmitted = header[1] == "1",
                Title = title };
            double lastTime = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                var fields = lines[i].Split(',');
                if (fields.Length < 7 || fields.Length > 8 || !ReadInt(fields[0],out int ordinal) || ordinal <= journal._nextOrdinal ||
                    !ReadInt(fields[1],out int kind) || !Enum.IsDefined(typeof(CareRecordKind),kind) ||
                    !ReadNumber(fields[2],out double time) || Double.IsNaN(time) || time < lastTime ||
                    !ReadInt(fields[3],out int site) || !Enum.IsDefined(typeof(BodyPart),site) ||
                    !ReadInt(fields[4],out int validity) || !Enum.IsDefined(typeof(MeasurementValidity),validity) ||
                    !ReadNumber(fields[5],out double value) || !ReadNumber(fields[6],out double secondaryValue)) return null;
                var type = (CareRecordKind)kind;
                string diagnosis = null;
                int linkedOrdinal = 0;
                if (type is CareRecordKind.WorkingDiagnosis or CareRecordKind.UnsafeCare or CareRecordKind.CardiovascularCare)
                {
                    if (fields.Length != 8 || type == CareRecordKind.WorkingDiagnosis && site != (int)BodyPart.None) return null;
                    diagnosis = DecodeRecordText(fields[7]);
                    if (diagnosis == null) return null;
                }
                else if (type == CareRecordKind.RedTagFluidTradeoff)
                {
                    if (title != CriticalCatalog.RedTagTitle || fields.Length != 8 ||
                        (BodyPart)site is not (BodyPart.LeftUpperArm or BodyPart.RightUpperArm) ||
                        validity != (int)MeasurementValidity.Reliable ||
                        !(value >= ClinicSession.RedTagMinimumPressureRise && value == (int)value) ||
                        !(secondaryValue >= ClinicSession.RedTagMinimumOxygenFall && secondaryValue <= 100 &&
                            secondaryValue == (int)secondaryValue) ||
                        !ReadInt(fields[7],out linkedOrdinal) || !journal.HasPriorClearFlowDose(linkedOrdinal,time)) return null;
                }
                else if (fields.Length != 7 || type == CareRecordKind.ProcedureCompleted && site == (int)BodyPart.None)
                    return null;
                if (!ValidDecision(type,ordinal,value,secondaryValue)) return null;
                if (type == CareRecordKind.TemperatureReading &&
                    (validity != (int)MeasurementValidity.Reliable || !(value > 0 && value < 100))) return null;
                if (type == CareRecordKind.ThermalCare && value != 0 && value != 1) return null;
                if (type == CareRecordKind.RhythmStrip && value != (int)CareStripKind.Monitor && value != (int)CareStripKind.TwelveLead) return null;
                if (type == CareRecordKind.BagMaskSupport &&
                    (site != (int)BodyPart.Head || !(secondaryValue > 0) || secondaryValue > time)) return null;
                if (type == CareRecordKind.CrewArrival && !Double.IsNaN(secondaryValue) &&
                    (!(secondaryValue > 0) || secondaryValue > time)) return null;
                if ((type == CareRecordKind.MonitorNotice || type == CareRecordKind.AudibleAlarm) &&
                    !ClinicSession.IsArchivedMonitorNotice(value,secondaryValue)) return null;
                if (type == CareRecordKind.WorkOrderReport && value != 1 && value != 2) return null;
                if (type == CareRecordKind.ExposureBadge && value != (int)ExposureBadgeHandoff.Unread &&
                    value != (int)ExposureBadgeHandoff.AlarmRecord && value != (int)ExposureBadgeHandoff.Cracked) return null;
                if (type == CareRecordKind.WorkOrderComparison &&
                    (Double.IsNaN(value) || Double.IsNaN(secondaryValue) || value <= 0 || secondaryValue < 0 || secondaryValue > 100)) return null;
                if (type == CareRecordKind.TissueCustody && (!ReadInt(fields[5],out int custody) ||
                    !Enum.IsDefined(typeof(SegmentCustody),custody))) return null;
                if (type == CareRecordKind.CompoundDose && ((value != 0 && value != 1 && value != 2) || (secondaryValue != 0 && secondaryValue != 1)))
                    return null;
                if ((type == CareRecordKind.BridgePressure || type == CareRecordKind.BufferPressure || type == CareRecordKind.RidePressureTradeoff) &&
                    (Double.IsNaN(value) || !ReadInt(fields[6],out int cause) || cause <= 0 || cause >= ordinal)) return null;
                if (type == CareRecordKind.Disposition)
                {
                    if (i != lines.Length-1 || !ReadInt(fields[5],out int result) || result == 0 ||
                        !Enum.IsDefined(typeof(VisitDisposition),result)) return null;
                    journal.Disposition = (VisitDisposition)result;
                }
                journal._records.Add(new CareRecord(ordinal,type,time,(BodyPart)site,(MeasurementValidity)validity,value,
                    secondaryValue,diagnosis,linkedOrdinal));
                journal._nextOrdinal = ordinal;
                lastTime = time;
            }
            return journal.Disposition == VisitDisposition.Unknown ? null : journal;
        }

        private static string DecodeRecordText(string encoded)
        {
            if (encoded.Length > 192) return null;
            try
            {
                string name = new UTF8Encoding(false,true).GetString(Convert.FromBase64String(encoded));
                if (String.IsNullOrWhiteSpace(name) || name.Length > 96) return null;
                foreach (char character in name)
                    if (Char.IsControl(character)) return null;
                return name;
            }
            catch (FormatException) { return null; }
            catch (DecoderFallbackException) { return null; }
        }

        private static bool ReadInt(string value,out int parsed) =>
            Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out parsed);

        private static bool ReadNumber(string value,out double parsed) =>
            Double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out parsed) && !Double.IsInfinity(parsed);
    }

    public sealed partial class ClinicSession
    {
        internal ClinicCareJournal CareJournal { get; } = new ClinicCareJournal();
        public VisitDisposition Disposition => CareJournal.Disposition;

        private void RecordHistory(ref bool recorded)
        {
            if (!recorded) CareJournal.Filings.Add(ChartFilingKind.History);
            recorded = true;
        }
        private double _careCompressionStart = -1, _careVentilationStart = -1, _careBagMaskStart = -1;
        private bool _careCompressionPowered;
        private bool _crewArrivalRecorded;
        private Action<int> _saveUnsafeCare;
        internal int UnsafeCareCount { get; private set; }

        internal void BindUnsafeCare(int priorCount, Action<int> save)
        {
            UnsafeCareCount = Math.Max(0, priorCount);
            _saveUnsafeCare = save;
        }

        internal void RecordUnsafeCare(string reason, BodyPart site = BodyPart.None)
        {
            if (Manikin || IsTerminal) return;
            CareJournal.Add(CareRecordKind.UnsafeCare, _time, site, diagnosis:reason);
            UnsafeCareCount++;
            _saveUnsafeCare?.Invoke(UnsafeCareCount);
        }

        private void RecordMedbayBooking(ref double requestedAt)
        {
            if (requestedAt >= 0) return;
            requestedAt = _time;
            CareJournal.Add(CareRecordKind.CrewRequest,_time);
        }

        private void RecordCrewArrival(double requestedAt) =>
            CareJournal.Add(CareRecordKind.CrewArrival,_time,secondaryValue:_time-requestedAt);

        private void TrackCrewArrival()
        {
            if (_crewArrivalRecorded || IsTerminal || OneRideVisit) return;
            double requestedAt;
            if (CrewBooked && CriticalCrewSeconds == 0) requestedAt = _criticalCrew;
            else if (TransferBooked && TransferSeconds == 0) requestedAt = _medbayCalledAt;
            else if (SilvaCrewReady) requestedAt = _silvaCrewArrival - CrewWait;
            else return;
            _crewArrivalRecorded = true;
            RecordCrewArrival(requestedAt);
        }

        private void TrackCareIntervals()
        {
            bool compression = MechanicalCpr;
            if (_careCompressionStart >= 0 && (!compression || _careCompressionPowered != _view.PoweredCprActive))
                CloseCareCompression();
            if (compression && _careCompressionStart < 0)
            {
                _careCompressionStart = _time;
                _careCompressionPowered = _view.PoweredCprActive;
            }
            if (_ventRunning && _careVentilationStart < 0) _careVentilationStart = _time;
            if (!_ventRunning) CloseCareVentilation();
        }

        private void TrackBagMaskSupport()
        {
            if (!BagMaskDelivering) CloseBagMaskSupport();
            else if (_careBagMaskStart < 0) _careBagMaskStart = _time;
        }

        private void CloseCareCompression()
        {
            if (_careCompressionStart < 0) return;
            CareJournal.Add(_careCompressionPowered ? CareRecordKind.PoweredCompressions : CareRecordKind.ManualCompressions,
                _time,BodyPart.Chest,secondaryValue:_time-_careCompressionStart);
            _careCompressionStart = -1;
        }

        private void CloseCareVentilation()
        {
            if (_careVentilationStart < 0) return;
            CareJournal.Add(CareRecordKind.Ventilation,_time,BodyPart.Head,secondaryValue:_time-_careVentilationStart);
            _careVentilationStart = -1;
        }

        private void CloseBagMaskSupport()
        {
            if (_careBagMaskStart < 0) return;
            if (_time > _careBagMaskStart)
                CareJournal.Add(CareRecordKind.BagMaskSupport,_time,BodyPart.Head,secondaryValue:_time-_careBagMaskStart);
            _careBagMaskStart = -1;
        }

        private void EndPendingCuffCycle()
        {
            if (_cuffWork <= 0) return;
            _cuffWork = 0;
            _view.CuffLastAttemptSucceeded = _view.Systolic.Validity == MeasurementValidity.Reliable;
            if (!_hasSuccessfulCuff)
            {
                _view.Systolic.Set(double.NaN, MeasurementValidity.NotMeasured, _time);
                _view.Diastolic.Set(double.NaN, MeasurementValidity.NotMeasured, _time);
                _view.CuffStatus = "Not measured";
            }
            else _view.CuffStatus = _view.CuffLastAttemptSucceeded ?
                "Measurement complete" : "Could not measure - previous result shown";
            Emit(ClinicEventKind.CuffInterrupted,"");
        }

        private void CommitDisposition(VisitDisposition disposition)
        {
            ClosePulseReviewWindow();
            EndPendingCuffCycle();
            InterruptSync(CareBlocker.CaseEnded);
            RecordProcedureInterruption(CareBlocker.CaseEnded);
            _commitToolsetCleanup = null;
            CloseWoundPressure();
            CloseCareCompression();
            CloseCareVentilation();
            CloseBagMaskSupport();
            if (disposition == VisitDisposition.Transfer || disposition == VisitDisposition.CrewTakeover)
            {
                // Medical transfer may set the terminal stage before filing. The circuit mode records
                // which support physically went to the crew, including that final transition.
                if (_ecmoMode!=EcmoMode.Clamped) CareJournal.Add(CareRecordKind.EcmoSupport,_time,
                    value:(int)(_ecmoMode==EcmoMode.VenoArterial ? EcmoEvent.CrewVa : EcmoEvent.CrewVv));
                HandOverTissueCassette();
                AssessmentOnlyHandover = TreatmentUnavailableAtHandover();
            }
            CareJournal.Finish(disposition,_time);
        }
    }
}
