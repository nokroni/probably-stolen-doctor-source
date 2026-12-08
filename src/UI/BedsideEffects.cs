using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private Texture2D _distressEdges;

        // The centre is transparent so a worsening patient never obscures the trace or the controls.
        private static Texture2D MakeDistressEdges()
        {
            const int width = 160, height = 93;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                double dx = Math.Abs(2.0 * x / (width - 1) - 1);
                double dy = Math.Abs(2.0 * y / (height - 1) - 1);
                double edge = Math.Max(0, (Math.Pow(dx,4) + Math.Pow(dy,4) - .60) / 1.40);
                if (edge <= 0) continue;
                // Alternating half-steps keep the vignette in the room art's small palette.
                double dither = ((x ^ y) & 1) * .5;
                float alpha = (float)(Math.Floor(edge * 8 + dither) / 8);
                pixels[y * width + x] = new Color(.46f, .115f, .10f, alpha);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void DrawDistressEdges()
        {
            if (Event.current.type != EventType.Repaint || !LiveCare) return;
            float intensity = ObservedDistress(_session);
            if (intensity <= 0) return;
            if (_distressEdges == null) _distressEdges = MakeDistressEdges();
            Color previous = GUI.color;
            GUI.color = new Color(1, 1, 1, intensity);
            GUI.DrawTexture(new Rect(0, 0, Width, Height), _distressEdges);
            GUI.color = previous;
        }

        private static float ObservedDistress(ClinicSession session)
        {
            var view = session.View;
            if (session.Manikin || view.Stage != ClinicStage.Active && view.Stage != ClinicStage.Recovery) return 0;
            if (IsObservedLifeThreat(view)) return .48f;
            // Only the clinical rows feed the vignette. Power and signal-loss notices keep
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
            if (_defibOpen) Fill(new Rect(843, DefibPanelTop + 93, 387, 3), lamp);
        }
    }
}
