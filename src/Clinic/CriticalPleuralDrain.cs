using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private double _pleuralDrainAt = -1;
        private bool _drainComplication;
        internal const string DrainChestCaption = "Drain chest";
        internal const string DrainKitMissing = "A sterile procedure kit is needed for the chest drain.";
        internal const string DrainScanNeeded = "Scan the affected chest before drainage.";
        internal const string DrainAirPlaced = "Air released. Watch the chest rise and recheck pressure.";
        internal const string DrainBloodPlaced = "Blood collected in the drain. The patient still needs bleeding control.";
        internal const string DrainComplication = "No collection drained. The patient's breathing has worsened.";
        internal const string DrainWarning = "Review the scan before draining. A drain can injure a lung.";
        internal bool ShowChestDrain => ChestTrauma && _licenseTier >= 3 && _criticalExam >= 0 && !_repaired;
        internal bool ChestDrainIndicated => ChestTrauma && !_repaired && !ChestDrainPlaced;
        internal bool CanOfferChestDrain => IsEquipmentEligible && _licenseTier >= 3;
        internal bool ChestDrainPlaced => _pleuralDrainAt >= 0;
        internal string ChestDrainNote => PleuralBlood ? DrainBloodPlaced : DrainAirPlaced;
        internal string ChestDrainScanReport => ChestTrauma && _scanAtSource && !ChestDrainPlaced && !_repaired ? PleuralScanFinding : null;
        private double PleuralDrainRecovery => !ChestDrainPlaced ? 0 : Clamp((_time - _pleuralDrainAt) / 13,0,1);

        private string ChestDrainReassessment()
        {
            if (!ChestTrauma || !_hasPulse || !ChestDrainPlaced) return null;
            if (PleuralDrainRecovery < .65 || Math.Abs(_organs.LeftLung - _organs.RightLung) >= .24)
                return "The injured side is starting to rise.";
            return PleuralBlood && !_repaired ? "Both sides rise now. The wrist pulse is still weak." : "The chest rises evenly and breathing is easier.";
        }

        private string ChestDrainIssue()
        {
            if (!CanOfferChestDrain) return "Grade III license required.";
            if (_repairEnd > 0) return "Action is unavailable.";
            if (ChestDrainPlaced) return ChestDrainNote;
            if (_drainComplication) return DrainComplication;
            if (!ChestDrainIndicated) return null;
            if (!_hasPulse) return "Restore circulation first.";
            if (_criticalExam < 0) return "Examine the patient first.";
            if (!_scanAtSource) return DrainScanNeeded;
            if (!CriticalSupported) return "Pulse felt. Support breathing.";
            return RecentPressure ? null : "Measure upper-arm BP.";
        }

        private bool StartChestDrain(Func<string,bool> hasStock, Func<string,DoseResult> administer)
        {
            ActiveProcedure = new ProcedureGesture(BodyPart.Chest,PartTreatment.ChestDrain)
            {
                ChestDrainCollectsBlood = ChestDrainIndicated && PleuralBlood
            };
            _completeProcedure = () =>
            {
                const CriticalAction action = CriticalAction.DrainChest;
                string issue = CriticalActionIssue(action,BodyPart.Chest);
                if (issue != null) return Reject(issue);
                string stock = StockFor(action);
                if (!hasStock(stock) || administer == null || administer(stock) != DoseResult.Responded)
                    return Reject(DrainKitMissing);
                if (!ChestDrainIndicated)
                {
                    _drainComplication = true;
                    _organs.InjureLung(ChestInjuryOnRight,.48);
                    _oxygen = Math.Max(0,_oxygen - 9);
                    ChangeBurden(6);
                    RecordUnsafeCare("Chest drainage injured a lung without a treatable collection.",BodyPart.Chest);
                    return Accept(DrainComplication);
                }
                _pleuralDrainAt = _time;
                _internalBloodSeen |= PleuralBlood;
                RecordBillableTreatment(ClinicEquipmentUse.ChestDrain,BodyPart.Chest);
                return Accept(ChestDrainNote);
            };
            return Accept("Fit the chest drain to the guide.");
        }

        private void RestoreChestDrain(Func<string,DoseResult> saved)
        {
            if (ChestTrauma && !ChestDrainPlaced && saved(StockFor(CriticalAction.DrainChest)) == DoseResult.Responded)
            {
                _pleuralDrainAt = _time;
                _internalBloodSeen |= PleuralBlood;
            }
        }
    }
}
