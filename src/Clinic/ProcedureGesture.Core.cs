namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ProcedureGesture
    {
        internal const int CoreTrayX = 60, CoreDockX = 152, CoreRailX = 206, CoreStopX = 264, CoreLockX = 263;
        internal const int CoreDockY = 78, CoreGuideY = 124, CoreRailY = 81, CoreLockY = 142;
        internal int CoreStep { get; private set; }
        internal double CoreX { get; private set; }
        internal double CoreY { get; private set; }
        internal bool CorePicked { get; private set; }
        private bool _coreTravelValid;
        internal bool IsCoreProcedure => Treatment == PartTreatment.CoreCapture ||
            Treatment == PartTreatment.CoreSeal || Treatment == PartTreatment.CoreReplant;
        internal int CoreStepCount => Treatment == PartTreatment.CoreSeal ? 2 : 4;
        internal bool CoreSlider => CoreStep == 2 && Treatment == PartTreatment.CoreCapture;
        internal int CoreGripX => CoreStep == CoreStepCount-1 ? CoreLockX : CoreSlider ? CoreRailX : CoreTrayX;
        internal int CoreGripY => CoreStep == CoreStepCount-1 ? CoreLockY : CoreStep == 1 ? CoreGuideY :
            CoreStep == 2 ? CoreSlider ? CoreRailY : 148 : CoreDockY;
        internal int CoreTargetX => CoreStep == CoreStepCount-1 ? CoreLockX : CoreSlider ? CoreStopX :
            CoreStep == 2 ? 184 : CoreDockX;
        internal int CoreTargetY => CoreStep == 2 && !CoreSlider ? CoreGuideY : CoreGripY;

        private bool HandleCore(ProcedurePointer input,double x,double y)
        {
            if (CoreStep >= CoreStepCount) return false;
            if (input == ProcedurePointer.Down)
            {
                _grip = Grip.None;
                _dragReceived = false;
                bool fromTray = Near(x,y,CoreGripX,CoreGripY,18);
                bool targetTap = CorePicked && !CoreSlider && Near(x,y,CoreTargetX,CoreTargetY,18);
                if (!fromTray && !targetTap) { CorePicked = false; return false; }
                _grip = Grip.Core;
                _coreTravelValid = true;
                CoreX = x; CoreY = y;
                return false;
            }
            if (_grip != Grip.Core) return false;
            CoreX = x; CoreY = y;
            if (input == ProcedurePointer.Drag)
            {
                _dragReceived = true;
                if (CoreSlider && (System.Math.Abs(y-CoreRailY)>14 || x<CoreRailX-13 || x>CoreStopX+13))
                    _coreTravelValid = false;
                return false;
            }

            bool inTarget = Near(x,y,CoreTargetX,CoreTargetY,18);
            bool finishStep = inTarget && (CoreStep == CoreStepCount-1 || _dragReceived || CorePicked);
            if (CoreSlider)
                finishStep = _dragReceived && _coreTravelValid && inTarget && System.Math.Abs(y-CoreRailY) <= 14;
            CorePicked = !finishStep && !_dragReceived && !CoreSlider && CoreStep < CoreStepCount-1 &&
                Near(x,y,CoreGripX,CoreGripY,18);
            _grip = Grip.None;
            if (finishStep) CoreStep++;
            return CoreStep == CoreStepCount;
        }
    }
}
