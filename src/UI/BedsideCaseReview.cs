using System;
using System.Collections.Generic;
using System.Globalization;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private const float ReviewTimelineStart = 268, ReviewTimelineWidth = 936;
        private const int ReviewLaneTop = 149, ReviewLaneStep = 46, ReviewLaneMarkTop = ReviewLaneTop + 6;
        private const int ReviewSymptomsTop = 337, ReviewSymptomRowTop = 366, ReviewSymptomRowHeight = 37;
        private const int ReviewSymptomRowsPerPage = 2, ReviewSymptomsPerPage = 8;
        private const int ReviewDetailTop = 452;
        private const int ReviewEventsPerPage = 8;
        private static readonly string[] ReviewLaneLabels = { "Patient findings", "Treatments", "Equipment and crew", "Disposition" };
        private static readonly Color ReviewSymptomInk = PaperColor(114,62,54);
        private static readonly Color ReviewCorrectionInk = PaperColor(47,84,60);
        private ClinicCareJournal _reviewJournal;
        private ClinicCareJournal[] _recentReports;
        private int _reviewEvent;
        private bool _allReviewEvents;
        private BodyExamSnapshot _reviewExam;
        private bool _reviewWardUpdate;
        private ClinicCareArchive.PostedInvoice _archivedInvoice;
        private bool _reviewInvoice;
        private List<int> _reviewGroup;
        private int _reviewGroupLane, _reviewGroupPage;
        private readonly List<string> _reviewDetailPages = new List<string>();
        private string _reviewDetailText;
        private GUIStyle _reviewDetailStyle;
        private int _reviewDetailPage;
        private readonly List<CaseSymptomInterval> _reviewSymptoms = new List<CaseSymptomInterval>();
        private readonly List<List<CaseSymptomInterval>> _reviewSymptomRows = new List<List<CaseSymptomInterval>>();
        private int _reviewSymptomRowPage, _reviewSymptomDetailPage;
        private bool _reviewSymptomDetails;

        private bool CareReviewOpen => _reviewJournal != null || _recentReports != null;

        private void CloseCareReview()
        {
            if (_reviewGroup != null) _reviewGroup = null;
            else if (_reviewSymptomDetails) _reviewSymptomDetails = false;
            else if (_reviewLead >= 0) _reviewLead = -1;
            else if (_reviewStripIndex >= 0)
            {
                _reviewStripIndex = -1;
                ResetReviewStripDetail();
                if (_stripFromPatientFile) _reviewJournal = null;
                _stripFromPatientFile = false;
            }
            else if (_reviewExam != null) _reviewExam = null;
            else if (_reviewWardUpdate) _reviewWardUpdate = false;
            else if (_reviewInvoice) _reviewInvoice = false;
            else if (_reviewJournal != null) { _reviewJournal = null; _archivedInvoice = null; }
            else _recentReports = null;
        }

        private void OpenCareReview(ClinicCareJournal journal)
        {
            _reviewJournal = journal;
            _reviewEvent = journal.Records.Count-1;
            for (int index = _reviewEvent; index >= 0; index--)
            {
                if (journal.Records[index].Kind != CareRecordKind.Disposition) continue;
                _reviewEvent = index;
                break;
            }
            _reviewStripIndex = -1;
            ResetReviewStripDetail();
            _stripFromPatientFile = false;
            _allReviewEvents = false;
            _reviewExam = null;
            _reviewWardUpdate = false;
            _archivedInvoice = ClinicCareArchive.ReadInvoice(journal);
            _reviewInvoice = false;
            _reviewGroup = null;
            _reviewSymptomDetails = false;
            _reviewSymptomRowPage = _reviewSymptomDetailPage = 0;
            _reviewSymptoms.Clear();
            _reviewSymptoms.AddRange(journal.SymptomIntervals);
            _reviewSymptoms.Sort((first, second) => first.Start != second.Start ?
                first.Start.CompareTo(second.Start) : first.End.CompareTo(second.End));
            _reviewSymptomRows.Clear();
            foreach (var interval in _reviewSymptoms)
            {
                var row = _reviewSymptomRows.Find(candidate => candidate[0].Kind == interval.Kind);
                if (row == null)
                {
                    row = new List<CaseSymptomInterval>();
                    _reviewSymptomRows.Add(row);
                }
                row.Add(interval);
            }
            _reviewSymptomRows.Sort((first, second) =>
            {
                int rhythm = second[0].IsRhythm.CompareTo(first[0].IsRhythm);
                if (rhythm != 0) return rhythm;
                int start = first[0].Start.CompareTo(second[0].Start);
                return start != 0 ? start : first[0].Kind.CompareTo(second[0].Kind);
            });
        }

        private void OpenRecentReports() => _recentReports = ClinicCareArchive.ReadRecent();

        private static string CaseTime(double seconds)
        {
            int time = (int)Math.Min(Int32.MaxValue,seconds);
            return (time/60).ToString("00") + ":" + (time%60).ToString("00");
        }

        private static int ReviewLane(CareRecordKind kind)
        {
            switch (kind)
            {
                case CareRecordKind.Admission:
                case CareRecordKind.BodyExam:
                case CareRecordKind.WorkingDiagnosis:
                case CareRecordKind.PulseCheck:
                case CareRecordKind.ReferringChart:
                case CareRecordKind.PatrolWitness:
                case CareRecordKind.ExposureBadge:
                case CareRecordKind.RhythmStrip:
                case CareRecordKind.RecurrentEcg:
                case CareRecordKind.BridgePressure:
                case CareRecordKind.BufferPressure:
                case CareRecordKind.RidePressureTradeoff:
                case CareRecordKind.RedTagFluidTradeoff:
                case CareRecordKind.DigitFlow:
                case CareRecordKind.WorkOrderComparison:
                case CareRecordKind.TemperatureReading:
                case CareRecordKind.CuffReading:
                case CareRecordKind.SupportedPressureTradeoff: return 0;
                case CareRecordKind.ShockDelivery:
                case CareRecordKind.ManualCompressions:
                case CareRecordKind.PoweredCompressions:
                case CareRecordKind.Pressure:
                case CareRecordKind.DebrisRemoval:
                case CareRecordKind.Dressing:
                case CareRecordKind.CoreCapture:
                case CareRecordKind.CoreSeal:
                case CareRecordKind.FingerConsent:
                case CareRecordKind.FingerSeated:
                case CareRecordKind.ProcedureInterrupted:
                case CareRecordKind.ProcedureCompleted:
                case CareRecordKind.DefibBlocked:
                case CareRecordKind.SyncRequested:
                case CareRecordKind.SyncInterrupted:
                case CareRecordKind.MedicineDose:
                case CareRecordKind.UnsafeCare:
                case CareRecordKind.CardiovascularCare:
                case CareRecordKind.ThermalCare:
                case CareRecordKind.PulmonaryCare:
                case CareRecordKind.EcmoSupport:
                case CareRecordKind.ShockComplication:
                case CareRecordKind.ShockNoConversion:
                case CareRecordKind.PulseReviewWindow:
                case CareRecordKind.CompoundDose:
                case CareRecordKind.Ventilation:
                case CareRecordKind.Rest:
                case CareRecordKind.BagMaskSupport: return 1;
                case CareRecordKind.CrewRequest:
                case CareRecordKind.RidePlanCanceled:
                case CareRecordKind.MonitorNotice:
                case CareRecordKind.AudibleAlarm:
                case CareRecordKind.WorkOrderReport:
                case CareRecordKind.TissueCustody:
                case CareRecordKind.CrewArrival: return 2;
                default: return 3;
            }
        }

        private static string DispositionCaption(VisitDisposition disposition)
        {
            switch (disposition)
            {
                case VisitDisposition.Discharged: return "Discharged from the clinic.";
                case VisitDisposition.Transfer: return "Handover complete. Medbay has the patient.";
                case VisitDisposition.CrewTakeover: return "The crew took over at the bedside.";
                case VisitDisposition.Death: return "Death recorded.";
                case VisitDisposition.ElectiveDeferred: return "Consultation record";
                case VisitDisposition.Practice: return "Practice bed";
                default: return "Timeline unavailable.";
            }
        }

        private string ReviewCaption(CareRecord record)
        {
            switch (record.Kind)
            {
                case CareRecordKind.Admission: return Texts.T("Patient admitted.");
                case CareRecordKind.BodyExam: return Texts.T("Body exam recorded.");
                case CareRecordKind.Rest: return Texts.T("Asked the patient to rest.");
                case CareRecordKind.TemperatureReading: return Format("Temp · {0:0.0} °C",record.Value);
                case CareRecordKind.ThermalCare: return Texts.T(record.Value==1 ? "Warming started." : "Cooling started.");
                case CareRecordKind.WorkingDiagnosis: return Format("Working diagnosis · {0}",Texts.T(record.Diagnosis));
                case CareRecordKind.PulseCheck: return CareSiteCaption(Texts.T(record.Value > 0 ? "Pulse felt" : "No definite pulse felt"),record.Site);
                case CareRecordKind.CuffReading: return CareSiteCaption(record.Validity == MeasurementValidity.Reliable ?
                    Format("Cuff pressure {0}/{1}",(int)record.Value,(int)record.SecondaryValue) : Texts.T("Could not measure"),record.Site);
                case CareRecordKind.ShockDelivery: return Format(record.SecondaryValue == 1 ?
                    "Synchronized shock · {0} J" : "Shock delivered · {0} J",(int)record.Value);
                case CareRecordKind.DefibBlocked:
                    return Format("{0} · blocked",Texts.T((DefibAttempt)record.Value == DefibAttempt.Charge ?
                        "Defibrillator charge" : (DefibAttempt)record.Value == DefibAttempt.Synchronized ? "SYNC delivery" : "Shock delivery"));
                case CareRecordKind.SyncRequested: return Format("SYNC requested · {0} J",(int)record.Value);
                case CareRecordKind.SyncInterrupted: return Texts.T("SYNC interrupted before delivery.");
                case CareRecordKind.ShockComplication: return Texts.T(ClinicSession.ManualShockPulseLost);
                case CareRecordKind.UnsafeCare: return CareSiteCaption(Texts.T(record.Diagnosis),record.Site);
                case CareRecordKind.CardiovascularCare: return Texts.T(record.Diagnosis);
                case CareRecordKind.PulmonaryCare: return Texts.T(ClinicSession.PulmonaryRecordText((int)record.Value));
                case CareRecordKind.EcmoSupport: return Texts.T(ClinicSession.EcmoRecordText((int)record.Value));
                case CareRecordKind.ShockNoConversion: return Texts.T(ClinicSession.ShockFailed);
                case CareRecordKind.PulseReviewWindow: return Texts.T("A wrist recheck was available.");
                case CareRecordKind.ProcedureInterrupted: return CareSiteCaption(Format("{0} · interrupted",
                    Texts.T(ReviewProcedureName((PartTreatment)record.Value))),record.Site);
                case CareRecordKind.ProcedureCompleted:
                    return CareSiteCaption(Texts.T(CompletedProcedureCaption((PartTreatment)record.Value)),record.Site);
                case CareRecordKind.MedicineDose:
                    return CareSiteCaption(Format((DoseResult)record.SecondaryValue == DoseResult.Unavailable ? "{0} · no dose given" :
                        (DoseResult)record.SecondaryValue == DoseResult.NoResponse ? "{0} · no response" : "{0} · dose given",
                        Texts.T(CareDecisions.MedicineName((CareMedicine)record.Value))),record.Site);
                case CareRecordKind.ManualCompressions: return Texts.T("Manual compressions");
                case CareRecordKind.PoweredCompressions: return Texts.T("Chest compressor running.");
                case CareRecordKind.Pressure: return Format("Pressure held · {0}",PartName(record.Site));
                case CareRecordKind.SupportedPressureTradeoff:
                    return Format("With ventilation · oxygen +{0:0}% · cuff systolic −{1:0}",record.SecondaryValue,record.Value);
                case CareRecordKind.RedTagFluidTradeoff:
                    return Format("After ClearFlow · systolic +{0:0} mmHg · SpO₂ −{1:0} points",record.Value,record.SecondaryValue);
                case CareRecordKind.DebrisRemoval: return Format("Loose chip cleared · {0}",PartName(record.Site));
                case CareRecordKind.Dressing: return record.SecondaryValue==1 ?
                    PartName(record.Site)+" · "+Texts.T("Skin graft secured.") :
                    Format("Dressing secured · {0}",PartName(record.Site));
                case CareRecordKind.CompoundDose: return Format(record.SecondaryValue > 0 ? "{0} · dose given" : "{0} · no response",
                    Texts.T(record.Value == 0 ? "Pressor Bridge" : record.Value == 1 ? "Rhythm Buffer" : "Epinephrine"));
                case CareRecordKind.BridgePressure: return Format("Pressor Bridge supported systolic pressure by {0} mmHg at recheck.",(int)record.Value);
                case CareRecordKind.BufferPressure: return Format("Rhythm Buffer reduced systolic pressure by {0} mmHg at recheck.",-(int)record.Value);
                case CareRecordKind.RidePressureTradeoff: return Texts.T("The pressure bridge added strain as the chest pressure returned.");
                case CareRecordKind.TissueCustody: return Texts.T(record.Site == BodyPart.LeftHand && record.Value == (int)SegmentCustody.SealedAtBedside ?
                    "The sealed cassette is here from the machine shop." : ClinicSession.CustodyCaption((SegmentCustody)record.Value));
                case CareRecordKind.CoreCapture: return Texts.T(ClinicSession.RodCapturedCue);
                case CareRecordKind.CoreSeal: return Texts.T(ClinicSession.RodSealedCue);
                case CareRecordKind.FingerConsent: return Texts.T("Consent recorded for the microscope cradle.");
                case CareRecordKind.FingerSeated: return Texts.T(ClinicSession.FingerSeatedCue);
                case CareRecordKind.DigitFlow: return Texts.T(record.Value == 1 ? ClinicSession.FingerFlowPresent : ClinicSession.FingerFlowPoor);
                case CareRecordKind.WorkOrderComparison: return Format("Compared SpO₂ {0}% and systolic pressure {1}",(int)record.SecondaryValue,(int)record.Value);
                case CareRecordKind.WorkOrderReport: return Texts.T(record.Value == 2 ?
                    "The employer's copy is signed." : "Only the medical findings go with the crew.");
                case CareRecordKind.Ventilation: return Texts.T("Ventilation");
                case CareRecordKind.BagMaskSupport: return Texts.T("Bag-mask support");
                case CareRecordKind.CrewRequest: return Texts.T("Crew called");
                case CareRecordKind.RidePlanCanceled: return Texts.T(record.Value > 0 ?
                    "The shuttle plan changed after new chest symptoms." : "The staffed ward replaced the shuttle booking.");
                case CareRecordKind.MonitorNotice: return Format("Monitor · {0}",Texts.T(ClinicSession.ArchivedMonitorNotice((int)record.Value)));
                case CareRecordKind.AudibleAlarm: return Format("Sound played · {0}",Texts.T(ClinicSession.ArchivedMonitorNotice((int)record.Value)));
                case CareRecordKind.CrewArrival: return Texts.T("Crew at the door");
                case CareRecordKind.ReferringChart: return Texts.T("Read the referring clinic's ECG record.");
                case CareRecordKind.PatrolWitness: return Texts.T("Partner reports normal speech just before the blackout.");
                case CareRecordKind.ExposureBadge: return Texts.T((ExposureBadgeHandoff)record.Value switch
                {
                    ExposureBadgeHandoff.Cracked => "Dose badge checked · display unreadable",
                    ExposureBadgeHandoff.AlarmRecord => "Dose badge checked · alarm recorded, dose unconfirmed",
                    _ => "Transferred without reading the badge · exposure unverified"
                });
                case CareRecordKind.RhythmStrip: return Texts.T(record.Value == (int)CareStripKind.TwelveLead ?
                    "Printed 12-lead ECG" : "ECG saved at the bedside");
                case CareRecordKind.RecurrentEcg: return Texts.T("Wide complexes returned on the live ECG.");
                default: return Texts.T(DispositionCaption((VisitDisposition)record.Value));
            }
        }

        private static string CareSiteCaption(string caption, BodyPart site) =>
            site == BodyPart.None ? caption : caption + " · " + PartName(site);

        private static double ReviewDuration(IReadOnlyList<CareRecord> records,int index)
        {
            var record = records[index];
            if (record.Kind != CareRecordKind.CrewArrival || record.Duration > 0) return record.Duration;
            // Older reports stored only the two endpoints.
            for (int i=index-1; i>=0; i--)
            {
                if (records[i].Kind == CareRecordKind.RidePlanCanceled) break;
                if (records[i].Kind == CareRecordKind.CrewRequest) return record.Time-records[i].Time;
            }
            return 0;
        }

        private static string ReviewProcedureName(PartTreatment treatment) => treatment switch
        {
            PartTreatment.Splint => "Apply splint", PartTreatment.Reduce => "Reduce joint",
            PartTreatment.MarkScar => "Mark scar outline", PartTreatment.SecureFragment => "Brace fragment",
            PartTreatment.CoverBurn => "Cover burn", PartTreatment.Graft => "Apply skin graft",
            PartTreatment.ChestDrain => "Chest drainage", PartTreatment.CollectChemistrySample => ProcedureGesture.SampleTitle,
            PartTreatment.HoldPressure => "Hold pressure", PartTreatment.ClearDebris => "Clear loose debris",
            PartTreatment.CoreCapture => ClinicSession.CaptureCaption, PartTreatment.CoreSeal => ClinicSession.CoreSealCaption,
            PartTreatment.CoreReplant => ClinicSession.CoreReplantCaption, _ => "Apply dressing"
        };

        private static string CompletedProcedureCaption(PartTreatment treatment) => treatment switch
        {
            PartTreatment.Splint => "Splint secured",
            PartTreatment.Reduce => "Joint reduced",
            PartTreatment.MarkScar => "Scar outline saved",
            PartTreatment.SurfaceRevision => "Surface revision completed",
            PartTreatment.SecureFragment => "Fragment braced",
            PartTreatment.ChestDrain => "Chest drain fitted",
            _ => "Chemistry sample collected"
        };

        private readonly struct ReviewEndpointGroup
        {
            internal readonly int First, Last;
            internal readonly float FirstX, LastX;
            internal int Count => Last - First + 1;

            internal ReviewEndpointGroup(int first, int last, float firstX, float lastX)
            { First = first; Last = last; FirstX = firstX; LastX = lastX; }

            internal Rect Target(float y)
            {
                float width = Count == 1 ? 16 : 48;
                float x = Mathf.Clamp((FirstX + LastX - width) * .5f, ReviewTimelineStart - 12,
                    ReviewTimelineStart + ReviewTimelineWidth + 12 - width);
                // Keep the true timeline marks visible above the grouped marker.
                return new Rect(x, Count == 1 ? y - 5 : y + 14, width, Count == 1 ? 31 : 24);
            }

            internal bool Overlaps(ReviewEndpointGroup next)
            {
                // A group can be wider than its member marks. Include both bounds
                // and a gap so rounded screen rectangles cannot share an edge.
                var target = Target(0);
                float right = Mathf.Max(LastX + 8, target.x + target.width);
                float left = Mathf.Min(next.FirstX - 8, next.Target(0).x);
                return right + 3 >= left;
            }
        }

        private static float ReviewTimePosition(double seconds, float extent) =>
            ReviewTimelineStart + ReviewTimelineWidth * Mathf.Clamp((float)seconds / extent,0,1);

        private static float ReviewEndpoint(CareRecord record, float extent) => ReviewTimePosition(record.Time,extent);

        private string ReviewMarker(CareRecord record) => CaseTime(record.Time) + " · " + ReviewCaption(record);

        private bool DrawReviewMarkers(IReadOnlyList<CareRecord> records, List<int>[] laneEvents, float extent)
        {
            var markers = new List<ReviewEndpointGroup>();
            for (int lane = 0; lane < laneEvents.Length; lane++)
            {
                var entries = laneEvents[lane];
                markers.Clear();
                for (int position = 0; position < entries.Count; position++)
                {
                    float end = ReviewEndpoint(records[entries[position]], extent);
                    var marker = new ReviewEndpointGroup(position, position, end, end);
                    while (markers.Count > 0 && markers[markers.Count - 1].Overlaps(marker))
                    {
                        var previous = markers[markers.Count - 1];
                        markers.RemoveAt(markers.Count - 1);
                        marker = new ReviewEndpointGroup(previous.First, marker.Last, previous.FirstX, marker.LastX);
                    }
                    markers.Add(marker);
                }

                int selected = entries.IndexOf(_reviewEvent);
                foreach (var marker in markers)
                {
                    var target = marker.Target(ReviewLaneMarkTop + lane * ReviewLaneStep);
                    if (marker.Count == 1)
                    {
                        int index = entries[marker.First];
                        if (Pressed(target,ReviewMarker(records[index]),GUIStyle.none,"",
                            cue:index == _reviewEvent ? null : BedsideAudio.PaperTouch)) _reviewEvent = index;
                        continue;
                    }
                    bool selectedGroup = marker.First <= selected && selected <= marker.Last;
                    if (!ReportButton(target,Format("{0} events",marker.Count),true,selected:selectedGroup,
                        visibleCaption:"×" + marker.Count))
                        continue;
                    _reviewGroup = entries.GetRange(marker.First, marker.Count);
                    _reviewGroupLane = lane;
                    _reviewGroupPage = selectedGroup ?
                        (selected - marker.First) / ReviewEventsPerPage : 0;
                    return true;
                }
            }
            return false;
        }

        private void DrawReviewGroup()
        {
            var records = _reviewJournal.Records;
            string first = CaseTime(records[_reviewGroup[0]].Time);
            string last = CaseTime(records[_reviewGroup[_reviewGroup.Count - 1]].Time);
            string time = first == last ? first : first + " – " + last;
            ReportLabel(new Rect(46,88,1158,39),Texts.T(ReviewLaneLabels[_reviewGroupLane]) +
                "   " + time + "   " + Format("{0} events", _reviewGroup.Count),_reportTitle);
            int offset = _reviewGroupPage * ReviewEventsPerPage;
            int count = Math.Min(ReviewEventsPerPage, _reviewGroup.Count - offset);
            for (int row = 0; row < count; row++)
            {
                int index = _reviewGroup[offset + row];
                var rect = new Rect(48,144 + row * 57,1175,48);
                if (!ReportButton(rect,ReviewMarker(records[index]),true,index == _reviewEvent,row:true)) continue;
                _reviewEvent = index;
                _reviewGroup = null;
                return;
            }
            int pages = (_reviewGroup.Count + ReviewEventsPerPage - 1) / ReviewEventsPerPage;
            if (pages <= 1) return;
            if (ReportButton(new Rect(455,638,92,42),"‹",_reviewGroupPage > 0)) _reviewGroupPage--;
            ReportLabel(new Rect(590,640,100,38),(_reviewGroupPage + 1) + " / " + pages,_reportBody);
            if (ReportButton(new Rect(733,638,92,42),"›",_reviewGroupPage + 1 < pages)) _reviewGroupPage++;
        }

        private static string ReviewSymptomStatus(CaseSymptomEnd state) => Texts.T(state switch
        {
            CaseSymptomEnd.Corrected => "Corrected",
            CaseSymptomEnd.Changed => "Changed",
            _ => "Unresolved"
        });

        private static string ReviewSymptomTime(double seconds)
        {
            long centiseconds = (long)Math.Round(Math.Min(Int32.MaxValue,seconds)*100,MidpointRounding.AwayFromZero);
            string minutes = (centiseconds/6000).ToString("00",CultureInfo.InvariantCulture);
            string wholeSeconds = (centiseconds/100%60).ToString("00",CultureInfo.InvariantCulture);
            long fraction = centiseconds%100;
            return minutes+":"+wholeSeconds+(fraction == 0 ? "" : "."+fraction.ToString("00",CultureInfo.InvariantCulture));
        }

        private static string ReviewSymptomRange(CaseSymptomInterval interval) =>
            ReviewSymptomTime(interval.Start)+" – "+ReviewSymptomTime(interval.End);

        private void DrawReviewSymptomEnd(float x, float y, CaseSymptomEnd state)
        {
            if (state == CaseSymptomEnd.Corrected)
            {
                // The pole is at the time of correction, including on very short segments.
                Fill(new Rect(x,y-10,2,21),ReviewCorrectionInk);
                Fill(new Rect(x+2,y-10,10,3),ReviewCorrectionInk);
                Fill(new Rect(x+2,y-7,7,3),ReviewCorrectionInk);
                Fill(new Rect(x+2,y-4,4,3),ReviewCorrectionInk);
            }
            else if (state == CaseSymptomEnd.Changed)
            {
                Fill(new Rect(x-2,y-6,4,16),ReportLaneInk[2]);
                Fill(new Rect(x-5,y-6,10,2),ReportLaneInk[2]);
            }
            else
            {
                Fill(new Rect(x-4,y-6,5,2),ReviewSymptomInk);
                Fill(new Rect(x-2,y-1,3,2),ReviewSymptomInk);
                Fill(new Rect(x-4,y+4,5,2),ReviewSymptomInk);
            }
        }

        private void DrawReviewSymptomLegend(float x, CaseSymptomEnd state)
        {
            DrawReviewSymptomEnd(x,ReviewSymptomsTop+15,state);
            ReportLabel(new Rect(x+18,ReviewSymptomsTop,125,28),ReviewSymptomStatus(state),_reportSmall);
        }

        private void DrawReviewSymptomTimeline(float extent)
        {
            ReportLabel(new Rect(59,ReviewSymptomsTop,185,28),Texts.T("Symptoms"),_reportBody);
            if (_reviewSymptomRows.Count == 0)
            {
                ReportLabel(new Rect(ReviewTimelineStart,ReviewSymptomsTop,920,28),Texts.T(_reviewJournal.HasSymptomHistory ?
                    "No symptoms recorded." : "Symptom timing unavailable."),_reportSmall);
                return;
            }

            int pages = (_reviewSymptomRows.Count + ReviewSymptomRowsPerPage - 1) / ReviewSymptomRowsPerPage;
            if (pages > 1)
            {
                if (ReportButton(new Rect(270,ReviewSymptomsTop,48,27),Texts.T("Previous symptom rows"),_reviewSymptomRowPage > 0,
                    visibleCaption:"‹")) _reviewSymptomRowPage--;
                ReportLabel(new Rect(327,ReviewSymptomsTop,64,27),(_reviewSymptomRowPage+1) + " / " + pages,_reportSmall);
                if (ReportButton(new Rect(395,ReviewSymptomsTop,48,27),Texts.T("Next symptom rows"),_reviewSymptomRowPage+1 < pages,
                    visibleCaption:"›")) _reviewSymptomRowPage++;
            }
            DrawReviewSymptomLegend(490,CaseSymptomEnd.Corrected);
            DrawReviewSymptomLegend(652,CaseSymptomEnd.Changed);
            DrawReviewSymptomLegend(814,CaseSymptomEnd.Unresolved);
            if (ReportButton(new Rect(1005,ReviewSymptomsTop,218,28),Texts.T("Symptom timings"),true))
            {
                _reviewSymptomDetails = true;
                _reviewSymptomDetailPage = 0;
            }

            for (int tick = 0; tick <= 4; tick++)
                Fill(new Rect(ReviewTimelineStart+ReviewTimelineWidth*tick/4,ReviewSymptomRowTop,1,
                    ReviewSymptomRowHeight*ReviewSymptomRowsPerPage),ReportRule);
            int first = _reviewSymptomRowPage*ReviewSymptomRowsPerPage;
            for (int offset = 0; offset < ReviewSymptomRowsPerPage && first+offset < _reviewSymptomRows.Count; offset++)
            {
                var row = _reviewSymptomRows[first+offset];
                int y = ReviewSymptomRowTop+offset*ReviewSymptomRowHeight;
                Fill(new Rect(47,y+ReviewSymptomRowHeight-1,1161,1),ReportRule);
                string name = Texts.T(row[0].KindLabel);
                ReportLabel(new Rect(60,y,192,row.Count == 1 ? 20 : ReviewSymptomRowHeight),name,_reportSymptom);
                if (row.Count == 1)
                    ReportLabel(new Rect(60,y+19,192,17),ReviewSymptomRange(row[0]),_reportTime);
                foreach (var interval in row)
                {
                    float start = ReviewTimePosition(interval.Start,extent), end = ReviewTimePosition(interval.End,extent);
                    Fill(new Rect(start,y+14,Mathf.Max(1,end-start),7),ReviewSymptomInk);
                    DrawReviewSymptomEnd(end,y+13,interval.EndState);
                }
            }
        }

        private void DrawReviewSymptomDetails()
        {
            ReportLabel(new Rect(51,87,1144,42),Texts.T("Symptom timings"),_reportTitle);
            if (_reviewJournal.EarlierSymptomsOmitted)
                ReportLabel(new Rect(54,124,1140,22),Texts.T("Some earlier details are unavailable."),_reportSmall);
            int first = _reviewSymptomDetailPage*ReviewSymptomsPerPage;
            for (int row = 0; row < ReviewSymptomsPerPage && first+row < _reviewSymptoms.Count; row++)
            {
                var interval = _reviewSymptoms[first+row];
                int y = 150+row*55;
                Fill(new Rect(48,y,1175,49),ReportInset);
                Fill(new Rect(48,y,4,49),ReviewSymptomInk);
                ReportLabel(new Rect(64,y,438,49),Texts.T(interval.KindLabel),_reportBody);
                ReportLabel(new Rect(532,y,292,49),ReviewSymptomRange(interval),_reportBody);
                DrawReviewSymptomEnd(889,y+23,interval.EndState);
                ReportLabel(new Rect(910,y,297,49),ReviewSymptomStatus(interval.EndState),_reportBody);
            }
            int pages = (_reviewSymptoms.Count+ReviewSymptomsPerPage-1)/ReviewSymptomsPerPage;
            if (pages <= 1) return;
            if (ReportButton(new Rect(455,638,92,42),Texts.T("Previous page"),_reviewSymptomDetailPage > 0,
                visibleCaption:"‹")) _reviewSymptomDetailPage--;
            ReportLabel(new Rect(590,640,100,38),(_reviewSymptomDetailPage+1) + " / " + pages,_reportBody);
            if (ReportButton(new Rect(733,638,92,42),Texts.T("Next page"),_reviewSymptomDetailPage+1 < pages,
                visibleCaption:"›")) _reviewSymptomDetailPage++;
        }

        private void DrawCareReview(bool bedsideStrip)
        {
            float paperRight = bedsideStrip ? WardStripPaperRight : 1257;
            if (bedsideStrip && Workflow && _stripFromPatientFile && _reviewStripIndex>=0)
            {
                DrawWorkStrip(paperRight);
                return;
            }
            DrawReportPaper(new Rect(23,14,paperRight-23,bedsideStrip ? 675 : 708));
            Fill(new Rect(46,78,paperRight-76,2),ReportRule);
            string title = _reviewInvoice ? "Treatment receipt" : _stripFromPatientFile ? "Patient chart" : _reviewJournal == null ? "Recent cases" :
                _reviewJournal.Title.Length > 0 ? _reviewJournal.Title : "Case review";
            ReportLabel(new Rect(46,28,bedsideStrip ? 370 : _archivedInvoice != null && _reviewJournal != null ? 530 : 720,44),
                !_reviewInvoice && _reviewJournal?.IsLegacySummary==true ? LegacyReviewTitle(_reviewJournal) : Texts.T(title),_reportTitle);
            if (_reviewJournal != null && !_shopContext && _reviewJournal.SignedWardUpdate == null)
                ReportLabel(new Rect(paperRight-453,31,196,38),Texts.T("Practice bed"),_reportSmall);
            if (ReportButton(new Rect(paperRight-235,28,205,40),Texts.T("Back"),true)) { CloseCareReview(); return; }
            if (_reviewJournal == null) { DrawRecentReports(); return; }
            if (_reviewStripIndex >= 0) { DrawReviewStrips(1257-paperRight); return; }
            if (_reviewExam != null) { DrawArchivedExam(_reviewExam); return; }
            if (_reviewWardUpdate) { DrawSignedWardUpdate(); return; }
            if (_reviewGroup != null) { DrawReviewGroup(); return; }
            if (_reviewSymptomDetails) { DrawReviewSymptomDetails(); return; }
            if (_reviewInvoice) { DrawArchivedReceipt(_archivedInvoice); return; }
            if (_archivedInvoice != null && ReportButton(new Rect(586,28,201,40),Texts.T("Treatment receipt"),true))
            { _reviewInvoice = true; return; }
            if (_reviewJournal.IsLegacySummary)
            {
                DrawLegacyCase();
                ReportLabel(new Rect(61,294,1140,34),Texts.T("Symptom timing unavailable."),_reportSmall);
                return;
            }
            if (_reviewJournal.SignedWardUpdate != null &&
                ReportButton(new Rect(800,28,211,40),Texts.T("Signed ward update"),true))
            { _reviewWardUpdate = true; return; }

            var records = _reviewJournal.Records;
            if (records.Count == 0)
            {
                ReportLabel(new Rect(47,104,1158,42),Texts.T("Timeline unavailable."),_reportBody);
                ReportLabel(new Rect(47,147,1158,32),Texts.T(_reviewJournal.HasSymptomHistory ?
                    "No symptoms recorded." : "Symptom timing unavailable."),_reportSmall);
                return;
            }
            ReportLabel(new Rect(47,86,1158,30),Texts.T(DispositionCaption(_reviewJournal.Disposition)),_reportBody);
            float extent = Mathf.Max(15,(float)records[records.Count-1].Time);
            foreach (var interval in _reviewSymptoms) extent = Mathf.Max(extent,(float)interval.End);
            for (int i = 0; i <= 4; i++)
            {
                float x = ReviewTimelineStart + ReviewTimelineWidth*i/4;
                Fill(new Rect(x,ReviewLaneTop,1,ReviewLaneStep*ReviewLaneLabels.Length),ReportRule);
                ReportLabel(new Rect(x-24,116,69,27),CaseTime(extent*i/4),_reportSmall);
            }
            var laneEvents = new List<int>[ReviewLaneLabels.Length];
            for (int i = 0; i < ReviewLaneLabels.Length; i++)
            {
                laneEvents[i] = new List<int>();
                int y = ReviewLaneTop+i*ReviewLaneStep;
                Fill(new Rect(47,y+8,4,20),ReportLaneInk[i]);
                ReportLabel(new Rect(60,y+4,191,36),Texts.T(ReviewLaneLabels[i]),_reportBody);
                Fill(new Rect(47,y+ReviewLaneStep-2,1161,1),ReportRule);
            }
            for (int i = 0; i < records.Count; i++)
            {
                var record = records[i];
                if (!_allReviewEvents && i != _reviewEvent && !ReviewTurningPoint(record.Kind)) continue;
                int lane = ReviewLane(record.Kind);
                laneEvents[lane].Add(i);
                float end = ReviewEndpoint(record, extent);
                double duration = ReviewDuration(records,i);
                float x = end-ReviewTimelineWidth*(float)duration/extent;
                Color ink = ReportLaneInk[lane];
                float y = ReviewLaneMarkTop+lane*ReviewLaneStep;
                if (i == _reviewEvent)
                {
                    Fill(new Rect(x-3,y-4,Mathf.Max(9,end-x+6),29),ReportInk);
                    Fill(new Rect(x-2,y-3,Mathf.Max(7,end-x+4),27),ReportHover);
                }
                var mark = new Rect(x,y,Mathf.Max(3,end-x),21);
                if (record.Kind == CareRecordKind.CuffReading && record.Validity != MeasurementValidity.Reliable)
                {
                    Fill(mark,ReportRule);
                    Fill(new Rect(mark.x,mark.y+8,mark.width,4),ReportLaneInk[2]);
                }
                else Fill(mark,ink);
            }
            if (DrawReviewMarkers(records, laneEvents, extent)) return;
            DrawReviewSymptomTimeline(extent);
            if (_reviewSymptomDetails) return;

            var selected = records[_reviewEvent];
            if (DrawReviewDetails(selected,records)) return;
            int previous = NextReviewEvent(-1), next = NextReviewEvent(1);
            if (ReportButton(new Rect(45,638,197,42),Texts.T("Previous event"),previous>=0)) _reviewEvent=previous;
            if (_reviewJournal.Strips.Count > 0 && ReportButton(new Rect(255,638,250,42),
                Format("Rhythm strips · {0}",_reviewJournal.Strips.Count),true))
                ShowReviewStrip(selected.Ordinal);
            if (ReportButton(new Rect(1019,638,206,42),Texts.T("Next event"),next>=0)) _reviewEvent=next;
            if (ReportButton(new Rect(744,638,225,42),Texts.T(_allReviewEvents ? "Turning points" : "All events"),true))
                _allReviewEvents = !_allReviewEvents;
            ReportLabel(new Rect(518,640,200,38),(_reviewEvent+1) + " / " + records.Count,_reportBody);
        }

        private bool DrawReviewDetails(CareRecord selected,IReadOnlyList<CareRecord> records)
        {
            const float top = ReviewDetailTop, bottom = 628, width = 1144;
            Fill(new Rect(45,top-6,1180,bottom-top+10),ReportInset);
            Fill(new Rect(45,top-6,4,bottom-top+10),ReportLaneInk[ReviewLane(selected.Kind)]);
            string title = CaseTime(selected.Time)+"   "+ReviewCaption(selected);
            double seconds = ReviewDuration(records,_reviewEvent);
            string duration = seconds > 0 ? CaseTime(selected.Time-seconds)+" – "+CaseTime(selected.Time) : null;
            string evidence = null;
            bool reliable = false;
            if (selected.EvidenceOrdinal > 0)
                foreach (var record in records)
                    if (record.Ordinal == selected.EvidenceOrdinal)
                    {
                        evidence = CaseTime(record.Time)+"   "+ReviewCaption(record);
                        reliable = record.Kind == CareRecordKind.CuffReading && record.Validity == MeasurementValidity.Reliable;
                        break;
                    }
            var exam = selected.Kind == CareRecordKind.BodyExam ? _reviewJournal.ExamAt(selected.Ordinal) : null;
            string omitted = _reviewJournal.EarlierDetailOmitted ? Texts.T("Some earlier details are unavailable.") : null;
            var (heading,details) = ReviewInterpretation(selected,reliable);
            if (selected.Kind == CareRecordKind.Disposition && _reviewJournal.ReviewSatisfactionScore is int score && score < 100)
            {
                heading = Format("Satisfaction {0}/100",score);
                var reasons = _reviewJournal.SatisfactionReasons;
                if (reasons.Count == 0) details = Texts.T("Satisfaction reasons were not recorded.");
                else
                {
                    var localized = new List<string>(reasons.Count);
                    foreach (string reason in reasons) localized.Add(Texts.T(reason));
                    if (_reviewJournal.HasUnsafeDeduction)
                        foreach (var incident in records)
                            if (incident.Kind == CareRecordKind.UnsafeCare)
                                localized.Add(ReviewMarker(incident));
                    details = String.Join("\n",localized);
                }
            }
            float HeightFor(string text,GUIStyle style,float lineWidth)
            {
                if (String.IsNullOrEmpty(text)) return 0;
                _reportText.text = text;
                return (float)Math.Ceiling(MeasureTextHeight(style,_reportText,lineWidth))+7;
            }
            float titleHeight = HeightFor(title,_reportTitle,width);
            float evidenceX = duration != null || exam != null ? 293 : 61;
            float evidenceHeight = Mathf.Max(HeightFor(evidence,_reportBody,1205-evidenceX),
                exam != null ? 40 : HeightFor(duration,_reportBody,225));
            float omittedHeight = HeightFor(omitted,_reportSmall,width);
            float meaningHeight = Mathf.Max(HeightFor(heading,_reportTitle,359),HeightFor(details,_reportBody,774));
            if (titleHeight+evidenceHeight+omittedHeight+meaningHeight+8 > bottom-top)
            {
                // Unusually long or older saved records still have a complete reading at the normal font size.
                var lines = new List<string> { title };
                foreach (var line in new[] {duration,evidence,omitted,heading,details})
                    if (!String.IsNullOrEmpty(line)) lines.Add(line);
                string text = String.Join("\n",lines);
                float pageHeight = bottom-top-43;
                if (_reviewDetailText != text || _reviewDetailStyle != _reportBody)
                {
                    _reviewDetailText = text;
                    _reviewDetailStyle = _reportBody;
                    _reviewDetailPage = 0;
                    _reviewDetailPages.Clear();
                    SplitReadingPages(text,part => HeightFor(part,_reportBody,width) <= pageHeight,_reviewDetailPages);
                }
                ReadableLabel(new Rect(61,top,width,pageHeight),_reviewDetailPages[_reviewDetailPage],_reportBody);
                if (_reviewDetailPages.Count > 1 && ReportButton(new Rect(1000,bottom-38,205,38),Texts.T("Next page"),true,
                    visibleCaption:Texts.T("Next page")+"  "+(_reviewDetailPage+1)+"/"+_reviewDetailPages.Count))
                    _reviewDetailPage = (_reviewDetailPage+1)%_reviewDetailPages.Count;
                if (exam != null && ReportButton(new Rect(61,bottom-38,205,38),Texts.T("Exam findings"),true))
                { _reviewExam = exam; return true; }
                return false;
            }
            _reviewDetailText = null;
            ReadableLabel(new Rect(61,top,width,titleHeight),title,_reportTitle);
            float y = top+titleHeight;
            if (exam != null && ReportButton(new Rect(61,y,205,38),Texts.T("Exam findings"),true))
            { _reviewExam = exam; return true; }
            if (duration != null) ReadableLabel(new Rect(61,y,225,evidenceHeight),duration,_reportBody);
            if (evidence != null) ReadableLabel(new Rect(evidenceX,y,1205-evidenceX,evidenceHeight),evidence,_reportBody);
            y += evidenceHeight;
            if (omitted != null) ReadableLabel(new Rect(61,y,width,omittedHeight),omitted,_reportSmall);
            if (heading != null)
            {
                y += omittedHeight+7;
                Fill(new Rect(61,y-4,width,1),ReportRule);
                ReadableLabel(new Rect(61,y,359,meaningHeight),heading,_reportTitle);
                if (details != null) ReadableLabel(new Rect(431,y,774,meaningHeight),details,_reportBody);
            }
            return false;
        }

        private void DrawArchivedExam(BodyExamSnapshot exam)
        {
            ReportLabel(new Rect(51,84,1136,40),CaseTime(exam.Time) + "   " + Texts.T("Exam findings"),_reportTitle);
            var parts = ClinicSession.BodyExamOrder;
            for (int i=0; i<parts.Count; i++)
            {
                const int rows = 8;
                int x = 52 + i/rows*593, y = 141 + i%rows*67;
                var part = parts[i];
                var finding = exam.At(part);
                if (finding.Notable) Fill(new Rect(x,y,566,60),ReportInset);
                Fill(new Rect(x,y+60,566,1),ReportRule);
                ReportLabel(new Rect(x+7,y+3,547,22),PartName(part),_reportBody);
                string state = ExamFindingText(finding);
                if (finding.Limited) state = JoinExamFindings(Texts.T("Limited"),state);
                ReportLabel(new Rect(x+7,y+24,547,34),state,_reportFine);
            }
        }

        private void DrawSignedWardUpdate()
        {
            ReportLabel(new Rect(51,84,1136,40),Texts.T("Signed ward update"),_reportTitle);
            Fill(new Rect(49,139,1178,154),ReportInset);
            Fill(new Rect(49,139,4,154),ReportLaneInk[3]);
            ReportLabel(new Rect(65,150,1138,39),Texts.T("This is the last signed entry we’re cleared to share."),_reportSmall);
            ReportLabel(new Rect(65,202,1138,75),Texts.T(_reviewJournal.SignedWardUpdate),_reportBody);
        }

        private static (string heading,string details) ReviewInterpretation(CareRecord record,bool linkedEvidence)
        {
            string heading = record.Kind switch
            {
                CareRecordKind.DefibBlocked or CareRecordKind.SyncInterrupted or CareRecordKind.ProcedureInterrupted => "Why the action stopped",
                CareRecordKind.MedicineDose when record.HandedOverWithoutDose => "At handover",
                CareRecordKind.MedicineDose when record.SecondaryValue == (int)DoseResult.Unavailable => "Why the action stopped",
                CareRecordKind.MedicineDose when record.SecondaryValue == (int)DoseResult.NoResponse => "Response to treatment",
                CareRecordKind.RedTagFluidTradeoff => "Response to treatment",
                CareRecordKind.PulseReviewWindow when linkedEvidence => "What you could check next time",
                CareRecordKind.BridgePressure or CareRecordKind.Dressing => "What helped",
                CareRecordKind.ProcedureCompleted when record.Value == (int)PartTreatment.Reduce ||
                    record.Value == (int)PartTreatment.Splint => "What helped",
                CareRecordKind.UnsafeCare or CareRecordKind.ShockComplication or CareRecordKind.ShockNoConversion or CareRecordKind.RidePressureTradeoff or
                    CareRecordKind.BufferPressure => "What made care harder",
                _ => null
            };
            if (heading == null) return (null,null);
            string details = record.Kind switch
            {
                CareRecordKind.DefibBlocked or CareRecordKind.ProcedureInterrupted => CareDecisions.BlockerText((CareBlocker)record.SecondaryValue),
                CareRecordKind.SyncInterrupted => CareDecisions.BlockerText((CareBlocker)record.Value),
                CareRecordKind.MedicineDose when record.HandedOverWithoutDose => ClinicSession.UndosedHandoverNote,
                CareRecordKind.MedicineDose when record.SecondaryValue == (int)DoseResult.Unavailable =>
                    CareDecisions.BlockerText(CareBlocker.SupplyUnavailable),
                CareRecordKind.MedicineDose => "A dose was used. The patient showed no treatment response.",
                CareRecordKind.ShockComplication => "The delivered shock caused a loss of circulation.",
                CareRecordKind.UnsafeCare => "Unsafe care can cost standing at settlement.",
                CareRecordKind.ShockNoConversion => ClinicSession.ShockFailed,
                CareRecordKind.PulseReviewWindow => "After a low cuff reading, recheck circulation at the wrist when free.",
                CareRecordKind.Dressing => "The dressing was secured at this site.",
                CareRecordKind.ProcedureCompleted when record.Value == (int)PartTreatment.Reduce =>
                    "The joint was put back in place.",
                CareRecordKind.ProcedureCompleted when record.Value == (int)PartTreatment.Splint =>
                    "The splint holds the injured limb in place.",
                _ => null
            };
            return (Texts.T(heading),details == null ? null : Texts.T(details));
        }

        private static bool ReviewTurningPoint(CareRecordKind kind) =>
            kind != CareRecordKind.BodyExam && kind != CareRecordKind.CuffReading && kind != CareRecordKind.PulseCheck;

        private int NextReviewEvent(int offset)
        {
            var records = _reviewJournal.Records;
            for (int index = _reviewEvent+offset; index >= 0 && index < records.Count; index += offset)
                if (_allReviewEvents || ReviewTurningPoint(records[index].Kind)) return index;
            return -1;
        }

        private void DrawRecentReports()
        {
            if (_recentReports.Length == 0)
                ReportLabel(new Rect(46,112,1136,35),Texts.T("No archived cases."),_reportBody);
            for (int i = 0; i < _recentReports.Length; i++)
            {
                var report = _recentReports[i];
                string caption = Texts.T(report == null ? "Timeline unavailable." :
                    report.Title.Length > 0 ? report.Title : DispositionCaption(report.Disposition));
                if (report?.IsLegacySummary==true) caption = LegacyReviewTitle(report);
                else if (report != null && ClinicCareArchive.VisitHeading(report.ArchiveReceiptKey,out int day,out int number) is string heading)
                    caption = Format(heading,day,number)+" · "+caption;
                if (ReportButton(new Rect(46,92+i*47,1180,41),(i+1) + "    " + caption,report != null,row:true))
                    OpenCareReview(report);
            }
        }
    }
}
