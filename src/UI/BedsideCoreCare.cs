using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private void DrawCoreIndicator(Rect chart, LimbLoss loss)
        {
            if (_session.LastCoreLatch < 0) return;
            double age = _session.WaveformTime - _session.LastCoreLatch;
            if (age < 0 || age > .65) return;
            Vector2 point = AnatomyMap.Center(chart,_session.LastCoreSite,loss);
            float offset = age < .2 ? 13 : 17;
            for (int dx=-1;dx<=1;dx+=2)
            for (int dy=-1;dy<=1;dy+=2)
            {
                float x = point.x + dx*offset, y = point.y + dy*offset;
                Fill(new Rect(x-(dx>0 ? 5 : 0),y,6,2),ExamWhite);
                Fill(new Rect(x,y-(dy>0 ? 5 : 0),2,6),ExamWhite);
            }
        }

        private bool DrawCoreSite(bool active,string clue,PartInjury injury)
        {
            bool rod = _selectedPart == _session.CoreSourceSite && (_session.ShowCoreCapture || _session.RodCaptured);
            bool finger = _selectedPart == BodyPart.LeftHand && _session.FingerReplantVisit;
            if (!rod && !finger) return false;
            bool dressed = (injury & PartInjury.Dressed) != 0;
            if (rod && _session.RodCaptured)
            {
                if (_session.NeedsRodSeal && dressed) clue = "Dressing on. The wound still needs closure.";
                else if (!_session.SecondWorkOrderVisit)
                    clue = _session.NeedsRodSeal ? ClinicSession.RodCapturedCue : ClinicSession.RodSealedCue;
            }
            ReadableLabel(WardSiteField(new Rect(425,293,368,60)),CriticalSiteFinding(clue),_small);
            if ((injury & (PartInjury.Bleeding | PartInjury.Dressed)) == PartInjury.Bleeding)
                DrawBleedingCare(WardSiteField(new Rect(425,355,368,36)),active);
            var component = WardSiteField(new Rect(425,402,368,40));
            if (rod)
            {
                if (_session.ShowCoreCapture)
                {
                    DrawCoreControl(component,CriticalAction.CoreCapture,ClinicSession.CaptureCaption,active);
                    if (_session.LocalProcedure(_selectedPart) == CriticalAction.SecureFragment)
                        DrawCoreControl(WardSiteField(new Rect(425,448,368,38)),CriticalAction.SecureFragment,"Secure fragment",active);
                }
                else if (_session.ShowCoreSeal)
                {
                    DrawCoreControl(component,CriticalAction.CoreSeal,ClinicSession.CoreSealCaption,active);
                    var note = WardSiteField(new Rect(425,445,368,24));
                    if (!dressed)
                    {
                        ReadableLabel(note,Texts.T("Dress the wound before transfer."),_monitorCaption);
                        note.y += note.height;
                    }
                    string report = _session.SecondWorkOrderVisit ?
                        "Tell the crew the metal is out." : "Tell the crew the rod is out.";
                    ReadableLabel(note,Texts.T(report),_monitorCaption);
                }
            }
            else if (!_session.FingerConsent)
                DrawCoreControl(component,CriticalAction.ConfirmFingerConsent,ClinicSession.FingerConsentCaption,active);
            else if (!_session.FingerSeated)
                DrawCoreControl(component,CriticalAction.CoreReplant,ClinicSession.CoreReplantCaption,active);
            else
                DrawCoreControl(component,CriticalAction.CheckDigitFlow,ClinicSession.DigitFlowCaption,active);
            if (finger && !_session.FingerSeated)
                ReadableLabel(WardSiteField(new Rect(425,445,368,44)),Texts.T("For transfer, dress the hand and send the tissue cassette with the crew."),_monitorCaption);
            return true;
        }

        private void DrawFingerCareShortcut(bool active)
        {
            if (_selectedPart != BodyPart.LeftHand &&
                Control(CareNavigationBounds,Texts.T("Go to left hand"),active))
            {
                CloseAccessoryFace();
                _selectedPart = BodyPart.LeftHand;
            }
        }

        private void DrawCoreControl(Rect rect,CriticalAction action,string caption,bool active)
        {
            string key = ClinicSession.StockFor(action);
            string issue = CriticalEquipmentIssue(action) ?? _session.CriticalActionIssue(action,_selectedPart);
            if (issue == null && key != null && !CriticalStock(key))
                issue = action == CriticalAction.CoreCapture ? "A sealed capture cassette is required." :
                    action == CriticalAction.CoreReplant ? "A sterile finger coupler is required." : "A sterile kit is required for the seal.";
            GameItem pack = null;
            int price = -1;
            if (issue == null && key != null && HasDayOneVisit)
            {
                var lots = MedicineLots(key);
                if (lots != null && lots.Count > 0)
                {
                    pack = lots[0].Pack;
                    price = lots[0].Price;
                }
            }
            string label = price >= 0 ? Format("{0} · {1} Cr",Texts.T(caption),price) : Texts.T(caption);
            if (ProcedureControl(rect,label,active,issue,tone:ProcedureTone(action))) RunCritical(action,pack,price);
        }
    }
}
