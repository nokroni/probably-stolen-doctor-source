using System;

namespace ProbablyStolenDoctor.Clinic
{
    public enum ProcedurePointer { Down, Drag, Up }

    // The panel projects native pointer events into this 320 x 200 workspace. Coordinates and
    // targets live here so drawing, hit testing and clinical completion use the same geometry.
    public sealed partial class ProcedureGesture
    {
        public const double Width = 320, Height = 200;
        public const double WrapX = 150, WrapY = 100, WrapRadius = 55;
        internal const double WrapRestRadius = 48;
        public const double FirstTargetX = 128, SecondTargetX = 172, TargetY = 100;
        public const double PlateTargetX = 150, PlateTargetY = 100;
        public const double SocketX = 141, SocketY = 91;
        internal const int ForeignBodyX = 158, ForeignBodyContactY = 126;
        internal const int BraceTrayX = 65, FirstBraceTrayY = 65, SecondBraceTrayY = 135;
        internal const int FirstBraceTargetX = ForeignBodyX - 18, SecondBraceTargetX = ForeignBodyX + 18;
        private const double PlateHomeX = 280, PlateHomeY = 41;
        private const double JointHomeX = 219, JointHomeY = 56;
        internal const double FullTurn = 2*Math.PI;
        internal const int WrapGripAllowance = 42;
        private const double WrapPullDistance = 4;
        private const double WrapEngageInward = 3.5, WrapEngageOutward = 48;
        private const double WrapHoldInward = 4.5, WrapHoldOutward = 60;
        private const double WrapContourRise = 10;
        private const double WrapRingInside = 36, WrapRingOutside = WrapRadius+WrapContourRise+WrapHoldOutward;
        private const double WrapCatchAngle = Math.PI/90, WrapPickupAngle = Math.PI/30;
        private static readonly Random SplintLayoutRandom = new Random();

        private enum Grip { None, Wrap, FirstBone, SecondBone, Plate, Joint, Scar, Brace, DrainTool, DrainLever, ChemistrySample, Pressure, Debris, Core }
        internal static readonly int[] ScarX = {76,113,153,192,233};
        internal static readonly int[] ScarY = {114,95,105,80,96};
        internal readonly int[] OutlineX, OutlineY;
        private readonly int _firstStartX, _firstStartY, _secondStartX, _secondStartY;
        public int ScarMarks { get; private set; }
        private Grip _grip;
        private double _offsetX, _offsetY, _pointerAngle;
        private bool _dragReceived;
        private bool _braceTargetTap;
        private bool _wrapTaut;
        private bool _wrapPulled;
        private double _wrapGripRadius;
        private int _lastWrapDirection = 1;

        public BodyPart Part { get; private set; }
        public PartTreatment Treatment { get; private set; }
        internal DressingKind Dressing { get; }
        internal bool ExtendedWrap { get; }
        public int WrapLayersRequired => ExtendedWrap ? 4 : 3;
        public const int LayersPerRoll = 6;
        public int? WrapRollLayersRemaining { get; internal set; }
        public int WrapLayersApplied { get; private set; }
        public double WrapSignedTravel { get; private set; }
        internal double PartialTurn { get; private set; }
        private Func<int,bool> _layLayer;
        private Func<int,DressingKind> _layerKind;
        internal DressingKind WrapLayerKind(int layer) => layer>=0 && layer<WrapLayersApplied ?
            (_layerKind?.Invoke(layer) ?? Dressing) : DressingKind.Included;
        internal bool StockInterrupted { get; private set; }
        public int MovingBone => !_dragReceived ? 0 : _grip == Grip.FirstBone ? 1 : _grip == Grip.SecondBone ? 2 : 0;
        public bool MovingJoint => _grip == Grip.Joint && _dragReceived;
        public bool UsesWrap { get { return Treatment == PartTreatment.Dress ||
            Treatment == PartTreatment.CoverBurn || Treatment == PartTreatment.CoverInfectedWound || Treatment == PartTreatment.Graft; } }
        public bool Dragging { get { return _grip != Grip.None; } }
        public double WrapAngle { get; private set; }
        internal double WrapClothAngle { get; private set; }
        internal double WrapRollRadius { get; private set; } = WrapRestRadius;
        internal int WrapDirection => _lastWrapDirection;
        internal double WrapSlack => Math.Clamp(Math.Max(_wrapTaut ? 0 :
            Math.Max(.28,(WrapPullTarget-WrapRollRadius)/9),
            Math.Abs(ShortTurn(WrapAngle-WrapClothAngle))/(Math.PI/3)),0,1);
        internal bool WrapPullIsLoose => !_wrapTaut;
        internal bool WrapNeedsEasing => WrapRollRadius > WrapPullTarget+WrapEngageOutward;
        internal double WrapPullTarget => TautWrapRadius(WrapAngle);
        internal static double TautWrapRadius(double angle)
        {
            // Transverse cuts are wider side to side. The working span has to follow that
            // contour within a forgiving band as the player pays cloth out around the limb.
            double along = Math.Cos(angle);
            return WrapRadius+WrapContourRise*along*along;
        }
        internal bool WrapNeedsTakeUp => Math.Abs(ShortTurn(WrapAngle-WrapClothAngle)) > WrapCatchAngle;
        public bool WrapReady { get; private set; }
        public double WrapProgress => (WrapLayersApplied+Math.Abs(PartialTurn)/FullTurn)/WrapLayersRequired;
        public bool WrapClockwise => PartialTurn >= 0;

        internal bool CurrentWrapCovers(double bearing)
        {
            if (PartialTurn==0) return false;
            double behindRoll=(PartialTurn>0 ? WrapClothAngle-bearing : bearing-WrapClothAngle)%FullTurn;
            if (behindRoll < 0) behindRoll+=FullTurn;
            return behindRoll<=Math.Abs(PartialTurn)+1e-8;
        }
        public bool FirstAligned { get; private set; }
        public bool SecondAligned { get; private set; }
        public double FirstX { get; private set; }
        public double FirstY { get; private set; }
        public double SecondX { get; private set; }
        public double SecondY { get; private set; }
        public double PlateX { get; private set; } = PlateHomeX;
        public double PlateY { get; private set; } = PlateHomeY;
        public double JointX { get; private set; } = JointHomeX;
        public double JointY { get; private set; } = JointHomeY;
        internal int SelectedBrace { get; private set; }
        internal double BraceX { get; private set; }
        internal double BraceY { get; private set; }
        internal bool MovingBrace => _grip == Grip.Brace && _dragReceived;

        internal ProcedureGesture(BodyPart part,PartTreatment treatment,bool narrow=false,
            DressingKind dressing=DressingKind.Included,bool extendedWrap=false,int debrisRemoved=0)
        {
            Part = part; Treatment = treatment;
            Dressing = dressing;
            ExtendedWrap = extendedWrap;
            DebrisRemoved = debrisRemoved;
            OutlineX=narrow ? new[]{ScarX[1],ScarX[2],ScarX[3]} : ScarX;
            OutlineY=narrow ? new[]{ScarY[1],ScarY[2],ScarY[3]} : ScarY;
            if (treatment != PartTreatment.Splint) return;
            lock (SplintLayoutRandom)
            {
                // Keep both drawn fragments apart from the outlines, plate and progress marks.
                bool firstAbove = SplintLayoutRandom.Next(2) == 0;
                FirstX = _firstStartX = SplintLayoutRandom.Next(52,100);
                SecondX = _secondStartX = SplintLayoutRandom.Next(206,231);
                FirstY = _firstStartY = firstAbove ? SplintLayoutRandom.Next(43,69) : SplintLayoutRandom.Next(132,157);
                SecondY = _secondStartY = firstAbove ? SplintLayoutRandom.Next(132,157) : SplintLayoutRandom.Next(43,69);
            }
        }

        internal bool Handle(ProcedurePointer input,double x,double y)
        {
            if (IsCoreProcedure) return HandleCore(input,x,y);
            if (IsWoundCare) return HandleWoundCare(input,x,y);
            if (Treatment == PartTreatment.CollectChemistrySample) return HandleChemistrySample(input,x,y);
            if (Treatment == PartTreatment.ChestDrain) return HandleChestDrain(input,x,y);
            // Cloth already wound stays in place even if the pointer leaves the ring or the canvas.
            if (WrapReady)
            {
                if (input == ProcedurePointer.Down && !Dragging && OnRing(x,y)) _grip = Grip.Wrap;
                return input == ProcedurePointer.Up && Release(true);
            }
            // Captured winding can extend beyond the surface. MoveWrap still checks the ring.
            bool continuingWrap = _grip == Grip.Wrap && input != ProcedurePointer.Down;
            if (!continuingWrap && !(x >= 0 && x <= Width && y >= 0 && y <= Height))
            {
                Release(false);
                return false;
            }
            if (input == ProcedurePointer.Down)
            {
                Release(false);
                if (Treatment == PartTreatment.SecureFragment)
                    GrabBrace(x,y);
                else if (Treatment == PartTreatment.MarkScar)
                {
                    int start = Math.Max(0,ScarMarks - 1);
                    if (!Near(x,y,OutlineX[start],OutlineY[start],13)) return false;
                    ScarMarks = start + 1;
                    Grab(Grip.Scar,0,0);
                }
                else if (UsesWrap)
                {
                    if (!OnRing(x,y)) return false;
                    double grabAngle = Math.Atan2(y-WrapY,x-WrapX);
                    if (!Near(x,y,WrapX+WrapRestRadius*Math.Cos(WrapAngle),WrapY+WrapRestRadius*Math.Sin(WrapAngle),WrapGripAllowance)) return false;
                    _pointerAngle = grabAngle;
                    _wrapGripRadius = WrapRollRadius = WrapDistance(x,y);
                    _grip = Grip.Wrap;
                }
                else if (Treatment == PartTreatment.Reduce)
                {
                    if (Near(x,y,JointX,JointY,21)) Grab(Grip.Joint,x-JointX,y-JointY);
                }
                else if (!FirstAligned && Near(x,y,FirstX,FirstY,21)) Grab(Grip.FirstBone,x-FirstX,y-FirstY);
                else if (!SecondAligned && Near(x,y,SecondX,SecondY,21)) Grab(Grip.SecondBone,x-SecondX,y-SecondY);
                else if (FirstAligned && SecondAligned && Math.Abs(x-PlateX)<=13 && Math.Abs(y-PlateY)<=13)
                    Grab(Grip.Plate,x-PlateX,y-PlateY);
                return false;
            }
            if (!Dragging || (input != ProcedurePointer.Drag && input != ProcedurePointer.Up)) return false;
            if (input == ProcedurePointer.Drag) _dragReceived = true;
            switch (_grip)
            {
                case Grip.Brace:
                    BraceX = x-_offsetX;
                    BraceY = y-_offsetY;
                    if (input == ProcedurePointer.Up) return Release(_dragReceived || _braceTargetTap);
                    break;
                case Grip.Scar:
                    if (ScarMarks < OutlineX.Length && Near(x,y,OutlineX[ScarMarks],OutlineY[ScarMarks],12)) ScarMarks++;
                    if (input == ProcedurePointer.Up) return Release(_dragReceived && ScarMarks == OutlineX.Length &&
                        Near(x,y,OutlineX[OutlineX.Length-1],OutlineY[OutlineY.Length-1],14));
                    break;
                case Grip.Wrap:
                    return MoveWrap(input,x,y);
                case Grip.FirstBone:
                    if (input == ProcedurePointer.Up) return Release(_dragReceived && Near(x,y,FirstX+_offsetX,FirstY+_offsetY,10));
                    FirstX = x-_offsetX; FirstY = y-_offsetY; break;
                case Grip.SecondBone:
                    if (input == ProcedurePointer.Up) return Release(_dragReceived && Near(x,y,SecondX+_offsetX,SecondY+_offsetY,10));
                    SecondX = x-_offsetX; SecondY = y-_offsetY; break;
                case Grip.Plate:
                    if (input == ProcedurePointer.Up) return Release(_dragReceived && Near(x,y,PlateX+_offsetX,PlateY+_offsetY,10));
                    PlateX = x-_offsetX; PlateY = y-_offsetY; break;
                case Grip.Joint:
                    if (input == ProcedurePointer.Up) return Release(_dragReceived && Near(x,y,JointX+_offsetX,JointY+_offsetY,10));
                    JointX = x-_offsetX; JointY = y-_offsetY; break;
            }
            return false;
        }

        private void Grab(Grip grip,double offsetX,double offsetY)
        { _grip = grip; _offsetX = offsetX; _offsetY = offsetY; }

        private bool MoveWrap(ProcedurePointer input,double x,double y)
        {
            if (!_dragReceived) return Release(false);
            double angle = Math.Atan2(y-WrapY,x-WrapX);
            double delta = ShortTurn(angle-_pointerAngle);
            // A jump across the limb is a dropped roll, not a turn of cloth.
            if (!OnRing(x,y) || Math.Abs(delta) > Math.PI/2+1e-8) return Release(false);
            _pointerAngle = angle;
            double previousAngle = WrapAngle, previousRadius = WrapRollRadius;
            WrapRollRadius = WrapDistance(x,y);
            double freeBefore = ShortTurn(WrapAngle-WrapClothAngle);
            WrapAngle += delta;
            double free = ShortTurn(WrapAngle-WrapClothAngle);
            double stretch = WrapRollRadius-WrapPullTarget;
            if (_wrapTaut && !StaysUnderTension(previousAngle,delta,previousRadius,WrapRollRadius)) _wrapTaut = false;
            if (!_wrapTaut)
            {
                _wrapGripRadius = Math.Min(_wrapGripRadius,WrapRollRadius);
                _wrapPulled |= WrapRollRadius >= _wrapGripRadius+WrapPullDistance;
                // Taking up tension does not bill the slip that led here. Return to the
                // last cloth contact before any new travel can wind or peel the strip.
                if (_wrapPulled && stretch >= -WrapEngageInward && stretch <= WrapEngageOutward)
                {
                    _wrapTaut = true;
                    if (Math.Abs(free) <= WrapPickupAngle) WrapAngle = WrapClothAngle;
                }
            }
            else
            {
                // Let the roll travel independently of the cloth while loose. Only the part of
                // a taut sweep beyond the previous contact can lay or peel actual material.
                bool catches = Math.Abs(freeBefore) <= 1e-8 ||
                    freeBefore*free <= 0 && Math.Abs(free-freeBefore) <= Math.PI/2+1e-8;
                if (catches)
                {
                    WrapClothAngle = WrapAngle;
                    WrapSignedTravel += free;
                    PartialTurn += free;
                    if (Math.Abs(PartialTurn)<1e-12) PartialTurn=0;
                    if (PartialTurn!=0) _lastWrapDirection = Math.Sign(PartialTurn);
                    if (Math.Abs(PartialTurn)+1e-8 >= FullTurn)
                    {
                        int next = WrapLayersApplied+1;
                        if (_layLayer != null && !_layLayer(next))
                        {
                            PartialTurn = 0;
                            StockInterrupted = true;
                            return Release(false);
                        }
                        WrapLayersApplied = next;
                        double excess = Math.Max(0,Math.Abs(PartialTurn)-FullTurn);
                        PartialTurn = next==WrapLayersRequired || excess<1e-12 ? 0 : Math.Sign(PartialTurn)*excess;
                        WrapReady = next==WrapLayersRequired;
                    }
                }
                else if (Math.Abs(free) <= WrapCatchAngle) WrapAngle = WrapClothAngle;
            }
            // Mouse-up can carry the final on-ring motion sample after a real drag.
            return input == ProcedurePointer.Up && Release(true);
        }

        private static bool StaysUnderTension(double angle,double delta,double fromRadius,double toRadius)
        {
            // Check between sparse pointer events too. A sweep cannot jump from one
            // side of a wide section to the other without paying out its longer span.
            int steps = Math.Max(1,(int)Math.Ceiling(Math.Abs(delta)/(Math.PI/12)));
            for (int step=1;step<=steps;step++)
            {
                double fraction = (double)step/steps;
                double radius = fromRadius+(toRadius-fromRadius)*fraction;
                // Pulling a little farther out stays taut. Moving too far inward still leaves slack.
                double stretch = radius-TautWrapRadius(angle+delta*fraction);
                if (stretch < -WrapHoldInward || stretch > WrapHoldOutward) return false;
            }
            return true;
        }

        private void GrabBrace(double x,double y)
        {
            _braceTargetTap = false;
            if (SelectedBrace != 0 && Near(x,y,BraceTargetX,ForeignBodyContactY,12))
            {
                _braceTargetTap = true;
                Grab(Grip.Brace,0,0);
                return;
            }
            int trayY;
            if (!FirstAligned && Near(x,y,BraceTrayX,FirstBraceTrayY,16))
            {
                SelectedBrace = 1;
                trayY = FirstBraceTrayY;
            }
            else if (!SecondAligned && Near(x,y,BraceTrayX,SecondBraceTrayY,16))
            {
                SelectedBrace = 2;
                trayY = SecondBraceTrayY;
            }
            else
            {
                SelectedBrace = 0;
                return;
            }
            BraceX = BraceTrayX;
            BraceY = trayY;
            Grab(Grip.Brace,x-BraceX,y-BraceY);
        }

        private int BraceTargetX => SelectedBrace == 1 ? FirstBraceTargetX : SecondBraceTargetX;

        // A focus change is not a MouseUp. Preserve the wound, turns and loose end
        // even when the player was holding a fully wound roll.
        internal void DropWrapGrip()
        {
            if (_grip == Grip.Wrap) Release(false);
        }

        // A bad drop returns only the item in hand to its tray. A bone already aligned stays in position.
        private bool Release(bool validDrag)
        {
            bool done = false;
            switch (_grip)
            {
                case Grip.Brace:
                    if (validDrag && Near(BraceX,BraceY,BraceTargetX,ForeignBodyContactY,12))
                    {
                        if (SelectedBrace == 1) FirstAligned = true;
                        else SecondAligned = true;
                        SelectedBrace = 0;
                        done = FirstAligned && SecondAligned;
                    }
                    else if (_dragReceived || _braceTargetTap)
                        SelectedBrace = 0;
                    break;
                case Grip.Scar:
                    done = validDrag && ScarMarks == OutlineX.Length;
                    break;
                case Grip.Wrap:
                    done = validDrag && WrapReady;
                    _wrapTaut = _wrapPulled = false;
                    if (!done)
                    {
                        WrapAngle = WrapClothAngle;
                        _wrapGripRadius = WrapRollRadius = WrapRestRadius;
                    }
                    break;
                case Grip.FirstBone:
                    FirstAligned = validDrag && Near(FirstX,FirstY,FirstTargetX,TargetY,10);
                    FirstX = FirstAligned ? FirstTargetX : _firstStartX;
                    FirstY = FirstAligned ? TargetY : _firstStartY;
                    break;
                case Grip.SecondBone:
                    SecondAligned = validDrag && Near(SecondX,SecondY,SecondTargetX,TargetY,10);
                    SecondX = SecondAligned ? SecondTargetX : _secondStartX;
                    SecondY = SecondAligned ? TargetY : _secondStartY;
                    break;
                case Grip.Plate:
                    done = validDrag && Near(PlateX,PlateY,PlateTargetX,PlateTargetY,10);
                    PlateX = done ? PlateTargetX : PlateHomeX;
                    PlateY = done ? PlateTargetY : PlateHomeY;
                    break;
                case Grip.Joint:
                    done = validDrag && Near(JointX,JointY,SocketX,SocketY,10);
                    JointX = done ? SocketX : JointHomeX;
                    JointY = done ? SocketY : JointHomeY;
                    break;
            }
            _grip = Grip.None; _dragReceived = false;
            return done;
        }

        private static bool OnRing(double x,double y)
        {
            double dx = x-WrapX, dy = y-WrapY, r2 = dx*dx + dy*dy;
            return r2 >= WrapRingInside*WrapRingInside && r2 <= WrapRingOutside*WrapRingOutside;
        }

        private static double WrapDistance(double x,double y) => Math.Sqrt((x-WrapX)*(x-WrapX)+(y-WrapY)*(y-WrapY));

        private static double ShortTurn(double delta) => Math.IEEERemainder(delta,FullTurn);

        internal void BindWrapLayers(int applied, Func<int,bool> lay, Func<int,DressingKind> layerKind=null)
        {
            WrapLayersApplied = applied;
            PartialTurn = 0;
            WrapReady = applied == WrapLayersRequired;
            _layLayer = lay;
            _layerKind = layerKind;
        }

        private static bool Near(double x,double y,double targetX,double targetY,double radius)
        {
            double dx = x-targetX, dy = y-targetY;
            return dx*dx + dy*dy <= radius*radius;
        }
    }
}
