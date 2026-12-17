using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private static readonly WardChartPage[] WorkPages = {
            WardChartPage.Overview, WardChartPage.History, WardChartPage.Findings,
            WardChartPage.Care, WardChartPage.Destination
        };
        private static readonly int[] WorkPageWidths = { 74,71,57,55,111 };
        private bool _highlightDrawn;
        private bool WorkHighlight()
        {
            if (!Workflow) return true;
            if (_highlightDrawn || WorkFlag(HideGuidance)) return false;
            _highlightDrawn=true;
            return true;
        }

        private WardChartPage ChartDestination()
        {
            if (_session.ChartDiagnosisPending) return WardChartPage.Destination;
            if (_session.ChartHistoryActionsPending) return WardChartPage.History;
            if (_session.ChartExposurePending) return WardChartPage.Exposure;
            return WardChartPage.Overview;
        }

        private void OpenWorkRecord(WardChartPage page,bool select=false)
        {
            LeaveWorkFace();
            OpenWardChart();
            _wardChartPage=page;
            _diagnosisOpen=select && _session.NeedsWorkingDiagnosis;
            _wardCarePage=0;
            _bodyExamReportStart=0;
            _showEarlierBodyExam=false;
        }

        private static readonly CriticalAction[] WorkTimers = {
            CriticalAction.TwelveLead,CriticalAction.Scan,CriticalAction.Arterial,
            CriticalAction.Repair,CriticalAction.Blood,CriticalAction.Pump
        };

        private readonly string[] _workClocks=new string[WorkTimers.Length+3];

        // Keep ongoing work below the foot of the bed. The result key at the left
        // remains free for any other operation which finishes first.
        private void DrawWorkClocks()
        {
            int count=0;
            void Timer(string label,int left)
            {
                if (left<=0) return;
                _workClocks[count++]=label+" · "+Format("{0}s",left);
            }
            Timer("NIBP",_session.CuffSeconds);
            if (_session.CardiacMarkerSamplePending) Timer(Texts.T("Chemistry"),_session.MarkerSeconds);
            if (_session.PulseSeconds>0) Timer(Texts.T("Check pulse"),_session.PulseSeconds);
            foreach(var test in WorkTimers)
            {
                int seconds=_session.MachineSeconds(test);
                if (seconds>0) Timer(Texts.T(test==CriticalAction.Pump ? "Infusing" :
                    test==CriticalAction.Blood ? "Transfusing" : CriticalCaption(test)),seconds);
            }
            if (count==0) return;
            var plate=new Rect(495,602,320,42);
            if (count==1) { DrawSingleLineStatusPlate(plate,_workClocks[0]); return; }
            if (!DrawWardPlate(plate)) Fill(plate,Background);
            int rows=count<=2 ? 1 : 2;
            int columns=(count+rows-1)/rows;
            float w=(plate.width-12)/columns;
            float h=(plate.height-4)/rows;
            for(int i=0;i<count;i++)
            {
                var area=new Rect(plate.x+8+i%columns*w,plate.y+2+i/columns*h,w-5,h);
                ReadableLabel(area,_workClocks[i],FitSingleLineStatusText(area,_workClocks[i]),fit:true);
            }
        }

        private bool _examLinkVisible;
        private void DrawWorkExamLink(Rect rect,bool active)
        {
            if (_examLinkVisible) return;
            _examLinkVisible=true;
            if (Control(rect,Texts.T("Exam findings"),active,tone:ControlTone.Navigation))
                OpenWorkRecord(WardChartPage.Findings);
        }

        private void DrawWorkProgress(bool active,ref string note,ref bool showDoseCost)
        {
            var next=new Rect(221,602,253,42);
            bool cuff=_session.CuffSeconds>0, pulse=_session.PulseSeconds>0;
            if ((cuff || pulse) && !showDoseCost) note=_attendant;
            var records=_session.CareJournal.Records;
            bool scan=_session.ScanAge>=0 && _session.ScanAge<8 && !string.IsNullOrEmpty(_session.ScanFinding);
            bool chemistry=_session.LastChemistryAt>=0 && _session.View.Time-_session.LastChemistryAt<8 &&
                (!scan || _session.LastChemistryAt>=_session.LastScanAt) && !String.IsNullOrEmpty(_session.SampleFinding);
            for(int i=records.Count-1;i>=0;i--)
            {
                var entry=records[i];
                double age=_session.View.Time-entry.Time;
                if (age>=8 || scan && entry.Time<_session.LastScanAt ||
                    chemistry && entry.Time<=_session.LastChemistryAt) break;
                // A fresh cycle supersedes only the previous reading of that kind.
                if (entry.Kind==CareRecordKind.TemperatureReading &&
                    !_session.TemperatureLive && _session.TemperaturePendingSeconds>0 ||
                    cuff && entry.Kind==CareRecordKind.CuffReading ||
                    (pulse || String.IsNullOrEmpty(_pulseFinding)) && entry.Kind==CareRecordKind.PulseCheck) continue;
                string action=entry.Kind switch {
                    CareRecordKind.Dressing => entry.SecondaryValue==1 ? "Review treatment" : "Review dressing",
                    CareRecordKind.BodyExam => "Exam findings",
                    CareRecordKind.CuffReading => "Review pressure",
                    CareRecordKind.TemperatureReading => "Review temperature",
                    CareRecordKind.MedicineDose or CareRecordKind.CompoundDose => "Review medication",
                    CareRecordKind.PulseCheck => "Review pulse",
                    CareRecordKind.ProcedureCompleted or CareRecordKind.ThermalCare or
                    CareRecordKind.DebrisRemoval => "Review treatment",
                    _ => null
                };
                if (action==null) continue;
                showDoseCost &= entry.Kind is CareRecordKind.MedicineDose or CareRecordKind.CompoundDose;
                if (entry.Kind==CareRecordKind.PulseCheck)
                    note=String.IsNullOrEmpty(_aedAdvice) ? _pulseFinding : _pulseFinding+"\n"+_aedAdvice;
                else if (!showDoseCost) note=ReviewCaption(entry);
                if (entry.Kind==CareRecordKind.BodyExam) DrawWorkExamLink(next,active);
                else if (Control(next,Texts.T(action),active,tone:ControlTone.Navigation))
                    OpenWorkRecord(WardChartPage.Care);
                return;
            }
            if (chemistry)
            {
                showDoseCost=false;
                note=Texts.T(_session.SampleFinding);
                if (Control(next,Texts.T("Chemistry result"),active,tone:ControlTone.Navigation))
                    OpenWardInstrument(WardInstrument.Diagnostics);
            }
            else if (scan)
            {
                showDoseCost=false;
                note=Texts.T(_session.ScanFinding);
                if (Control(next,Texts.T("Review scan"),active,tone:ControlTone.Navigation))
                    OpenWardInstrument(WardInstrument.Diagnostics);
            }
        }

        private void DrawWorkPages(bool active)
        {
            var pending=ChartDestination();
            float x=WardChartLeft;
            for (int i=0;i<WorkPages.Length;i++)
            {
                var tab=new Rect(x,94,WorkPageWidths[i],WardControlHeight);
                x=tab.xMax+6;
                var page=WorkPages[i];
                bool selected=page==_wardChartPage || page==WardChartPage.Findings && _wardChartPage==WardChartPage.Exposure;
                bool guide=!selected && pending!=WardChartPage.Overview && (page==pending ||
                    page==WardChartPage.Findings && pending==WardChartPage.Exposure);
                string caption=page switch {
                    WardChartPage.Overview=>"Overview", WardChartPage.History=>"Interview", WardChartPage.Findings=>"Tests",
                    WardChartPage.Care=>"Care", _=>"Dx & plan"
                };
                if (!ReportButton(tab,Texts.T(caption),active,selected,tab:true,actionReady:guide) || selected) continue;
                _wardChartPage=guide ? pending : page;
                ResetWardNotePages();
                _bodyExamReportStart=_wardCarePage=0;
                _showEarlierBodyExam=false;
            }
        }

        private string WorkIntake => String.IsNullOrWhiteSpace(_complaint) ? Texts.T(_session.WitnessText) : _complaint;
        private string RecordedDiagnosis => _session.WorkingDiagnosis==null ?
            Texts.T("No working diagnosis recorded.") :
            Format("Working diagnosis · {0}",Texts.T(_session.WorkingDiagnosis));

        // Keep what the player has actually seen above the shortlist. The record
        // is a snapshot: a new finding never rewrites an earlier examination.
        private void DrawDiagnosisContext(float bottom)
        {
            if (bottom<126) return;
            ReportLabel(WardChartField(89,36),RecordedDiagnosis,_reportBody);
            Fill(WardChartField(126,1),ReportRule);
            const float height=36;
            float y=131;
            float room=bottom-y;
            if (room<42) return;
            string intake=WorkIntake;
            // Reserve at least one result row on a full eight-choice chest chart.
            float available=room>=104 ? room-height-4 : room;
            float notes=Math.Min(available,Mathf.Clamp(WardNoteHeight(intake,WardChartWidth),42,90));
            ReportLabel(WardChartField(y,notes),intake,_wardChartNotesStyle);
            y+=notes+4;
            var journal=_session.CareJournal;
            var records=journal.Records;
            int shown=0;
            bool Room() => y+height<=bottom && shown<4;
            void Row(string text)
            {
                var row=WardChartField(y,height-2);
                Fill(row,shown++%2==0 ? ReportInset : ReportStock);
                ReportLabel(new Rect(row.x+6,row.y,row.width-12,row.height),text,_reportFine);
                y+=height;
            }
            // One slot per measurement. Preserve the complete history (including
            // both strips for comparison) in the care log, not on the shortlist.
            int seen=0;
            for (int i=records.Count-1; i>=0 && Room(); i--)
            {
                var record=records[i];
                if (record.Kind is CareRecordKind.WorkingDiagnosis or CareRecordKind.Admission
                    or CareRecordKind.CrewRequest or CareRecordKind.CrewArrival) continue;
                int flag=record.Kind switch {
                    CareRecordKind.BodyExam => 1,
                    CareRecordKind.RhythmStrip => record.Value==(int)CareStripKind.TwelveLead ? 2 : 4,
                    CareRecordKind.CuffReading => 8,
                    CareRecordKind.PulseCheck => 16,
                    CareRecordKind.TemperatureReading => 32,
                    _ => 0
                };
                if ((seen & flag)!=0) continue;
                seen|=flag;
                var exam=record.Kind==CareRecordKind.BodyExam ? journal.ExamAt(record.Ordinal) : null;
                if (exam!=null)
                {
                    // Spend the exam row on a finding before a generic "recorded"
                    // marker. Never revive an older finding after a clear recheck.
                    int before=shown;
                    foreach (var part in ChartOrder)
                    {
                        if (!Room()) break;
                        var finding=exam.At(part);
                        if (finding.Notable) Row(CaseTime(record.Time)+" · "+ChartExamRow(part,finding));
                    }
                    if (shown>before) continue;
                }
                Row(ReviewMarker(record));
            }
        }

        private void DrawWorkOverview(bool active)
        {
            // All these labels come from player-visible notes or completed observations.
            ReportLabel(WardChartField(131,32),Texts.T(WorkStage())+"   "+_clock,_reportBody);
            ReportLabel(WardChartField(168,89),WorkIntake,_wardChartNotesStyle);
            Fill(WardChartField(263,1),ReportRule);
            ReportLabel(WardChartField(269,31),RecordedDiagnosis,_reportBody);
            var records=_session.CareJournal.Records;
            if (records.Count==0) ReportLabel(WardChartField(312,47),Texts.T("No care recorded."),_reportFine);
            for (int i=0;i<3 && i<records.Count;i++)
            {
                var row=WardChartField(310+i*44,40);
                Fill(row,i%2==0 ? ReportInset : ReportStock);
                ReportLabel(new Rect(row.x+6,row.y,row.width-12,row.height),ReviewMarker(records[records.Count-1-i]),_reportFine);
            }
            DrawChartPlan(WardChartField(450,70),WardChartField(528,39),active);
        }

        private void DrawChartPlan(Rect status,Rect button,bool active)
        {
            var exit=_session.ExitDecision;
            string reason=RouteReason(exit.reason);
            string prompt=TimedWatch(reason) || !exit.busy && reason!=exit.reason ? Texts.T(reason) :
                WaitingForCrew(reason) ? Texts.T("The Medbay crew is on its way.") : CurrentDestinationText();
            ReportLabel(status,prompt,_reportBody);
            if (exit.ready || exit.staffed || exit.busy || !RoutePending(reason)) return;
            if (_wardChartPage==WardChartPage.Destination && NeedsDiagnosisLink(reason)) return;
            if (ReportButton(button,Texts.T(ExamShortcut(reason) ? "Start full exam" : "Review next step"),active))
                WorkNextStep();
        }

        private void DrawWorkDestination(bool active)
        {
            ReportLabel(WardChartField(131,39),RecordedDiagnosis,_reportBody);
            if (_session.NeedsWorkingDiagnosis &&
                ReportButton(WardChartField(176,37),Texts.T("Select diagnosis"),active,
                    actionReady:_session.ChartDiagnosisPending))
                _diagnosisOpen=true;
            DrawChartPlan(WardChartField(226,84),WardChartField(314,40),active);
            Fill(WardChartField(365,1),ReportRule);
            ReportLabel(WardChartField(372,56),VisitCostLine(),_reportFine);
            ReportLabel(WardChartField(433,80),VisitOutcomeLine(),_reportFine);
            if (ReportButton(WardChartField(526,41),Texts.T("Return to bedside"),active))
            {
                CloseWardChart();
                _workArea=WorkArea.Site;
            }
        }

        private string VisitCostLine()
        {
            if (!_shopContext) return Texts.T("Practice · no bill or reputation change.");
            if (_expense==null) return Texts.T("The fee is shown after care.");
            return Format("{0} · Costs {1} Cr · Limit {2} Cr",Texts.T(_payer ?? "Clinic patient"),ReceiptExpenses,_budget);
        }

        private string VisitOutcomeLine()
        {
            if (!_shopContext) return Texts.T("The review shows treatment and satisfaction.");
            if (_expense==null) return Texts.T("The fee is shown after care.");
            var exit=_session.ExitDecision;
            bool limited=(exit.ready || exit.staffed) && !_session.DischargeInShop && _session.LimitedHandoverQuote;
            // Positive tariffs have a known base price. Use the same ceiling as the final
            // invoice, without awarding a score or assuming any future supply purchases.
            if (_serviceBase>0)
            {
                var quote=ClinicInvoice.ScoredPayment(100,100,_payer,_serviceBase,ReceiptExpenses,_budget,limited);
                int ceiling=quote.Bonus ?? 0;
                if (!limited && ceiling==0)
                    return Format("Service {0} Cr. Costs and fees reach the limit. No room for a bonus.",quote.Fee);
                return Format(limited ? "Assessment only · Service {0} Cr · Bonus up to {1} Cr. Both are reduced for this handover." :
                    "Service {0} Cr · Satisfaction bonus up to {1} Cr after costs. Delays or harm can lower it.",quote.Fee,ceiling);
            }
            if (limited) return Texts.T("Assessment only. The fee and potential bonus are reduced.");
            if (_serviceBase==0) return Texts.T("Flat fee. Review the patient's satisfaction after care.");
            return Format("Satisfaction bonus up to {0} Cr, within the payer's limit. Avoidable delays or harm can reduce it.",
                ClinicInvoice.MaxSatisfactionBonus);
        }
    }
}
