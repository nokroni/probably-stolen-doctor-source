using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class ProcedureWindow
    {
        public bool HideGuidance { get; set; }
        private const byte GuideYellow = 48;
        private const float DemoDuration = 1.85f;
        private readonly HashSet<PartTreatment> _seenDemos = new HashSet<PartTreatment>();
        private Texture2D _demoPointer;
        private float _demoStart = float.NegativeInfinity;
        private bool _showGuide, _firstPaint;
        private int _misses, _attemptStep;
        private double _attemptWrap;
        private bool Demonstrating => Time.unscaledTime-_demoStart < DemoDuration;

        private void ResetDemonstration()
        {
            _demoStart = float.NegativeInfinity;
            _misses = 0;
            _firstPaint = true;
        }

        private void StartDemonstration()
        {
            _demoStart = Time.unscaledTime;
            _misses = 0;
        }

        private void PrepareGuidance(ProcedureGesture g,bool available)
        {
            if (_firstPaint && available && !HideGuidance && !g.Dragging &&
                _seenDemos.Add(g.UsesWrap ? PartTreatment.Dress : g.Treatment))
                StartDemonstration();
            _firstPaint = false;
            // An explicit replay is available even with automatic guidance off.
            bool visible = available && (!HideGuidance || Demonstrating);
            if (visible != _showGuide) imageValid=false;
            _showGuide=visible;
        }

        private void BeginGestureAttempt(ProcedureGesture g,int step)
        {
            _demoStart = float.NegativeInfinity;
            _firstPaint = false;
            _attemptStep = step;
            _attemptWrap = g.WrapProgress;
        }

        private void EndGestureAttempt(ProcedureGesture g,int step)
        {
            if (step!=_attemptStep || g.SamplerSelected || g.ChosenChip>=0 || g.SelectedBrace!=0 ||
                g.CorePicked || g.PressurePrepared || g.WrapProgress!=_attemptWrap)
                _misses=0;
            else if (!HideGuidance && ++_misses>=2) StartDemonstration();
        }

        // All points use the same 320 x 200 space as the gesture. No synthetic input, inventory
        // access or time advancement is involved in replaying a step.
        private static Vector2 Point(double x,double y) => new Vector2((float)x,(float)y);

        private static (Vector2 from,Vector2 to,int radius,bool picked) GuideStep(ProcedureGesture g)
        {
            if (g.IsCoreProcedure)
                return (Point(g.CoreGripX,g.CoreGripY),Point(g.CoreTargetX,g.CoreTargetY),18,g.CorePicked);
            if (g.CollectingDebris)
            {
                int i=g.ChosenChip;
                if (i<0)
                {
                    i=0;
                    while ((g.DebrisRemoved & (1<<i))!=0) i++;
                }
                return (Point(ProcedureGesture.DebrisX[i],ProcedureGesture.DebrisY[i]),
                    Point(ProcedureGesture.DebrisTrayX,ProcedureGesture.DebrisTrayY),14,g.ChosenChip>=0);
            }
            if (g.IsWoundCare)
            {
                var pad=Point(ProcedureGesture.PadX,ProcedureGesture.PadY);
                return (pad,pad,ProcedureGesture.PadRadius,false);
            }
            switch (g.Treatment)
            {
                case PartTreatment.CollectChemistrySample:
                    return (Point(g.SamplerHomeX-12,ProcedureGesture.SampleY),
                        Point(g.SampleDestinationX,ProcedureGesture.SampleY),g.SamplerSelected ? 16 : 19,g.SamplerSelected);
                case PartTreatment.ChestDrain:
                    if (g.DrainToolDocked) return (Point(ProcedureGesture.DrainLeverStartX,ProcedureGesture.DrainLeverY),
                        Point(ProcedureGesture.DrainLeverEndX,ProcedureGesture.DrainLeverY),15,false);
                    return (Point(ProcedureGesture.DrainToolHomeX,ProcedureGesture.DrainToolHomeY),
                        Point(ProcedureGesture.DrainGuideX,ProcedureGesture.DrainGuideY),16,false);
                case PartTreatment.SecureFragment:
                    bool first=g.SelectedBrace==1 || (g.SelectedBrace==0 && !g.FirstAligned);
                    return (Point(ProcedureGesture.BraceTrayX,first ? ProcedureGesture.FirstBraceTrayY : ProcedureGesture.SecondBraceTrayY),
                        Point(first ? ProcedureGesture.FirstBraceTargetX : ProcedureGesture.SecondBraceTargetX,ProcedureGesture.ForeignBodyContactY),
                        15,g.SelectedBrace!=0);
                case PartTreatment.Reduce:
                    return (Point(g.JointX,g.JointY),Point(ProcedureGesture.SocketX,ProcedureGesture.SocketY),21,false);
                case PartTreatment.MarkScar:
                    int start=Math.Max(0,g.ScarMarks-1), next=Math.Min(g.ScarMarks,g.OutlineX.Length-1);
                    return (Point(g.OutlineX[start],g.OutlineY[start]),Point(g.OutlineX[next],g.OutlineY[next]),10,false);
                default: // Align either splint fragment first, then seat the plate.
                    if (!g.FirstAligned && g.MovingBone!=2)
                        return (Point(g.FirstX,g.FirstY),Point(ProcedureGesture.FirstTargetX,ProcedureGesture.TargetY),15,false);
                    if (!g.SecondAligned)
                        return (Point(g.SecondX,g.SecondY),Point(ProcedureGesture.SecondTargetX,ProcedureGesture.TargetY),15,false);
                    return (Point(g.PlateX,g.PlateY),Point(ProcedureGesture.PlateTargetX,ProcedureGesture.PlateTargetY),16,false);
            }
        }

        private static Vector2 RollPoint(double angle,double radius) => Point(
            ProcedureGesture.WrapX+Math.Cos(angle)*radius,ProcedureGesture.WrapY+Math.Sin(angle)*radius);

        private static Vector2 OnGuide(ProcedureGesture g,double angle) =>
            RollPoint(angle,WrapDisplayRadius(g,ProcedureGesture.TautWrapRadius(angle)));

        private void DrawGestureGuide(ProcedureGesture g)
        {
            if (g.UsesWrap) { DrawRollGuide(g); return; }
            var (from,to,radius,picked)=GuideStep(g);
            bool place=picked || g.Dragging;
            GuideRing(place ? to : from,radius);
            if (g.Dragging || g.Treatment==PartTreatment.MarkScar) return;
            Vector2 d=to-from;
            if (Distance(d)<radius*2+12) return;
            var u=Unit(d);
            GuideArrow(from+u*(radius+4),to-u*(radius+3));
        }

        private void DrawRollGuide(ProcedureGesture g)
        {
            double angle=g.WrapAngle, radius=WrapDisplayRadius(g);
            var center=RollPoint(angle,radius);
            if (!g.Dragging) GuideRing(center,17);
            if (g.WrapReady) return;
            if (g.WrapPullIsLoose)
            {
                int sign=g.WrapNeedsEasing ? -1 : 1;
                // Stay clear of the roll, including after a pause at the bottom of the field.
                double length=sign<0 ? 31 : Math.Min(94-radius,Math.Max(30,WrapDisplayRadius(g,g.WrapPullTarget)+6-radius));
                if (length>19) GuideArrow(RollPoint(angle,radius+(g.Dragging ? 16 : 22)*sign),RollPoint(angle,radius+length*sign));
                return;
            }
            double sweep=g.WrapNeedsTakeUp ?
                Math.IEEERemainder(g.WrapClothAngle-angle,ProcedureGesture.FullTurn) : g.WrapDirection*1.18;
            double lead=Math.Sign(sweep)*.29;
            if (Math.Abs(sweep)<.48) { GuideRing(OnGuide(g,g.WrapClothAngle),10); return; }
            var before=OnGuide(g,angle+lead);
            for (int i=1;i<=12;i++)
            {
                var next=OnGuide(g,angle+lead+(sweep-lead)*i/12);
                if (i==12) GuideArrow(before,next);
                else if (i%2!=0) GuideStroke(before,next);
                before=next;
            }
        }

        private void GuideRing(Vector2 center,int radius)
        {
            int x=Round(center.x), y=Round(center.y);
            for (int r=radius-1;r<=radius+2;r++) Arc(x,y,r,0,360,r==radius || r==radius+1 ? GuideYellow : (byte)0);
        }

        private void GuideStroke(Vector2 start,Vector2 end)
        {
            int x=Round(start.x), y=Round(start.y), u=Round(end.x), v=Round(end.y);
            for (int i=-1;i<=2;i++)
                for (int j=-1;j<=2;j++)
                    Line(x+i,y+j,u+i,v+j,0);
            for (int i=0;i<=1;i++)
                for (int j=0;j<=1;j++)
                    Line(x+i,y+j,u+i,v+j,GuideYellow);
        }

        private void GuideArrow(Vector2 start,Vector2 end)
        {
            var forward=Unit(end-start);
            var side=new Vector2(-forward.y,forward.x);
            float length=Distance(end-start);
            for (float x=0;x<length-6;x+=9)
                GuideStroke(start+forward*x,start+forward*Math.Min(x+4,length-6));
            GuideStroke(end-forward*6+side*4,end);
            GuideStroke(end-forward*6-side*4,end);
        }

        private static Vector2 DemoPosition(ProcedureGesture g,float progress)
        {
            if (g.UsesWrap)
            {
                var spool=RollPoint(g.WrapAngle,WrapDisplayRadius(g));
                if (g.WrapReady) return spool;
                if (progress<.23f) return spool+(OnGuide(g,g.WrapAngle)-spool)*(progress/.23f);
                return OnGuide(g,g.WrapAngle+g.WrapDirection*(progress-.23f)/.77f*ProcedureGesture.FullTurn);
            }
            if (g.Treatment==PartTreatment.MarkScar)
            {
                int begin=Math.Max(g.ScarMarks-1,0), last=g.OutlineX.Length-1;
                double mark=begin+progress*(last-begin);
                int i=Math.Min((int)mark,last), j=Math.Min(i+1,last);
                var a=Point(g.OutlineX[i],g.OutlineY[i]);
                return a+(Point(g.OutlineX[j],g.OutlineY[j])-a)*(float)(mark-i);
            }
            var step=GuideStep(g);
            return step.from+(step.to-step.from)*progress;
        }

        private void DrawDemoPointer(ProcedureGesture g)
        {
            // Animate a small independent sprite. The work surface remains cached during the demo.
            if (_demoPointer==null)
            {
                const int w=14,h=18;
                var rgba=new Color32[w*h];
                for (int y=0;y<h;y++)
                    for (int x=0;x<w;x++)
                    {
                        int edge=y<=12 ? y : 0;
                        bool arrow=y<=12 && x<=edge, stem=y>=10 && x>=(y-10)/2+4 && x<=(y-10)/2+8;
                        if (!arrow && !stem) continue;
                        bool dark=arrow ? x==0 || x==edge || (y==12 && !stem) :
                            x==(y-10)/2+4 || x==(y-10)/2+8 || y==h-1;
                        var color=WorkColors[dark ? 0 : 1];
                        color.a=225;
                        rgba[(h-1-y)*w+x]=color;
                    }
                _demoPointer=new Texture2D(w,h,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                _demoPointer.SetPixels32(rgba);
                _demoPointer.Apply(false,false);
            }
            float t=(Time.unscaledTime-_demoStart)/DemoDuration;
            var tip=DemoPosition(g,Math.Clamp((t-.15f)/.72f,0,1));
            float scale=Math.Max(1.5f,canvas.width/Width)*(t>.1f && t<.9f ? .82f : 1f);
            Color old=GUI.color;
            GUI.color=new Color(1,1,1,Math.Min(1,(1-t)*10));
            GUI.DrawTexture(new Rect(canvas.x+tip.x*canvas.width/Width,canvas.y+tip.y*canvas.height/Height,
                _demoPointer.width*scale,_demoPointer.height*scale),_demoPointer,ScaleMode.StretchToFill,true);
            GUI.color=old;
        }
    }
}
