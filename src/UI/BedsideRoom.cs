using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private static readonly Rect RoomImage = new Rect(14,55,787,370);
        private static readonly Rect RoomPatientArea = new Rect(266,94,374,205);
        private static readonly Rect RoomCrop = new Rect(17f/320f,4f/160f,248f/320f,114f/160f);
        private static readonly Rect WardViewport = new Rect(0,0,1280,740);
        private static readonly Rect WardHeader = new Rect(12,9,789,43);
        private static readonly Rect WardSpokenLine = new Rect(421,643,848,53);
        private static readonly Rect WardPatientArea = new Rect(371,243,508,319);
        private static readonly Rect UprightPatientArea = new Rect(503,166,248,399);
        private static readonly Rect WardSceneCrop = new Rect(0,0,1,1);
        private static readonly Rect RoomBodyMap = new Rect(25,113,218,205);
        private static readonly Rect RoomSiteHeading = new Rect(252,288,165,34);
        private static readonly Rect RoomPadAction = new Rect(252,326,166,37);
        private static readonly Rect RoomCompressionCue = new Rect(27,421,370,52);
        private static readonly Rect WardCompressionCue = new Rect(20,105,370,52);
        private static readonly Rect WardFinishAction = new Rect(231,699,226,38);
        private static readonly Rect WardFinishReason = new Rect(425,649,390,46);
        private static readonly Rect MedicinesKey = new Rect(231,699,111,38);
        private static readonly Rect InstrumentsKey = new Rect(349,699,110,38);
        private readonly Rect[] _roomSites = new Rect[ChartOrder.Length];
        private readonly WardSiteCue[] _roomCues = new WardSiteCue[ChartOrder.Length];
        private readonly GUIContent _roomFindingCaption = new GUIContent();
        private GUIStyle _roomRailKey;
        private GUIStyle _roomDeviceKey;
        private bool _wardKitOpen;
        private enum WardSiteCue { Neutral, Care, Urgent, Selected }
        private static readonly Color WorkSelectionInk = new Color(.57f,.92f,.86f,1f);
        private static readonly Color WardSiteNeutralInk = new Color(.83f,.85f,.76f,.39f);
        private static readonly Color WardSiteKeyline = new Color(.095f,.12f,.11f,.65f);

        private bool RoomBedside => InteractiveWard || _scene.Image != null;
        private bool InteractiveWard => WardArtworkAvailable;
        private bool WardUpright => InteractiveWard && _scene.Upright;
        private bool AnatomyVisible => !InteractiveWard;
        private Rect PatientViewport => InteractiveWard ? WardViewport : RoomImage;
        private Rect PatientProjection => InteractiveWard ? WardSceneCrop : RoomCrop;

        private void DrawWardHeader()
        {
            if (!DrawWardPlate(WardHeader)) Fill(WardHeader,Background);
        }

        internal System.Func<bool> ShopLightsOut;
        private readonly Texture2D[] _interiors = new Texture2D[8];
        private float _nextLightPoll;
        private bool _emergencyLights;
        private int _interiorGrade;
        private void DrawBackupPool(Rect r)
        {
            if (!_emergencyLights || _scene.RenderedInterior==null || Event.current.type!=EventType.Repaint) return;
            CpImage(11,new Rect(r.x-38,r.y-32,r.width+76,r.height+64));
        }
        private void SelectWardInterior()
        {
            if (!_scene.UseUpright) { _scene.WardInterior=null; return; }
            if (!_shopContext) { _emergencyLights=false; _nextLightPoll=0; _interiorGrade=_license; }
            else if (Time.unscaledTime>=_nextLightPoll)
            {
                _interiorGrade=DoctorRack.Tier;
                _emergencyLights=ShopLightsOut?.Invoke()==true;
                _nextLightPoll=Time.unscaledTime+.5f;
            }
            int grade=System.Math.Max(1,System.Math.Min(4,_interiorGrade));
            int index=grade-1;
            _scene.WardInterior=(_emergencyLights ? _interiors[index+4] : null) ?? _interiors[index];
        }

        // The interior extends 160 px to either side and 40 px above/below the 640x320 stage.
        // Keep its central pixels locked to the patient and the same 320x160 device grid at any aspect.
        private static Rect InteriorUv(Rect bounds)
        {
            float w=WardViewport.width*1.5f, h=WardViewport.height*1.25f;
            return new Rect(.5f+(bounds.x-WardViewport.width*.5f)/w,
                .5f+(WardViewport.height*.5f-bounds.yMax)/h,bounds.width/w,bounds.height/h);
        }

        private void DrawWardCanvas(float scale,float left,float top)
        {
            if (Event.current.type != EventType.Repaint) return;
            Rect window = new Rect(-left/scale,-top/scale,Screen.width/scale,Screen.height/scale);
            Texture2D backdrop = _scene.RoomBackdrop;
            Texture2D interior = _scene.RenderedInterior;
            if (interior != null)
            {
                GUI.DrawTextureWithTexCoords(window,interior,InteriorUv(window));
            }
            else if (backdrop != null)
            {
                // Cover the window with real room pixels, cropping equally at opposite edges.
                float cover = Mathf.Max(window.width/backdrop.width,window.height/backdrop.height);
                float u = window.width/(backdrop.width*cover), v = window.height/(backdrop.height*cover);
                GUI.DrawTextureWithTexCoords(window,backdrop,new Rect((1-u)*.5f,(1-v)*.5f,u,v));
            }
            else Fill(window,new Color(.32f,.38f,.34f,1));
            if (_scene.Image != null) GUI.DrawTextureWithTexCoords(WardViewport,_scene.Image,WardSceneCrop);
        }

        private void DrawRoomImage()
        {
            if (_scene.Image != null)
                GUI.DrawTextureWithTexCoords(RoomImage,_scene.Image,RoomCrop);
            if (AnatomyVisible)
            {
                Rect map = ChartRect;
                Fill(new Rect(map.x-5,map.y-4,map.width+10,map.height+11),Background);
                Fill(new Rect(map.x-5,map.y-4,map.width+10,2),Edge);
            }
        }

        private void DrawWardChartObject(bool enabled)
        {
            if (WardChartObject(enabled)) OpenWardChart();
        }

        private void OpenWardChart()
        {
            _wardChartOpen = true;
            _wardChartPage = Workflow ? ChartDestination() : WardChartPage.History;
            _wardCarePage=_bodyExamReportStart=0;
            _showEarlierBodyExam=false;
            ResetWardNotePages();
            _wardHint.text = "";
            CloseAccessoryFace();
            if (!Workflow) _selectedPart = BodyPart.None;
        }

        private bool HistoryControl(Rect legacy,string caption,bool active,string issue = null,Rect? paperTarget = null,bool actionReady = false)
        {
            if (!InteractiveWard) return Control(legacy,caption,active,issue);
            Rect target = CompactWardControl(paperTarget ?? WardHistoryAction,caption);
            if (issue != null) DrawWardChartIssue(target,issue);
            return ReportButton(target,caption,active && issue == null,actionReady:actionReady);
        }

        private void DrawSiteFinding(Rect text,string finding,GUIStyle style)
        {
            if (RoomBedside && Event.current.type == EventType.Repaint && !string.IsNullOrWhiteSpace(finding))
            {
                _roomFindingCaption.text = finding;
                if (InteractiveWard && MeasureTextHeight(style,_roomFindingCaption,text.width-2)+4 > text.height)
                    style = MeasureTextHeight(_monitorCaption,_roomFindingCaption,text.width-2)+4 <= text.height ?
                        _monitorCaption : _monitorNote;
                float width = Mathf.Min(text.width,(float)System.Math.Ceiling(MeasureTextWidth(style,_roomFindingCaption)));
                float height = Mathf.Min(text.height,(float)System.Math.Ceiling(MeasureTextHeight(style,_roomFindingCaption,text.width)));
                var plate = new Rect(text.x-8,text.y-3,Mathf.Max(22,width+16),Mathf.Max(22,height+8));
                if (!DrawWardPlate(plate)) Fill(new Rect(text.x-5,text.y-3,width+10,height+8),Background);
            }
            ReadableLabel(text,finding,style);
        }

        private void DrawRoomWorkupSurface()
        {
            // Multi-row workups use the room's full text width, with the bed remaining clear above.
            if (RoomBedside && !InteractiveWard) Fill(new Rect(420,288,381,RoomImage.yMax-288),Background);
        }

        // Body selection and hands-on gestures use the patient. The selected site's
        // controls share the upper-left work area in both ward camera layouts.
        private float WardCareWidth => WardUpright ? 478 : 342;
        private Rect CareNavigationBounds => InteractiveWard ?
            new Rect(20,602,WardUpright ? 193 : 155,42) : new Rect(425,608,368,39);

        private Rect WardSiteField(Rect legacy)
        {
            if (!InteractiveWard) return legacy;
            float horizontal = WardUpright ? 1f : 342f/368f;
            return new Rect(20+(legacy.x-425)*horizontal,137+(legacy.y-292)*.61f,
                legacy.width*horizontal,Mathf.Max(24,legacy.height*.61f));
        }

        private Rect WardAccessoryField(Rect legacy)
        {
            if (!InteractiveWard) return legacy;
            float horizontal = WardUpright ? 1f : 342f/376f;
            return new Rect(20+(legacy.x-421)*horizontal,legacy.y-151,legacy.width*horizontal,legacy.height);
        }

        private void DrawRoomBodyTargets(bool active)
        {
            if (!RoomBedside || !LiveCare || _chestPadsOpen || _bodyExamListOpen ||
                (InteractiveWard && _session.PowerNeedsIsolation)) return;
            var previous=_selectedPart;
            if (DrawRoomBodyTargets(_session,ref _selectedPart,active)) SelectWorkSite(previous);
        }

        private bool TryProjectPatientSite(BodyPart site,out Vector2 point) =>
            _scene.TryProjectBodyPart(site,PatientViewport,PatientProjection,_session.VisibleLimbLoss,out point);

        private bool DrawRoomBodyTargets(ClinicSession session,ref BodyPart selectedPart,bool active,
            BodyPart suggestedSite = BodyPart.None,BodyPart secondSuggestedSite = BodyPart.None)
        {
            if (WardUpright && _scene.TryGetWardContour(PatientViewport,PatientProjection,out var regions,out var bounds))
                return DrawWardContourTargets(session,ref selectedPart,active,regions,bounds,suggestedSite,secondSuggestedSite);
            bool selected = false;
            BodyPart focus = ExamFocus(session,BodyPart.None);
            bool usable = active && GUI.enabled;
            bool drawWardSites = InteractiveWard && usable && Event.current.type == EventType.Repaint;
            bool chestUrgent = drawWardSites && WardChestUrgent(session);
            if (drawWardSites && session == _session && IsLesson) suggestedSite = SuggestedPart();
            for (int i=0; i<ChartOrder.Length; i++)
            {
                BodyPart part = ChartOrder[i];
                _roomSites[i] = !session.SiteAbsent(part) &&
                    _scene.TryProjectBodyPart(part,PatientViewport,PatientProjection,session.VisibleLimbLoss,out var point)
                    ? RoomSiteBounds(part,point) : default;
            }
            for (int i=0; i<ChartOrder.Length; i++)
            {
                if (_roomSites[i].width == 0) continue;
                BodyPart part = ChartOrder[i];
                Rect target = RoomSiteHitBounds(i);
                bool hover = usable && target.Contains(_pointer);
                bool focused = part == focus || part == selectedPart || hover;
                if (drawWardSites)
                    DrawWardSiteMarker(part,target,_roomSites[i],VisibleWardCue(session,part,chestUrgent,
                        part == suggestedSite || part == secondSuggestedSite,focused),focused);
                else if (!InteractiveWard && (part == focus || part == selectedPart || hover || AnatomyVisible || session != _session))
                {
                    Color marker = focused ? BedsideHighlightInk : new Color(.81f,.80f,.72f,.6f);
                    DrawSiteMarker(_roomSites[i],marker,focused);
                }
                string name = PartName(part);
                Observe(target,"patient-site",name,usable);
                if (hover) _hoverReason = name;
                if (!usable) continue;
                bool clicked = _replaying ? ReplayPress(target,name) : GUI.Button(target,GUIContent.none,GUIStyle.none);
                if (clicked)
                {
                    TrackPress(part != selectedPart,"doctor-exam-cloth");
                    selectedPart = part;
                    selected = true;
                }
            }
            return selected;
        }

        private bool DrawWardContourTargets(ClinicSession session,ref BodyPart selectedPart,bool active,
            WardPatientRegions regions,Rect bounds,BodyPart suggested,BodyPart secondSuggested)
        {
            bool usable = active && GUI.enabled;
            bool repaint = usable && Event.current.type == EventType.Repaint;
            BodyPart focus = ExamFocus(session,BodyPart.None);
            BodyPart hit = usable ? regions.Hit(bounds,_pointer) : BodyPart.None;
            bool chestUrgent = repaint && WardChestUrgent(session);
            if (repaint && session == _session && IsLesson) suggested = SuggestedPart();
            for (int i=0;i<ChartOrder.Length;i++)
            {
                BodyPart part = ChartOrder[i];
                _roomSites[i] = default;
                if (session.SiteAbsent(part) ||
                    !_scene.TryProjectBodyPart(part,PatientViewport,PatientProjection,session.VisibleLimbLoss,out var center)) continue;
                if (part == BodyPart.Head) center = regions.HeadMarker(bounds,center);
                var point = new Rect(center.x-8,center.y-8,16,16);
                _roomSites[i] = point;
                Observe(point,"patient-site",PartName(part),usable);
                if (!repaint) continue;
                bool focused = part == selectedPart || part == focus || part == hit;
                WardSiteCue cue = VisibleWardCue(session,part,chestUrgent,part == suggested || part == secondSuggested,focused);
                _roomCues[i] = cue;
                int priority = cue == WardSiteCue.Urgent ? 4 : cue == WardSiteCue.Care ? 3 : focused ? 2 : 1;
                regions.Style(part,WardSiteInk(cue,focused),priority);
            }
            if (repaint)
            {
                regions.Draw(bounds);
                for (int i=0;i<ChartOrder.Length;i++)
                {
                    Rect point = _roomSites[i];
                    if (point.width == 0) continue;
                    BodyPart part = ChartOrder[i];
                    bool focused = part == selectedPart || part == focus || part == hit;
                    DrawWardCenter(point,_roomCues[i],focused);
                }
            }
            if (hit == BodyPart.None || session.SiteAbsent(hit)) return false;
            string label = PartName(hit);
            _hoverReason = label;
            if (!(_replaying ? ReplayPress(bounds,label) : GUI.Button(bounds,GUIContent.none,GUIStyle.none))) return false;
            TrackPress(hit != selectedPart,"doctor-exam-cloth");
            selectedPart = hit;
            return true;
        }


        private Rect RoomSiteBounds(BodyPart part,Vector2 point)
        {
            if (!InteractiveWard) return new Rect(point.x-13,point.y-12,26,24);
            var (width,height) = part switch
            {
                BodyPart.Head => (76,68),
                BodyPart.Chest or BodyPart.Abdomen => (78,54),
                BodyPart.LeftUpperArm or BodyPart.RightUpperArm or
                    BodyPart.LeftForearm or BodyPart.RightForearm => (54,34),
                BodyPart.LeftThigh or BodyPart.RightThigh or
                    BodyPart.LeftLowerLeg or BodyPart.RightLowerLeg => (76,44),
                BodyPart.LeftFoot or BodyPart.RightFoot => (43,38),
                _ => (38,30)
            };
            return new Rect(point.x-width*.5f,point.y-height*.5f,width,height);
        }

        private Rect RoomSiteHitBounds(int index)
        {
            Rect original = _roomSites[index];
            float x = original.x+original.width*.5f, y = original.y+original.height*.5f;
            float left = original.x, right = original.xMax, top = original.y, bottom = original.yMax;
            for (int i=0; i<_roomSites.Length; i++)
            {
                Rect other = _roomSites[i];
                if (i == index || other.width == 0) continue;
                if (other.x >= right || other.xMax <= left || other.y >= bottom || other.yMax <= top) continue;
                float dx = other.x+other.width*.5f-x, dy = other.y+other.height*.5f-y;
                // Split shared space halfway between the anchors. A neighbouring site keeps its own click.
                if (Mathf.Abs(dx) >= Mathf.Abs(dy))
                {
                    if (dx > 0) right = Mathf.Min(right,x+dx*.5f);
                    else left = Mathf.Max(left,x+dx*.5f);
                }
                else if (dy > 0) bottom = Mathf.Min(bottom,y+dy*.5f);
                else top = Mathf.Max(top,y+dy*.5f);
            }
            return new Rect(left,top,right-left,bottom-top);
        }

        private static bool WardChestUrgent(ClinicSession session)
        {
            if (session.Manikin) return false;
            if (IsObservedLifeThreat(session)) return true;
            for (var channel = MonitorAlarmChannel.Ecg; channel <= MonitorAlarmChannel.Capnography; channel++)
                if (session.GetMonitorAlarm(channel).Level == MonitorAlarmLevel.Urgent) return true;
            return false;
        }

        private WardSiteCue VisibleWardCue(ClinicSession session,BodyPart part,bool chestUrgent,bool suggested,bool focused)
        {
            var cue=WardBodySiteCue(session,part,chestUrgent,suggested);
            if (!Workflow || session!=_session || cue==WardSiteCue.Urgent) return cue;
            if (cue==WardSiteCue.Care && !WorkBusy && !AccessoryAtSite && !_observedCritical &&
                !GuideInfusion && !GuideArterial && !WorkBleedAtSite &&
                !_session.View.CuffMeasuring && WorkHighlight()) return WardSiteCue.Care;
            return focused ? WardSiteCue.Selected : WardSiteCue.Neutral;
        }

        private WardSiteCue WardBodySiteCue(ClinicSession session,BodyPart part,bool chestUrgent,bool suggested)
        {
            PartInjury injury = session.StoryLimb && part == session.StorySite && !session.StoryExamined ?
                PartInjury.None : session.VisibleInjury(part);
            bool exposedBleeding = (injury & (PartInjury.Bleeding | PartInjury.Dressed)) == PartInjury.Bleeding;
            if ((part == BodyPart.Chest && chestUrgent) || (exposedBleeding && session.HeavyBleeding(part)))
                return WardSiteCue.Urgent;
            if (suggested ||
                (exposedBleeding && (session.CanTreatPart(part,PartTreatment.HoldPressure) || session.CanTreatPart(part,PartTreatment.Dress))) ||
                ((injury & PartInjury.Fracture) != 0 && session.CanTreatPart(part,PartTreatment.Splint)) ||
                ((injury & PartInjury.Dislocation) != 0 && session.CanTreatPart(part,PartTreatment.Reduce)) ||
                ((injury & PartInjury.Burn) != 0 && session.CanTreatPart(part,PartTreatment.CoverBurn)) ||
                ((injury & PartInjury.InfectedWound) != 0 && session.CanTreatPart(part,PartTreatment.CoverInfectedWound)))
                return WardSiteCue.Care;
            if (session != _session) return WardSiteCue.Neutral;
            CriticalAction? local = session.LocalProcedure(part);
            if (!local.HasValue && part == BodyPart.Chest && session.ShowChestDrain && !session.ChestDrainPlaced)
                local = CriticalAction.DrainChest;
            if (!local.HasValue && part == session.CoreSourceSite && (session.ShowCoreCapture || session.ShowCoreSeal))
                local = session.ShowCoreCapture ? CriticalAction.CoreCapture : CriticalAction.CoreSeal;
            if (!local.HasValue && part == BodyPart.LeftHand && session.FingerReplantVisit)
                local = !session.FingerConsent ? CriticalAction.ConfirmFingerConsent :
                    !session.FingerSeated ? CriticalAction.CoreReplant : CriticalAction.CheckDigitFlow;
            if ((local is CriticalAction action && WardLocalActionReady(action,part)) || WardCoronaryCareReady(part))
                return WardSiteCue.Care;
            return WardSiteCue.Neutral;
        }

        private bool WardLocalActionReady(CriticalAction action,BodyPart part) =>
            _session.CriticalActionIssue(action,part) == null && CriticalEquipmentIssue(action) == null &&
            (ClinicSession.StockFor(action) is not string stock || CriticalStock(stock));

        private bool WardCoronaryCareReady(BodyPart part)
        {
            if (!_session.CoronaryCase || _session.IsComplaintVisit && part == _session.ComplaintSite) return false;
            if (part == BodyPart.Chest)
                return WardLocalActionReady(CriticalAction.Reperfuse,part) && EquipmentIssue(ClinicalAction.ChargeDefibrillator) == null;
            if (part != BodyPart.LeftForearm && part != BodyPart.RightForearm) return false;
            if (WardLocalActionReady(CriticalAction.GiveHeparin,part)) return true;
            // Blue Blood is available at the station in the ward. Highlight a forearm only for
            // a drug whose action is displayed on that body site.
            return !_session.ShowCoronaryBlueBlood && _session.ShowSlowCoronaryPulseLift && CriticalStock("pulselift") &&
                (_session.IsCriticalReferral ? WardLocalActionReady(CriticalAction.GiveSupport,part) :
                    _session.MedicalPackIssue("pulselift") == null);
        }

        private static void DrawWardSiteMarker(BodyPart part,Rect hit,Rect anchor,WardSiteCue cue,bool focused)
        {
            Color ink = WardSiteInk(cue,focused);
            // Legacy poses have rectangular interaction bounds. Keep their original status widths
            // and hit area, but use only the colored line instead of a second enclosing keyline.
            float stroke = cue == WardSiteCue.Urgent ? 3 : focused || cue == WardSiteCue.Care ? 2 : 1;
            WardSiteStroke(new Rect(hit.x+2,hit.y+2,hit.width-4,hit.height-4),stroke,ink);
            if (part == BodyPart.Head)
                anchor.y = hit.y+hit.height*.22f-anchor.height*.5f;
            float diameter = focused || cue == WardSiteCue.Urgent ? 5 : cue == WardSiteCue.Care ? 4 : 3;
            DrawWardCenter(anchor,focused ? Ink : ink,diameter);
        }

        private static Color WardSiteInk(WardSiteCue cue,bool focused) =>
            cue == WardSiteCue.Selected ? WorkSelectionInk :
            cue == WardSiteCue.Urgent ? DangerInk : cue == WardSiteCue.Care || focused ? BedsideHighlightInk : WardSiteNeutralInk;

        private static void DrawWardCenter(Rect anchor,WardSiteCue cue,bool focused) =>
            DrawWardCenter(anchor,WardSiteInk(cue,focused),focused || cue != WardSiteCue.Neutral ? 3 : 2);

        private static void DrawWardCenter(Rect anchor,Color ink,float size)
        {
            float x = Mathf.RoundToInt(anchor.x+anchor.width*.5f)-size*.5f;
            float y = Mathf.RoundToInt(anchor.y+anchor.height*.5f)-size*.5f;
            Fill(new Rect(x,y+1,size,size),WardSiteKeyline);
            Fill(new Rect(x,y,size,size),ink);
        }

        private static void WardSiteStroke(Rect bounds,float width,Color ink)
        {
            float corner = Mathf.Min(7,Mathf.Min(bounds.width,bounds.height)/4);
            Fill(new Rect(bounds.x+corner,bounds.y,bounds.width-2*corner,width),ink);
            Fill(new Rect(bounds.x+corner,bounds.yMax-width,bounds.width-2*corner,width),ink);
            Fill(new Rect(bounds.x,bounds.y+corner,width,bounds.height-2*corner),ink);
            Fill(new Rect(bounds.xMax-width,bounds.y+corner,width,bounds.height-2*corner),ink);
            for (float step = 0; step < corner; step += 2)
            {
                float inset = corner - Mathf.Min(step+2,corner);
                float size = Mathf.Min(width+1,corner-inset+width);
                Fill(new Rect(bounds.x+inset,bounds.y+step,size,size),ink);
                Fill(new Rect(bounds.xMax-inset-size,bounds.y+step,size,size),ink);
                Fill(new Rect(bounds.x+inset,bounds.yMax-step-size,size,size),ink);
                Fill(new Rect(bounds.xMax-inset-size,bounds.yMax-step-size,size,size),ink);
            }
        }

        private static void DrawSiteMarker(Rect target,Color ink,bool outlined)
        {
            float x = Mathf.RoundToInt(target.x+target.width*.5f);
            float y = Mathf.RoundToInt(target.y+target.height*.5f);
            Fill(new Rect(x-3,y-3,6,6),Background);
            Fill(new Rect(x-2,y-2,4,4),ink);
            if (!outlined) return;
            Fill(new Rect(target.x,target.y,8,2),ink);
            Fill(new Rect(target.x,target.y,2,8),ink);
            Fill(new Rect(target.xMax-8,target.yMax-2,8,2),ink);
            Fill(new Rect(target.xMax-2,target.yMax-8,2,8),ink);
        }

        private void DrawDispositionStatus()
        {
            if (HasSilvaVisit || !LiveCare) return;
            var exit=_session.ExitDecision;
            if (exit.ready || exit.staffed) return;
            double remaining = _session.DispositionObservationRemaining;
            bool paused = !_session.ChaseDispatch && _session.ObservationInterrupted;
            string watch = _session.ChaseDispatch ? null : paused ? Texts.T("Watch paused") :
                remaining > 0 ? Format("Watch · {0}s",(int)System.Math.Ceiling(remaining)) : null;
            if (InteractiveWard)
            {
                if (exit.booked && _crewReview==_session && _session.View.Time<_crewReviewUntil && !string.IsNullOrEmpty(exit.reason))
                    DrawStatusPlate(WardFinishReason,Texts.T(exit.reason));
                else if (watch != null) DrawStatusText(WardFinishReason,watch);
                return;
            }
            string blocker = exit.reason;
            string reason = Texts.T(blocker == "Stop CPR" ? "Stop compressions before ending care." : blocker);
            if (string.IsNullOrEmpty(reason)) return;
            var plate = new Rect(817,455,441,49);
            if (paused) reason = watch + " · " + reason;
            else if (watch != null)
            {
                DrawStatusPlate(new Rect(plate.x,plate.y,plate.width,23),watch);
                plate = new Rect(plate.x,plate.y+23,plate.width,26);
            }
            DrawStatusPlate(plate,reason);
        }

        private void DrawRoomSupplyControls(bool active)
        {
            if (DrawRoomRailKey(MedicinesKey,Texts.T("Medicines"),active,ControlTone.Treatment)) OpenQuickCare(QuickPanel.Medicines);
            if (!ShowsInstrumentRail || !DrawRoomRailKey(InstrumentsKey,Texts.T("Instruments"),active,ControlTone.Assessment)) return;
            _criticalOpen = true;
            if (WardFocusedInstrument) _criticalPage = 0;
            _selectedTreatment = null;
            _deviceNotice = "";
        }

        private bool DrawRoomRailKey(Rect key,string caption,bool enabled,ControlTone tone)
        {
            if (enabled && GUI.enabled) return Pressed(key,caption,_roomRailKey,tone:tone);
            DrawUnavailable(key,caption,captionStyle:_roomRailKey,tone:tone);
            return false;
        }

        private void DrawRoomDefibrillator(bool active)
        {
            var key = new Rect(815,639,EcmoConsoleVisible ? 108 : 163,54);
            string caption = Texts.T(DefibOpener);
            bool usable = active && GUI.enabled && _defibId != null;
            if (usable && Pressed(key,caption,_roomDeviceKey,tone:ControlTone.Resuscitation))
            {
                _defibOpen = true;
                _manualShockConfirmation = false;
                RefreshText();
            }
            if (!usable) DrawUnavailable(key,caption,_defibId == null ? "Fit a defibrillator." : null,
                captionStyle:_roomDeviceKey,tone:ControlTone.Resuscitation);
            if (_defibId == null)
            {
                ReadableLabel(new Rect(key.x+7,key.y+4,key.width-14,20),Texts.T("Fit a defibrillator."),_monitorCaption);
                return;
            }
            string energy = PowerText(_defibPower,_defibCapacity,_defibId);
            _statusCaption.text = energy;
            var readout = new Rect(key.x+52,key.y+3,key.width-57,18);
            if (MeasureTextWidth(_monitorCaption,_statusCaption) <= readout.width)
            {
                var shell = new Rect(key.x+5,key.y+4,46,24);
                DrawDefibShell(shell,_session.View.ManualDefibrillator);
                Fill(new Rect(shell.x+12,shell.y+9,24,7),DefibScreen);
                Fill(new Rect(shell.x+15,shell.y+12,13,2),DefibPadsAttached ? EcgInk : Grid);
                Fill(new Rect(shell.x+37,shell.y+16,5,3),_session.View.ChargedJoules > 0 ? ShockLamp : Edge);
            }
            else readout = new Rect(key.x+5,key.y+3,key.width-10,18);
            ReadableLabel(readout,energy,_monitorCaption,fit:true);
        }

        private void DrawRoomSupportDevices(bool active)
        {
            bool ecmo = EcmoConsoleVisible;
            if (ecmo &&
                DrawRoomEquipmentKey(new Rect(929,639,104,54),"doctor_ecmo",Texts.T("ECMO console"),
                    active,EcmoSupplyIssue,_session.EcmoRunning))
                OpenWardInstrument(WardInstrument.Ecmo);
            if (HasCompressorDevice)
            {
                string issue = CompressorPowerIssue();
                if (DrawRoomEquipmentKey(ecmo ? new Rect(1039,639,106,54) : new Rect(985,639,134,54),DoctorKit.Compressor,
                    Texts.T("Open compressor"),active,issue,_session.View.PoweredCprActive))
                    OpenCompressorPanel();
            }
            string ventilator = DoctorCriticalEquipment.Item(CriticalGear.Ventilator);
            if (PhysicalEquipment ? DoctorRack.Mounted(ventilator) : _session.IsEquipmentEligible && _model == 4)
            {
                string issue = CriticalEquipmentIssue(CriticalAction.Ventilate);
                if (DrawRoomEquipmentKey(ecmo ? new Rect(1151,639,109,54) : new Rect(1126,639,134,54),ventilator,
                    Texts.T("Open ventilator"),active,issue,_session.VentilatorRunning))
                {
                    _criticalPage = 1;
                    _criticalOpen = true;
                    _selectedTreatment = null;
                    _deviceNotice = "";
                }
            }
        }

        private bool DrawRoomEquipmentKey(Rect key,string item,string caption,bool active,string issue,bool running)
        {
            bool pressed = active && GUI.enabled && Pressed(key,caption,_roomDeviceKey,tone:ControlTone.Resuscitation);
            if (!active || !GUI.enabled) DrawUnavailable(key,caption,captionStyle:_roomDeviceKey,tone:ControlTone.Resuscitation);
            for (int i=0; i<_icons.Length; i++)
                if (DoctorRack.Instruments[i].Id == item && _icons[i] != null)
                    GUI.DrawTexture(new Rect(key.x+5,key.y+2,45,23),_icons[i].texture,ScaleMode.ScaleToFit);
            Color lamp = running ? EcgInk : issue == null ? MutedInk : WarningInk;
            Fill(new Rect(key.xMax-13,key.y+7,5,5),lamp);
            if (issue != null && key.Contains(_pointer)) _hoverReason = issue;
            return pressed;
        }
    }
}
