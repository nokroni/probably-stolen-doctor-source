using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private int _rideFinance;
        private Func<int,bool> _recordRideFinance;
        internal int RecordedRideRoute => (int)_session.CurrentRide;

        internal void ConfigureRideFinance(int selected,Func<int,bool> record)
        {
            _rideFinance = selected;
            _recordRideFinance = record;
        }

        private void DrawOneRideControl(bool active)
        {
            if (!LiveCare) return;
            if (Control(InteractiveWard ? CareNavigationBounds : new Rect(569,105,225,40),Texts.T("Transfer options"),active,tone:ControlTone.Handover))
                _chaseReferralOpen = true;
            if (!InteractiveWard && _session.RideRepeatTracingDue)
                DrawSiteFinding(new Rect(425,189,366,42),
                    Texts.T(ClinicSession.RideRepeatTracingCue),_small);
        }

        private void DrawOneRideReferralPage(bool active)
        {
            Frame(new Rect(26,84,767,514));
            ReadableLabel(new Rect(53,111,538,42),Texts.T("Transfer options"),_title);
            if (Control(new Rect(606,111,162,38),Texts.T("Back"),true)) { _chaseReferralOpen = false; return; }

            ReadableLabel(new Rect(53,170,711,36),Texts.T("Staffed ward · cardiac care on the way"),_label);
            string ward = Texts.T(_session.CurrentRide == RideRoute.StaffedWard ? "Crew called" : "Call Medbay");
            if (Control(new Rect(53,211,322,40),ward,active && _session.CurrentRide != RideRoute.StaffedWard,
                tone:ControlTone.Handover))
            {
                _session.BookOneRide(RideRoute.StaffedWard);
                _chaseReferralOpen = false;
                ShowProcedureResult();
            }
            ReadableLabel(new Rect(381,211,381,41),Texts.T("Call now if they need monitoring during the ride."),_small);

            ReadableLabel(new Rect(53,271,711,36),Texts.T("Building shuttle · east cardiac intake"),_label);
            string shuttleIssue = _session.CurrentRide == RideRoute.ApprovedShuttle ? "The approved shuttle is on its way." : _session.RideShuttleIssue();
            if (Control(new Rect(53,310,322,40),Texts.T("Book approved shuttle"),active,shuttleIssue,tone:ControlTone.Handover))
            {
                _session.BookOneRide(RideRoute.ApprovedShuttle);
                _chaseReferralOpen = false;
                ShowProcedureResult();
            }
            ReadableLabel(new Rect(381,304,381,58),Texts.T(shuttleIssue ?? "East intake can receive them. The shuttle has no monitor."),_small);

            ReadableLabel(new Rect(53,386,711,45),Texts.T(_session.RideCanDiscussPayment ?
                "The building copy shows the visit date and charge. The patient can also pay privately." : "The patient cannot discuss payment right now."),_small);
            DrawChoice(new Rect(53,435,346,47),1,Format("Building voucher · {0} Cr",ClinicInvoice.RideVoucherCap));
            DrawChoice(new Rect(419,435,346,47),2,Format("Pay privately · {0} Cr",ClinicInvoice.RideSelfPayCap));
            ReadableLabel(new Rect(53,495,711,41),Texts.T("The crew can leave while the bill is being arranged."),_small);

            void DrawChoice(Rect rect,int payer,string label)
            {
                if (Control(rect,label,active && _session.RideCanDiscussPayment && _rideFinance != payer,tone:ControlTone.Handover))
                {
                    if (!_shopContext || _recordRideFinance?.Invoke(payer) == true) _rideFinance = payer;
                }
                if (_rideFinance == payer) Fill(new Rect(rect.x+2,rect.y+rect.height-4,rect.width-4,2),EcgInk);
            }
        }
    }
}
