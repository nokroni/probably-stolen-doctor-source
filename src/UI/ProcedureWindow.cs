using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class ProcedureWindow : IDisposable
    {
        private const int Width = 320, Height = 200, GestureHint = 0x51a32;
        private const float WardMonitorLeft = 823, WardMonitorBottom = 333, WardWorkBottom = 640;
        public static readonly Rect CanvasRect = new Rect(85,174,640,400);
        private static readonly Rect WindowRect = new Rect(50,120,710,500);
        private static readonly Rect CancelRect = new Rect(267,699,190,38);
        private static readonly Color Frame = new Color(.50f,.52f,.47f,1);
        private static readonly Color Panel = new Color(.18f,.20f,.20f,1);
        private static readonly Color Header = new Color(.27f,.30f,.29f,1);
        private static readonly Color Paper = new Color(1,1,1,1);
        private const byte TreatmentProgress = 3, ExposedTissue = 4, ToolFace = 5;
        private static readonly Color WardPlate = new Color(.10f,.15f,.14f,.94f);
        private readonly byte[] pixels = new byte[Width*Height];
        private readonly Color32[] upload = new Color32[Width*Height];
        private readonly GUIContent _pressureStatus = new GUIContent();
        private Rect canvas = CanvasRect;
        private bool wardOverlay;
        private Texture2D image;
        private ProcedureGesture previous;
        private readonly Action<string> _playGestureSound;
        private readonly Action<string,float> _moveGestureSound;
        private int capturedControl, releaseSeenFrame = -1;
        private bool imageValid;
        private int oldFirstX,oldFirstY,oldSecondX,oldSecondY,oldPlateX,oldPlateY,oldJointX,oldJointY,oldAngle,oldProgress,oldFlags;
        private int oldBraceX,oldBraceY,oldBraceSelection;
        private int? oldRollRemainder;
        private int oldClaspProgress,oldRollRadius,oldClothAngle,oldClothSlack,oldPullGuide;
        private (int x,int y) claspPosition;
        private const string BraceInstructions = "Drag both braces into the outlines. You can also select a brace and tap its outline.";

        public ProcedureWindow(Action<string> playGestureSound = null,Action<string,float> moveGestureSound = null)
        {
            _playGestureSound = playGestureSound;
            _moveGestureSound = moveGestureSound;
        }

        public bool Draw(ClinicSession session, Vector2 pointer, string site, GUIStyle title, GUIStyle label, GUIStyle small, GUIStyle button,
            Func<Rect,string,GUIStyle,bool> press, Action<Rect,string,GUIStyle> drawLabel, Action<Rect,string,string,bool> observe = null,
            Action<Rect,ProcedureGesture> choosePressureDressing = null, Vector2? wardSite = null,
            Func<GUIStyle,GUIContent,float,float> measureLabel = null)
        {
            ProcedureGesture gesture = DisplayedProcedure(session);
            if (!ReferenceEquals(previous,gesture))
            {
                ReleasePointer();
                ClearFastening();
                previous = gesture;
                ResetDemonstration();
                imageValid = false;
            }
            if (gesture == null) return false;
            if (wardOverlay != wardSite.HasValue) imageValid = false;
            wardOverlay = wardSite.HasValue;
            bool linkedSite=false;
            canvas = wardSite.HasValue ? WardCanvas(gesture,wardSite.Value,out linkedSite) : CanvasRect;
            Event e = Event.current;
            int id = GUIUtility.GetControlID(GestureHint,FocusType.Passive);
            bool wrap = gesture.UsesWrap;
            bool fastening = gesture == _fasteningGesture;
            bool committed = false;
            if (fastening && e.type == EventType.Repaint && _claspVisibleUntil == 0 && Time.unscaledTime >= _claspSeatsAt)
            {
                if (!session.FinishFastening(gesture))
                {
                    ClearFastening();
                    return session.ActiveProcedure == null;
                }
                _claspVisibleUntil = Time.unscaledTime + SeatedClaspHold;
                committed = true;
            }
            bool claspSeated = fastening && _claspVisibleUntil > 0;
            double claspProgress = !fastening ? -1 : claspSeated ? 1 :
                Math.Clamp((Time.unscaledTime-_claspReleasedAt)/Math.Max(.001f,_claspSeatsAt-_claspReleasedAt),0,.99);
            if (!wardOverlay)
            {
                Box(WindowRect,new Color(.05f,.06f,.06f,1));
                Box(new Rect(52,122,706,496),Frame);
                Box(new Rect(54,124,702,492),Panel);
                Box(new Rect(56,126,698,39),Header);
                Box(new Rect(canvas.x-2,canvas.y-2,canvas.width+4,canvas.height+4),Frame);
            }
            bool reduce = gesture.Treatment==PartTreatment.Reduce;
            bool scar = gesture.Treatment==PartTreatment.MarkScar;
            bool foreignBody = gesture.Treatment==PartTreatment.SecureFragment;
            bool drain = gesture.Treatment==PartTreatment.ChestDrain;
            bool sampling = gesture.Treatment==PartTreatment.CollectChemistrySample;
            bool woundCare = gesture.IsWoundCare;
            bool core = gesture.IsCoreProcedure;
            bool stockedDressing = gesture.Dressing != DressingKind.Included;
            string name = Texts.T(stockedDressing ? BedsideView.DressingName(gesture.Dressing) :
                core ? CoreCaption(gesture.Treatment) :
                woundCare ? gesture.CollectingDebris ? ClinicSession.ClearDebrisCaption : ClinicSession.HoldPressureCaption :
                sampling ? ProcedureGesture.SampleTitle :
                drain ? ClinicSession.DrainChestCaption : scar ? "Mark scar outline" : gesture.Treatment == PartTreatment.SecureFragment ? "Secure fragment" :
                gesture.Treatment == PartTreatment.Graft ? "Tilapia Skin Graft" :
                (gesture.Treatment == PartTreatment.CoverBurn || gesture.Treatment == PartTreatment.CoverInfectedWound) ?
                    session.SourceCoverCaption : wrap ? "Apply dressing" : reduce ? "Reduce joint" : "Apply splint");
            bool selectDressing = woundCare && gesture.PressurePrepared && !gesture.Dragging && choosePressureDressing != null;
            bool canDemonstrate = !fastening && !selectDressing;
            if (e.type == EventType.Repaint)
            {
                PrepareGuidance(gesture,canDemonstrate);
                DrawCanvas(session,gesture,claspProgress);
                if (canDemonstrate && Demonstrating) DrawDemoPointer(gesture);
                if (linkedSite) DrawSiteLink(canvas,wardSite.Value);
            }
            string procedure = String.IsNullOrEmpty(site) ? name : name+" · "+site;
            string instruction = core ? CoreInstruction(gesture) : woundCare ? WoundInstruction(gesture) : sampling ?
                !gesture.SampleCollected ? ProcedureGesture.SampleStartHint :
                gesture.SamplerSelected ? ProcedureGesture.SampleDockHint : ProcedureGesture.SampleReselectHint :
                drain ? ChestDrainInstruction(gesture) : foreignBody ? BraceInstructions : scar ? "Trace each square in order. Release on the last." : wrap ?
                fastening ? claspSeated ? "Dressing fastened." : "Fastening the dressing…" : WrapInstruction(gesture) : reduce ?
                "Drag the rounded bone end into the socket and release." :
                gesture.FirstAligned && gesture.SecondAligned ? "Drag the square plate across the join." :
                "Drag both bone ends into the matching outlines.";
            string caption = Texts.T(instruction);
            GUIStyle instructionStyle = wardOverlay || wrap || scar || foreignBody || drain || sampling || woundCare || core ? small : label;
            Rect heading = new Rect(70,129,670,32), instructionRect = new Rect(70,576,674,42);
            if (wardOverlay)
            {
                float width = selectDressing ? 600 : Math.Max(486,canvas.width);
                float height = 42;
                if (!selectDressing && instructionStyle != null)
                {
                    _pressureStatus.text = caption;
                    float measured = measureLabel?.Invoke(instructionStyle,_pressureStatus,width-14) ??
                        instructionStyle.CalcHeight(_pressureStatus,width-14);
                    // Leave room for native glyph ascenders and the last baseline on localized multi-line directions.
                    height = Math.Max(height,(float)Math.Ceiling(measured)+6);
                }
                WardProcedureLabels(canvas,width,height,out heading,out instructionRect);
            }
            // Use the shared footer for the fallback and a key beside the selected site in the ward.
            Rect cancelRect = wardOverlay ? new Rect(heading.xMax-34,heading.y,34,31) : CancelRect;
            if (wardOverlay)
            {
                Box(heading,WardPlate);
                Box(new Rect(heading.x,heading.y,4,heading.height),Frame);
            }
            Rect headingText = wardOverlay ? new Rect(heading.x+8,heading.y,heading.width-48,heading.height) : heading;
            if (canDemonstrate)
            {
                var demo = new Rect(headingText.xMax-114,heading.y,114,heading.height);
                headingText.width -= 120;
                string replay = Texts.T("Show demo");
                observe?.Invoke(demo,"button",replay,GUI.enabled);
                if (press(demo,replay,button)) StartDemonstration();
            }
            drawLabel(headingText,procedure,wardOverlay ? small : title);
            if (wrap)
            {
                string layers=gesture.WrapRollLayersRemaining is int roll ?
                    String.Format(Texts.T("Layers {0}/{1} · Roll {2}/{3} left"),gesture.WrapLayersApplied,
                        gesture.WrapLayersRequired,roll,ProcedureGesture.LayersPerRoll) :
                    String.Format(Texts.T("Layers {0}/{1}"),gesture.WrapLayersApplied,gesture.WrapLayersRequired);
                var stock=wardOverlay ? new Rect(canvas.x+7,canvas.yMax-27,canvas.width-14,24) :
                    new Rect(canvas.x+canvas.width*.66f,canvas.yMax-36,canvas.width*.34f-8,32);
                if (wardOverlay) Box(stock,WardPlate);
                drawLabel(stock,layers,small);
                observe?.Invoke(stock,"text",layers,false);
            }

            if (wardOverlay) Box(instructionRect,WardPlate);
            if (selectDressing)
            {
                DrawPressureStatus(caption,small,measureLabel,drawLabel,observe);
                choosePressureDressing(instructionRect,gesture);
                if (session.ActiveProcedure != gesture) { ReleasePointer(); return true; }
            }
            else
            {
                Rect textBounds = wardOverlay ? new Rect(instructionRect.x+6,instructionRect.y,
                    instructionRect.width-12,instructionRect.height) : instructionRect;
                drawLabel(textBounds,caption,instructionStyle);
                observe?.Invoke(textBounds,"text",caption,false);
            }
            string cancel = Texts.T("Cancel");
            observe?.Invoke(canvas,"gesture",procedure,GUI.enabled && !fastening);
            if (observe!=null && fastening)
                observe(WoundTarget(claspPosition.x,claspPosition.y,10),
                    claspSeated ? "procedure-wrap-fastened" : "procedure-wrap-fastening",caption,false);
            if (observe!=null && wrap && !fastening)
            {
                double radius=WrapDisplayRadius(gesture);
                int rollX=(int)ProcedureGesture.WrapX+Round(radius*Math.Cos(gesture.WrapAngle));
                int rollY=(int)ProcedureGesture.WrapY+Round(radius*Math.Sin(gesture.WrapAngle));
                observe(WoundTarget(rollX,rollY,ProcedureGesture.WrapGripAllowance),"gesture-wrap-roll",procedure,GUI.enabled);
            }
            if (linkedSite)
            {
                var point=wardSite.Value;
                observe?.Invoke(new Rect(point.x-8,point.y-8,16,16),"procedure-site",site,false);
            }
            if (sampling) ObserveSampleTargets(gesture,observe);
            if (woundCare) ObserveWoundTargets(gesture,observe);
            if (core) ObserveCoreTargets(gesture,observe);
            if (drain && observe != null) ObserveChestDrain(gesture,procedure,observe);
            if (observe != null && gesture.Treatment == PartTreatment.Splint)
            {
                if (!gesture.FirstAligned)
                {
                    observe(WoundTarget(Round(gesture.FirstX),Round(gesture.FirstY),21),"gesture-left-bone",procedure,GUI.enabled);
                    observe(WoundTarget((int)ProcedureGesture.FirstTargetX,(int)ProcedureGesture.TargetY,10),"gesture-left-bone-target",procedure,GUI.enabled);
                }
                if (!gesture.SecondAligned)
                {
                    observe(WoundTarget(Round(gesture.SecondX),Round(gesture.SecondY),21),"gesture-right-bone",procedure,GUI.enabled);
                    observe(WoundTarget((int)ProcedureGesture.SecondTargetX,(int)ProcedureGesture.TargetY,10),"gesture-right-bone-target",procedure,GUI.enabled);
                }
                if (gesture.FirstAligned && gesture.SecondAligned)
                {
                    observe(WoundTarget(Round(gesture.PlateX),Round(gesture.PlateY),13),"gesture-fixation-plate",procedure,GUI.enabled);
                    observe(WoundTarget((int)ProcedureGesture.PlateTargetX,(int)ProcedureGesture.PlateTargetY,10),"gesture-fixation-join",procedure,GUI.enabled);
                }
            }
            if (!selectDressing) observe?.Invoke(instructionRect,"text",Texts.T(instruction),false);
            if (fastening)
            {
                if (e.type is EventType.MouseDown or EventType.MouseUp or EventType.MouseDrag or EventType.ScrollWheel) e.Use();
                return committed;
            }
            observe?.Invoke(cancelRect,"button",cancel,GUI.enabled);
            if (press(cancelRect,wardOverlay ? "×" : cancel,button))
            {
                if (gesture.Dragging) _playGestureSound?.Invoke(ReturnCue(gesture));
                ReleasePointer();
                session.CancelProcedure();
                if (e.type != EventType.Repaint && e.type != EventType.Layout && e.type != EventType.Used) e.Use();
                return false;
            }

            // Pointer coordinates are already in the bedside's 1280×744 layout.
            // Pass captured movement through to the gesture, which checks its own reach.
            double x = (pointer.x-canvas.x)*Width/canvas.width;
            double y = (pointer.y-canvas.y)*Height/canvas.height;
            if (wrap && UsesLimbSection(gesture)) SectionWindingInput(ref x,ref y);
            if (e.type==EventType.MouseDown && e.button==0 && canvas.Contains(pointer))
            {
                HandlePointer(session,gesture,ProcedurePointer.Down,x,y);
                if (gesture.Dragging) { capturedControl=id; releaseSeenFrame=-1; GUIUtility.hotControl=id; }
                e.Use();
            }
            else if (capturedControl != 0 && (e.type==EventType.MouseDrag || e.type==EventType.MouseUp) && e.button==0)
            {
                bool release = e.type==EventType.MouseUp;
                committed=HandlePointer(session,gesture,release ? ProcedurePointer.Up : ProcedurePointer.Drag,x,y);
                if (release && (stockedDressing || gesture.Treatment == PartTreatment.Graft || drain || sampling || core) && session.ActiveProcedure == null)
                    committed = true; // Refresh feedback even when the completion check rejects the action.
                if (release || !gesture.Dragging || session.ActiveProcedure==null) ReleasePointer();
                e.Use();
            }
            // A modal owns the empty space around its controls, including an abandoned drag's release.
            else if (e.type==EventType.MouseDown || e.type==EventType.MouseUp || e.type==EventType.MouseDrag || e.type==EventType.ScrollWheel)
                e.Use();
            return committed;
        }

        private void DrawPressureStatus(string text,GUIStyle style,Func<GUIStyle,GUIContent,float,float> measureLabel,
            Action<Rect,string,GUIStyle> drawLabel,Action<Rect,string,string,bool> observe)
        {
            const float horizontalPadding = 6, verticalPadding = 2;
            float bottom = canvas.yMax-6;
            var plate = new Rect(canvas.x+12,bottom-28,canvas.width-24,28);
            var bounds = plate;
            if (style != null)
            {
                _pressureStatus.text = text;
                float topLimit = WoundTarget(ProcedureGesture.PadX,ProcedureGesture.PadY,ProcedureGesture.PadRadius).yMax+3;
                float available = bottom-topLimit;
                // A small field at a limb still has room to the sides for a readable two-line status.
                float width = wardOverlay ? Math.Max(360,plate.width) : plate.width;
                float textWidth = width-2*horizontalPadding;
                float Measure(GUIStyle font) => measureLabel?.Invoke(font,_pressureStatus,textWidth)
                    ?? font.CalcHeight(_pressureStatus,textWidth);
                float height = Measure(style);
                if (height+2*verticalPadding > available)
                {
                    style = new GUIStyle(style);
                    while (style.fontSize > 13 && height+2*verticalPadding > available)
                    {
                        style.fontSize--;
                        height = Measure(style);
                    }
                }
                height = Math.Min(available,Math.Max(28,(float)Math.Ceiling(height)+2*verticalPadding));
                float top = bottom-height;
                float right = top < WardMonitorBottom ? WardMonitorLeft : 1248;
                float left = wardOverlay ? Math.Max(16,Math.Min(right-width,canvas.x+(canvas.width-width)*.5f)) : plate.x;
                plate = new Rect(left,top,width,height);
                bounds = new Rect(left+horizontalPadding,top+verticalPadding,textWidth,height-2*verticalPadding);
            }
            if (wardOverlay) Box(plate,WardPlate);
            drawLabel(bounds,text,style);
            observe?.Invoke(bounds,"text",text,false);
        }

        private static string WrapInstruction(ProcedureGesture gesture)
        {
            if (gesture.WrapReady) return gesture.Dragging ? "Release the roll to fasten the dressing." :
                "Pick up the roll, then release to fasten the dressing.";
            if (gesture.Dragging)
            {
                if (gesture.WrapPullIsLoose) return gesture.WrapNeedsEasing ? "Ease the roll inward toward the guide." :
                    "Pull the roll outward to tighten the cloth.";
                if (gesture.WrapNeedsTakeUp) return "Follow the loose cloth back until it pulls straight.";
                return "Follow the guide to keep the cloth taut. One turn lays one layer.";
            }
            return gesture.WrapProgress>0 ? "Pick up the roll and pull the strip taut to continue." :
                "Pull the roll out to the guide, then follow it around the limb.";
        }

        private static void WardProcedureLabels(Rect work,float width,float instructionHeight,out Rect heading,out Rect instruction)
        {
            const float gap = 3, titleHeight = 31;
            float titleY = work.y-gap-titleHeight;
            float instructionY = work.yMax+gap;
            if (instructionY+instructionHeight > WardWorkBottom)
            {
                // Keep the gesture on the limb and put its instructions above it, clear of the bedside footer.
                instructionY = work.y-gap-instructionHeight;
                titleY = instructionY-gap-titleHeight;
            }
            float titleRight = titleY < WardMonitorBottom ? WardMonitorLeft : 1248;
            float titleWidth=Math.Max(550,work.width);
            float centered=work.x+(work.width-titleWidth)*.5f;
            heading = new Rect(Math.Max(16,Math.Min(centered,titleRight-titleWidth)),titleY,titleWidth,titleHeight);
            float right = instructionY < WardMonitorBottom ? WardMonitorLeft : 1248;
            float left = Math.Max(16,Math.Min(right-width,work.x+(work.width-width)*.5f));
            instruction = new Rect(left,instructionY,width,instructionHeight);
        }

        private static Rect WardCanvas(ProcedureGesture gesture,Vector2 site,out bool linked)
        {
            linked=false;
            double targetX, targetY;
            if (gesture.UsesWrap) (targetX,targetY) = (ProcedureGesture.WrapX,ProcedureGesture.WrapY);
            else if (gesture.IsWoundCare) (targetX,targetY) = (ProcedureGesture.PadX,ProcedureGesture.PadY);
            else if (gesture.IsCoreProcedure) (targetX,targetY) = (ProcedureGesture.CoreDockX,ProcedureGesture.CoreDockY);
            else
                (targetX,targetY) = gesture.Treatment switch
                {
                    PartTreatment.ChestDrain => (ProcedureGesture.DrainGuideX,ProcedureGesture.DrainGuideY),
                    PartTreatment.CollectChemistrySample => (ProcedureGesture.SampleContactX,ProcedureGesture.SampleY),
                    PartTreatment.Reduce => (ProcedureGesture.SocketX,ProcedureGesture.SocketY),
                    PartTreatment.MarkScar => (gesture.OutlineX[gesture.OutlineX.Length/2],gesture.OutlineY[gesture.OutlineY.Length/2]),
                    PartTreatment.SecureFragment => (ProcedureGesture.ForeignBodyX,ProcedureGesture.ForeignBodyContactY),
                    _ => (ProcedureGesture.PlateTargetX,ProcedureGesture.PlateTargetY)
                };
            // Precision gestures share the magnifier. Hold pressure stays directly on the pad.
            if (gesture.UsesWrap || gesture.CollectingDebris || gesture.IsCoreProcedure ||
                gesture.Treatment is PartTreatment.Splint or PartTreatment.Reduce or PartTreatment.SecureFragment or
                PartTreatment.ChestDrain or PartTreatment.MarkScar or PartTreatment.CollectChemistrySample)
            {
                const float closeWidth=600, pad=16;
                float centerLimit=Math.Min((site.x-pad)/(float)targetX,(WardWorkBottom-site.y)/(Height-(float)targetY));
                centerLimit=Math.Min(centerLimit,(site.y-129)/(float)targetY);
                float monitorClear=Math.Max((WardMonitorLeft-site.x)/(Width-(float)targetX),
                    (site.y-WardMonitorBottom)/(float)targetY);
                float zoom=Math.Min(closeWidth/Width,Math.Min(centerLimit,monitorClear));
                if (zoom*Width>=545)
                    return new Rect(site.x-(float)targetX*zoom,site.y-(float)targetY*zoom,Width*zoom,Height*zoom);
                // At low feet and monitor-side limbs keep the actual site visible outside the magnifying field.
                // A short physical leader joins them. Every drawn tool and accepted input uses the same zoom.
                linked=true;
                float roomLeft=site.x-pad-21;
                float roomRight=WardMonitorLeft-site.x-21;
                bool leftOfSite=roomLeft>=roomRight || roomLeft>=545;
                float available=leftOfSite ? roomLeft : roomRight;
                float zoomWidth=Math.Min(closeWidth,Math.Max(320,available));
                float zoomHeight=zoomWidth*Height/Width;
                float zoomTop=Math.Max(129,Math.Min(WardWorkBottom-zoomHeight,site.y-(float)targetY*zoomHeight/Height));
                float rightEdge=zoomTop<WardMonitorBottom ? WardMonitorLeft : 1248;
                float zoomLeft=leftOfSite ? site.x-21-zoomWidth : site.x+21;
                return new Rect(Math.Max(pad,Math.Min(rightEdge-zoomWidth,zoomLeft)),zoomTop,zoomWidth,zoomHeight);
            }
            // Keep other native tools directly registered to their physical contact point.
            const float preferredScale = 1.15f;
            float beside = (WardMonitorLeft-site.x)/(Width-(float)targetX);
            float below = (site.y-WardMonitorBottom)/(float)targetY;
            float aboveFooter = (WardWorkBottom-site.y)/(Height-(float)targetY);
            float scale = Math.Max(.70f,Math.Min(preferredScale,Math.Min(aboveFooter,Math.Max(beside,below))));
            float width = Width*scale, height = Height*scale;
            float top = Math.Max(54,Math.Min(WardWorkBottom-height,site.y-(float)targetY*scale));
            float right = top < WardMonitorBottom-.01f ? WardMonitorLeft : 1248;
            float left = Math.Max(16,Math.Min(right-width,site.x-(float)targetX*scale));
            return new Rect(left,top,width,height);
        }

        private Rect BoneHandle(double x,double y) => new Rect(
            canvas.x + (float)x * canvas.width / Width - 2,
            canvas.y + (float)y * canvas.height / Height - 2,4,4);

        private static void DrawSiteLink(Rect field,Vector2 site)
        {
            bool onRight=site.x>=field.xMax;
            float edge=onRight ? field.xMax : field.x;
            float y=Math.Max(field.y+17,Math.Min(field.yMax-19,site.y));
            float stop=site.x+(onRight ? -8 : 8);
            var link=new Color(.94f,.73f,.43f,1);
            Box(new Rect(Math.Min(edge,stop),y-2,Math.Abs(edge-stop),4),Panel);
            Box(new Rect(Math.Min(edge,stop),y-1,Math.Abs(edge-stop),2),link);
            if (Math.Abs(y-site.y)>1)
                Box(new Rect(stop-1,Math.Min(y,site.y),2,Math.Abs(y-site.y)),link);
            foreach (int sign in Signs)
            {
                Box(new Rect(site.x+sign*8-1,site.y-4,3,9),Panel);
                Box(new Rect(site.x+sign*8,site.y-3,1,7),link);
                Box(new Rect(site.x-3,site.y+sign*7,7,1),link);
            }
        }

        public void ReleasePointer()
        {
            StopGestureMotion();
            // Only reset the native hot-control slot when this window still owns it.
            // This zero reset also runs during focus loss or disposal, outside IMGUI.
            if (capturedControl!=0 && GUIUtility.hotControl==capturedControl) GUIUtility.hotControl=0;
            capturedControl=0;
            releaseSeenFrame=-1;
        }

        public bool RecoverPointerRelease(ClinicSession session)
        {
            // A captured release outside the game window can be missing from Unity's GUI event queue.
            var gesture = session.ActiveProcedure;
            if (capturedControl == 0 || gesture == null || gesture != previous) return false;
            if (Input.GetMouseButton(0)) { releaseSeenFrame = -1; return false; }
            // A ready wrap or pressure hold can finish releasing anywhere. Placement requires a valid drop.
            // Update can see the button go up before IMGUI receives that frame's actual MouseUp.
            if (!gesture.WrapReady && !(gesture.HoldingPressure && gesture.PressurePrepared))
            {
                if (releaseSeenFrame < 0) releaseSeenFrame = Time.frameCount;
                if (releaseSeenFrame == Time.frameCount) return false;
            }
            bool committed = HandlePointer(session,gesture,ProcedurePointer.Up,-1,-1);
            ReleasePointer();
            return committed || session.ActiveProcedure == null;
        }

        private static void Box(Rect rect, Color color)
        {
            Color old=GUI.color;
            GUI.color=color;
            GUI.DrawTexture(rect,Texture2D.whiteTexture,ScaleMode.StretchToFill,false);
            GUI.color=old;
        }

        private void DrawCanvas(ClinicSession session,ProcedureGesture g,double claspProgress=-1)
        {
            BindAnatomy(g.Part);
            int x1=Round(g.FirstX), y1=Round(g.FirstY), x2=Round(g.SecondX), y2=Round(g.SecondY);
            int px=Round(g.PlateX), py=Round(g.PlateY);
            int jx=Round(g.JointX), jy=Round(g.JointY);
            int braceX=Round(g.BraceX), braceY=Round(g.BraceY);
            int angle=Round(g.WrapAngle*180/Math.PI), progress=Round(g.WrapProgress*180);
            int rollRadius=Round(WrapDisplayRadius(g)), clothAngle=Round(g.WrapClothAngle*180/Math.PI);
            int clothSlack=g.UsesWrap ? Round(g.WrapSlack*15) : 0;
            int pullGuide=g.UsesWrap && g.WrapPullIsLoose ?
                Round(WrapDisplayRadius(g,g.WrapPullTarget))*(g.WrapNeedsEasing ? -1 : 1) : 0;
            int claspStep=Round(claspProgress*100);
            int flags=(g.ScarMarks<<5)|(g.Dragging?1:0)|(g.FirstAligned?2:0)|(g.SecondAligned?4:0)|
                (g.WrapReady?8:0)|(g.MovingBrace?16:0);
            bool drainMoved = g.Treatment == PartTreatment.ChestDrain && ReadChestDrainDrawState(g);
            bool sampleMoved = ChemistryCanvasChanged(g);
            bool woundMoved = WoundCanvasChanged(g);
            bool coreMoved = CoreCanvasChanged(g);
            bool bleedingChanged = ReadWoundArt(session,g);
            if (!imageValid || drainMoved || sampleMoved || woundMoved || coreMoved || bleedingChanged || oldFirstX!=x1 || oldFirstY!=y1 || oldSecondX!=x2 || oldSecondY!=y2 ||
                oldPlateX!=px || oldPlateY!=py || oldJointX!=jx || oldJointY!=jy || oldAngle!=angle ||
                oldProgress!=progress || oldClaspProgress!=claspStep || oldRollRadius!=rollRadius || oldClothAngle!=clothAngle ||
                oldClothSlack!=clothSlack || oldPullGuide!=pullGuide ||
                oldFlags!=flags || oldBraceX!=braceX || oldBraceY!=braceY ||
                oldBraceSelection!=g.SelectedBrace || oldRollRemainder!=g.WrapRollLayersRemaining)
            {
                oldFirstX=x1; oldFirstY=y1; oldSecondX=x2; oldSecondY=y2;
                oldPlateX=px; oldPlateY=py; oldJointX=jx; oldJointY=jy;
                oldAngle=angle; oldProgress=progress; oldClaspProgress=claspStep; oldFlags=flags;
                oldRollRadius=rollRadius; oldClothAngle=clothAngle; oldClothSlack=clothSlack; oldPullGuide=pullGuide;
                oldBraceX=braceX; oldBraceY=braceY; oldBraceSelection=g.SelectedBrace;
                oldRollRemainder=g.WrapRollLayersRemaining;
                Array.Clear(pixels,0,pixels.Length);
                DrawWorkSurface(g);
                if (g.Treatment==PartTreatment.MarkScar) DrawScar(g);
                else if (g.IsCoreProcedure) DrawCoreCanvas(g);
                else if (g.IsWoundCare) DrawWoundCanvas(g);
                else if (g.Treatment==PartTreatment.CollectChemistrySample) DrawChemistrySample(g);
                else if (g.Treatment==PartTreatment.ChestDrain) DrawChestDrain(g);
                else if (g.Treatment==PartTreatment.SecureFragment) DrawForeignBody(g);
                else if (g.UsesWrap)
                {
                    DrawLimbDressing(g,claspProgress);
                    if (!wardOverlay) Progress(g);
                }
                else if (g.Treatment==PartTreatment.Reduce) DrawJoint(g);
                else DrawFixation(g,(int)ProcedureGesture.FirstTargetX,(int)ProcedureGesture.SecondTargetX,(int)ProcedureGesture.TargetY);
                if (_showGuide) DrawGestureGuide(g);
                for (int y=0;y<Height;y++)
                    for (int x=0;x<Width;x++)
                    {
                        int index = y*Width+x;
                        byte pixel = pixels[index];
                        upload[(Height-1-y)*Width+x] = WorkColors[pixel];
                    }
                if (image==null)
                {
                    image=new Texture2D(Width,Height,TextureFormat.RGBA32,false);
                    image.filterMode=FilterMode.Point;
                    image.wrapMode=TextureWrapMode.Clamp;
                }
                image.SetPixels32(upload);
                image.Apply(false,false);
                imageValid=true;
            }
            Color old=GUI.color;
            GUI.color=Paper;
            GUI.DrawTexture(canvas,image,ScaleMode.StretchToFill,false);
            GUI.color=old;
        }

        private void DrawScar(ProcedureGesture gesture)
        {
            var x=gesture.OutlineX; var y=gesture.OutlineY;
            for (int i=0;i<x.Length;i++)
            {
                if (i>0) Line(x[i-1],y[i-1],x[i],y[i],1,i>=gesture.ScarMarks);
                bool next = i == Math.Min(x.Length-1,gesture.ScarMarks);
                Outline(x[i]-5,y[i]-5,11,11,next ? (byte)2 : (byte)1);
                if (i<gesture.ScarMarks) SolidRect(x[i]-2,y[i]-2,5,5,1);
                if (next) Corners(x[i],y[i],11);
            }
        }
        private static int Round(double value) { return (int)Math.Round(value); }

        private void DrawForeignBody(ProcedureGesture g)
        {
            int x=ProcedureGesture.ForeignBodyX, y=ProcedureGesture.ForeignBodyContactY;
            SolidRect(x-4,y-68,9,72,Steel);
            SolidRect(ProcedureGesture.BraceTrayX-26,36,53,128,Steel);
            SolidRect(ProcedureGesture.BraceTrayX-22,40,45,120,ToolFace);
            Line(x-11,y+5,x+9,y+8,ExposedTissue);
            Arc(x,y+9,39,15,165,1);
            Line(x-39,y+9,x-5,y+9,1);
            Line(x+5,y+9,x+39,y+9,1);
            Outline(x-4,y-69,9,83,1);
            for (int t=y-63; t<y+7; t+=7) Line(x-2,t,x+2,t-3,1);
            Outline(ProcedureGesture.BraceTrayX-24,38,49,124,1);
            DrawBraceSlot(g,1,g.FirstAligned,ProcedureGesture.FirstBraceTrayY,ProcedureGesture.FirstBraceTargetX);
            DrawBraceSlot(g,2,g.SecondAligned,ProcedureGesture.SecondBraceTrayY,ProcedureGesture.SecondBraceTargetX);
            if (g.MovingBrace) DrawBrace(Round(g.BraceX),Round(g.BraceY));
        }

        private void DrawBraceSlot(ProcedureGesture g,int slot,bool fixedInPlace,int trayY,int targetX)
        {
            int trayX=ProcedureGesture.BraceTrayX, targetY=ProcedureGesture.ForeignBodyContactY;
            if (fixedInPlace) { DrawBrace(targetX,targetY); return; }
            Outline(targetX-13,targetY-13,27,27,0);
            Outline(targetX-12,targetY-12,25,25,2);
            Outline(targetX-11,targetY-11,23,23,0);
            Disc(targetX,targetY,g.SelectedBrace==slot ? 2 : 1,2);
            if (g.SelectedBrace==slot) Corners(targetX,targetY,16);
            if (!g.MovingBrace || g.SelectedBrace!=slot) DrawBrace(trayX,trayY);
        }

        private void DrawBrace(int x,int y)
        {
            SolidRect(x-10,y-10,21,21,ToolFace);
            SolidRect(x-8,y-8,17,15,Steel); SolidRect(x-5,y-3,11,7,ToolFace);
            Outline(x-10,y-10,21,21,1);
            for (int t=-5; t<=5; t+=5) Line(x-7,y+t,x+7,y+t,1);
        }

        private static readonly int[] SocketBone = { -105,-9,-53,-9,-30,-14,-17,-21,-9,-21,-6,-18,
            -8,-16,-13,-13,-16,-9,-18,-4,-18,2,-16,8,-12,13,-7,16,-5,19,-8,22,
            -17,22,-31,15,-52,9,-105,9 };
        private static readonly int[] JointBone = { -16,-4,-14,-10,-10,-14,-5,-16,2,-16,9,-13,13,-8,
            18,-7,31,-10,55,-15,72,-17,74,-15,74,-6,71,-3,43,1,29,4,19,7,12,10,
            6,15,0,16,-7,15,-13,11,-16,5 };

        private void DrawJoint(ProcedureGesture g)
        {
            int sx=Round(ProcedureGesture.SocketX),sy=Round(ProcedureGesture.SocketY);
            int jx=Round(g.JointX),jy=Round(g.JointY);
            DrawFragment(SocketBone,sx,sy);
            Shape(JointBone,sx,sy,(byte)2,true);
            // The fixed concave socket stays hollow. The moving convex head is solid and its
            // nearby handle follows the same point the gesture model checks on release.
            DrawFragment(JointBone,jx,jy);
            if (!g.Dragging) Disc(sx,sy,2,2);
            if (g.Dragging && (jx-sx)*(jx-sx)+(jy-sy)*(jy-sy)<=100) Corners(sx,sy,22);
        }

        private void Progress(ProcedureGesture g)
        {
            const int x=96,y=179,w=109;
            SolidRect(x,y,w,6,0);
            Outline(x,y,w,6,1);
            int fill=g.WrapReady ? w-4 : Math.Min(w-7,(int)((w-4)*g.WrapProgress));
            SolidRect(x+2,y+2,fill,2,1);
        }

        private static readonly int[] Signs = {-1,1};
        private void Corners(int x,int y,int radius)
        {
            foreach (int sx in Signs)
                foreach (int sy in Signs)
                {
                    int dx=x+sx*radius,dy=y+sy*radius;
                    Line(dx,dy,dx-6*sx,dy,1); Line(dx,dy,dx,dy-6*sy,1);
                }
        }

        private void Shape(int[] points,int x,int y,byte ink,bool dotted)
        {
            for (int i=0,j=points.Length-2;i<points.Length;j=i,i+=2)
                Line(x+points[j],y+points[j+1],x+points[i],y+points[i+1],ink,dotted);
        }

        private void Dot(int x,int y,byte ink)
        {
            if (x>=0 && y>=0 && x<Width && y<Height) pixels[y*Width+x]=ink;
        }

        private void SolidRect(int x,int y,int width,int height,byte ink)
        {
            for (int dy=0;dy<height;dy++) for (int dx=0;dx<width;dx++) Dot(x+dx,y+dy,ink);
        }

        private void Outline(int x,int y,int width,int height,byte ink)
        {
            Line(x,y,x+width-1,y,ink); Line(x,y+height-1,x+width-1,y+height-1,ink);
            Line(x,y,x,y+height-1,ink); Line(x+width-1,y,x+width-1,y+height-1,ink);
        }

        private void Disc(int x,int y,int radius,byte ink)
        {
            for (int dy=-radius;dy<=radius;dy++)
                for (int dx=-radius;dx<=radius;dx++)
                    if (dx*dx+dy*dy<=radius*radius) Dot(x+dx,y+dy,ink);
        }

        private void Arc(int x,int y,int radius,int first,int last,byte ink)
        {
            int sx=x+Round(radius*Math.Cos(first*Math.PI/180)),sy=y+Round(radius*Math.Sin(first*Math.PI/180));
            for (int a=first+1;a<=last;a++)
            {
                int ex=x+Round(radius*Math.Cos(a*Math.PI/180)),ey=y+Round(radius*Math.Sin(a*Math.PI/180));
                Line(sx,sy,ex,ey,ink); sx=ex; sy=ey;
            }
        }

        private void Line(int ax,int ay,int bx,int by,byte ink,bool dotted=false)
        {
            int dx=bx-ax,dy=by-ay,steps=Math.Max(Math.Abs(dx),Math.Abs(dy));
            if (steps==0) { Dot(ax,ay,ink); return; }
            for (int i=0;i<=steps;i++)
                if (!dotted || i%6<3) Dot(ax+Round((double)i*dx/steps),ay+Round((double)i*dy/steps),ink);
        }

        public void Dispose()
        {
            ReleasePointer();
            if (image!=null) UnityEngine.Object.Destroy(image);
            if (_demoPointer!=null) UnityEngine.Object.Destroy(_demoPointer);
            _demoPointer=null;
            foreach (var dressing in siteDressings)
                if (dressing!=null) UnityEngine.Object.Destroy(dressing);
            Array.Clear(siteDressings,0,siteDressings.Length);
            image=null; previous=null; imageValid=false;
        }
    }
}
