using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class ProcedureWindow
    {
        private bool _motionSound;
        private double _gripX, _gripY;
        private float _lastTravelTime;

        // Read the same transitions that commit the clinical gesture. Repaints, hovering, and
        // rejected pickups never pass this boundary.
        private bool HandlePointer(ClinicSession session,ProcedureGesture g,ProcedurePointer input,double x,double y)
        {
            bool held = g.Dragging, pressedPad = g.HoldingPressure;
            int before = GestureSoundStep(session,g);
            if (input == ProcedurePointer.Down) BeginGestureAttempt(g,before);
            double wrapAt = g.WrapSignedTravel;
            double looseTurn = g.PartialTurn;
            var origin = MaterialPosition(g,_gripX,_gripY);
            bool committed = session.HandleProcedurePointer(g,input,x,y,true,out bool wrapReleased);
            double rollDelta = g.WrapSignedTravel-wrapAt;
            if (input == ProcedurePointer.Down)
            {
                StopGestureMotion();
                _lastTravelTime = Time.unscaledTime;
                _gripX = x; _gripY = y;
                if (g.Dragging) _playGestureSound?.Invoke(ContactCue(g));
            }
            else if (held && g.Dragging && input == ProcedurePointer.Drag && !g.HoldingPressure)
            {
                var destination = MaterialPosition(g,x,y);
                double dx = destination.x-origin.x, dy = destination.y-origin.y;
                double travel = g.UsesWrap ? rollDelta*ProcedureGesture.WrapRadius : Math.Sqrt(dx*dx+dy*dy);
                if (Math.Abs(travel) > .03)
                {
                    double speed = Math.Abs(travel)/Math.Max(1.0/90,Time.unscaledTime-_lastTravelTime);
                    float pitch = (float)Math.Min(1.18,.82+speed/1000);
                    bool reversing = g.UsesWrap && looseTurn*rollDelta<0 && Math.Abs(looseTurn)>=Math.Abs(rollDelta)*.5;
                    string material = g.UsesWrap ? reversing ? "doctor-cloth-unwind" : "doctor-cloth-wind" :
                        g.Treatment is PartTreatment.Splint or PartTreatment.Reduce ? BedsideAudio.SplintSlide :
                        g.Treatment == PartTreatment.MarkScar ? "doctor-marker-trace" : "doctor-instrument-slide";
                    _moveGestureSound?.Invoke(material,pitch);
                    _motionSound = true;
                }
                else StopGestureMotion();
                _lastTravelTime = Time.unscaledTime;
                _gripX = x; _gripY = y;
            }

            int after = GestureSoundStep(session,g);
            if (!g.Dragging && !wrapReleased && !committed && session.ActiveProcedure == g)
                EndGestureAttempt(g,after);
            string cue = null;
            if (g.UsesWrap && after > before)
            {
                float now = Time.unscaledTime;
                cue = g.WrapReady && now-_lastWrapLayerAt < .100f ?
                    BedsideAudio.RapidLayerSettle : BedsideAudio.LayerSettle;
                _lastWrapLayerAt = now;
            }
            else if (committed && g.Treatment == PartTreatment.Reduce) cue = "doctor-bone-seat";
            else if (committed && g.Treatment == PartTreatment.ChestDrain && session.ChestDrainPlaced)
                cue = g.ChestDrainCollectsBlood ? "doctor-drain-fluid" : "doctor-drain-air";
            else if (committed && g.Treatment == PartTreatment.CollectChemistrySample) cue = "doctor-sampler-dock";
            else if (after > before)
                cue = g.Treatment switch
                {
                    PartTreatment.Splint => "doctor-bone-seat",
                    PartTreatment.SecureFragment when !committed => "doctor-tool-seat",
                    PartTreatment.ChestDrain => "doctor-drain-coupler",
                    PartTreatment.CollectChemistrySample => "doctor-sampler-touch",
                    PartTreatment.ClearDebris => "doctor-debris-tray",
                    PartTreatment.MarkScar when input != ProcedurePointer.Down => "doctor-marker-stroke",
                    _ when g.IsCoreProcedure && after < g.CoreStepCount => "doctor-tool-seat",
                    _ => null
                };
            // A committed final fastener, brace or core lock has its own clinical event/cue.
            // A false return from HandleProcedurePointer also occurs on normal intermediate steps.
            if (held && !g.Dragging)
            {
                StopGestureMotion();
                bool awaitingDestination = g.SamplerSelected || g.ChosenChip >= 0 || g.SelectedBrace != 0 || g.CorePicked;
                if (cue == null && !committed && !wrapReleased && !awaitingDestination && (after == before || session.ActiveProcedure != g))
                    cue = ReturnCue(g,pressedPad);
            }
            if (cue != null) _playGestureSound?.Invoke(cue);
            if (wrapReleased) BeginFastening(session,g);
            return committed;
        }

        private static string ContactCue(ProcedureGesture g)
        {
            if (g.HoldingPressure) return "doctor-pad-press";
            if (g.UsesWrap) return BedsideAudio.DressingGrip;
            if (g.Treatment == PartTreatment.MarkScar) return "doctor-marker-stroke";
            if (g.Treatment == PartTreatment.Reduce || g.Treatment == PartTreatment.Splint && !(g.FirstAligned && g.SecondAligned))
                return "doctor-bone-grip";
            return BedsideAudio.InstrumentGrip;
        }

        private static (double x,double y) MaterialPosition(ProcedureGesture g,double penX,double penY)
        {
            // One tool moves at a time. Summing the three splint pieces gives its real travel even
            // on the first event, before the clinical gesture has marked a particular piece moving.
            if (g.IsCoreProcedure) return (g.CoreX,g.CoreY);
            return g.Treatment switch
            {
                PartTreatment.Splint => (g.FirstX+g.SecondX+g.PlateX,g.FirstY+g.SecondY+g.PlateY),
                PartTreatment.Reduce => (g.JointX,g.JointY),
                PartTreatment.SecureFragment => (g.BraceX,g.BraceY),
                PartTreatment.ClearDebris => (g.ChipX,g.ChipY),
                PartTreatment.CollectChemistrySample => (g.SamplerX,g.SamplerY),
                PartTreatment.ChestDrain when g.DrainToolDocked => (g.DrainLeverX,ProcedureGesture.DrainLeverY),
                PartTreatment.ChestDrain => (g.DrainToolX,g.DrainToolY),
                _ => (penX,penY)
            };
        }

        private static string ReturnCue(ProcedureGesture g,bool releasedPad=false)
        {
            if (g.UsesWrap || releasedPad || g.HoldingPressure) return "doctor-cloth-lift";
            if (g.Treatment is PartTreatment.Splint or PartTreatment.Reduce) return "doctor-cradle-return";
            return BedsideAudio.InstrumentReturn;
        }

        private void StopGestureMotion()
        {
            if (_motionSound) _moveGestureSound?.Invoke(null,0);
            _motionSound = false;
        }

        private static int GestureSoundStep(ClinicSession session,ProcedureGesture g)
        {
            if (g.UsesWrap) return g.WrapLayersApplied;
            if (g.IsCoreProcedure) return g.CoreStep;
            return g.Treatment switch
            {
                PartTreatment.Splint or PartTreatment.SecureFragment => (g.FirstAligned ? 1 : 0)+(g.SecondAligned ? 1 : 0),
                PartTreatment.ChestDrain => g.DrainToolDocked ? 1 : 0,
                PartTreatment.CollectChemistrySample => g.SampleCollected ? 1 : 0,
                PartTreatment.ClearDebris => session.RemovedGrateChips,
                PartTreatment.MarkScar => g.ScarMarks,
                _ => 0
            };
        }
    }
}
