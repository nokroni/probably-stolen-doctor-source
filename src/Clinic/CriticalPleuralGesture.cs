using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ProcedureGesture
    {
        internal const int DrainToolHomeX = 54, DrainToolHomeY = 81;
        internal const int DrainGuideX = 146, DrainGuideY = 81;
        internal const int DrainLeverStartX = 215, DrainLeverEndX = 280, DrainLeverY = 139;
        internal double DrainToolX { get; private set; } = DrainToolHomeX;
        internal double DrainToolY { get; private set; } = DrainToolHomeY;
        internal double DrainLeverX { get; private set; } = DrainLeverStartX;
        internal bool DrainToolDocked { get; private set; }
        internal bool ChestDrainCollectsBlood { get; set; }

        private bool HandleChestDrain(ProcedurePointer input,double x,double y)
        {
            if (input == ProcedurePointer.Down)
            {
                _grip = Grip.None;
                _dragReceived = false;
                if (!DrainToolDocked && Near(x,y,DrainToolX,DrainToolY,18))
                    Grab(Grip.DrainTool,x-DrainToolX,y-DrainToolY);
                else if (DrainToolDocked && Near(x,y,DrainLeverX,DrainLeverY,18))
                    Grab(Grip.DrainLever,x-DrainLeverX,y-DrainLeverY);
                return false;
            }
            if (_grip != Grip.DrainTool && _grip != Grip.DrainLever) return false;
            bool inside = x >= 0 && x <= Width && y >= 0 && y <= Height;
            if (input == ProcedurePointer.Drag && inside) _dragReceived = true;
            if (_grip == Grip.DrainTool)
            {
                if (input == ProcedurePointer.Drag && inside)
                {
                    DrainToolX = x - _offsetX;
                    DrainToolY = y - _offsetY;
                }
                if (input == ProcedurePointer.Up)
                {
                    DrainToolDocked = inside && _dragReceived && Near(x-_offsetX,y-_offsetY,DrainGuideX,DrainGuideY,15);
                    DrainToolX = DrainToolDocked ? DrainGuideX : DrainToolHomeX;
                    DrainToolY = DrainToolDocked ? DrainGuideY : DrainToolHomeY;
                    _grip = Grip.None;
                }
                return false;
            }
            if (input == ProcedurePointer.Drag && inside)
                DrainLeverX = Math.Max(DrainLeverStartX,Math.Min(DrainLeverEndX,x-_offsetX));
            if (input != ProcedurePointer.Up) return false;
            bool done = inside && _dragReceived && Near(x-_offsetX,y-_offsetY,DrainLeverEndX,DrainLeverY,13);
            DrainLeverX = done ? DrainLeverEndX : DrainLeverStartX;
            _grip = Grip.None;
            return done;
        }
    }
}
