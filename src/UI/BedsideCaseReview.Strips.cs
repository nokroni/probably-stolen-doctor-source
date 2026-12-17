using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private const float WardStripPaperRight = 820;
        private const float EcgPaperSpeed = 25, EcgPaperGain = 10;
        private const float LeadWindowSeconds = 2.5f;
        private int _reviewStripIndex = -1, _reviewLead = -1;
        private bool _laterLeadWindow;
        private bool _stripFromPatientFile;
        private static readonly Color StripInk = PaperColor(37,35,38);
        private static readonly Color StripStock = PaperColor(255,253,250);
        private static readonly Color StripMinorRule = PaperColor(249,221,224);
        private static readonly Color StripMajorRule = PaperColor(223,154,161);
        private static readonly Rect EcgSheet = new Rect(40,99,1200,506);
        private static readonly Rect EcgGraphs = new Rect(52,240,1176,350);
        private Texture2D _ecgPaperGrid;
        private CareStrip _shownReviewStrip;
        private float _shownReviewScale;
        private float _shownPaperWidth;
        private WaveformTexture _reviewSingleLead;
        private readonly WaveformTexture[] _reviewTwelveLeads = new WaveformTexture[CareStrip.LeadCount];
        private int _shownReviewLead = -1;
        private bool _shownLaterLeadWindow;

        private void ResetReviewStripDetail()
        {
            _reviewLead = -1;
            _laterLeadWindow = false;
        }

        private void OpenCurrentStrips(CareStripKind preferred = CareStripKind.Monitor)
        {
            var strips = _session.CareJournal.Strips;
            if (strips.Count == 0) return;
            OpenCareReview(_session.CareJournal);
            _reviewStripIndex = strips.Count-1;
            for (int i=strips.Count-1; i>=0; i--)
                if (strips[i].Kind == preferred) { _reviewStripIndex=i; break; }
            _stripFromPatientFile = true;
        }

        private void DrawLegacyStripFile(bool canAct)
        {
            if (_session.CareJournal.Strips.Count == 0) return;
            var button = IsLesson ? new Rect(732,514,260,38) : HasSilvaVisit ? new Rect(415,510,260,38) :
                _latestObservation != null ? new Rect(425,454,260,38) : new Rect(815,552,260,38);
            if (Control(button,Texts.T("Patient chart"),canAct)) OpenCurrentStrips();
        }

        private void ShowReviewStrip(int selectedOrdinal)
        {
            ResetReviewStripDetail();
            _reviewStripIndex = 0;
            for (int i=0; i<_reviewJournal.Strips.Count; i++)
                if (_reviewJournal.Strips[i].EventOrdinal == selectedOrdinal)
                {
                    _reviewStripIndex = i;
                    break;
                }
        }

        private string ReviewStripTitle(CareStrip strip) => strip.Kind switch
        {
            CareStripKind.TwelveLead => Texts.T("Printed 12-lead ECG"),
            CareStripKind.ReferringClinic => Format("Referring clinic strip {0}",strip.Number),
            CareStripKind.BeforeShock => Texts.T("ECG before the delivered shock"),
            CareStripKind.Legacy => Texts.T("Previously filed ECG"),
            _ => Texts.T("ECG saved at the bedside")
        };

        private void DrawWorkStrip(float right)
        {
            // Keep every hit target clear of the fixed rescue key and exit rail.
            // The signal area and paper calibration stay identical to the archive.
            DrawReportPaper(new Rect(23,9,right-23,635));
            var strips=_reviewJournal.Strips;
            ReportLabel(new Rect(43,16,206,35),Texts.T("Patient chart"),_reportBody);
            if (_session.NeedsWorkingDiagnosis && ReportButton(new Rect(255,15,218,36),
                Texts.T("Select diagnosis"),!Paused && !_session.View.HandsBusy,actionReady:_session.ChartDiagnosisPending))
            {
                OpenWorkRecord(WardChartPage.Destination,select:true);
                return;
            }
            if (ReportButton(new Rect(637,15,136,36),Texts.T("Back"),true))
            {
                CloseCareReview();
                return;
            }
            bool previous=ReportButton(new Rect(44,57,216,35),Texts.T("Previous strip"),_reviewStripIndex>0);
            bool next=ReportButton(new Rect(right-242,57,216,35),Texts.T("Next strip"),_reviewStripIndex+1<strips.Count);
            if (previous || next)
            {
                var before=strips[_reviewStripIndex];
                _reviewStripIndex+=previous ? -1 : 1;
                var after=strips[_reviewStripIndex];
                if (!before.TwelveLead || !after.TwelveLead || before.Calibrated!=after.Calibrated)
                    ResetReviewStripDetail();
            }
            ReportLabel(new Rect(329,57,184,35),(_reviewStripIndex+1)+" / "+strips.Count,_reportBody);
            DrawReviewStrips(1257-right,workStrip:true);
        }

        private void DrawReviewStrips(float rightInset,bool workStrip=false)
        {
            var strips = _reviewJournal.Strips;
            var strip = strips[_reviewStripIndex];
            Rect sheet = EcgSheet, graphs = EcgGraphs;
            sheet.width -= rightInset;
            graphs.width -= rightInset;
            bool split = strip.TwelveLead && strip.Calibrated;
            int count = split ? Math.Min(strip.LeadSamples, (int)(strip.SampleRate * LeadWindowSeconds)) : strip.LeadSamples;
            int start = split && _laterLeadWindow ? strip.LeadSamples-count : 0;
            float seconds = split ? count / (float)strip.SampleRate : (float)strip.DurationSeconds;

            if (strip.Calibrated) Fill(sheet,StripStock);
            else DrawEcgPaper(sheet);
            ReportLabel(new Rect(60,110,sheet.width-226,43),ReviewStripTitle(strip),_reportTitle);
            ReportLabel(new Rect(60,153,290,31),Format(strip.Kind == CareStripKind.ReferringClinic ?
                "Reviewed at {0} · recorded before arrival" : "Filed at {0}",CaseTime(strip.Time)),_reportSmall);
            if (strip.HeartRate >= 0)
                ReportLabel(new Rect(sheet.xMax-183,112,156,38),"HR   "+strip.HeartRate+" bpm",_reportTitle);
            if (strip.Calibrated)
                ReportLabel(new Rect(sheet.xMax-425,153,410,31),Format("{0} Hz · 25 mm/s · 10 mm/mV",strip.SampleRate),_reportSmall);
            else if (strip.TwelveLead || strip.Kind is CareStripKind.Monitor or CareStripKind.BeforeShock)
                ReportLabel(new Rect(sheet.xMax-420,153,405,31),Texts.T(strip.TwelveLead ?
                    "5 s per lead · Relative amplitude" : "6 s · Relative amplitude"),_reportSmall);
            if (strip.Finding.Length > 0)
            {
                ReportLabel(new Rect(60,186,190,49),Texts.T("Machine interpretation"),_reportSmall);
                ReportLabel(new Rect(253,186,sheet.width-231,49),Texts.T(strip.Finding),_reportSmall);
            }

            bool refresh = strip != _shownReviewStrip || _shownReviewScale != _canvasScale ||
                _shownPaperWidth != graphs.width || _shownReviewLead != _reviewLead ||
                _shownLaterLeadWindow != _laterLeadWindow;
            double[] samples = refresh ? strip.ReadSamples() : null;
            _shownReviewStrip = strip;
            _shownReviewScale = _canvasScale;
            _shownPaperWidth = graphs.width;
            _shownReviewLead = _reviewLead;
            _shownLaterLeadWindow = _laterLeadWindow;

            if (strip.TwelveLead)
            {
                if (_reviewLead >= 0)
                {
                    int lead = _reviewLead;
                    DrawRecordedLead(graphs,LeadNames[lead],ref _reviewTwelveLeads[lead],samples,
                        lead*strip.LeadSamples+start,count,seconds,strip.Calibrated);
                }
                else
                {
                    for (int lead=0; lead<_reviewTwelveLeads.Length; lead++)
                    {
                        Rect panel = split
                            ? LeadPanel(new Rect(sheet.x+9,234,sheet.width-18,362),lead,4)
                            : LeadPanel(graphs,lead);
                        if (DrawRecordedLead(panel,LeadNames[lead],ref _reviewTwelveLeads[lead],
                            samples,lead*strip.LeadSamples+start,count,seconds,strip.Calibrated,labelOnTrace:split))
                        {
                            _reviewLead = lead;
                            return;
                        }
                    }
                }
            }
            else
                DrawRecordedLead(graphs,Texts.T("ECG"),ref _reviewSingleLead,samples,0,count,seconds,strip.Calibrated);

            if (split)
            {
                if (ReportButton(new Rect(48,602,173,30),Texts.T("0–2.5 s"),_laterLeadWindow))
                    _laterLeadWindow = false;
                if (ReportButton(new Rect(229,602,173,30),Texts.T("2.5–5 s"),!_laterLeadWindow))
                    _laterLeadWindow = true;
                if (_reviewLead >= 0 && ReportButton(new Rect(sheet.xMax-208,602,190,30),Texts.T("All 12 leads"),true))
                    _reviewLead = -1;
            }

            if (workStrip) return;
            if (ReportButton(new Rect(45,638,197,42),Texts.T("Previous strip"),_reviewStripIndex > 0))
            { _reviewStripIndex--; ResetReviewStripDetail(); }
            if (ReportButton(new Rect(1019-rightInset,638,206,42),Texts.T("Next strip"),_reviewStripIndex < strips.Count-1))
            { _reviewStripIndex++; ResetReviewStripDetail(); }
            ReportLabel(new Rect(518-rightInset*.5f,640,200,38),(_reviewStripIndex+1) + " / " + strips.Count,_reportBody);
        }

        private bool DrawRecordedLead(Rect panel,string label,ref WaveformTexture trace,double[] samples,int start,int count,
            float seconds,bool calibrated,bool labelOnTrace = false)
        {
            Rect graph = calibrated ? CalibratedGraph(panel,seconds,labelOnTrace) : PaperGraph(panel);
            float millimeter = calibrated ? graph.width / (EcgPaperSpeed * seconds) : 0;
            if (calibrated) DrawEcgPaper(graph,millimeter);
            if (label != null && !labelOnTrace) ReportLabel(new Rect(panel.x+9,panel.y+2,panel.width-18,23),label,_reportBody);
            if (samples != null)
                UpdatePaperTrace(ref trace,graph,samples,start,count,millimeter*_canvasScale*EcgPaperGain);
            if (Event.current.type == EventType.Repaint && trace?.HasSignal == true)
                GUI.DrawTexture(graph,trace.Texture,ScaleMode.StretchToFill,true);
            return labelOnTrace && ReportButton(new Rect(graph.x+3,graph.y+2,41,20),
                Format("Enlarge lead {0}",label),true,visibleCaption:label);
        }

        private static Rect LeadPanel(Rect graphs,int lead,float gutter = 0)
        {
            // The recorder stores I, II, III, aVR, aVL, aVF, V1 ... V6, in this order.
            float w = (graphs.width-3*gutter)/4, h = (graphs.height-2*gutter)/3;
            return new Rect(graphs.x+lead/3*(w+gutter),graphs.y+lead%3*(h+gutter),w,h);
        }

        private Rect PaperGraph(Rect panel) =>
            SnapTraceRect(new Rect(panel.x+9,panel.y+27,panel.width-18,panel.height-35));

        private Rect CalibratedGraph(Rect panel,float duration,bool wholePanel = false)
        {
            Rect graph = wholePanel ? SnapTraceRect(panel) : PaperGraph(panel);
            // Keep a little paper surrounding the +/- 1 mV range in each row.
            float width = Math.Min(graph.width,graph.height * EcgPaperSpeed * duration / 22);
            graph.width = Math.Max(2,Mathf.FloorToInt(width*_canvasScale)/_canvasScale);
            return graph;
        }

        private void UpdatePaperTrace(ref WaveformTexture trace,Rect graph,double[] samples,int start,int count,float gain)
        {
            int width = Math.Max(2,Mathf.RoundToInt(graph.width*_canvasScale));
            int height = Math.Max(2,Mathf.RoundToInt(graph.height*_canvasScale));
            if (trace == null || !trace.MatchesSize(width,height))
            {
                trace?.Dispose();
                trace = WaveformTexture.FinePaper(StripInk,width,height);
            }
            trace.Update(samples,start,count,gain);
        }

        private void DrawEcgPaper(Rect rect,float millimeter = 6)
        {
            if (Event.current.type != EventType.Repaint || rect.width <= 0 || rect.height <= 0) return;
            // Match each rule to about one screen pixel, even on the enlarged lead.
            // Snap neighboring lead panels to the same tile and keep the calibrated UV span.
            float pixelsPerMm=millimeter*_canvasScale;
            if (_ecgPaperGrid == null || Math.Abs(_ecgPaperGrid.width/5f-pixelsPerMm)>.8f)
            {
                if (_ecgPaperGrid!=null) UnityEngine.Object.Destroy(_ecgPaperGrid);
                int cell=Math.Max(2,Mathf.RoundToInt(pixelsPerMm)), tilePixels=cell*5;
                _ecgPaperGrid = new Texture2D(tilePixels,tilePixels,TextureFormat.RGBA32,false)
                    { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat };
                var pixels = new Color32[tilePixels*tilePixels];
                for (int y=0; y<tilePixels; y++)
                for (int x=0; x<tilePixels; x++)
                    pixels[y*tilePixels+x] = x==0 || y==0 ? StripMajorRule : x%cell==0 || y%cell==0 ? StripMinorRule : StripStock;
                _ecgPaperGrid.SetPixels32(pixels);
                _ecgPaperGrid.Apply(false,false);
            }
            float period = millimeter * 5;
            GUI.DrawTextureWithTexCoords(rect,_ecgPaperGrid,
                new Rect(0,-rect.height/(2*period),rect.width/period,rect.height/period));
        }

        private void ReleaseReviewStripTextures()
        {
            if (_ecgPaperGrid != null) UnityEngine.Object.Destroy(_ecgPaperGrid);
            _reviewSingleLead?.Dispose();
            foreach (var texture in _reviewTwelveLeads) texture?.Dispose();
        }
    }
}
