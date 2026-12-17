using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private const int SuddenCollapsePracticeSeed = 100;
        private const int PumpRoomCollapsePracticeSeed = 101;
        private const int TraumaPracticeSeed = -107;
        private const int DislocationPracticeSeed = -108;
        private Rect ChartRect => RoomBedside ? RoomBodyMap : new Rect(18,63,400,338);
        private static readonly Rect PatientImageRect = new Rect(420,61,378,189);
        private Rect VisitSupportAction => InteractiveWard ? new Rect(22,516,129,39) : new Rect(817,367,213,39);
        private Rect VisitStatus
        {
            get
            {
                if (!InteractiveWard) return new Rect(1037,367,221,39);
                const float left = 22, gap = 8;
                float right = ProjectWardArt(DiagnosticsArt).x - gap;
                return new Rect(left,555,Mathf.Min(191,right-left),38);
            }
        }

        private Rect WardFindingStatusBounds => WardUpright ? new Rect(20,530,454,61) : new Rect(829,636,413,45);

        // The camera also contains the far wall and monitor stand. Crop the active patient's bed
        // in the same aspect ratio, keeping the chest, mask, hand and feet in the visible frame.
        private static readonly Rect PatientCrop = new Rect(.195f,.275f,.65f,.65f);
        private static readonly Rect EmptyBedRect = new Rect(16,59,784,392);
        private static readonly BodyPart[] ChartOrder =
        {
            BodyPart.Head, BodyPart.Chest, BodyPart.Abdomen,
            BodyPart.RightUpperArm, BodyPart.RightForearm, BodyPart.RightHand,
            BodyPart.LeftUpperArm, BodyPart.LeftForearm, BodyPart.LeftHand,
            BodyPart.RightThigh, BodyPart.RightLowerLeg, BodyPart.RightFoot,
            BodyPart.LeftThigh, BodyPart.LeftLowerLeg, BodyPart.LeftFoot
        };
        private static readonly string[] PartNames =
        {
            "Head", "Chest", "Abdomen", "Right upper arm", "Right forearm", "Right hand",
            "Left upper arm", "Left forearm", "Left hand", "Right thigh", "Right lower leg",
            "Right foot", "Left thigh", "Left lower leg", "Left foot"
        };
        private readonly AnatomyMap _anatomy = new AnatomyMap();
        private Func<BodyPart,PartInjury> _injuriesOnChart;
        private BodyPart _selectedPart;
        private bool _diagnosisOpen;
        private GUIStyle _diagnosisButton, _diagnosisSummary;

        private static string PartName(BodyPart part)
        {
            int i = Array.IndexOf(ChartOrder,part);
            return i < 0 ? "" : Texts.T(PartNames[i]);
        }

        private BodyPart SuggestedPart()
        {
            if (IsLesson && _lessonOperation == LessonOperation.AttachDefibPads) return BodyPart.Chest;
            switch (_suggestedAction)
            {
                case ClinicalAction.SupportAirway: return BodyPart.Head;
                case ClinicalAction.StartCpr:
                case ClinicalAction.AttachEcg:
                case ClinicalAction.CheckConnections: return BodyPart.Chest;
                case ClinicalAction.AssessPulse:
                case ClinicalAction.AttachOximeter: return _session.PreferredFinger;
                case ClinicalAction.MeasureCuff: return _session.PreferredUpperArm;
                default: return BodyPart.None;
            }
        }

        private void DrawPatientBed(bool empty,bool active,bool wardDevices = false,bool coveredWard = false,
            bool examSlipUnderControls = false,bool dockOpen=false)
        {
            bool large = !empty && !HasSilvaVisit;
            bool ward = InteractiveWard;
            if (!ward) Frame(new Rect(11,55,793,large ? 547 : 406));
            if (empty)
            {
                if (!ward && _scene.Image != null) GUI.DrawTexture(EmptyBedRect,_scene.Image,ScaleMode.ScaleToFit);
                if (ward) DrawWardDevices(false,includeDiagnostics:false,artworkOnly:coveredWard);
                string intake = Texts.T(_vacantBedHint);
                bool showIntake = !VacantPreferences && !string.IsNullOrEmpty(intake) && (!ward || intake != EmptyBedThought());
                var vacant = new Rect(20,64,showIntake ? ward ? 400 : 775 : 202,showIntake ? 83 : VacantPreferences ? 34 : 38);
                Fill(vacant,Background);
                ReadableLabel(new Rect(31,67,vacant.width-28,29),Texts.T("Vacant bed"),_title);
                if (showIntake) ReadableLabel(new Rect(31,101,vacant.width-28,45),intake,_label);
                return;
            }
            if (!ward)
            {
                if (RoomBedside) DrawRoomImage();
                else if (_scene.Image != null) GUI.DrawTextureWithTexCoords(PatientImageRect,_scene.Image,PatientCrop);
            }
            if (RoomBedside && Event.current.type==EventType.Repaint) DrawPatientDressings();
            bool accessoryBlocksProps = InteractiveWard && AccessoryAtSite;
            if (ward && !HasSilvaVisit && _session.View.SettlementReady)
            {
                DrawWardDevices(false,artworkOnly:true);
                if (!coveredWard) DrawWardChartObject(!_hostPaused && !Paused && ControlsAvailable);
                return;
            }
            if (wardDevices) DrawWardDevices(active && !_wardChartOpen && (dockOpen || !_defibOpen && !_compressorOpen) &&
                !_session.PowerNeedsIsolation,leftActive:!accessoryBlocksProps && !dockOpen,artworkOnly:coveredWard && !dockOpen);
            if (wardDevices && LiveCare && WardUpright && Event.current.type==EventType.Repaint)
                DrawSupportLines();
            if (dockOpen)
            {
                WardChartObject(false,artworkOnly:true);
                DrawRoomBodyTargets(active);
                return;
            }
            if (LessonReadyToFile)
            {
                if (ward) DrawWardChartObject(!Paused && !_hostPaused && ControlsAvailable);
                else DrawLegacyStripFile(!Paused && !_hostPaused && ControlsAvailable);
                return;
            }
            if (_session.WardMovedAt >= 0 && !(Workflow && _session.View.CprActive))
            {
                var cot = WardUpright ? new Rect(430,60,179,34) : new Rect(425,65,179,34);
                if (!DrawWardPlate(cot)) Fill(cot,Panel);
                DrawCotIcon(new Rect(cot.x+4,cot.y+1,34,31));
                ReadableLabel(new Rect(cot.x+43,cot.y,134,34),Texts.T("Recovery cot"),_small);
            }
            if (active && _session.View.CprActive && !Workflow)
                DrawCompressionCue(WardUpright ? new Rect(433,60,369,36) : ward ? WardCompressionCue : null);
            if (coveredWard) return;
            if (ward)
            {
                DrawWardChartObject(!Paused && !_hostPaused && !_confirmReset && ControlsAvailable && !accessoryBlocksProps);
                if (examSlipUnderControls) _roomExamSlip = DrawPaperMotion();
            }
            else if (active && _selectedPart!=BodyPart.None && Control(
                RoomBedside ? new Rect(70,326,124,34) : new Rect(673,65,122,34),Texts.T("Case notes"),true))
                _selectedPart=BodyPart.None;
            if (LiveCare && !ward) DrawPatientHistoryActions(active);
            if (!Workflow && _session.OneRideVisit && (ward || !_session.HasWitnessSlip && !_session.SecondWorkOrderVisit))
                DrawOneRideControl(active);
            if (active && AnatomyVisible && !_bodyExamListOpen)
            {
                BodyPart hit = AnatomyMap.HitTest(ChartRect,_pointer,_session.VisibleLimbLoss);
                ObserveAnatomy(ChartRect);
                if (hit!=BodyPart.None) _hoverReason=PartName(hit);
                if (hit!=BodyPart.None && Pressed(ChartRect,GUIContent.none,GUIStyle.none,
                    hit != _selectedPart ? "doctor-exam-cloth" : null)) _selectedPart=hit;
            }
            DrawRoomBodyTargets(active);
            if (_chestPadsOpen) return;
            if (Workflow)
            {
                if (DrawWorkArea(active)) return;
                DrawWorkShortcuts(active);
            }
            if (active && AnatomyVisible)
            {
                if (_session.SiteAbsent(_selectedPart)) _selectedPart = BodyPart.None;
                Rect previous = RoomBedside ? new Rect(26,326,39,34) : new Rect(420,252,43,36);
                Rect next = RoomBedside ? new Rect(199,326,39,34) : new Rect(752,252,43,36);
                if (Pressed(previous,"‹",_button))
                    _selectedPart = NearbyChartSite(-1);
                if (Pressed(next,"›",_button))
                    _selectedPart = NearbyChartSite(1);
            }
            string name = _selectedPart == BodyPart.None ? Texts.T("Body chart") : PartName(_selectedPart);
            if (RoomBedside)
            {
                if (_selectedPart != BodyPart.None)
                    DrawStatusPlate(ward ? new Rect(20,100,WardUpright ? 193 : 154,27) : RoomSiteHeading,name);
            }
            else ReadableLabel(new Rect(470,255,278,32),name,_title);
            if (!AccessoryAtSite) CloseAccessoryFace();
            if (LiveCare && _selectedPart != BodyPart.None)
            {
                if (_selectedPart == BodyPart.Chest && !_session.PowerNeedsIsolation) DrawChestPadOpener(active);
                if (AccessoryAtSite && !_session.PowerNeedsIsolation)
                {
                    DrawAccessoryFace(active);
                    return;
                }
                DrawLocalFindings(active);
                DrawStrokeSiteCare(active);
                if (!Workflow || !_session.View.CuffMeasuring) DrawCirculationMedicine(active);
                if (_selectedPart == BodyPart.Head && large && !_session.PowerNeedsIsolation) DrawThermometerOpener(active);
            }
            else if (!ward && LiveCare && _session.SecondWorkOrderVisit)
            {
                DrawRoomWorkupSurface();
                DrawWorkOrderNotes(active);
            }
            else if (!ward || (!LiveCare && !WardUpright))
            {
                bool expanded = _session.WitnessText.Length > 0 ||
                    large && (_session.ChaseDispatch || _session.TransferContext != null || _session.KettleHistoryNote != null);
                DrawSiteFinding(new Rect(425,293,368,expanded ? 191 : IsLesson && active ? 59 : large ? 135 : 110),ChartHistory(),_small);
            }
            float actionY = ward ? 261 : large ? 498 : 406;
            Rect actionStrip = new Rect(18,actionY,781,49);
            if (!ward) Fill(actionStrip,Panel);
            if (_session.View.Stage == ClinicStage.AwaitingAdmission)
            {
                BodyAction(ward ? new Rect(20,actionY+5,Mathf.Min(390,WardCareWidth),39) : new Rect(24,actionY+5,766,39),
                    IsLesson ? _admitManikin : _admit,!Paused && !_confirmReset,ClinicalAction.Admit);
                return;
            }
            if (!LiveCare) return;
            if (_session.PowerNeedsIsolation)
            {
                var cable = new Rect(24,actionY+5,273,39);
                if (ProcedureControl(cable,Texts.T("Disconnect power cable"),active,tone:ControlTone.Resuscitation))
                    RunCritical(CriticalAction.IsolatePower);
                DrawPlugIcon(cable.x+12,cable.y+10);
                ReadableLabel(new Rect(310,actionY+7,478,34),Texts.T("The damaged cable is still live."),_warning);
                return;
            }
            BodyPart guided = IsLesson ? SuggestedPart() : BodyPart.None;
            if (!ward && guided!=BodyPart.None && guided!=_selectedPart)
            {
                var button = new Rect(425,354,368,40);
                if (Control(button,PartName(guided),active)) _selectedPart=guided;
                if (active) _lessonFocus=button;
            }
            if (_selectedPart==BodyPart.None)
            {
                if (_session.IsComplaintVisit) return;
                if (_session.NeedsBedsideBag)
                {
                    BodyAction(new Rect(24,actionY+5,273,39),_airway,active && !_session.View.HandsBusy,ClinicalAction.SupportAirway);
                    if (!ward) ReadableLabel(new Rect(310,actionY+7,478,34),_attendant,_small);
                }
                else if (!IsLesson && !ward)
                {
                    string hint = _session.CompletedBodyExam == null ? Texts.T("Select a site on the patient.") :
                        Format("Choose a body area or open {0}.",Texts.T("Exam findings"));
                    ReadableLabel(new Rect(32,actionY+6,735,38),hint,_label);
                }
                return;
            }
            bool permitted=active && (guided==BodyPart.None || guided==_selectedPart);
            const float startX = 20;
            float slotWidth = (WardCareWidth+4)/3;
            var first = ward ? new Rect(startX,actionY+5,slotWidth-4,39) : new Rect(24,actionY+5,242,39);
            var second = ward ? new Rect(startX+slotWidth,actionY+5,slotWidth-4,39) : new Rect(273,actionY+5,242,39);
            var third = ward ? new Rect(startX+2*slotWidth,actionY+5,slotWidth-4,39) : new Rect(522,actionY+5,265,39);
            ClinicView v=_session.View;
            if (_session.StoryLimb)
            {
                DrawStoryActions(first,second,third,permitted);
                return;
            }
            if (_session.IsMedicalReferral)
            {
                DrawMedicalSiteActions(first,second,third,permitted);
                return;
            }
            if (_session.UsesLimbHandover)
            {
                if (_session.MayTestWaterSample && StorySupplyButton(third,"Test tap-water sample","water-strip",permitted))
                { if (_session.TestWaterSample()) ShowProcedureResult(); }
                else if (_session.WaterSampleFiled)
                    ReadableLabel(third,Texts.T("Tap-water strip filed"),_small);
                if (_selectedPart==BodyPart.RightHand || _selectedPart==BodyPart.LeftHand ||
                    _selectedPart==BodyPart.RightFoot || _selectedPart==BodyPart.LeftFoot)
                {
                    if (ProcedureControl(first,Texts.T("Check circulation"),permitted && _session.CanCheckLimb(_selectedPart),
                        tone:ControlTone.Assessment) && _session.TryCheckLimb(_selectedPart))
                    { RefreshText(); }
                }
                if (_selectedPart==BodyPart.Chest)
                {
                    DrawChestCompressions(first,permitted);
                    DrawChestMonitorActions(second,third,permitted);
                }
                else if (_selectedPart==BodyPart.Head)
                    BodyAction(first,_airway,permitted && !v.AirwaySupported,ClinicalAction.SupportAirway);
                else if (_selectedPart==BodyPart.RightHand || _selectedPart==BodyPart.LeftHand)
                    BodyAction(second,_attachOx,permitted && !v.OximeterConnected,ClinicalAction.AttachOximeter);
                else if (_selectedPart==BodyPart.RightUpperArm || _selectedPart==BodyPart.LeftUpperArm)
                    DrawCuffOpener(second,permitted);
                return;
            }
            switch (_selectedPart)
            {
                case BodyPart.Head:
                    BodyAction(first,_airway,permitted && !v.AirwaySupported,ClinicalAction.SupportAirway);
                    if (_session.HasBedsideMaskCheck)
                    {
                        string issue = _session.CriticalActionIssue(CriticalAction.ServiceCircuit,BodyPart.Head);
                        if (ProcedureControl(second,Texts.T("Refit mask"),permitted && issue == null,issue,tone:ControlTone.Resuscitation))
                            RunCritical(CriticalAction.ServiceCircuit);
                        if (_icons[3] != null && _icons[3].texture != null)
                            GUI.DrawTexture(new Rect(second.x+6,second.y+5,29,29),_icons[3].texture,ScaleMode.ScaleToFit);
                    }
                    break;
                case BodyPart.Chest:
                    if (!HasSilvaVisit)
                        DrawChestCompressions(first,permitted);
                    else if (!_session.CprEngaged)
                        BodyAction(first,_startCpr,permitted &&
                            (_silvaVisit!=SilvaEncounter.Farewell || v.SilvaPulseLost),ClinicalAction.StartCpr);
                    if (ShowsChestTwelveLead)
                        DrawChestMonitorActions(second,third,permitted);
                    else
                    {
                        BodyAction(second,_attachEcg,permitted && !v.EcgConnected,ClinicalAction.AttachEcg);
                        BodyAction(third,_connections,permitted,ClinicalAction.CheckConnections);
                    }
                    break;
                case BodyPart.RightForearm:
                case BodyPart.LeftForearm:
                case BodyPart.RightHand:
                case BodyPart.LeftHand:
                    BodyAction(first,_assess,permitted,ClinicalAction.AssessPulse);
                    if (_selectedPart==BodyPart.RightHand || _selectedPart==BodyPart.LeftHand)
                        BodyAction(second,_attachOx,permitted && !v.OximeterConnected,ClinicalAction.AttachOximeter);
                    else if (_silvaVisit == SilvaEncounter.Farewell)
                        DrawSilvaSupport(second,permitted);
                    else if (ForearmLineVisible)
                        WorkTest(second,CriticalAction.Arterial,permitted);
                    if (CriticalGlucoseAtHand) DrawGlucoseAction(third,permitted);
                    break;
                case BodyPart.RightUpperArm:
                case BodyPart.LeftUpperArm:
                    DrawCuffOpener(third,permitted);
                    break;
            }
        }

        private void DrawPatientDressings()
        {
            foreach (var part in ChartOrder)
            {
                if ((_session.DressingLayersApplied(part)==0 && !_session.GraftInPlace(part)) ||
                    _session.SiteAbsent(part) || !TryProjectPatientSite(part,out var point)) continue;
                BodyPart along=part switch
                {
                    BodyPart.LeftHand or BodyPart.LeftUpperArm => BodyPart.LeftForearm,
                    BodyPart.RightHand or BodyPart.RightUpperArm => BodyPart.RightForearm,
                    BodyPart.LeftForearm => BodyPart.LeftHand, BodyPart.RightForearm => BodyPart.RightHand,
                    BodyPart.LeftFoot or BodyPart.LeftThigh => BodyPart.LeftLowerLeg,
                    BodyPart.RightFoot or BodyPart.RightThigh => BodyPart.RightLowerLeg,
                    BodyPart.LeftLowerLeg => BodyPart.LeftFoot, BodyPart.RightLowerLeg => BodyPart.RightFoot,
                    _ => BodyPart.Chest
                };
                double angle=TryProjectPatientSite(along,out var other) ?
                    Math.Atan2(other.y-point.y,other.x-point.x) : Math.PI*.5;
                float size=Math.Max(20,Math.Min(40,RoomSiteBounds(part,point).width*.67f));
                _procedureWindow.DrawSiteDressing(point,size,angle,_session,part);
            }
        }

        private bool CompanionSuppliesHistory =>
            _session.HasWitnessSlip || _session.SecondWorkOrderVisit || _session.StockRoomExposure;

        private void DrawPatientHistoryActions(bool active,Rect? paperTarget = null,bool companion = false)
        {
            if (paperTarget.HasValue && companion != CompanionSuppliesHistory) return;
            bool pending = paperTarget.HasValue && _session.ChartHistoryPending;
            if (_session.HasWitnessSlip)
            {
                string issue = _session.CriticalActionIssue(CriticalAction.AskWitness,BodyPart.None);
                if (HistoryControl(new Rect(611,105,184,40),Texts.T("Ask the witness"),active,issue,paperTarget,actionReady:pending))
                {
                    RunCritical(CriticalAction.AskWitness);
                    if (_session.WitnessText.Length > 0) _selectedPart=BodyPart.None;
                }
                return;
            }
            if (_session.SecondWorkOrderVisit)
            {
                DrawWorkOrderClerk(active,paperTarget);
                return;
            }
            if (!InteractiveWard && _session.OneRideVisit) return;
            bool canTalk = active && !_session.View.HandsBusy;
            string speechIssue = paperTarget.HasValue && !companion && !_session.PatientCanAnswerHistory ?
                PatientCannotSpeak : null;
            if (_session.LaundryVisit)
            {
                if (HistoryControl(new Rect(565,105,230,40),Texts.T("Ask about the cough"),canTalk,speechIssue,paperTarget,actionReady:pending) &&
                    _session.AskLaundryHistory()) ShowProcedureResult();
                return;
            }
            if (_session.IsNativeMedicineChart)
            {
                bool decision = _session.CanDiscussRecovery || _session.RecoveryDosePending;
                string caption = decision ? "Discuss a recovery plan" :
                    _session.StockRoomExposure ? "Ask what the coworker saw" :
                    _session.FaintingFollowup ? "Check for dizziness" :
                    _session.QuietPurchaseRecheck ? "Recheck shoulder" : "Ask about symptoms";
                Rect? firstAid = null;
                if (_session.CanAskFaintingFirstAid)
                {
                    if (paperTarget is Rect row)
                    {
                        firstAid = new Rect(row.xMax-116,row.y,116,row.height);
                        row.width -= 122;
                        paperTarget = row;
                    }
                    if (HistoryControl(new Rect(420,105,144,40),Texts.T("First aid?"),canTalk,speechIssue,firstAid,
                        actionReady:paperTarget.HasValue && _session.ChartFirstAidPending) &&
                        _session.AskFaintingFirstAid())
                    {
                        _wardFirstAidReply = Texts.T(_session.View.ActionFeedback);
                        ShowProcedureResult();
                    }
                }
                if (HistoryControl(new Rect(569,105,226,40),Texts.T(caption),canTalk,
                        speechIssue ?? _session.FaintingRecheckIssue ?? _session.QuietPurchaseRecheckIssue,paperTarget,actionReady:pending))
                {
                    if (decision)
                    {
                        CloseWardChart();
                        OpenQuickCare(QuickPanel.Dose,NativeMedicine.CareKey(NativeMedicine.Synaprest));
                        return;
                    }
                    if (!_session.AskNativeConsultHistory()) return;
                    _wardHistoryReply = AppendWardNote(_wardHistoryReply,Texts.T(_session.View.ActionFeedback));
                    if (_session.KettleHistoryNote != null) _selectedPart = BodyPart.None;
                    ShowProcedureResult();
                }
                return;
            }
            if (_session.BuildingSecondOpinionVisit &&
                HistoryControl(new Rect(592,105,203,40),Texts.T("Ask about the pain"),canTalk,speechIssue,paperTarget,actionReady:pending) &&
                _session.AskBuildingSymptoms()) ShowProcedureResult();
            else if (_session.IsComplaintVisit &&
                HistoryControl(new Rect(611,105,184,40),Texts.T("Ask about symptoms"),canTalk,speechIssue,paperTarget,actionReady:pending) &&
                _session.AskComplaintHistory()) ShowProcedureResult();
        }

        private string ChartHistory()
        {
            string witness = _session.WitnessText;
            string context = _session.ChaseDispatch ? ClinicSession.ChaseNoTransfer : _session.TransferContext;
            string notes = context == null ? _complaint : _complaint + "\n\n" + Texts.T(context);
            if (witness.Length > 0) notes += "\n\n" + Texts.T(witness);
            if (_session.KettleHistoryNote is string medicineHistory) notes += "\n\n" + Texts.T(medicineHistory);
            if (LiveCare && _session.VisibleLimbLoss != LimbLoss.None) notes += "\n\n" + Texts.T(_session.LimbCustodyNote);
            return notes;
        }

        private BodyPart NearbyChartSite(int direction)
        {
            int index = Array.IndexOf(ChartOrder,_selectedPart);
            if (index < 0) index = direction > 0 ? ChartOrder.Length-1 : 0;
            do { index = (index+direction+ChartOrder.Length)%ChartOrder.Length; }
            while (_session.SiteAbsent(ChartOrder[index]));
            return ChartOrder[index];
        }

        private string ThermalPowerIssue => _model < 4 ? "Fit an M4 monitor." : MonitorIssue;

        private void DrawRanchPressureReview(bool active)
        {
            bool ready = _session.CanFilePressure;
            string rationale = ready ? "The hand cooled again. Record what both pressure readings show." :
                "The hand cooled again. Compare both pressures to check circulation.";
            Rect row = InteractiveWard ? CareNavigationBounds : new Rect(426,653,366,38);
            if (!InteractiveWard)
            {
                Frame(new Rect(420,609,378,88));
                ReadableLabel(new Rect(427,614,364,37),Texts.T(rationale),_monitorCaption);
            }
            else if (row.Contains(_pointer)) _hoverReason = rationale;
            float width = (row.width-6)/2;
            bool steady = Control(new Rect(row.x,row.y,width,row.height),Texts.T("BP holding"),active && ready,
                ready ? null : rationale,tone:ControlTone.Assessment);
            bool low = Control(new Rect(row.x+width+6,row.y,width,row.height),Texts.T("Flag low BP"),active && ready,
                ready ? null : rationale,tone:ControlTone.Assessment);
            if (!(steady || low)) return;
            _session.FilePressure(low);
            ShowProcedureResult();
        }

        private void DrawLocalFindings(bool active)
        {
            if (_session.DialysisArrest && _selectedPart == BodyPart.LeftForearm && !_session.DialysisCardChecked)
            {
                DrawSiteFinding(WardSiteField(new Rect(425,293,368,52)),Texts.T("The filtration card is clipped to their sleeve."),_small);
                if (Control(WardSiteField(new Rect(425,354,368,40)),Texts.T("Read filtration card"),active,
                    tone:ControlTone.Assessment))
                {
                    _session.ReadDialysisCard();
                    ShowProcedureResult();
                }
                DrawCriticalProcedure(active);
                return;
            }
            if (_session.StoryLimb && _selectedPart == _session.StorySite)
            {
                DrawSiteFinding(WardSiteField(new Rect(425,292,368,68)),Texts.T(_session.StoryFinding) + (_session.StoryVascular && _session.StoryExamined ? "\n"+StoryObservationCaption() : ""),_small);
                if (_session.StoryExamined && _session.DressingsRemaining > 0)
                    DrawBleedingCare(WardSiteField(new Rect(425,360,368,35)),active);
                else if (_session.WoundExposedOrCovered(_selectedPart)) DrawBleedingCare(WardSiteField(new Rect(425,360,368,35)),active,dressingVisible:false);
                return;
            }
            if (_session.IsCriticalReferral)
            {
                DrawRoomWorkupSurface();
                DrawCriticalSite(active);
                return;
            }
            if (_session.IsMedicalReferral)
            {
                string finding = CompressorChestExamNote is string chestAccess ? Texts.T(chestAccess) :
                    _selectedPart == BodyPart.Chest && _session.TamponadeScanReport is string tamponade ? Texts.T(tamponade) :
                    _session.BodyExamAt >= 0 ? ExamFindingText(_session.LastBodyFinding(_selectedPart)) : "";
                if (_session.IsComplaintVisit && _selectedPart == _session.ComplaintSite)
                {
                    string history = _session.ComplaintHistoryFinding;
                    if (history.Length > 0)
                        DrawSiteFinding(WardSiteField(new Rect(425,292,368,74)),Texts.T(history),_small);
                    if (finding.Length > 0)
                        DrawSiteFinding(WardSiteField(new Rect(425,history.Length > 0 ? 370 : 292,368,89)),Texts.T(finding),_small);
                    if (_selectedPart == BodyPart.Chest && _session.PrintSamples != null)
                        DrawReadTwelveLeads(WardSiteField(new Rect(425,460,368,34)),active);
                    return;
                }
                if (!DrawBurnFinding(finding,active))
                {
                    bool hasPaper = _selectedPart == BodyPart.Chest && _session.PrintSamples != null;
                    DrawSiteFinding(WardSiteField(new Rect(425,292,368,hasPaper ? 72 : 95)),finding.Length==0 ? Texts.T("Use Body exam to check all sites.") : finding,_label);
                    if (hasPaper) DrawReadTwelveLeads(WardSiteField(new Rect(425,368,368,36)),active);
                }
                if (DrawCoronarySiteProcedure(WardSiteField(new Rect(425,411,368,42)),active)) return;
                if (_session.CardiacMarkerRecorded && (_selectedPart == BodyPart.LeftForearm || _selectedPart == BodyPart.RightForearm))
                    DrawSiteFinding(WardSiteField(new Rect(425,411,368,56)),Texts.T(_session.SampleFinding),_small);
                if ((_selectedPart == BodyPart.LeftHand || _selectedPart == BodyPart.RightHand) &&
                    DoctorRack.NeedsSampler(ClinicSession.MedicalCaseForSeed(_patientSeed)))
                {
                    string missing = GlucoseAvailable("glucose") ? null : NeedGlucoseSampler;
                    if (missing != null || _session.GlucoseReferred)
                        DrawGlucoseDetails(WardSiteField(new Rect(425,411,368,42)),active,missing);
                }
                return;
            }
            PartInjury injury=_session.VisibleInjury(_selectedPart);
            bool bleeding=(injury & PartInjury.Bleeding)!=0, fracture=(injury & PartInjury.Fracture)!=0;
            bool dressed=(injury & PartInjury.Dressed)!=0, splinted=(injury & PartInjury.Splinted)!=0;
            bool dislocated=(injury & PartInjury.Dislocation)!=0;
            string wounds=bleeding ? Texts.T(dressed ? "Bleeding controlled" : "Bleeding") : "";
            if (fracture) wounds+=(bleeding ? " · " : "")+Texts.T(splinted ? "Splint in place" : "Fracture");
            if (dislocated) wounds+=(wounds.Length>0 ? " · " : "")+Texts.T((injury & PartInjury.Reduced)!=0 ? "Joint back in place" : "Shoulder dislocation");
            string local = CompressorChestExamNote ?? _session.GrateFinding(_selectedPart);
            var findingBounds = new Rect(425,292,368,local.Length > 0 ? 66 : 54);
            if (local.Length > 0) DrawSiteFinding(WardSiteField(findingBounds),Texts.T(local),_small);
            else DrawSiteFinding(WardSiteField(findingBounds),wounds.Length==0 ?
                (_session.BodyExamAt < 0 ? Texts.T("Use Body exam to check all sites.") : ExamFindingText(_session.LastBodyFinding(_selectedPart))) : wounds,_label);
            var treatment = WardSiteField(new Rect(findingBounds.x,findingBounds.yMax+10,findingBounds.width,35));
            if (_session.WoundExposedOrCovered(_selectedPart))
            {
                DrawBleedingCare(treatment,active,dressingVisible:bleeding && !dressed);
                treatment.y = treatment.yMax+6;
            }
            DrawLooseDebrisAction(treatment,active);
            if (fracture && !splinted) LocalTreatment(treatment,Texts.T("Apply splint"),PartTreatment.Splint,active);
            if (dislocated && (injury & PartInjury.Reduced)==0) LocalTreatment(treatment,Texts.T("Reduce joint"),PartTreatment.Reduce,active);
            if (_selectedPart == BodyPart.Chest && _session.PrintSamples != null)
                DrawReadTwelveLeads(WardSiteField(new Rect(425,368,368,36)),active);
            if (_session.StoryLimb && _selectedPart == BodyPart.Chest && ShowsChestTwelveLead)
                DrawChestTwelveLead(WardSiteField(new Rect(425,411,368,42)),active);
        }

        private bool DrawBurnFinding(string finding,bool active, bool critical = false)
        {
            if (!_session.BurnReferral || _selectedPart != BodyPart.RightForearm) return false;
            if (!_session.BurnExamined)
            {
                DrawSiteFinding(WardSiteField(new Rect(425,293,368,50)),Texts.T("Lift the right sleeve to check the skin."),_small);
                return true;
            }
            // Keep two lines for the lab result on the burn arm. The next intervention
            // starts at y=411, including when the dressing choices split into two.
            bool expanded=critical && InteractiveWard;
            DrawSiteFinding(WardSiteField(new Rect(425,292,368,expanded ? 68 : critical ? 46 : 60)),Texts.T(finding),_small);
            var row = WardSiteField(new Rect(425,expanded ? 366 : critical ? 339 : 356,368,critical ? 26 : 36));
            if (_session.BurnDressed) DrawSiteFinding(row,Texts.T("Clean dressing in place."),_small);
            else DrawDressingChoices(row,Texts.T(_session.SourceCoverCaption),_session.SourceDressingTreatment,active);
            if (!critical && _session.BurnDressed && _session.BurnMedicinePending && !HasStock("broadguard") &&
                Control(WardSiteField(new Rect(425,410,368,42)),Texts.T("Refer burn to Medbay"),active && !_session.View.HandsBusy,
                    tone:ControlTone.Handover) &&
                _session.ReferBurnWithoutPack(HasStock)) ShowProcedureResult();
            return true;
        }

        private void LocalTreatment(Rect rect,string caption,PartTreatment treatment,bool enabled)
        {
            string issue = _session.PartTreatmentIssue(_selectedPart,treatment);
            if (enabled && issue != null && rect.Contains(_pointer)) _hoverReason = issue;
            if (ProcedureControl(rect,caption,enabled && issue == null) &&
                _session.TryTreatPart(_selectedPart,treatment,treatment == PartTreatment.Graft ? (Func<BodyPart,bool>)SpendGraft : null))
            {
                if (treatment == PartTreatment.HoldPressure && _replaying && !Application.isFocused)
                    _pendingPlaytestPressure = _session.ActiveProcedure;
                _feedbackUntil=0;
                RefreshText();
            }
        }

        private void DrawAnatomyFigure()
        {
            if (!AnatomyVisible || Event.current.type!=EventType.Repaint) return;
            BodyPart focus = ExamFocus(_session,BodyPart.None);
            LimbLoss loss = _session.VisibleLimbLoss;
            _anatomy.Draw(ChartRect,_selectedPart,_session.View.Stage==ClinicStage.AwaitingAdmission ? null : _injuriesOnChart,focus,loss);
            if (!RoomBedside && !_chestPadsOpen) DrawAttachedChartPads();
            DrawWorkOrderGarmentMarker(ChartRect);
            DrawCoreIndicator(ChartRect,loss);
            DrawExamMarkers(ChartRect,_session);
            if (_session.CheckedLimb!=BodyPart.None)
            {
                Vector2 spot=AnatomyMap.Center(ChartRect,_session.CheckedLimb,loss);
                float x=spot.x<ChartRect.x+ChartRect.width/2 ? spot.x+12 : spot.x-26;
                Fill(new Rect(x-2,spot.y-15,18,17),Background);
                for (int i=0;i<4;i++) Fill(new Rect(x+i*2,spot.y-9+i,3,3),EcgInk);
                for (int i=0;i<5;i++) Fill(new Rect(x+6+i,spot.y-6-i*2,3,3),EcgInk);
            }
            // Mark Silva's next target on the fallback body chart.
            BodyPart guided=IsLesson ? SuggestedPart() : BodyPart.None;
            if (guided!=BodyPart.None && guided!=_selectedPart)
            {
                Vector2 spot=AnatomyMap.Center(ChartRect,guided,loss);
                for (int dx=-1;dx<=1;dx+=2)
                for (int dy=-1;dy<=1;dy+=2)
                {
                    float x=spot.x+dx*22, y=spot.y+dy*16;
                    Fill(new Rect(x-(dx>0 ? 6:0),y,7,2),BedsideHighlightInk);
                    Fill(new Rect(x,y-(dy>0 ? 6:0),2,7),BedsideHighlightInk);
                }
            }
        }

        private void DrawVisitControls(bool bedsideActive)
        {
            if (!InteractiveWard) Frame(new Rect(808,365,461,HasSilvaVisit ? 96 : 143));
            bool canAct = !Paused && !_confirmReset && LiveCare && ControlsAvailable;
            if (Workflow)
            {
                DrawWorkExit(bedsideActive && canAct);
                return;
            }
            if (_silvaVisit == SilvaEncounter.Farewell)
            {
                DrawSilvaCrewControl(InteractiveWard ? WardFinishAction : new Rect(817,367,441,39),canAct);
                return;
            }
            bool charting = !InteractiveWard && _session.NeedsWorkingDiagnosis && (LiveCare || _session.WorkingDiagnosis != null);
            Rect transfer = InteractiveWard ? WardFinishAction :
                charting ? new Rect(1037,411,221,43) : new Rect(817,411,441,43);
            bool finishExposed = InteractiveWard || !_defibOpen || !_session.View.ManualDefibrillator;
            if (charting) DrawDiagnosisEntry(new Rect(817,411,213,43),canAct && finishExposed);
            if (!LiveCare) _diagnosisOpen = false;
            if (_session.ChaseDispatch) DrawChaseReferral(bedsideActive);
            else if (LiveCare && !_diagnosisOpen && !_wardChartOpen &&
                (_session.ComplicationCrewAvailable || !DrawDischargePrescription(canAct))) DrawMedbayCall(canAct);
            DrawVisitFinish(transfer,finishExposed && canAct && !_diagnosisOpen);
        }

        private void DrawCoveredWardVisit(bool active,bool showSupport = true)
        {
            if (!InteractiveWard || !LiveCare) return;
            if (Workflow)
            {
                DrawWorkExit(active);
                return;
            }
            var support = new Rect(825,649,180,43);
            var arrival = new Rect(1011,649,249,43);
            if (_silvaVisit == SilvaEncounter.Farewell)
            {
                DrawSilvaCrewControl(WardFinishAction,active);
                if (_session.SilvaCrewReady) DrawCrewArrival(arrival,0);
            }
            else
            {
                if (showSupport)
                {
                    if (_session.ChaseDispatch) DrawChaseObservation(arrival);
                    else if (!_diagnosisOpen) DrawMedbayCall(active,support,arrival);
                }
                DrawVisitFinish(WardFinishAction,active && !_diagnosisOpen);
            }
            if (LiveCare) return;
            CloseHandbook(false);
            CloseWardChart();
            if (_stripFromPatientFile) CloseCareReview();
            _criticalOpen = false;
        }

        private void DrawVisitFinish(Rect transfer,bool active)
        {
            var exit=_session.ExitDecision;
            if (exit.staffed)
            {
                bool enabled = active && GUI.enabled && !_session.View.HandsBusy;
                string caption = Texts.T(_session.EcmoChestTakeoverReady ? ClinicSession.EcmoCrewCaption :
                    _session.PneumothoraxTakeoverReady ? ClinicSession.PneumothoraxTakeoverCaption : "Ask crew to take over");
                if (HandoverControl(transfer,caption,enabled) && _session.TryStaffedTakeover())
                {
                    SettleCompletedVisit();
                    RefreshText();
                }
                return;
            }
            // The left footer is otherwise disabled while this complication blocks transfer.
            if (!Workflow && LiveCare && _session.BleedAlert && _session.View.HandoverReason==_session.BleedCue)
            {
                if (_session.CanSecureBleed)
                {
                    bool loose=_session.BleedKind==ReturnBleed.Loose;
                    if (Control(transfer,Texts.T(loose ? "Secure dressing edge" : "Use station clotting pack"),
                        active && (!loose || _selectedPart==BodyPart.RightForearm),tone:ControlTone.Treatment)
                        && _session.SecureBleed(_selectedPart)) { ShowProcedureResult(); RefreshText(); }
                    return;
                }
                if (_session.BleedLab || _session.BleedScan)
                {
                    var action=_session.BleedLab ? CriticalAction.SampleChemistry : CriticalAction.Scan;
                    if (CriticalEquipmentIssue(action)==null)
                    {
                        bool scan=_session.BleedScan;
                        if (Control(transfer,Texts.T(scan ? "Scan abdomen" : "Test clotting"),active &&
                            (!scan || _selectedPart==BodyPart.Abdomen),tone:ControlTone.Assessment))
                            RunCritical(action);
                        return;
                    }
                }
            }
            GUIContent finish = IsLesson ? _manikinHandover :
                Workflow && ShuttleBooked ? new GUIContent(Texts.T("Hand over to shuttle")) :
                _session.PumpFailureVisit && _session.EcmoRunning && _session.TransferBooked ? new GUIContent(Texts.T(ClinicSession.EcmoCrewCaption)) :
                _session.IsComplaintVisit && !_session.ComplaintDispositionKnown && !_session.TransferBooked ? new GUIContent(Texts.T("Finish visit")) :
                _session.DischargeInShop ? new GUIContent(Texts.T("Discharge patient")) : _handover;
            BodyAction(transfer,finish,active && exit.ready,ClinicalAction.Handover);
            if (!Workflow) DrawDispositionStatus();
            if (!InteractiveWard && !IsLesson && LiveCare && !_session.View.CanHandover && transfer.Contains(_pointer))
                _hoverReason = _session.HandoverDisplayReason;
        }

        private void DrawDiagnosisEntry(Rect chart,bool active)
        {
            if (!_session.NeedsWorkingDiagnosis) return;
            string caption = Texts.T("Select diagnosis");
            string selected = Texts.T(_session.WorkingDiagnosis);
            bool clicked = selected == null || !active || !GUI.enabled
                ? Control(chart,caption,active)
                : Pressed(chart,caption,_diagnosisButton);
            if (selected != null && active && GUI.enabled)
            {
                var summary = new Rect(chart.x+5,chart.y+21,chart.width-10,18);
                bool fit = Texts.Japanese || Texts.Korean;
                ReadableLabel(summary,fit ? selected : FitDiagnosisSummary(selected,summary.width),
                    _diagnosisSummary,fit:fit);
            }
            if (clicked) _diagnosisOpen = true;
        }

        private string _fullDiagnosisSummary;
        private string _fittedDiagnosisSummary;

        private string FitDiagnosisSummary(string diagnosis, float width)
        {
            if (_fullDiagnosisSummary == diagnosis) return _fittedDiagnosisSummary;
            var label = new GUIContent(diagnosis);
            for (int length = diagnosis.Length - 1; MeasureTextWidth(_diagnosisSummary,label) > width && length > 0; length--)
                label.text = diagnosis.Substring(0,length).TrimEnd()+"…";
            if (label.text != diagnosis && !_chinese)
            {
                int cut = label.text.Length - 1;
                int wordBreak = label.text.LastIndexOf(' ');
                if (wordBreak > 0 && Char.IsLetterOrDigit(diagnosis[cut]) && Char.IsLetterOrDigit(diagnosis[cut-1]))
                    label.text = label.text.Substring(0,wordBreak).TrimEnd(',', ':', ';')+"…";
            }
            _fullDiagnosisSummary = diagnosis;
            return _fittedDiagnosisSummary = label.text;
        }

        private ClinicSession _crewReview;
        private double _crewReviewUntil;
        private void DrawMedbayCall(bool active,Rect? action = null,Rect? arrival = null)
        {
            if (!CanOfferTransport(out bool canCall)) return;
            var exit=_session.ExitDecision;
            bool booked=exit.booked;
            // Keep both options available once the crew arrives.
            if (booked && _session.BleedCanTransfer && _session.CanSecureBleed)
            {
                if (ProcedureControl(action ?? VisitSupportAction,Texts.T("Use station clotting pack"),active && GUI.enabled,
                    tone:ControlTone.Treatment) && _session.SecureBleed(_selectedPart)) { ShowProcedureResult(); RefreshText(); }
                DrawCrewArrival(arrival ?? VisitStatus,0);
                return;
            }
            if (ProcedureControl(action ?? VisitSupportAction,Texts.T(canCall ? "Call Medbay" : "Crew called"),active && (canCall || booked) && GUI.enabled,
                tone:ControlTone.Handover))
            {
                if (!canCall)
                {
                    _crewReview=_session;
                    _crewReviewUntil=_session.View.Time+3;
                    return;
                }
                RequestTransport();
            }
            if (booked) DrawCrewArrival(arrival ?? VisitStatus,exit.eta);
        }

        private bool CanOfferTransport(out bool canCall)
        {
            canCall=false;
            bool critical = _session.IsCriticalReferral;
            bool complication = _session.ComplicationCrewAvailable;
            if (!complication && (!critical && !_session.IsMedicalReferral || _session.SortingDischarge)) return false;

            var exit=_session.ExitDecision;
            bool booked=exit.booked;
            // A shop-discharge patient can still go to Medbay while the indicated pack is not given.
            // An out-of-stock burn keeps its own referral control at the forearm instead.
            bool offersTransfer = _session.BleedAlert && _session.BleedKind!=ReturnBleed.Loose ? true :
                _session.IsComplaintVisit ? _session.ComplaintCanBookTransport :
                _session.BuildingCanReferWithoutTrace || !_session.DischargeInShop ||
                _session.UndosedPrimaryPackDue && !(_session.BurnMedicinePending && !HasStock("broadguard"));
            canCall = complication ? !booked : _session.OneRideVisit ? _session.CurrentRide != RideRoute.StaffedWard :
                _session.CanRequestCoronaryWard || (offersTransfer && !booked);
            return canCall || booked;
        }

        private void RequestTransport()
        {
            if (_session.ComplicationCrewAvailable)
            {
                if (_session.TryBookComplicationCrew()) ShowProcedureResult();
            }
            else if (_session.IsCriticalReferral) RunCritical(CriticalAction.BookCrew);
            else if (_session.TryBookTransport()) ShowProcedureResult();
        }

        private void DrawCrewArrival(Rect bounds,int seconds)
        {
            DrawSingleLineStatusPlate(bounds,seconds > 0 ? Format("Crew ETA · {0}s",seconds) : Texts.T("Crew at the door"));
        }

        private void DrawWorkingDiagnosis()
        {
            var choices = _session.WorkingDiagnoses;
            bool ward = InteractiveWard;
            bool chart = ward && _wardChartOpen;
            float left = chart ? WardChartLeft : ward ? 426 : 360;
            float bottom = chart ? (Workflow ? 590 : 559) : ward ? 606 : 575;
            float width = chart ? WardChartWidth : ward ? 422 : 439;
            float row = chart && Workflow && choices.Count>=8 ? 34 : 36;
            float top = bottom - 42 - row * choices.Count;
            var paper = new Rect(left,top,width,bottom-top);
            if (ward)
            {
                bool context = chart && Workflow;
                if (context) DrawDiagnosisContext(top-4);
                DrawReportPaper(paper);
                ReportLabel(new Rect(left+10,top+4,width-120,31),Texts.T("Working diagnosis"),_reportTitle);
                var back=context ? WardChartClose : new Rect(left+width-104,top+4,94,28);
                if (ReportButton(back,Texts.T("Back"),true)) _diagnosisOpen = false;
            }
            else
            {
                Frame(paper);
                ReadableLabel(new Rect(left+10,top+4,330,31),Texts.T("Working diagnosis"),_label);
                if (Button(new Rect(left+width-45,top+4,36,31),_close,true)) _diagnosisOpen = false;
            }
            for (int i=0; i<choices.Count; i++)
            {
                string choice = choices[i];
                var bounds = new Rect(left+10,top+37+i*row,width-20,row-4);
                bool selectable = choice != _session.WorkingDiagnosis;
                if ((ward ? ReportButton(bounds,Texts.T(choice),selectable) : Control(bounds,Texts.T(choice),selectable)) &&
                    _session.SelectWorkingDiagnosis(choice))
                {
                    _diagnosisOpen = false;
                    bool returnToReport = chart && _session.SecondWorkOrderVisit && _session.WorkOrderReport == 0;
                    if (ward && !returnToReport) CloseWardChart();
                    RefreshText();
                }
            }
        }

        private bool ShowsTreatmentRecord => HasDayOneVisit && _session.View.SettlementReady;

        private void DrawChartAndPower(bool active,bool panelOpen)
        {
            ClinicView v = _session.View;
            string finding = v.PulseFinding == "Not assessed" ? "" : _pulseFinding;
            if (!String.IsNullOrEmpty(_aedAdvice)) finding = finding.Length == 0 ? _aedAdvice : finding+"\n"+_aedAdvice;
            if (HasSilvaVisit && !InteractiveWard)
            {
                ReadableLabel(new Rect(22,470,365,26),_patientCaption,_small);
                if (finding.Length>0) ReadableLabel(new Rect(22,497,365,50),finding,_small);
                DrawPowerSummary(548,_monitorId,_monitorPower,_monitorCapacity);
                DrawPowerSummary(576,_defibId,_defibPower,_defibCapacity);
                if (_fitted[7]) DrawPowerSummary(604,DoctorKit.Station,_stationPower,_stationCapacity);
            }
            else
            {
                if (!InteractiveWard)
                {
                    DrawPowerSummary(548,_monitorId,_monitorPower,_monitorCapacity);
                    DrawPowerSummary(574,_defibId,_defibPower,_defibCapacity);
                    if (LiveCare) DrawHubPower(new Rect(22,605,365,30));
                }
                if (LiveCare)
                {
                    string note = finding.Length>0 ? finding : _attendant;
                    if (InteractiveWard && _session.RideRepeatTracingDue) note = Texts.T(ClinicSession.RideRepeatTracingCue);
                    else if (InteractiveWard && _session.FindingAfterDose != null) note = Texts.T(_session.FindingAfterDose);
                    else if (InteractiveWard && finding.Length == 0 && NeedsTransportAirNavigation) note = "";
                    if (!InteractiveWard)
                        note = ShowsHandoverReason && !v.CanHandover && v.Time < _feedbackUntil ? _feedback :
                            finding.Length>0 ? finding : TransportAirCue() ?? note;
                    bool clearDesk = _accessoryFace != AccessoryFace.Dressing && !_wardChartOpen;
                    bool showDoseCost = Workflow && _session.LastDoseAt>=0 && v.Time-_session.LastDoseAt<8 &&
                        _session.FindingAfterDose!=null && _expense!=null && !_observedCritical;
                    if (Workflow && clearDesk && !panelOpen) DrawWorkProgress(active, ref note, ref showDoseCost);
                    if (clearDesk && !string.IsNullOrEmpty(note))
                    {
                        if (!InteractiveWard) ReadableLabel(new Rect(425,548,366,48),note,_small);
                        else if (!panelOpen)
                        {
                            var area=WardFindingStatusBounds;
                            if (showDoseCost)
                            {
                                var charge=new Rect(area.x+9,area.y+37,area.width-17,22);
                                Frame(area);
                                ReadableLabel(new Rect(charge.x,area.y+2,charge.width,35),note,_small,fit:true);
                                ReadableLabel(charge,VisitCostLine(),_monitorCaption,fit:true);
                            }
                            else DrawStatusPlate(area,note);
                        }
                    }
                    if (_session.RanchPressureReview) DrawRanchPressureReview(active && !_defibOpen);
                    bool guided = active && !_defibOpen && !_compressorOpen;
                    if (_session.SealantReferral) DrawSealantCareShortcut(guided);
                    else if (_session.SecondWorkOrderVisit) DrawWorkOrderShortcut(guided);
                    else if (_session.RevolutionCompanionVisit) DrawRevolutionCompanionShortcut(guided);
                    else if (_session.VisibleLimbLoss != LimbLoss.None) DrawLimbLossShortcut(guided);
                    else if (_session.FingerReplantVisit) DrawFingerCareShortcut(guided);
                    else DrawAbdominalCareShortcut(guided);
                    DrawStrokeCareShortcut(guided);
                }
                if (!LiveCare && _stripTime < 0 && _latestObservation == null)
                {
                    if (WardUpright && v.Stage==ClinicStage.AwaitingAdmission)
                        DrawStatusPlate(new Rect(20,214,Mathf.Min(390,WardCareWidth),46),_patientCaption);
                    else if (!WardUpright) ReadableLabel(new Rect(823,559,431,36),_patientCaption,_label);
                }
            }
            if (ShowsTreatmentRecord) DrawTreatmentReceipt(v);
            if (_silvaVisit==SilvaEncounter.Farewell) DrawFarewellChoices(active);
        }

        private bool NeedsTransportAirNavigation =>
            LiveCare && _session.View.AttendantStatus == ClinicSession.TransportAirEmpty &&
            (_session.StockRoomExposure || !_shopContext && _patientSeed == PumpRoomCollapsePracticeSeed &&
                !(_defibOpen && _session.View.ManualDefibrillator));

        private string TransportAirCue(bool instruments = false,bool thought = false)
        {
            if (!NeedsTransportAirNavigation) return null;
            if (thought)
                return Texts.T(!_fitted[3] ? "The transport air is empty. I'll fit a bag and mask to the bedside rack." :
                    instruments ? "I'll close Instruments, select Head, then use Support airway." :
                    "The transport air is empty. I'll select Head, then use Support airway.");
            if (!_fitted[3]) return Texts.T("Transport air empty. Fit a bag and mask to the bedside rack.");
            return Texts.T(instruments ? "Close instruments. Select Head, then Support airway." :
                "Transport air empty. Select Head, then Support airway.");
        }

    }
}
