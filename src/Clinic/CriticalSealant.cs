namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string SealantChestCue = "Check the chest. They're struggling to breathe.";
        internal const string SealantDoseCue = "Welts and wheezing. Use PulseLift at a forearm.";
        internal const string SealantFailedDoseCue = "PulseLift failed. Keep ventilating. Call Medbay.";
        internal const string SealantResponseCue = "PulseLift working. Keep ventilating. Recheck BP.";
        internal const string SealantHandFinding = "Raised welts extend past the glove. The skin is intact.";
        internal const string SealantOtherHandFinding = "There are welts here too, away from where the sealant landed.";
        internal const string SealantHeadFinding = "Their voice is hoarse and their lips are swollen.";
        private const double SealantResponseSeconds = 12;
        private uint _sealantSitesChecked;

        internal bool SealantReferral => _criticalIndex == CriticalCatalog.SealantShift;
        internal bool SealantNeedsChest => SealantReferral && IsCriticalAlive && (_criticalExam < 0 || !_ventRunning);
        internal bool SealantDosePending => SealantReferral && IsCriticalAlive && _criticalExam >= 0 && !_packGiven;
        internal bool SealantPressureDue => SealantReferral && IsCriticalAlive && _packGiven &&
            (!_hasSuccessfulCuff || _cuffMeasuredAt <= _responseAt);
        // A successful dose is already recorded on reload. Only a new dose has a response timer.
        private double SealantResponse => !_packGiven ? 0 : _responseAt < 0 ? 1 :
            Clamp((_time - _responseAt) / SealantResponseSeconds,0,1);
        private bool SealantTakingEffect => SealantReferral && _packGiven && SealantResponse < .75;
        // The arrived crew keeps ventilating whether the pack failed or was never given.
        private bool SealantSupportedTransfer => SealantReferral && !_packGiven &&
            _ventRunning && BreathReachesPatient && CrewBooked && CriticalCrewSeconds == 0;

        private string SealantFinding(BodyPart site,bool examine = false)
        {
            if (!SealantReferral) return "";
            if (site == BodyPart.Chest && _criticalExam >= 0)
            {
                if (!_ventRunning) return _critical.Finding;
                return SealantResponse >= .75 ? "Chest rise is even. The welts are fading." :
                    "The chest rises with the ventilator. The welts are still there.";
            }
            string clue = site switch
            {
                BodyPart.Head => SealantHeadFinding,
                BodyPart.RightHand or BodyPart.RightForearm => SealantHandFinding,
                BodyPart.LeftHand or BodyPart.LeftForearm => SealantOtherHandFinding,
                _ => ""
            };
            if (clue.Length == 0) return clue;
            uint bit = 1u << (int)site;
            if (examine) _sealantSitesChecked |= bit;
            return (_sealantSitesChecked & bit) != 0 ? clue : "";
        }
    }
}
