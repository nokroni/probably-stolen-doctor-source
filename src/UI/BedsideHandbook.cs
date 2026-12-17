using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private static readonly Rect HandbookKey = new Rect(1203,697,54,46);
        private static readonly Rect HandbookPage = new Rect(18,22,484,619);
        private static readonly Rect StandaloneHandbookPage = new Rect(216,63,484,619);
        private const string HandbookSpritePrefix = DoctorMod.ModId+":";
        private const string HandbookSectionPlate = HandbookSpritePrefix+"doctor_guide_control_plate";
        private const string HandbookPlateLettering = "#fcf7db";
        private const float HandbookOpenSeconds = .16f;
        private static readonly Color HandbookSectionPaper = new Color(.89f,.85f,.74f,1f);
        private static readonly Color HandbookSectionInk = new Color(.17f,.21f,.19f,1f);
        private PaperBookData _handbook;
        private LoadedMod _handbookMod;
        private bool _handbookOpen;
        private int _handbookPage;
        private float _handbookOpenedAt;
        private GUIStyle _handbookLinkInk, _handbookChromeInk;
        private readonly Dictionary<(int, TextAnchor, bool, Color),GUIStyle> _handbookStyles = new();

        private bool HandbookAvailable => Visible && !CareReviewOpen && !ShowsTreatmentRecord &&
            !_caseLibrary && !_sentinelOpen && !_wardChartOpen && !_confirmReset;

        private void DrawHandbookKey()
        {
            if (!HandbookAvailable || InteractiveWard && (_chestPadsOpen || _session.ActiveProcedure != null)) return;
            DrawGearMap();
            var source = PaperBookRegistry.Find(DoctorMod.ModId,DoctorGuide.BookId)?.data;
            bool enabled = source?.GetPage(0) != null && !_hostPaused && ControlsAvailable &&
                !_chestPadsOpen && _session.ActiveProcedure == null;
            if (!DrawHandbookToggle(source,enabled)) return;
            OpenHandbook(source);
        }

        private void OpenHandbook(PaperBookData source)
        {
            if (_handbook != source) _handbookPage = 0;
            _handbook = source;
            _handbookOpen = true;
            _handbookOpenedAt = Time.unscaledTime;
            _audio.ControlCue(BedsideAudio.PaperTouch);
        }

        private bool DrawHandbookToggle(PaperBookData source,bool enabled)
        {
            string label = Texts.T("Handbook");
            bool usable = GUI.enabled && enabled;
            if (Event.current.type == EventType.Repaint)
            {
                var icon = PaperAssets.FromItemAtlas(source?.item?.sprite);
                float opacity = usable ? 1f : .45f;
                if (icon != null)
                {
                    var artwork = new Rect(HandbookKey.x+5,HandbookKey.y+4,HandbookKey.width-10,HandbookKey.height-8);
                    DrawHandbookSprite(artwork,icon,true,new Color(1f,1f,1f,opacity));
                }
                else
                {
                    float x = HandbookKey.x+13, y = HandbookKey.y+9;
                    Fill(new Rect(x,y,28,32),new Color(.11f,.17f,.15f,opacity));
                    Fill(new Rect(x+5,y+3,20,23),new Color(.33f,.48f,.36f,opacity));
                    Fill(new Rect(x+5,y+25,20,4),new Color(.94f,.87f,.71f,opacity));
                    Fill(new Rect(x+10,y+8,10,3),new Color(.94f,.87f,.71f,opacity));
                }
                if (HandbookKey.Contains(_pointer) && !(CanShowGearMap && LiveCare))
                {
                    float width = MeasureTextWidth(_small,new GUIContent(label))+16;
                    var hint = new Rect((CanShowGearMap ? GearMapKey.x : HandbookKey.x)-width-6,HandbookKey.y+(HandbookKey.height-23)*.5f,width,23);
                    Fill(hint,new Color(.09f,.13f,.12f,.96f));
                    DrawBedsideText(new Rect(hint.x+8,hint.y,hint.width-16,hint.height),label,_small);
                }
            }
            return PressHandbookArtwork(HandbookKey,label,usable);
        }

        private bool PressHandbookArtwork(Rect rect,string label,bool usable)
        {
            Observe(rect,"button",label,usable);
            if (_replaying) return usable && ReplayPress(rect,label);
            bool enabled = GUI.enabled;
            GUI.enabled = usable;
            bool pressed = GUI.Button(rect,GUIContent.none,GUIStyle.none);
            GUI.enabled = enabled;
            return pressed;
        }

        private void CloseHandbook(bool sound = true)
        {
            if (!_handbookOpen) return;
            _handbookOpen = false;
            if (sound) _audio.ControlCue(BedsideAudio.PaperTouch);
        }

        private void DrawHandbookRoom(float scale,float left,float top,bool enabled)
        {
            bool empty = _shopContext && !HasDayOneVisit && !HasSilvaVisit && !HasCriticalDrill;
            if (InteractiveWard) DrawWardCanvas(scale,left,top);
            GUI.enabled = false;
            DrawPatientBed(empty,false,InteractiveWard && !empty,coveredWard:InteractiveWard);
            DrawBedsideMonitor();
            if (!empty)
            {
                if (Workflow) DrawSingleLineStatusPlate(new Rect(634,13,164,33),Texts.T(WorkStage())+"   "+_clock);
                else DrawPhasePlate(InteractiveWard ? new Rect(512,13,286,33) : new Rect(486,13,294,33));
                string alert = String.IsNullOrEmpty(_clinicalAlert) ? _technicalAlert : _clinicalAlert;
                if (!String.IsNullOrEmpty(alert))
                {
                    var monitor = ActiveMonitorBounds;
                    var alertBounds = InteractiveWard ? new Rect(monitor.x,monitor.yMax+8,monitor.width,43) :
                        new Rect(20,12,452,43);
                    DrawAlertPlate(alertBounds,alert,_observedCritical);
                }
            }
            if (LiveCare && !InteractiveWard)
            {
                var monitor = ActiveMonitorBounds;
                var status = new Rect(monitor.x,monitor.yMax+8,monitor.width,40);
                bool critical = _session.IsCriticalReferral;
                if (_session.ChaseDispatch) DrawChaseObservation(status);
                else if (_session.SilvaCrewCalled) DrawCrewArrival(status,_session.SilvaCrewSeconds);
                else if (critical ? _session.CrewBooked : _session.TransferBooked)
                    DrawCrewArrival(status,critical ? _session.CriticalCrewSeconds : _session.TransferSeconds);
            }

            GUI.enabled = enabled && !_hostPaused && ControlsAvailable;
            bool bedsideActive = GUI.enabled && !Paused && !LessonReadyToFile;
            DrawGearMap();
            if (DrawHandbookToggle(_handbook,true)) CloseHandbook();

            float progress = Mathf.Clamp01((Time.unscaledTime-_handbookOpenedAt)/HandbookOpenSeconds);
            float remaining = 1f-progress;
            float settling = remaining*remaining*remaining;
            float size = 1f-.06f*settling;
            var bounds = InteractiveWard ? HandbookPage : StandaloneHandbookPage;
            float width = bounds.width*size, height = bounds.height*size;
            Rect page = new Rect(bounds.x+(bounds.width-width)*.5f,
                bounds.y+(bounds.height-height)*.5f+12f*settling,width,height);
            Fill(new Rect(page.x+5,page.y+7,page.width,page.height),new Color(.02f,.025f,.024f,.6f));
            Fill(page,new Color(.94f,.90f,.79f,1f));
            DrawHandbookSprite(page,_handbook.background,false);
            var sheet = _handbook.GetPage(_handbookPage);
            if (sheet == null) { CloseHandbook(false); return; }
            GUI.enabled = GUI.enabled && progress >= 1f;
            foreach (var element in sheet.elements) DrawHandbookElement(page,element);
            foreach (var element in _handbook.chrome) DrawHandbookElement(page,element);

            GUI.enabled = enabled && !_hostPaused && ControlsAvailable;
            if (InteractiveWard)
            {
                DrawBedsideFindings(HandbookPage.xMax+10);
                DrawCoveredWardVisit(bedsideActive);
                DrawBedsideFooter(empty,bedsideActive,popup:true,coveredWard:true);
            }
            else if (LiveCare) DrawOngoingControls(bedsideActive);
        }

        private void DrawHandbookElement(Rect page,PaperElementData element)
        {
            if (!element.visible) return;
            float unit = page.width/_handbook.designWidth;
            Rect rect = new Rect(page.x+element.x*unit,page.y+element.y*unit,element.w*unit,element.h*unit);
            string locale = Texts.Locale;
            if (element.IsImage)
            {
                if (element.sprite == HandbookSectionPlate) Fill(rect,HandbookSectionPaper);
                else DrawHandbookSprite(rect,element.sprite,element.fit != "stretch");
            }
            else if (element.IsLine)
            {
                float thickness = Mathf.Max(1f,element.thickness*unit);
                Fill(new Rect(rect.x,rect.y,Mathf.Max(0f,(element.x2-element.x)*unit),thickness),HandbookInk(element));
            }
            else if (element.IsText)
            {
                string text = element.action == "page_indicator" ? $"{_handbookPage+1} / {_handbook.pages.Count}" :
                    HandbookText(element,locale);
                ReadableLabel(rect,text,HandbookStyle(element,unit));
            }
            else if (element.IsButton)
            {
                DrawHandbookButton(rect,element,locale);
            }
        }

        private static string HandbookText(PaperElementData element,string locale) =>
            !String.IsNullOrEmpty(element.loc) ? Texts.Key(element.loc,element.text) :
            element.translations != null && (element.translations.TryGetValue(locale,out string text) ||
                element.translations.TryGetValue("en",out text)) ? text : element.text;

        private static Color HandbookInk(PaperElementData element) =>
            ColorUtility.TryParseHtmlString(element.color,out Color color) ? color : new Color(.17f,.21f,.19f,1f);

        private GUIStyle HandbookStyle(PaperElementData element,float unit)
        {
            int size = Mathf.RoundToInt(Mathf.Max(element.fontSize,9f)*unit);
            var alignment = element.valign == "middle" ?
                (element.align == "center" ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft) :
                (element.align == "center" ? TextAnchor.UpperCenter : TextAnchor.UpperLeft);
            // The printed action headings use cream lettering on the inventory book's dark plates.
            // The bedside page gives these static headings dark ink on lighter paper.
            Color ink = String.IsNullOrEmpty(element.action) &&
                String.Equals(element.color,HandbookPlateLettering,StringComparison.OrdinalIgnoreCase) ?
                HandbookSectionInk : HandbookInk(element);
            var key = (size,alignment,element.wrap,ink);
            if (!_handbookStyles.TryGetValue(key,out var style))
            {
                style = new GUIStyle(GUI.skin.label)
                {
                    alignment = alignment, fontSize = size, wordWrap = element.wrap, richText = true,
                    padding = new RectOffset(0,0,0,0), clipping = TextClipping.Clip
                };
                style.normal.textColor = key.Item4;
                _handbookStyles.Add(key,style);
            }
            return style;
        }

        private void DrawHandbookButton(Rect rect,PaperElementData element,string locale)
        {
            string label = HandbookText(element,locale);
            string caption = null;
            int target = _handbookPage;
            switch (element.action)
            {
                case "close": label = Texts.T("Close handbook"); caption = "X"; break;
                case "flip_left": label = Texts.T("Previous page"); caption = "<"; target--; break;
                case "flip_right": label = Texts.T("Next page"); caption = ">"; target++; break;
                default:
                    const string Jump = "guide_page_";
                    if (element.action == null || !element.action.StartsWith(Jump,StringComparison.Ordinal)) return;
                    string name = element.action.Substring(Jump.Length);
                    target = _handbook.pages.FindIndex(p => p.name == name);
                    break;
            }
            bool usable = GUI.enabled && (element.action == "close" || target >= 0 && target < _handbook.pages.Count && target != _handbookPage);
            if (Event.current.type == EventType.Repaint)
            {
                if (caption == null)
                {
                    _handbookLinkInk ??= HandbookButtonInk(TextAnchor.MiddleLeft,16);
                    DrawControlFace(rect,ControlTone.Paper,usable,_pointer);
                    Fill(new Rect(rect.x+5,rect.y+rect.height*.5f,7,2),HandbookSectionInk);
                    var print = new Rect(rect.x+16,rect.y,rect.width-21,rect.height);
                    _typography.ButtonLabel(print,label,_handbookLinkInk,_chinese,fit:true);
                }
                else
                {
                    var icon = FindHandbookSprite(element.sprite);
                    if (icon != null)
                        DrawHandbookSprite(rect,icon,true,usable ? Color.white : new Color(1f,1f,1f,.45f));
                    else
                    {
                        _handbookChromeInk ??= HandbookButtonInk(TextAnchor.MiddleCenter,17);
                        DrawControlFace(rect,ControlTone.Paper,usable,_pointer);
                        _typography.ButtonLabel(rect,caption,_handbookChromeInk,_chinese,fit:true);
                    }
                }
            }
            if (!PressHandbookArtwork(rect,label,usable)) return;
            if (element.action == "close") CloseHandbook();
            else
            {
                _handbookPage = target;
                _audio.ControlCue(BedsideAudio.PaperTouch);
            }
        }

        private static GUIStyle HandbookButtonInk(TextAnchor alignment,int size)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                alignment = alignment, fontSize = size, wordWrap = false, richText = false,
                padding = new RectOffset(0,0,0,0), clipping = TextClipping.Clip
            };
            style.normal.textColor = HandbookSectionInk;
            return style;
        }

        private void DrawHandbookSprite(Rect rect,string reference,bool contain)
        {
            if (Event.current.type != EventType.Repaint) return;
            var sprite = FindHandbookSprite(reference);
            if (sprite != null) DrawHandbookSprite(rect,sprite,contain,Color.white);
        }

        private Sprite FindHandbookSprite(string reference)
        {
            if (String.IsNullOrEmpty(reference) || !reference.StartsWith(HandbookSpritePrefix,StringComparison.Ordinal))
                return null;
            if (_handbookMod == null)
                foreach (var mod in ModLoader.Mods)
                    if (mod.Manifest?.ID == DoctorMod.ModId) { _handbookMod = mod; break; }
            if (_handbookMod == null) return null;
            string name = reference.Substring(HandbookSpritePrefix.Length);
            if (_handbookMod.PaperSprites != null && _handbookMod.PaperSprites.TryGetValue(name,out var paper) && paper != null)
                return paper;
            return _handbookMod.Sprites != null && _handbookMod.Sprites.TryGetValue(name,out var sprite) ? sprite : null;
        }

        private static void DrawHandbookSprite(Rect rect,Sprite sprite,bool contain,Color tint)
        {
            if (Event.current.type != EventType.Repaint) return;
            var texture = sprite.texture;
            Rect source = sprite.rect;
            if (contain)
            {
                float fit = Mathf.Min(rect.width/source.width,rect.height/source.height);
                float width = source.width*fit, height = source.height*fit;
                rect = new Rect(rect.x+(rect.width-width)*.5f,rect.y+(rect.height-height)*.5f,width,height);
            }
            Color previous = GUI.color;
            GUI.color = tint;
            GUI.DrawTextureWithTexCoords(rect,texture,
                new Rect(source.x/texture.width,source.y/texture.height,source.width/texture.width,source.height/texture.height));
            GUI.color = previous;
        }
    }
}
