using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private enum LessonOperation { None, BodyExam, StoreStrip, OpenDefibrillator, AttachDefibPads, SelectEnergy, ZeroLine, CycleCuff, FlagPressure, Finish }
        private SilvaEncounter _silvaVisit;
        private LessonOperation _lessonOperation;
        private Action _silvaDone;
        private Action<VisitDisposition> _fileSilvaOutcome;
        private bool _cuffDrillFinished, _sittingAtBedside;
        private bool _archivedSilvaLesson;
        private double _ecgAttachedAt;
        public bool HasSilvaVisit { get { return _silvaVisit != SilvaEncounter.None; } }
        private bool IsLesson { get { return HasSilvaVisit && _silvaVisit != SilvaEncounter.Farewell; } }
        private bool LessonReadyToFile => IsLesson && _lessonOperation == LessonOperation.Finish;
        private bool PhysicalEquipment { get { return _shopContext && !IsLesson && !HasCriticalDrill; } }
        private Sprite _silvaPortrait;
        private Rect? _lessonFocus;
        private readonly GUIContent _lessonCaption = new GUIContent();
        private const float ArchivedCaptionWidth = 215;

        private void DrawLessonDialogue()
        {
            if (!DrawWardPlate(WardSpokenLine)) Frame(WardSpokenLine);
            if (!_archivedSilvaLesson && _silvaPortrait != null && _silvaPortrait.texture != null)
            {
                // Frame the face and top of the scarf in the shared counter portrait.
                GUI.DrawTextureWithTexCoords(new Rect(432,646,45,45),_silvaPortrait.texture,
                    new Rect(101f/288,71f/211,86f/288,86f/211));
            }
            _lessonCaption.text = Texts.T(_archivedSilvaLesson ? "Silva’s cue card" : "Dr. Silva");
            // His name keeps its 115-unit plate. The card caption gets the one line it needs; the spoken line
            // beside it still shrinks to fit, so it keeps the 8-unit gap and the filing button's edge.
            float nameWidth = Mathf.Min(_archivedSilvaLesson ? ArchivedCaptionWidth : 115,
                (float)Math.Ceiling(MeasureTextWidth(_title,_lessonCaption))+6);
            ReadableLabel(new Rect(483,650,nameWidth,38),_lessonCaption.text,_title);
            bool complete = _lessonOperation == LessonOperation.Finish;
            float textLeft = 483+nameWidth+8;
            var speech = new Rect(textLeft,644,(complete ? 1040 : 1253)-textLeft,51);
            _lessonCaption.text = _instruction;
            _lessonVoice.fontSize = _compact ? 21 : 20;
            while (_lessonVoice.fontSize > 15 && MeasureTextHeight(_lessonVoice,_lessonCaption,speech.width) > speech.height-2)
                _lessonVoice.fontSize--;
            ReadableLabel(speech,_instruction,_lessonVoice);
            if (complete && WorkshopControl(LessonOperation.Finish,new Rect(1051,647,200,42),
                Texts.T(_archivedSilvaLesson ? "File practice chart" : "Return to Silva"),!Paused,null))
                AcknowledgeSilva();
        }

        private void DrawLessonFocus()
        {
            if (_lessonFocus.HasValue)
            {
                Rect r = _lessonFocus.Value;
                DrawWardOutline(r,BedsideHighlightInk,3);
            }
        }

        public void StartSilvaLesson(int tier, Action done)
        {
            if (tier < 1 || tier > 3) throw new ArgumentOutOfRangeException("tier");
            StartSilvaVisit((SilvaEncounter)tier, done);
        }

        public void StartSilvaFarewell(Action done, Action<VisitDisposition> fileOutcome = null)
        {
            if (!HasSilvaVisit && !HasDayOneVisit) _fileSilvaOutcome = fileOutcome;
            StartSilvaVisit(SilvaEncounter.Farewell, done);
        }

        internal void RestoreSilvaSupport(DoseResult result)
        {
            _session.RestoreSilvaSupport(result);
            RefreshText();
        }

        private void DrawSilvaArchiveLessons()
        {
            for (int grade = 2; grade <= 3; grade++)
            {
                if (!DoctorHost.SilvaArchiveLessonAvailable(grade)) continue;
                var rect = InteractiveWard ? new Rect(20+(grade-2)*202,235,198,38) : new Rect(39,398+(grade-2)*34,348,32);
                if (!Control(rect,Texts.T(grade == 2 ? "Archive · ECG workshop" : "Archive · Pressure workshop"),true)) continue;
                int lesson = grade;
                var store = DoctorRack.ActiveStore;
                StartSilvaLesson(grade, () => DoctorHost.FileSilvaArchiveLesson(store,lesson));
                _archivedSilvaLesson = true;
                RefreshText();
                break;
            }
        }

        private void DrawSilvaSupport(Rect rect,bool active)
        {
            string issue = _session.SilvaSupportIssue;
            if (issue == null && !HasStock("tray")) issue = "Fit the syringe tray.";
            if (Control(rect,Texts.T("Syringe tray"),active && !_session.View.HandsBusy,issue))
                OpenMedicineTray();
        }

        private void StartSilvaVisit(SilvaEncounter kind, Action done)
        {
            if (done == null) throw new ArgumentNullException("done");
            if (HasDayOneVisit) return;
            if (HasCriticalDrill) EndCriticalDrill();
            if (HasSilvaVisit)
            {
                if (kind == _silvaVisit) Visible = true;
                return;
            }
            _shopContext = true;
            // Preserve partial discharge on the real battery while the instructor's kit is in use.
            if (kind != SilvaEncounter.Farewell)
            {
                if (_monitorCellId != 0) _monitorMinutesInProgress[_monitorCellId] = _monitorRunSeconds;
                _monitorCellId = 0;
                _monitorRunSeconds = 0;
            }
            _sittingAtBedside = false;
            _archivedSilvaLesson = false;
            _silvaVisit = kind;
            _silvaDone = done;
            _ecgAttachedAt = -1;
            _cuffDrillFinished = false;
            NewPatient(100);
            _scene.SetVisitorSprite(IsLesson ? "doctor_manikin_bed" : "doctor_silva_bed");
            if (!IsLesson) _session.TryAction(ClinicalAction.Admit);
            RefreshText();
            Visible = true;
        }

        public void EndSilvaVisit() { EndSilvaVisit(resetChart: true); }

        private void EndSilvaVisit(bool resetChart)
        {
            if (!HasSilvaVisit) return;
            if (IsLesson) _monitorRunSeconds = 0;
            _silvaVisit = SilvaEncounter.None;
            _archivedSilvaLesson = false;
            ConfigureMedicalSupplies(null,null,null);
            _silvaDone = null;
            _fileSilvaOutcome = null;
            _lessonOperation = LessonOperation.None;
            Visible = false;
            if (resetChart) NewPatient(100);
        }

        private void AcknowledgeSilva()
        {
            if (!HasSilvaVisit || (IsLesson ? _lessonOperation != LessonOperation.Finish :
                _session.View.Stage != ClinicStage.DiedPeacefully && _session.Disposition != VisitDisposition.CrewTakeover)) return;
            Action done = _silvaDone;
            // R3: the next morning's empty bed remembers the pillow, on the bedside route only.
            if (!IsLesson && _shopContext && _session.View.ComfortGiven)
                ModHelper.SetModDataBool(DoctorMod.ModId, DoctorHost.FarewellComfort, true);
            if (!IsLesson) _fileSilvaOutcome?.Invoke(_session.Disposition);
            EndSilvaVisit();
            done();
        }

        private bool LessonInstrument(int slot)
        {
            // Lend one complete bench per exercise. Nothing is inserted into the player's rack.
            if (slot >= 1 && slot <= 3) return true;
            if (_silvaVisit == SilvaEncounter.FirstLesson) return slot == 0 || slot == 4;
            if (_silvaVisit == SilvaEncounter.StripLesson) return slot == 5 || slot == 8;
            return slot == 6 || DoctorRack.Instruments[slot].Id == "doctor_art_line";
        }

        private string LessonHistory
        {
            get
            {
                if (_silvaVisit == SilvaEncounter.FirstLesson) return "My control box runs the pump in the wrist. Watch the chest plate when you squeeze the bag.";
                if (_silvaVisit == SilvaEncounter.StripLesson) return "I've set the dummy to a test rhythm. I brought strip paper and the manual unit. You're running both.";
                if (_silvaVisit == SilvaEncounter.CuffLesson) return "I've fitted the dummy's pressure sleeve. Let's see what the M4 shows between readings.";
                return "Dr. Silva";
            }
        }

        private string WorkshopStep(LessonOperation operation, string hint)
        {
            _lessonOperation = operation;
            return Texts.T(hint);
        }

        private bool WorkshopControl(LessonOperation operation, Rect r, string label, bool enabled, string issue,
            GUIStyle captionStyle = null)
        {
            enabled = enabled && (!IsLesson || _lessonOperation == operation);
            var tone = operation switch
            {
                LessonOperation.OpenDefibrillator or LessonOperation.AttachDefibPads or LessonOperation.SelectEnergy =>
                    ControlTone.Resuscitation,
                LessonOperation.Finish => ControlTone.Handover,
                _ => ControlTone.Assessment
            };
            if (captionStyle != null && ReferenceEquals(captionStyle,_stopKeyStyle)) tone = ControlTone.Resuscitation;
            bool pressed = Control(r,label,enabled,issue,captionStyle:captionStyle,tone:tone);
            if (IsLesson && enabled && issue == null)
                _lessonFocus = r;
            return pressed;
        }

        private string LessonHint(ClinicView v)
        {
            _lessonOperation = LessonOperation.None;
            if (v.Stage == ClinicStage.AwaitingAdmission)
                return Suggest(ClinicalAction.Admit,"Open a chart for the manikin, doctor. I'll work the control box.");
            if (_silvaVisit == SilvaEncounter.FirstLesson && _session.BodyExamAt < 0)
                return WorkshopStep(LessonOperation.BodyExam,_session.BodyExamRunning ?
                    "Watch the outline move from one part of the manikin to the next." :
                    "Hit Body exam down there. If you lose your place, that little box on the left can jog your memory.");
            if (v.Stage == ClinicStage.HandedOver || _session.PressureFiled ||
                (_silvaVisit == SilvaEncounter.StripLesson && v.LastShockTime >= 0))
                return WorkshopStep(LessonOperation.Finish,_archivedSilvaLesson ?
                    (_silvaVisit == SilvaEncounter.StripLesson ? "File the tracing. Keep the earlier reading so the crew can see what changed." :
                    "File both readings. The line changed first and the cuff confirmed it.") :
                    "That's the drill. Come back to the counter and tell me what you saw.");
            if (_silvaVisit == SilvaEncounter.CuffLesson)
            {
                if (!_session.ArtConnected)
                    return _session.MachineSeconds(CriticalAction.Arterial) > 0 ? Texts.T("Give the line a moment. Watch for the pressure wave.") :
                        WorkshopStep(LessonOperation.ZeroLine,"I've hooked up the pressure line. Zero it on the M4 before we start the cuff.");
                if (_cuffDrillFinished)
                    return WorkshopStep(LessonOperation.FlagPressure,"Both readings are low now. Flag that for the crew before they move the patient.");
                if (!_automaticCuff) return WorkshopStep(LessonOperation.CycleCuff,"Start the M4's automatic cuff. Let's get two pressures off the same arm.");
                if (v.SuccessfulCuffReadings >= 2) return WorkshopStep(LessonOperation.CycleCuff,"Stop the cuff cycle below. Does the new reading agree with the arterial line?");
                return Texts.T(v.SuccessfulCuffReadings == 0 ? "Watch the NIBP box. Let the cuff finish its first squeeze." :
                    "Leave the cuff on. I'm turning the pump down. Which reading moves first?");
            }
            if (v.HandsBusy)
                return Texts.T(v.AedAnalyzing ? "Hands clear. Let the AED finish. I want you to read its advice." :
                    v.PulseFinding == "Assessing..." ? "Keep your fingers there. Give the pulse check a moment." :
                    "Hold the seal. Watch the chest plate while the bag takes over.");
            if (_silvaVisit == SilvaEncounter.StripLesson)
            {
                if (!v.EcgConnected) return Suggest(ClinicalAction.AttachEcg,"Clip the M3 leads to the manikin. Let's get that rhythm on paper.");
                if (_stripTime < 0)
                {
                    if (v.Time - _ecgAttachedAt < 6) return Texts.T("Let the M3 trace run for six seconds. I want a whole strip to look at.");
                    return WorkshopStep(LessonOperation.StoreStrip,"Print that strip. You can find it in the folder by the bed.");
                }
                if (!_defibOpen || !DefibPadsAttached) return LessonDefibrillatorSetup();
                if (v.SelectedJoules != 300) return WorkshopStep(LessonOperation.SelectEnergy,"Your turn at the dial. Set the manual unit to 300 J for this dummy run.");
            }
            if (v.Stage == ClinicStage.Recovery)
            {
                if (v.PulseFinding.StartsWith("Earlier",StringComparison.Ordinal) && !_session.MonitorPulse.HasValue)
                    return Suggest(ClinicalAction.AssessPulse,"See that rhythm change? Back to the wrist. Tell me if the pulse is back.");
                if (!v.OximeterConnected) return Suggest(ClinicalAction.AttachOximeter,"Now clip on the finger probe. Let's see if it picks up the pulse you felt.");
                if (!v.CuffMeasuring && v.Systolic.Validity != MeasurementValidity.Reliable)
                    return Suggest(ClinicalAction.MeasureCuff,"Take a cuff pressure. I'll need that number when you hand over.");
                if (v.CanHandover) return Suggest(ClinicalAction.Handover,"Pulse checked, pressure recorded. Hand over to me when you're ready.");
                return Texts.T("Give the cuff and probe a moment. Watch for a pressure and a steady pulse reading.");
            }
            if (v.CanShock && !_defibOpen) return LessonDefibrillatorSetup();
            if (v.CanShock) return Suggest(ClinicalAction.Shock,"Everyone clear? Deliver the shock through the dummy's pads.");
            if (v.ChargedJoules > 0 && v.CprActive) return Suggest(ClinicalAction.StopCpr,"Use Stop CPR below. Hands off the manikin before the shock.");
            if (v.DefibCharging) return Texts.T("Keep your eye on the bar. Wait for READY before you do anything else.");
            if (v.CanCharge && (_silvaVisit == SilvaEncounter.StripLesson || v.ShockAdvised))
                return !_defibOpen || !DefibPadsAttached ? LessonDefibrillatorSetup() :
                    Suggest(ClinicalAction.ChargeDefibrillator,"Go ahead and charge it. Keep an eye on that bar.");
            if (v.PulseFinding == "Not assessed") return Suggest(ClinicalAction.AssessPulse,"Find the dummy’s right hand on the chart and check the pulse at the wrist. What do you feel?");
            if (!v.CprActive) return Suggest(ClinicalAction.StartCpr,"No pulse under your fingers? Start compressions on the chest plate.");
            if (_session.CompressionCount < 3) return Texts.T("Tap and release Space three times. Keep a steady beat.");
            if (!v.EcgConnected) return Suggest(ClinicalAction.AttachEcg,"Keep those compressions going. Attach the ECG leads so we can see the rhythm.");
            if (!v.AirwaySupported) return Suggest(ClinicalAction.SupportAirway,"Fit the bag and mask. Watch for the chest plate to lift.");
            if (!_defibOpen || !DefibPadsAttached) return LessonDefibrillatorSetup();
            return Suggest(ClinicalAction.AedAnalyze,"Clear the dummy and start the AED's rhythm analysis. Let's hear what it says.");
        }

        private string LessonDefibrillatorSetup()
        {
            if (_defibPadsStarted < 0)
                return WorkshopStep(LessonOperation.AttachDefibPads,_chestPadsOpen ?
                    "Pick up a pad and seat it in its outline. Then fit the other one." :
                    "Select the dummy's chest and attach the pads. I'll wait while you fit them.");
            if (!DefibPadsAttached) return Texts.T("Watch the pads settle on the chest.");
            return WorkshopStep(LessonOperation.OpenDefibrillator,"Open the defibrillator so you can reach its controls.");
        }

        private void RefreshManikinText(ClinicView v)
        {
            _observedCritical = false;
            _clinicalAlert = "";
            _technicalAlert = "";
            _attendant = v.AirwaySupported ? Texts.T("Test lung connected. Chest plate lifts with the bag.") : "";
            _phaseAndClock = Texts.T(_lessonOperation == LessonOperation.Finish ? "DRILL COMPLETE" : "MANIKIN DRILL") + "   " + _clock;
            _pulseFinding = v.PulseFinding == "Not assessed" ? "" :
                v.PulseFinding == "Assessing..." ? Texts.T("Checking the pulse bulb…") :
                v.PulseFinding == "No definite pulse felt" ? Texts.T("Pulse bulb still.") :
                v.PulseFinding.StartsWith("Earlier",StringComparison.Ordinal) ? Texts.T("Pulse bulb needs rechecking.") :
                Texts.T("Pulse bulb beating.");
        }

        private void RefreshSilvaText(ClinicView v)
        {
            _patientCaption = Texts.T("Dr. Silva");
            _complaint = Texts.T(v.SilvaPulseLost ? "Silva lies still. His eyes are closed." :
                "Silva looks up at you. His breathing is shallow.");
            _instruction = v.ComfortGiven ? "That's a better angle for his head. I'll stay close." :
                "I could keep supporting him or stay by his side.";
            _attendant = v.AirwaySupported ? Texts.T("The bag lifts his chest.") : "";
            // R3: once he no longer answers, his wrist has a finding of its own in place of the shared pulse line.
            if (SilvaWristSilent(v)) _pulseFinding = Texts.T("Nothing at the wrist.");
        }

        private static bool SilvaWristSilent(ClinicView v) => v.SilvaPulseLost && v.PulseFinding == "No definite pulse felt";

        // The note line is timed. The first wrist check while he can still speak gets his voice for at least 6 s: before
        // 17 s it holds the note line back, later it stands in for it and the note line returns. His last words and
        // his answer to the support pack keep their place.
        private const double SilvaNoteLineAt = 17, SilvaWristLineHold = 6;
        private string SilvaBedsideWords(ClinicView view)
        {
            if (view.SilvaSpoke) return DoctorVisitor.FarewellWords;
            if (_session.SilvaSupportResponded) return "That helped. I've left a note with your clinic papers.";
            double wrist = _session.SilvaWristCheckedAt;
            if (wrist >= 0 && view.Time < Math.Max(SilvaNoteLineAt, wrist + SilvaWristLineHold))
                return "Go on. Tell me what you get the second time.";
            return view.Time >= SilvaNoteLineAt ? "I left a note with your clinic papers. Read it when you have time." :
                "Give me a moment to catch my breath.";
        }

        private void DrawFarewellChoices(bool active)
        {
            ClinicView v = _session.View;
            if (!v.SilvaPulseLost)
                DrawStatusPlate(InteractiveWard ? WardSpokenLine : new Rect(403,620,394,79),Texts.T(SilvaBedsideWords(v)));
            if (Control(new Rect(19,611,181,34),Texts.T("Make him comfortable"),active && !v.ComfortGiven))
                _session.TryAction(ClinicalAction.OfferComfort);
            if (Control(new Rect(206,611,179,34),Texts.T("Sit beside him"),active))
            {
                if (!v.SittingWithSilva) _session.TryAction(ClinicalAction.StayBeside);
                _sittingAtBedside = true;
            }
        }

        private void DrawSilvaCrewControl(Rect rect, bool active)
        {
            if (!_session.SilvaCrewCalled)
            {
                if (Control(rect,Texts.T("Call Medbay"),active)) _session.TryCallSilvaCrew();
                return;
            }
            if (!_session.SilvaCrewReady)
            {
                ReadableLabel(rect,Format("Crew ETA · {0}s",_session.SilvaCrewSeconds),_small);
                return;
            }
            if (Control(rect,Texts.T("Ask crew to take over"),active) && _session.TrySilvaCrewTakeover()) RefreshText();
        }

        private void DrawSilvaFarewell()
        {
            ClinicView v = _session.View;
            bool handedOver = _session.Disposition == VisitDisposition.CrewTakeover;
            bool ended = v.Stage == ClinicStage.DiedPeacefully;
            if (!InteractiveWard) DrawRoomImage();
            ReadableLabel(new Rect(22,15,320,30),Texts.T("Dr. Silva"),_title);
            DrawBedsideMonitor();
            string words = handedOver ? "The crew has taken over Silva’s care." :
                ended ? "His breathing slows, then stops. You stay beside him." :
                v.SilvaPulseLost ? "He no longer answers when you speak." : SilvaBedsideWords(v);
            string spoken = Texts.T(words);
            // R3: the status plate keeps the plain statement of the death; the wide line plate names the line
            // that waits for a name.
            if (ended) spoken += (Texts.Chinese || Texts.Japanese ? "" : " ") +
                Texts.T("The last line of his chart is blank, waiting for the name of the doctor on duty.");
            DrawStatusPlate(WardSpokenLine,spoken);
            if (ended || handedOver)
            {
                DrawStatusPlate(new Rect(20,100,385,40),Texts.T(ended ? "Dr. Silva has died." : "Ward update pending."));
                if (Control(WardFinishAction,Texts.T("Sign his chart"),true))
                {
                    AcknowledgeSilva();
                    return;
                }
                if (Control(new Rect(20,258,300,38),Texts.T("Read his chart"),true))
                    OpenCareReview(_session.CareJournal);
            }
            else
            {
                if (Control(new Rect(20,258,300,38),Texts.T("Return to his bedside"),true)) _sittingAtBedside = false;
                DrawSilvaCrewControl(WardFinishAction,!Paused && !_hostPaused && ControlsAvailable);
            }
        }
    }
}
