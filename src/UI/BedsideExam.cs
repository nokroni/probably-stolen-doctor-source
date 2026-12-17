using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private static readonly Rect ExamButton = new Rect(20,699,204,38);
        private static readonly Rect HintBox = new Rect(20,649,392,47);
        private static readonly Rect TreatmentRecordHintBox = new Rect(232,699,392,38);
        private static readonly Color ExamBlack = new Color(0,0,0,1), ExamWhite = new Color(1,1,1,1);
        private readonly GUIContent _thoughtCaption = new GUIContent();
        private readonly List<string> _thoughtPages = new List<string>();
        private float _thoughtTop, _thoughtRight;
        private Rect _thoughtPageBounds;
        private GUIStyle _thoughtPageStyle;
        private string _thoughtPageText;
        private int _thoughtPage;
        private bool _bodyExamListOpen, _showEarlierBodyExam;
        private int _bodyExamReportStart;
        private string _bodyExamKey;
        private PlayerStore _bodyExamStore;
        private BodyExamSnapshot _priorBodyExam, _writtenBodyExam;
        private int _examSoundRegion;

        internal void BindBodyExam(string visitKey)
        {
            string key=visitKey+".rebleed";
            int bleed=ModHelper.GetModDataInt(DoctorMod.ModId,key,0);
            if (bleed==-2)
            {
                bleed=_session.DrawBleed();
                ModHelper.SetModDataInt(DoctorMod.ModId,key,bleed);
            }
            _session.BindBleed(bleed,value=>ModHelper.SetModDataInt(DoctorMod.ModId,key,value));
            _bodyExamStore = PlayerStore.Instance;
            _bodyExamKey = BodyExamSnapshot.AppointmentKey(visitKey,_patientSeed);
            _priorBodyExam = BodyExamSnapshot.Decode(ModHelper.GetModData(DoctorMod.ModId,_bodyExamKey,""));
        }

        internal void BindUnsafeCare(string encounter)
        {
            _session.BindUnsafeCare(ClinicInvoice.UnsafeCareCount(encounter), count => ClinicInvoice.RecordUnsafeCare(encounter,count));
        }

        private void ClearBodyExamReport()
        {
            _bodyExamListOpen = _showEarlierBodyExam = false;
            _bodyExamReportStart = 0;
            _bodyExamKey = null;
            _bodyExamStore = null;
            _priorBodyExam = _writtenBodyExam = null;
            _examSoundRegion = 0;
        }

        private void SaveBodyExam()
        {
            var exam = _session.CompletedBodyExam;
            if (exam == null || exam == _writtenBodyExam || _bodyExamKey == null || _bodyExamStore == null ||
                !HasDayOneVisit || PlayerStore.Instance != _bodyExamStore) return;
            ModHelper.SetModData(DoctorMod.ModId,_bodyExamKey,exam.Encode());
            _writtenBodyExam = exam;
        }

        private static BodyPart ExamFocus(ClinicSession session, BodyPart fallback)
        {
            const double resultSweepSeconds = .55;
            double age = session.View.Time - session.BodyExamAt;
            double progress = session.BodyExamRunning ? session.BodyExamProgress :
                session.BodyExamAt >= 0 && age >= 0 && age < resultSweepSeconds ? age / resultSweepSeconds : -1;
            if (progress < 0) return fallback;
            var parts = ClinicSession.BodyExamOrder;
            int present = parts.Count - (session.VisibleLimbLoss == LimbLoss.None ? 0 : 1);
            int index = Math.Min(present-1,(int)(progress*present));
            foreach (var part in parts)
            {
                if (session.SiteAbsent(part)) continue;
                if (index-- == 0) return part;
            }
            return fallback;
        }

        private void FollowBodyExamSound(ClinicSession monitor,bool running)
        {
            var focus = monitor.BodyExamRunning ? ExamFocus(monitor,BodyPart.None) : BodyPart.None;
            int region = focus >= BodyPart.RightThigh ? 2 : focus >= BodyPart.RightUpperArm ? 1 : 0;
            // Follow the highlighted region once. A delayed frame or the post-exam review must not replay earlier passes.
            if (running && region > _examSoundRegion) _audio.AnimationCue("doctor-exam-pass");
            _examSoundRegion = region;
        }

        private string ExamIssue(bool empty, bool popup)
        {
            if (empty) return "Bed empty.";
            if (popup) return "Close the current panel to examine.";
            if (IsLesson && _lessonOperation != LessonOperation.BodyExam) return "Follow Silva's current instruction.";
            return _session.BodyExamIssue;
        }

        private void DrawBodyExamButton(ClinicSession session, string issue, Func<bool> start)
        {
            string caption = Texts.T("Body exam");
            if (ProcedureControl(ExamButton,caption,issue == null,tone:ControlTone.Assessment) && start() && session == _session)
            {
                _bodyExamReportStart = 0;
                _showEarlierBodyExam = false;
                RefreshText();
            }
            if (issue != null && ExamButton.Contains(_pointer)) _hoverReason = issue;
            if (!session.BodyExamRunning) return;
            Fill(new Rect(ExamButton.x+3,ExamButton.y+ExamButton.height-6,(ExamButton.width-6)*(float)session.BodyExamProgress,3),EcgInk);
        }

        // Reserve the visible controls and readings immediately above and beside the footer.
        // Their positions change with the rack, lesson, practice picker and open instrument.
        private void ReserveThoughtSpace(Rect rect)
        {
            if (rect.y >= HintBox.yMax || rect.yMax <= _thoughtTop || rect.xMax <= HintBox.x) return;
            if (rect.x < HintBox.xMax && rect.y < HintBox.y)
                _thoughtTop = Mathf.Max(_thoughtTop,Mathf.Min(HintBox.y,rect.yMax+4));
            if (rect.x >= HintBox.xMax && rect.yMax > HintBox.y)
                _thoughtRight = Mathf.Min(_thoughtRight,rect.x-4);
        }

        private void DrawDoctorThought(Rect box,string message,float top,float right)
        {
            if (String.IsNullOrEmpty(message)) return;
            _thoughtVoice.fontSize = _monitorCaption.fontSize;
            float HeightFor(string sentence,float width)
            {
                _thoughtCaption.text = sentence;
                return (float)Math.Ceiling(MeasureTextHeight(_thoughtVoice,_thoughtCaption,width))+8;
            }
            float needed = HeightFor(message,box.width-60);
            float bottom = box.yMax;
            float available = bottom - top;
            if (needed > available && right > box.xMax)
            {
                // Widen in the original footer row only; the room above belongs to other equipment.
                float wider = right-box.x;
                float wideNeeded = HeightFor(message,wider-60);
                if (wideNeeded <= box.height || (wider-60)*(box.height-8) > (box.width-60)*(available-8))
                {
                    box.width = wider;
                    available = box.height;
                    needed = wideNeeded;
                }
            }
            box.height = Mathf.Clamp(needed,box.height,available);
            box.y = bottom-box.height;
            bool textured = DrawWardPlate(box);
            if (!textured) Frame(box);
            Color accent = _observedCritical ? DangerInk : WarningInk;
            if (textured)
                Fill(new Rect(box.x+9,box.y+6,box.width-18,1),accent);
            else
            {
                Fill(new Rect(box.x+2,box.y+2,box.width-4,1),accent);
                Fill(new Rect(box.x+4,box.y+4,26,box.height-8),Background);
            }
            ReadableLabel(new Rect(box.x+9,box.y+4,23,box.height-8),Texts.T("Me"),_thoughtVoice);
            float center = box.y + box.height/2;
            Fill(new Rect(box.x+32,center-5,4,4),accent);
            Fill(new Rect(box.x+38,center-1,3,3),MutedInk);
            Fill(new Rect(box.x+43,center+2,2,2),MutedInk);
            Rect content = new Rect(box.x+52,box.y+4,box.width-60,box.height-8);
            if (needed > box.height)
            {
                content.width -= 57;
                if (_thoughtPageText != message || !_thoughtPageBounds.Equals(content) || _thoughtPageStyle != _thoughtVoice)
                {
                    _thoughtPageText = message;
                    _thoughtPageBounds = content;
                    _thoughtPageStyle = _thoughtVoice;
                    _thoughtPage = 0;
                    _thoughtPages.Clear();
                    SplitReadingPages(message,part => HeightFor(part,content.width) <= box.height,_thoughtPages);
                }
                var next = new Rect(content.xMax+4,box.y+(box.height-32)/2,53,32);
                if (Pressed(next,Texts.T("Me")+" · "+Texts.T("Next page"),_button,(_thoughtPage+1)+"/"+_thoughtPages.Count+" ›"))
                    _thoughtPage = (_thoughtPage+1)%_thoughtPages.Count;
                message = _thoughtPages[_thoughtPage];
            }
            else _thoughtPageText = null;
            ReadableLabel(content,message,_thoughtVoice);
        }

        private void DrawBedsideFooter(bool empty,bool active,bool popup,bool coveredWard = false)
        {
            if (ShowsTreatmentRecord)
            {
                ProcedureControl(ExamButton,Texts.T("Body exam"),false,tone:ControlTone.Assessment);
                string message = ExamButton.Contains(_pointer) ? Texts.T("This encounter has ended.") :
                    _receiptPosted && !DoctorHost.FirstCaseThoughtShowing && _session.Disposition!=VisitDisposition.Death &&
                    !string.IsNullOrEmpty(_receiptSummary) ? _receiptSummary : BedsideThought(empty);
                DrawDoctorThought(TreatmentRecordHintBox,message,TreatmentRecordHintBox.y,994);
                return;
            }
            bool gestureOwnsBedside = coveredWard && (_session.ActiveProcedure != null || _chestPadsOpen);
            if (!gestureOwnsBedside && !(InteractiveWard && (empty || _session.View.SettlementReady)))
            {
                string issue = ExamIssue(empty,popup);
                DrawBodyExamButton(_session,issue ?? (!active ? "This action is unavailable now." : null),_session.TryStartBodyExam);
            }
            if (IsLesson && _lessonOperation == LessonOperation.BodyExam && _session.BodyExamIssue == null && active && !popup)
                _lessonFocus = ExamButton;
            bool chart = _wardChartOpen && InteractiveWard;
            float top = popup ? HintBox.y : chart ? WardChartPaper.yMax+4 : _thoughtTop;
            float right = chart || !InteractiveWard && RoomBedside && LiveCare && _hoverReason != null
                ? HintBox.xMax : _thoughtRight;
            if (Workflow)
            {
                string thought=BedsideThought(false);
                if (_session.ActiveProcedure!=null || _chestPadsOpen) thought=null;
                else if (ActiveWorkNotice is string note && note.Length>0) thought=note;
                else if (WorkFlag(HideGuidance) && !_observedCritical && _session.View.Time>=_feedbackUntil)
                    thought=null;
                DrawDoctorThought(HintBox,thought,HintBox.y,HintBox.xMax);
            }
            else DrawDoctorThought(HintBox,IsLesson ? LessonThought() : BedsideThought(empty),top,right);
            if (!InteractiveWard && !HasSilvaVisit && LiveCare)
                DrawRoomSupplyControls(active && !popup && !_session.PowerNeedsIsolation);
            if (_hoverReason != null && _session.ActiveProcedure == null && !InteractiveWard)
                ReadableLabel(RoomBedside && LiveCare ? new Rect(425,650,376,45) : new Rect(231,700,226,36),
                    Texts.T(_hoverReason),_monitorCaption);
            if (LiveCare) DrawOngoingControls(active);
        }

        private static string ExamFindingText(BodyExamFinding finding)
        {
            if (finding.Absent) return Texts.T(finding.Observation ?? "");
            string injury = "";
            if ((finding.Injury & PartInjury.Bleeding) != 0 &&
                ((finding.Injury & PartInjury.Dressed) == 0 || !ClinicSession.SecondaryArmFinding(finding.Observation)))
                injury = Texts.T((finding.Injury & PartInjury.Dressed) != 0 ? "Bleeding controlled" : "Bleeding");
            if ((finding.Injury & PartInjury.Fracture) != 0)
                injury = JoinExamFindings(injury,Texts.T((finding.Injury & PartInjury.Splinted) != 0 ? "Splint in place" : "Fracture"));
            if ((finding.Injury & PartInjury.Dislocation) != 0)
                injury = JoinExamFindings(injury,Texts.T((finding.Injury & PartInjury.Reduced) != 0 ? "Joint back in place" : "Shoulder dislocation"));
            if ((finding.Injury & PartInjury.Burn) != 0 && String.IsNullOrEmpty(finding.Observation))
                injury = JoinExamFindings(injury,Texts.T("Burn"));
            string result = JoinExamFindings(Texts.T(finding.Observation ?? ""),injury);
            if (finding.SalveComfort) result = JoinExamFindings(result,Texts.T(NativeMedicine.SalveRecheck));
            return result.Length > 0 ? result : Texts.T("No abnormal finding observed.");
        }

        private static string JoinExamFindings(string first,string next) =>
            String.IsNullOrEmpty(first) ? next : String.IsNullOrEmpty(next) ? first : first + " · " + next;

        private static void DrawExamMarkers(Rect body, ClinicSession session)
        {
            if (session.BodyExamAt < 0) return;
            foreach (BodyPart part in ClinicSession.BodyExamOrder)
            {
                var mark = session.LastBodyFinding(part);
                if (session.SiteAbsent(part)) continue;
                var spot = AnatomyMap.Center(body,part,session.VisibleLimbLoss);
                Rect outer = new Rect(spot.x-4,spot.y-14,8,8);
                Fill(outer,ExamBlack);
                Fill(new Rect(outer.x+1,outer.y+1,6,6),ExamWhite);
                if (!mark.Notable) Fill(new Rect(outer.x+2,outer.y+2,4,4),ExamBlack);
                if (mark.Limited) Fill(new Rect(outer.x+1,outer.y+3,6,2),ExamBlack);
            }
        }

        private void DrawExamReport(bool active)
        {
            if (!LiveCare) return;
            if (_session.BodyExamRunning && !_bodyExamListOpen)
                ReadableLabel(new Rect(177,72,226,34),Format("Checking {0}",PartName(ExamFocus(_session,BodyPart.Head))),_monitorCaption);
            if (InteractiveWard) return;
            var current = _session.CompletedBodyExam;
            var earlier = _session.PreviousBodyExam ?? _priorBodyExam;
            var report = _showEarlierBodyExam ? earlier : current ?? earlier;
            if (report == null) return;
            var entry = new Rect(27,72,142,34);
            string entryText = Texts.T(_bodyExamListOpen ? "Body chart" : "Exam findings");
            if (Control(entry,entryText,active))
                _bodyExamListOpen = !_bodyExamListOpen;
            if (!_bodyExamListOpen) return;
            bool compare = current != null && earlier != null;
            if (compare && Control(new Rect(318,74,86,30),Texts.T(_showEarlierBodyExam ? "Latest" : "Earlier"),active))
            {
                _showEarlierBodyExam = !_showEarlierBodyExam;
                _bodyExamReportStart = 0;
                report = _showEarlierBodyExam ? earlier : current;
            }
            string age = report != current ? Format("Earlier exam · {0:0.#}s into visit",report.Time) :
                Format("Exam recorded {0}s ago",Math.Max(0,(int)(_session.View.Time - current.Time)));
            ReadableLabel(new Rect(177,72,compare ? 137 : 226,34),age,_monitorCaption);
            var panel = new Rect(25,109,386,RoomBedside ? 376 : ChartRect.yMax-116);
            Frame(panel);
            float rowY = panel.y+5;
            int index = _bodyExamReportStart;
            for (; index < ChartOrder.Length; index++)
            {
                BodyPart part = ChartOrder[index];
                string text = ChartExamRow(part,report.At(part));
                float height = Math.Max(18,MeasureTextHeight(_monitorCaption,new GUIContent(text),374)) + 2;
                if (rowY + height > panel.yMax - 30) break;
                var rect = new Rect(31,rowY,374,height);
                Fill(rect,index%2==0 ? Panel : Background);
                if (report.At(part).Absent || _session.SiteAbsent(part) || !active)
                    ReadableLabel(rect,text,_monitorCaption);
                else if (Pressed(rect,text,_monitorCaption))
                {
                    _selectedPart = part;
                    _bodyExamListOpen = false;
                }
                rowY += height;
            }
            if (_bodyExamReportStart > 0 && Control(new Rect(31,panel.yMax-26,179,23),Texts.T("Earlier sites"),active))
                _bodyExamReportStart = Math.Max(0,_bodyExamReportStart-5);
            if (index < ChartOrder.Length && Control(new Rect(225,panel.yMax-26,180,23),Texts.T("More sites"),active))
                _bodyExamReportStart += Math.Min(5,Math.Max(1,index-_bodyExamReportStart));
        }

        private static string ChartExamRow(BodyPart part,BodyExamFinding finding)
        {
            string state = finding.Notable ? ExamFindingText(finding) : Texts.T("No abnormality observed");
            if (finding.Limited) state = JoinExamFindings(Texts.T("Limited"),state);
            return PartName(part) + "  ·  " + state;
        }

        private void DrawWardChartExam(bool active)
        {
            var current = _session.CompletedBodyExam;
            var earlier = _session.PreviousBodyExam ?? _priorBodyExam;
            var report = _showEarlierBodyExam ? earlier : current ?? earlier;
            if (report == null)
            {
                ReportLabel(WardChartNotes,Texts.T("No exam findings recorded."),_wardChartNotesStyle);
                return;
            }
            bool compare = current != null && earlier != null;
            if (compare && ReportButton(new Rect(WardChartRight-109,130,109,WardControlHeight),
                Texts.T(_showEarlierBodyExam ? "Latest" : "Earlier"),active))
            {
                _showEarlierBodyExam = !_showEarlierBodyExam;
                _bodyExamReportStart = 0;
                report = _showEarlierBodyExam ? earlier : current;
            }
            string age = report != current ? Format("Earlier exam · {0:0.#}s into visit",report.Time) :
                Format("Exam recorded {0}s ago",Math.Max(0,(int)(_session.View.Time - current.Time)));
            ReportLabel(new Rect(WardChartLeft,130,compare ? WardChartWidth-119 : WardChartWidth,WardControlHeight),age,_reportBody);
            const int pageSize = 8;
            if (ReportButton(new Rect(WardChartLeft,WardListFooter,130,WardControlHeight),Texts.T("Earlier sites"),active && _bodyExamReportStart > 0))
                _bodyExamReportStart = Math.Max(0,_bodyExamReportStart-pageSize);
            if (ReportButton(new Rect(WardChartRight-130,WardListFooter,130,WardControlHeight),Texts.T("More sites"),
                active && _bodyExamReportStart+pageSize < ChartOrder.Length))
                _bodyExamReportStart += pageSize;
            for (int index = _bodyExamReportStart; index < _bodyExamReportStart+pageSize && index < ChartOrder.Length; index++)
            {
                BodyPart part = ChartOrder[index];
                var finding = report.At(part);
                string text = ChartExamRow(part,finding);
                var bounds = WardChartField(162+47*(index-_bodyExamReportStart),43);
                if (finding.Absent || _session.SiteAbsent(part) || !active || !LiveCare)
                {
                    Fill(bounds,ReportStock);
                    ReportLabel(new Rect(bounds.x+9,bounds.y,bounds.width-18,bounds.height),text,_reportFine);
                }
                else if (ReportButton(bounds,text,true,row:true))
                {
                    _selectedPart = part;
                    if (Workflow) ChooseArea(WorkArea.Site);
                    else CloseWardChart();
                }
            }
        }
    }
}
