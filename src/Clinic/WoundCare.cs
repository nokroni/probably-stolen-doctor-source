using System;

namespace ProbablyStolenDoctor.Clinic
{
    // The original three decimal digits remain sufficient for one material. Mixed rolls
    // also preserve two bits per applied layer, starting with the innermost layer.
    internal readonly struct DressingCoverage
    {
        internal readonly DressingKind Kind;
        internal readonly int Applied, Required;
        private readonly int _materials;
        internal bool Full => Applied > 0 && Applied == Required;
        private DressingCoverage(DressingKind kind,int applied,int required,int materials)
        { Kind=kind; Applied=applied; Required=required; _materials=materials; }
        internal DressingKind LayerKind(int layer) => layer>=0 && layer<Applied ?
            (DressingKind)((_materials>>(2*layer))&3) : DressingKind.Included;
        internal DressingCoverage Append(DressingKind kind,int required) =>
            new DressingCoverage(kind,Applied+1,required,_materials | ((int)kind<<(2*Applied)));
        // Old saves recorded only the most recent material. Preserve that appearance for
        // existing layers when the historical order cannot be recovered.
        internal static DressingCoverage Uniform(DressingKind kind,int applied,int required)
        {
            int materials=0;
            for (int layer=0;layer<applied;layer++) materials |= (int)kind<<(2*layer);
            return new DressingCoverage(kind,applied,required,materials);
        }
        internal int Encode()
        {
            int summary=Required*100+(int)Kind*10+Applied;
            return _materials==Uniform(Kind,Applied,Required)._materials ? summary : _materials*1000+summary;
        }
        internal static DressingCoverage Decode(int value)
        {
            int summary=value%1000, applied=summary%10, required=summary/100;
            var kind=(DressingKind)(summary/10%10);
            if (value<=0 || required<3 || required>4 || applied<1 || applied>required ||
                kind < DressingKind.Included || kind > DressingKind.Topical) return default;
            int materials=value/1000;
            return materials==0 ? Uniform(kind,applied,required) : new DressingCoverage(kind,applied,required,materials);
        }
        internal bool Valid => Kind >= DressingKind.Included && Kind <= DressingKind.Topical &&
            Required >= 3 && Required <= 4 && Applied > 0 && Applied <= Required &&
            (_materials>>(2*Applied))==0 && LayerKind(Applied-1)==Kind;
    }

    public sealed partial class ClinicSession
    {
        internal const string HoldPressureCaption = "Hold pressure";
        internal const string ClearDebrisCaption = "Clear loose debris";
        internal const string InspectCoveredWound = "Use Body exam to check the covered site.";
        private int _grateDebrisRemoved;
        internal int RemovedGrateChips => _grateDebrisRemoved;
        private bool _toolsetCleanupComplete;
        private Func<bool> _commitToolsetCleanup;
        private double _woundPressureStarted = -1;
        private BodyPart _woundPressureSite;
        private readonly bool[] _pressurePrepared = new bool[(int)BodyPart.LeftFoot+1];
        internal const string PressureFirst = "Heavy bleeding. Hold pressure here until the ring fills, then wrap.";

        private bool NeedsPressureFirst(BodyPart site) =>
            HeavyBleeding(site) && !_pressurePrepared[(int)site] && DressingLayersApplied(site) == 0 &&
            !(PenetratingWound && !_rodCaptured && site == _critical.Site);
        private readonly DressingCoverage[] _dressings = new DressingCoverage[(int)BodyPart.LeftFoot + 1];
        private Func<BodyPart,DressingKind,int,int,bool> _postLayer;
        private Func<BodyPart,DressingKind,bool> _secureLayers;
        private Func<BodyPart,DressingKind,int> _rollRemainder;
        private Action<BodyPart> _removeWrap;

        public int DressingLayersApplied(BodyPart part) => part <= BodyPart.None || part > BodyPart.LeftFoot ? 0 :
            _dressings[(int)part].Applied;
        internal DressingKind DressingLayerKind(BodyPart part,int layer) =>
            part <= BodyPart.None || part > BodyPart.LeftFoot ? DressingKind.Included : _dressings[(int)part].LayerKind(layer);
        public int DressingLayersRequired(BodyPart part) => part <= BodyPart.None || part > BodyPart.LeftFoot ? 0 :
            LayerRequirement(part,_dressings[(int)part].Kind);
        internal int LayerRequirement(BodyPart part,DressingKind kind) =>
            Math.Max(_dressings[(int)part].Required,HeavyBleeding(part) && kind != DressingKind.Hemostatic ? 4 : 3);

        internal void BindBandageLayers(Func<BodyPart,int> read, Func<BodyPart,DressingKind,int,int,bool> post,
            Func<BodyPart,DressingKind,bool> secure,Func<BodyPart,bool> suppliedSecured,
            Func<BodyPart,DressingKind,int> remainder,Action<BodyPart> remove)
        {
            _postLayer = post;
            _secureLayers = secure;
            _rollRemainder = remainder;
            _removeWrap = remove;
            for (BodyPart part = BodyPart.Head; part <= BodyPart.LeftFoot; part++)
            {
                int record = read(part);
                if (record == 0) continue;
                var saved = DressingCoverage.Decode(record);
                if (!saved.Valid) continue;
                _dressings[(int)part] = saved;
                if (saved.Kind == DressingKind.Included && suppliedSecured(part))
                {
                    if (BurnReferral && part == BodyPart.RightForearm) _burnDressedAt = _time;
                    else if ((InjuryAt(part) & (PartInjury.Bleeding|PartInjury.Dressed)) == PartInjury.Bleeding)
                        CompleteDressing(part,record:false);
                }
            }
        }

        private void RemoveDressingLayers(BodyPart site)
        {
            _removeWrap?.Invoke(site);
            _dressings[(int)site] = default;
        }

        private void AttachWrapLayers(ProcedureGesture gesture)
        {
            if (!gesture.UsesWrap || gesture.Treatment == PartTreatment.Graft) return;
            int site = (int)gesture.Part;
            void ReadRemainder()
            {
                if (gesture.Dressing != DressingKind.Included && _rollRemainder != null)
                    gesture.WrapRollLayersRemaining = _rollRemainder(gesture.Part,gesture.Dressing);
            }
            ReadRemainder();
            gesture.BindWrapLayers(_dressings[site].Applied, next => {
                if (ActiveProcedure != gesture || next != _dressings[site].Applied+1) return false;
                if (_postLayer != null && !_postLayer(gesture.Part,gesture.Dressing,next,gesture.WrapLayersRequired)) return false;
                _dressings[site] = _dressings[site].Append(gesture.Dressing,gesture.WrapLayersRequired);
                ReadRemainder();
                return true;
            },layer=>_dressings[site].LayerKind(layer));
        }

        private bool CoveredWoundSite(BodyPart part) =>
            SecondWorkOrderVisit && part == BodyPart.LeftThigh && !WorkOrderThighObserved ||
            GrateVisit && (part == BodyPart.LeftFoot && !_bootOpened || part == BodyPart.RightHand && !_palmOpened) ||
            StoryLimb && part == StorySite && !_storyExamined;

        internal bool WoundExposedOrCovered(BodyPart part) => CoveredWoundSite(part) ||
            (VisibleInjury(part) & (PartInjury.Bleeding | PartInjury.Dressed)) == PartInjury.Bleeding;

        internal bool LooseDebrisVisible(BodyPart part) => GrateVisit && _seed == GratePalmSeed && _palmOpened &&
            part == BodyPart.RightHand && _grateDebrisRemoved != ProcedureGesture.AllDebris &&
            (InjuryAt(part) & (PartInjury.Bleeding | PartInjury.Dressed)) == PartInjury.Bleeding;

        internal bool MayUseToolsetCleanup(BodyPart part) => _licenseTier >= 3 && LooseDebrisVisible(part);

        internal bool StartToolsetCleanup(BodyPart part,Func<bool> commit)
        {
            if (!MayUseToolsetCleanup(part) || commit == null) return false;
            if (!TryTreatPart(part,PartTreatment.ClearDebris)) return false;
            _commitToolsetCleanup = commit;
            return Accept("Clear the chips with the surgery toolset.");
        }

        private string WoundCareIssue(BodyPart part, PartTreatment treatment)
        {
            if (CoveredWoundSite(part)) return InspectCoveredWound;
            if (SecondWorkOrderVisit && part == BodyPart.LeftThigh && FragmentNeedsBrace) return WorkOrderBraceCue;
            if (PenetratingWound && !_rodCaptured && part == _critical.Site) return "Brace the embedded object for transfer.";
            if (treatment == PartTreatment.ClearDebris && !LooseDebrisVisible(part)) return "No loose debris is visible here.";
            return (VisibleInjury(part) & (PartInjury.Bleeding | PartInjury.Dressed)) != PartInjury.Bleeding ?
                "No exposed bleeding needs pressure here." : null;
        }

        private void AdvanceWoundPressure()
        {
            var gesture = ActiveProcedure;
            if (gesture == null || !gesture.HoldingPressure) return;
            gesture.AdvancePressure(Step);
            if (gesture.PressurePrepared) _pressurePrepared[(int)gesture.Part] = true;
        }

        private void RecordPressureGesture(ProcedureGesture gesture, bool wasHeld)
        {
            if (!wasHeld && gesture.HoldingPressure)
            {
                _woundPressureStarted = _time;
                _woundPressureSite = gesture.Part;
            }
            else if (wasHeld && !gesture.HoldingPressure) CloseWoundPressure();
        }

        private void CloseWoundPressure()
        {
            if (_woundPressureStarted < 0) return;
            double elapsed = _time - _woundPressureStarted;
            if (elapsed > 0) CareJournal.Add(CareRecordKind.Pressure,_time,_woundPressureSite,secondaryValue:elapsed);
            if (elapsed >= 3) RecordEquipmentUse(ClinicEquipmentUse.Pressure,_woundPressureSite);
            _woundPressureStarted = -1;
            _woundPressureSite = BodyPart.None;
        }

        private double ExternalBleedRateMultiplier
        {
            get
            {
                var pressure = ActiveProcedure;
                double rate = 1 + .65 * ExtraAnticoagulation;
                if (DressingsRemaining > 0)
                {
                    double covered = 0;
                    for (BodyPart part = BodyPart.Head; part <= BodyPart.LeftFoot; part++)
                        if (_dressings[(int)part].Applied > 0 && (InjuryAt(part) & (PartInjury.Bleeding|PartInjury.Dressed)) == PartInjury.Bleeding)
                            covered += (double)_dressings[(int)part].Applied/DressingLayersRequired(part);
                    rate *= 1-.5*Math.Min(1,covered/DressingsRemaining);
                }
                if (pressure == null || !pressure.IsWoundCare) return rate;
                return rate * (1 - .75 * pressure.PressureControl / Math.Max(1, DressingsRemaining));
            }
        }

        internal bool TryWrapAfterPressure(ProcedureGesture pressure, DressingKind kind, Func<BodyPart,DressingKind,bool> spend)
        {
            if (pressure == null || pressure != ActiveProcedure || !pressure.IsWoundCare || pressure.Dragging || !pressure.PressurePrepared)
                return false;
            // Handoff between gestures is local. The stock callback still runs only after a valid wrap.
            ActiveProcedure = null;
            if (TryTreatPart(pressure.Part,PartTreatment.Dress,kind,spend)) return true;
            ActiveProcedure = pressure;
            RefreshView();
            return false;
        }

        private void RecordDebrisDrop(ProcedureGesture gesture, int previous)
        {
            if (gesture.Treatment != PartTreatment.ClearDebris || gesture.DebrisRemoved == previous) return;
            if (gesture.DebrisRemoved == ProcedureGesture.AllDebris && _commitToolsetCleanup != null)
            {
                var commit=_commitToolsetCleanup;
                _commitToolsetCleanup=null;
                if (!commit())
                {
                    CancelProcedure();
                    Reject("The toolset or the selected sterile kit is no longer available.");
                    return;
                }
                _toolsetCleanupComplete=true;
            }
            _grateDebrisRemoved = gesture.DebrisRemoved;
            CareJournal.Add(CareRecordKind.DebrisRemoval,_time,gesture.Part,value:1);
            if (_grateDebrisRemoved == ProcedureGesture.AllDebris) RecordBillableTreatment(ClinicEquipmentUse.Debris,gesture.Part);
            if (_grateDebrisRemoved == ProcedureGesture.AllDebris) Accept(_toolsetCleanupComplete ?
                "The toolset cleared the scrape. Cover it and check the dressing." : "Loose chips cleared. The scrape is still bleeding.");
        }
    }
}
