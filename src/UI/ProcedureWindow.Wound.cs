using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class ProcedureWindow
    {
        private (int x, int y, int chip, int removed, int progress, bool prepared, bool holding) _woundImage;

        private bool WoundCanvasChanged(ProcedureGesture gesture)
        {
            if (!gesture.IsWoundCare) return false;
            var frame = (Round(gesture.ChipX), Round(gesture.ChipY), gesture.ChosenChip,
                gesture.DebrisRemoved, Round(16 * gesture.PressureProgress), gesture.PressurePrepared, gesture.HoldingPressure);
            if (_woundImage == frame) return false;
            _woundImage = frame;
            return true;
        }

        private static string WoundInstruction(ProcedureGesture gesture)
        {
            if (gesture.CollectingDebris) return "Drag each loose chip to the tray, or tap the chip and tray in turn.";
            if (gesture.PressurePrepared) return gesture.HoldingPressure ?
                "The wound will bleed again when you let go. Pick a dressing to cover it." :
                "Pressure released. The wound is still bleeding. Pick a dressing.";
            return "Press and hold the pad inside the ring.";
        }

        private Rect WoundTarget(int x, int y, int radius)
        {
            float scaleX = canvas.width / Width, scaleY = canvas.height / Height;
            return new Rect(canvas.x + (x - radius) * scaleX, canvas.y + (y - radius) * scaleY,
                2 * radius * scaleX, 2 * radius * scaleY);
        }

        private void ObserveWoundTargets(ProcedureGesture gesture, Action<Rect,string,string,bool> observe)
        {
            if (observe == null) return;
            if (!gesture.CollectingDebris)
            {
                observe(WoundTarget(ProcedureGesture.PadX,ProcedureGesture.PadY,ProcedureGesture.PadRadius),
                    "gesture-pressure-pad",Texts.T("Pressure pad"),GUI.enabled);
                return;
            }
            for (int i = 0; i < ProcedureGesture.DebrisCount; i++)
                if ((gesture.DebrisRemoved & 1 << i) == 0)
                    observe(WoundTarget(ProcedureGesture.DebrisX[i],ProcedureGesture.DebrisY[i],17),
                        "gesture-debris",String.Format(Texts.T("Loose chip {0}"),i+1),GUI.enabled);
            observe(WoundTarget(ProcedureGesture.DebrisTrayX,ProcedureGesture.DebrisTrayY,ProcedureGesture.DebrisTrayRadius),
                "gesture-debris-tray",Texts.T("Catch tray"),GUI.enabled);
        }

        private void DrawWoundCanvas(ProcedureGesture gesture)
        {
            if (gesture.CollectingDebris)
            {
                SolidRect(218,60,68,81,0); SolidRect(219,59,66,79,Steel);
                SolidRect(223,64,58,68,ToolFace); Line(226,129,278,129,Seam);
                Outline(219,59,66,79,2);
                Corners(ProcedureGesture.DebrisTrayX,ProcedureGesture.DebrisTrayY,ProcedureGesture.DebrisTrayRadius);
                for (int i = 0; i < ProcedureGesture.DebrisCount; i++)
                {
                    if ((gesture.DebrisRemoved & 1 << i) != 0) { DrawChip(232+i*20,112,i); continue; }
                    int x = gesture.Dragging && gesture.ChosenChip == i ? Round(gesture.ChipX) : ProcedureGesture.DebrisX[i];
                    int y = gesture.Dragging && gesture.ChosenChip == i ? Round(gesture.ChipY) : ProcedureGesture.DebrisY[i];
                    DrawChip(x,y,i);
                    if (gesture.ChosenChip == i) Corners(x,y,16);
                }
                return;
            }
            int padX = ProcedureGesture.PadX, padY = ProcedureGesture.PadY, ring = ProcedureGesture.PadRadius;
            int inset=gesture.HoldingPressure ? 2 : 0;
            int top=padY-16+inset, left=padX-20;
            SolidRect(left+1,top+3,41,31-inset,0);
            SolidRect(left,top,41,30-inset,ClothDark);
            SolidRect(left+2,top+2,37,24-inset,Cloth);
            for (int x=left+4;x<left+37;x+=5)
                Line(x,top+6,x-2,top+12,ClothLight);
            Line(left+4,top+20,left+34,top+21,ClothLight);
            if (gesture.HoldingPressure)
            {
                FillShape(RollHand,padX-1,padY-6,Glove); Shape(RollHand,padX-1,padY-6,GripShade,false);
                Line(padX+7,padY-12,padX+12,padY-8,GloveLight);
            }
            Arc(padX,padY,ring,0,360,2);
            double progress = gesture.PressurePrepared ? 1 : gesture.PressureProgress;
            if (progress > 0)
            {
                Arc(padX,padY,ring+6,-90,Round(360*progress)-90,TreatmentProgress);
            }
        }

        private void DrawChip(int x,int y,int kind)
        {
            for (int dy=0;dy<13;dy++)
                SolidRect(x-2+kind-dy/2,y-7+dy,Math.Max(1,dy),1,dy<7 ? Steel : ToolFace);
            Line(x-8,y+4,x+9,y+6-kind,0);
            Line(x-8,y+3,x-2+kind,y-8,2);
            Line(x-2+kind,y-8,x+8,y+6-kind,2);
            Line(x+8,y+6-kind,x-8,y+3,2);
        }
    }
}
