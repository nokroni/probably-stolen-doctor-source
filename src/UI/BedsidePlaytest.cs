using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    // Top-left game pixels. Only data presented by a rendered UI control belongs here.
    [Serializable]
    public sealed class GameViewElement
    {
        public string role, label;
        public int x, y, w, h;
        public bool enabled;
        [NonSerialized] public int identity;
    }

    public sealed partial class BedsideView
    {
        private bool _inspectionRequested;
        private List<GameViewElement> _drawingElements;
        private GameViewElement[] _finishedElements;
        private ProcedureGesture _pendingPlaytestPressure;
        private float _viewScale, _viewLeft, _viewTop, _playtestUntil = -1f;
        internal bool CanAdvancePlaytest { get { return Visible && Time.unscaledTime < _playtestUntil; } }
        private bool InputAvailable { get { return Application.isFocused || CanAdvancePlaytest; } }
        private bool ControlsAvailable { get { return InputAvailable || _drawingElements != null; } }
        internal void RenewPlaytest() { _playtestUntil = Time.unscaledTime + 20f; }
        internal void EndPlaytest()
        {
            _playtestUntil = -1f;
            _pendingPlaytestPressure = null;
            _inspectionRequested = false; _drawingElements = null; _finishedElements = null;
            CancelReplay();
        }
        internal void RequestInspection() { _finishedElements = null; _inspectionRequested = true; }
        internal GameViewElement[] ReadInspection()
        {
            var result = _finishedElements;
            _finishedElements = null;
            return result;
        }
        private void BeginInspection(float scale, float left, float top)
        {
            if (!_inspectionRequested || _replaying || Event.current.type != EventType.Repaint) return;
            _inspectionRequested = false;
            _drawingElements = new List<GameViewElement>();
            _viewScale = scale; _viewLeft = left; _viewTop = top;
        }
        private void Observe(Rect rect, string role, string label, bool usable)
        {
            if (!String.IsNullOrEmpty(label)) ReserveThoughtSpace(rect);
            if (_drawingElements == null || String.IsNullOrEmpty(label)) return;
            int context = HasSentinelProcedure ?
                unchecked((_sentinel.Procedure.GetHashCode()*31+(int)_recoverySite)*31+(int)_sentinel.Procedure.Phase) :
                unchecked((_session.GetHashCode()*31+(int)_selectedPart)*31+(int)_session.View.Stage);
            // The same controls at the same coordinates can act on a different page.
            context = unchecked(context*31+(_handbookOpen ? _handbookPage+1 : 0));
            _drawingElements.Add(new GameViewElement {
                role=role, label=label, enabled=usable,
                identity=context,
                x=Mathf.RoundToInt(_viewLeft+rect.x*_viewScale), y=Mathf.RoundToInt(_viewTop+rect.y*_viewScale),
                w=Math.Max(1,Mathf.RoundToInt(rect.width*_viewScale)), h=Math.Max(1,Mathf.RoundToInt(rect.height*_viewScale))
            });
        }
        private void ReadableLabel(Rect rect, string text, GUIStyle style, bool fit = false)
        {
            Observe(rect,"text",text,false);
            _typography.Label(rect,text,style,_chinese,ReferenceEquals(style,_title),fit:fit);
        }
        private void ObserveAnatomy(Rect rect,LimbLoss? limbLoss = null)
        {
            if (_drawingElements == null) return;
            LimbLoss loss = limbLoss ?? _session.VisibleLimbLoss;
            foreach (var part in ChartOrder)
            {
                Vector2 center = AnatomyMap.Center(rect,part,loss);
                if (AnatomyMap.HitTest(rect,center,loss) == part)
                    Observe(new Rect(center.x-2,center.y-2,4,4),"body",PartName(part),GUI.enabled);
            }
        }
    }
}
