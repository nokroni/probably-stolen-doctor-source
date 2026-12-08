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
                _session.ReadChaseReferral();
                _chaseReferralOpen = true;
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
            Frame(new Rect(26,84,767,514));
            ReadableLabel(new Rect(53,111,707,42),CriticalCatalog.ChaseTitle,_title);
            ReadableLabel(new Rect(53,163,707,36),Texts.T("Luo Ming"),_label);
            ReadableLabel(new Rect(53,208,707,57),Texts.T(_session.ChaseReferralEvidence),_label);
            ReadableLabel(new Rect(53,267,707,48),Texts.T(_session.ChasePriorRhythms),_label);
            ReadableLabel(new Rect(53,318,707,49),Texts.T(_session.ChaseChartNote),_small);
            if (Control(new Rect(53,387,346,46),Texts.T("Patient chart"),_session.ChaseFiledPriorStrips > 0))
            {
                OpenCurrentStrips(CareStripKind.ReferringClinic);
                ShowReviewStrip(_session.CareJournal.Strips[_reviewStripIndex].EventOrdinal);
                return;
            }
            if (Control(new Rect(561,531,207,41),Texts.T("Back"),true)) _chaseReferralOpen = false;
        }
    }
}
