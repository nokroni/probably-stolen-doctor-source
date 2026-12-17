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
            observe(SampleHitbox(gesture.SamplerHomeX,ProcedureGesture.SamplerBarrel),"gesture-sampler",Texts.T("Sampler"),GUI.enabled);
            observe(SampleHitbox(gesture.SampleDestinationX),"gesture-sample-target",
                Texts.T(gesture.SampleCollected ? "Analyzer slot" : "Marked contact"),GUI.enabled);
        }

        private Rect SampleHitbox(int x,int left=ProcedureGesture.SampleTolerance)
        {
            float xScale = canvas.width / Width, yScale = canvas.height / Height;
            const int r=ProcedureGesture.SampleTolerance;
            return new Rect(canvas.x + (x-left)*xScale,canvas.y + (ProcedureGesture.SampleY-r)*yScale,
                (left+r)*xScale,2*r*yScale);
        }

        private void DrawChemistrySample(ProcedureGesture gesture)
        {
            int tray = ProcedureGesture.SampleTrayX, contact = ProcedureGesture.SampleContactX;
            int analyzer = ProcedureGesture.SampleAnalyzerX, y = ProcedureGesture.SampleY;
            // Recessed tray, marked surface and a separate analyzer dock.
            SolidRect(tray-35,y-32,59,65,Steel); SolidRect(tray-32,y-28,53,57,ToolFace);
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
            Outline(tray-35,y-32,59,65,1);
            Arc(contact,y,35,0,360,2);
            Outline(analyzer-32,y-37,65,76,2);
            Outline(analyzer-24,y-30,27,10,1);
            SolidRect(analyzer+17,y-28,6,6,1);
            Outline(analyzer-12,y-10,25,21,1);
            Line(analyzer-21,y+22,analyzer+21,y+22,1);

            if (gesture.SampleCollected)
            {
                // The draw and the lab run are two distinct actions. Mark only the completed draw.
                for (int d=0;d<=1;d++)
                {
                    Line(tray-9,y+d,tray-3,y+6+d,TreatmentProgress);
                    Line(tray-3,y+6+d,tray+10,y-8+d,TreatmentProgress);
                }
            }
            int x = gesture.Dragging ? Round(gesture.SamplerX) : gesture.SamplerHomeX;
            int pointerY = gesture.Dragging ? Round(gesture.SamplerY) : y;
            // The tip makes contact at the exact sampled coordinate, with the barrel trailing the pointer.
            Stamp(CpSampler,29,x-28,pointerY-7);
            SolidRect(x-24,pointerY-2,11,5,gesture.SampleCollected ? WetBlood : ToolFace);
            for (int tick=0;tick<3;tick++) Line(x-22+tick*4,pointerY-4,x-22+tick*4,pointerY-3,0);
            Line(x-4,pointerY,x,pointerY,1);
        }
    }
}
