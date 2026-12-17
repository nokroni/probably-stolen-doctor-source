using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private static readonly Color FindingsRed = new Color(.98f,.53f,.48f,1f);
        private static readonly Color FindingsYellow = new Color(.97f,.80f,.48f,1f);
        private static readonly Color FindingsGreen = new Color(.66f,.90f,.72f,1f);

        private static readonly FindingStatus[] FindingPriority =
            { FindingStatus.Blocking, FindingStatus.FollowUp, FindingStatus.Corrected };

        private const float FindingsLeft = 433, FindingsRight = 799;
        private static readonly Rect FindingsBesidePanel = new Rect(825,484,435,0);

        private Rect BedsideFindingsRail(float left)
        {
            // Keep all three columns of action targets and the bedside findings disjoint.
            if (Workflow) left = Mathf.Max(left,483);
            return new Rect(left,WardUpright ? 100 : 112,FindingsRight-left,0);
        }

        private void DrawBedsideFindings(float left = FindingsLeft) => DrawBedsideFindings(BedsideFindingsRail(left));

        private void DrawCalendarPrep()
        {
            if (string.IsNullOrEmpty(_calendarPrepNotice)) return;
            if (InteractiveWard && _calendarForecast.Devices.Length>0)
            {
                DrawPrepChecklist();
                return;
            }
            var plate = BedsideFindingsRail(FindingsLeft);
            string text = Texts.T("Clinic prep") + "\n" + _calendarPrepNotice;
            _statusCaption.text = text;
            _statusLine.fontSize = _small.fontSize;
            plate.height = (float)System.Math.Ceiling(MeasureTextHeight(_statusLine,_statusCaption,StatusPlateTextBounds(plate).width)) + 8;
            DrawStatusPlate(plate,text,_statusLine,Edge);
        }

        private void DrawBedsideFindings(Rect rail)
        {
            var findings = _session.BedsideFindings;
            if (!InteractiveWard || !LiveCare || findings.Count == 0 || IsLesson) return;
            const float gap = 6;
            float width = (rail.width-gap)*.5f;
            int capacity = WardUpright ? 4 : 8;
            int shown = 0;
            foreach (var priority in FindingPriority)
                foreach (var item in findings)
                {
                    if (item.Status != priority || shown == capacity) continue;
                    float progress = Mathf.Clamp01((float)(_session.View.Time - item.ChangedAt) / .22f);
                    float rise = 7 * (1 - progress) * (1 - progress);
                    int column = shown % 2, row = shown / 2;
                    var area = new Rect(rail.x+column*(width+gap),rail.y+row*28+rise,width,25);
                    DrawBedsideFinding(area,item,progress);
                    shown++;
                }
            if (findings.Count > shown)
                ReadableLabel(new Rect(rail.x+8,rail.y+capacity/2*28+4,rail.width-16,17),
                    Format("+{0} more findings",findings.Count-shown),_small,fit:true);
        }

        private static string FindingCaption(CaseSymptom kind) => kind switch
            {
                CaseSymptom.PEA => "PEA",
                CaseSymptom.NoSpontaneousBreathing => "Apnea",
                _ => new CaseSymptomInterval(kind,0,0,default).KindLabel
            };

        private void DrawBedsideFinding(Rect area,BedsideFinding item,float progress)
        {
            Color ink = item.Status == FindingStatus.Blocking ? FindingsRed :
                item.Status == FindingStatus.FollowUp ? FindingsYellow : FindingsGreen;
            Fill(area,new Color(.095f,.12f,.108f,.97f));
            Fill(new Rect(area.x,area.y,3,area.height),ink);
            if (progress < 1)
                Fill(new Rect(area.x+3,area.y,area.width-3,area.height),new Color(ink.r,ink.g,ink.b,.20f*(1-progress)));
            string label = FindingCaption(item.Kind);
            _statusLine.fontSize = _small.fontSize;
            ReadableLabel(new Rect(area.x+8,area.y+2,area.width-29,area.height-4),Texts.T(label),_statusLine,fit:true);
            // Hand-painted marks remain legible with the dialogue font in either language.
            float x=area.xMax-18, y=area.y+8;
            if (item.Status == FindingStatus.Corrected)
            {
                Fill(new Rect(x,y+4,3,3),ink);
                Fill(new Rect(x+2,y+6,3,2),ink);
                for (int i=0;i<6;i++) Fill(new Rect(x+4+i,y+6-i,2,2),ink);
            }
            else if (item.Status == FindingStatus.Blocking)
            {
                Fill(new Rect(x+4,y,3,6),ink);
                Fill(new Rect(x+4,y+8,3,2),ink);
            }
            else
                Fill(new Rect(x+3,y+4,5,3),ink);
        }
    }
}
