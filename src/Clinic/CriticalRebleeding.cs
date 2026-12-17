using System;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum ReturnBleed { None, Loose, Concealed, Systemic }
    internal enum BleedStep { Dormant, Watch, Examine, Investigate, Support, Recover, Resolved, Prevented, Compared }

    public sealed partial class ClinicSession
    {
        internal ReturnBleed BleedKind { get; private set; }
        internal BleedStep BleedPhase { get; private set; }
        private Action<int> saveBleed;
        private double bleedSince, bleedPeak;
        private bool InfectionRisk => _criticalIndex is CriticalCatalog.BunkhousePneumonia or CriticalCatalog.BoilerWatch;
        internal int BleedPractice => InfectionRisk ? 4 : (int)BleedKind;
        internal bool BleedAlert => BleedPhase is BleedStep.Examine or BleedStep.Investigate or BleedStep.Support;
        internal bool BleedInProgress => BleedAlert || BleedPhase is BleedStep.Watch or BleedStep.Recover;
        // An identified multi-site bleed or internal bleed gets the nearby response team.
        // Never lengthen its ETA after support or resetting the findings.
        internal bool PriorityBleedCall => BleedKind is ReturnBleed.Concealed or ReturnBleed.Systemic &&
            BleedPhase>=BleedStep.Investigate && BleedPhase!=BleedStep.Prevented;
        internal bool BleedCanTransfer => BleedAlert && BleedPhase!=BleedStep.Examine &&
            BleedKind!=ReturnBleed.Loose && CrewBooked && CriticalCrewSeconds==0 && _hasPulse &&
            IsCriticalAlive && !HandsOccupied && !_view.CprActive && (InfectionRisk || DressingsRemaining==0);
        internal bool BleedLab => BleedPhase==BleedStep.Investigate && BleedKind==ReturnBleed.Systemic;
        internal bool BleedScan => BleedPhase==BleedStep.Investigate && BleedKind==ReturnBleed.Concealed;
        internal const string ClotResult="Platelets low, clotting time prolonged, fibrinogen low. Possible DIC.";
        internal const string ClotImproved="Compared with the first sample: clotting faster, fibrinogen up, platelets still low.";
        internal const string ClotUnchanged="No change since the last sample. See the result in the chart.";
        internal bool ClotFollowUp => BleedKind==ReturnBleed.Systemic && BleedPhase==BleedStep.Resolved;
        internal bool ClotSampleCurrent => BleedKind==ReturnBleed.Systemic &&
            BleedPhase is BleedStep.Support or BleedStep.Recover or BleedStep.Compared;
        internal const string HiddenResult="New abdominal fluid. Keep pressure supported for surgical transfer.";
        private const string LooseEdge="The edge of the right forearm dressing is slipping.";
        private const string NewSpots="New pinpoint bruises on both arms. The gums are oozing.";
        private const string PunctureBlood="Blood at the puncture and new pinpoint bruises.";
        internal string BleedFinding => BleedKind==ReturnBleed.Loose ? LooseEdge :
            BleedKind==ReturnBleed.Concealed ? "Dry dressings. New tenderness low in the abdomen." :
            _arterialConnected || _chemSampled ? PunctureBlood : NewSpots;
        internal static bool SecondaryArmFinding(string observation) =>
            observation is LooseEdge or NewSpots or PunctureBlood;

        // A fitted dressing describes the original wound. Do not let it hide a subsequent
        // finding or show that finding before the player has examined the site.
        internal string CurrentBleedFinding(BodyPart site)
        {
            if (!BleedSite(site)) return null;
            return BleedPhase switch
            {
                BleedStep.Investigate => BleedFinding,
                BleedStep.Support when BleedKind==ReturnBleed.Concealed => HiddenResult,
                BleedStep.Support when BleedKind==ReturnBleed.Systemic => ClotResult,
                BleedStep.Recover => BleedCue,
                BleedStep.Resolved or BleedStep.Compared when BleedKind==ReturnBleed.Systemic =>
                    BleedPhase==BleedStep.Compared ? ClotImproved : "No fresh bleeding. Continue care for the original injury or illness.",
                _ => null
            };
        }
        internal bool BleedNeedsFlow => BleedInProgress && _criticalIndex==CriticalCatalog.BoilerWatch &&
            !_infused && _pumpEnd<=0 && _hasPulse && !HandsOccupied;
        internal const string InfusionCue="Measure pressure and review the infusion pump.";
        internal string BleedFlowCue => !RecentPressure ? BloodPressureCue :
            LowPressureObserved ? InfusionCue : null;
        internal string BleedCue => BleedPhase switch
        {
            BleedStep.Watch when InfectionRisk=>"The hands are getting colder. Watch for new marks.",
            BleedStep.Watch=>"Watch for fresh bleeding.",
            BleedStep.Examine=>"Something changed. Run Body exam again.",
            BleedStep.Investigate when BleedKind==ReturnBleed.Loose=>"Select the right forearm and secure the loose edge.",
            BleedStep.Investigate when BleedKind==ReturnBleed.Concealed=>"Scan the abdomen or call Medbay for surgical transfer.",
            BleedStep.Investigate=>"Scattered bruises. Test clotting or call Medbay.",
            BleedStep.Support when BleedKind==ReturnBleed.Concealed=>"Fluid on scan. Request surgical transfer.",
            BleedStep.Support=>"Possible DIC. Use the supplied pack and control the cause.",
            BleedStep.Recover=>"Bleeding is easing. Watch the pressure.",
            _=>null
        };
        internal int BleedSeconds => Math.Max(0,(int)Math.Ceiling(bleedSince+(BleedPhase==BleedStep.Watch ? 8 : 6)-_time));
        internal double BleedDrop => BleedAlert ? Math.Min(BleedKind==ReturnBleed.Loose ? 9 : 25,(_time-bleedSince)*1.15+bleedPeak) :
            BleedPhase==BleedStep.Recover ? bleedPeak*Math.Max(0,1-(_time-bleedSince)/6) : 0;

        // Zero belongs to old visits. A saved negative value is a completed negative draw.
        internal int DrawBleed()
        {
            if (_licenseTier<3 || !InfectionRisk && _criticalIndex!=CriticalCatalog.GateCrossfire) return -1;
            uint draw=AdmissionSample(_seed ^ 0x569cb64);
            if (DiseaseComplicationDraw(draw,InfectionRisk ? 6 : 8)) return (int)ReturnBleed.Systemic;
            if (InfectionRisk) return -1;
            return (draw%100) switch { >=80 and <90 => 1, >=90 => 2, _=> -1 };
        }
        internal void BindBleed(int saved,Action<int> persist=null)
        {
            if (saved<=0 || (!InfectionRisk && _criticalIndex!=CriticalCatalog.GateCrossfire)) return;
            int kind=saved%10, state=saved/10;
            if (kind<1 || kind>3 || state>(int)BleedStep.Compared || state==(int)BleedStep.Compared && kind!=3 || InfectionRisk && kind!=3) return;
            BleedKind=(ReturnBleed)kind;
            BleedPhase=(BleedStep)state;
            bleedSince=_time;
            saveBleed=persist;
            if (BleedPhase>=BleedStep.Support && BleedPhase!=BleedStep.Prevented)
            {
                if (BleedKind==ReturnBleed.Systemic) SampleFinding=BleedPhase==BleedStep.Compared ? ClotImproved : ClotResult;
                if (BleedKind==ReturnBleed.Concealed) ScanFinding=HiddenResult;
            }
        }
        private void ChangeBleed(BleedStep next,string note)
        {
            bleedPeak=BleedDrop;
            BleedPhase=next;
            bleedSince=_time;
            saveBleed?.Invoke(10*(int)next+(int)BleedKind);
            if (note!=null) Emit(ClinicEventKind.Treatment,note,finding:true);
        }
        private void AdvanceBleed()
        {
            if (BleedKind==ReturnBleed.None || !IsCriticalAlive) return;
            if (BleedPhase==BleedStep.Dormant && (InfectionRisk ? _criticalExam>=0 : _bleedingControlledAt>=0))
                ChangeBleed(BleedStep.Watch,InfectionRisk ? "The hands are getting colder. Watch for new marks." : "The dressing is holding. Watch for fresh blood.");
            if (BleedPhase==BleedStep.Watch)
            {
                if (InfectionRisk && _packGiven)
                    ChangeBleed(BleedStep.Prevented,"Early treatment contained the infection. No new bleeding.");
                else if (_time>=bleedSince+8)
                    ChangeBleed(BleedStep.Examine,InfectionRisk ? "New marks are spreading up the arms." : "Doctor, there's more blood.");
            }
            if (BleedPhase==BleedStep.Recover && _time>=bleedSince+6)
                ChangeBleed(BleedStep.Resolved,"No fresh bleeding. Continue care for the original injury or illness.");
        }
        private string RevealBleed(BodyPart site)
        {
            if (BleedPhase!=BleedStep.Examine || site!=BodyPart.None && !BleedSite(site)) return null;
            ChangeBleed(BleedStep.Investigate,null);
            return BleedFinding;
        }
        private bool BleedSite(BodyPart site) => BleedKind switch {
            ReturnBleed.Loose=>site==BodyPart.RightForearm,
            ReturnBleed.Concealed=>site==BodyPart.Abdomen,
            _=>site==BodyPart.LeftForearm || site==BodyPart.RightForearm };
        internal bool CanSecureBleed => IsCriticalAlive && _hasPulse && !HandsOccupied && !_view.CprActive &&
            (BleedPhase==BleedStep.Investigate && BleedKind==ReturnBleed.Loose ||
             BleedPhase==BleedStep.Support && BleedKind==ReturnBleed.Systemic);
        internal bool SecureBleed(BodyPart site)
        {
            if (!CanSecureBleed || BleedKind==ReturnBleed.Loose && site!=BodyPart.RightForearm) return false;
            ChangeBleed(BleedStep.Recover,null);
            return Accept(BleedKind==ReturnBleed.Loose ? "Edge secured. The underlying layers stayed in place." :
                "Station pack applied. Check the original cause as well.",finding:true);
        }
    }
}
