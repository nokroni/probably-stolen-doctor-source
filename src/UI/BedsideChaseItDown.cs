using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        internal int RecordedChaseStrips => _session.ChaseFiledPriorStrips;
        internal bool RecordedChaseRecovery => _session.ChaseObservedStableAfterConversion;
        private bool _chaseReferralOpen;

        private void DrawChaseReferral(bool active)
        {
            if (!LiveCare) return;
            DrawChaseObservation(VisitStatus);
            if (Control(VisitSupportAction,Texts.T("Referring chart"),active))
            {
                OpenReferringChart();
            }
        }

        private void DrawChaseObservation(Rect bounds)
        {
            double remaining = _session.ChaseObservationRemaining;
            if (remaining > 0)
                DrawSingleLineStatusPlate(bounds,Format("Observation · {0}s",(int)System.Math.Ceiling(remaining)));
        }

        private void DrawChaseReferralPage()
        {
            var paper=Workflow ? new Rect(16,39,458,570) : new Rect(26,84,767,514);
            Frame(paper);
            Rect Field(float y,float h) => new Rect(paper.x+20,paper.y+y,paper.width-40,h);
            ReadableLabel(Field(22,43),Texts.T(CriticalCatalog.ChaseTitle),_title,fit:true);
            ReadableLabel(Field(72,36),Texts.T("Luo Ming"),_label);
            ReadableLabel(Field(116,82),Texts.T(_session.ChaseReferralEvidence),_label,fit:true);
            ReadableLabel(Field(207,73),Texts.T(_session.ChasePriorRhythms),_label,fit:true);
            ReadableLabel(Field(289,68),Texts.T(_session.ChaseChartNote),_small,fit:true);
            if (Control(Field(367,46),Texts.T("Patient chart"),_session.ChaseFiledPriorStrips > 0))
            {
                OpenCurrentStrips(CareStripKind.ReferringClinic);
                ShowReviewStrip(_session.CareJournal.Strips[_reviewStripIndex].EventOrdinal);
                return;
            }
            if (Control(Field(436,41),Texts.T("Back"),true)) _chaseReferralOpen = false;
        }
    }
}
