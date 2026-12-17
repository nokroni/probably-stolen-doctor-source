using System;
using System.Collections.Generic;
using UnityEngine;
using ProbablyStolenDoctor.Clinic;
using static ProbablyStolenDoctor.Texts;

namespace ProbablyStolenDoctor.UI
{
    /// <summary>Plays the loader's registered clips on independent clinic-owned channels.</summary>
    internal sealed class BedsideAudio : IDisposable
    {
        private const string ModId = "probably_stolen_doctor";
        internal const string DeviceSwitch = "doctor-infusion-click";
        internal const string PaperTouch = "doctor-paper-slide";
        internal const string InstrumentGrip = "doctor-instrument-grip";
        internal const string InstrumentReturn = "doctor-instrument-return";
        internal const string SplintSlide = "doctor-splint-slide";
        internal const string LayerSettle = "doctor-layer-settle";
        internal const string RapidLayerSettle = "doctor-rapid-layer-settle";
        internal const string DressingGrip = "doctor-cloth-grip";
        private const string DressingFastener = "doctor-dressing-fastener";
        private const double AlarmPhraseGap = .12;
        private const float ClothDuringLayerCue = .10f;
        private LoadedMod _mod;
        private GameObject _speakers;
        private enum Channel { Ecg, Alarm, Cuff, Foley, Ventilator, Compressor, Capacitor, Procedure, Ecmo }
        private AudioSource _ecg, _alarm, _cuff, _foley, _dressingAccent, _dressingLayer, _ventilator, _compressor, _capacitor;
        private AudioSource _procedureMotion;
        private AudioSource _ecmo;
        private bool _ecmoFlow;
        private string _motionClip;
        private GameObject _clothSpeaker;
        private AudioSource _clothCarrier;
        private AudioClip _clothSilence;
        private ClothFriction _cloth;
        private bool _clothUnavailable;
        private float _motionUntil;
        private int _lastMotionFrame;
        private bool _muted, _suspended, _disposed, _faulted;
        private readonly HashSet<string> _reportedClips = new HashSet<string>(StringComparer.Ordinal);
        private readonly MonitorAlarm[] _playedAlarms = new MonitorAlarm[(int)MonitorAlarmChannel.Count];
        private readonly double[] _playedAt = new double[(int)MonitorAlarmChannel.Count];
        private int _playingChannel = -1;
        private MonitorAlarmLevel _playingLevel;
        private double _nextAlert, _alertEnds;
        private double _layerCueEnds;
        private double _nextCuffLookup;
        private double _nextLoopLookup;
        public bool Available { get; private set; } = true;
        internal bool Suspended => _suspended;
        internal int FoleySequence { get; private set; }
        public string Status { get { return T(Available ? "Observation-based audio ready" : "Native sound unavailable · visual alerts remain active"); } }
        public bool Muted
        {
            get { return _muted; }
            set { _muted = value; if (value) Stop(); }
        }

        public BedsideAudio(string modDirectory)
        {
            // The loader decodes Sounds/*.wav asynchronously and owns the clips for this mod.
            // Resolve its table on first playback, after game initialization.
        }

        public void SetSuspended(bool value)
        {
            if (_suspended == value) return;
            _suspended = value;
            if (value) Stop();
        }

        private ClinicSession _tonePatient;
        private readonly MonitorAlarm[] _quietAlarms = new MonitorAlarm[(int)MonitorAlarmChannel.Count];
        private double _quietUntil;
        internal bool EcgOnly { get; private set; }
        internal int QuietSeconds => Math.Max(0,(int)Math.Ceiling(_quietUntil-Time.unscaledTime));
        internal float BeatGain = 1f, AlarmGain = 1f;
        internal void SwitchToneSource()
        {
            EcgOnly = !EcgOnly;
            PulseTone = !EcgOnly && _tonePatient != null && ReliablePulse(_tonePatient.View);
        }
        internal void ToggleQuiet(ClinicSession session)
        {
            if (QuietSeconds > 0) { _quietUntil = 0; _nextAlert = 0; return; }
            _quietUntil = Time.unscaledTime + 15;
            for (int i=0; i<_quietAlarms.Length; i++) _quietAlarms[i] = session.GetMonitorAlarm((MonitorAlarmChannel)i);
            _alarm?.Stop();
            _nextAlert = _alertEnds = 0;
            _playingChannel = -1;
            Array.Clear(_playedAlarms,0,_playedAlarms.Length);
        }
        private double _lastBeat = -1;
        internal bool PulseTone { get; private set; }
        internal static float PulsePitch(double saturation) =>
            (float)((625 + 345 * Math.Max(0,Math.Min(1,(saturation-75)/23))) / 970);
        internal void SelectBeatSource(ClinicSession session)
        {
            if (_tonePatient != session)
            {
                _tonePatient = session;
                _quietUntil = 0;
                _lastBeat = -1;
                PulseTone = false;
            }
            // Hold the source through signal loss. An electrical beat must not imply a returning pulse.
            if (!EcgOnly && ReliablePulse(session.View)) PulseTone = true;
        }
        private static bool ReliablePulse(ClinicView v) => v.OximeterConnected &&
            v.PulseRate.Validity == MeasurementValidity.Reliable && v.OxygenSaturation.Validity == MeasurementValidity.Reliable &&
            !double.IsNaN(v.OxygenSaturation.Value) && v.PulseRate.Value > 0;
        internal void MonitorBeat(ClinicSession session, ClinicEvent evt)
        {
            if (_muted || _suspended || _disposed || session.View.Time - evt.Time >= .25 || evt.Time - _lastBeat < .16) return;
            if (PulseTone)
            {
                if (evt.Kind != ClinicEventKind.OpticalBeat || !ReliablePulse(session.View)) return;
                Play("monitor-pleth",Channel.Ecg,PulsePitch(session.View.OxygenSaturation.Value));
            }
            else if (evt.Kind == ClinicEventKind.EcgQrs && session.CanHearQrs) EcgBeat();
            else return;
            _lastBeat = evt.Time;
        }

        public void EcgBeat()
        {
            if (!_muted && !_suspended && !_disposed) Play("monitor-pulse", Channel.Ecg);
        }

        public bool Alert(bool clinical)
        {
            if (_muted || _suspended || _disposed) return false;
            return BeginAlarm(clinical ? MonitorAlarmLevel.Urgent : MonitorAlarmLevel.Technical, -1, true);
        }

        public void FollowMonitorAlarms(ClinicSession session, bool patientThreat)
        {
            if (_disposed) return;
            bool canPlay = !_muted && !_suspended;
            double now = Time.unscaledTime;
            int chosen = -1;
            MonitorAlarm choice = default;
            bool monitorUrgent = false;
            for (int i = 0; i < (int)MonitorAlarmChannel.Count; i++)
            {
                var channel = (MonitorAlarmChannel)i;
                MonitorAlarm observed = channel == MonitorAlarmChannel.Patient ?
                    session.ObservePatientAlarm(patientThreat && !monitorUrgent) : session.GetMonitorAlarm(channel);
                if (observed.Level == MonitorAlarmLevel.Urgent && channel != MonitorAlarmChannel.Power) monitorUrgent = true;
                if (_quietUntil > now)
                {
                    if (observed.Level == MonitorAlarmLevel.Urgent && !observed.Matches(_quietAlarms[i]))
                        _quietUntil = 0;
                    _quietAlarms[i] = observed;
                }
                if (!canPlay) continue;
                if (i == _playingChannel && !observed.Matches(_playedAlarms[i]))
                {
                    _alarm?.Stop();
                    _nextAlert = _alertEnds = now;
                    _playingChannel = -1;
                }
                if (observed.Level < MonitorAlarmLevel.Technical) { _playedAlarms[i] = default; continue; }
                if (_playedAlarms[i].Matches(observed) && now - _playedAt[i] < ReminderInterval(observed.Level)) continue;
                if (chosen < 0 || observed.Level > choice.Level || observed.Level == choice.Level && _playedAt[i] < _playedAt[chosen])
                { chosen = i; choice = observed; }
            }
            if (!canPlay) return;
            SetDucked(now < _alertEnds);
            if (_quietUntil > now || AlarmGain <= 0) return;
            if (chosen >= 0 && (!monitorUrgent || choice.Level > MonitorAlarmLevel.Technical) &&
                BeginAlarm(choice.Level,chosen,!_playedAlarms[chosen].Matches(choice)))
            {
                if (AudioListener.volume > 0) session.RecordAudibleAlarm((MonitorAlarmChannel)chosen,choice);
                if (choice.Level == MonitorAlarmLevel.Urgent && chosen != (int)MonitorAlarmChannel.Power)
                {
                    // A single triplet represents the simultaneous red readings on this monitor.
                    for (int i=0; i<(int)MonitorAlarmChannel.Count; i++)
                    {
                        if (i == chosen || i == (int)MonitorAlarmChannel.Patient || i == (int)MonitorAlarmChannel.Power) continue;
                        var other = session.GetMonitorAlarm((MonitorAlarmChannel)i);
                        if (other.Level != MonitorAlarmLevel.Urgent) continue;
                        _playedAlarms[i] = other;
                        _playedAt[i] = now;
                        if (AudioListener.volume > 0) session.RecordAudibleAlarm((MonitorAlarmChannel)i,other);
                    }
                }
                _playedAlarms[chosen] = choice;
                _playedAt[chosen] = now;
            }
        }

        private static double ReminderInterval(MonitorAlarmLevel level)
            => level == MonitorAlarmLevel.Urgent ? 3.20 : level == MonitorAlarmLevel.Warning ? 2.75 : 9;

        private bool BeginAlarm(MonitorAlarmLevel level, int index, bool newEpisode)
        {
            double now = Time.unscaledTime;
            // A disposition cue can replace the monitor alarm for the ended case.
            // A newly acquired higher-priority alert can interrupt a lower one.
            // Repeating alerts leave space for the other channel's complete phrase.
            if (now < _nextAlert && index >= 0 && !(newEpisode && now < _alertEnds && level > _playingLevel)) return false;
            bool power = index == (int)MonitorAlarmChannel.Power;
            string sound = power ? "signal-quality-doublet" : level == MonitorAlarmLevel.Urgent ? "critical-observation-alert" :
                level == MonitorAlarmLevel.Warning ? "monitor-warning" : "signal-quality-doublet";
            float pitch = index == (int)MonitorAlarmChannel.Ecg ? 1.08f : index == (int)MonitorAlarmChannel.Oxygen ? .97f :
                index == (int)MonitorAlarmChannel.Arterial ? .79f : index == (int)MonitorAlarmChannel.Capnography ? .89f : power ? .68f : 1f;
            if (!Play(sound, Channel.Alarm, pitch))
            {
                _nextAlert = now + .25;
                return false;
            }
            _playingChannel = index;
            _playingLevel = level;
            double duration = power ? .25 : level == MonitorAlarmLevel.Urgent ? .48 : level == MonitorAlarmLevel.Warning ? .38 : .25;
            _alertEnds = now + duration / pitch;
            _nextAlert = _alertEnds + AlarmPhraseGap;
            SetDucked(true);
            return true;
        }

        private static bool IsClothMotion(string clip) => clip is "doctor-cloth-wind" or "doctor-cloth-unwind";

        private float ClothGain(bool alarm) => (alarm ? .36f : .84f) *
            (Time.unscaledTime < _layerCueEnds ? ClothDuringLayerCue : 1f);

        private void SetDucked(bool duck)
        {
            float level = duck ? .44f : 1f;
            if (_ecg != null) _ecg.volume = level * BeatGain;
            if (_alarm != null) _alarm.volume = AlarmGain;
            if (_cuff != null) _cuff.volume = level;
            if (_foley != null) _foley.volume = duck ? .38f : .78f;
            // The brief alignment texture retains its movement level under an alarm.
            float cloth = ClothGain(duck);
            if (_procedureMotion != null) _procedureMotion.volume = IsClothMotion(_motionClip) ? cloth :
                duck && _motionClip != SplintSlide ? .36f : .84f;
            _cloth?.SetGain(cloth);
            if (_ventilator != null) _ventilator.volume = duck ? .28f : .62f;
            if (_compressor != null) _compressor.volume = duck ? .28f : .70f;
            if (_ecmo != null) _ecmo.volume = duck ? .21f : .55f;
            if (_capacitor != null) _capacitor.volume = duck ? .28f : .72f;
        }

        internal void EquipmentCue(ClinicEventKind kind)
        {
            string clip = kind switch
            {
                ClinicEventKind.ExamStarted => "doctor-exam-cloth",
                ClinicEventKind.ExamCompleted => "doctor-exam-page",
                ClinicEventKind.LeadsAttached => "doctor-adhesive",
                ClinicEventKind.ProbeAttached => "doctor-probe-clip",
                ClinicEventKind.CuffReleased => "doctor-cuff-valve",
                ClinicEventKind.CapacitorReady => "doctor-relay",
                ClinicEventKind.ShockDelivered => "doctor-defib-snap",
                ClinicEventKind.CompressionTap => "doctor-compression-pad",
                ClinicEventKind.DressingSecured => DressingFastener,
                ClinicEventKind.BraceLatched => "doctor-brace-latch",
                ClinicEventKind.CoreLatched => "doctor-relay",
                ClinicEventKind.DoseOpened => "doctor-pack-seal",
                ClinicEventKind.SyringeInjected => "doctor-syringe-plunger",
                ClinicEventKind.SkinPrepared => "doctor-skin-swab",
                ClinicEventKind.PadsSeated => "doctor-pad-tack",
                ClinicEventKind.CuffWrapped => "doctor-cuff-strap",
                ClinicEventKind.ObservedMaskLeak => "doctor-mask-leak",
                ClinicEventKind.CapacitorDisarmed => "doctor-charge-release",
                ClinicEventKind.InfusionConnected => DeviceSwitch,
                ClinicEventKind.CotLatched => "doctor-cot-latch",
                ClinicEventKind.SensorReleased => "doctor-sensor-release",
                ClinicEventKind.CuffInterrupted => "doctor-cuff-abort",
                ClinicEventKind.BagBreath => "doctor-bag-breath",
                ClinicEventKind.SpontaneousBreath => "doctor-patient-breath",
                ClinicEventKind.DeviceLatched => "doctor-tool-seat",
                ClinicEventKind.CoreDriveEngaged => "doctor-core-drive",
                ClinicEventKind.TransducerContact => "doctor-transducer-contact",
                ClinicEventKind.CarriageParked => "doctor-carriage-park",
                ClinicEventKind.CarriageInterrupted => InstrumentReturn,
                _ => null
            };
            if (clip != null) AnimationCue(clip);
        }

        internal void AnimationCue(string key) => TryAnimationCue(key);

        internal bool TryAnimationCue(string key) => !_suspended && ControlCue(key);

        // A player can still handle paperwork and equipment while the clinical clock is stopped.
        internal bool ControlCue(string key)
        {
            if (_muted || _disposed || !Play(key,Channel.Foley)) return false;
            FoleySequence++;
            return true;
        }

        // MouseDrag events arrive at the display rate. Renewing a loop extends its life without
        // restarting the clip. A stationary held pointer emits no input on most desktop systems.
        internal void MoveProcedure(string clip,float pitch)
        {
            if (clip == null || _muted || _suspended || _disposed)
            {
                if (_procedureMotion != null && (_motionClip != null || _procedureMotion.isPlaying)) _procedureMotion.Stop();
                _motionClip = null;
                _cloth?.Quiet();
                return;
            }
            _motionUntil = Time.unscaledTime + .10f;
            _lastMotionFrame = Time.frameCount;
            if (!_clothUnavailable && _cloth!=null && _clothCarrier.isPlaying && IsClothMotion(clip))
            {
                if (_procedureMotion!=null && _procedureMotion.isPlaying) _procedureMotion.Stop();
                bool reversing=clip=="doctor-cloth-unwind";
                _cloth.Move(reversing,pitch);
                _motionClip=clip;
                if (_reportedClips.Add(reversing ? "mixer-unwind" : "mixer-wind"))
                    UnityEngine.Debug.Log("[Doctor Training] Dressing mixer "+clip+", prior audio block: "+_cloth.HasMixed);
                return;
            }
            _cloth?.Quiet();
            if (_motionClip == clip && _procedureMotion != null && _procedureMotion.isPlaying)
            {
                _procedureMotion.pitch = pitch;
                return;
            }
            if (_procedureMotion != null) _procedureMotion.Stop();
            _motionClip = Play(clip,Channel.Procedure,pitch) ? clip : null;
            SetDucked(Time.unscaledTime < _alertEnds);
        }

        internal void ExpireProcedureMotion()
        {
            // Update runs before the next IMGUI drag. A slow frame can outlast the quiet
            // interval even while the pointer moves on every frame. Give that drag one
            // frame to arrive. Explicit holds, release, mute and suspension stop at once.
            if (_motionClip != null && Time.unscaledTime >= _motionUntil &&
                unchecked(Time.frameCount - _lastMotionFrame) > 1)
                MoveProcedure(null,0);
        }

        internal void FollowPoweredEquipment(bool ventilating,bool compressing,bool charging,float chargeProgress,bool ecmoFlow = false)
        {
            if (_muted || _suspended || _disposed) return;
            double now = Time.unscaledTime;
            bool attempt = now >= _nextLoopLookup;
            if (attempt && !_clothUnavailable)
            {
                try { WarmCloth(); }
                catch (Exception error)
                {
                    _clothUnavailable=true;
                    _cloth?.Quiet();
                    UnityEngine.Debug.LogWarning("[Doctor Training] Dressing mixer unavailable: "+error.Message);
                }
            }
            UpdateMotor(_ventilator,Channel.Ventilator,"doctor-vent-loop",ventilating,attempt,1);
            UpdateMotor(_compressor,Channel.Compressor,"doctor-compressor-loop",compressing,attempt,1);
            UpdateMotor(_capacitor,Channel.Capacitor,"doctor-charge-loop",charging,attempt,.68f + .60f * chargeProgress);
            UpdateMotor(_ecmo,Channel.Ecmo,"doctor-ecmo-loop",ecmoFlow,attempt || !_ecmoFlow,1);
            _ecmoFlow = ecmoFlow;
            if (attempt) _nextLoopLookup = now + .25;
            SetDucked(now < _alertEnds);
        }

        private void UpdateMotor(AudioSource source,Channel channel,string clip,bool running,bool attempt,float pitch)
        {
            if (!running) { if (source != null && source.isPlaying) source.Stop(); return; }
            if (source != null && source.isPlaying) { source.pitch = pitch; return; }
            if (attempt) Play(clip,channel,pitch);
        }

        public void SetCuffMeasuring(bool running)
        {
            if (!running || _muted || _suspended || _disposed)
            {
                if (_cuff != null && _cuff.isPlaying) _cuff.Stop();
                _nextCuffLookup = 0;
                return;
            }
            if (_faulted || (_cuff != null && _cuff.isPlaying) || Time.unscaledTime < _nextCuffLookup) return;
            // The loader registers clips asynchronously. Retry quietly during the same measurement.
            _nextCuffLookup = Time.unscaledTime + .5;
            Play("nibp-cuff-pump", Channel.Cuff);
        }

        private bool Play(string key, Channel target, float pitch = 1f)
        {
            if (_faulted) return false;
            // Scale individual one-shots so an accent cannot change the earlier turns already playing.
            float oneShotGain = key == RapidLayerSettle ? 1.259f : key == DressingFastener ? 1.94f : 1f;
            if (key == DressingGrip)
                oneShotGain = Time.unscaledTime < _alertEnds ? 5.75f : .78f/.90f;
            if (key == RapidLayerSettle) key = LayerSettle;
            try
            {
                FindMod();
                AudioClip clip;
                if (_mod == null || _mod.Sounds == null || !_mod.Sounds.TryGetValue(key, out clip) || clip == null)
                {
                    if (target <= Channel.Cuff) Available = false;
                    return false;
                }
                if (_speakers == null)
                {
                    _speakers = new GameObject("Doctor bedside monitor speaker");
                    // Keep it with the mod loader across shop/title scene changes.
                    _speakers.transform.SetParent(ModLoader.Instance.transform, false);
                    _ecg = _speakers.AddComponent<AudioSource>();
                    _alarm = _speakers.AddComponent<AudioSource>();
                    _cuff = _speakers.AddComponent<AudioSource>();
                    _foley = MotorSource(false);
                    _dressingAccent = MotorSource(false);
                    _dressingAccent.volume = .90f;
                    _dressingLayer = MotorSource(false);
                    _dressingLayer.volume = _dressingAccent.volume;
                    _ventilator = MotorSource(true);
                    _compressor = MotorSource(true);
                    _ecmo = MotorSource(true);
                    _capacitor = MotorSource(true);
                    _procedureMotion = MotorSource(true);
                    _ecg.playOnAwake = false;
                    _alarm.playOnAwake = false;
                    _cuff.playOnAwake = false;
                    _cuff.loop = true;
                }
                AudioSource channel = target switch
                {
                    Channel.Ecg => _ecg,
                    Channel.Alarm => _alarm,
                    Channel.Cuff => _cuff,
                    Channel.Ventilator => _ventilator,
                    Channel.Compressor => _compressor,
                    Channel.Ecmo => _ecmo,
                    Channel.Capacitor => _capacitor,
                    Channel.Procedure => _procedureMotion,
                    Channel.Foley when key == LayerSettle => _dressingLayer,
                    Channel.Foley when key is DressingFastener or DressingGrip => _dressingAccent,
                    _ => _foley
                };
                channel.pitch = pitch;
                if (target == Channel.Foley)
                {
                    if (key == LayerSettle)
                    {
                        // A new fold replaces the preceding fold's tail on its own voice.
                        // The winding loop, pickup, clasp and alert keep playing independently.
                        if (channel.isPlaying) channel.Stop();
                        if (clip.frequency > 0)
                        {
                            AudioSettings.GetDSPBufferSize(out int samples,out _);
                            int rate = AudioSettings.outputSampleRate;
                            _layerCueEnds = Time.unscaledTime + (double)clip.samples / clip.frequency +
                                (rate > 0 ? (double)samples / rate : 0);
                        }
                    }
                    SetDucked(Time.unscaledTime < _alertEnds);
                    channel.PlayOneShot(clip,oneShotGain);
                }
                else
                {
                    channel.clip = clip;
                    channel.Play();
                }
                bool playing = target == Channel.Foley || channel.isPlaying;
                if (target <= Channel.Cuff) Available = playing;
                if (playing && _reportedClips.Add(key))
                {
                    UnityEngine.Debug.Log("[Doctor Training] Monitor playback started: " + key);
                }
                return playing;
            }
            catch (Exception error) { DisableAudio(error); return false; }
        }

        private void FindMod()
        {
            if (_mod!=null) return;
            foreach (LoadedMod loaded in ModLoader.Mods)
                if (loaded.Manifest!=null && loaded.Manifest.ID==ModId) { _mod=loaded; return; }
        }

        private void WarmCloth()
        {
            int rate=AudioSettings.outputSampleRate;
            if (rate<=0) return;
            if (_cloth==null)
            {
                FindMod();
                if (_mod?.Sounds==null || !_mod.Sounds.TryGetValue("doctor-cloth-wind",out var wind) ||
                    !_mod.Sounds.TryGetValue("doctor-cloth-unwind",out var unwind) || wind==null || unwind==null ||
                    wind.loadState!=AudioDataLoadState.Loaded || unwind.loadState!=AudioDataLoadState.Loaded ||
                    wind.channels!=1 || unwind.channels!=1 || wind.samples<=0 || unwind.samples<=0) return;
                var forward=new float[wind.samples];
                var backward=new float[unwind.samples];
                if (!wind.GetData(forward,0) || !unwind.GetData(backward,0))
                    throw new InvalidOperationException("The loaded mono dressing clips could not provide their samples.");
                _clothSpeaker=new GameObject("Doctor dressing speaker");
                _clothSpeaker.transform.SetParent(ModLoader.Instance.transform,false);
                _clothCarrier=_clothSpeaker.AddComponent<AudioSource>();
                _clothCarrier.playOnAwake=false;
                _clothCarrier.loop=true;
                _clothSilence=AudioClip.Create("Doctor dressing carrier",1024,1,rate,false);
                _clothCarrier.clip=_clothSilence;
                _cloth=_clothSpeaker.AddComponent<ClothFriction>();
                _cloth.Configure(forward,wind.frequency,backward,unwind.frequency,rate);
            }
            else _cloth.SetOutputRate(rate);
            if (!_clothCarrier.isPlaying)
            {
                _cloth.SetGain(ClothGain(Time.unscaledTime<_alertEnds));
                _clothCarrier.Play();
            }
        }

        private AudioSource MotorSource(bool loop)
        {
            var source = _speakers.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            return source;
        }

        public void Stop(bool keepOneShots = false)
        {
            MoveProcedure(null,0);
            if (_clothCarrier!=null && _clothCarrier.isPlaying) _clothCarrier.Stop();
            _nextAlert = _alertEnds = 0;
            _layerCueEnds = 0;
            _playingChannel = -1;
            _playingLevel = MonitorAlarmLevel.None;
            Array.Clear(_playedAlarms, 0, _playedAlarms.Length);
            Array.Clear(_playedAt, 0, _playedAt.Length);
            _nextCuffLookup = 0;
            _nextLoopLookup = 0;
            _ecmoFlow = false;
            try
            {
                if (_ecg != null) _ecg.Stop();
                if (_alarm != null) _alarm.Stop();
                if (_cuff != null) _cuff.Stop();
                if (!keepOneShots)
                {
                    _foley?.Stop();
                    _dressingAccent?.Stop();
                    _dressingLayer?.Stop();
                }
                if (_ventilator != null) _ventilator.Stop();
                if (_compressor != null) _compressor.Stop();
                if (_ecmo != null) _ecmo.Stop();
                if (_capacitor != null) _capacitor.Stop();
                SetDucked(false);
            }
            catch (Exception error) { DisableAudio(error); }
        }

        private void DisableAudio(Exception error)
        {
            Available = false;
            if (_faulted) return;
            _faulted = true;
            UnityEngine.Debug.LogWarning("[Doctor Training] Monitor audio unavailable: " + error.Message);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
            if (_clothSpeaker!=null) UnityEngine.Object.Destroy(_clothSpeaker);
            if (_clothSilence!=null) UnityEngine.Object.Destroy(_clothSilence);
            if (_speakers != null) UnityEngine.Object.Destroy(_speakers);
        }
    }
}
