using System;
using System.Globalization;
using UnityEngine;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;

namespace ProbablyStolenDoctor.UI
{
    /// <summary>Self-contained IMGUI practice bedside. The host owns visibility and game-pause detection.</summary>
    public sealed partial class BedsideView : IDisposable
    {
        private const float Width = 1280f;
        private const float Height = 744f;
        private static readonly Color Background = new Color(.105f, .095f, .105f, 1f);
        private static readonly Color Panel = new Color(.18f, .175f, .18f, 1f);
        private static readonly Color Grid = new Color(.19f, .23f, .22f, 1f);
        private static readonly Color MonitorGlass = new Color(.08f, .105f, .10f, 1f);
        private static readonly Color MonitorGrid = new Color(.12f, .155f, .143f, 1f);
        private static readonly Color Ink = new Color(.98f, .97f, .93f, 1f);
        private static readonly Color MutedInk = new Color(.83f, .86f, .83f, 1f);
        private static readonly Color EcgInk = new Color(.67f, .88f, .59f, 1f);
        private static readonly Color PlethInk = new Color(.52f, .79f, .88f, 1f);
        private static readonly Color ArterialInk = new Color(.93f, .58f, .52f, 1f);
        private static readonly Color CapnographyInk = new Color(1f, .75f, .35f, 1f);
        private static readonly Color CuffInk = new Color(.80f, .74f, .93f, 1f);
        private static readonly Color TemperatureInk = new Color(.92f, .86f, .74f, 1f);
        private static readonly Color WarningInk = new Color(1f, .75f, .35f, 1f);
        private static readonly Color BedsideHighlightInk = new Color(1f,.86f,.20f,1f);
        private static readonly Color DangerInk = new Color(1f, .52f, .40f, 1f);
        private enum MonitorChannel { Neutral, Ecg, Pleth, Arterial, Capnography, Cuff, Temperature }
        private const int TraceSamples = 6 * ClinicSession.WaveformSampleRate;
        private const int MonitorTraceWidth = 433, EcgTraceHeight = 36, PlethTraceHeight = 18;
        private const int AuxiliaryTraceWidth = 212, AuxiliaryTraceHeight = 29;
        private readonly double[] _ecg = new double[TraceSamples];
        private readonly double[] _pleth = new double[TraceSamples];
        private readonly WaveformTexture _ecgTrace = WaveformTexture.FineSweep(EcgInk, MonitorTraceWidth * 2, EcgTraceHeight * 2);
        private readonly WaveformTexture _plethTrace = WaveformTexture.Live(PlethInk, true, MonitorTraceWidth, PlethTraceHeight);
        private float _canvasScale;
        private double _lastTraceSampleTime;
        private (bool Ecg, bool Pleth, bool Arterial, bool Capnography) _traceChannels;
        private ClinicSession _traceSession;
        private readonly BedsideAudio _audio;
        private bool _recordsDeskAudio;
        private readonly PatientScene _scene;
        private ClinicSession _session;
        private GUIStyle _title, _label, _small, _powerSummary, _number, _button, _disabledButton, _warning, _danger, _lessonVoice;
        private GUIStyle _readyHandover, _statusLine, _phaseLine, _headerAlert, _monitorCaption, _monitorNote, _monitorWarning, _monitorUrgent, _thoughtVoice;
        private (GUIStyle Label, GUIStyle CompactLabel, GUIStyle Number)[] _monitorStyles;
        private readonly GUIContent _statusCaption = new GUIContent(), _headerAlertCaption = new GUIContent();
        private readonly GUIContent _handoverCaption = new GUIContent();
        private readonly GUIContent _buttonCaption = new GUIContent();
        private readonly BedsideTypography _typography = new BedsideTypography();
        private bool _ownsFont;
        private bool _compact;
        private static readonly Color Edge = new Color(.37f, .36f, .34f, 1f);
        private Font _font;
        private bool _chinese;
        private string _locale;
        private string _hoverReason, _witnessAccount, _calendarAccount;
        private ClinicalAction? _suggestedAction;
        private double _feedbackUntil;
        private Vector2 _pointer;
        private bool _stylesReady, _disposed, _confirmReset, _pausedBeforeReset;
        private bool _hasTitlePracticePatient;
        private int _patientSeed = SuddenCollapsePracticeSeed, _pendingPatientSeed = SuddenCollapsePracticeSeed;
        private int _admissionTier = 1;
        private double _uiRefresh;
        private bool _observedCritical, _chaseWatchActive;
        private string _complaint = "", _pulseFinding = "", _aedAdvice = "";
        private string _clinicalAlert = "", _technicalAlert = "", _feedback = "", _phase = "";
        private string _hr = "--", _pulse = "--", _spo2 = "--", _bp = "--";
        private string _bpAge = "";
        private bool _showingProcedureResult;
        private string _clock = "00:00", _instruction = "";
        private string _phaseAndClock = "", _patientCaption = "";
        private Func<int, int, bool> _settleVisit;
        private bool _receiptPosted;
        private float _nextSettlementAttempt;
        private string _receipt = "", _attendant = "";
        private readonly GUIContent _patientA = new GUIContent("Patient A", "Open the first practice case.");
        private readonly GUIContent _patientB = new GUIContent("Patient B", "Open the second practice case.");
        private readonly GUIContent _close = new GUIContent("Close [Ctrl+F7]");
        private readonly GUIContent _admit = new GUIContent("Admit patient");
        private readonly GUIContent _admitManikin = new GUIContent();
        private readonly GUIContent _assess = new GUIContent("Check pulse");
        private readonly GUIContent _attachEcg = new GUIContent("Attach ECG");
        private readonly GUIContent _attachOx = new GUIContent("Attach oximeter");
        private readonly GUIContent _cuff = new GUIContent("Measure cuff BP");
        private readonly GUIContent _startCpr = new GUIContent("Start CPR");
        private readonly GUIContent _stopCpr = new GUIContent("Stop CPR");
        private readonly GUIContent _airway = new GUIContent("Support airway");
        private readonly GUIContent _handover = new GUIContent("Hand over to Medbay");
        private readonly GUIContent _manikinHandover = new GUIContent("Hand over to Silva");
        private readonly GUIContent _connections = new GUIContent("Check connections");
        private readonly GUIContent _yesReset = new GUIContent("Reset this patient");
        private readonly GUIContent _cancelReset = new GUIContent("Keep treating");

        private readonly ProcedureWindow _procedureWindow;
        private string _pressedCue;
        private int _pressedSequence, _pressedMotors;
        private ClinicSession _pressedMonitor;
        private bool _replaying, _replayHeld;
        private Rect _replayPressRect;
        private string _replayPressLabel;
        private bool _visible, _paused, _hostPaused;
        private int _backFrame = -1;
        private int _lastClosedFrame = -1;
        public bool Visible
        {
            get { return _visible; }
            set
            {
                if (_visible && !value)
                {
                    ReleaseEnergyDial();
                    _lastClosedFrame = Time.frameCount;
                    _caseLibrary = false;
                    if (_confirmReset) { _confirmReset = false; Paused = _pausedBeforeReset; }
                    CloseHandbook(false);
                    CancelLocalProcedure();
                    _session?.CancelBodyExam();
                    _audio?.SetSuspended(true);
                    _reviewJournal = null;
                    _recentReports = null;
                    _archivedInvoice = null;
                    _reviewInvoice = false;
                    _stripFromPatientFile = false;
                    _chaseReferralOpen = false;
                    _emptyBedNotice = null;
                    _showReferralUnlock = false;
                    if (VacantPreferences) _workArea=WorkArea.Site;
                    if (_sentinelOpen) { _sentinel?.Abort(); _sentinelOpen = _confirmAbort = false; }
                }
                if (value != _visible) ClearPaperMotion();
                _visible = value;
            }
        }
        public bool HasDayOneVisit { get { return _settleVisit != null; } }
        public bool Paused
        {
            get { return _paused; }
            set { if (value && !_paused) CancelLocalProcedure(); _paused = value; }
        }

        private void CancelLocalProcedure()
        {
            _pendingPlaytestPressure = null;
            CloseQuickCare();
            CloseChestPadPlacement();
            _replayHeld = false;
            _replayPressLabel = null;
            _criticalOpen = false;
            _diagnosisOpen = false;
            CloseWardChart();
            _wardKitOpen = false;
            _trayOpen = false;
            _compressorOpen = false;
            _procedureWindow.ReleasePointer();
            _procedureWindow.ClearFastening();
            if (_session != null && _session.ActiveProcedure != null) _session.CancelProcedure();
        }

        internal bool OwnsBack(int frame)
        {
            return !_disposed && (Visible || _backFrame == frame);
        }

        internal bool OwnsSpace(int frame)
        {
            return !_disposed && (Visible || _lastClosedFrame == frame);
        }

        internal void CloseFromShortcut(int frame)
        {
            if (HasSentinelProcedure) TryHandleBack(frame);
            else if (Visible)
            {
                TrackPress(true);
                Visible = false;
                FinishPress();
            }
        }

        // IMGUI, the native back binding and the shop's cancel handler can all
        // observe the same press. Keep ownership through the frame that closed us.
        internal bool TryHandleBack(int frame)
        {
            if (!OwnsBack(frame)) return false;
            if (_backFrame == frame) return true;
            _backFrame = frame;
            if (TitleCompositionHandlesBack(frame)) return true;
            TrackPress(true,_wardChartOpen || CareReviewOpen ? BedsideAudio.PaperTouch : BedsideAudio.DeviceSwitch);
            if (_caseLibrary)
            {
                if (_confirmReset) { _confirmReset = false; Paused = _pausedBeforeReset; }
                else if (_libraryPage != PracticeShortcutsPage) BackFromPracticeCatalogue();
                else Visible = false;
            }
            else if (_handbookOpen) CloseHandbook();
            else if (CareReviewOpen) CloseCareReview();
            else if (_chaseReferralOpen) _chaseReferralOpen = false;
            else if (_sentinelOpen) CloseSentinel();
            else if (_chestPadsOpen) { CloseChestPadPlacement(); RefreshText(); }
            else if (QuickCareOpen) CloseQuickCare();
            else if (FailedCriticalDrill) EndCriticalDrill(returnToRack:true);
            else if (_session != null && _session.ActiveProcedure != null) CancelLocalProcedure();
            else if (_criticalOpen) _criticalOpen = false;
            else if (_trayOpen) { _trayOpen = false; _traySelection = null; }
            else if (_compressorOpen) _compressorOpen = false;
            else if (_defibOpen)
            {
                if (_manualShockConfirmation)
                {
                    _manualShockConfirmation = false;
                    _audio.AnimationCue(BedsideAudio.DeviceSwitch);
                }
                else { ReleaseEnergyDial(); _defibOpen = false; }
                RefreshText();
            }
            else if (CloseAccessoryFace()) { }
            else if (_diagnosisOpen) _diagnosisOpen = false;
            else if (_bodyExamListOpen) _bodyExamListOpen = false;
            else if (_wardChartOpen) CloseWardChart();
            else if (_dispatchOpen) _dispatchOpen=false;
            else if (_wardKitOpen) _wardKitOpen = false;
            else if (VacantPreferences) _workArea=_workArea==WorkArea.Shortcuts ? WorkArea.Preferences : WorkArea.Site;
            else if (Workflow && _workArea == WorkArea.Rescue) ResumeWork();
            else if (Workflow && _workArea != WorkArea.Site) ChooseArea(WorkArea.Site);
            else if (_sittingAtBedside && _session.View.Stage != ClinicStage.DiedPeacefully) _sittingAtBedside = false;
            else Visible = false;
            FinishPress();
            return true;
        }

        public BedsideView(string modDirectory = null)
        {
            _audio = new BedsideAudio(modDirectory);
            _procedureWindow = new ProcedureWindow(_audio.AnimationCue,_audio.MoveProcedure);
            _scene = new PatientScene();
            _onChartFiling = QueuePaper;
            RefreshLocalizedCaptions();
            NewPatient(100);
        }

        public void StartDayOneVisit(Func<int, int, bool> settle, int seed = 100, string visitorSprite = null, string witnessAccount = null, int referralTier = 0)
            => StartDayOneVisit(settle,seed,visitorSprite,witnessAccount,referralTier,false);

        internal void StartDayOneVisit(Func<int, int, bool> settle, int seed, string visitorSprite,
            string witnessAccount, int referralTier, bool doubleDiseaseComplications, string calendarAccount = null)
        {
            if (settle == null) throw new ArgumentNullException("settle");
            if (HasSilvaVisit) return;
            if (HasCriticalDrill) EndCriticalDrill();
            if (!HasDayOneVisit)
            {
                _settleVisit = settle;
                _admissionTier = referralTier > 0 ? referralTier : DoctorRack.Tier;
                _witnessAccount = String.IsNullOrEmpty(witnessAccount) ? ClinicSession.ReferralHistory(seed, _admissionTier) : witnessAccount;
                _calendarAccount = calendarAccount;
                _receiptPosted = false;
                _nextSettlementAttempt = 0;
                _shopContext = true;
                NewPatient(seed,doubleDiseaseComplications);
                _session.RequireLimbDressingStock();
                _session.HandoverStock = key => key == "heparin" ? (ExtraMedicineLots(key)?.Count ?? 0) > 0 : HasStock(key);
                _scene.SetVisitorSprite(visitorSprite);
                ReadEquipment();
                _session.TryAction(ClinicalAction.Admit);
                RefreshText();
            }
            Visible = true;
        }

        public void EndDayOneVisit() { EndDayOneVisit(resetChart: true); }

        private void EndDayOneVisit(bool resetChart)
        {
            if (!HasDayOneVisit) return;
            _settleVisit = null;
            _calendarAccount = null;
            _receiptPosted = false;
            Visible = false;
            if (resetChart) NewPatient(100);
        }

        private void SettleCompletedVisit()
        {
            if (!HasDayOneVisit || _receiptPosted || !_session.View.SettlementReady ||
                Time.unscaledTime < _nextSettlementAttempt) return;
            _nextSettlementAttempt = Time.unscaledTime + 1f;
            // The shop owns the durable once-only receipt. A transient shop transition
            // may defer posting, so retain the terminal result until acknowledged.
            _receiptPosted = _settleVisit(_session.View.FeeCredits, _session.View.SatisfactionScore);
            RefreshText();
        }

        internal VisitDisposition Disposition { get { return _session.Disposition; } }
        internal bool AssessmentOnlyHandover => _session.AssessmentOnlyHandover;
        internal ExposureBadgeHandoff RecordedExposureBadge => _session.OneNameBadgeRecord;

        private bool PatientCanAdvance => (!_shopContext && Visible && !_caseLibrary || HasCriticalDrill && Visible || HasDayOneVisit ||
            HasSilvaVisit && (Visible || !IsLesson)) && !Paused && !_hostPaused && !_confirmReset && InputAvailable;
        private bool SentinelCanAdvance => Visible && !_hostPaused && !Paused && !_confirmAbort && InputAvailable;

        public void Update(float dt, bool hostPaused = false)
        {
            if (_disposed || _session == null) return;
            _hostPaused = hostPaused;
            if (Visible)
            {
                _scene.UseUpright = InteractiveWard;
                SelectWardInterior();
                Rect viewport = PatientViewport, crop = PatientProjection;
                _scene.ViewportAspect = viewport.width*crop.height/(viewport.height*crop.width);
            }
            if (_sentinelOpen && _sentinel != null)
            {
                if (!_sentinel.Current || HasDayOneVisit || HasSilvaVisit || HasCriticalDrill) ClearSentinel();
                else if (SentinelCanAdvance) _sentinel.Advance(dt);
                if (HasSentinelProcedure)
                {
                    var monitor=_sentinel.Procedure.Monitor;
                    if (!InputAvailable) monitor.CancelBodyExam();
                    bool running=SentinelCanAdvance;
                    PrepareSentinelPatient(_sentinel.Procedure);
                    _scene.Update(monitor.View,100,true,cuffSite:monitor.ActiveCuffSite);
                    if (Visible) RefreshWaveforms(monitor);
                    UpdateBedsideAudio(monitor,running,patientThreat:false);
                    UpdatePaperMotion();
                    return;
                }
            }
            if (Application.isFocused || _pendingPlaytestPressure != _session.ActiveProcedure)
                _pendingPlaytestPressure = null;
            // Losing focus stops the clock and drops gestures, never the passive
            // page the player was reading. Confirmations require a fresh click.
            if (!InputAvailable && _session.ActiveProcedure is { UsesWrap: true } wrap)
            {
                // A graft is spent only on fastening. Closing its window here would
                // discard every turn, unlike a cloth roll with saved layers.
                _replayHeld = false; _replayPressLabel = null;
                _procedureWindow.ReleasePointer();
                _procedureWindow.ClearFastening();
                wrap.DropWrapGrip();
            }
            else if (hostPaused) CancelLocalProcedure();
            else if (!InputAvailable && (_pendingPlaytestPressure == null || _replayHeld))
            {
                if (Workflow && _session.ActiveProcedure == null && !_replayHeld)
                {
                    ReleaseEnergyDial();
                    _defibPadSelected = _defibPadPressed = 0;
                    _defibPadDragging = _manualShockConfirmation = _confirmEcmoWithdrawal = false;
                    _quickConfirmExtra = null;
                }
                else CancelLocalProcedure();
            }
            if (!InputAvailable) _session.CancelBodyExam();
            if (_locale != Texts.Locale) { _stylesReady = false; RefreshLocalizedCaptions(); RefreshText(); }
            // Closing the overlay does not stop a patient. Game pause/focus loss is handled by the host and this guard.
            bool advancing = PatientCanAdvance && dt > 0f;
            if (Time.unscaledTime >= _nextKitPoll && (Visible || HasDayOneVisit))
            {
                _nextKitPoll = Time.unscaledTime + .5f;
                ReadEquipment();
            }
            if (Application.isFocused && Input.GetKeyDown(KeyCode.Space)) TapCompression();
            bool defibPadsWereAttached = DefibPadsAttached;
            if (_session.ChaseDispatch)
                _session.SetPulseReviewAccess(Visible && advancing && ControlsAvailable && !_handbookOpen && !_caseLibrary && !_chaseReferralOpen &&
                    !CareReviewOpen && !_wardChartOpen && !_defibOpen && !_chestPadsOpen && !_compressorOpen && !_criticalOpen && !_trayOpen &&
                    _quickPanel == QuickPanel.None && !_diagnosisOpen && _accessoryFace == AccessoryFace.None);
            if (advancing)
            {
                double previousPrint = _session.PrintedAt;
                AdvancePoweredCare(dt);
                AdvanceDevices();
                SaveBodyExam();
                ShowCompletedTwelveLead(previousPrint);
            }
            FinishCriticalDrill();
            if (_session.ActiveProcedure == null) _procedureWindow.ReleasePointer();
            else if (Visible && !_replayHeld && _procedureWindow.RecoverPointerRelease(_session)) ShowProcedureResult();
            if (Visible)
            {
                BodyPart activeCuff = _session.ActiveCuffSite;
                BodyPart cuffSite = activeCuff != BodyPart.None ? activeCuff : _fitted[2] ? _cuffWrappedAt : BodyPart.None;
                _scene.Update(_session.View, _patientSeed, !_shopContext || HasCriticalDrill || HasDayOneVisit || HasSilvaVisit,
                    VisualPadProgress(1),VisualPadProgress(2),cuffSite,_session.VisibleLimbLoss,_session.VisibleStumpDressed,
                    WardDefibSocket,ventilatorRunning:_session.VentilatorRunning);
            }
            SettleCompletedVisit();
            if (_padContactPending && DefibPadsAttached)
            {
                _padContactPending = false;
                if (Visible) _audio.EquipmentCue(ClinicEventKind.PadsSeated);
            }
            UpdateBedsideAudio(_session,Visible && advancing,!IsLesson && IsObservedLifeThreat(_session));
            if (Visible && advancing && !defibPadsWereAttached && DefibPadsAttached)
            {
                CloseChestPadPlacement(padsConnected:true);
            }
            _uiRefresh -= dt;
            // The live strip advances with acquired samples, including on high-refresh displays.
            if (Visible) RefreshWaveforms(_session);
            UpdatePaperMotion();
            if (_uiRefresh <= 0 || defibPadsWereAttached != DefibPadsAttached ||
                _session.ChaseDispatch && _chaseWatchActive != (_session.ChaseObservationRemaining > 0))
            {
                RefreshText();
                _uiRefresh = .2;
            }
        }

        private void UpdateBedsideAudio(ClinicSession monitor, bool running, bool patientThreat)
        {
            bool readingSentinelFile = Visible && _sentinelOpen && !HasSentinelProcedure && !Paused &&
                !_hostPaused && !_confirmAbort && InputAvailable;
            if (readingSentinelFile && !_recordsDeskAudio) _audio.Stop(keepOneShots:true);
            _recordsDeskAudio = readingSentinelFile;
            _audio.SetSuspended(!running && !readingSentinelFile);
            _audio.ExpireProcedureMotion();
            _audio.SetCuffMeasuring(running && monitor.View.CuffMeasuring);
            PresentClinicalEvents(monitor,running);
            FollowBodyExamSound(monitor,running);
            if (readingSentinelFile)
            {
                _audio.FollowPoweredEquipment(false,false,false,0);
                return;
            }
            // The patient-only cue can clear while the bedside is hidden or muted.
            _audio.FollowMonitorAlarms(monitor,patientThreat);
            if (running)
                _audio.FollowPoweredEquipment(monitor.VentilatorRunning,monitor.View.PoweredCprActive,
                    monitor.View.DefibCharging,(float)monitor.View.ChargeProgress,monitor.EcmoRunning);
        }

        private void PresentClinicalEvents(ClinicSession monitor, bool running)
        {
            _audio.SelectBeatSource(monitor);
            while (monitor.DequeueEvent(out var evt))
            {
                if (monitor == _session && evt.Kind is ClinicEventKind.CuffReleased or ClinicEventKind.CuffInterrupted)
                    RefreshCuffReadout(monitor.View);
                if (!running) continue;
                if (evt.Kind == ClinicEventKind.SyringeInjected && monitor == _session)
                {
                    _injectionPatient = monitor;
                    _injectionSite = evt.Site;
                    _injectionStarted = Time.unscaledTime;
                    _audio.EquipmentCue(evt.Kind);
                }
                else if (evt.Kind == ClinicEventKind.SkinPrepared && monitor == _session)
                {
                    _skinPrepPatient = monitor;
                    _skinPrepSite = evt.Site;
                    _skinPrepStarted = Time.unscaledTime;
                    _audio.EquipmentCue(evt.Kind);
                }
                else if (evt.Kind is ClinicEventKind.EcgQrs or ClinicEventKind.OpticalBeat)
                    _audio.MonitorBeat(monitor,evt);
                else if (evt.Kind == ClinicEventKind.Disposition && monitor.View.Stage == ClinicStage.Failed)
                    _audio.Alert(true);
                else if (evt.Kind == ClinicEventKind.ExamCompleted && monitor.View.Time - evt.Time < .35 && FilingSurface)
                    _examPagePending = true;
                else if (monitor.View.Time - evt.Time < .35) _audio.EquipmentCue(evt.Kind);
            }
        }

        private void RefreshLocalizedCaptions()
        {
            _locale = Texts.Locale;
            _chinese = Texts.Chinese;
            _patientA.text = Texts.T("Sudden collapse");
            _patientB.text = Texts.T("Pump-room collapse");
            _close.text = "×";
            _close.tooltip = Texts.T("Close");
            _admit.text = Texts.T("Admit patient");
            _admitManikin.text = Texts.T("Admit manikin");
            _assess.text = Texts.T("Check pulse");
            _attachEcg.text = Texts.T("Attach ECG");
            _attachOx.text = Texts.T("Attach oximeter");
            _cuff.text = Texts.T("Measure cuff BP");
            _startCpr.text = Texts.T("Start CPR");
            _stopCpr.text = Texts.T("Stop CPR");
            _airway.text = Texts.T("Support airway");
            _handover.text = Texts.T("Hand over to Medbay");
            _manikinHandover.text = Texts.T("Hand over to Silva");
            _connections.text = Texts.T("Check connections");
            _yesReset.text = Texts.T("Start selected patient");
            _cancelReset.text = Texts.T("Keep treating");
            _patientA.tooltip = Texts.T("Open the first practice case.");
            _patientB.tooltip = Texts.T("Open the second practice case.");
        }

        private void NewPatient(int seed,bool doubleDiseaseComplications = false)
        {
            CancelLocalProcedure();
            _patientSeed = seed;
            _criticalOpen = _caseLibrary = false;
            _defibOpen = false;
            _manualShockConfirmation = false;
            ResetDefibPads();
            _criticalPage = 0; _selectedTreatment = null; _deviceNotice = "";
            _selectedPart = BodyPart.None;
            _wardHistoryReply = _wardFirstAidReply = null;
            _wardCarePage = 0;
            ClearBodyExamReport();
            _scene.SetVisitorSprite(null);
            ClearDeviceRecord();
            if (HasSilvaVisit) _session = ClinicSession.CreateSilva(_silvaVisit);
            else if (HasDayOneVisit) _session = ClinicSession.CreateReferral(seed, _admissionTier,doubleDiseaseComplications);
            else if (ClinicSession.IsGrateSeed(seed) || seed == ClinicSession.RevolutionWoundSeed)
                _session = ClinicSession.CreateReferral(seed,1);
            else if (CriticalCatalog.IndexForSeed(seed) >= 0)
            {
                _practiceManual = true;
                _session = ClinicSession.CreateReferral(seed,CriticalCatalog.Tier(CriticalCatalog.IndexForSeed(seed)));
            }
            else if (seed == TraumaPracticeSeed) _session = ClinicSession.CreateTraumaPractice();
            else if (seed == DislocationPracticeSeed) _session = ClinicSession.CreateDislocationPractice();
            else if (ClinicSession.MedicalCaseForSeed(seed) != MedicalCase.None)
                _session = ClinicSession.CreateReferral(seed,ClinicSession.CardiovascularIndex(seed)>=0 ?
                    ClinicSession.CardiovascularGrade(ClinicSession.CardiovascularIndex(seed)) : ClinicSession.IsPulmonaryTransferSeed(seed) ? 4 :
                    ClinicSession.MedicalCaseForSeed(seed) == MedicalCase.Stroke ? 3 :
                    ClinicSession.IsUrgentComplaintSeed(seed) ? 2 : 1);
            else _session = ClinicSession.CreatePractice(seed);
            if (!HasDayOneVisit && !HasSilvaVisit)
            {
                for (int i=1;i<=3;i++)
                    if (seed==CriticalCatalog.Seed(912000+i,CriticalCatalog.GateCrossfire)) _session.BindBleed(i);
                if (seed==CriticalCatalog.Seed(912004,18)) _session.BindBleed(3);
            }
            _receiptSummary=null;
            ClearPaperMotion();
            _injuriesOnChart = _session.VisibleInjury;
            Paused = false;
            _confirmReset = false;
            _uiRefresh = _feedbackUntil = 0;
            _audio.Stop();
            ReadEquipment();
            RefreshWaveforms(_session);
            RefreshText();
        }

        internal void OpenTitlePractice()
        {
            if (_shopContext || Visible) return;
            ResetPracticeIndex();
            _libraryPage = PracticeShortcutsPage;
            _caseLibrary = true;
            Visible = true;
        }

        private void RequestPatient(int seed)
        {
            if (!_caseLibrary || _shopContext) return;
            if (_hasTitlePracticePatient && LiveCare)
            {
                _pendingPatientSeed = seed;
                _pausedBeforeReset = Paused;
                _confirmReset = true;
                Paused = true;
                return;
            }
            _hasTitlePracticePatient = true;
            NewPatient(seed);
        }

        private static bool IsObservedLifeThreat(ClinicSession session)
        {
            var v=session.View;
            // Compression noise can replace the monitor message. Keep an observed
            // absent wrist pulse visible until the session invalidates or updates it.
            if (v.Stage == ClinicStage.Active)
                return !String.IsNullOrEmpty(v.ClinicalAlert) || v.PulseFinding=="No definite pulse felt";
            if (v.Stage != ClinicStage.Recovery) return false;
            bool lowOxygen = v.OxygenSaturation.Validity == MeasurementValidity.Reliable && v.OxygenSaturation.Age <= 10 && v.OxygenSaturation.Value < 88;
            bool lowPressure = session.BedsideWarningSystolic < 80;
            return lowOxygen || lowPressure;
        }

        private bool CollapsePractice =>
            !_shopContext && _patientSeed is SuddenCollapsePracticeSeed or PumpRoomCollapsePracticeSeed;
        private const string CollapseAssessmentThought = "I'll watch their chest and check for a pulse at the wrist.";

        private void Act(ClinicalAction action)
        {
            ReadEquipment();
            if ((action == ClinicalAction.AedAnalyze || action == ClinicalAction.ChargeDefibrillator || action == ClinicalAction.Shock) &&
                !DefibPadsAttached) { _pressedCue = null; return; }
            if (!Paused && !_confirmReset && MayUse(action) && (!IsLesson || _suggestedAction == action))
            {
                BodyPart site = _selectedPart == BodyPart.LeftHand || _selectedPart == BodyPart.RightHand ? _selectedPart : BodyPart.None;
                bool accepted = action == ClinicalAction.MeasureCuff ? BeginCuff(_selectedPart) : _session.TryActionAtSite(action,site);
                if (!accepted) _pressedCue = null;
                _showingProcedureResult = false;
                _feedbackUntil = accepted ? 0 : _session.View.Time + 3;
                if (accepted && IsLesson && action == ClinicalAction.AttachEcg) _ecgAttachedAt = _session.View.Time;
                if (accepted && IsLesson && action == ClinicalAction.Shock) _defibOpen = false;
            }
            else _pressedCue = null;
            SettleCompletedVisit();
            RefreshText();
        }

        private void RefreshText()
        {
            ClinicView v = _session.View;
            string account = HasSilvaVisit ? LessonHistory : HasDayOneVisit ? _witnessAccount :
                _patientSeed == TraumaPracticeSeed || _patientSeed == DislocationPracticeSeed || _session.IsMedicalReferral || _session.IsCriticalReferral ? v.Complaint : ClinicSession.ReferralHistory(_patientSeed);
            _complaint = Texts.T(account);
            // Recovery invalidates an old wrist finding. A live circulation signal
            // satisfies that recheck without inventing a manual pulse record.
            _pulseFinding = v.PulseFinding=="Earlier finding is stale - reassess circulation" &&
                _session.MonitorPulse.HasValue ? "" : Texts.T(v.PulseFinding ?? "Pulse has not been assessed.");
            _aedAdvice = v.ManualDefibrillator || v.AedAnalyzing || v.DefibCharging || v.ChargedJoules > 0 ||
                String.IsNullOrEmpty(v.AedAdvice) || v.AedAdvice == "Not analyzed" || v.AedAdvice == "Shock delivered - resume the care cycle"
                    ? "" : Texts.T(v.AedAdvice);
            _observedCritical = IsObservedLifeThreat(_session);
            string clinicalAlert = v.ClinicalAlert;
            if (clinicalAlert=="Patient deteriorating. Recheck breathing and pulse." &&
                (_session.MonitorPulse==false || v.PulseFinding=="No definite pulse felt"))
                clinicalAlert="Absent pulse";
            if (v.Stage==ClinicStage.Active && String.IsNullOrEmpty(clinicalAlert) &&
                v.PulseFinding=="No definite pulse felt") clinicalAlert=v.PulseFinding;
            // Routine recovery guidance does not occupy the alert plate.
            if (v.Stage == ClinicStage.Recovery &&
                (String.IsNullOrEmpty(clinicalAlert) || clinicalAlert == "Continue support and observation."))
                clinicalAlert = _observedCritical ? "Oxygen saturation or blood pressure is critically low. Recheck the patient." : "";
            _clinicalAlert = Texts.T(clinicalAlert ?? "");
            _technicalAlert = Texts.T(v.TechnicalAlert ?? "");
            _feedback = Texts.T(v.ActionFeedback ?? "");
            _chaseWatchActive = _session.ChaseDispatch && _session.ChaseObservationRemaining > 0;
            string recoveryPhase = _session.ChaseDispatch
                ? (_chaseWatchActive ? "UNDER OBSERVATION" : "ACTIVE CARE")
                : (_session.UsesLimbHandover || _session.IsMedicalReferral || _session.IsCriticalReferral
                    ? "UNDER OBSERVATION" : "SUPPORTED RECOVERY");
            _phase = v.Stage == ClinicStage.AwaitingAdmission ? Texts.T("AWAITING ADMISSION") :
                v.Stage == ClinicStage.Recovery ? Texts.T(recoveryPhase) :
                v.Stage == ClinicStage.HandedOver ? Texts.T(CompletedPhase()) :
                v.Stage == ClinicStage.Failed ? Texts.T("CASE ENDED") : Texts.T("ACTIVE CARE");
            _hr = Value(v.HeartRate, "0");
            _pulse = Value(v.PulseRate, "0");
            _spo2 = Value(v.OxygenSaturation, "0");
            RefreshCuffReadout(v);
            _attendant = string.Format(CultureInfo.InvariantCulture, Texts.T(v.AttendantStatus), v.TransportAirSecondsRemaining);
            int sec = Math.Max(0, (int)v.Time);
            _clock = (sec / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (sec % 60).ToString("00", CultureInfo.InvariantCulture);
            _phaseAndClock = _phase + "   " + _clock;
            _patientCaption = HasSilvaVisit ? Texts.T("Silva’s training manikin") : HasDayOneVisit ? Texts.T("Intake summary") :
                GraftPractice ? Texts.T(GraftPracticeTitle) :
                _session.IsCriticalReferral ? Texts.T(_session.CriticalTitle) :
                _session.CardiovascularVisit ? Texts.T(ClinicSession.CardiovascularTitle(ClinicSession.CardiovascularIndex(_patientSeed))) :
                _session.PulmonaryTransferVisit ? Texts.T(ClinicSession.PulmonaryPracticeTitle) :
                _session.IsMedicalReferral ? Texts.T(MedicalPracticeName(ClinicSession.MedicalCaseForSeed(_patientSeed))) :
                Texts.T(_session.GrateVisit ? "Tank ladder" : _patientSeed == TraumaPracticeSeed ? "Freight cart accident" : _patientSeed == DislocationPracticeSeed ? "Loading dock fall" :
                    _patientSeed == SuddenCollapsePracticeSeed ? "Sudden collapse" : "Pump-room collapse");
            _suggestedAction = null;
            if (IsLesson)
            {
                _instruction = LessonHint(v);
                RefreshManikinText(v);
            }
            else if (ShowsHandoverReason && LiveCare)
            {
                _instruction = _session.BreakerCarePrompt ?? _session.DialysisCarePrompt ?? _session.CriticalCarePrompt(v.HandoverReason);
                if (_instruction == ClinicSession.ChaseEpinephrineCue && !CriticalStock(ClinicSession.EpinephrineKey))
                    _instruction = ClinicSession.ChaseSupportCue;
            }
            else if (HasDayOneVisit)
                _instruction = "";
            else if (FailedCriticalDrill)
                _instruction = "I need to finish the drill before taking this call.";
            else if (v.Stage == ClinicStage.AwaitingAdmission)
            {
                if (CollapsePractice)
                    _instruction = "I'll admit them now, watch for chest movement, and check their pulse.";
                else _instruction = InteractiveWard ? "I'll open the chart and read the arrival note before I admit them." :
                    "I'll read the arrival note beside the body chart, then admit them.";
            }
            else if (v.Stage == ClinicStage.HandedOver || v.Stage == ClinicStage.Failed)
                _instruction = "I'll look over the chart. I can choose my next case from the main menu.";
            else if (CollapsePractice && v.Stage == ClinicStage.Active)
                _instruction = CollapseAssessmentThought;
            else
                _instruction = "I should check breathing and feel for a pulse.";
            if (_silvaVisit == SilvaEncounter.Farewell) RefreshSilvaText(v);
            if (HasDayOneVisit)
            {
                int supplies = _expense?.Invoke() ?? 0;
                var settlement = ClinicInvoice.ScoredPayment(v.FeeCredits,v.SatisfactionScore,_payer,
                    _serviceBase,supplies+EquipmentCharge,_budget,_session.AssessmentOnlyHandover);
                _receipt = v.SettlementReady && !_receiptPosted ? Texts.T("Settling the bill…") :
                    _expense != null ? InvoiceBreakdown(
                        v.SettlementReady ? settlement.Fee : 0,supplies,EquipmentCharge,_budget,
                        _receiptPosted ? settlement.Paid+AidPaid(settlement.Fee,supplies) : 0) :
                    _receiptPosted ? string.Format(CultureInfo.InvariantCulture,
                    Texts.T("Patient satisfaction {0}/100   ·   Fee paid: {1} Credits"), v.SatisfactionScore, v.FeeCredits) :
                    Texts.T("The receipt shows the payment after handover.");
            }
        }

        private string CompletedPhase()
        {
            switch (_session.Disposition)
            {
                case VisitDisposition.CrewTakeover: return "CREW TOOK OVER";
                case VisitDisposition.ElectiveDeferred: return "CONSULTATION COMPLETE";
                case VisitDisposition.Discharged: return "DISCHARGED";
                default: return "HANDOVER COMPLETE";
            }
        }

        private string Suggest(ClinicalAction? action, string hint)
        {
            _suggestedAction = action;
            return Texts.T(hint);
        }

        private void RefreshCuffReadout(ClinicView view)
        {
            _bp = Value(view.Systolic,"0") + " / " + Value(view.Diastolic,"0");
            _bpAge = !view.CuffMeasuring && view.CuffStatus != null && view.CuffStatus.StartsWith("Could not measure",StringComparison.Ordinal)
                ? Texts.T(view.CuffStatus) : MeasurementNote(view.Systolic);
        }

        private static string Value(Measurement m, string format)
        {
            if (m.Validity == MeasurementValidity.NotMeasured || m.Validity == MeasurementValidity.Measuring ||
                m.Validity == MeasurementValidity.Unavailable || Double.IsNaN(m.Value)) return "--";
            return m.Value.ToString(format, CultureInfo.InvariantCulture) + (m.Validity == MeasurementValidity.Uncertain ? " ?" : "");
        }

        private static string MeasurementNote(Measurement m)
        {
            switch (m.Validity)
            {
                case MeasurementValidity.NotMeasured: return "";
                case MeasurementValidity.Measuring: return Texts.T("measurement in progress");
                case MeasurementValidity.Unavailable: return "";
                case MeasurementValidity.Uncertain: return Texts.T("uncertain signal · reassess");
                default: return m.Age < 1 ? "" : String.Format(CultureInfo.InvariantCulture, Texts.T("measured {0}s ago"), (int)m.Age);
            }
        }

        public void OnGUI()
        {
            Event e = Event.current;
            _pressedCue = null;
            // Buttons and procedure gestures consume the event before the bedside can present their results.
            EventType originalType = e.type;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && OwnsBack(Time.frameCount))
            {
                // IMGUI repeats held keys. Only a fresh physical press dismisses a layer.
                bool composing = TitleCompositionHandlesBack(Time.frameCount) && !string.IsNullOrEmpty(Input.compositionString);
                if (Input.GetKeyDown(KeyCode.Escape)) TryHandleBack(Time.frameCount);
                if (!composing)
                {
                    e.Use();
                    return;
                }
            }
            if (!Visible || _disposed || _session == null) return;
            // Space belongs to manual CPR at the bedside. Unity can send a character event
            // as well as the physical key. Neither should operate a focused GUI button.
            if (!(_caseLibrary && _titleIndex && !_confirmReset) && (e.type == EventType.KeyDown || e.type == EventType.KeyUp) &&
                (e.keyCode == KeyCode.Space || e.character == ' '))
            {
                e.Use();
                return;
            }
            EnsureStyles();
            LoadIcons();
            PrepareWorkflow();
            Matrix4x4 previous = GUI.matrix;
            Color oldColor = GUI.color;
            bool enabled = GUI.enabled;
            if (FailedCriticalDrill && (_criticalOpen || _caseLibrary || _trayOpen || _diagnosisOpen ||
                _session.ActiveProcedure != null)) CancelLocalProcedure();
            var displayedProcedure = _procedureWindow.DisplayedProcedure(_session);
            bool procedureWasOpen = displayedProcedure != null;
            bool referralWasOpen = _chaseReferralOpen && LiveCare;
            if (!LiveCare) _trayOpen = false;
            bool trayWasOpen = _trayOpen;
            bool diagnosisWasOpen = _diagnosisOpen && LiveCare;
            if (!LiveCare && _quickPanel != QuickPanel.Pins) CloseQuickCare();
            bool quickWasOpen = QuickCareOpen;
            bool criticalWasOpen = _criticalOpen;
            if (!LiveCare || _defibId == null && !IsLesson) _defibOpen = false;
            bool defibWasOpen = _defibOpen;
            if (!LiveCare) CloseChestPadPlacement();
            bool chestPadsWereOpen = _chestPadsOpen;
            if (!LiveCare || !HasCompressorDevice) _compressorOpen = false;
            bool compressorWasOpen = _compressorOpen;
            bool devicePopupWasOpen = !LessonReadyToFile && (defibWasOpen || compressorWasOpen);
            bool blockingPanel = procedureWasOpen || chestPadsWereOpen || trayWasOpen || diagnosisWasOpen ||
                criticalWasOpen || quickWasOpen || referralWasOpen;
            bool coveredWard = InteractiveWard && blockingPanel;
            bool dockOpen = WorkPanel;
            bool sentinel = _sentinelOpen && _sentinel != null && _sentinel.Current;
            bool wardChart = !sentinel && _wardChartOpen && InteractiveWard;
            bool currentReview = _reviewJournal == _session.CareJournal;
            bool currentStrip = _stripFromPatientFile && currentReview;
            bool wardReview = currentReview && InteractiveWard;
            if (_caseLibrary || (CareReviewOpen ? !wardReview : !wardChart))
                Fill(new Rect(0,0,Screen.width,Screen.height), Background);
            float scale = Mathf.Min(Screen.width / Width, Screen.height / Height);
            float left = Mathf.RoundToInt((Screen.width - Width * scale) * .5f), top = Mathf.RoundToInt((Screen.height - Height * scale) * .5f);
            _canvasScale = scale;
            _thoughtTop = 550;
            _thoughtRight = 796;
            BeginInspection(scale,left,top);
            if (_turningEnergy && (!_defibOpen || _manualShockConfirmation || !DefibPadsAttached ||
                GUIUtility.hotControl!=DialId || e.type==EventType.MouseUp)) ReleaseEnergyDial();
            _pointer = new Vector2 { x=(e.mousePosition.x-left)/scale, y=(e.mousePosition.y-top)/scale };
            _hoverReason = null;
            _wardHint.text = "";
            _lessonFocus = null;
            _highlightDrawn=false;
            _examLinkVisible=false;
            _roomExamSlip = null;
            GUI.matrix = Matrix4x4.TRS(new Vector3(left,top,0),Quaternion.identity,new Vector3(scale,scale,1));
            if (_caseLibrary)
            {
                if (_confirmReset)
                {
                    Frame(new Rect(239,220,802,256));
                    ReadableLabel(new Rect(263,234,754,39),Texts.T("Replace this practice case?"),_title);
                    ReadableLabel(new Rect(263,278,754,53),Format("Current case: {0}",PracticeSelectionTitle(_patientSeed)),_label);
                    ReadableLabel(new Rect(263,330,754,53),Format("New case: {0}",PracticeSelectionTitle(_pendingPatientSeed)),_label);
                    ReadableLabel(new Rect(263,383,754,32),Texts.T("Starting the new case discards progress in the current practice case."),_small);
                    if (Button(new Rect(263,424,365,38),_yesReset,true)) NewPatient(_pendingPatientSeed);
                    if (Button(new Rect(652,424,365,38),_cancelReset,true))
                    {
                        _confirmReset = false;
                        Paused = _pausedBeforeReset;
                        _caseLibrary = false;
                    }
                }
                else DrawCaseLibrary();
                FinishGUI(originalType,previous,oldColor,enabled,handbookPass:true);
                return;
            }
            if (_handbookOpen)
            {
                if (HandbookAvailable)
                {
                    DrawHandbookRoom(scale,left,top,enabled);
                    FinishGUI(originalType,previous,oldColor,enabled,handbookPass:true);
                    return;
                }
                CloseHandbook(false);
            }
            if (CareReviewOpen)
            {
                GUI.enabled = enabled && !_hostPaused && ControlsAvailable;
                if (wardReview) DrawWardBehindChart(scale,left,top);
                bool liveStrip = currentStrip && LiveCare;
                // File the small animated receipt behind the full tracing. It can
                // still leave the printer, but never obscures the rate or leads.
                bool filingBehindStrip=liveStrip && e.type==EventType.Repaint;
                if (filingBehindStrip) DrawPaperMotion();
                DrawCareReview(currentStrip && (wardReview || liveStrip));
                if (liveStrip)
                {
                    DrawChartMonitor();
                    bool canAct = GUI.enabled && !Paused && !_confirmReset && !LessonReadyToFile;
                    DrawBedsideFindings(FindingsBesidePanel);
                    DrawCoveredWardVisit(canAct,showSupport:false);
                    if (Workflow) DrawBedsideFooter(false,canAct,false,true);
                    else DrawOngoingControls(canAct);
                }
                FinishGUI(originalType,previous,oldColor,enabled,paperAlreadyDrawn:filingBehindStrip);
                return;
            }
            if (sentinel && !HasSentinelProcedure)
            {
                GUI.enabled = enabled && !_hostPaused && ControlsAvailable;
                DrawSentinelRecords();
                FinishGUI(originalType,previous,oldColor,enabled);
                return;
            }
            if (wardChart)
            {
                bool canAct = enabled && !Paused && !_hostPaused && !_confirmReset && ControlsAvailable;
                GUI.enabled = canAct;
                DrawWardBehindChart(scale,left,top);
                bool paperInChart = e.type == EventType.Repaint && !diagnosisWasOpen && !quickWasOpen;
                bool printedResult = paperInChart && _movingPaper?.Printed == true;
                DrawChartScreen(canAct,diagnosisWasOpen,quickWasOpen,paperInChart && !printedResult);
                if (LiveCare) DrawChartMonitor();
                // Printed results emerge from the machine in front of the chart and the monitor housing.
                if (printedResult) DrawPaperMotion();
                if (!LessonReadyToFile)
                {
                    DrawBedsideFindings(WardChartPaper.xMax+10);
                    DrawCoveredWardVisit(canAct && !diagnosisWasOpen && !quickWasOpen);
                    DrawBedsideFooter(false,canAct && LiveCare,diagnosisWasOpen || quickWasOpen,coveredWard);
                }
                FinishGUI(originalType,previous,oldColor,enabled,paperAlreadyDrawn:paperInChart);
                return;
            }
            if (InteractiveWard)
            {
                DrawWardCanvas(scale,left,top);
                DrawWardHeader();
            }
            else
            {
                Frame(new Rect(5,5,1270,734));
                Fill(new Rect(9,9,1262,41), Background);
                Fill(new Rect(9,49,1262,1), Edge);
            }
            if (sentinel)
            {
                GUI.enabled = enabled && !_hostPaused && ControlsAvailable;
                DrawSentinelProcedure(_sentinel);
                FinishGUI(originalType,previous,oldColor,enabled);
                return;
            }
            if (blockingPanel && !dockOpen || _hostPaused)
                GUI.enabled = false;
            if (_silvaVisit == SilvaEncounter.Farewell && (_sittingAtBedside || !LiveCare))
            {
                DrawSilvaFarewell();
                DrawBedsideLamp(AlertLamp);
                DrawBedsideFooter(false,!Paused && !_hostPaused && ControlsAvailable,false);
                FinishGUI(originalType, previous, oldColor, enabled);
                return;
            }
            bool empty = VacantShopBed;
            if (!Workflow) ReadableLabel(new Rect(22,15,empty ? 235 : LiveCare ? 194 : 320,30), Texts.T(IsLesson ? (_archivedSilvaLesson ? "Workshop archive" : "Silva’s workshop") : _shopContext ? "Resuscitation bed" : "Practice bed"), _title);
            bool active = !Paused && !_hostPaused && ControlsAvailable && !_confirmReset && LiveCare && !LessonReadyToFile;
            if (!empty && !Workflow)
            {
                _headerAlertCaption.text = String.IsNullOrEmpty(_clinicalAlert) ? _technicalAlert : _clinicalAlert;
                bool hasHeaderAlert = !String.IsNullOrEmpty(_headerAlertCaption.text);
                DrawPhasePlate(new Rect(346,13,270,33));
                if (hasHeaderAlert)
                {
                    Rect header = InteractiveWard ? new Rect(19,59,402,38) :
                        new Rect(622,10,HasSilvaVisit ? 581 : 380,39);
                    DrawAlertPlate(header,_headerAlertCaption.text,_observedCritical);
                }
            }
            if (!empty && !HasSilvaVisit && _fitted[7] && !(Workflow && _session.View.CprActive) &&
                (_shopContext || _session.Disposition == VisitDisposition.Unknown))
                DrawPowerSummary(InteractiveWard ? 59 : 16,DoctorKit.Station,_stationPower,_stationCapacity,
                    InteractiveWard ? 438 : 1011,false);
            if (!coveredWard && !_shopContext && _session.Disposition != VisitDisposition.Unknown)
            {
                if (Control(InteractiveWard ? new Rect(548,58,205,36) : new Rect(1006,11,205,36),
                    Texts.T("Case review"),true)) OpenCareReview(_session.CareJournal);
            }
            else if (!coveredWard && !_shopContext && !LiveCare &&
                Control(InteractiveWard ? new Rect(548,58,205,36) : new Rect(1006,11,205,36),
                    Texts.T(_practiceManual ? "Borrow AED" : "Borrow manual defib"),!_confirmReset))
                SelectPracticeMachine(!_practiceManual);
            if (empty && _dispatchOpen && InteractiveWard && _pairDay==0 && _offers.Count==0)
            {
                _dispatchOpen=false;
                _showReferralUnlock=true;
            }
            if (!coveredWard && !devicePopupWasOpen && !(Workflow && AccessoryAtSite) && !(empty && (_wardKitOpen || _dispatchOpen)) &&
                Button(InteractiveWard ? new Rect(755,12,43,33) : new Rect(1221,12,43,33), _close,true))
            {
                if (FailedCriticalDrill) EndCriticalDrill();
                else Visible = false;
                FinishGUI(originalType,previous,oldColor,enabled);
                return;
            }

            if (empty && _dispatchOpen && !coveredWard)
            {
                DrawReferralBoard();
                FinishGUI(originalType,previous,oldColor,enabled);
                return;
            }
            if (!empty) _dispatchOpen=false;
            Rect portrait = WardUpright && !empty ? UprightPatientArea :
                InteractiveWard && !empty ? WardPatientArea : RoomBedside && !empty ? RoomPatientArea : PatientImageRect;
            bool settledWard = !empty && InteractiveWard && !HasSilvaVisit && _session.View.SettlementReady;
            bool wardDevices = !empty && !_session.View.SettlementReady && InteractiveWard;
            bool examSlipUnderControls = InteractiveWard && !empty && !coveredWard && !LessonReadyToFile &&
                e.type == EventType.Repaint && _movingPaper?.Kind == ChartFilingKind.Exam;
            DrawPatientBed(empty,active && !chestPadsWereOpen,wardDevices,coveredWard,examSlipUnderControls,dockOpen);
            _roomExamSlip = null;
            string beforeMonitorHover = _hoverReason;
            DrawBedsideMonitor();
            if (InteractiveWard && !WardDeviceLayerExposed) _hoverReason = beforeMonitorHover;
            if (LessonReadyToFile)
            {
                DrawLessonDialogue();
                DrawLessonFocus();
                FinishGUI(originalType,previous,oldColor,enabled);
                return;
            }
            if ((!coveredWard || dockOpen) && (wardDevices || empty && InteractiveWard))
                DrawWardMonitorTarget(active && (dockOpen || !devicePopupWasOpen) && !chestPadsWereOpen && !_wardChartOpen && !_session.PowerNeedsIsolation);
            if (!empty && !coveredWard && !settledWard) DrawVisitControls(active && !chestPadsWereOpen);
            if (empty && !coveredWard)
            {
                DrawCalendarPrep();
                bool available=!_hostPaused && ControlsAvailable && !quickWasOpen;
                if (VacantPreferences) DrawWorkPreferences(available);
                else DrawVacantActions(available);
            }
            if (empty)
            {
                if (quickWasOpen)
                {
                    _drawingElements?.Clear();
                    GUI.enabled = enabled && !_hostPaused && ControlsAvailable;
                    DrawQuickCarePanel(true);
                }
                DrawBedsideFooter(true,false,quickWasOpen,coveredWard);
                if (InteractiveWard) DrawWardTooltip();
                FinishGUI(originalType, previous, oldColor, enabled);
                return;
            }
            if (!InteractiveWard && !HasSilvaVisit) Frame(new Rect(808,506,461,96));
            if (!devicePopupWasOpen && !coveredWard && !settledWard)
            {
                if (!HasSilvaVisit && ShowsInstrumentRail && !_session.View.SettlementReady) DrawCriticalRail(active);
                DrawOperations(active && !_session.PowerNeedsIsolation);
                if (WorkBleedAtSite) DrawWorkBleedAction(active);
                else if (!HasSilvaVisit && LiveCare && ContextualQuickCare()) DrawQuickCareRail(active && !_session.PowerNeedsIsolation);
            }
            if (!coveredWard && !dockOpen) DrawChartAndPower(active,criticalWasOpen || trayWasOpen || diagnosisWasOpen || quickWasOpen ||
                referralWasOpen || devicePopupWasOpen || _confirmReset);
            if (!coveredWard && !_shopContext && _session.View.Stage == ClinicStage.AwaitingAdmission && !_confirmReset)
                DrawQuickPinOpening(false);

            if (!_session.View.SettlementReady)
            {
                bool medicalTransport = _session.IsMedicalReferral && !_session.IsCoronaryReferral;
                bool compactDefib = medicalTransport || _session.UsesLimbHandover;
                if (medicalTransport && !devicePopupWasOpen) DrawGlucoseReadout();
                if (!wardDevices && _silvaVisit != SilvaEncounter.CuffLesson && !devicePopupWasOpen)
                    DrawDefibrillatorDock(active && !_session.PowerNeedsIsolation,compactDefib);
            }
            if (!criticalWasOpen && !procedureWasOpen && !trayWasOpen && !quickWasOpen && !_confirmReset)
            {
                if (defibWasOpen && _defibOpen) DrawDefibrillatorPopup(active);
                else if (compressorWasOpen && _compressorOpen) DrawCompressorPopup(active);
                if (dockOpen && (_defibOpen || _compressorOpen)) DrawRescueFinding();
            }
            if (FailedCriticalDrill) DrawFailedCriticalDrill(!_hostPaused && ControlsAvailable && GUI.enabled);
            DrawShockResponse(portrait);
            if (IsLesson) DrawLessonDialogue();
            if (!Workflow) DrawBedsideLamp(AlertLamp);
            DrawAnatomyFigure();
            if (!criticalWasOpen && !trayWasOpen && !procedureWasOpen && !quickWasOpen && !devicePopupWasOpen && !_confirmReset)
                DrawExamReport(active);
            if (!dockOpen && (criticalWasOpen || trayWasOpen || diagnosisWasOpen || procedureWasOpen || quickWasOpen || referralWasOpen || _confirmReset)) _drawingElements?.Clear();
            bool previousEnabled = GUI.enabled;
            bool paperBehindProcedure = false;
            if (criticalWasOpen && _criticalOpen)
            {
                GUI.enabled = enabled && !_hostPaused && !Paused && ControlsAvailable;
                DrawCriticalPanel(active);
            }
            else if (trayWasOpen)
            {
                GUI.enabled = enabled && !_hostPaused && !Paused && ControlsAvailable;
                DrawSyringeTray();
            }
            else if (diagnosisWasOpen)
            {
                GUI.enabled = enabled && !_hostPaused && !Paused && ControlsAvailable;
                DrawWorkingDiagnosis();
            }
            else if (quickWasOpen)
            {
                GUI.enabled = enabled && !_hostPaused && !Paused && ControlsAvailable;
                DrawQuickCarePanel(active);
            }
            else if (procedureWasOpen)
            {
                GUI.enabled = enabled;
                paperBehindProcedure = e.type == EventType.Repaint;
                if (paperBehindProcedure) DrawPaperMotion();
                BodyPart site = displayedProcedure.Part;
                Vector2? wardSite = InteractiveWard && TryProjectPatientSite(site,out var anchor) ? anchor : (Vector2?)null;
                _procedureWindow.HideGuidance = WorkFlag(HideGuidance);
                if (_procedureWindow.Draw(_session,_pointer,PartName(site),_title,_label,_small,_button,
                    ProcedureButton,DrawBedsideText,
                    _drawingElements != null ? (Action<Rect,string,string,bool>)Observe : null,DrawPressureDressingOptions,wardSite,
                    measureLabel:MeasureTextHeight))
                {
                    ShowProcedureResult();
                    if (e.type == EventType.Repaint && displayedProcedure.UsesWrap && PatientCanAdvance && !_audio.Suspended)
                        PresentClinicalEvents(_session,true);
                }
            }
            else if (chestPadsWereOpen)
            {
                GUI.enabled = enabled && !_hostPaused && ControlsAvailable;
                DrawChestPadPlacement(active && GUI.enabled);
            }
            else if (referralWasOpen)
            {
                GUI.enabled = enabled && !_hostPaused && !Paused && ControlsAvailable;
                if (_session.OneRideVisit) DrawOneRideReferralPage(active);
                else DrawChaseReferralPage();
            }
            DrawCommittedInjection();
            DrawCommittedSkinPrep();
            // Render the fixed footer after panels. Its controls and connector hitboxes share the same coordinate space.
            GUI.enabled = enabled && !_hostPaused && ControlsAvailable;
            if (coveredWard && !procedureWasOpen && !chestPadsWereOpen)
                DrawCoveredWardVisit(active);
            if (trayWasOpen || diagnosisWasOpen || quickWasOpen && !dockOpen || referralWasOpen && !Workflow)
                DrawBedsideFindings(FindingsBesidePanel);
            else if (!procedureWasOpen)
                DrawBedsideFindings();
            DrawBedsideFooter(empty,active,criticalWasOpen || trayWasOpen || procedureWasOpen || chestPadsWereOpen ||
                quickWasOpen || referralWasOpen || devicePopupWasOpen || _confirmReset || _diagnosisOpen,coveredWard);
            DrawWardTooltip();
            if (IsLesson) DrawLessonFocus();
            GUI.enabled = previousEnabled;
            FinishGUI(originalType, previous, oldColor, enabled, paperAlreadyDrawn:examSlipUnderControls || paperBehindProcedure);
        }

        private const int StopCprLeft = 946, StopCuffLeft = 787, StopVentilatorLeft = 628, StopTemperatureLeft = 469;
        private GUIStyle _stopKeyStyle;

        private static Rect StopKey(int x) => new Rect(x,699,151,38);
        private void DrawOngoingControls(bool active)
        {
            if (_session.CprEngaged)
                BodyAction(StopKey(StopCprLeft),_stopCpr,active,ClinicalAction.StopCpr);
            else if (!_compressorOpen && !CareReviewOpen && !_handbookOpen && !_wardChartOpen &&
                (_session.CompressorAttached || _session.CompressorFitting) &&
                ProcedureControl(StopKey(StopCprLeft),Texts.T("Compressor controls"),active,
                    captionStyle:_stopKeyStyle,tone:ControlTone.Resuscitation))
                OpenCompressorPanel();
            if (_automaticCuff && WorkshopControl(LessonOperation.CycleCuff,StopKey(StopCuffLeft),
                Texts.T("Stop cuff cycle"),active,null,_stopKeyStyle))
            {
                _automaticCuff = false;
                if (_silvaVisit == SilvaEncounter.CuffLesson && _session.View.SuccessfulCuffReadings >= 2)
                    _cuffDrillFinished = true;
                if (IsLesson) RefreshText();
            }
            if (_session.VentilatorRunning)
            {
                string issue = _session.CriticalActionIssue(CriticalAction.StopVentilator,_selectedPart);
                if (ProcedureControl(StopKey(StopVentilatorLeft),Texts.T("Stop ventilator"),active && issue == null,issue,
                    captionStyle:_stopKeyStyle))
                    RunCritical(CriticalAction.StopVentilator);
            }
            if (_session.TemperatureRunning &&
                ProcedureControl(StopKey(StopTemperatureLeft),Texts.T("Temp probe off"),active,captionStyle:_stopKeyStyle))
            {
                _session.StopTemperatureMeasurement();
                RefreshText();
            }
        }

        private void ShowProcedureResult()
        {
            ReadMedicineAvailability();
            _showingProcedureResult = true;
            _feedbackUntil = _session.View.Time + 4;
            RefreshText();
        }

        internal bool TapCompression()
        {
            if (!Visible || _hostPaused || Paused || !InputAvailable || !LiveCare || LessonReadyToFile ||
                !_session.View.CprActive || _confirmReset || _caseLibrary || _sentinelOpen ||
                (_silvaVisit == SilvaEncounter.Farewell && _sittingAtBedside) || !_session.TryCompression()) return false;
            RefreshText();
            return true;
        }

        private bool ShowsHandoverReason { get { return _session.NeedsWorkingDiagnosis; } }

        private void FinishGUI(EventType originalType, Matrix4x4 previous, Color oldColor, bool enabled,
            bool handbookPass = false, bool paperAlreadyDrawn = false)
        {
            Event e = Event.current;
            if (!handbookPass)
            {
                if (e.type == EventType.Repaint && !paperAlreadyDrawn) DrawPaperMotion();
                GUI.enabled = enabled;
                DrawHandbookKey();
            }
            if (Workflow && !_confirmReset)
            {
                GUI.enabled = enabled && !_hostPaused && ControlsAvailable;
                bool active = GUI.enabled && !Paused;
                if (!_handbookOpen && !_wardChartOpen && !CareReviewOpen && _session.ActiveProcedure==null &&
                    !_chestPadsOpen && !_trayOpen && !_diagnosisOpen && !_chaseReferralOpen)
                {
                    DrawWorkflowHeader(active);
                    DrawWorkClocks();
                    if (!_session.PowerNeedsIsolation) DrawWorkTabs(active);
                }
                else if (!_session.PowerNeedsIsolation)
                {
                    if (_chestPadsOpen) DrawWorkVitals();
                    DrawRescueKey(active);
                }
            }
            if (_drawingElements != null) { _finishedElements = _drawingElements.ToArray(); _drawingElements = null; }
            GUI.matrix = previous; GUI.color = oldColor; GUI.enabled = enabled;
            if (e.type == EventType.MouseDown || e.type == EventType.MouseUp || e.type == EventType.MouseDrag || e.type == EventType.ScrollWheel) e.Use();
            if (originalType != EventType.MouseDown && originalType != EventType.MouseUp &&
                originalType != EventType.MouseDrag && originalType != EventType.KeyDown && originalType != EventType.KeyUp) return;
            if (Visible && !_audio.Suspended)
            {
                if (_sentinelOpen)
                {
                    if (HasSentinelProcedure && SentinelCanAdvance) PresentClinicalEvents(_sentinel.Procedure.Monitor,true);
                }
                else if (PatientCanAdvance) PresentClinicalEvents(_session,true);
            }
            FinishPress();
        }

        private static int RunningMotors(ClinicSession monitor)
        {
            var v = monitor.View;
            return (v.CuffMeasuring ? 1 : 0) | (v.DefibCharging ? 2 : 0) |
                (v.PoweredCprActive ? 4 : 0) | (monitor.VentilatorRunning ? 8 : 0);
        }

        // Keyboard, hardware pointer and connector releases share the accepted-control boundary.
        // Wait until the handler and its clinical events have presented their own foley.
        private bool TrackPress(bool accepted,string cue = BedsideAudio.DeviceSwitch)
        {
            if (accepted && cue != null && !_hostPaused && InputAvailable)
            {
                _pressedCue = cue;
                _pressedSequence = _audio.FoleySequence;
                _pressedMonitor = HasSentinelProcedure ? _sentinel.Procedure.Monitor : _session;
                _pressedMotors = RunningMotors(_pressedMonitor);
            }
            return accepted;
        }

        private void FinishPress()
        {
            string cue = _pressedCue;
            _pressedCue = null;
            if (cue == null || _audio.FoleySequence != _pressedSequence) return;
            if ((RunningMotors(_pressedMonitor) & ~_pressedMotors) == 0) _audio.ControlCue(cue);
        }

        private static void Frame(Rect r)
        {
            Fill(r, Edge);
            Fill(new Rect(r.x+2,r.y+2,r.width-4,r.height-4), Panel);
            Fill(new Rect(r.x+2,r.y+r.height-3,r.width-3,1), Background);
        }

        private static Rect StatusPlateTextBounds(Rect plate) => new Rect(plate.x+10,plate.y+2,plate.width-15,plate.height-4);

        private void DrawAlertPlate(Rect plate,string message,bool urgent)
        {
            Color accent = urgent ? DangerInk : WarningInk;
            _headerAlertCaption.text = message;
            _headerAlert.normal.textColor = accent;
            _headerAlert.fontStyle = urgent ? FontStyle.Bold : _label.fontStyle;
            _headerAlert.fontSize = _label.fontSize;
            Rect text = StatusPlateTextBounds(plate);
            while (_headerAlert.fontSize > 12 && MeasureTextHeight(_headerAlert,_headerAlertCaption,text.width) > text.height)
                _headerAlert.fontSize--;
            DrawStatusPlate(plate,message,_headerAlert,accent);
        }

        private void DrawPhasePlate(Rect plate)
        {
            Rect textBounds = StatusPlateTextBounds(plate);
            GUIStyle style = FitSingleLineStatusText(textBounds,_phaseAndClock);
            if (DrawWardPlate(plate,ClockEnamel))
                ReadableLabel(textBounds,_phaseAndClock,style);
            else
                DrawStatusPlate(plate,_phaseAndClock,style,Edge);
        }

        private GUIStyle FitSingleLineStatusText(Rect textBounds,string text)
        {
            _statusCaption.text = text;
            _phaseLine.fontSize = _small.fontSize;
            while (_phaseLine.fontSize > 12 && MeasureTextWidth(_phaseLine,_statusCaption) > textBounds.width)
                _phaseLine.fontSize--;
            return _phaseLine;
        }

        private void DrawSingleLineStatusPlate(Rect plate,string text) =>
            DrawStatusPlate(plate,text,FitSingleLineStatusText(StatusPlateTextBounds(plate),text),Edge);

        private GUIStyle FitStatusText(Rect textBounds,string text)
        {
            _statusCaption.text = text;
            _statusLine.fontSize = _small.fontSize;
            while (_statusLine.fontSize > 14 && MeasureTextHeight(_statusLine,_statusCaption,textBounds.width) > textBounds.height)
                _statusLine.fontSize--;
            return _statusLine;
        }

        private void DrawStatusText(Rect area,string text)
        {
            Rect bounds = StatusPlateTextBounds(area);
            ReadableLabel(bounds,text,FitStatusText(bounds,text));
        }

        private void DrawStatusPlate(Rect plate,string text) =>
            DrawStatusPlate(plate,text,FitStatusText(StatusPlateTextBounds(plate),text),Edge);

        private void DrawStatusPlate(Rect plate,string text,GUIStyle style,Color accent)
        {
            if (DrawWardPlate(plate))
            {
                if (!accent.Equals(Edge))
                    Fill(new Rect(plate.x+6,plate.y+8,2,plate.height-16),accent);
            }
            else
            {
                Fill(plate,Background);
                Fill(new Rect(plate.x,plate.y+1,3,plate.height-2),accent);
            }
            ReadableLabel(StatusPlateTextBounds(plate),text,style);
        }

        private void DrawVacantActions(bool available)
        {
            if (!InteractiveWard || _wardKitOpen) DrawMountedKit();
            else if (WardRackCabinet(available))
            {
                _wardKitOpen = true;
                if (PhysicalEquipment && DoctorRack.Tier >= 2) ReadReferralStock();
            }
            DrawDispatch();
            DrawReferralReadiness();
            DrawSilvaArchiveLessons();
            // No S-17 control until Silva's note arrives. The shopkeeper chart uses its slot.
            var s17 = DoctorHost.SentinelAccess;
            if (s17 != DoctorHost.S17Access.Hidden &&
                Control(InteractiveWard ? new Rect(20,149,190,38) : new Rect(728,13,238,33),
                    Texts.T(s17 == DoctorHost.S17Access.Clinic ? "S-17  /  Sentinel clinic" : "Shopkeeper chart"),true))
            {
                if (s17 == DoctorHost.S17Access.ShopkeeperChart) _chartPage = 1;
                OpenSentinel();
            }
            var recent=!InteractiveWard ? new Rect(977,13,222,33) :
                s17==DoctorHost.S17Access.Hidden ? new Rect(20,149,400,38) : new Rect(216,149,204,38);
            if (Control(recent,Texts.T("Recent cases"),true)) OpenRecentReports();
            if (InteractiveWard && Control(new Rect(20,192,190,38),Texts.T("Shortcuts"),available))
            {
                _wardKitOpen=false;
                LoadWorkSettings();
                ChooseArea(WorkArea.Preferences);
            }
            DrawQuickPinOpening(true);
        }

        private void DrawPowerSummary(float y, string id, double charge, int capacity, float x=22, bool modules=true, float height=26)
        {
            if (id == null) return;
            string name = id == _monitorId ? "M"+_model : id == DoctorKit.Station ? Texts.T("Station") : id == DoctorKit.ManualDefib ? Texts.T("Manual defib") : "AED";
            bool continuous = PhysicalEquipment && (SupplyFor(id).IsConverter || SupplyFor(id).RatedOutput >= 0);
            ReadableLabel(new Rect(x,y,continuous ? 185 : 190,height),name + "  " + PowerText(charge,capacity,id),continuous ? _powerSummary : _small);
            if (modules && PhysicalEquipment)
            {
                int p=DoctorPower.PerformancePercent(DoctorRack.ActiveStore,id), e=DoctorPower.EfficiencyPercent(DoctorRack.ActiveStore,id),
                    q=DoctorPower.QualityPercent(DoctorRack.ActiveStore,id);
                if (p!=0 || e!=0 || q!=0)
                    ReadableLabel(new Rect(x+187,y,184,26),Format("P {0:+0;-0;0}%  E {1:+0;-0;0}%  Q {2:+0;-0;0}%",p,e,q),_small);
            }
        }

        private void BodyAction(Rect rect,GUIContent content,bool enabled,ClinicalAction action,string visibleCaption = null)
        {
            string hardwareIssue = EquipmentIssue(action);
            string issue = hardwareIssue ?? _session.ClinicalSiteIssue(action,_selectedPart);
            if (TreatmentControl(rect,content.text,enabled && MayUse(action),action,issue,hardwareIssue != null,visibleCaption)) Act(action);
            if (issue == null && action == ClinicalAction.CheckConnections && LiveCare &&
                !_session.View.EcgConnected && !_session.View.OximeterConnected && rect.Contains(_pointer))
                _hoverReason = "Connect a sensor first.";
        }

        private bool TreatmentControl(Rect rect,string caption,bool enabled,ClinicalAction action,string issue,bool hardware = false,
            string visibleCaption = null)
        {
            enabled = TreatmentEnabled(rect,enabled,action,issue);
            var tone = action switch
            {
                ClinicalAction.AssessPulse or ClinicalAction.AttachEcg or ClinicalAction.AttachOximeter or
                    ClinicalAction.MeasureCuff or ClinicalAction.AedAnalyze or ClinicalAction.CheckConnections =>
                    ControlTone.Assessment,
                ClinicalAction.StartCpr or ClinicalAction.StopCpr or ClinicalAction.SupportAirway or
                    ClinicalAction.Shock or ClinicalAction.ChargeDefibrillator or ClinicalAction.ConfirmManualShock =>
                    ControlTone.Resuscitation,
                _ => ControlTone.Treatment
            };
            return action == ClinicalAction.Handover && issue == null ? HandoverControl(rect,caption,enabled) :
                ProcedureControl(rect,caption,enabled,issue,visibleCaption,captionStyle:action == ClinicalAction.StopCpr ? _stopKeyStyle : null,
                    tone:tone,hardware:hardware);
        }

        private bool ProcedureControl(Rect bounds,string caption,bool active,string issue = null,string visibleCaption = null,
            GUIStyle captionStyle = null,ControlTone tone = ControlTone.Treatment,bool hardware = false) =>
            Control(bounds,caption,active,issue,visibleCaption,captionStyle,
                ReferenceEquals(captionStyle,_stopKeyStyle) && captionStyle != null ? ControlTone.Resuscitation : tone,hardware);

        private bool HandoverControl(Rect rect,string caption,bool enabled)
        {
            if (!enabled) return Control(rect,caption,false,captionStyle:_readyHandover,tone:ControlTone.Handover);
            if (_handoverCaption.text != caption)
            {
                // The action can name Medbay or Silva. Keep either caption on a single row.
                _handoverCaption.text = caption;
                _readyHandover.fontSize = _button.fontSize;
                while (_readyHandover.fontSize > 16 && MeasureTextHeight(_readyHandover,_handoverCaption,rect.width)>rect.height)
                    _readyHandover.fontSize--;
            }
            return Pressed(rect,caption,_readyHandover,tone:ControlTone.Handover);
        }

        private bool TreatmentEnabled(Rect rect,bool enabled,ClinicalAction action,string issue,bool showHandsIssue = true)
        {
            enabled = enabled && (!IsLesson || _suggestedAction == action) && (action != ClinicalAction.Handover || GUI.enabled);
            string handsIssue = enabled && issue == null ? _session.HandsIssue(action) : null;
            if (handsIssue != null)
            {
                enabled = false;
                if (showHandsIssue && rect.Contains(_pointer)) _hoverReason = handsIssue;
            }
            if (IsLesson && _suggestedAction==action && enabled && issue==null)
                _lessonFocus = rect;
            return enabled;
        }

        private bool Button(Rect rect, GUIContent content, bool enabled)
        {
            if (enabled && !_disposed) return Pressed(rect, content, _button);
            DrawUnavailable(rect, content.text);
            return false;
        }

        internal void ReplayDuringRepaint(Event input)
        {
            ReplayPointer(input);
            // ReplayPointer restored the original Repaint. The camera already drew the shop/title;
            // its backbuffer needs the visible ward on input frames just as it does on idle frames.
            if (Visible) OnGUI();
        }

        internal void ReplayPointer(Event input)
        {
            Event original = Event.current;
            bool release = input.type == EventType.MouseUp;
            if (input.type == EventType.MouseDown) { _replayHeld = true; _replayPressLabel = null; }
            _replaying = true;
            try
            {
                Event.current = input;
                OnGUI();
                if (_pendingPlaytestPressure?.HoldingPressure == true) _pendingPlaytestPressure = null;
            }
            finally
            {
                Event.current = original;
                _replaying = false;
                if (release) { _replayHeld = false; _replayPressLabel = null; }
            }
        }

        internal void CancelReplay()
        {
            if (!_replayHeld) return;
            _replayHeld = false; _replayPressLabel = null;
            _procedureWindow.ReleasePointer();
            if (_session != null && _session.ActiveProcedure != null) _session.CancelProcedure();
        }

        private bool Pressed(Rect rect,string label,GUIStyle style,string visibleCaption = null,
            ControlTone? tone = ControlTone.Navigation,string cue = BedsideAudio.DeviceSwitch)
        {
            Observe(rect,"button",label,GUI.enabled);
            return TrackPress(_replaying ? ReplayPress(rect,label) : DrawBedsideButton(rect,visibleCaption ?? label,style,tone),cue);
        }
        private bool Pressed(Rect rect, GUIContent content, GUIStyle style,string cue = BedsideAudio.DeviceSwitch)
        {
            Observe(rect,"button",String.IsNullOrEmpty(content.text) || content.text == "×" ? content.tooltip : content.text,GUI.enabled);
            return TrackPress(_replaying ? ReplayPress(rect,content.text ?? "") : DrawBedsideButton(rect,content,style),cue);
        }

        private bool ProcedureButton(Rect rect, string caption, GUIStyle style) =>
            TrackPress(_replaying ? ReplayPress(rect,caption) : DrawBedsideButton(rect,caption,style));

        private bool DrawBedsideButton(Rect rect,string caption,GUIStyle style,ControlTone? tone = ControlTone.Navigation)
        {
            _buttonCaption.text = caption;
            return DrawBedsideButton(rect,_buttonCaption,style,tone);
        }

        private bool DrawBedsideButton(Rect rect,GUIContent content,GUIStyle style,ControlTone? tone = ControlTone.Navigation)
        {
            bool textFace = tone.HasValue && HasTextButtonFace(content.text);
            if (textFace) DrawControlFace(rect,tone.Value,GUI.enabled,_pointer,workflow:Workflow);
            bool roomInk = style == _button || style == _readyHandover || style == _stopKeyStyle ||
                style == _roomRailKey || style == _roomDeviceKey || style == _diagnosisButton || style == _quickUtilityButton;
            if (roomInk && GUI.enabled && Event.current.type == EventType.Repaint &&
                !String.IsNullOrEmpty(content.text) && rect.width >= 62)
            {
                bool hovered = rect.Contains(_pointer);
                Color ink = hovered ? style.hover.textColor : style.normal.textColor;
                if (style == _stopKeyStyle)
                    Fill(new Rect(rect.x+5,rect.y+(rect.height-9)*.5f,9,9),ink);
                else if (style == _readyHandover)
                {
                    float y = rect.y+(rect.height-2)*.5f;
                    Fill(new Rect(rect.x+5,y,10,2),ink);
                    Fill(new Rect(rect.x+11,y-3,2,8),ink);
                    Fill(new Rect(rect.x+13,y-1,2,4),ink);
                }
            }
            bool outline = roomInk && ExamSlipCrosses(rect);
            return _typography.Button(rect,content,style,_chinese,_pointer,outline:outline);
        }

        private bool ExamSlipCrosses(Rect rect) => _roomExamSlip is Rect slip && slip.Overlaps(rect);

        private void DrawBedsideText(Rect rect, string text, GUIStyle style) =>
            _typography.Label(rect,text,style,_chinese,ReferenceEquals(style,_title),outline:ExamSlipCrosses(rect));

        private float MeasureTextWidth(GUIStyle style, GUIContent text) => _typography.MeasureWidth(style,text,_chinese);

        private float MeasureTextHeight(GUIStyle style, GUIContent text, float width) =>
            _typography.MeasureHeight(style,text,width,_chinese);

        // Unity's built-in button tests the hardware cursor. A replay uses the visible
        // control's same enabled state and requires press and release on the same control.
        private bool ReplayPress(Rect rect, string label)
        {
            if (!GUI.enabled || !rect.Contains(_pointer)) return false;
            if (Event.current.type == EventType.MouseDown && _replayPressLabel == null)
            { _replayPressRect = rect; _replayPressLabel = label; return false; }
            if (Event.current.type != EventType.MouseUp || _replayPressLabel != label || !_replayPressRect.Equals(rect)) return false;
            _replayPressLabel = null;
            return true;
        }

        private void DrawUnavailable(Rect rect, string caption, string equipmentIssue = null, string visibleCaption = null,
            GUIStyle captionStyle = null,ControlTone tone = ControlTone.Navigation,bool hardware = false)
        {
            Observe(rect,"button",caption,false);
            string label = visibleCaption ?? caption;
            if (HasTextButtonFace(label)) DrawControlFace(rect,tone,false,_pointer,workflow:Workflow);
            if (equipmentIssue != null)
            {
                if (hardware || equipmentIssue == NeedCell) MissingEquipment(rect,equipmentIssue);
                else
                {
                    DrawPrerequisiteLock(rect);
                    if (rect.Contains(_pointer)) _hoverReason = equipmentIssue;
                }
                if (Workflow && GUI.enabled && rect.Contains(_pointer))
                {
                    _hoverReason=WorkIssue(equipmentIssue);
                    if (Event.current.type==EventType.MouseDown && Event.current.button==0)
                        WorkNotice(_hoverReason,6);
                }
                rect.x += 20; rect.width -= 22;
            }
            var style = captionStyle ?? _disabledButton;
            Color ink = style.normal.textColor;
            style.normal.textColor = _disabledButton.normal.textColor;
            try { _typography.ButtonLabel(rect,label,style,_chinese,outline:ExamSlipCrosses(rect)); }
            finally { style.normal.textColor = ink; }
        }

        private static void DrawPrerequisiteLock(Rect rect)
        {
            float x=rect.x+5, y=rect.y+(rect.height-14)*.5f;
            Fill(new Rect(x+3,y,7,2),WarningInk);
            Fill(new Rect(x+2,y+2,2,5),WarningInk);
            Fill(new Rect(x+9,y+2,2,5),WarningInk);
            Fill(new Rect(x,y+6,13,8),WarningInk);
            Fill(new Rect(x+6,y+8,2,4),Background);
        }

        // A disconnected plug stays legible at window scale without relying on a font glyph.
        private void MissingEquipment(Rect rect, string issue)
        {
            float x=rect.x+5, y=rect.y+rect.height*.5f-6;
            if (issue==NeedCell)
            {
                x-=2;
                Fill(new Rect(x,y+2,15,9),WarningInk); Fill(new Rect(x+2,y+4,11,5),Background);
                Fill(new Rect(x+15,y+5,2,3),WarningInk);
                if (rect.Contains(_pointer)) _hoverReason=issue;
                return;
            }
            DrawPlugIcon(x,y);
            if (rect.Contains(_pointer)) _hoverReason=issue;
        }

        private static void DrawPlugIcon(float x,float y)
        {
            Fill(new Rect(x+2,y,2,5),WarningInk); Fill(new Rect(x+8,y,2,5),WarningInk);
            Fill(new Rect(x,y+5,12,4),WarningInk); Fill(new Rect(x+4,y+9,4,3),WarningInk);
            Fill(new Rect(x+5,y+15,2,3),WarningInk);
        }

        private void RefreshWaveforms(ClinicSession monitor)
        {
            var view = monitor.View;
            var channels = (Ecg:view.EcgConnected,Pleth:view.OximeterConnected,
                Arterial:monitor.ArtConnected,Capnography:monitor.CapnographyConnected);
            if (_traceSession == monitor && _lastTraceSampleTime == view.Time && _traceChannels == channels) return;
            _traceSession = monitor;
            _traceChannels = channels;
            _lastTraceSampleTime = view.Time;
            if (channels.Ecg || channels.Pleth) monitor.FillSweepWaveforms(_ecg, _pleth);
            if (channels.Ecg) _ecgTrace.Update(_ecg);
            else _ecgTrace.ClearSignal();
            if (channels.Pleth) _plethTrace.Update(_pleth);
            else _plethTrace.ClearSignal();
            if (channels.Arterial)
            {
                monitor.FillCriticalSweep(_auxSamples,true);
                _arterialTrace.Update(_auxSamples);
            }
            else _arterialTrace.ClearSignal();
            if (channels.Capnography)
            {
                monitor.FillCriticalSweep(_capnogramSamples,false);
                _co2Trace.Update(_capnogramSamples);
            }
            else _co2Trace.ClearSignal();
        }

        private void DrawSignal(Rect rect, string label, WaveformTexture trace, string equipmentIssue = null,
            bool showWave = true,bool wideCaption = false,MonitorChannel channel = MonitorChannel.Neutral,
            string signalStatus = null, MonitorAlarm alarm = default)
        {
            Fill(rect, Panel);
            bool compact = rect.height < 58;
            float captionWidth = wideCaption ? 219 : 122;
            float traceInset = captionWidth+12;
            float tracePad = wideCaption ? 4 : 6;
            Rect caption = compact ? new Rect(rect.x+8,rect.y+2,captionWidth,rect.height-4) :
                new Rect(rect.x+10,rect.y+4,rect.width-20,27);
            var style = _monitorStyles[(int)channel];
            bool displayAlarm = alarm.Level != MonitorAlarmLevel.None && alarm.Message != signalStatus;
            if (displayAlarm && compact) caption.height = 18;
            ReadableLabel(caption,label,compact && wideCaption ? style.CompactLabel : style.Label);
            if (displayAlarm)
            {
                Rect notice = compact ? new Rect(rect.x+8,rect.y+20,captionWidth,15) :
                    new Rect(rect.x+70,rect.y+4,130,27);
                GUIStyle alarmStyle = alarm.Level == MonitorAlarmLevel.Urgent ? _monitorUrgent :
                    alarm.Level == MonitorAlarmLevel.Status ? _monitorNote : _monitorWarning;
                ReadableLabel(notice,Texts.T(alarm.Message),alarmStyle);
            }
            if (Event.current.type != EventType.Repaint) return;
            Rect graph = compact ? new Rect(rect.x+traceInset,rect.y+tracePad,rect.width-traceInset-10,rect.height-tracePad*2) :
                new Rect(rect.x+10,rect.y+30,rect.width-20,rect.height-40);
            if (trace.Pixelated) graph = SnapTraceRect(graph);
            if (equipmentIssue != null)
            {
                MissingEquipment(graph,equipmentIssue);
                if (rect.Contains(_pointer)) _hoverReason=equipmentIssue;
                return;
            }
            if (trace.Pixelated)
            {
                Fill(graph, MonitorGlass);
                float rule = 1f / _canvasScale;
                for (int i = 1; i < 8; i++)
                    Fill(new Rect(SnapTracePixel(graph.x + graph.width * i / 8), graph.y, rule, graph.height), MonitorGrid);
                Fill(new Rect(graph.x, SnapTracePixel(graph.y + graph.height * .5f), graph.width, rule), MonitorGrid);
            }
            else
            {
                for (int i = 1; i < 12; i++) Fill(new Rect(graph.x + graph.width * i / 12, graph.y, 1, graph.height), Grid);
                for (int i = 1; i < 4; i++) Fill(new Rect(graph.x, graph.y + graph.height * i / 4, graph.width, 1), Grid);
            }
            if (showWave && trace.HasSignal)
                GUI.DrawTexture(graph, trace.Texture, ScaleMode.StretchToFill, true);
            else if (signalStatus != null && !displayAlarm)
                ReadableLabel(new Rect(graph.x+7,graph.y,graph.width-14,graph.height),Texts.T(signalStatus),_monitorCaption);
        }

        // The outer matrix translates by whole pixels, so only scale affects snapping.
        private float SnapTracePixel(float coordinate) => Mathf.RoundToInt(coordinate * _canvasScale) / _canvasScale;

        private Rect SnapTraceRect(Rect rect)
        {
            float x = SnapTracePixel(rect.x), y = SnapTracePixel(rect.y);
            return new Rect(x, y, SnapTracePixel(rect.x + rect.width) - x, SnapTracePixel(rect.y + rect.height) - y);
        }

        // Texture coordinates stay local to each monitor strip. The outer GUI
        // matrix positions the complete trace exactly once at any window scale.
        private sealed class WaveformTexture : IDisposable
        {
            private readonly int _width;
            private readonly int _height;
            private readonly Color32[] _pixels;
            private readonly Color32 _ink;
            private readonly bool _pleth;
            private readonly bool _fineSweep;
            private float _stroke;
            private readonly bool _fillBelow;
            public bool Pixelated { get; }
            public bool HasSignal { get; private set; }
            public Texture2D Texture { get; private set; }
            public void ClearSignal() => HasSignal = false;
            public float SampleCellCenter(int sample, int sampleCount) => _fineSweep
                ? (sample + .5f) / sampleCount : (sample * _width / sampleCount + .5f) / _width;

            public bool MatchesSize(int width,int height) => _width == width && _height == height;

            public static WaveformTexture Live(Color ink, bool pleth, int width, int height, int pixelSize = 2, bool fillBelow = false)
            {
                int rows = Math.Max(2, height / pixelSize);
                // Center a bipolar baseline on a cell, where near-zero noise cannot toggle rows.
                return new WaveformTexture(ink, pleth, Math.Max(2, width / pixelSize), pleth ? rows : rows | 1, true, fillBelow:fillBelow);
            }

            public static WaveformTexture FineSweep(Color ink,int width,int height) =>
                new WaveformTexture(ink,false,width,height,false,sweep:true);

            public static WaveformTexture FinePaper(Color ink,int width,int height) =>
                new WaveformTexture(ink,false,width,height,false);

            private WaveformTexture(Color ink, bool pleth, int width, int height, bool pixelated,
                bool sweep = false, bool fillBelow = false)
            {
                _width = width;
                _height = height;
                _pixels = new Color32[width * height];
                _ink = ink;
                _pleth = pleth;
                Pixelated = pixelated;
                _fineSweep = sweep;
                _fillBelow = fillBelow;
            }

            public void Update(double[] samples) => Update(samples,0,samples.Length,0);

            public void Update(double[] samples,int offset,int count,float rowsPerMillivolt)
            {
                Array.Clear(_pixels, 0, _pixels.Length);
                HasSignal = false;
                if (count < 2) return;
                if (Pixelated) RasterLive(samples);
                else RasterFine(samples,offset,count,rowsPerMillivolt);
                if (!HasSignal) return;
                if (Texture == null)
                    Texture = new Texture2D(_width, _height, TextureFormat.RGBA32, false)
                    { wrapMode = TextureWrapMode.Clamp, filterMode = Pixelated ? FilterMode.Point : FilterMode.Bilinear };
                Texture.SetPixels32(_pixels);
                Texture.Apply(false, false);
            }

            private int AmplitudeRow(double sample)
            {
                float amplitude = _pleth ? Mathf.Clamp01((float)sample) : .5f + Mathf.Clamp((float)sample, -1f, 1f) * .45f;
                return Mathf.RoundToInt(amplitude * (_height - 1));
            }

            private void RasterLive(double[] samples)
            {
                int previousRow = -1;
                for (int column = 0; column < _width; column++)
                {
                    int start = (column * samples.Length + _width - 1) / _width;
                    int end = ((column + 1) * samples.Length + _width - 1) / _width;
                    int firstInvalid = start;
                    while (firstInvalid < end && !double.IsNaN(samples[firstInvalid]) && !double.IsInfinity(samples[firstInvalid]))
                        firstInvalid++;
                    // Reserve a whole cell for the sweep gap or an invalid acquisition.
                    if (start == end || firstInvalid < end) { previousRow = -1; continue; }

                    if (previousRow < 0) previousRow = AmplitudeRow(samples[start]);
                    int low = _fillBelow ? 0 : previousRow, high = previousRow;
                    for (int i = start; i < end; i++)
                    {
                        int row = AmplitudeRow(samples[i]);
                        low = Math.Min(low,row);
                        high = Math.Max(high,row);
                        previousRow = row;
                    }
                    for (int y = low; y <= high; y++) _pixels[y * _width + column] = _ink;
                    HasSignal = true;
                }
            }

            private void RasterFine(double[] samples,int offset,int count,float rowsPerMillivolt)
            {
                // Keep the same samples and centers. Add ink only on enlarged, calibrated
                // paper so a one-pixel rule cannot swallow a small deflection on a 4K screen.
                _stroke = _fineSweep ? 1.42f : rowsPerMillivolt > 0
                    ? Math.Min(2.04f,1.02f+rowsPerMillivolt*.0048f) : .96f;
                float baseline = (_height - 1) * .5f;
                float gain = rowsPerMillivolt > 0 ? rowsPerMillivolt : (_height - 1) * .45f;
                float previousX = 0, previousY = 0;
                bool connected = false;
                for (int n = 0; n < count; n++)
                {
                    double value = samples[offset+n];
                    if (double.IsNaN(value) || double.IsInfinity(value))
                    {
                        connected = false;
                        continue;
                    }
                    // Edges of a calibrated page correspond to integer times. Sample
                    // n is recorded at n / Hz, with the final sample one tick from its end.
                    float x = rowsPerMillivolt > 0 || _fineSweep
                        ? (n + (_fineSweep ? .5f : 0)) * _width / count - .5f
                        : n * (_width-1f) / (count-1);
                    float y = Mathf.Clamp(baseline+(float)value*gain,0,_height-1);
                    if (connected) FineLine(previousX,previousY,x,y);
                    else CoverAt(Mathf.RoundToInt(x),y,false);
                    previousX = x;
                    previousY = y;
                    connected = true;
                    HasSignal = true;
                }

                // Reserve a visible pixel for missing input even when multiple samples
                // land in one column. The live erase gap follows the same rule.
                for (int n=0; n<count; n++)
                {
                    double value = samples[offset+n];
                    if (!double.IsNaN(value) && !double.IsInfinity(value)) continue;
                    int x = rowsPerMillivolt > 0 || _fineSweep
                        ? Math.Min(_width-1,n*_width/count)
                        : Mathf.RoundToInt(n*(_width-1f)/(count-1));
                    for (int y=0; y<_height; y++) _pixels[y*_width+x] = default;
                }
            }

            private void FineLine(float x0,float y0,float x1,float y1)
            {
                bool steep = Math.Abs(y1-y0) > Math.Abs(x1-x0);
                if (steep) { (x0,y0) = (y0,x0); (x1,y1) = (y1,x1); }
                if (x1 < x0) { (x0,x1) = (x1,x0); (y0,y1) = (y1,y0); }
                int first = Mathf.RoundToInt(x0), last = Mathf.RoundToInt(x1);
                float span = x1 - x0;
                for (int n=first; n<=last; n++)
                {
                    float fraction = span > 0 ? Mathf.Clamp01((n-x0)/span) : 0;
                    CoverAt(n,y0+(y1-y0)*fraction,steep);
                }
            }

            private void CoverAt(int major,float minor,bool steep)
            {
                int center = Mathf.RoundToInt(minor);
                int reach = _stroke>1.5f ? 2 : 1;
                for (int n=center-reach; n<=center+reach; n++)
                {
                    int x = steep ? n : major, y = steep ? major : n;
                    if (x < 0 || y < 0 || x >= _width || y >= _height) continue;
                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(_stroke-Math.Abs(n-minor))*_ink.a);
                    int pixel = y * _width + x;
                    if (alpha > _pixels[pixel].a) _pixels[pixel] = new Color32 { r = _ink.r, g = _ink.g, b = _ink.b, a = alpha };
                }
            }

            public void Dispose()
            {
                if (Texture != null) UnityEngine.Object.Destroy(Texture);
                Texture = null;
            }
        }

        private static void Fill(Rect rect, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void EnsureStyles()
        {
            bool compact = Screen.width < 1120 || Screen.height < 645;
            if (_stylesReady && _compact == compact) return;
            _compact = compact;
            if (_ownsFont && _font != null) UnityEngine.Object.Destroy(_font);
            _font = BedsideTypography.NativeBodySource(_chinese);
            _ownsFont = _font == null;
            if (_ownsFont) _font = Font.CreateDynamicFontFromOSFont(_locale == "ja"
                ? new[] { "Noto Sans CJK JP", "Yu Gothic UI", "Meiryo" }
                : _locale == "ko" ? new[] { "Malgun Gothic", "Noto Sans CJK KR", "Apple SD Gothic Neo" }
                : _chinese ? new[] { "Noto Sans SC", "Microsoft YaHei UI", "Microsoft YaHei", "SimHei" }
                : new[] { "Noto Sans Medium", "Noto Sans", "Arial" }, 20);
            _typography.FallbackFont = _font;
            _label = new GUIStyle(GUI.skin.label) { fontSize = compact ? 20 : 18, wordWrap = true, padding = new RectOffset(0, 0, 0, 0) };
            _label.normal.textColor = Ink;
            if (_font != null) _label.font = _font;
            _small = new GUIStyle(_label) { fontSize = compact ? 18 : 16 };
            _small.normal.textColor = MutedInk;
            _archiveVitals = new GUIStyle(_label) { fontSize = 15, alignment = TextAnchor.MiddleLeft, wordWrap = false };
            _archivePressure = new GUIStyle(_archiveVitals) { fontSize = 16, fontStyle = FontStyle.Bold };
            _statusLine = new GUIStyle(_small) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
            _statusLine.normal.textColor = Ink;
            _phaseLine = new GUIStyle(_statusLine) { wordWrap = false };
            _monitorCaption = new GUIStyle(_small) { fontSize = 14 };
            _thoughtVoice = new GUIStyle(_monitorCaption) { alignment = TextAnchor.MiddleLeft };
            _thoughtVoice.normal.textColor = Ink;
            _monitorNote = new GUIStyle(_monitorCaption) { fontSize = 13 };
            _monitorWarning = new GUIStyle(_monitorNote);
            _monitorWarning.normal.textColor = WarningInk;
            _monitorUrgent = new GUIStyle(_monitorNote);
            _monitorUrgent.normal.textColor = DangerInk;
            _powerSummary = new GUIStyle(_small) { fontSize = 15 };
            _title = new GUIStyle(_label) { fontSize = 23, fontStyle = FontStyle.Bold };
            _lessonVoice = new GUIStyle(_label) { fontSize = compact ? 21 : 20, wordWrap = true, alignment = TextAnchor.MiddleLeft };
            _number = new GUIStyle(_label) { fontSize = 25, fontStyle = FontStyle.Bold, wordWrap = false };
            _monitorStyles = new[]
            {
                (_small,_monitorCaption,_number),
                ChannelStyles(EcgInk),
                ChannelStyles(PlethInk),
                ChannelStyles(ArterialInk),
                ChannelStyles(CapnographyInk),
                ChannelStyles(CuffInk),
                ChannelStyles(TemperatureInk)
            };
            _glassReadoutStyles = Array.ConvertAll(_monitorStyles,entry => new GUIStyle(entry.Number)
                { fontSize = 39, alignment = TextAnchor.MiddleLeft });
            _glassAlarmReadoutStyle = new GUIStyle(_glassReadoutStyles[(int)MonitorChannel.Ecg]);
            SetControlInk(_glassAlarmReadoutStyle,GlassBlack,GlassBlack,GlassBlack);
            _button = new GUIStyle(GUIStyle.none)
            {
                font = _font, fontSize = compact ? 20 : 17, fontStyle = FontStyle.Normal, wordWrap = true,
                alignment = TextAnchor.MiddleCenter, padding = new RectOffset(4,4,2,2)
            };
            SetControlInk(_button,Ink,new Color(1f,.90f,.65f,1f),new Color(.99f,.81f,.53f,1f));
            _stopKeyStyle = new GUIStyle(_button) { fontSize = 17, padding = new RectOffset(17,4,2,2) };
            SetControlInk(_stopKeyStyle,new Color(1f,.83f,.75f,1f),new Color(1f,.95f,.87f,1f),new Color(1f,.72f,.61f,1f));
            _roomRailKey = new GUIStyle(_button) { fontSize = 16 };
            _roomDeviceKey = new GUIStyle(_button) { fontSize = 15, padding = new RectOffset(4,4,25,3) };
            _diagnosisButton = new GUIStyle(_button)
            {
                alignment = TextAnchor.UpperCenter, padding = new RectOffset(3,3,2,1), fontSize = 16
            };
            SetControlInk(_roomRailKey,Ink,_button.hover.textColor,_button.active.textColor);
            SetControlInk(_roomDeviceKey,Ink,_button.hover.textColor,_button.active.textColor);
            SetControlInk(_diagnosisButton,Ink,_button.hover.textColor,_button.active.textColor);
            _diagnosisSummary = new GUIStyle(_small)
            {
                alignment = TextAnchor.MiddleCenter, fontSize = 14, wordWrap = false, richText = false
            };
            _diagnosisSummary.normal.textColor = Ink;
            _fullDiagnosisSummary = null;
            _readyHandover = new GUIStyle(GUIStyle.none)
            {
                font = _button.font, fontSize = _button.fontSize, fontStyle = _button.fontStyle,
                alignment = TextAnchor.MiddleCenter, wordWrap = true, padding = new RectOffset(17,4,2,2)
            };
            _handoverCaption.text = "";
            SetControlInk(_readyHandover,new Color(.77f,.94f,.73f,1f),
                new Color(.93f,1f,.84f,1f),new Color(.70f,.92f,.68f,1f));
            _disabledButton = new GUIStyle(_label)
                { alignment = TextAnchor.MiddleCenter, fontSize = _button.fontSize, fontStyle = _button.fontStyle };
            _disabledButton.normal.textColor = MutedInk;
            _quickUtilityButton = new GUIStyle(_button) { fontSize = 14 };
            SetControlInk(_quickUtilityButton,Ink,_button.hover.textColor,_button.active.textColor);
            _quickUtilityDisabled = new GUIStyle(_disabledButton) { fontSize = _quickUtilityButton.fontSize };
            _warning = new GUIStyle(_label); _warning.normal.textColor = WarningInk;
            _danger = new GUIStyle(_label) { fontStyle = FontStyle.Bold }; _danger.normal.textColor = DangerInk;
            _headerAlert = new GUIStyle(_label) { alignment = TextAnchor.MiddleLeft };
            // The first filed ECG can show a paper control before any chart has opened.
            CreateReportStyles();
            _stylesReady = true;
        }

        private static void SetControlInk(GUIStyle style,Color normal,Color hover,Color pressed)
        {
            style.normal.textColor = normal;
            style.hover.textColor = style.focused.textColor = hover;
            style.active.textColor = pressed;
        }

        private (GUIStyle, GUIStyle, GUIStyle) ChannelStyles(Color ink)
        {
            var label = new GUIStyle(_small);
            var compact = new GUIStyle(_monitorCaption);
            var number = new GUIStyle(_number);
            label.normal.textColor = compact.normal.textColor = number.normal.textColor = ink;
            return (label,compact,number);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ReleaseEnergyDial();
            CancelLocalProcedure();
            _procedureWindow.Dispose();
            _supportLines?.Dispose();
            _audio.Dispose();
            if (_filingPaperTexture != null) UnityEngine.Object.Destroy(_filingPaperTexture);
            _scene.Dispose();
            _typography.Dispose();
            _anatomy.Dispose();
            _ecgTrace.Dispose();
            _plethTrace.Dispose();
            _morningFileTrace?.Dispose();
            ReleaseReviewStripTextures();
            ReleaseCriticalTextures();

            if (_ownsFont && _font != null) UnityEngine.Object.Destroy(_font);
        }
    }
}
