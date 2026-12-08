using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        public int RecordedRevolutionWardReport => (int)_session.RevolutionTransferReport;

        private void DrawRevolutionCompanionShortcut(bool active)
        {
            var rect = CareNavigationBounds;
            if (_session.DressingsRemaining > 0)
            {
                if (_selectedPart != BodyPart.LeftThigh && Control(rect,Texts.T("Go to left thigh"),active))
                {
                    CloseAccessoryFace();
                    _selectedPart = BodyPart.LeftThigh;
                }
                return;
            }
            if (_session.RevolutionCompanionNeedsPressure)
            {
                DrawGuidedCuff(rect,active);
                return;
            }
            if (_session.RevolutionBloodAvailable && _selectedPart != BodyPart.LeftForearm &&
                _selectedPart != BodyPart.RightForearm && CriticalEquipmentIssue(CriticalAction.Blood) == null &&
                CriticalStock("redblood") && _session.CriticalActionIssue(CriticalAction.Blood,BodyPart.LeftForearm) == null &&
                Control(rect,Texts.T("Go to forearm for screened blood"),active))
            {
                CloseAccessoryFace();
                _selectedPart = BodyPart.LeftForearm;
            }
        }
    }
}
