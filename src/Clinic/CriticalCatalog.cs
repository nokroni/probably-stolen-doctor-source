using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    [Flags]
    public enum CriticalGear
    {
        None = 0, TwelveLead = 1, Manual = 2, Arterial = 4, Pump = 8, Ventilator = 16,
        BloodStation = 32, Ultrasound = 64, Surgery = 128, Monitor3 = 256, Monitor4 = 512, Laboratory = 1024, Microsurgery = 2048, Ecmo = 4096
    }

    [Flags]
    internal enum Care : long
    {
        None = 0, VF = 1, VT = 2, Arrest = 4, Flat = 8, Air = 16, ST = 32, ACS = 64,
        Recur = 128, AF = 256, Sync = 512, Slow = 1024, Neuro = 2048, Late = 4096,
        Glucose = 8192, Infect = 16384, Vent = 32768, Flow = 65536, ART = 131072,
        Scan = 262144, Wound = 524288, Blood = 1048576, Repair = 2097152, ChestRepair = 4194304,
        Bronch = 8388608, Circuit = 16777216, Salts = 33554432, Allergy = 67108864,
        Heat = 134217728, Cold = 268435456, Implant = 536870912, Radiation = 1073741824, SVT = 1L << 31
    }

    internal enum CaseAcuity { Easy, Moderate, Hard, VeryHard, Extreme }

    internal sealed class CriticalTemplate
    {
        internal readonly string Title, History, Finding;
        internal readonly BodyPart Site;
        internal readonly Care Care;
        internal readonly int Tier;
        internal readonly bool MyocardialTrauma;
        internal CriticalTemplate(string title, string history, string finding, BodyPart site, Care care, int tier,
            bool myocardialTrauma = false)
        { Title = title; History = history; Finding = finding; Site = site; Care = care; Tier = tier; MyocardialTrauma = myocardialTrauma; }
        internal bool Has(Care any) { return (Care & any) != 0; }
    }

    public static class CriticalCatalog
    {
        private const int SeedBase = 6000000, Slots = 43;
        public const int Count = 40, CosmeticIndex = 43, VentSmoke = 26, PumpRoomCramps = 30, NightDialysis = 31;
        internal const int DockScales = 0, ServiceGantry = 1, StalledLift = 2, ColdMachineRoom = 3;
        internal static int ServiceGantrySecondShiftSeed => Seed(737,ServiceGantry);
        internal const int BurnDressing = 16, BoilerWatch = 18, CargoStrap = 22, SealantShift = 35;
        internal const int BrokenCrate = 20, ForkliftTurn = 21, GalleyRelief = 24, FilterDust = 25, AirLineBell = 27;
        internal const int MissedMeal = 28, WaterQueue = 29, CanteenSample = 32, HotDeck = 33, ColdLocker = 34;
        private const int ElectiveSeedBase = 50000000;
        private const int RevisionSeedBase = 52000000;
        private const int ScarSeedBase = 70000000;
        private const int TraumaSeedBase = 74000000, TraumaSeedSlots = 4;
        private const int ChaseSeedBase = 78000000, ChaseSeedSlots = 2;
        private const int LimbLossSeedBase = 82000000, LimbLossSeedSlots = 2;
        private const int FingerReplantSeedBase = 84000000;
        private const int SponsoredRodSeedBase = 86000000;
        private const int NativeMedicineSeedBase = 87000000, NativeMedicineSeedSlots = 3;
        private const int FollowOnSeedBase = 90000000, FollowOnSeedInterval = 1000000;
        internal static int SponsoredRodSeed(int draw) => SponsoredRodSeedBase + (int)((uint)draw % 1000000);
        internal static bool IsSponsoredRod(int seed) => seed >= SponsoredRodSeedBase && seed < SponsoredRodSeedBase + 1000000;
        internal static int ScarSeed(int draw,int preference)
        { return ScarSeedBase + (int)((uint)draw%1000000)*3 + Math.Max(0,Math.Min(2,preference)); }
        internal static int ScarPreference(int seed)
        { return seed>=ScarSeedBase && seed<ScarSeedBase+3000000 ? (seed-ScarSeedBase)%3 : 0; }
        public const int LunchPlain = 44;
        public const int LunchDeficit = 45;
        public const int BreakerPulse = 46;
        public const int BreakerLoss = 47;
        public const int LockerOwned = 48;
        public const int LockerMixed = 49;
        internal const string LockerHistory = "My coworker slumped by the gate lockers. Barely answered me. Hardly breathing. The guard sent both our bags with us.";
        internal const string LockerExam = "They barely respond to their name. Breaths are slow and shallow.";
        public const int PalletSurface = 50;
        public const int PalletDeep = 51;
        public const int RanchLocal = 52;
        public const int RanchRelapse = 53;
        public const int EastSurface = 54;
        public const int EastDeep = 55;
        public const int NightProbe = 56;
        public const int NightBreathing = 57;
        public const int ServiceRailFall = 58, MaintenanceCart = 59, GateCrossfire = 60, FallenSupportRod = 61;
        public const int ChaseClustered = 62, ChaseIncessant = 63;
        public const int SpareStamp = 64, ServiceStepsBoot = 65;
        public const int GloveLeftBehind = 66;
        public const int LastKettle = 67, ContractLocker = 68, HalfShift = 69;
        public const int RedTag = 70, SecondWorkOrder = 71, OneNameMissing = 72, OneRideApproved = 73;
        public const int RevolutionCompanion = 74;
        public const int BriefFaint = 75, QuietPurchase = 76, PatrolBlackout = 77, LaundryQueue = 78;
        public const int FentanylExposure = 79;
        internal const int BackupAirLine = 80, DoubleShift = 81;
        internal const int GradeFourChallengeCount = DoubleShift - BackupAirLine + 1;
        private const int GradeFourChallengeSeedBase = 104000000;
        internal const int BunkhousePneumonia = 17;
        private const int PatrolBlackoutSeedBase = 100000000, LaundryQueueSeedBase = 101000000, FentanylSeedBase = 103000000;
        internal const string PatrolTitle = "Two names on a report", LaundryQueueTitle = "A queue that never moves";
        private const int RevolutionCompanionSeedBase = 94000000;
        private const int BoughtOxymoreSeedBase = 95000000;
        private const int NightmareCapSeedBase = 96000000;
        private const int FirstAidSeedBase = 97000000;
        private const int QuietPurchaseSeedBase = 98000000, QuietRecoverySeedBase = 99000000;
        internal static bool HasQuietPurchaseHistory(int seed) =>
            IndexForSeed(seed) == QuietPurchase && (seed & 1) != 0;
        internal static bool IsQuietRecovery(int seed) => seed >= QuietRecoverySeedBase && seed < QuietRecoverySeedBase+1000000;
        internal static int QuietRecoverySeed(int draw) => QuietRecoverySeedBase + (int)((uint)draw % 1000000);
        internal const string RevolutionCompanionTitle = "The Freight Worker and His Sister";
        internal static bool IsNativeMedicineChart(int index) => index >= LastKettle && index <= HalfShift || index == BriefFaint || index == QuietPurchase;
        internal static int BoughtOxymoreSeed(int draw) => BoughtOxymoreSeedBase + (int)((uint)draw % 1000000);
        internal static bool IsBoughtOxymore(int seed) => seed >= BoughtOxymoreSeedBase && seed < BoughtOxymoreSeedBase + 1000000;
        internal static int NativeMedicineVariant(int seed) => IsNightmareCap(seed) ? 4 : (seed-NativeMedicineSeedBase) / NativeMedicineSeedSlots % 4;
        private static bool IsNightmareCap(int seed) => seed >= NightmareCapSeedBase && seed < NightmareCapSeedBase+1000000;
        internal const string GloveLeftBehindTitle = "The Glove Left Behind";
        internal const string SpareStampTitle = "The Spare Stamp";
        internal const string ServiceStepsBootTitle = "The Boot on the Service Steps";
        internal const string ChaseTitle = "CHASE IT DOWN";
        internal const string RedTagTitle = "The Crate with the Red Tag";
        internal const string SecondWorkOrderTitle = "The Second Work Order";
        internal const string OneNameMissingTitle = "One Name Missing";
        internal const string OneRideApprovedTitle = "One Ride Approved";
        internal static bool IsChase(int index) => index == ChaseClustered || index == ChaseIncessant;
        internal static bool IsGradeFourChallenge(int index) => index >= BackupAirLine && index <= DoubleShift;
        internal static bool IsLimbLoss(int index) => index == SpareStamp || index == ServiceStepsBoot;
        internal static bool IsNewTrauma(int index) => index >= ServiceRailFall && index <= FallenSupportRod ||
            IsLimbLoss(index) || index == GloveLeftBehind;
        internal static bool IsWardLift(int index) { return index == NightProbe || index == NightBreathing; }
        internal static bool IsEastFreight(int index) { return index == EastSurface || index == EastDeep; }
        internal static bool IsEmergency(int index)
        { return index >= 40 && index <= 42 || index >= EastSurface && index <= NightBreathing || IsChase(index) ||
            index >= RedTag && index <= OneRideApproved; }
        internal static bool IsAppointment(int index) { return IsEmergency(index) || index == CosmeticIndex; }
        internal static bool AllowsStaffedTakeover(int index) => index is DockScales or ServiceGantry or StalledLift;
        // Equipment clearance and the number of clinical decisions are separate.
        internal static CaseAcuity Acuity(int index, CriticalTemplate chart, int license, uint draw)
        {
            if (IsEmergency(index)) return CaseAcuity.Extreme;
            if (IsGradeFourChallenge(index)) return CaseAcuity.VeryHard;
            if (index == CosmeticIndex || chart.Tier == 1 || index == QuietPurchase || index == LunchPlain ||
                index == PalletSurface || index == RanchLocal || chart.Care == Care.AF) return CaseAcuity.Easy;
            if (index == GateCrossfire || IsLimbLoss(index)) return CaseAcuity.Hard;
            bool competingFindings = index == RanchRelapse || index == PalletDeep ||
                chart.Has(Care.Recur) || chart.Has(Care.Implant) && chart.Has(Care.Vent | Care.Sync | Care.Blood) ||
                chart.Has(Care.Blood) && chart.Has(Care.Wound);
            if (license >= 4 && competingFindings && draw % 4 == 0) return CaseAcuity.VeryHard;
            if (chart.Tier >= 3 && (competingFindings || index == LockerMixed ||
                chart.Has(Care.Arrest | Care.Vent | Care.Scan | Care.Flow))) return CaseAcuity.Hard;
            return CaseAcuity.Moderate;
        }
        internal static int Family(int index)
        {
            if (index < Count) return index / 4;
            if (index <= LunchDeficit && index >= LunchPlain) return 3;
            if (index >= BreakerPulse && index <= BreakerLoss) return 2;
            if (index >= LockerOwned && index <= LockerMixed) return 6;
            if (index >= PalletSurface && index <= PalletDeep) return 5;
            if (index >= RanchLocal && index <= RanchRelapse) return 4;
            if (index == ServiceRailFall) return 12;
            if (index == MaintenanceCart) return 13;
            if (index == GateCrossfire || index == FallenSupportRod) return 14;
            if (IsLimbLoss(index)) return 15;
            if (index == GloveLeftBehind) return 16;
            if (index == BriefFaint) return 20;
            if (index == QuietPurchase) return 21;
            if (index == PatrolBlackout) return 22;
            if (index == LaundryQueue) return 23;
            if (index == FentanylExposure) return 6;
            if (IsGradeFourChallenge(index)) return 29 + index - BackupAirLine;
            if (IsNativeMedicineChart(index)) return 17+index-LastKettle;
            return -1;
        }
        private static readonly CriticalTemplate[] Cases =
        {
            new CriticalTemplate("Dock scales",
                "They were weighing a crate when they dropped. The porter started squeezing the bag on the way here.",
                "They do not respond. Their chest rises with the bag.", BodyPart.Chest, Care.VF, 1),
            new CriticalTemplate("Service gantry",
                "I caught them by the ladder. They haven't answered since.",
                "Their face is grey. There is no purposeful movement.", BodyPart.Chest, Care.VT | Care.Arrest, 2),
            new CriticalTemplate("Stalled lift",
                "The lift stalled between decks. We pried the doors open and carried them upstairs.",
                "Their chest barely moves with the transport bag.", BodyPart.Head, Care.Air | Care.Arrest, 1),
            new CriticalTemplate("Cold machine room",
                "The alarm had been ringing a long time. Nobody had checked the room.",
                "No response. Their mask has come loose.", BodyPart.Head, Care.Flat | Care.Air | Care.Arrest, 3),
            new CriticalTemplate("Loading platform",
                "The pressure started on the loading platform and followed them all the way here.",
                "Heavy pressure radiates to the shoulder. The shirt is damp.", BodyPart.Chest, Care.ST, 2),
            new CriticalTemplate("Canteen queue",
                "Something they ate, they said. Then they sat down sweating in the canteen queue.",
                "Upper abdominal discomfort persists at rest. The skin is clammy.", BodyPart.Abdomen, Care.ST, 2),
            new CriticalTemplate("Night stairs",
                "They stopped on each landing. Tonight the pressure came back while they were sitting still.",
                "The pain returned at rest. A normal-looking strip would not explain it.", BodyPart.Chest, Care.ACS, 2),
            new CriticalTemplate("Gate clerk",
                "They got halfway through the gate log. The pen is still in their hand.",
                "Chest pressure is worsening in waves. They keep losing their train of thought.", BodyPart.Chest, Care.ST | Care.Recur, 3),
            new CriticalTemplate("Missed bus",
                "They can walk, but say their heart keeps skipping when they climb aboard.",
                "Awake and speaking in sentences. The wrist beats unevenly.", BodyPart.Chest, Care.AF, 2),
            new CriticalTemplate("Ticket barrier",
                "They nearly fainted against the ticket barrier. Their heart's been racing all shift.",
                "They feel faint sitting up. The wrist is rapid and irregular.", BodyPart.Chest, Care.AF | Care.Sync, 2),
            new CriticalTemplate("Repair bench",
                "They gripped the edge of the bench and asked me to get a chair.",
                "Very fast regular beats. They can still answer you, just barely.", BodyPart.Chest, Care.VT | Care.Sync, 2),
            new CriticalTemplate("Long shift",
                "They keep having to sit down. Something about their pulse being slow.",
                "Slow wrist beats and dizziness while resting.", BodyPart.Chest, Care.Slow, 2),
            new CriticalTemplate("Lunch bell",
                "They were writing normally at the lunch bell. Now the pen falls out of their left hand.",
                "Their smile is uneven. The witness saw the change this shift.", BodyPart.Head, Care.Neuro, 2),
            new CriticalTemplate("Unopened shutter",
                "They woke up talking like this. Nobody saw them after last night's shutter closed.",
                "Left arm drift. Last known well was before the previous shift.", BodyPart.Head, Care.Neuro | Care.Late, 2),
            new CriticalTemplate("Archive steps",
                "They grabbed their head on the steps. On the way here they got harder to wake.",
                "Severe headache, lopsided smile and increasing drowsiness.", BodyPart.Head, Care.Neuro | Care.Air, 3),
            new CriticalTemplate("Dropped keys",
                "They dropped the keys twice. Nobody could understand their answer at roll call.",
                "Sweaty and shaking. Their speech is slurred.", BodyPart.Head, Care.Glucose | Care.Neuro, 2),
            new CriticalTemplate("Burn dressing",
                "That pipe burn looked small yesterday. Today they can't stop shivering.",
                "Heat and swelling around the burn suggest infection.", BodyPart.RightForearm, Care.Infect, 1),
            new CriticalTemplate("Bunkhouse cough",
                "The cough kept the bunkhouse awake. Today they're too tired to talk.",
                "Fever and a wet cough. Crackles low on the right; each breath is shallow.", BodyPart.Chest, Care.Infect | Care.Vent, 3),
            new CriticalTemplate("Boiler watch",
                "They patched the burn themselves. This morning they barely made it to the chair.",
                "The hot burn suggests infection. The wrist pulse is faint.", BodyPart.RightForearm, Care.Infect | Care.Flow | Care.ART, 3),
            new CriticalTemplate("Old puncture",
                "That puncture closed days ago, but the lump underneath keeps getting bigger.",
                "A tender swelling under the left sleeve moves slightly under pressure.", BodyPart.LeftForearm, Care.Infect | Care.Scan, 3),
            new CriticalTemplate("Broken crate",
                "A crate split as they kicked it aside. Look at the right boot.",
                "Fresh blood is coming through the right sock.", BodyPart.RightFoot, Care.Wound, 1),
            new CriticalTemplate("Forklift turn",
                "The forklift pinned them for a moment. I can't find much blood on their clothes.",
                "The abdomen is tender. Their hands are cold despite a dry coat.", BodyPart.Abdomen, Care.Scan | Care.Blood | Care.Repair, 3),
            new CriticalTemplate("Cargo strap",
                "A strap snapped loose and caught their ribs. Every breath looks harder.",
                "One side of the chest hardly moves. They cannot finish a sentence.", BodyPart.Chest, Care.Scan | Care.ChestRepair | Care.Air, 3),
            new CriticalTemplate("Overturned trolley",
                "The trolley tipped across their legs. We saw blood at the boot first.",
                "The belly is tender even away from the visible leg injury.", BodyPart.Abdomen, Care.Wound | Care.Scan | Care.Blood | Care.Repair, 3),
            new CriticalTemplate("Galley relief",
                "They took an unmarked sleep pack and never finished their break.",
                "Drowsy with shallow breaths. They stir briefly when called.", BodyPart.Head, Care.Air, 1),
            new CriticalTemplate("Filter dust",
                "They shook out a clogged filter. They have asthma and left their inhaler in the locker.",
                "Wheezing on both sides, especially when breathing out. They have to pause between words.", BodyPart.Chest, Care.Air | Care.Bronch, 2),
            new CriticalTemplate("Vent smoke",
                "Smoke came through the service vent. They made it outside but still can't catch their breath.",
                "Soot on the mask and poor chest rise.", BodyPart.Chest, Care.Vent, 3),
            new CriticalTemplate("Air-line bell",
                "The line pressure alarm went off in the pipe gallery. Their mask stopped filling.",
                "The transport hose is pinched. The bag is almost flat.", BodyPart.Head, Care.Air | Care.Circuit, 2),
            new CriticalTemplate("Missed meal",
                "They skipped their break. Now they can't keep their hands steady.",
                "They are pale, sweaty and confused.", BodyPart.Head, Care.Glucose, 1),
            new CriticalTemplate("Water queue",
                "The old water point closed. They've been vomiting and haven't kept a cup down.",
                "Dry lips and a faint wrist pulse. They get dizzy sitting up.", BodyPart.Head, Care.Flow, 2),
            new CriticalTemplate("Pump-room cramps",
                "They've been cramping all shift. Then they said the pounding felt uneven.",
                "Cramped fingers with skipped beats. They are still awake.", BodyPart.LeftHand, Care.Salts | Care.Flow, 3),
            new CriticalTemplate("Night dialysis",
                "The clinic cancelled their filtration. They said their heart was skipping, then went limp in the lift. Their treatment card is taped to the left forearm.",
                "The card shows a missed filtration cycle. The access site is dry.", BodyPart.LeftForearm, Care.Salts | Care.Arrest | Care.Air, 3),
            new CriticalTemplate("Canteen sample",
                "They tried a packet from a new supplier. The rash appeared before they finished.",
                "Raised rash, hoarse voice and a faint wrist pulse.", BodyPart.Head, Care.Allergy, 2),
            new CriticalTemplate("Hot deck",
                "The fans failed during the roof shift. They stumbled coming down the stairs.",
                "Very hot skin. They are confused and squint at the light.", BodyPart.Head, Care.Heat, 1),
            new CriticalTemplate("Cold locker",
                "The cold-store latch jammed. We found them behind the last rack.",
                "Shivering and slow to answer. The sleeves are wet and cold.", BodyPart.Chest, Care.Cold, 1),
            new CriticalTemplate("Sealant shift",
                "Sealant splashed their right glove and foamed up. By the gate they could barely get a word out.",
                "Shallow breaths. Wheezing and welts on the chest.", BodyPart.Chest, Care.Allergy | Care.Vent, 3),
            new CriticalTemplate("Service socket",
                "Their shoulder socket was serviced last week. The collar sticks to it now.",
                "The implant rim is hot. Its dressing smells foul.", BodyPart.LeftUpperArm, Care.Infect | Care.Implant, 2),
            new CriticalTemplate("Graft seam",
                "They felt a tug beneath the old graft when they lifted the crate.",
                "The graft seam is dry, but the abdomen is swollen and tender.", BodyPart.Abdomen, Care.Scan | Care.Blood | Care.Repair | Care.Implant, 3),
            new CriticalTemplate("Port reset",
                "Their chest port clicked twice. The dizzy spells started right after that.",
                "A hot port under the collar. Rapid regular beats come in runs.", BodyPart.Chest, Care.VT | Care.Sync | Care.Implant, 3),
            new CriticalTemplate("Vocal insert",
                "The old voice insert rattles every time they try to breathe.",
                "The airway insert whistles. Chest rise falls away between breaths.", BodyPart.Head, Care.Vent | Care.Circuit | Care.Implant, 3),
            new CriticalTemplate("Freight bay call",
                "The freight crew cut a trapped loader free. Their boot is soaked, and they keep asking for water.",
                "A dry coat over a rigid abdomen. The right boot is still soaking through.", BodyPart.Abdomen, Care.Wound | Care.Scan | Care.Blood | Care.Repair | Care.ART, 4),
            new CriticalTemplate("Platform call",
                "The platform chief stood back up after the first collapse. Now they keep clutching their chest.",
                "Repeated waves of chest pressure. Their answers grow shorter.", BodyPart.Chest, Care.ST | Care.Recur | Care.ART, 4),
            new CriticalTemplate("Service ward call",
                "The ward lost its air feed. One patient with a leaking shoulder socket cannot speak above a whisper.",
                "The implant rim is hot and draining. The chest scarcely rises.", BodyPart.LeftUpperArm, Care.Infect | Care.Vent | Care.Implant | Care.Flow | Care.ART, 4),
            new CriticalTemplate("Upper Level scar appointment",
                "This older forearm scar catches on my uniform. Could we talk about the surface revision I booked?",
                "A closed, pale scar on the left forearm. The surrounding skin is cool and intact.", BodyPart.LeftForearm,Care.None,4),
            new CriticalTemplate("Sorting line","The marker fell halfway through a label. Their lunch tin is still sealed. I brought the label along.",
                "Sweaty, slow to answer. The left hand slips when they try to hold the pen.",BodyPart.Head,Care.Glucose,2),
            new CriticalTemplate("Sorting line","The marker fell halfway through a label. Their lunch tin is still sealed. I brought the label along.",
                "Sweaty, slow to answer. The left hand slips when they try to hold the pen.",BodyPart.Head,Care.Glucose | Care.Neuro,2),
            new CriticalTemplate("Breaker room","I heard the breaker trip. A minute ago they were telling me which switch to pull. The power's off now.",
                "They answer when called. A fast, faint beat at the wrist.",BodyPart.Chest,Care.SVT | Care.Sync,2),
            new CriticalTemplate("Breaker room","I heard the breaker trip. A minute ago they were telling me which switch to pull. The power's off now.",
                "They answer when called. A fast, faint beat at the wrist.",BodyPart.Chest,Care.VT | Care.Sync,2),
            new CriticalTemplate("Gate lockers",LockerHistory,LockerExam,BodyPart.Head,Care.Air,3),
            new CriticalTemplate("Gate lockers",LockerHistory,LockerExam,BodyPart.Head,Care.Air,3),
            new CriticalTemplate("Pallet ramp","The pallet split against their side. That dressing looks dry, but it hurts when they sit up.",
                "A slat projects from the flank. The outer dressing is dry.",BodyPart.Abdomen,Care.None,3),
            new CriticalTemplate("Pallet ramp","The pallet split against their side. That dressing looks dry, but it hurts when they sit up.",
                "A slat projects from the flank. The outer dressing is dry.",BodyPart.Abdomen,Care.Scan | Care.Blood | Care.Repair,3),
            new CriticalTemplate("Feed store","Yesterday they could work the latch. Today I had to open it for them. They kept their sleeve down all morning.",
                "Under the right sleeve the skin around a scratch is hot and swollen.",BodyPart.RightForearm,Care.Infect,3),
            new CriticalTemplate("Feed store","Yesterday they could work the latch. Today I had to open it for them. They kept their sleeve down all morning.",
                "Under the right sleeve the skin around a scratch is hot and swollen.",BodyPart.RightForearm,Care.Infect | Care.ART,3),
            new CriticalTemplate("East freight lock","The shielding alarm sounded while the lift pinned their leg. Two badges fell off the hook. The loader can tell you which was theirs.",
                "The left shin is indented where the lift pinned it. Two badges came with the stretcher.",BodyPart.LeftLowerLeg,Care.Radiation,4),
            new CriticalTemplate("East freight lock","The shielding alarm sounded while the lift pinned their leg. Two badges fell off the hook. The loader can tell you which was theirs.",
                "The left shin is indented where the lift pinned it. Two badges came with the stretcher.",BodyPart.Abdomen,Care.Radiation | Care.Scan | Care.Blood | Care.Repair,4),
            new CriticalTemplate("Night-ward lift","The lift lost power. The pressure on this transfer slip was taken upstairs before the lights went out.",
                "The slip reads 114/74. Its time stamp is from the ward, before the move.",BodyPart.Chest,Care.None,4),
            new CriticalTemplate("Night-ward lift","The lift lost power. The pressure on this transfer slip was taken upstairs before the lights went out.",
                "The slip reads 114/74. Its time stamp is from the ward, before the move.",BodyPart.Chest,Care.Air | Care.Vent,4),
            new CriticalTemplate("Service rail fall",
                "Their foot caught under the service rail. They went down hard and haven't put weight on that shin since. The wrist they landed on has swollen up too.",
                "The left shin is swollen and angled. The skin has held.",
                BodyPart.LeftLowerLeg,Care.None,2),
            new CriticalTemplate("Maintenance cart collision",
                "The maintenance cart rolled back across the lane. I saw it catch them across the middle. They tried to stand, but that leg wouldn't take their weight.",
                "There is a broad bruise across the abdomen. The skin is closed, but their hands are cold and their wrist pulse is weak.",
                BodyPart.Abdomen,Care.Scan | Care.Blood | Care.Repair,3),
            new CriticalTemplate("Shots at the outer gate",
                "I heard several shots at the outer gate. We got them behind the shutter. There's blood on the sleeve and both trouser legs.",
                "The right sleeve is wet through. They are pale and struggling to keep their eyes open.",
                BodyPart.RightForearm,Care.Wound,3),
            new CriticalTemplate("Fallen support rod",
                "A support rack came loose above the loading lane. One rod went into their side. We left it in place and brought them straight here.",
                "A steel rod projects from the abdomen. The skin around it is darkening.",
                BodyPart.Abdomen,Care.Scan | Care.Blood | Care.Repair,4),
            new CriticalTemplate(ChaseTitle,
                "My brother grabbed his chest halfway through his shift. The nurse gave me these strips. He went limp as we got to your door.",
                "His shirt is damp with sweat. He doesn't respond, and his chest is still.",BodyPart.Chest,Care.ST | Care.VT | Care.Recur,4),
            new CriticalTemplate(ChaseTitle,
                "Luo said it felt like a weight on his chest. He threw up in the lift, then stopped answering me. The nurse sent this strip.",
                "His skin is grey and clammy. He doesn't respond, and his chest is still.",BodyPart.Chest,Care.ST | Care.VT | Care.Recur,4),
            new CriticalTemplate(SpareStampTitle,
                "My right arm, below the elbow. The cutter caught it before it stopped. Can you do something about the bleeding first, Doc?",
                "The right forearm ends below the elbow. Blood is coming through the pad.",
                BodyPart.RightForearm,Care.Wound,3),
            new CriticalTemplate(ServiceStepsBootTitle,
                "Left leg, below the knee. We got them out first. Nobody’s found the rest of the leg. Where’s the Medbay crew coming from, Doc?",
                "The left lower leg ends below the knee. The dressing is soaked through.",
                BodyPart.LeftLowerLeg,Care.Wound | Care.Blood,4),
            new CriticalTemplate(GloveLeftBehindTitle,
                "Left index finger. My glove’s still caught in the machine. They brought the rest of it in a cassette. Can it go back on, Doc?",
                "The left index finger is severed. A coworker brought the sealed cassette from the machine shop.",
                BodyPart.LeftHand,Care.Wound,4),
            new CriticalTemplate("Last kettle",
                "The kettle was all the canteen had left. I took something to finish the night shift. Now my hands won't stay still, Doc.",
                "Both hands shake. They can answer clearly, and their breathing is even.",BodyPart.RightHand,Care.None,2),
            new CriticalTemplate("Contract locker",
                "Their supervisor wanted the locker sealed before anyone called for help. I took this packet with me. They can barely keep their eyes open.",
                "They wake briefly when called. Their breaths have long gaps.",BodyPart.Head,Care.Air,3),
            new CriticalTemplate("Half a shift",
                "Could we talk off the record, Doc? I made it till lunch without another injector. Now my hands are shaking again.",
                "The patient is awake and breathing comfortably. Both hands tremble at rest.",BodyPart.RightHand,Care.None,3),
            new CriticalTemplate(RedTagTitle,
                "She caught her right arm on a crate latch two shifts ago. The skin went red overnight. This morning she got winded walking from the kitchen to the lift.",
                "The cut on the right forearm is hot and wet. The redness has spread past the cuff.",BodyPart.RightForearm,Care.Wound | Care.Infect | Care.Flow | Care.Vent,4),
            new CriticalTemplate(SecondWorkOrderTitle,
                "The freight lift ran before we'd cleared the track. A bracket hit her in the ribs. Her left trouser leg's soaked. My apprentice saw it happen, but he's still up there.",
                "The right chest moves less. The jacket has torn over the lower ribs.",BodyPart.Chest,Care.Scan | Care.Air,4),
            new CriticalTemplate(OneNameMissingTitle,
                "I found him on the stairs after the shielding alarm. He says his right hip took the landing. The shift sheet stops at eleven names. There were twelve of us in there.",
                "The right hip is bruised and painful to move. His breathing becomes shallow when he talks.",BodyPart.RightThigh,Care.Radiation | Care.Vent,4),
            new CriticalTemplate(OneRideApprovedTitle,
                "The building sent a ride that'll take me home. I was ready to get in, then the pressure in my chest came back. Can we find somewhere close with a cardiac ward?",
                "The patient presses a hand against the chest. Sweat beads along the hairline.",BodyPart.Chest,Care.ACS | Care.Recur,4),
            new CriticalTemplate(RevolutionCompanionTitle,
                "A crate slipped off the lift and cut my brother's left thigh. I kept the cloth pressed while they carried him here. He was talking when we left. Now I have to ask twice.",
                "The left thigh has a deep open cut. Blood is seeping through the cloth.",BodyPart.LeftThigh,Care.Wound,3),
            new CriticalTemplate("First aid from the stall",
                "I stood up at the stall and my vision went black. The stallkeeper caught me. I could hear him talking again before I left.",
                "The patient answers clearly. There is no injury to the scalp.",BodyPart.Head,Care.None,1),
            new CriticalTemplate("A quiet purchase",
                "Do you sell Oxymore here, Doc? It hurts every time I lift my left arm. I'm meant to load freight tonight.",
                "The front of the left shoulder hurts with lifting. The fingers are warm and the grip is steady.",BodyPart.LeftUpperArm,Care.None,2),
            new CriticalTemplate(PatrolTitle,
                "The gate lights went out. He was holding the rail with his right hand. Now he can't hold his pass. I haven't filed the report. Can you see him first?",
                "The patient is awake and breathing steadily.",BodyPart.Head,Care.None,2),
            new CriticalTemplate(LaundryQueueTitle,
                "I waited half my break at the charity clinic. The line's still at the lift. I've been coughing all night, and every deep breath hurts under my right ribs.",
                "",BodyPart.Chest,Care.None,1),
            new CriticalTemplate("The spare patch",
                "Their shoulder was hurting, so they used a patch from somebody's locker. I couldn't wake them up after the break. I brought the packet.",
                "They barely stir when called. There are long pauses between shallow breaths.",BodyPart.Head,Care.Air,2),
            new CriticalTemplate("Backup air line",
                "Their last two filtration runs were cut short. They went slack on the way back. The spare breathing bag won't fill.",
                "The card on the left forearm lists two incomplete filtration runs. The breathing line hangs slack.",
                BodyPart.LeftForearm,Care.Arrest | Care.Air | Care.Vent | Care.Circuit | Care.Salts | Care.ART,4),
            new CriticalTemplate("Double shift",
                "They took a second shift and skipped their meal break. Their heart started racing by the turnstile. They could still answer me in the lift.",
                "The wrist beats fast and unevenly. Both hands are shaking.",
                BodyPart.Chest,Care.AF | Care.Sync | Care.Glucose | Care.Flow | Care.ART,4),
        };
        public static int Seed(int baseSeed, int index)
        {
            if (index == CosmeticIndex) return ElectiveSeedBase + (int)((uint)baseSeed % 1000000);
            if (index >= LunchPlain && index <= NightBreathing)
                return RevisionSeedBase + (int)((uint)baseSeed % 1000000) * 14 + index - LunchPlain;
            if (index >= ServiceRailFall && index <= FallenSupportRod)
                return TraumaSeedBase + (int)((uint)baseSeed % 1000000) * TraumaSeedSlots + index - ServiceRailFall;
            if (IsChase(index))
                return ChaseSeedBase + (int)((uint)baseSeed % 1000000) * ChaseSeedSlots + index - ChaseClustered;
            if (IsLimbLoss(index))
                return LimbLossSeedBase + (int)((uint)baseSeed % 1000000) * LimbLossSeedSlots + index - SpareStamp;
            if (index == GloveLeftBehind) return FingerReplantSeedBase + (int)((uint)baseSeed % 1000000);
            if (index == ContractLocker && ((uint)baseSeed & 7) == 4)
                return NightmareCapSeedBase + (int)((uint)baseSeed % 1000000);
            if (index == BriefFaint) return FirstAidSeedBase + (int)((uint)baseSeed % 1000000);
            if (index == QuietPurchase) return QuietPurchaseSeedBase + (int)((uint)baseSeed % 1000000);
            if (index == PatrolBlackout) return PatrolBlackoutSeedBase + (int)((uint)baseSeed % 1000000);
            if (index == LaundryQueue) return LaundryQueueSeedBase + (int)((uint)baseSeed % 1000000);
            if (index == FentanylExposure) return FentanylSeedBase + (int)((uint)baseSeed % 1000000);
            if (IsGradeFourChallenge(index))
                return GradeFourChallengeSeedBase + (int)((uint)baseSeed % 1000000) * GradeFourChallengeCount + index - BackupAirLine;
            if (IsNativeMedicineChart(index))
                return NativeMedicineSeedBase+(int)((uint)baseSeed%1000000)*NativeMedicineSeedSlots+index-LastKettle;
            if (index >= RedTag && index <= OneRideApproved)
                return FollowOnSeedBase + (index-RedTag)*FollowOnSeedInterval + (int)((uint)baseSeed % FollowOnSeedInterval);
            if (index == RevolutionCompanion) return RevolutionCompanionSeedBase + (int)((uint)baseSeed % 1000000);
            if (index < 0 || index >= Slots) throw new ArgumentOutOfRangeException(nameof(index));
            return SeedBase + (int)((uint)baseSeed % 1000000) * Slots + index;
        }
        public static int IndexForSeed(int seed)
        {
            if (IsSponsoredRod(seed)) return FallenSupportRod;
            if (seed>=ScarSeedBase && seed<ScarSeedBase+3000000) return CosmeticIndex;
            if (seed >= ElectiveSeedBase && seed < ElectiveSeedBase + 1000000) return CosmeticIndex;
            if (seed >= RevisionSeedBase && seed < RevisionSeedBase + 14000000) return LunchPlain + (seed - RevisionSeedBase) % 14;
            if (seed >= TraumaSeedBase && seed < TraumaSeedBase + TraumaSeedSlots * 1000000)
                return ServiceRailFall + (seed - TraumaSeedBase) % TraumaSeedSlots;
            if (seed >= ChaseSeedBase && seed < ChaseSeedBase + ChaseSeedSlots * 1000000)
                return ChaseClustered + (seed - ChaseSeedBase) % ChaseSeedSlots;
            if (seed >= LimbLossSeedBase && seed < LimbLossSeedBase + LimbLossSeedSlots * 1000000)
                return SpareStamp + (seed - LimbLossSeedBase) % LimbLossSeedSlots;
            if (seed >= FingerReplantSeedBase && seed < FingerReplantSeedBase + 1000000) return GloveLeftBehind;
            if (seed >= NativeMedicineSeedBase && seed < NativeMedicineSeedBase + 1000000*NativeMedicineSeedSlots)
                return LastKettle+(seed-NativeMedicineSeedBase)%NativeMedicineSeedSlots;
            if (seed >= FollowOnSeedBase && seed < FollowOnSeedBase + (OneRideApproved-RedTag+1)*FollowOnSeedInterval)
                return RedTag + (seed-FollowOnSeedBase)/FollowOnSeedInterval;
            if (seed >= RevolutionCompanionSeedBase && seed < RevolutionCompanionSeedBase+1000000) return RevolutionCompanion;
            if (IsBoughtOxymore(seed)) return HalfShift;
            if (IsNightmareCap(seed)) return ContractLocker;
            if (seed >= FirstAidSeedBase && seed < FirstAidSeedBase+1000000) return BriefFaint;
            if (seed >= QuietPurchaseSeedBase && seed < QuietPurchaseSeedBase+1000000) return QuietPurchase;
            if (IsQuietRecovery(seed)) return HalfShift;
            if (seed >= PatrolBlackoutSeedBase && seed < PatrolBlackoutSeedBase+1000000) return PatrolBlackout;
            if (seed >= LaundryQueueSeedBase && seed < LaundryQueueSeedBase+1000000) return LaundryQueue;
            if (seed >= FentanylSeedBase && seed < FentanylSeedBase+1000000) return FentanylExposure;
            if (seed >= GradeFourChallengeSeedBase && seed < GradeFourChallengeSeedBase + 1000000 * GradeFourChallengeCount)
                return BackupAirLine + (seed - GradeFourChallengeSeedBase) % GradeFourChallengeCount;
            return seed < SeedBase || seed >= SeedBase + Slots * 1000000 ? -1 : (seed - SeedBase) % Slots;
        }

        internal static bool IsRevolutionSeed(int seed) => seed == ClinicSession.RevolutionWoundSeed ||
            IndexForSeed(seed) == RevolutionCompanion;
        internal static bool SmokeMaskSlips(int seed)
        { return IndexForSeed(seed) == VentSmoke && (((seed - SeedBase) / Slots) & 1) == 0; }
        internal static bool CargoStrapHasPleuralBlood(int seed)
        { return IndexForSeed(seed) == CargoStrap && (((seed - SeedBase) / Slots) & 1) != 0; }
        internal static bool IsUnlabeledDreamDust(int seed) =>
            IndexForSeed(seed) == 24 && (seed-SeedBase)/Slots % 4 == 2;
        internal static bool SpareCassetteWithPatient(int seed) =>
            IndexForSeed(seed) == SpareStamp && ((seed - LimbLossSeedBase) / LimbLossSeedSlots & 1) == 0;
        internal static CriticalTemplate Get(int index) { return Cases[index]; }
        internal static CriticalTemplate Variant(int seed,int index)
        {
            var t = Cases[index];
            if (index == ChaseClustered && ((seed-ChaseSeedBase)/ChaseSeedSlots & 1) != 0)
                return new CriticalTemplate(t.Title,
                    "The nurse gave me two strips. Luo said it felt like somebody was sitting on his chest. He was still walking till his legs gave out at your window.",
                    t.Finding,t.Site,t.Care,t.Tier);
            if (IsQuietRecovery(seed)) return new CriticalTemplate("Off the freight shift",
                "I swapped out of loading tonight. I don't like how fast I reach for the injector now. Can I talk to you about it?",
                t.Finding,t.Site,t.Care,t.Tier);
            if (HasQuietPurchaseHistory(seed)) return new CriticalTemplate(t.Title,
                "Could I get one Oxymore? My left shoulder is killing me when I load crates. My partner told me to come here before I go back.",
                t.Finding,t.Site,t.Care,t.Tier);
            if (IsBoughtOxymore(seed)) return new CriticalTemplate("Back after the shift",
                "Remember the Oxymore I got here? I brought the empty injector. I keep reaching for another whenever my hands start to shake.",
                t.Finding,t.Site,t.Care,t.Tier);
            if (IsNightmareCap(seed)) return new CriticalTemplate("The lunch tin",
                "We shared lunch by the lockers. He took a bite from his own tin. First he said the floor was moving, then he slid off the bench.",
                "Their eyes open when called, then drift shut. The breathing slows between replies.",t.Site,t.Care,t.Tier);
            if (index == LastKettle && (NativeMedicineVariant(seed) & 1) != 0)
                return new CriticalTemplate(t.Title,t.History,"Both hands shake. They are sweating and having trouble concentrating.",
                    t.Site,Care.Glucose,t.Tier);
            if (IsSponsoredRod(seed)) return new CriticalTemplate("The door they held open",
                "Someone had to hold the gate for the evacuees. He leaned into it and the locking rod went through his side. We got everyone out, Doc. He’s the last one.",
                t.Finding,t.Site,t.Care,t.Tier);
            if (index == RedTag && (seed & 1) != 0) return new CriticalTemplate(t.Title,
                "She thought it was the wash they use on the trays. Then the cut on her right arm went red past the cuff. Can she sit? She can't get the words out.",
                t.Finding,t.Site,t.Care,t.Tier);
            int variation = (seed - SeedBase) / Slots;
            if (IsUnlabeledDreamDust(seed)) return new CriticalTemplate("Unlabeled vial",
                "I saw them take Dream Dust from that vial. I don't know what else they took.",
                "The companion saw them use Dream Dust. Their breathing is shallow.",
                t.Site,t.Care,t.Tier);
            if ((variation & 1) == 0) return t;
            switch (index)
            {
                case 0: return new CriticalTemplate("Breaker cabinet",
                    "The cabinet flashed. They fell against the rail and won't wake up. There's a mark on their right forearm, near the wrist.",
                    "A small contact mark beside the wrist. The patient does not respond.",
                    BodyPart.RightForearm,t.Care,t.Tier);
                case 21: return new CriticalTemplate("Split loading pallet",
                    "A broken metal slat caught their side. The coat is dark around a tiny tear.",
                    "The small side wound hides deep abdominal tenderness.",
                    t.Site,t.Care,t.Tier);
                case CargoStrap:
                    if ((variation & 2) != 0)
                        return new CriticalTemplate(t.Title,
                            "The buckle slammed into the middle of their chest. They grabbed their ribs and dropped to their knees.",
                            "One side of the chest moves less. Their lips have gone pale.",t.Site,t.Care,t.Tier,myocardialTrauma:true);
                    return new CriticalTemplate(t.Title,t.History,
                        "One side of the chest moves less. Their lips have gone pale.",t.Site,t.Care,t.Tier);
                case 24: return new CriticalTemplate("Borrowed injector",
                    "There's an empty Oxymore injector in the work bag. Their breathing slowed before anyone noticed.",
                    "The injector label says Oxymore. Their breaths are shallow and far apart.",
                    t.Site,t.Care,t.Tier);
                case 33: return new CriticalTemplate("Shielded cargo hatch",
                    "A shielding alarm rang during loading. The crew changed their coat and brought the exposure badge.",
                    "The exposure badge has changed color. The skin under the collar is hot and tender.",
                    t.Site,Care.Radiation,t.Tier);
                default: return t;
            }
        }
        public static string Title(int index) { return Cases[index].Title; }
        public static int Tier(int index) { return Cases[index].Tier; }
        public static bool NeedsShock(int index)
        { return Cases[index].Has(Care.VF | Care.VT | Care.SVT | Care.Recur | Care.Sync | Care.ST | Care.ACS); }
        public static CriticalGear RequiredGear(int index)
        {
            if (IsChase(index)) return CriticalGear.Manual | CriticalGear.Monitor4 | CriticalGear.TwelveLead |
                CriticalGear.Ultrasound | CriticalGear.Surgery;
            if (index == OneRideApproved) return CriticalGear.TwelveLead | CriticalGear.Monitor4;
            if (index == OneNameMissing) return CriticalGear.None;
            var t = Cases[index];
            var gear = CriticalGear.None;
            if (t.Has(Care.ST | Care.ACS)) gear |= CriticalGear.TwelveLead | CriticalGear.Monitor3;
            if (t.Has(Care.Sync)) gear |= CriticalGear.Manual | CriticalGear.Monitor3;
            if (index == BreakerPulse || index == BreakerLoss) gear |= CriticalGear.TwelveLead;
            if (t.Has(Care.ART)) gear |= CriticalGear.Arterial | CriticalGear.Monitor3;
            if (t.Has(Care.Salts)) gear |= CriticalGear.Laboratory;
            if (t.Has(Care.Flow)) gear |= CriticalGear.Pump | CriticalGear.Monitor3;
            if (t.Has(Care.Vent)) gear |= CriticalGear.Ventilator | CriticalGear.Monitor4;
            if (t.Has(Care.Blood)) gear |= CriticalGear.BloodStation;
            if (t.Has(Care.Scan)) gear |= CriticalGear.Ultrasound;
            // Everyday source control can also be handed to the booked Medbay crew.
            if (index == Count || index == CosmeticIndex) gear |= CriticalGear.Surgery;
            return gear;
        }
        public static string[] RequiredStock(int index)
        {
            if (index == RedTag) return Array.Empty<string>();
            if (IsChase(index)) return new[] { "heparin", "sterile" };
            var keys = new List<string>();
            var t = Cases[index];
            if (t.Has(Care.Infect)) keys.Add("broadguard");
            if (index == LastKettle || t.Has(Care.Glucose)) keys.Add("glucorescue");
            if (t.Has(Care.Slow | Care.Allergy | Care.Bronch)) keys.Add("pulselift");
            if (t.Has(Care.Flow | Care.Salts)) keys.Add("clearflow");
            if (t.Has(Care.Blood)) keys.Add("redblood");
            if (index == Count || index == CosmeticIndex) keys.Add("sterile");
            return keys.ToArray();
        }
        public static bool NeedsGlucose(int index) { return index == LastKettle || index == BriefFaint || index == PatrolBlackout || Cases[index].Has(Care.Neuro | Care.Glucose); }
        public static bool NeedsDrugs(int index)
        { return IsChase(index) || index == LastKettle || Cases[index].Has(Care.Infect | Care.Glucose | Care.Slow | Care.Allergy | Care.Bronch | Care.Flow | Care.Salts); }
    }
}

