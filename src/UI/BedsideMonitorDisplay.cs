using System;
using System.Globalization;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private static readonly Color GlassBlack = new Color(.018f,.025f,.023f,1f);
        private static readonly Color GlassRule = new Color(.087f,.125f,.107f,1f);
        private static readonly Color M2Case = new Color(.41f,.44f,.34f,1f);
        private static readonly Color M3Case = new Color(.29f,.36f,.40f,1f);
        private static readonly Color M4Case = new Color(.23f,.27f,.26f,1f);
        private static readonly Color ScreenSeal = new Color(.075f,.085f,.08f,1f);
        private static readonly Rect MonitorHousing = new Rect(808,55,461,307);
        private static readonly string[] MonitorArtwork = {
            "doctor_bedside_monitor_m2", "doctor_bedside_monitor_m3", "doctor_bedside_monitor_m4"
        };
        private Texture2D[] _monitorArtwork;
        private GUIStyle[] _glassReadoutStyles;
        private GUIStyle _glassAlarmReadoutStyle;
        private Rect ActiveMonitorBounds => InteractiveWard ? ProjectWardArt(WardMonitorArt) : MonitorHousing;
        private const float MonitorReadoutHeight=46, TemperatureColumn=118, MonitorColumnGap=8;
        private static bool TemperatureOnGlass(int model, ClinicSession monitor) =>
            model==4 && (monitor.TemperatureRunning || monitor.LastTemperatureMode==ThermometerMode.Continuous);

        private void DrawMonitorLabel(Rect rect,string text,GUIStyle style)
        {
            Observe(rect,"text",text,false);
            // Monitor legends and readouts keep their common device face.
            _typography.Label(rect,text,style,chinese:false,display:true,fit:true,device:true);
        }

        private void DrawBedsideMonitor() => DrawBedsideMonitor(_session,_model);

        private void DrawBedsideMonitor(ClinicSession monitor,int model,Rect? bounds = null)
        {
            if (Event.current.type != EventType.Repaint) return;
            Rect housing = bounds ?? ActiveMonitorBounds;
            if (model < 2)
            {
                if (InteractiveWard) return;
                Fill(housing,ScreenSeal);
                DrawMonitorLabel(MonitorPart(housing,20,19,407,27),Texts.T("MONITOR —"),_monitorNote);
                return;
            }
            Rect glass = MonitorGlassBounds(model,housing);
            ClinicView view = monitor.View;
            bool rackSession = monitor == _session;
            var power = monitor.GetMonitorAlarm(MonitorAlarmChannel.Power);
            string equipmentIssue = rackSession ? MonitorIssue : null;
            bool powered = equipmentIssue == null && power.Level == MonitorAlarmLevel.None;
            if (powered && InteractiveWard && housing.Equals(ActiveMonitorBounds)) DrawBackupPool(housing);
            DrawMonitorHousing(glass,powered,model,housing);
            if (!powered)
            {
                DrawMonitorLabel(new Rect(glass.x+10,glass.y+8,glass.width-20,23),Texts.T("POWER OFF"),_monitorWarning);
                if (glass.Contains(_pointer)) _hoverReason = equipmentIssue ?? power.Message;
                return;
            }

            int channels = model == 2 ? 2 : model == 3 ? 3 : 4;
            bool alarmPhase = model >= 3 && (_steadyAlarm || Time.unscaledTime % 1f < .5f);
            float rowHeight = (glass.height-MonitorReadoutHeight) / channels;
            Rect Row(int index) => new Rect(glass.x+6,glass.y+rowHeight*index,glass.width-12,rowHeight);

            Rect ecg = Row(0);
            var ecgAlarm = monitor.GetMonitorAlarm(MonitorAlarmChannel.Ecg);
            Rect ecgGraph = DrawGlassWave(ecg,"ECG",_ecgTrace,view.EcgConnected,
                MonitorChannel.Ecg,ecgAlarm,view.EcgConnected ? "NO SIGNAL" : "LEADS OFF");
            DrawGlassReading(ecg,"HR","bpm",rackSession ? _hr : Value(view.HeartRate,"0"),MonitorChannel.Ecg,
                maximumHeight:39,inverted:alarmPhase && ecgAlarm.Level >= MonitorAlarmLevel.Warning);
            if (rackSession) DrawSyncMarkers(ecgGraph);

            Rect pleth = Row(1);
            var oxygenAlarm = monitor.GetMonitorAlarm(MonitorAlarmChannel.Oxygen);
            bool oxygenInverted = alarmPhase && oxygenAlarm.Level >= MonitorAlarmLevel.Warning;
            DrawGlassWave(pleth,"PLETH",_plethTrace,view.OximeterConnected,
                MonitorChannel.Pleth,oxygenAlarm,view.OximeterConnected ? "NO SIGNAL" : "PROBE OFF",
                monitor.CompressionOximetry,monitor.HeldOximetry);
            DrawGlassReading(pleth,"SpO₂","%",rackSession ? _spo2 : Value(view.OxygenSaturation,"0"),MonitorChannel.Pleth,
                maximumHeight:34,pair:true,inverted:oxygenInverted);
            DrawGlassReading(pleth,"PR","bpm",rackSession ? _pulse : Value(view.PulseRate,"0"),MonitorChannel.Pleth,
                maximumHeight:26,pair:true,second:true,inverted:oxygenInverted);

            if (channels >= 3)
            {
                Rect arterial = Row(2);
                var arterialAlarm = monitor.GetMonitorAlarm(MonitorAlarmChannel.Arterial);
                DrawGlassWave(arterial,"ABP",_arterialTrace,monitor.ArtConnected,
                    MonitorChannel.Arterial,arterialAlarm,null);
                double steadyPressure = monitor.NonpulsatileArterialPressure;
                string pressure = double.IsNaN(steadyPressure) ?
                    NumberOrDash(monitor.ArtSystolic)+"/"+NumberOrDash(monitor.ArtDiastolic) :
                    steadyPressure.ToString("0",CultureInfo.InvariantCulture);
                DrawGlassReading(arterial,double.IsNaN(steadyPressure) ? "SYS/DIA" : "MAP","mmHg",pressure,MonitorChannel.Arterial,
                    maximumHeight:23,inverted:alarmPhase && arterialAlarm.Level >= MonitorAlarmLevel.Warning);
            }
            if (channels == 4)
            {
                Rect capno = Row(3);
                var capnoAlarm = monitor.GetMonitorAlarm(MonitorAlarmChannel.Capnography);
                DrawGlassWave(capno,"EtCO₂",_co2Trace,monitor.CapnographyConnected,
                    MonitorChannel.Capnography,capnoAlarm,null);
                if (capno.Contains(_pointer) && monitor.CapnogramFinding.Length > 0 &&
                    capnoAlarm.Level == MonitorAlarmLevel.None)
                    _hoverReason = monitor.CapnogramFinding;
                DrawGlassReading(capno,"","mmHg",NumberOrDash(monitor.ExpiredCO2),MonitorChannel.Capnography,
                    maximumHeight:27,pair:true,inverted:alarmPhase && capnoAlarm.Level >= MonitorAlarmLevel.Warning);
                DrawGlassReading(capno,"RR","rpm",NumberOrDash(monitor.MeasuredBreathRate),MonitorChannel.Capnography,
                    maximumHeight:24,pair:true,second:true);
            }

            var bottom = new Rect(glass.x+6,glass.y+rowHeight*channels,glass.width-12,42);
            bool showTemperature = TemperatureOnGlass(model,monitor);
            const float temperatureWidth = TemperatureColumn, columnGap = MonitorColumnGap;
            var cuffRow = bottom;
            if (showTemperature) cuffRow.width -= temperatureWidth+columnGap;
            Fill(new Rect(bottom.x,bottom.y,bottom.width,1),GlassRule);
            DrawGlassCuff(cuffRow,view,rackSession ? _bp : Value(view.Systolic,"0")+" / "+Value(view.Diastolic,"0"));
            if (bottom.Contains(_pointer) && rackSession && _bpAge.Length > 0) _hoverReason = _bpAge;
            if (showTemperature)
            {
                float temperatureLeft = bottom.xMax-temperatureWidth;
                DrawMonitorLabel(new Rect(temperatureLeft,bottom.y+2,66,17),"TEMP °C",
                    _monitorStyles[(int)MonitorChannel.Temperature].CompactLabel);
                bool measured = !double.IsNaN(monitor.TemperatureCelsius);
                string status = monitor.TemperatureLive ? "" : measured ? "LAST" : "MEAS";
                DrawMonitorLabel(new Rect(temperatureLeft+66,bottom.y+2,46,17),Texts.T(status),_monitorNote);
                string temperature = !measured ? "--" :
                    monitor.TemperatureCelsius.ToString("0.0",CultureInfo.InvariantCulture);
                DrawGlassNumber(new Rect(temperatureLeft,bottom.y+20,104,17),temperature,MonitorChannel.Temperature);
            }
        }

        private void DrawGlassCuff(Rect row,ClinicView view,string pressure)
        {
            var caption = _monitorStyles[(int)MonitorChannel.Cuff].CompactLabel;
            const float gap = 8;
            float labelWidth = Math.Min(76,row.width*.22f);
            float valueX = row.x+3+labelWidth+gap;
            float statusWidth = Math.Min(60,row.width*.20f);
            float valueWidth = Math.Min(142,row.xMax-gap-statusWidth-valueX);
            float statusX = valueX+valueWidth+gap;
            DrawMonitorLabel(new Rect(row.x+3,row.y+2,labelWidth,18),"NIBP",caption);
            DrawMonitorLabel(new Rect(row.x+3,row.y+23,labelWidth,16),"mmHg",caption);
            DrawGlassNumber(new Rect(valueX,row.y+5,valueWidth,32),pressure,MonitorChannel.Cuff);
            string age = double.IsNaN(view.Systolic.Value) ? "" :
                ((int)Math.Min(999,view.Systolic.Age)).ToString(CultureInfo.InvariantCulture)+" s";
            string status = view.CuffMeasuring ? "MEAS" :
                view.CuffStatus != null && view.CuffStatus.StartsWith("Could not measure",StringComparison.Ordinal) ? "ERR" : "";
            DrawMonitorLabel(new Rect(statusX,row.y+2,statusWidth,16),Texts.T(status),_monitorNote);
            DrawMonitorLabel(new Rect(statusX,row.y+23,statusWidth,16),age,_monitorNote);
        }

        // Coordinates within the three baked housings keep live glass and hardware aligned.
        private static Rect MonitorPart(Rect housing,float x,float y,float width,float height)
        {
            float horizontal = housing.width/MonitorHousing.width;
            float vertical = housing.height/MonitorHousing.height;
            return new Rect(housing.x+x*horizontal,housing.y+y*vertical,width*horizontal,height*vertical);
        }

        private static Rect MonitorGlassBounds(int model,Rect? housing = null)
        {
            Rect bounds = housing ?? MonitorHousing;
            return model == 2 ? MonitorPart(bounds,24,21,413,254) :
                model == 3 ? MonitorPart(bounds,17,20,427,263) : MonitorPart(bounds,12,15,437,270);
        }

        private void DrawMonitorHousing(Rect glass,bool powered,int model,Rect? housing = null)
        {
            Rect bounds = housing ?? MonitorHousing;
            if (Event.current.type == EventType.Repaint)
            {
                Texture2D artwork = MonitorHousingArtwork(model);
                if (artwork != null) GUI.DrawTexture(bounds,artwork,ScaleMode.StretchToFill,true);
                else
                {
                    Fill(bounds,Background);
                    DrawPlainMonitorHousing(bounds,glass,model);
                }
            }
            Fill(glass,GlassBlack);
            var lower = MonitorPart(bounds,26,288,36,14);
            DrawMonitorLabel(lower,"M"+model,_monitorNote);
            DrawMonitorLabel(MonitorPart(bounds,68,286,69,16),Texts.T(_audio.BeatGain == 0 ? "OFF" :
                _audio.PulseTone ? "PR TONE" : "ECG TONE"),_monitorNote);
            if (_audio.QuietSeconds > 0 || _audio.AlarmGain == 0)
                DrawMonitorLabel(MonitorPart(bounds,142,286,100,16),_audio.AlarmGain == 0 ? Texts.T("ALM OFF") :
                    Format("ALM {0} s",_audio.QuietSeconds),_monitorWarning);
            DrawCarmichealPlate(MonitorPart(bounds,249,286,102,14));
            Color light = powered ? EcgInk : ScreenSeal;
            if (model == 2) Fill(MonitorPart(bounds,428,288,10,5),light);
            else if (model == 3) Fill(MonitorPart(bounds,386,288,6,5),light);
            else Fill(MonitorPart(bounds,388,288,19,4),light);
        }

        // Ink on the case stays visible after power loss. The same CP stencil fits the smaller AED lid.
        private static readonly Color MakerPlate = new Color(.15f,.18f,.17f,1f);
        private static readonly Color MakerMetal = new Color(.81f,.81f,.70f,1f);

        private static void DrawCarmichealStamp(Rect bounds)
        {
            if (Event.current.type != EventType.Repaint) return;
            Fill(bounds,MakerPlate);
            float pitch = Math.Min(bounds.width/12f,bounds.height/7f);
            float x = bounds.x+(bounds.width-9*pitch)*.5f, y = bounds.y+(bounds.height-5*pitch)*.5f;
            void Bar(int col,int row,int width,int height) =>
                Fill(new Rect(x+col*pitch,y+row*pitch,width*pitch,height*pitch),MakerMetal);
            Bar(0,0,4,1);
            Bar(0,1,1,3);
            Bar(0,4,4,1);
            Bar(5,0,1,5);
            Bar(6,0,3,1);
            Bar(8,1,1,1);
            Bar(6,2,3,1);
        }

        private void DrawCarmichealPlate(Rect plate)
        {
            float stampWidth = plate.height*1.65f;
            if (Event.current.type == EventType.Repaint) Fill(plate,MakerPlate);
            DrawCarmichealStamp(new Rect(plate.x,plate.y,stampWidth,plate.height));
            DrawMonitorLabel(new Rect(plate.x+stampWidth,plate.y,plate.width-stampWidth-3,plate.height),
                "CARMICHEAL",_monitorNote);
        }

        private Texture2D MonitorHousingArtwork(int model)
        {
            if (_monitorArtwork == null)
            {
                foreach (var mod in ModLoader.Mods)
                {
                    if (mod.Manifest?.ID != DoctorMod.ModId || mod.Textures == null) continue;
                    _monitorArtwork = new Texture2D[MonitorArtwork.Length];
                    for (int index = 0; index < MonitorArtwork.Length; index++)
                    {
                        if (!mod.Textures.TryGetValue(MonitorArtwork[index],out var image) || image == null ||
                            image.width != MonitorHousing.width || image.height != MonitorHousing.height) continue;
                        image.filterMode = FilterMode.Point;
                        _monitorArtwork[index] = image;
                    }
                    break;
                }
            }
            return _monitorArtwork?[Math.Min(model-2,MonitorArtwork.Length-1)];
        }

        private void DrawPlainMonitorHousing(Rect r,Rect glass,int model)
        {
            Color shell = model == 2 ? M2Case : model == 3 ? M3Case : M4Case;
            Fill(new Rect(r.x+3,r.y+3,r.width-6,r.height-6),shell);
            Fill(new Rect(r.x+6,r.y+4,r.width-12,3),model == 2 ? WarningInk : Edge);
            Fill(new Rect(r.x+6,r.y+r.height-9,r.width-12,6),ScreenSeal);
            Fill(new Rect(glass.x-4,glass.y-4,glass.width+8,glass.height+8),ScreenSeal);
            // Reserve the bottom bezel for the model, sound source and alarm status.
            Fill(MonitorPart(r,14,286,230,16),ScreenSeal);
            if (model==4) Fill(MonitorPart(r,133,4,189,3),PlethInk);
            for (int i=0;i<4;i++) Fill(MonitorPart(r,362+i*5,291,3,7),ScreenSeal);
        }

        private Rect DrawGlassWave(Rect row,string label,WaveformTexture trace,bool connected,MonitorChannel ink,
            MonitorAlarm alarm,string idle,bool compressionEstimate = false,bool heldReading = false)
        {
            float traceWidth = row.width-126;
            var graph = SnapTraceRect(new Rect(row.x+2,row.y+17,traceWidth-6,row.height-21));
            DrawMonitorLabel(new Rect(row.x+3,row.y+1,65,18),label,_monitorStyles[(int)ink].CompactLabel);
            string status = alarm.Level == MonitorAlarmLevel.None ? (connected && trace.HasSignal ? null : idle) : GlassAlarmCode(alarm);
            status = Texts.T(status);
            if (compressionEstimate)
                status = alarm.Level >= MonitorAlarmLevel.Technical ? Format("CPR EST   {0}",status) : Texts.T("CPR EST");
            if (heldReading) status = Texts.T("LAST   AWAIT PULSE");
            if (status != null)
                DrawMonitorLabel(new Rect(row.x+71,row.y+1,traceWidth-78,18),status,
                    alarm.Level == MonitorAlarmLevel.Urgent ? _monitorUrgent :
                    alarm.Level >= MonitorAlarmLevel.Technical ? _monitorWarning : _monitorNote);
            if (alarm.Level != MonitorAlarmLevel.None && row.Contains(_pointer)) _hoverReason = alarm.Message;
            if (Event.current.type != EventType.Repaint) return graph;
            Fill(new Rect(row.x,row.y+row.height-1,row.width,1),GlassRule);
            float rule = 1f / _canvasScale;
            for (int i=1;i<8;i++)
                Fill(new Rect(SnapTracePixel(graph.x+graph.width*i/8),graph.y,rule,graph.height),GlassRule);
            Fill(new Rect(graph.x,SnapTracePixel(graph.y+graph.height*.5f),graph.width,rule),GlassRule);
            if (connected && trace.HasSignal) GUI.DrawTexture(graph,trace.Texture,ScaleMode.StretchToFill,true);
            return graph;
        }

        private static string GlassAlarmCode(MonitorAlarm alarm)
        {
            switch (alarm.Message)
            {
                case "Check ECG rhythm": return "!! RHYTHM";
                case "ABP pulse not detected": return "!! NO PULSE";
                case "No breath detected": return "!! APNEA";
                case "Compression artifact": return "CPR ARTIFACT";
                case "ECG amplifier recovering": return "RESTORING";
                case "ECG leads off": case "ECG leads unstable": return "LEADS OFF";
                case "SpO₂ probe off": return "PROBE OFF";
                case "SpO₂ signal weak": return "WEAK SIGNAL";
                case "SpO₂ awaiting pulse signal": return "AWAIT PULSE";
                case "ABP line disconnected": case "CO₂ line disconnected": return "LINE OFF";
                case "ABP zeroing": return "ZERO";
                case "Awaiting CO₂ sample": return "AWAIT SAMPLE";
            }
            if (alarm.Message.EndsWith(" low",StringComparison.Ordinal))
                return alarm.Level == MonitorAlarmLevel.Urgent ? "!! LOW" : "! LOW";
            if (alarm.Message.EndsWith(" high",StringComparison.Ordinal))
                return alarm.Level == MonitorAlarmLevel.Urgent ? "!! HIGH" : "! HIGH";
            return alarm.Level == MonitorAlarmLevel.Urgent ? "!!" : "!";
        }

        private void DrawGlassReading(Rect row,string title,string unit,string value,MonitorChannel channel,
            int maximumHeight,bool pair=false,bool second=false,bool inverted=false)
        {
            float x = row.x+row.width-121+(second ? 61 : 0);
            float valueWidth = pair ? 56 : 115;
            var label = _monitorStyles[(int)channel].CompactLabel;
            float unitWidth = unit == "mmHg" ? 52 : unit.Length>2 ? 32 : 15;
            float titleWidth = valueWidth-unitWidth-(unit == "mmHg" ? 4 : 0);
            DrawMonitorLabel(new Rect(x,row.y+1,titleWidth,18),title,label);
            DrawMonitorLabel(new Rect(x+valueWidth-unitWidth,row.y+1,unitWidth,18),unit,_monitorNote);
            float height = Math.Min(maximumHeight,row.height-22);
            DrawGlassNumber(new Rect(x,row.y+19,valueWidth,height),value,channel,inverted);
        }

        private void DrawGlassNumber(Rect slot,string value,MonitorChannel channel,bool inverted=false)
        {
            var style = _glassReadoutStyles[(int)channel];
            if (inverted && Event.current.type == EventType.Repaint) Fill(slot,style.normal.textColor);
            DrawMonitorLabel(slot,value,inverted ? _glassAlarmReadoutStyle : style);
        }
    }
}
