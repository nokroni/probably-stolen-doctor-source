using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private enum AccessoryFace { None, Cuff, Thermometer, Dressing }
        private AccessoryFace _accessoryFace;
        private BodyPart _cuffWrappedAt;
        private static readonly Color InstrumentShell = new Color(.35f,.42f,.39f,1);
        private static readonly Color InstrumentShade = new Color(.24f,.30f,.29f,1);

        private bool CloseAccessoryFace()
        {
            if (_accessoryFace == AccessoryFace.None) return false;
            _accessoryFace = AccessoryFace.None;
            return true;
        }

        private bool AccessoryAtSite => _accessoryFace == AccessoryFace.Thermometer && _selectedPart == BodyPart.Head ||
            _accessoryFace == AccessoryFace.Cuff && (_selectedPart == BodyPart.LeftUpperArm || _selectedPart == BodyPart.RightUpperArm) ||
            _accessoryFace == AccessoryFace.Dressing && _selectedPart == _dressingSite;

        private void DrawCuffOpener(Rect rect,bool active)
        {
            if (IsLesson)
            {
                BodyAction(rect,_cuff,active && !_session.View.CuffMeasuring,ClinicalAction.MeasureCuff);
                return;
            }

            if (ProcedureControl(rect,Texts.T("Open pressure cuff"),active,
                EquipmentIssue(ClinicalAction.MeasureCuff) ?? _session.ClinicalSiteIssue(ClinicalAction.MeasureCuff,_selectedPart),
                tone:ControlTone.Assessment))
            {
                if (Workflow) WorkCuff(_selectedPart);
                else _accessoryFace = AccessoryFace.Cuff;
            }
        }

        private void DrawThermometerOpener(bool active)
        {
            string issue = _session.TemperatureMode != ThermometerMode.None ? null : _fitted[ThermalMonitorSlot] ?
                ThermalPowerIssue : "Fit a thermometer to the bedside rack.";
            if (ProcedureControl(WardSiteField(new Rect(425,460,209,34)),Texts.T("Open thermometer"),active,issue,
                tone:ControlTone.Assessment))
                _accessoryFace = AccessoryFace.Thermometer;
            DrawHandheldTemperature(WardSiteField(new Rect(643,460,150,34)));
        }

        private void DrawAccessoryFace(bool active)
        {
            bool compact = HasSilvaVisit && _accessoryFace == AccessoryFace.Cuff;
            float height = _accessoryFace == AccessoryFace.Dressing ? 299 : compact ? 168 : 204;
            var face = WardAccessoryField(new Rect(421,289,376,height));
            Frame(face);
            Fill(WardAccessoryField(new Rect(428,296,361,height-17)),InstrumentShade);
            Fill(WardAccessoryField(new Rect(431,299,355,height-25)),InstrumentShell);
            Fill(WardAccessoryField(new Rect(434,300,346,2)),Grid);
            string title = _accessoryFace == AccessoryFace.Dressing ? "Choose a bandage" :
                _accessoryFace == AccessoryFace.Cuff ? "Pressure cuff" :
                _session.TemperatureMode == ThermometerMode.Continuous ? "Thermal monitor" :
                _session.TemperatureMode == ThermometerMode.Digital ? "Digital thermometer" : "Mercury thermometer";
            ReadableLabel(WardAccessoryField(new Rect(443,306,281,26)),Texts.T(title),_small);
            if (Button(WardAccessoryField(new Rect(744,302,38,32)),_close,active))
            {
                CloseAccessoryFace();
                return;
            }

            if (_accessoryFace == AccessoryFace.Cuff) DrawCuffFace(active,compact);
            else if (_accessoryFace == AccessoryFace.Dressing) DrawDressingFace(active);
            else DrawThermometerFace(active);
        }

        private void DrawCuffFace(bool active,bool compact)
        {
            float readout = compact ? 335 : 345;
            float controls = compact ? 399 : 422;
            if (!CpImage(4,WardAccessoryField(new Rect(441,readout+1,110,58)),_session.CuffStroke,7))
            {
                Fill(WardAccessoryField(new Rect(441,readout+2,82,59)),Background);
                Fill(WardAccessoryField(new Rect(445,readout+7,74,49)),InstrumentShade);
            }
            Fill(WardAccessoryField(new Rect(548,readout+29,15,5)),Background);
            Fill(WardAccessoryField(new Rect(557,readout,222,compact ? 60 : 66)),Background);
            DrawGlassNumber(WardAccessoryField(new Rect(571,readout+5,196,53)),_bp,MonitorChannel.Cuff);

            bool wrapped = _cuffWrappedAt == _selectedPart;
            string issue = EquipmentIssue(ClinicalAction.MeasureCuff) ?? _session.ClinicalSiteIssue(ClinicalAction.MeasureCuff,_selectedPart);
            if (ProcedureControl(WardAccessoryField(new Rect(442,controls,155,42)),Texts.T(wrapped ? "Cuff wrapped" : "Wrap cuff"),
                active && !wrapped && !_session.View.CuffMeasuring && !_session.View.HandsBusy,issue,tone:ControlTone.Assessment))
            {
                _cuffWrappedAt = _selectedPart;
                _audio.EquipmentCue(ClinicEventKind.CuffWrapped);
            }
            var start = WardAccessoryField(new Rect(606,controls,170,42));
            if (Workflow && !wrapped && !compact)
            {
                if (ProcedureControl(start,Texts.T("Wrap and measure"),active && !_session.View.CuffMeasuring &&
                    !_session.View.HandsBusy && MayUse(ClinicalAction.MeasureCuff),issue,tone:ControlTone.Assessment))
                {
                    _cuffWrappedAt = _selectedPart;
                    _audio.EquipmentCue(ClinicEventKind.CuffWrapped);
                    Act(ClinicalAction.MeasureCuff);
                }
            }
            else BodyAction(start,_cuff,active && wrapped && !_session.View.CuffMeasuring,ClinicalAction.MeasureCuff);
        }

        private void DrawThermometerFace(bool active)
        {
            ThermometerMode mode = _session.TemperatureMode;
            bool running = _session.TemperatureRunning;
            int wait = (int)Math.Ceiling(_session.TemperaturePendingSeconds);
            bool measuring = !running && wait > 0;
            bool onlyThermal = mode == ThermometerMode.None && _fitted[ThermalMonitorSlot];
            string caption = measuring ? Format("Measuring · {0}s",wait) :
                mode == ThermometerMode.Continuous || onlyThermal ? Texts.T("Connect temperature probe") : Texts.T("Take temperature");
            string issue = mode != ThermometerMode.None ? _session.TemperatureIssue :
                onlyThermal ? ThermalPowerIssue : "Fit a thermometer to the bedside rack.";

            Fill(WardAccessoryField(new Rect(441,350,77,66)),Background);
            // The glass model has a bulb and scale. Electronics have a dark
            // case and a status lamp.
            if (mode == ThermometerMode.Mercury)
            {
                Fill(WardAccessoryField(new Rect(470,356,13,42)),InstrumentShell);
                Fill(WardAccessoryField(new Rect(474,359,4,44)),WarningInk);
                Fill(WardAccessoryField(new Rect(467,397,20,12)),WarningInk);
                for (int i=0;i<5;i++) Fill(WardAccessoryField(new Rect(481,361+i*7,7,2)),Grid);
            }
            else
            {
                Fill(WardAccessoryField(new Rect(459,358,42,47)),InstrumentShell);
                Fill(WardAccessoryField(new Rect(465,364,30,18)),Background);
                Fill(WardAccessoryField(new Rect(487,389,7,6)),running ? EcgInk : Grid);
                Fill(WardAccessoryField(new Rect(477,403,5,10)),Grid);
            }
            Fill(WardAccessoryField(new Rect(530,350,248,66)),Background);
            if (!DrawHandheldTemperature(WardAccessoryField(new Rect(542,367,224,36))))
                ReadableLabel(WardAccessoryField(new Rect(542,367,224,36)),Texts.T("Temp · —"),
                    _monitorStyles[(int)MonitorChannel.Temperature].Label);

            if (!running && ProcedureControl(WardAccessoryField(new Rect(442,422,334,42)),caption,active && !measuring,issue,
                tone:ControlTone.Assessment))
            {
                ReadEquipment();
                if (_session.TemperatureMode == mode) _session.TryMeasureTemperature(mode);
                RefreshText();
            }
        }

        private bool DrawHandheldTemperature(Rect reading)
        {
            if (_session.TemperatureLive || double.IsNaN(_session.TemperatureCelsius)) return false;
            string caption = _session.TemperatureRunning || _session.LastTemperatureMode == ThermometerMode.Continuous ?
                "Last temp · {0:0.0} °C" : "Temp · {0:0.0} °C";
            ReadableLabel(reading,Format(caption,_session.TemperatureCelsius),
                _monitorStyles[(int)MonitorChannel.Temperature].Label);
            return true;
        }
    }
}
