using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ProcedureGesture
    {
        internal const int SampleTrayX = 50, SampleContactX = 153, SampleAnalyzerX = 259, SampleY = 103;
        internal const string SampleTitle = "Collect a chemistry sample";
        internal const string SampleStartHint = "Drag the sampler to the mark, or tap each in turn.";
        internal const string SampleDockHint = "Drag the sample into the slot, or tap each in turn.";
        private const int SampleTolerance = 16;
        internal bool SampleCollected { get; private set; }
        internal bool SamplerSelected { get; private set; }
        internal int SamplerHomeX => SampleCollected ? SampleContactX : SampleTrayX;
        internal int SampleDestinationX => SampleCollected ? SampleAnalyzerX : SampleContactX;
        internal double SamplerX { get; private set; }
        internal double SamplerY { get; private set; }
        private bool _sampleTargetTap;

        private bool HandleChemistrySample(ProcedurePointer input, double x, double y)
        {
            if (!(x >= 0 && x <= Width && y >= 0 && y <= Height))
            {
                ResetSampler();
                return false;
            }
            if (input == ProcedurePointer.Down)
            {
                _dragReceived = false;
                _sampleTargetTap = SamplerSelected && Near(x,y,SampleDestinationX,SampleY,SampleTolerance);
                bool onSampler = Near(x,y,SamplerHomeX,SampleY,SampleTolerance);
                if (!_sampleTargetTap && !onSampler) { ResetSampler(); return false; }
                SamplerSelected = true;
                SamplerX = _sampleTargetTap ? x : SamplerHomeX;
                SamplerY = _sampleTargetTap ? y : SampleY;
                Grab(Grip.ChemistrySample,x-SamplerX,y-SamplerY);
                return false;
            }
            if (_grip != Grip.ChemistrySample) return false;
            SamplerX = x-_offsetX;
            SamplerY = y-_offsetY;
            if (input == ProcedurePointer.Drag)
            {
                _dragReceived = true;
                return false;
            }

            bool moving = _sampleTargetTap || _dragReceived;
            bool placed = moving && Near(SamplerX,SamplerY,SampleDestinationX,SampleY,SampleTolerance);
            ResetSampler(retainSelection:!moving && Near(SamplerX,SamplerY,SamplerHomeX,SampleY,SampleTolerance));
            if (!placed) return false;
            if (SampleCollected) return true;
            SampleCollected = true;
            return false;
        }

        private void ResetSampler(bool retainSelection = false)
        {
            _grip = Grip.None;
            _dragReceived = false;
            _sampleTargetTap = false;
            SamplerSelected = retainSelection;
        }
    }

    public sealed partial class ClinicSession
    {
        internal bool TryBeginChemistrySample(BodyPart site, Func<bool> complete)
        {
            if (complete == null) return Reject("Action is unavailable.");
            string issue = CriticalActionIssue(CriticalAction.SampleChemistry,site);
            if (issue != null) return Reject(issue);
            ActiveProcedure = new ProcedureGesture(site,PartTreatment.CollectChemistrySample);
            _completeProcedure = complete;
            return Accept(ProcedureGesture.SampleTitle);
        }
    }
}
