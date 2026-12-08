using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        public int SecondWorkOrderReport => _session.WorkOrderReport;
        private int WorkOrderChartRows => _session.WorkOrderReport == 0 ? 3 : 2;

        private void DrawWorkOrderGarmentMarker(Rect chart)
        {
            if (!_session.SecondWorkOrderVisit || _session.WorkOrderJacketOpen || _session.View.Stage == ClinicStage.AwaitingAdmission)
                return;
            Vector2 center = AnatomyMap.Center(chart,BodyPart.Chest);
            var patch = new Rect(center.x-23,center.y-10,16,17);
            Fill(patch,ExamBlack);
            for (int i=0;i<5;i++)
                Fill(new Rect(patch.x+2+i*2,patch.y+3+i*2,4,2),ExamWhite);
            Fill(new Rect(patch.x+11,patch.y+6,3,7),ExamWhite);
        }

        private void DrawWorkOrderClerk(bool active,Rect? paperTarget)
        {
            if (_session.WorkOrderWitnessRead) return;
            const CriticalAction action = CriticalAction.WorkOrderWitness;
            if (HistoryControl(new Rect(611,105,184,40),Texts.T(ClinicSession.WorkOrderAskCaption),active,
                _session.CriticalActionIssue(action,BodyPart.None),paperTarget,actionReady:paperTarget.HasValue && _session.ChartWorkOrderActionPending(action)))
            {
                RunCritical(action);
                _selectedPart = BodyPart.None;
            }
        }

        private string WorkOrderHistory()
        {
            string account = _session.WorkOrderWitnessRead ? Texts.T(ClinicSession.WorkOrderClerkAccount) : _complaint;
            if (!_session.WorkOrderWitnessRead && _session.TransferContext is string context)
                account += "\n\n" + Texts.T(context);
            return account;
        }

        private void DrawWorkOrderNotes(bool active,float? paperY = null)
        {
            bool paper = paperY.HasValue;
            float y = paperY.GetValueOrDefault();
            if (!paper) ReadableLabel(new Rect(425,292,368,104),WorkOrderHistory(),_monitorCaption);
            DrawReportAction(paper ? WardChartField(y,WardControlHeight) : new Rect(425,400,368,38),
                CriticalAction.WorkOrderCompare,ClinicSession.WorkOrderCompareCaption);
            if (_session.WorkOrderReport == 0)
            {
                if (paper)
                {
                    string readiness = _session.CriticalActionIssue(CriticalAction.WorkOrderFacts,BodyPart.None);
                    string choice = readiness ?? (_session.WorkOrderWitnessRead ? "Choose what to send with the patient." :
                        "Ask what the clerk saw before signing.");
                    ReportLabel(WardChartField(y+WardActionPitch,WardControlHeight),Texts.T(choice),_reportFine);
                }
                float choicesY = y+2*WardActionPitch;
                DrawReportAction(paper ? new Rect(WardChartLeft,choicesY,191,WardControlHeight) : new Rect(425,448,181,41),
                    CriticalAction.WorkOrderFacts,ClinicSession.WorkOrderFactsCaption);
                DrawReportAction(paper ? new Rect(WardChartRight-191,choicesY,191,WardControlHeight) : new Rect(611,448,182,41),
                    CriticalAction.WorkOrderSign,ClinicSession.WorkOrderSignCaption);
            }
            else
            {
                string report = _session.WorkOrderReport == 2 ? "The employer's copy is signed." : "Only the medical findings go with the crew.";
                if (paper) ReportLabel(WardChartField(y+WardActionPitch,WardControlHeight),Texts.T(report),_reportBody);
                else ReadableLabel(new Rect(425,443,368,45),Texts.T(report),_monitorCaption);
            }

            void DrawReportAction(Rect bounds,CriticalAction action,string caption)
            {
                if (!paper) DrawCoreControl(bounds,action,caption,active);
                else if (HistoryControl(bounds,Texts.T(caption),active,_session.CriticalActionIssue(action,BodyPart.None),
                    paperTarget:bounds,actionReady:_session.ChartWorkOrderActionPending(action))) RunCritical(action);
            }
        }

        private bool DrawWorkOrderSite(string clue,PartInjury injury,bool active)
        {
            if (!_session.SecondWorkOrderVisit) return false;
            if (_selectedPart == BodyPart.Chest)
            {
                DrawSiteFinding(WardSiteField(new Rect(425,291,368,71)),Texts.T(clue),_small);
                if (!_session.WorkOrderJacketOpen)
                    DrawCoreControl(WardSiteField(new Rect(425,369,368,39)),CriticalAction.WorkOrderJacket,ClinicSession.WorkOrderJacketCaption,active);
                else
                {
                    if (!_session.WorkOrderChestScanned) DrawGuidedInstrument(WardSiteField(new Rect(425,368,368,37)),CriticalAction.Scan,active);
                    if (!DrawBedsideChestDrain(WardSiteField(new Rect(425,411,368,40)),active,
                        scanAlreadyOffered:!_session.WorkOrderChestScanned)) DrawCriticalProcedure(active);
                }
                return true;
            }
            if (_selectedPart != BodyPart.LeftThigh) return false;
            if (DrawCoreSite(active,clue,injury)) return true;
            string description = !_session.WorkOrderThighObserved ? ClinicSession.WorkOrderThighCue :
                _session.WorkOrderThighFragment && _session.WorkOrderThighScanned ? _session.WorkOrderThighScan() : clue;
            DrawSiteFinding(WardSiteField(new Rect(425,293,368,62)),Texts.T(description),_small);
            var treatment=WardSiteField(new Rect(425,365,368,39));
            if (_session.LocalProcedure(BodyPart.LeftThigh) == CriticalAction.SecureFragment)
                DrawCoreControl(treatment,CriticalAction.SecureFragment,"Secure fragment",active);
            else if ((injury & (PartInjury.Bleeding | PartInjury.Dressed)) == PartInjury.Bleeding)
                DrawBleedingCare(treatment,active);
            if (_session.WorkOrderThighObserved && _session.WorkOrderThighFragment && !_session.WorkOrderThighScanned)
                DrawGuidedInstrument(WardSiteField(new Rect(425,412,368,39)),CriticalAction.Scan,active);
            return true;
        }

        private void DrawWorkOrderShortcut(bool active)
        {
            var rect = CareNavigationBounds;
            if (_session.WorkOrderNeedsChest)
            {
                MoveTo(BodyPart.Chest,"Go to chest");
                return;
            }
            if (_session.WorkOrderNeedsPressure)
            {
                DrawGuidedCuff(rect,active);
                return;
            }
            if (_session.WorkOrderNeedsThigh && _selectedPart != BodyPart.LeftThigh)
            {
                MoveTo(BodyPart.LeftThigh,"Go to left thigh");
                return;
            }
            if (!_session.ChartWorkOrderActionPending(CriticalAction.WorkOrderFacts)) return;
            if (!InteractiveWard)
            {
                MoveTo(BodyPart.None,"Open handover record");
                return;
            }
            if (Control(rect,Texts.T("Open handover record"),active)) OpenWardChart();

            void MoveTo(BodyPart site,string label)
            {
                if (_selectedPart != site && Control(rect,Texts.T(label),active))
                {
                    CloseAccessoryFace();
                    _selectedPart = site;
                }
            }
        }
    }
}
