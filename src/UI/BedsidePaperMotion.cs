using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private sealed class FilingSlip
        {
            internal ChartFilingKind Kind;
            internal Vector2 Source;
            internal CareStrip Strip;
            internal double[] OtherEcg;
            internal int SentinelTab;
            internal bool Printed;
            internal bool ExamPageCue;
            internal bool TwelveLead => Strip?.Kind == CareStripKind.TwelveLead;
            internal bool MonitorStrip => Strip?.Kind == CareStripKind.Monitor;
        }

        private const int SlipWidth = 196, SlipHeight = 88;
        private const float PrintEnd = .36f, FlightStart = .46f, LandTime = .96f, FilingEnd = 1.14f;
        private readonly List<FilingSlip> _waitingPapers = new List<FilingSlip>(ChartFilings.KindCount);
        private readonly Action<ChartFilingKind,int> _onChartFiling;
        private FilingSlip _movingPaper;
        private Rect? _roomExamSlip;
        private enum PaperPhase { Waiting, Feed, Flight, Landing }
        private PaperPhase _paperPhase;
        private float _paperStart;
        private double _paperCueDsp;
        private float _paperCueRequestedAt, _paperCueDeadline;
        private Texture2D _filingPaperTexture;
        private Color32[] _filingPixels;
        private bool _paperNeedsInk;
        private bool _examPagePending;

        private void ClearPaperMotion()
        {
            _waitingPapers.Clear();
            _movingPaper = null;
            _paperCueDeadline = 0;
            _examPagePending = false;
            ResetChartFilingObserver();
        }

        private bool FilingSurface => Visible && InteractiveWard && !_caseLibrary &&
            _recentReports == null && (_reviewJournal == null || _stripFromPatientFile);

        private void UpdatePaperMotion()
        {
            if (!Visible) return;
            if (!FilingSurface) { ClearPaperMotion(); return; }
            ObserveChartFilings(_onChartFiling);
            if (_movingPaper != null)
            {
                if (!PaperCueReady()) return;
                float age = Time.unscaledTime - _paperStart;
                if (age < FilingEnd)
                {
                    var phase = PhaseAt(age);
                    if (!_movingPaper.TwelveLead && phase > _paperPhase &&
                        !(phase == PaperPhase.Landing && _movingPaper.MonitorStrip))
                    {
                        _paperPhase = phase;
                        _audio.AnimationCue(phase == PaperPhase.Flight ? "doctor-paper-slide" : "doctor-paper-file");
                    }
                    return;
                }
                _movingPaper = null;
            }
            if (_waitingPapers.Count == 0) return;
            _movingPaper = _waitingPapers[0];
            _waitingPapers.RemoveAt(0);
            _paperStart = Time.unscaledTime;
            _paperPhase = _movingPaper.TwelveLead ? PaperPhase.Waiting : PaperPhase.Feed;
            _paperNeedsInk = true;
            if (_movingPaper.Printed && !_movingPaper.TwelveLead) _audio.AnimationCue("doctor-paper-print");
        }

        private static PaperPhase PhaseAt(float age) =>
            age >= LandTime ? PaperPhase.Landing : age >= FlightStart ? PaperPhase.Flight : PaperPhase.Feed;

        private bool WaitForPaperCue(PaperPhase phase)
        {
            if (phase <= _paperPhase) return false;
            _paperPhase = phase;
            if (AudioListener.volume <= 0) return false;
            if (phase == PaperPhase.Flight)
            {
                _audio.AnimationCue("doctor-paper-slide");
                return false;
            }
            double dsp = AudioSettings.dspTime;
            if (!_audio.TryAnimationCue(phase == PaperPhase.Feed ? "doctor-paper-print" : "doctor-paper-file"))
                return false;
            AudioSettings.GetDSPBufferSize(out int samples,out _);
            int rate = AudioSettings.outputSampleRate;
            if (samples <= 0 || rate <= 0) return false;
            // Keep the edge one mixer block behind submission. With a stalled mixer,
            // allow the visual to continue after two native blocks of real time.
            _paperCueDsp = dsp;
            _paperCueRequestedAt = Time.unscaledTime;
            _paperCueDeadline = _paperCueRequestedAt + 2f*samples/rate;
            return true;
        }

        private bool PaperCueReady()
        {
            if (_paperCueDeadline == 0) return true;
            float now = Time.unscaledTime;
            if (AudioSettings.dspTime == _paperCueDsp && now < _paperCueDeadline &&
                !_audio.Muted && !_audio.Suspended && AudioListener.volume > 0) return false;
            // A slow render can miss the rest of a phase. Keep the pose that
            // requested the sound until it has had a chance to be painted.
            _paperStart += now - _paperCueRequestedAt;
            _paperCueDeadline = 0;
            return true;
        }

        private bool ShowsFilingSlip(ChartFilingKind kind) => kind switch
        {
            ChartFilingKind.Exam => _examPagePending,
            ChartFilingKind.History => _sentinelOpen && !HasSentinelProcedure,
            ChartFilingKind.Ecg or ChartFilingKind.Diagnosis or ChartFilingKind.Laboratory or
                ChartFilingKind.Imaging or ChartFilingKind.Handover => true,
            _ => false
        };

        private void QueuePaper(ChartFilingKind kind,int count)
        {
            // Findings still enter the journal immediately. Major results and completed forms also get a moving sheet.
            if (!ShowsFilingSlip(kind) || Workflow && WorkFlag(QuietPaper)) return;
            FilingSlip slip = null;
            foreach (var pending in _waitingPapers)
                if (pending.Kind == kind) { slip = pending; break; }
            if (slip == null)
            {
                slip = new FilingSlip { Kind = kind };
                _waitingPapers.Add(slip);
            }
            if (kind == ChartFilingKind.Exam)
            {
                slip.ExamPageCue = true;
                _examPagePending = false;
            }
            // A machine can finish while the doctor is reading the patient's file.
            slip.Printed = kind is ChartFilingKind.Laboratory or ChartFilingKind.Imaging;
            slip.Source = slip.Printed ? PaperAnchor(ProjectWardArt(DiagnosticsArt),.56f,.56f) : FilingSource(kind);
            slip.SentinelTab = _chartPage;
            if (kind != ChartFilingKind.Ecg) return;
            if (_sentinelOpen && !HasSentinelProcedure)
            {
                slip.OtherEcg = DoctorSentinel.SharedMorningStrip();
                slip.SentinelTab = 2; // The consented morning recording belongs to Mara's referral.
                return;
            }
            var journal = HasSentinelProcedure ? _sentinel.Procedure.Monitor.CareJournal : _session.CareJournal;
            for (int i=journal.Strips.Count-1; i>=0; i--)
            {
                if (journal.Strips[i].Kind == CareStripKind.BeforeShock) continue;
                slip.Strip = journal.Strips[i];
                slip.Printed = slip.Strip.Kind is CareStripKind.Monitor or CareStripKind.TwelveLead;
                if (slip.Strip.Kind == CareStripKind.ReferringClinic)
                    slip.Source = new Vector2(603,369);
                break;
            }
        }

        private static Vector2 PaperAnchor(Rect bounds,float x,float y) =>
            new Vector2(bounds.x + x*bounds.width,bounds.y + y*bounds.height);

        private Vector2 FilingSource(ChartFilingKind kind)
        {
            if (_sentinelOpen && !HasSentinelProcedure)
                return new Vector2(Mathf.Clamp(_pointer.x,160,1100),Mathf.Clamp(_pointer.y,200,530));
            if (_wardChartOpen && kind != ChartFilingKind.Ecg)
                return PaperAnchor(WardChartPaper,.43f,.72f);
            switch (kind)
            {
                case ChartFilingKind.Ecg: return PaperAnchor(ActiveMonitorBounds,.57f,.91f);
                default:
                    var site = _selectedPart == BodyPart.None ? BodyPart.Chest : _selectedPart;
                    return TryProjectPatientSite(site,out var anchor) ? anchor : PaperAnchor(UprightPatientArea,.5f,.43f);
            }
        }

        private Vector2 FilingDestination()
        {
            if (_sentinelOpen && !HasSentinelProcedure)
                return _morningFileOpen ? new Vector2(1024,113) :
                    new Vector2(228+405*(_movingPaper?.SentinelTab ?? _chartPage),100);
            if (_wardChartOpen || _stripFromPatientFile) return PaperAnchor(WardChartPaper,.82f,.15f);
            return PaperAnchor(ProjectWardArt(ChartArt),.57f,.44f);
        }

        private static Rect MovingPaperBounds(Vector2 start,Vector2 end,float age,out float revealed,
            float approachLimit = 1f)
        {
            float travel = Mathf.Clamp01((age-FlightStart)/(LandTime-FlightStart));
            travel = travel*travel*(3-2*travel);
            travel = Mathf.Min(travel,approachLimit);
            float scale = 1f-.86f*travel;
            float width = SlipWidth*scale, height = SlipHeight*scale;
            float middleX = start.x + (end.x-start.x)*travel;
            float top = start.y+(end.y-height*.5f-start.y)*travel - 70f*4f*travel*(1-travel);
            revealed = Mathf.Clamp01(age/PrintEnd);
            if (approachLimit == 1f && age > LandTime) revealed = 1-Mathf.Clamp01((age-LandTime)/(FilingEnd-LandTime));
            return new Rect(middleX-width*.5f,top,width,height*revealed);
        }

        private Rect? DrawPaperMotion()
        {
            if (_movingPaper == null || !FilingSurface) return null;
            bool twelveLead = _movingPaper.TwelveLead && Event.current.type == EventType.Repaint;
            bool monitorStrip = _movingPaper.MonitorStrip && Event.current.type == EventType.Repaint;
            bool mixing = (twelveLead || monitorStrip) && !PaperCueReady();
            float age = (mixing ? _paperCueRequestedAt : Time.unscaledTime)-_paperStart;
            if (age < 0 || age >= FilingEnd) return null;
            var destination = FilingDestination();
            // Keep the monitor strip clear of the clipboard while its landing cue enters the mix.
            float approachLimit = twelveLead ? .99f : monitorStrip ? .90f : 1f;
            Rect rect = MovingPaperBounds(_movingPaper.Source,destination,age,out float revealed,
                age < LandTime ? approachLimit : 1f);
            if (rect.height < 1) return null;
            if (_paperNeedsInk) InkFilingSlip(_movingPaper);
            if ((twelveLead || monitorStrip && age >= LandTime) && (mixing || WaitForPaperCue(PhaseAt(age))))
            {
                if (_paperPhase == PaperPhase.Feed) return null;
                rect = MovingPaperBounds(_movingPaper.Source,destination,age,out revealed,approachLimit);
            }
            Color tint = GUI.color;
            GUI.color = Color.white;
            Fill(new Rect(rect.x+2,rect.y+2,rect.width,rect.height),new Color(.12f,.10f,.09f,.40f));
            // The leading edge moves down from the slot, revealing the lower edge of the printed sheet first.
            GUI.DrawTextureWithTexCoords(rect,_filingPaperTexture,new Rect(0,0,1,revealed));
            if (_movingPaper.ExamPageCue && Event.current.type == EventType.Repaint)
            {
                _movingPaper.ExamPageCue = false;
                _audio.EquipmentCue(ClinicEventKind.ExamCompleted);
            }
            if (age < FlightStart && _movingPaper.Kind == ChartFilingKind.Ecg && !_sentinelOpen &&
                _movingPaper.Strip?.Kind != CareStripKind.ReferringClinic)
                Fill(new Rect(rect.x-3,_movingPaper.Source.y-2,rect.width+6,3),StripInk);
            GUI.color = tint;
            return rect;
        }

        private void InkFilingSlip(FilingSlip slip)
        {
            _paperNeedsInk = false;
            _filingPixels ??= new Color32[SlipWidth*SlipHeight];
            _filingPaperTexture ??= new Texture2D(SlipWidth,SlipHeight,TextureFormat.RGBA32,false)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            bool ecg = slip.Kind == ChartFilingKind.Ecg;
            Color32 form = PaperColor(246,241,219), ruling = PaperColor(188,191,177);
            for (int y=0; y<SlipHeight; y++)
            for (int x=0; x<SlipWidth; x++)
            {
                Color32 color = form;
                if (ecg)
                    color = x%20==0 || y%20==0 ? StripMajorRule : x%4==0 || y%4==0 ? StripMinorRule : StripStock;
                else if (x > 11 && x < SlipWidth-10 && y%13 == 0) color = ruling;
                _filingPixels[y*SlipWidth+x] = color;
            }
            if (ecg)
            {
                var samples = slip.Strip?.ReadSamples() ?? slip.OtherEcg;
                if (samples != null && samples.Length > 1)
                {
                    int count = slip.Strip?.TwelveLead == true ? CareStrip.LeadCount : 1;
                    for (int i=0; i<count; i++) InkFilingLead(samples,i,count);
                }
            }
            else
            {
                // Letterhead, ruled handwritten entries and a signed check on the lower corner.
                InkBar(12,72,44,4); InkBar(12,59,78,2); InkBar(12,46,105,2);
                InkBar(12,33,61,2); InkBar(12,20,82,2);
                for (int i=0; i<5; i++) InkBar(151+i,20-i,1,2);
                for (int i=0; i<13; i++) InkBar(156+i,16+i,1,2);
            }
            _filingPaperTexture.SetPixels32(_filingPixels);
            _filingPaperTexture.Apply(false,false);
        }

        private void InkBar(int x,int y,int width,int height)
        {
            for (int row=y; row<y+height; row++)
            for (int col=x; col<x+width; col++) _filingPixels[row*SlipWidth+col] = StripInk;
        }

        private void InkFilingLead(double[] samples,int lead,int leadCount)
        {
            int length = samples.Length/leadCount;
            int width = leadCount == 1 ? SlipWidth-8 : (SlipWidth-8)/4;
            int height = leadCount == 1 ? SlipHeight-16 : (SlipHeight-10)/3;
            int left = 4+lead/3*width, baseline = SlipHeight-5-(lead%3*height+height/2);
            int lastX = -1,lastY = 0;
            for (int i=0; i<length; i++)
            {
                double value = samples[lead*length+i];
                if (double.IsNaN(value) || double.IsInfinity(value)) { lastX=-1; continue; }
                int x = left+i*(width-2)/(length-1);
                int y = baseline+Mathf.RoundToInt(Mathf.Clamp((float)value,-1,1)*(height*.43f));
                if (lastX >= 0)
                {
                    int steps = Math.Max(1,Math.Max(x-lastX,Math.Abs(y-lastY)));
                    for (int n=0; n<=steps; n++)
                        _filingPixels[(lastY+(y-lastY)*n/steps)*SlipWidth+lastX+(x-lastX)*n/steps] = StripInk;
                }
                lastX=x; lastY=y;
            }
        }
    }
}
