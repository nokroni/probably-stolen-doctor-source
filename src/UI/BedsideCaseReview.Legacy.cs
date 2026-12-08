using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private string LegacyReviewTitle(ClinicCareJournal report) => report.LegacyDay > 0 ?
            Format("Older case · day {0}",report.LegacyDay) : Texts.T(report.Title);

        private void DrawLegacyCase()
        {
            var report=_reviewJournal;
            Fill(new Rect(45,104,1180,248),ReportInset);
            Fill(new Rect(45,104,4,248),ReportLaneInk[0]);
            ReportLabel(new Rect(61,124,1150,42),Texts.T("Timeline unavailable."),_reportTitle);
            if (report.Disposition != VisitDisposition.Unknown)
                ReportLabel(new Rect(61,180,1150,40),Texts.T(DispositionCaption(report.Disposition)),_reportBody);
            if (report.LegacyPressure is CareRecord pressure)
                ReportLabel(new Rect(61,237,760,40),Format("Filed cuff at {0} · {1}/{2}",CaseTime(pressure.Time),
                    (int)pressure.Value,(int)pressure.SecondaryValue),_reportBody);
            if (report.Strips.Count > 0 && ReportButton(new Rect(870,233,330,45),Format("Rhythm strips · {0}",report.Strips.Count),true))
                ShowReviewStrip(0);
        }
    }
}
