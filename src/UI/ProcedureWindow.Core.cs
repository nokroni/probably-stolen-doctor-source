using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class ProcedureWindow
    {
        private int _oldCoreStep = -1, _oldCoreX, _oldCoreY;
        private bool _oldCorePicked;

        private static string CoreCaption(PartTreatment treatment) => treatment == PartTreatment.CoreCapture ? ClinicSession.CaptureCaption :
            treatment == PartTreatment.CoreSeal ? ClinicSession.CoreSealCaption : ClinicSession.CoreReplantCaption;

        private static string CoreInstruction(ProcedureGesture gesture)
        {
            if (gesture.CoreStep == gesture.CoreStepCount-1) return gesture.Treatment == PartTreatment.CoreCapture ?
                "Press LOCK to capture the object. Bleeding control is a separate step." :
                gesture.Treatment == PartTreatment.CoreReplant ?
                    "Press LOCK to seat the segment. The chart will need a separate flow check." :
                    "Press LOCK to close the core seal.";
            if (gesture.CoreStep == 0) return gesture.Treatment == PartTreatment.CoreCapture ?
                "Dock the sealed capture cassette in the frame." : gesture.Treatment == PartTreatment.CoreReplant ?
                "Dock the tissue cassette in the microscope cradle." : "Slide the seal head onto the outlined dock.";
            if (gesture.CoreStep == 1) return gesture.Treatment == PartTreatment.CoreReplant ?
                "Align the finger silhouette with the outline in the cradle." : "Align the cassette guide with the machine outline.";
            return gesture.CoreSlider ? "Drag the actuator along its rail to the stop." : "Match the shaped coupler to the glowing slot.";
        }

        private bool CoreCanvasChanged(ProcedureGesture gesture)
        {
            if (!gesture.IsCoreProcedure) return false;
            int x = Round(gesture.CoreX), y = Round(gesture.CoreY);
            bool dirty = _oldCoreStep != gesture.CoreStep || x != _oldCoreX || y != _oldCoreY || _oldCorePicked != gesture.CorePicked;
            _oldCoreStep = gesture.CoreStep; _oldCoreX = x; _oldCoreY = y; _oldCorePicked = gesture.CorePicked;
            return dirty;
        }

        private void DrawCoreCanvas(ProcedureGesture gesture)
        {
            SolidRect(22,38,276,124,Steel); SolidRect(27,43,266,114,ToolFace);
            Outline(37,54,246,93,1);
            SolidRect(51,61,216,77,Radiograph);
            for (int i=0;i<5;i++) Line(96+i*26,134,96+i*26,130,Seam);
            int cx=ProcedureGesture.CoreDockX,cy=ProcedureGesture.CoreDockY;
            SolidRect(cx-21,cy-15,42,31,0); SolidRect(cx-18,cy-12,36,24,ToolFace);
            for (int i=-10;i<=10;i+=5) SolidRect(cx+i,cy+8,2,4,2);
            Outline(21,37,278,126,2);
            Outline(28,46,7,7,1);
            Outline(285,46,7,7,1);
            SolidRect(31,53,5,29,1);
            SolidRect(284,53,5,68,1);
            for (int x = 35; x < 286; x += 6)
            {
                Line(x,40,x+3,35,1);
                Line(x,161,x+3,156,1);
            }
            int targetX = gesture.CoreTargetX, targetY = gesture.CoreTargetY;
            bool lockReady = gesture.CoreStep == gesture.CoreStepCount-1;
            bool digit = gesture.Treatment == PartTreatment.CoreReplant;
            if (gesture.CoreStep >= 1) DrawCoreCartridge(ProcedureGesture.CoreDockX,ProcedureGesture.CoreDockY,gesture.Treatment);
            if (gesture.CoreStep >= 2)
            {
                if (digit) DrawDigit(ProcedureGesture.CoreDockX,ProcedureGesture.CoreGuideY);
                else Outline(ProcedureGesture.CoreDockX-10,ProcedureGesture.CoreGuideY-8,20,16,2);
            }
            if (lockReady && digit) DrawCoupler(184,ProcedureGesture.CoreGuideY);
            if (gesture.CoreSlider)
            {
                Line(ProcedureGesture.CoreRailX,ProcedureGesture.CoreRailY,ProcedureGesture.CoreStopX,ProcedureGesture.CoreRailY,1);
                for (int i=0;i<5;i++) Line(214+i*10,87,214+i*10,94,1);
            }
            if (lockReady)
            {
                Outline(targetX-18,targetY-11,36,22,2);
                // Bolt and shackle. The localized instruction supplies its name.
                Outline(targetX-5,targetY-7,10,7,1);
                SolidRect(targetX-8,targetY-1,16,8,1);
            }
            else
            {
                if (gesture.CoreStep == 0) DrawCoreCartridge(gesture.CoreGripX,gesture.CoreGripY,gesture.Treatment);
                else if (digit)
                {
                    if (gesture.CoreStep == 1) DrawDigit(gesture.CoreGripX,gesture.CoreGripY);
                    else DrawCoupler(gesture.CoreGripX,gesture.CoreGripY);
                }
                else Outline(gesture.CoreGripX-9,gesture.CoreGripY-9,18,18,2);
                Corners(targetX,targetY,31);
                if (gesture.Dragging || gesture.CorePicked)
                {
                    int x = Round(gesture.CoreX), y = Round(gesture.CoreY);
                    if (digit && gesture.CoreStep == 1) DrawDigit(x,y);
                    else if (digit && gesture.CoreStep == 2) DrawCoupler(x,y);
                    else Outline(x-5,y-5,10,10,1);
                }
            }
        }

        private void DrawDigit(int x,int y)
        {
            SolidRect(x-13,y-4,25,9,Skin);
            SolidRect(x+4,y-2,7,4,SkinLight);
            Line(x-13,y-4,x+11,y-4,1);
            Line(x+11,y-4,x+14,y-1,1);
            Line(x+14,y-1,x+14,y+1,1);
            Line(x+14,y+1,x+11,y+4,1);
            Line(x+11,y+4,x-13,y+4,1);
            SolidRect(x-13,y-4,2,9,1);
            Outline(x+5,y-2,6,5,1);
            SolidRect(x-16,y-2,3,1,1);
            SolidRect(x-16,y+2,3,1,1);
        }

        private void DrawCoupler(int x,int y)
        {
            SolidRect(x-7,y-7,14,14,Steel);
            Outline(x-7,y-7,14,14,2);
            SolidRect(x-11,y-3,4,2,1);
            SolidRect(x-11,y+2,4,2,1);
            SolidRect(x+7,y,3,2,1);
        }

        private void DrawCoreCartridge(int x,int y,PartTreatment treatment)
        {
            SolidRect(x-14,y-9,28,18,Steel);
            Outline(x-14,y-9,28,18,2);
            SolidRect(x-17,y-5,3,10,1);
            SolidRect(x+14,y-5,3,10,1);
            if (treatment == PartTreatment.CoreReplant)
            {
                Outline(x-6,y-3,5,6,1);
                Outline(x+1,y-3,5,6,1);
            }
            else for(int i=0;i<4;i++) Line(x-8+i*5,y-3,x-8+i*5,y+3,1);
        }

        private void ObserveCoreTargets(ProcedureGesture gesture,Action<Rect,string,string,bool> observe)
        {
            if (observe == null) return;
            if (gesture.CoreStep == gesture.CoreStepCount-1)
            {
                observe(BoneHandle(gesture.CoreTargetX,gesture.CoreTargetY),"gesture-core-lock",Texts.T("Lock procedure"),GUI.enabled);
                return;
            }
            observe(BoneHandle(gesture.CoreGripX,gesture.CoreGripY),"gesture-core-tool",Texts.T("Core tool"),GUI.enabled);
            observe(BoneHandle(gesture.CoreTargetX,gesture.CoreTargetY),"gesture-core-target",Texts.T("Core alignment target"),GUI.enabled);
        }
    }
}
