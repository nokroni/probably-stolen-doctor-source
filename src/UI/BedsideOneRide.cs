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
            float x=Workflow ? 34 : 192;
            Rect Field(float y,float h) => new Rect(x,y,422,h);
            Frame(new Rect(x-18,56,458,581));
            ReadableLabel(new Rect(x,71,291,42),Texts.T("Transfer options"),_title,fit:true);
            if (Control(new Rect(x+300,71,122,38),Texts.T("Back"),true)) { _chaseReferralOpen = false; return; }

            ReadableLabel(Field(124,35),Texts.T("Staffed ward · cardiac care on the way"),_label,fit:true);
            if (Workflow && _session.CurrentRide==RideRoute.None)
                ReadableLabel(Field(164,68),Texts.T("Need monitoring on the way? Use Call Medbay below."),_small,fit:true);
            else
            {
                string ward=Texts.T(_session.CurrentRide==RideRoute.StaffedWard ? "Crew called" :
                    Workflow ? "Switch to staffed transport" : "Call Medbay");
                if (Control(Field(161,37),ward,active && _session.CurrentRide!=RideRoute.StaffedWard,
                    tone:ControlTone.Handover))
                {
                    _session.BookOneRide(RideRoute.StaffedWard);
                    _chaseReferralOpen = false;
                    ShowProcedureResult();
                }
                ReadableLabel(Field(200,46),Texts.T("Call now if they need monitoring during the ride."),_small,fit:true);
            }

            Fill(Field(250,1),Grid);
            ReadableLabel(Field(258,36),Texts.T("Building shuttle · east cardiac intake"),_label,fit:true);
            string shuttleIssue=ShuttleBooked ? (_session.CriticalCrewSeconds>0 ? "The approved shuttle is on its way." :
                "Shuttle at the door") : _session.RideShuttleIssue();
            if (Control(Field(297,40),Texts.T("Book approved shuttle"),active,shuttleIssue,tone:ControlTone.Handover))
            {
                _session.BookOneRide(RideRoute.ApprovedShuttle);
                _chaseReferralOpen = false;
                ShowProcedureResult();
            }
            ReadableLabel(Field(341,58),Texts.T(shuttleIssue ?? "East intake can receive them. The shuttle has no monitor."),_small,fit:true);

            Fill(Field(404,1),Grid);
            ReadableLabel(Field(412,63),Texts.T(_session.RideCanDiscussPayment ?
                "The building copy shows the visit date and charge. The patient can also pay privately." : "The patient cannot discuss payment right now."),_small,fit:true);
            DrawChoice(Field(479,39),1,Format("Building voucher · {0} Cr",ClinicInvoice.RideVoucherCap));
            DrawChoice(Field(525,39),2,Format("Pay privately · {0} Cr",ClinicInvoice.RideSelfPayCap));
            ReadableLabel(Field(568,57),Texts.T("The crew can leave while the bill is being arranged."),_small,fit:true);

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
