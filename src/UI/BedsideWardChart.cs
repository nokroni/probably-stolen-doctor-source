using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private enum WardChartPage { History, Exposure, Findings, Care, Overview, Destination }

        private static readonly string[] WardChartTabs = { "History", "Exposures", "Exam findings", "Care log" };
        private static readonly int[] WardChartTabWidths = { 76, 90, 132, 76 };
        private static readonly Rect WardChartPaper = new Rect(18,12,436,614);
        private const float WardChartLeft = 36, WardChartWidth = 392, WardChartRight = WardChartLeft+WardChartWidth;
        private const float WardControlHeight = 26, WardActionPitch = 30;
        private const float WardSectionHeader = 22, WardNoteInset = 25, WardSectionGap = 5;
        private const float WardHistoryTop = 125, WardListFooter = 548;
        private static readonly Rect WardChartTitle = new Rect(WardChartLeft,43,264,43);
        private static readonly Rect WardChartClose = new Rect(WardChartRight-80,50,80,WardControlHeight);
        private static readonly Rect WardChartNotes = WardChartField(136,354);
        private static readonly Rect WardHistoryAction = new Rect(WardChartLeft,512,220,WardControlHeight);
        private static readonly Rect WardDiagnosisEntry = new Rect(WardChartRight-160,585,160,WardControlHeight);
        private static readonly Rect WardChartPin = new Rect(WardChartLeft,585,160,WardControlHeight);
        private static readonly Rect WardChartIssue = WardChartField(551,29);
        private const string PatientCannotSpeak = "Patient cannot speak right now";
        private static Rect WardChartField(float y,float height) => new Rect(WardChartLeft,y,WardChartWidth,height);
        private bool _wardChartOpen;
        private WardChartPage _wardChartPage;
        private Texture2D _wardChartFile;
        private GUIStyle _wardChartNotesStyle, _wardChartStyleSource;
        private sealed class ChartNotes
        {
            internal readonly List<string> Pages = new List<string>();
            internal string Text;
            internal Rect Bounds;
            internal float RequestedHeight;
            internal float MinimumHeight => Math.Min(52,RequestedHeight);
            internal int Page;

            internal void Invalidate()
            {
                Text = null;
                Bounds = default;
                RequestedHeight = 0;
                Pages.Clear();
            }
        }
        private readonly ChartNotes _wardPatientNotes = new ChartNotes();
        private readonly ChartNotes _wardCompanionNotes = new ChartNotes();
        private readonly ChartNotes _wardDoctorNotes = new ChartNotes();
        private int _wardCarePage;
        private string _wardHistoryReply, _wardFirstAidReply;

        private void ResetWardNotePages()
        {
            _wardPatientNotes.Page = _wardCompanionNotes.Page = _wardDoctorNotes.Page = 0;
        }

        private void DrawChartMonitor()
        {
            var housing = ActiveMonitorBounds;
            DrawBedsideMonitor(_session,_model,housing);
            if (Workflow && _wardChartOpen && !CareReviewOpen)
            {
                // The chart leaves a short strip above the patient. Keep a measured
                // finding and a device warning visible together, off the right cart.
                bool clinical=!String.IsNullOrEmpty(_clinicalAlert);
                bool technical=!String.IsNullOrEmpty(_technicalAlert) && _technicalAlert!=_clinicalAlert;
                var line=new Rect(465,49,334,clinical && technical ? 23 : 46);
                if (clinical) DrawAlertPlate(line,_clinicalAlert,_observedCritical);
                if (clinical) line.y+=line.height;
                if (technical) DrawAlertPlate(line,_technicalAlert,false);
                return;
            }
            var warning = new Rect(housing.x,housing.yMax+8,housing.width,56);
            if (!String.IsNullOrEmpty(_clinicalAlert))
            {
                DrawAlertPlate(warning,_clinicalAlert,_observedCritical);
                warning.y += warning.height+6;
            }
            if (!String.IsNullOrEmpty(_technicalAlert) && _technicalAlert != _clinicalAlert)
                DrawAlertPlate(warning,_technicalAlert,false);
        }

        private void CloseWardChart()
        {
            _wardChartOpen = false;
            _bodyExamListOpen = false;
        }

        private void DrawWardBehindChart(float scale,float left,float top)
        {
            bool side = Workflow && _wardChartOpen && !_diagnosisOpen && !QuickCareOpen && !CareReviewOpen && !_handbookOpen;
            bool repaint=Event.current.type==EventType.Repaint;
            if (!side && !repaint) return;
            if (repaint && _scene.Image!=null) DrawWardCanvas(scale,left,top);
            if (repaint) DrawPatientDressings();
            bool active=side && GUI.enabled && !Paused && !_hostPaused && !_session.PowerNeedsIsolation;
            if (!_session.View.SettlementReady) DrawWardDevices(active,leftActive:false,artworkOnly:!side);
            WardChartObject(false,artworkOnly:true);
            if (side)
            {
                DrawRoomBodyTargets(active);
                DrawWardMonitorTarget(active);
            }
        }

        private void DrawChartScreen(bool canAct,bool pickingDiagnosis,bool pinning,bool paperInChart)
        {
            if (_wardChartStyleSource != _reportBody)
            {
                _wardChartStyleSource = _reportBody;
                _wardChartNotesStyle = new GUIStyle(_reportBody) { alignment = TextAnchor.UpperLeft, wordWrap = true };
                _wardPatientNotes.Invalidate();
                _wardCompanionNotes.Invalidate();
                _wardDoctorNotes.Invalidate();
                ResetWardNotePages();
            }
            DrawWardChartPaper();
            bool followup=!Workflow && !pickingDiagnosis && !pinning && _shopContext && LiveCare && RecoveryDate>0 &&
                RecoveryKey!=null && (_session.RecoveryReturnOffer || ReturnAgreed);
            var title=WardChartTitle;
            if (followup) title.width=148;
            ReportLabel(title,Texts.T("Patient chart"),_reportTitle);
            if (followup && ReportButton(new Rect(188,50,154,WardControlHeight),
                Format(ReturnAgreed ? "Booked · day {0}" : "Follow-up · day {0}?",RecoveryDate),
                canAct && !ReturnAgreed && !_session.View.HandsBusy))
            {
                ReturnAgreed=true;
                ModHelper.SetModDataBool(DoctorMod.ModId,RecoveryKey+".return-agreed",true);
            }
            if (pickingDiagnosis) { DrawWorkingDiagnosis(); return; }
            if (pinning) { DrawQuickCarePanel(canAct); return; }
            if (ReportButton(WardChartClose,Texts.T("Close"),canAct)) { CloseWardChart(); return; }

            bool live = canAct && LiveCare && !LessonReadyToFile;
            if (Workflow) DrawWorkPages(canAct);
            else
            {
                bool nextStepInHistory = live && _wardChartPage != WardChartPage.History && _session.ChartHistoryActionsPending;
                bool nextStepInExposure = live && !nextStepInHistory && _wardChartPage != WardChartPage.History &&
                    _wardChartPage != WardChartPage.Exposure && _session.ChartExposurePending;
                float tabX = WardChartNotes.x;
                for (int index = 0; index < WardChartTabs.Length; index++)
                {
                    var page = (WardChartPage)index;
                    int width = WardChartTabWidths[index];
                    var tab = new Rect(tabX,94,width,WardControlHeight);
                    tabX += width+6;
                    if (!ReportButton(tab,Texts.T(WardChartTabs[index]),canAct,
                        selected:page == _wardChartPage,tab:true,actionReady:page == WardChartPage.History && nextStepInHistory ||
                            page == WardChartPage.Exposure && nextStepInExposure)) continue;
                    if (page == _wardChartPage) continue;
                    _wardChartPage = page;
                    ResetWardNotePages();
                    _bodyExamReportStart = 0;
                }
            }

            // A slip lands among the tabs. Paint it over their opaque faces and below the chart entries.
            if (paperInChart) DrawPaperMotion();
            switch (_wardChartPage)
            {
                case WardChartPage.Overview: DrawWorkOverview(canAct); break;
                case WardChartPage.Destination: DrawWorkDestination(canAct); break;
                case WardChartPage.History: DrawWardChartHistory(canAct,live); break;
                case WardChartPage.Exposure: DrawWardChartHistory(canAct,live,exposure:true); break;
                case WardChartPage.Findings: DrawWardChartExam(canAct); break;
                case WardChartPage.Care: DrawWardChartCare(canAct); break;
            }

            var strips = _session.CareJournal.Strips;
            if (Workflow && _wardChartPage==WardChartPage.Findings)
            {
                if (ReportButton(WardChartPin,Texts.T("Exposures"),canAct,actionReady:_session.ChartExposurePending))
                {
                    _wardChartPage=WardChartPage.Exposure;
                    ResetWardNotePages();
                }
            }
            else if (Workflow && _wardChartPage==WardChartPage.Exposure)
            {
                if (ReportButton(WardChartPin,Texts.T("Exam findings"),canAct)) _wardChartPage=WardChartPage.Findings;
            }
            else if (strips.Count > 0 && ReportButton(WardChartPin,Format("Rhythm strips · {0}",strips.Count),canAct))
                OpenCurrentStrips();

            if (_session.View.Stage == ClinicStage.AwaitingAdmission)
            {
                if (!_shopContext && strips.Count == 0 && ReportButton(WardChartPin,Texts.T("Pin Quick care action"),canAct))
                    OpenQuickCare(QuickPanel.Pins);
                const ClinicalAction admission = ClinicalAction.Admit;
                string issue = EquipmentIssue(admission) ?? _session.ClinicalSiteIssue(admission,_selectedPart);
                if (ReportButton(WardDiagnosisEntry,(IsLesson ? _admitManikin : _admit).text,
                    issue == null && TreatmentEnabled(WardDiagnosisEntry,canAct && MayUse(admission),admission,issue),actionReady:true))
                {
                    Act(admission);
                    if (LiveCare) CloseWardChart();
                }
            }
            else if (Workflow && _wardChartPage != WardChartPage.Destination && _session.NeedsWorkingDiagnosis)
            {
                if (ReportButton(WardDiagnosisEntry,Texts.T("Select diagnosis"),live))
                {
                    _wardChartPage=WardChartPage.Destination;
                    _diagnosisOpen=true;
                }
            }
            else if (!Workflow && LiveCare && !LessonReadyToFile && _session.NeedsWorkingDiagnosis && ReportButton(WardDiagnosisEntry,
                Texts.T("Select diagnosis"),live,actionReady:_session.ChartDiagnosisPending)) _diagnosisOpen = true;
        }

        private void DrawWardChartPaper()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (_wardChartFile == null)
            {
                foreach (var mod in ModLoader.Mods)
                {
                    if (mod.Manifest?.ID != DoctorMod.ModId) continue;
                    if (mod.Textures != null && mod.Textures.TryGetValue("doctor_ward_patient_file",out _wardChartFile) &&
                        _wardChartFile != null) _wardChartFile.filterMode = FilterMode.Point;
                    break;
                }
            }
            if (_wardChartFile == null) DrawReportPaper(WardChartPaper);
            else GUI.DrawTexture(WardChartPaper,_wardChartFile,ScaleMode.StretchToFill);
        }

        private void DrawWardChartHistory(bool canAct,bool active,bool exposure = false)
        {
            string patient = null, companion = null, doctor = null;
            bool selfPresenting = ClinicSession.IsSelfPresenting(_patientSeed);
            if (!exposure || _session.HasReportedExposure)
            {
                if (HasSilvaVisit) doctor = _complaint;
                else if (selfPresenting) patient = _complaint;
                else companion = _complaint;
                companion = AppendWardNote(companion,Texts.T(_session.WitnessText));
            }
            if (!exposure)
            {
                if (_session.WorkOrderWitnessRead) companion = Texts.T(ClinicSession.WorkOrderClerkAccount);
                if (_session.IsComplaintVisit) patient = AppendWardNote(patient,Texts.T(_session.ComplaintHistoryFinding));
                if (HasDayOneVisit && !string.IsNullOrEmpty(_calendarAccount))
                {
                    if (selfPresenting) patient = AppendWardNote(patient,Texts.T(_calendarAccount));
                    else companion = AppendWardNote(companion,Texts.T(_calendarAccount));
                }
                string context = Texts.T(_session.TransferContext);
                if (selfPresenting) patient = AppendWardNote(patient,context);
                else companion = AppendWardNote(companion,context);
                companion = AppendWardNote(companion,ChartReferralNotes());
                if (LiveCare && _session.VisibleLimbLoss != LimbLoss.None)
                    doctor = AppendWardNote(doctor,Texts.T(_session.LimbCustodyNote));
                string transferFinding = _session.PulmonaryScanFinding ?? _session.EsophagealTransferScanFinding;
                doctor = AppendWardNote(doctor,Texts.T(transferFinding));
            }
            if (_session.LaundryVisit) patient = AppendWardNote(patient,Texts.T(_session.LaundryHistoryFinding));
            patient = AppendWardNote(patient,Texts.T(_session.KettleHistoryNote));
            patient = AppendWardNote(patient,_wardFirstAidReply);
            if (_session.StockRoomExposure) companion = AppendWardNote(companion,_wardHistoryReply);
            else patient = AppendWardNote(patient,_wardHistoryReply);
            doctor = AppendWardNote(Texts.T(_session.RecordedExposureFinding),doctor);
            if (exposure && string.IsNullOrEmpty(doctor))
                doctor = Texts.T("No exposure findings recorded.");

            bool interview = LiveCare && !exposure;
            bool patientAction = interview && !CompanionSuppliesHistory &&
                (_session.LaundryVisit || _session.IsNativeMedicineChart || _session.BuildingSecondOpinionVisit || _session.IsComplaintVisit);
            bool companionAction = interview && CompanionSuppliesHistory &&
                (!_session.SecondWorkOrderVisit || !_session.WorkOrderWitnessRead);
            bool workOrder = interview && _session.SecondWorkOrderVisit;
            bool scan = interview && (_session.PulmonaryTransferVisit && !_session.PulmonaryScanRead ||
                _session.EsophagealTransferScanAvailable && !_session.EsophagealTransferScanRead);
            bool inspect = LiveCare && (exposure || !Workflow) && _session.HasExposureClue && !_session.ExposureExamined;
            int patientRows = patientAction ? 1 : 0, companionRows = companionAction ? 1 : 0;
            int doctorRows = workOrder ? WorkOrderChartRows : scan || inspect ? 1 : 0;
            int controlRows = patientRows + companionRows + doctorRows;

            UpdateWardNotes(_wardPatientNotes,patient);
            UpdateWardNotes(_wardCompanionNotes,companion);
            UpdateWardNotes(_wardDoctorNotes,doctor);
            float bottom = controlRows > 0 ? WardChartIssue.y-4 : WardDiagnosisEntry.y-6;
            float capacity = bottom-WardHistoryTop-3*WardNoteInset-2*WardSectionGap-controlRows*WardActionPitch;
            float desired = _wardPatientNotes.RequestedHeight + _wardCompanionNotes.RequestedHeight + _wardDoctorNotes.RequestedHeight;
            float minimum = _wardPatientNotes.MinimumHeight + _wardCompanionNotes.MinimumHeight + _wardDoctorNotes.MinimumHeight;
            // Short sections take only the space their notes need. Share the remaining
            // paper among longer sections, keeping at least two lines from each in view.
            float share = desired <= capacity ? 1 : Mathf.Clamp01((capacity-minimum)/(desired-minimum));
            float top = WardHistoryTop;
            Rect patientSection = DrawSection(_wardPatientNotes,
                _session.PatientCanAnswerHistory ? "Patient interview" : PatientCannotSpeak,patientRows);
            Rect companionSection = DrawSection(_wardCompanionNotes,"Companion interview",companionRows);
            Rect doctorSection = DrawSection(_wardDoctorNotes,"Doctor's checks",doctorRows);
            if (patientAction) DrawPatientHistoryActions(active,ChartInterviewAction(patientSection));
            if (companionAction) DrawPatientHistoryActions(active,ChartInterviewAction(companionSection),companion:true);

            if (workOrder) DrawWorkOrderNotes(active,ChartInterviewAction(doctorSection,doctorRows).y);
            else if (scan || inspect)
            {
                Rect row = ChartInterviewAction(doctorSection);
                if (scan && inspect) row.width = (row.width-6)/2;
                if (inspect) DrawWardExposureEntry(active,row);
                if (!scan) return;
                if (inspect) row.x = WardChartRight-row.width;
                bool prerequisites = _session.EsophagealRuptureVisit ? _session.EsophagealSurgicalReferralReady : _session.CanReadPulmonaryScan;
                string issue = prerequisites ? null : _session.PatientCanAnswerHistory ?
                    "Ask about symptoms and examine the chest to open the CT." : "Examine the chest to open the CT.";
                if (issue != null) ReportLabel(WardChartIssue,Texts.T(issue),_reportFine);
                string caption = Texts.T("Read transfer scan");
                bool ready = _session.ChartTransferScanPending;
                if (ReportButton(CompactWardControl(row,caption),caption,active && ready,actionReady:ready))
                {
                    if (!_session.EsophagealRuptureVisit) ReadTransferScan();
                    else if (_session.ReadEsophagealTransferScan()) ShowProcedureResult();
                }
            }

            Rect DrawSection(ChartNotes notes,string title,int rows)
            {
                float textHeight = notes.MinimumHeight + (notes.RequestedHeight-notes.MinimumHeight)*share;
                var section = WardChartField(top,WardNoteInset+(float)Math.Floor(textHeight)+rows*WardActionPitch);
                DrawWardInterviewSection(section,notes,title,canAct,rows);
                top = section.yMax+WardSectionGap;
                return section;
            }
        }

        private string ChartReferralNotes()
        {
            string notes = HasDayOneVisit ? ReferralOrigin?.Invoke(_patientSeed) : null;
            if (!_shopContext && _session.IsCriticalReferral)
            {
                int chart = CriticalCatalog.IndexForSeed(_patientSeed);
                if (chart == CriticalCatalog.RedTag || DoctorHost.IsFieldCall(chart))
                    notes = Texts.T(DoctorHost.DispatchOrigin(chart));
            }
            return _session.ChaseDispatch ? AppendWardNote(notes,Texts.T(ClinicSession.ChaseNoTransfer)) : notes;
        }

        private static Rect ChartInterviewAction(Rect section,int rows=1) =>
            new Rect(section.x,section.yMax-rows*WardActionPitch+2,section.width,WardControlHeight);

        private Rect CompactWardControl(Rect row,string caption)
        {
            _reportText.text = caption;
            float width = Mathf.Min(row.width,Mathf.Max(72,(float)Math.Ceiling(MeasureTextWidth(_reportSmall,_reportText))+24));
            return new Rect(row.x,row.y,width,row.height);
        }

        private void DrawWardExposureEntry(bool active,Rect control)
        {
            const CriticalAction action = CriticalAction.InspectExposure;
            string issue = _session.CriticalActionIssue(action,BodyPart.None);
            string caption = Texts.T(CriticalCaption(action));
            control = CompactWardControl(control,caption);
            if (issue != null) DrawWardChartIssue(control,issue);
            if (ReportButton(control,caption,active && issue == null,actionReady:_session.ChartExposurePending))
            {
                RunCritical(action);
                if (_session.ExposureExamined) _wardDoctorNotes.Page = 0;
            }
        }

        private void UpdateWardNotes(ChartNotes notes,string text)
        {
            if (notes.Text == text) return;
            notes.Text = text;
            notes.Bounds = default;
            notes.RequestedHeight = string.IsNullOrWhiteSpace(text) ? 0 : (float)Math.Ceiling(WardNoteHeight(text,WardChartWidth));
        }

        private void DrawWardInterviewSection(Rect section,ChartNotes notes,string title,bool canAct,int rows)
        {
            var page = new Rect(section.x,section.y+WardNoteInset,section.width,section.height-WardNoteInset-rows*WardActionPitch);
            var header = new Rect(section.x,section.y,section.width,WardSectionHeader);
            Fill(new Rect(section.x,section.y+WardSectionHeader,section.width,1),ReportRule);
            if (!notes.Bounds.Equals(page))
            {
                notes.Bounds = page;
                notes.Pages.Clear();
                if (notes.RequestedHeight <= page.height)
                {
                    if (notes.RequestedHeight > 0) notes.Pages.Add(notes.Text);
                }
                else SplitReadingPages(notes.Text,part => WardNoteFits(part,page.width,page.height),notes.Pages);
                notes.Page = Math.Max(0,Math.Min(notes.Page,notes.Pages.Count-1));
            }
            if (notes.Pages.Count > 1)
            {
                header.width -= 115;
                var previous = new Rect(section.xMax-112,section.y,27,WardSectionHeader);
                var next = new Rect(section.xMax-27,section.y,27,WardSectionHeader);
                string localizedTitle = Texts.T(title);
                if (ReportButton(previous,Format("{0} · Previous page",localizedTitle),canAct && notes.Page > 0,visibleCaption:"‹"))
                    notes.Page--;
                if (ReportButton(next,Format("{0} · Next page",localizedTitle),canAct && notes.Page+1 < notes.Pages.Count,visibleCaption:"›"))
                    notes.Page++;
                ReportLabel(new Rect(previous.xMax+3,section.y,52,WardSectionHeader),
                    (notes.Page+1) + " / " + notes.Pages.Count,_reportFine);
            }
            ReportLabel(header,Texts.T(title),_reportSmall);
            if (notes.Pages.Count > 0) ReadableLabel(page,notes.Pages[notes.Page],_wardChartNotesStyle);
        }

        private static void SplitReadingPages(string text,Func<string,bool> fits,List<string> pages)
        {
            int[] starts = System.Globalization.StringInfo.ParseCombiningCharacters(text);
            for (int first = 0; first < starts.Length;)
            {
                int lower = first+1, upper = starts.Length;
                while (lower < upper)
                {
                    int attempt = lower+(upper-lower+1)/2;
                    if (fits(Slice(first,attempt))) lower = attempt;
                    else upper = attempt-1;
                }
                int end = lower;
                if (end < starts.Length)
                {
                    // Keep a nearby word or sentence intact. CJK without punctuation still wraps at a glyph.
                    for (int candidate = end; candidate > first+(end-first)*3/4; candidate--)
                    {
                        char last = text[starts[candidate]-1];
                        if (!Char.IsWhiteSpace(last) && "。！？”；，".IndexOf(last) < 0) continue;
                        end = candidate;
                        break;
                    }
                }
                pages.Add(Slice(first,end).Trim());
                first = end;
            }

            string Slice(int start,int end) => text.Substring(starts[start],(end < starts.Length ? starts[end] : text.Length)-starts[start]);
        }

        private bool WardNoteFits(string text,float width,float height) => WardNoteHeight(text,width) <= height;

        private float WardNoteHeight(string text,float width)
        {
            _reportText.text = text;
            return MeasureTextHeight(_wardChartNotesStyle,_reportText,width) + 6;
        }

        private static string AppendWardNote(string notes,string reply)
        {
            if (string.IsNullOrEmpty(reply)) return notes;
            if (string.IsNullOrEmpty(notes)) return reply;
            return notes.IndexOf(reply,StringComparison.Ordinal) >= 0 ? notes : notes + "\n" + reply;
        }

        private void DrawWardChartIssue(Rect control,string issue)
        {
            if (control.Contains(_pointer))
                ReportLabel(WardChartIssue,Texts.T(issue),_reportFine);
        }

        private void DrawWardChartCare(bool canAct)
        {
            string diagnosis = _session.WorkingDiagnosis;
            ReportLabel(WardChartField(128,31),diagnosis == null ? Texts.T("No working diagnosis recorded.") :
                Format("Working diagnosis · {0}",Texts.T(diagnosis)),_reportBody);
            var records = _session.CareJournal.Records;
            if (records.Count == 0)
            {
                ReportLabel(WardChartNotes,Texts.T("No care recorded."),_wardChartNotesStyle);
                return;
            }
            const int rows = 11;
            int pages = (records.Count+rows-1)/rows;
            _wardCarePage = Math.Min(_wardCarePage,pages-1);
            DrawWardRecordPaging(canAct,pages);
            int newest = records.Count-1 - _wardCarePage*rows;
            for (int offset = 0; offset < rows && newest-offset >= 0; offset++)
            {
                var record = records[newest-offset];
                var row = WardChartField(163+offset*34,32);
                Fill(row,offset%2 == 0 ? ReportInset : ReportStock);
                ReportLabel(new Rect(row.x+7,row.y,row.width-14,row.height),ReviewMarker(record),_reportSmall);
            }
            if (!LiveCare && _session.Disposition != VisitDisposition.Unknown &&
                ReportButton(WardDiagnosisEntry,Texts.T("Case review"),canAct)) OpenCareReview(_session.CareJournal);
        }

        private void DrawWardRecordPaging(bool active,int pages)
        {
            if (pages < 2) return;
            if (ReportButton(new Rect(WardChartLeft,WardListFooter,128,WardControlHeight),Texts.T("Earlier events"),active && _wardCarePage+1 < pages)) _wardCarePage++;
            ReportLabel(new Rect(WardChartLeft+134,WardListFooter,90,WardControlHeight),(_wardCarePage+1) + " / " + pages,_reportFine);
            if (ReportButton(new Rect(WardChartRight-128,WardListFooter,128,WardControlHeight),Texts.T("Later events"),active && _wardCarePage > 0)) _wardCarePage--;
        }
    }
}
