using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class ProcedureWindow
    {
        private (int x,int y,bool selected,bool collected) _sampleImage;

        private bool ChemistryCanvasChanged(ProcedureGesture gesture)
        {
            if (gesture.Treatment != PartTreatment.CollectChemistrySample) return false;
            var frame = (Round(gesture.SamplerX),Round(gesture.SamplerY),gesture.SamplerSelected,gesture.SampleCollected);
            if (_sampleImage == frame) return false;
            _sampleImage = frame;
            return true;
        }

        private void ObserveSampleTargets(ProcedureGesture gesture, Action<Rect,string,string,bool> observe)
        {
            if (observe == null) return;
            observe(SampleHitbox(gesture.SamplerHomeX),"gesture-sampler",Texts.T("Sampler"),GUI.enabled);
            observe(SampleHitbox(gesture.SampleDestinationX),"gesture-sample-target",
                Texts.T(gesture.SampleCollected ? "Analyzer slot" : "Marked contact"),GUI.enabled);
        }

        private Rect SampleHitbox(int x)
        {
            float xScale = canvas.width / Width, yScale = canvas.height / Height;
            return new Rect(canvas.x + (x-16)*xScale,canvas.y + (ProcedureGesture.SampleY-16)*yScale,
                32*xScale,32*yScale);
        }

        private void DrawChemistrySample(ProcedureGesture gesture)
        {
            int tray = ProcedureGesture.SampleTrayX, contact = ProcedureGesture.SampleContactX;
            int analyzer = ProcedureGesture.SampleAnalyzerX, y = ProcedureGesture.SampleY;
            // Recessed tray, marked surface and a separate analyzer dock.
            SolidRect(tray-25,y-32,51,65,Steel); SolidRect(tray-22,y-28,45,57,ToolFace);
            SolidRect(analyzer-32,y-36,65,75,Steel); SolidRect(analyzer-29,y-33,59,69,ToolFace);
            SolidRect(analyzer-22,y-28,22,7,TreatmentProgress); SolidRect(analyzer-10,y-8,21,17,0);
            if (gesture.SampleCollected)
            {
                Disc(contact,y,4,ExposedTissue); Dot(contact-1,y-1,SkinLight);
            }
            else
            {
                Arc(contact,y,4,0,360,ToolFace); Dot(contact,y,ToolFace);
            }
            Outline(tray-25,y-32,51,65,1);
            Arc(contact,y,35,0,360,2);
            Outline(analyzer-32,y-37,65,76,2);
            Outline(analyzer-24,y-30,27,10,1);
            SolidRect(analyzer+17,y-28,6,6,1);
            Outline(analyzer-12,y-10,25,21,1);
            Line(analyzer-21,y+22,analyzer+21,y+22,1);

            int target = gesture.SampleDestinationX;
            Corners(target,y,16);
            if (gesture.SamplerSelected)
            {
                int start = gesture.SamplerHomeX + 24;
                int end = target - 21;
                Line(start,y,end,y,1,true);
                Line(end-5,y-4,end,y,1);
                Line(end-5,y+4,end,y,1);
            }
            int x = gesture.Dragging ? Round(gesture.SamplerX) : gesture.SamplerHomeX;
            int pointerY = gesture.Dragging ? Round(gesture.SamplerY) : y;
            // The tip makes contact at the exact sampled coordinate, with the barrel trailing the pointer.
            SolidRect(x-28,pointerY-6,20,13,0); SolidRect(x-27,pointerY-7,19,12,Steel);
            Line(x-26,pointerY-7,x-10,pointerY-7,1);
            SolidRect(x-24,pointerY-3,11,5,gesture.SampleCollected ? ExposedTissue : ToolFace);
            SolidRect(x-9,pointerY-3,6,7,Cloth); Line(x-3,pointerY,x,pointerY,1);
        }
    }
}
