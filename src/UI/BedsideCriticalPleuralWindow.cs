using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class ProcedureWindow
    {
        private int drainX, drainY, drainLever;
        private bool drainDocked;
        internal const string DockDrainInstruction = "Drag the drain introducer into the marked guide.";

        private bool ReadChestDrainDrawState(ProcedureGesture g)
        {
            int x = Round(g.DrainToolX), y = Round(g.DrainToolY), lever = Round(g.DrainLeverX);
            bool changed = x != drainX || y != drainY || lever != drainLever || drainDocked != g.DrainToolDocked;
            drainX = x;
            drainY = y;
            drainLever = lever;
            drainDocked = g.DrainToolDocked;
            return changed;
        }

        private static string ChestDrainInstruction(ProcedureGesture gesture) =>
            gesture.DrainToolDocked ? "Slide the drain lever to the end of the track." : DockDrainInstruction;

        private void ObserveChestDrain(ProcedureGesture gesture,string label,Action<Rect,string,string,bool> observe)
        {
            if (!gesture.DrainToolDocked)
            {
                observe(BoneHandle(gesture.DrainToolX,gesture.DrainToolY),"gesture-drain-tool",label,GUI.enabled);
                observe(BoneHandle(ProcedureGesture.DrainGuideX,ProcedureGesture.DrainGuideY),"gesture-drain-guide",label,GUI.enabled);
                return;
            }
            observe(BoneHandle(gesture.DrainLeverX,ProcedureGesture.DrainLeverY),"gesture-drain-lever",label,GUI.enabled);
            observe(BoneHandle(ProcedureGesture.DrainLeverEndX,ProcedureGesture.DrainLeverY),"gesture-drain-stop",label,GUI.enabled);
        }

        private void DrawChestDrain(ProcedureGesture gesture)
        {
            int guideX = ProcedureGesture.DrainGuideX, guideY = ProcedureGesture.DrainGuideY;
            int trackStart = ProcedureGesture.DrainLeverStartX, trackEnd = ProcedureGesture.DrainLeverEndX;
            int trackY = ProcedureGesture.DrainLeverY;
            SolidRect(trackStart-12,52,trackEnd-trackStart+25,110,ToolFace);
            Outline(trackStart-13,51,trackEnd-trackStart+27,112,1);
            Outline(trackStart-1,62,trackEnd-trackStart+3,52,1);
            if (!gesture.DrainToolDocked)
            {
                SolidRect(guideX-11,guideY-6,23,13,Cloth);
                Line(guideX-5,guideY+1,guideX+5,guideY-1,ExposedTissue);
                Corners(guideX,guideY,22);
                Outline(guideX-15,guideY-9,31,19,1);
                DrawDrainProbe(drainX,drainY);
                Line(trackStart,trackY,trackEnd,trackY,1,true);
                return;
            }
            DrawDrainProbe(guideX,guideY);
            Line(guideX+26,guideY,trackStart-18,guideY,1);
            Line(trackStart-18,guideY,trackStart-18,72,1);
            Line(trackStart-18,72,trackStart-2,72,1);
            Line(guideX+26,guideY+2,trackStart-16,guideY+2,Steel);
            Line(trackStart-16,guideY+2,trackStart-16,74,Steel);
            Line(trackStart-16,74,trackStart-2,74,Steel);
            double progress = (double)(drainLever - trackStart) / (trackEnd - trackStart);
            if (gesture.ChestDrainCollectsBlood)
            {
                int level = Round(36 * progress);
                for (int i = 0; i < level; i += 3)
                    Line(trackStart+3,109-i,trackEnd-3,109-i,ExposedTissue);
            }
            else
            {
                for (int i = 0; i < Round(9 * progress); i++)
                    Arc(trackStart+9+6*i,101-9*(i%4),2,0,360,1);
            }
            Outline(trackStart,trackY-3,trackEnd-trackStart+1,7,1);
            Corners(trackEnd,trackY,12);
            SolidRect(drainLever-8,trackY-9,17,19,ToolFace);
            Outline(drainLever-8,trackY-9,17,19,1);
            for (int i = -4; i < 5; i += 4)
                Line(drainLever+i,trackY-4,drainLever+i,trackY+4,1);
        }

        private void DrawDrainProbe(int x,int y)
        {
            SolidRect(x-12,y-6,27,13,ToolFace);
            Outline(x-12,y-6,27,13,1);
            Line(x-17,y-9,x-17,y+9,1);
            Line(x-17,y,x-12,y,1);
            Line(x+14,y,x+26,y,1);
            Line(x+14,y+1,x+25,y+1,1);
            for (int i = -6; i < 10; i += 5) Line(x+i,y-2,x+i,y+2,1);
        }
    }
}
