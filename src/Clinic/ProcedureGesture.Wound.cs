using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ProcedureGesture
    {
        internal const int PadX = 155, PadY = 100, PadRadius = 32;
        internal const int DebrisTrayX = 252, DebrisTrayY = 98, DebrisTrayRadius = 26;
        internal const int DebrisCount = 3, AllDebris = (1 << DebrisCount) - 1;
        // Three separate pickups across the injured palm. Their saved bit positions
        // also identify the corresponding pieces in the catch tray.
        internal static readonly int[] DebrisX = { 66, 105, 103 }, DebrisY = { 83, 70, 106 };
        internal const double HoldSeconds = 1.5;
        private double _pressureSeconds;
        private int _selectedChip = -1;
        private bool _chipTargetTap;

        internal bool IsWoundCare => Treatment == PartTreatment.HoldPressure || Treatment == PartTreatment.ClearDebris;
        internal bool CollectingDebris => Treatment == PartTreatment.ClearDebris && DebrisRemoved != AllDebris;
        internal int DebrisRemoved { get; private set; }
        internal int ChosenChip => _selectedChip;
        internal double ChipX { get; private set; }
        internal double ChipY { get; private set; }
        internal bool PressurePrepared { get; private set; }
        internal bool HoldingPressure => _grip == Grip.Pressure;
        internal double PressureProgress => _pressureSeconds / HoldSeconds;
        internal double PressureControl => _grip == Grip.Pressure ? Math.Min(1, _pressureSeconds / .5) : 0;

        internal void AdvancePressure(double activeSeconds)
        {
            if (_grip != Grip.Pressure) return;
            _pressureSeconds = Math.Min(HoldSeconds, _pressureSeconds + activeSeconds);
            if (_pressureSeconds >= HoldSeconds - 1e-8) PressurePrepared = true;
        }

        private bool HandleWoundCare(ProcedurePointer input, double x, double y)
        {
            if (CollectingDebris) { HandleDebris(input, x, y); return false; }
            if (input == ProcedurePointer.Down && Near(x, y, PadX, PadY, PadRadius))
            {
                _pressureSeconds = 0;
                Grab(Grip.Pressure, 0, 0);
            }
            else if (input == ProcedurePointer.Up || !Near(x, y, PadX, PadY, PadRadius))
            {
                _grip = Grip.None;
                _pressureSeconds = 0;
            }
            return false;
        }

        private void HandleDebris(ProcedurePointer input, double x, double y)
        {
            if (input == ProcedurePointer.Down)
            {
                _chipTargetTap = _selectedChip >= 0 && Near(x, y, DebrisTrayX, DebrisTrayY, DebrisTrayRadius);
                if (!_chipTargetTap)
                {
                    _selectedChip = -1;
                    for (int i = 0; i < DebrisCount; i++)
                        if ((DebrisRemoved & 1 << i) == 0 && Near(x, y, DebrisX[i], DebrisY[i], 17))
                        { _selectedChip = i; break; }
                }
                if (_selectedChip < 0) return;
                ChipX = _chipTargetTap ? x : DebrisX[_selectedChip];
                ChipY = _chipTargetTap ? y : DebrisY[_selectedChip];
                _dragReceived = false;
                Grab(Grip.Debris, x - ChipX, y - ChipY);
                return;
            }
            if (_grip != Grip.Debris) return;
            if (input == ProcedurePointer.Drag)
            {
                ChipX = x - _offsetX; ChipY = y - _offsetY;
                _dragReceived = true;
                return;
            }
            _grip = Grip.None;
            bool moved = _chipTargetTap || _dragReceived;
            if (moved && Near(x, y, DebrisTrayX, DebrisTrayY, DebrisTrayRadius))
                DebrisRemoved |= 1 << _selectedChip;
            if (moved || !Near(x, y, DebrisX[_selectedChip], DebrisY[_selectedChip], 17)) _selectedChip = -1;
        }
    }
}
