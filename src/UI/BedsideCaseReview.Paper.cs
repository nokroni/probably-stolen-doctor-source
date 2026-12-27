using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private static readonly Color ReportInk = PaperColor(43,37,34);
        private static readonly Color ReportFaintInk = PaperColor(90,66,55);
        private static readonly Color ReportStock = PaperColor(224,210,174);
        private static readonly Color ReportRule = PaperColor(173,153,116);
        private static readonly Color ReportInset = PaperColor(211,195,157);
        private static readonly Color ReportHover = PaperColor(236,224,190);
        private static readonly Color[] ReportLaneInk =
        {
            PaperColor(56,94,99),PaperColor(73,104,74),PaperColor(137,95,45),PaperColor(113,59,51)
        };

        private Texture2D _reportStockTexture;
        private GUIStyle _reportSymptom, _reportTime, _reportTitle, _reportBody, _reportSmall, _reportFine, _reportButton, _reportDisabled, _reportRow, _reportTab;
        private readonly GUIContent _reportText = new GUIContent();

        private static Color PaperColor(int red,int green,int blue) => new Color(red/255f,green/255f,blue/255f,1);

        private void CreateReportStyles()
        {
            _reportTitle = ReportStyle(_title,ReportInk,TextAnchor.MiddleLeft);
            _reportBody = ReportStyle(_label,ReportInk,TextAnchor.MiddleLeft);
            _reportSmall = ReportStyle(_small,ReportFaintInk,TextAnchor.MiddleLeft);
            _reportSymptom = ReportStyle(_small,ReportInk,TextAnchor.MiddleLeft);
            _reportSymptom.fontStyle = FontStyle.Bold;
            _reportTime = ReportStyle(_monitorCaption,ReportInk,TextAnchor.MiddleLeft);
            _reportTime.fontStyle = FontStyle.Bold;
            _reportFine = ReportStyle(_monitorCaption,ReportFaintInk,TextAnchor.MiddleLeft);
            _reportButton = ReportStyle(_button,ReportInk,TextAnchor.MiddleCenter);
            _reportDisabled = ReportStyle(_button,ReportFaintInk,TextAnchor.MiddleCenter);
            _reportRow = ReportStyle(_label,ReportInk,TextAnchor.MiddleLeft);
            _reportRow.padding = new RectOffset(14,14,0,0);
            _reportButton.normal.background = _reportButton.hover.background =
                _reportButton.focused.background = _reportButton.active.background = null;
            _reportTab = ReportStyle(_reportButton,ReportInk,TextAnchor.MiddleCenter);
            _reportTab.fontSize = 15;
            _reportTab.wordWrap = false;
        }

        private static GUIStyle ReportStyle(GUIStyle basis,Color ink,TextAnchor anchor)
        {
            var result = new GUIStyle(basis) { alignment = anchor };
            result.normal.textColor = result.hover.textColor = result.focused.textColor = result.active.textColor = ink;
            return result;
        }

        private void DrawReportPaper(Rect paper)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (_reportStockTexture == null)
            {
                foreach (var mod in ModLoader.Mods)
                {
                    if (mod.Manifest?.ID != DoctorMod.ModId || mod.Sprites == null) continue;
                    if (mod.Sprites.TryGetValue("doctor_case_paper",out var stock) && stock?.texture != null)
                    {
                        _reportStockTexture = stock.texture;
                        _reportStockTexture.filterMode = FilterMode.Point;
                    }
                    break;
                }
            }
            Fill(new Rect(paper.x+3,paper.y+4,paper.width,paper.height),Background);
            Fill(paper,ReportStock);
            if (_reportStockTexture != null)
                GUI.DrawTextureWithTexCoords(paper,_reportStockTexture,
                    new Rect(0,0,paper.width/(_reportStockTexture.width*2f),paper.height/(_reportStockTexture.height*2f)));
            Fill(new Rect(paper.x,paper.yMax-2,paper.width,2),ReportRule);
        }

        private bool ReportButton(Rect rect,string label,bool enabled,bool selected = false,
            string visibleCaption = null,bool row = false,bool tab = false,bool actionReady = false)
        {
            enabled &= GUI.enabled;
            string caption = visibleCaption ?? label;
            if (HasTextButtonFace(caption)) DrawControlFace(rect,ControlTone.Paper,enabled,_pointer,selected && !tab);
            bool hover = enabled && rect.Contains(_pointer) && GUIUtility.hotControl == 0;
            float inset = Mathf.Min(row ? 12f : 5f,rect.width*.15f);
            float weight = selected ? 2f : 1f;
            if (enabled || selected)
                Fill(new Rect(rect.x+inset,rect.yMax-weight-2,rect.width-2*inset,weight),
                    selected || hover ? ReportInk : ReportRule);
            if (enabled && actionReady && Event.current.type == EventType.Repaint && WorkHighlight())
            {
                DrawWardOutline(new Rect(rect.x-1,rect.y-1,rect.width+2,rect.height+2),ReportInk,4);
                DrawWardOutline(rect,BedsideHighlightInk,2);
                Fill(new Rect(rect.x+2,rect.y+2,3,rect.height-4),BedsideHighlightInk);
            }
            if (enabled) return Pressed(rect,label,tab ? _reportTab : row ? _reportRow : _reportButton,visibleCaption,
                tone:null,cue:tab && selected ? null : BedsideAudio.PaperTouch);
            _typography.ButtonLabel(rect,caption,_reportDisabled,_chinese,outline:ExamSlipCrosses(rect));
            Observe(rect,"button",label,false);
            return false;
        }

        private void ReportLabel(Rect rect,string label,GUIStyle style)
        {
            if (string.IsNullOrEmpty(label)) return;
            _reportText.text = label;
            int size = style.fontSize;
            while (style.fontSize > 13 && MeasureTextHeight(style,_reportText,rect.width) > rect.height)
                style.fontSize--;
            ReadableLabel(rect,label,style);
            style.fontSize = size;
        }

        private string PaymentCaption(string payer,int paid) =>
            Format("{0} · {1} Credits",Texts.T(payer ?? ""),paid).TrimStart(' ','·');

        private string PaymentCaption(string payer,int paid,int? bonus) =>
            bonus.HasValue ? Format("{0} · {1} Credits incl. {2} satisfaction bonus",Texts.T(payer ?? ""),paid,bonus.Value).TrimStart(' ','·') :
            PaymentCaption(payer,paid);

        private string InvoiceBreakdown(int? fee,int? supplies,int equipment,int? budget,int paid) =>
            Format("Fee {0} · Supplies {1} · Procedures {2} · Budget {3} · Paid {4}",
                (object)fee ?? "—",(object)supplies ?? "—",equipment,(object)budget ?? "—",paid);

        private void DrawReceiptSummary(Rect area,VisitDisposition disposition,string payment,string breakdown)
        {
            string outcome = disposition == VisitDisposition.Unknown ? "Treatment record" : DispositionCaption(disposition);
            ReportLabel(new Rect(area.x,area.y,area.width,30),Texts.T(outcome),_reportTitle);
            ReportLabel(new Rect(area.x,area.y+28,area.width,23),payment,_reportBody);
            ReportLabel(new Rect(area.x,area.y+51,area.width,35),breakdown,_reportFine);
        }

        private void DrawArchivedReceipt(ClinicCareArchive.PostedInvoice bill)
        {
            ReportLabel(new Rect(61,104,1150,43),Format(bill.Heading,bill.Day,bill.VisitNumber),_reportTitle);
            Fill(new Rect(46,164,1180,252),ReportInset);
            Fill(new Rect(46,164,4,252),ReportLaneInk[3]);
            string breakdown = InvoiceBreakdown(bill.Fee,bill.Supplies,bill.Equipment,bill.Budget,bill.Paid);
            if (bill.Fee > 0 && bill.SatisfactionBonus is int paidBonus && _reviewJournal.ReviewSatisfactionScore is int score)
            {
                int earned = ClinicInvoice.EarnedBonus(score,bill.AssessmentOnly);
                if (earned > paidBonus)
                    ReportLabel(new Rect(619,322,580,35),Format("Budget limit: bonus earned {0}, paid {1}",earned,paidBonus),_reportFine);
            }
            DrawReceiptSummary(new Rect(65,183,1141,86),_reviewJournal.Disposition,PaymentCaption(bill.Payer,bill.Paid,bill.SatisfactionBonus),breakdown);
            ReportLabel(new Rect(65,282,1141,35),Format("Total charge · {0} Credits",bill.Total)+(bill.Aid>0 ? " · "+Format("Fund paid {0}",bill.Aid) : ""),_reportBody);
            ReportLabel(new Rect(65,322,1141,35),Format("Clinic covers {0}",bill.Uncovered),_reportBody);
            if (bill.AssessmentOnly && bill.Fee > 0)
                ReportLabel(new Rect(65,366,1141,35),Texts.T("Assessment and transfer fee"),_reportFine);
            else if (!bill.Fee.HasValue || !bill.Supplies.HasValue || !bill.Budget.HasValue)
                ReportLabel(new Rect(65,366,1141,35),Texts.T("A dash marks a detail missing from this receipt."),_reportFine);
        }

        private string _receiptSummary;
        private void DrawTreatmentReceipt(ClinicView view)
        {
            DrawReportPaper(new Rect(11,602,1258,94));
            Fill(new Rect(20,610,4,77),ReportLaneInk[3]);
            int expenses = ReceiptExpenses;
            var settlement = ClinicInvoice.ScoredPayment(view.FeeCredits,view.SatisfactionScore,_payer,
                _serviceBase,expenses,_budget,_session.AssessmentOnlyHandover);
            int grant=AidPaid(settlement.Fee,_expense?.Invoke() ?? 0);
            int paid = _expense == null ? view.FeeCredits : settlement.Paid+grant;
            string payment = _receiptPosted ? PaymentCaption(_payer,paid,_expense == null ? null : settlement.Bonus) : Texts.T("Settling the bill…");
            DrawReceiptSummary(new Rect(33,607,560,86),_session.Disposition,payment,_receiptPosted ? _receipt : null);

            Fill(new Rect(604,612,1,74),ReportRule);
            string note = Texts.T(view.SettlementNote);
            if (_session.WardMovedAt >= 0 && view.Stage == ClinicStage.HandedOver)
                note = Format("Cot BP {0}/{1} · {2:00}:{3:00}",(int)view.Systolic.Value,(int)view.Diastolic.Value,
                    (int)view.Systolic.LastUpdated/60,(int)view.Systolic.LastUpdated%60);
            if (_session.WaterSampleFiled) note += "\n" + Texts.T("Medbay received the water test result with the chart.");
            ReportLabel(new Rect(616,607,426,43),note,_reportSmall);

            string details = _billItems?.Invoke();
            if (grant>0) details=JoinExamFindings(Format("Fund paid {0}",grant),details);
            if (_session.CardiologyConsultBilled)
                details = JoinExamFindings(Texts.T("Cardiology consult · 18 Credits"),details);
            if (_session.AssessmentOnlyHandover && settlement.Fee > 0)
                details = JoinExamFindings(Texts.T("Assessment and transfer fee"),details);
            int uncovered = settlement.Fee + expenses + settlement.Bonus.GetValueOrDefault() - paid;
            if (_expense != null && uncovered > 0)
                details = JoinExamFindings(Format("Clinic covers {0}",uncovered),details);
            ReportLabel(new Rect(616,652,426,38),details ?? "",_reportFine);
            if (_session.Disposition != VisitDisposition.Unknown &&
                ReportButton(new Rect(1058,610,191,37),Texts.T("Case review"),true))
                OpenCareReview(_session.CareJournal);
            if (_receiptPosted)
                ReportLabel(new Rect(1058,649,191,23),_receiptStanding?.Invoke(),_reportFine);
            if (_expense != null && view.FeeCredits > 0)
                ReportLabel(new Rect(1058,671,191,22),Format("Satisfaction {0}/100",view.SatisfactionScore),_reportFine);
            _receiptSummary=null;
            if (_receiptPosted && _expense!=null)
            {
                int gap=Math.Max(0,settlement.Fee+expenses+settlement.Bonus.GetValueOrDefault()-paid);
                string line=Format("Patient or payer {0} · fund {1} · uncovered {2}",settlement.Paid,grant,gap);
                if (_session.BleedKind!=ReturnBleed.None && _session.BleedPhase>=BleedStep.Examine && _session.BleedPhase!=BleedStep.Prevented)
                    line+=" · "+Format("Main menu practice B{0}",_session.BleedPractice);
                else if (ReturnAgreed && RecoveryDate>0) line+=" · "+Format("Booked · day {0}",RecoveryDate);
                else if (_patientSeed==ClinicSession.CourierWoundSeed) line+=" · "+Texts.T("The courier brought the dressing. Your stock is intact.");
                else if (view.SatisfactionScore==100 && settlement.Bonus==0 && paid>=_budget)
                    line+=" · "+Texts.T("Full marks. No budget left for a bonus.");
                int day=StoreStation.Instance?.dayCounter ?? 0;
                string news=DoctorNightDesk.OtherPatient(day) ?? DoctorHost.ShiftNote("scar",day) ?? DoctorHost.ShiftNote("freight",day);
                if (!string.IsNullOrEmpty(news) && _session.BleedKind==ReturnBleed.None && !ReturnAgreed)
                    line+=" · "+Texts.T(news);
                _receiptSummary=line;
            }
            if (_receiptPosted && Control(new Rect(1009,699,240,38),Texts.T("Return to counter"),ControlsAvailable && !Paused))
                Visible = false;
        }
    }
}
