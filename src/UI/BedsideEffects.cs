using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private bool _steadyAlarm;
        private static readonly Rect AlertLamp = new Rect(222,14,115,30);
        private void DrawBedsideLamp(Rect lamp)
        {
            if (Event.current.type != EventType.Repaint || !LiveCare) return;
            float severity = ObservedDistress(_session);
            if (severity <= 0) return;
            bool urgent = severity > .3f;
            Fill(lamp,urgent ? new Color(.55f,.09f,.09f,1) : new Color(.42f,.27f,.05f,1));
            Fill(new Rect(lamp.x+4,lamp.y+4,5,22),urgent ? DangerInk : WarningInk);
            int count=0;
            for (var channel=MonitorAlarmChannel.Ecg;channel<=MonitorAlarmChannel.Capnography;channel++)
                if (_session.GetMonitorAlarm(channel).Level>=MonitorAlarmLevel.Warning) count++;
            ReadableLabel(new Rect(lamp.x+13,lamp.y,lamp.width-16,lamp.height),
                Texts.T(urgent ? "! Critical" : "! Watch")+(count>1 ? " +"+(count-1) : ""),_small,fit:true);
        }

        private static float ObservedDistress(ClinicSession session)
        {
            var view = session.View;
            if (session.Manikin || view.Stage != ClinicStage.Active && view.Stage != ClinicStage.Recovery) return 0;
            if (IsObservedLifeThreat(session)) return .48f;
            // Only the clinical rows feed the lamp. Power and signal-loss notices keep
            // their own device indicators even when clinically important.
            bool warning = false;
            for (var channel = MonitorAlarmChannel.Ecg; channel <= MonitorAlarmChannel.Capnography; channel++)
            {
                var level = session.GetMonitorAlarm(channel).Level;
                if (level == MonitorAlarmLevel.Urgent) return .48f;
                warning |= level == MonitorAlarmLevel.Warning;
            }
            return warning ? .22f : 0;
        }

        private void DrawShockResponse(Rect portrait)
        {
            if (Event.current.type != EventType.Repaint || !LiveCare || _session.View.LastShockTime < 0) return;
            double age = _session.WaveformTime - _session.View.LastShockTime;
            if (age < 0 || age >= .40) return;
            float strength = (float)(1 - age / .40);
            Color lamp = new Color(.93f, .80f, .51f, .86f * strength);
            // Only the bed and the discharge indicator catch the light, for a single fading pulse.
            Fill(portrait, new Color(.99f, .91f, .68f, .25f * strength * strength));
            Fill(new Rect(portrait.x, portrait.y + portrait.height - 2, portrait.width, 2), lamp);
            if (_defibOpen) Fill(MobileFace(843, DefibPanelTop + 93, 387, 3), lamp);
        }
    }
}
