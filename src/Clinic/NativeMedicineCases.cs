using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private static readonly IReadOnlyList<string> NativeExposureDiagnoses = Array.AsReadOnly(new[] {
            "Drug reaction", "Low blood sugar", "Dehydration", "Substance dependence", "Breathing failure"
        });
        private static readonly IReadOnlyList<string> FaintingDiagnoses = Array.AsReadOnly(new[] {
            "Brief fainting", "Low blood sugar", "Dehydration", "Drug reaction"
        });
        internal const string NativeGlucoseProvisionalDiagnosis = "Cause still unclear";
        internal const string NativeGlucoseTestCue = "Check a fingerstick glucose before deciding.";
        internal const string StimulantDiagnosisCue = "Review the tablet history and glucose before choosing a diagnosis.";
        private const double NativeConsultRestSeconds = 12;
        private const string ShoulderResponse = "It's eased off while I've been sitting. It still pulls when I lift the arm.";
        private static readonly IReadOnlyList<string> NativeGlucoseReferralDiagnoses = Array.AsReadOnly(new[] {
            NativeGlucoseProvisionalDiagnosis
        });
        private double _nativeHistoryAt = -1;
        private bool _nativeConsent, _synaprestGiven;
        private bool _faintingRechecked, _faintingFirstAidAsked, _shoulderRechecked;
        private static readonly IReadOnlyList<string> ShoulderDiagnoses = Array.AsReadOnly(new[] {
            "Shoulder strain", "External wound", "Drug reaction"
        });

        private bool QuietPurchaseVisit => _criticalIndex == CriticalCatalog.QuietPurchase;
        internal bool QuietPurchaseRecheck => QuietPurchaseVisit && _nativeHistoryAt >= 0;
        internal string QuietPurchaseRecheckIssue
        {
            get
            {
                if (!QuietPurchaseRecheck) return null;
                return BodyExamAt < 0 || _time < ShoulderRecheckAt ?
                    "Examine the shoulder and give them a moment to rest." : null;
            }
        }

        // Rechecking early must not restart the shoulder assessment.
        private double ShoulderRecheckAt
        {
            get
            {
                double assessedAt = Math.Max(_nativeHistoryAt,_criticalExam);
                double readyAt = assessedAt + NativeConsultRestSeconds;
                return _nativePainAt < 0 ? readyAt : Math.Min(readyAt,Math.Max(_nativePainAt,assessedAt) + 8);
            }
        }

        internal bool IsNativeMedicineChart => CriticalCatalog.IsNativeMedicineChart(_criticalIndex);
        internal bool StockRoomExposure => _criticalIndex == CriticalCatalog.ContractLocker;
        internal bool LunchTinExposure => StockRoomExposure && CriticalCatalog.NativeMedicineVariant(_seed) == 4;
        internal string StockRoomEvidence => StockRoomExposure && _exposureChecked ? NativeExposureEvidence : null;
        private bool StimulantOrGlucose => _criticalIndex == CriticalCatalog.LastKettle;
        private bool FirstAidFainting => _criticalIndex == CriticalCatalog.BriefFaint;
        private bool NativeGlucoseWorkup => StimulantOrGlucose || FirstAidFainting;
        internal bool FaintingFollowup => FirstAidFainting && _nativeHistoryAt >= 0;
        internal bool CanAskFaintingFirstAid => FaintingFollowup && !_faintingFirstAidAsked;
        internal string FaintingRecheckIssue => FaintingFollowup && _time - _nativeHistoryAt < 12 ?
            "Let them sit for a moment and ask whether the dizziness came back." : null;
        private bool DependenceFollowup => _criticalIndex == CriticalCatalog.HalfShift;
        private bool NativeMedicineDischarge => StimulantOrGlucose || DependenceFollowup || FirstAidFainting || QuietPurchaseVisit;

        internal string NativeConsultStory => QuietPurchaseVisit ?
            (CriticalCatalog.HasQuietPurchaseHistory(_seed) ?
                "The last shot wore off halfway through the shift. My partner saw me nodding off on the lift before that. It's been happening for weeks." :
                "A crate swung on the hoist yesterday. I caught it with my left arm and felt it pull right at the shoulder.") :
            CriticalCatalog.IsQuietRecovery(_seed) ?
                "It's been a few weeks. Even when the shoulder eases up, my hands shake till I take another shot." :
            FirstAidFainting ?
            "I'd been on my feet all morning. I sat down for a bit. When I got up again, everything went black." :
            StimulantOrGlucose ?
            (CriticalHas(Care.Glucose) ? "The packet said ZeroChew. I haven't eaten since yesterday's supper." :
                "I took two caffeine tablets to stay awake. My heart started pounding and both hands started shaking about twenty minutes later.") :
            LunchTinExposure ? "The tin's in my bag. I saw him eat a brown piece from it. He packed his own lunch, so I don't know what else was in there." :
            LockerDreamDust ? "I saw them use Dream Dust from the vial. There's a torn Phanta packet too, but I didn't see them take it." :
            StockRoomExposure ? "I saw them take something just before the locker was sealed. The wrapper is in the outside pocket." :
            CriticalCatalog.IsBoughtOxymore(_seed) ? "I've been doing this for weeks, Doc. The pain from my old injury eased up. The shaking didn't. I'd like to get through tomorrow's shift without a shot." :
            "I want to get through one shift without the injector. Could we talk about what I can do when the shaking comes back?";

        private string NativeExposureEvidence => CriticalCatalog.NativeMedicineVariant(_seed) switch
        {
            0 => "The witness saw them use Dream Dust. The torn Phanta wrapper leaves a possible second exposure.",
            1 => "A Phanta foil sleeve is empty. The coworker cannot say when it was opened.",
            2 => "The label says Nightmare Dust. They jerk awake as if startled, then drop off again.",
            4 => "There is a piece of dried mushroom in the tin. The torn label says Nightmare Cap. The rest of the lunch is still there.",
            _ => "The empty packet says Zyanide. The witness cannot identify what was inside. Send the wrapper with the patient."
        };

        internal string KettleHistoryNote => StimulantOrGlucose && _nativeHistoryAt >= 0 ? NativeConsultStory : null;

        private string KettleFinding(BodyPart site)
        {
            if (!StimulantOrGlucose || _criticalExam < 0 || !_hasPulse) return null;

            bool glucoseCase = CriticalHas(Care.Glucose);
            bool glucoseLow = glucoseCase && GlucoseAfterDose(2.5,5.2) < StableGlucose;
            if (site == BodyPart.Head && _organs.Brain >= AlertBrainReserve)
                return glucoseLow ? "They lose track of the question partway through." : "They answer questions clearly.";
            if (site == BodyPart.Chest && BreathingUnaided && !_view.AirwaySupported && !_ventRunning)
                return "Breathing is even without support.";
            if (site != BodyPart.RightHand && site != BodyPart.LeftHand) return null;
            if (glucoseCase)
                return glucoseLow ?
                    "The hand is clammy and shakes when held out." : "The hand is steady when held out.";
            return _nativeHistoryAt < 0 || _time - _nativeHistoryAt < (DependenceFollowup ? RecoveryDuration : NativeConsultRestSeconds) ?
                "Fine shaking when they hold this hand out." : "The hand is steady when held out.";
        }

        internal bool AskNativeConsultHistory()
        {
            if (!IsNativeMedicineChart || !IsCriticalAlive || HandsOccupied) return false;
            if (QuietPurchaseRecheck)
            {
                if (QuietPurchaseRecheckIssue != null) return Reject(QuietPurchaseRecheckIssue);
                RecordHistory(ref _shoulderRechecked);
                return Accept(ShoulderResponse);
            }
            if (FaintingFollowup)
            {
                if (FaintingRecheckIssue != null) return Reject(FaintingRecheckIssue);
                RecordHistory(ref _faintingRechecked);
                return Accept("I feel steady now. My vision's been clear since I got here.");
            }
            if (_nativeHistoryAt < 0)
            {
                _nativeHistoryAt = _time;
                CareJournal.Filings.Add(StockRoomExposure ? ChartFilingKind.Exposure : ChartFilingKind.History);
            }
            return Accept(NativeConsultStory);
        }

        internal bool AskFaintingFirstAid()
        {
            if (!CanAskFaintingFirstAid || !IsCriticalAlive || HandsOccupied) return false;
            RecordHistory(ref _faintingFirstAidAsked);
            return Accept("He opened a bottle of smelling salts. I was already talking by then.");
        }

        private double _synaprestAt = -1;
        private bool _restOnly;
        private double RecoveryDuration => !_synaprestGiven ? 15 : Math.Min(15, Math.Max(0, _synaprestAt - _nativeHistoryAt) + 8);
        internal int RecoveryWait => (int)Math.Max(0,Math.Ceiling(_nativeHistoryAt + RecoveryDuration - _time));
        internal bool RecoveryReturnOffer => IsCriticalAlive && _hasPulse && BodyExamAt>=0 &&
            (DependenceFollowup && _nativeHistoryAt>=0 || _criticalIndex==24 && HasReversibleOpioidExposure &&
            _exposureChecked && _view.CanHandover);
        internal bool RecoveryVisit => DependenceFollowup;
        internal bool CanDiscussRecovery => DependenceFollowup && _nativeHistoryAt >= 0 && BodyExamAt >= 0 &&
            !_nativeConsent && !_synaprestGiven && !_restOnly && IsCriticalAlive;
        internal bool RecoveryDosePending => DependenceFollowup && _nativeConsent && !_synaprestGiven && IsCriticalAlive;
        internal bool RecoveryLicensed => _licenseTier >= 3;
        internal bool RestWithoutDose()
        {
            if ((!CanDiscussRecovery && !RecoveryDosePending) || HandsOccupied) return false;
            _nativeConsent = false;
            RecordHistory(ref _restOnly);
            return Accept("No shot today, Doc. I'll rest here for a bit.");
        }
        internal bool DiscussRecovery()
        {
            if (!CanDiscussRecovery || !RecoveryLicensed || HandsOccupied) return false;
            RecordHistory(ref _nativeConsent);
            return Accept("All right, Doc. I'll try it here. Can I come back if the shaking starts again?");
        }

        private string NativeMedicineHandoverIssue()
        {
            if (!_hasPulse) return "Restore circulation first.";
            if (BodyExamAt < 0) return "Use Body exam to check all sites.";
            if (_nativeHistoryAt < 0) return StockRoomExposure ? "Ask what the coworker saw." : "Ask about symptoms.";
            if (StockRoomExposure)
            {
                if (!_exposureChecked) return LunchTinExposure ? "Check the lunch tin the coworker brought." : "Read the packet the coworker brought.";
                if (!CriticalSupported || _oxygen < 80) return "Support breathing and recheck the patient.";
                if (!CrewBooked) return "Call the Medbay crew.";
                if (CriticalCrewSeconds > 0) return "The Medbay crew is on its way.";
            }
            if (NativeGlucoseWorkup)
            {
                if (!_glucoseReferred && _glucoseTime < 0) return NativeGlucoseTestCue;
                if (FirstAidFainting && !RecentPressure) return "Check their pressure after the faint.";
                if (!_glucoseReferred && CriticalHas(Care.Glucose) && !_glucoseRechecked)
                {
                    if (_packGiven) return "Give the pack a moment, then recheck glucose.";
                    // A crew called instead of the first pack takes the patient once it arrives.
                    bool missed = _missedPrimaryPacks.Contains("glucorescue");
                    if (!missed && (!CrewBooked || CriticalCrewSeconds > 0))
                        return "Give the glucose pack and repeat the reading after it rises.";
                    if (!CrewBooked) return _retryDoseAvailable ? "You can try another pack or call the Medbay crew." : NoRetryDoseCue;
                    if (CriticalCrewSeconds > 0) return "The Medbay crew is on its way.";
                }
                if (FirstAidFainting && !_faintingRechecked) return "Let them sit for a moment and ask whether the dizziness came back.";
                if (_time - _nativeHistoryAt < NativeConsultRestSeconds) return "Let the patient rest and watch for changes.";
                if (_glucoseReferred)
                {
                    if (_oxygen < 84) return "Observe breathing until oxygen recovers.";
                    if (CriticalCrewSeconds > 0) return "The Medbay crew is on its way.";
                    return WorkingDiagnosis == NativeGlucoseProvisionalDiagnosis ? "" : "Select a working diagnosis for handover.";
                }
            }
            if (QuietPurchaseVisit && !_shoulderRechecked) return QuietPurchaseRecheckIssue ?? "Recheck the left shoulder after rest.";
            if (QuietPurchaseVisit && _oxygen < 92) return "Recheck breathing before discharge.";
            if (DependenceFollowup && _time - _nativeHistoryAt < RecoveryDuration)
                return "Give them a quiet moment, then check how they feel.";
            string diagnosis = QuietPurchaseVisit ? "Shoulder strain" : FirstAidFainting ? "Brief fainting" :
                DependenceFollowup ? "Substance dependence" :
                StimulantOrGlucose && CriticalHas(Care.Glucose) ? "Low blood sugar" : "Drug reaction";
            if (StimulantOrGlucose && diagnosis == "Drug reaction" && WorkingDiagnosis != diagnosis)
                return StimulantDiagnosisCue;
            if (WorkingDiagnosis == null) return "Select a working diagnosis for handover.";
            return WorkingDiagnosis == diagnosis ? "" : "Update the working diagnosis after reassessment.";
        }

        private double NativeMedicineHeartRate()
        {
            double sinceHistory = _nativeHistoryAt < 0 ? 0 : _time - _nativeHistoryAt;
            if (QuietPurchaseVisit) return 91 - 12 * Clamp(sinceHistory/16,0,1);
            if (FirstAidFainting) return 90 - 13 * Clamp(sinceHistory/18,0,1);
            if (StimulantOrGlucose)
                return CriticalHas(Care.Glucose) ? 108 - 25 * Clamp(GlucoseAfterDose(2.5,5.2)-2.5,0,2.7)/2.7 :
                    122 - 34 * Clamp(sinceHistory/21,0,1);
            if (DependenceFollowup) return 104 - 23 * Clamp(sinceHistory/(_synaprestGiven ? 9 : 23),0,1);
            if (StockRoomExposure)
                return CriticalCatalog.NativeMedicineVariant(_seed) switch
                {
                    1 => 65 + 15 * Clamp((_oxygen-62)/33,0,1),
                    2 => 92 + 12 * Math.Max(0,Math.Sin(_time*.29)),
                    3 => 101 + 20 * Clamp((89-_oxygen)/24,0,1),
                    4 => 88 + 16 * Math.Max(0,Math.Sin(_time*.13)) + 8 * Clamp((84-_oxygen)/24,0,1),
                    _ => 83 + 12 * Clamp((91-_oxygen)/22,0,1)
                };
            return -1;
        }

        private void AdvanceStockRoomExposure(bool breathing)
        {
            if (!StockRoomExposure || breathing) return;
            // Shallow independent breaths differ by the fictional exposure branch.
            // Timed active mask/ventilator support still uses the standard rescue rate.
            int variant = CriticalCatalog.NativeMedicineVariant(_seed);
            double additionalLoss = variant switch { 1 => .13, 2 => .05, 4 => .04 + .07*Math.Max(0,Math.Sin(_time*.13)), _ => 0 };
            _oxygen = Math.Max(27,_oxygen-Step*additionalLoss);
        }
    }
}
