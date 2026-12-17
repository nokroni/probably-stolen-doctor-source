using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        internal enum ControlTone { Navigation, Assessment, Treatment, Resuscitation, Handover, Paper, Warning }

        private static bool HasTextButtonFace(string caption) =>
            !string.IsNullOrWhiteSpace(caption);

        private static ControlTone ProcedureTone(CriticalAction action) => action switch
        {
            CriticalAction.Examine or CriticalAction.TwelveLead or CriticalAction.Arterial or CriticalAction.Scan or
                CriticalAction.SampleGlucose or CriticalAction.SampleChemistry or CriticalAction.ReviewPort or
                CriticalAction.InspectExposure or CriticalAction.ReseatProbe or CriticalAction.CheckDigitFlow =>
                ControlTone.Assessment,
            CriticalAction.Ventilate or CriticalAction.StopVentilator or CriticalAction.IsolatePower or
                CriticalAction.ToggleSync or CriticalAction.GiveEpinephrine => ControlTone.Resuscitation,
            CriticalAction.BookCrew or CriticalAction.MoveToCot => ControlTone.Handover,
            _ => ControlTone.Treatment
        };

        internal static void DrawControlFace(Rect rect,ControlTone tone,bool enabled,Vector2 pointer,
            bool selected = false,bool workflow = false)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool hover = enabled && rect.Contains(pointer);
            bool held = hover && GUIUtility.hotControl != 0;
            if (tone == ControlTone.Paper)
            {
                Color stock = !enabled ? PaperColor(211,201,176) : selected ? PaperColor(176,204,193) :
                    held ? PaperColor(179,152,111) : hover ? PaperColor(247,227,179) : PaperColor(221,195,148);
                Fill(rect,stock);
                return;
            }

            // Categories follow the ward's slate, sensor, amber, alarm and handover inks.
            // Keep the whole face opaque so passing paperwork and patient art cannot muddy the label.
            var (face,edge) = tone switch
            {
                ControlTone.Assessment => (PaperColor(40,96,83),PaperColor(137,206,183)),
                ControlTone.Treatment when workflow => (PaperColor(32,86,89),PaperColor(117,207,199)),
                ControlTone.Treatment or ControlTone.Warning => (PaperColor(111,74,34),PaperColor(233,184,105)),
                ControlTone.Resuscitation => (PaperColor(118,56,56),PaperColor(239,158,146)),
                ControlTone.Handover => (PaperColor(66,91,46),PaperColor(183,212,143)),
                _ => (PaperColor(52,72,96),PaperColor(166,191,220))
            };
            if (!enabled && workflow)
            {
                face = PaperColor(54,61,61);
                edge = PaperColor(124,137,135);
            }
            else if (!enabled)
            {
                face = MixControlColor(face,PaperColor(38,40,42),.38f);
                edge = MixControlColor(edge,PaperColor(114,122,122),.45f);
            }
            else if (hover)
            {
                face = held ? MixControlColor(face,Background,.22f) : MixControlColor(face,edge,.10f);
                edge = MixControlColor(edge,Ink,.24f);
            }
            // A dark outer keyline keeps the frame visible against bright paper and equipment.
            // The colored inner frame distinguishes neighboring keys over the ward's midtone art.
            Fill(rect,Background);
            Fill(new Rect(rect.x+1,rect.y+1,rect.width-2,rect.height-2),edge);
            float left = hover ? 4 : 3;
            Fill(new Rect(rect.x+left,rect.y+2,rect.width-left-2,rect.height-4),face);
        }

        private static Color MixControlColor(Color from,Color to,float amount) =>
            new Color(from.r+(to.r-from.r)*amount,from.g+(to.g-from.g)*amount,from.b+(to.b-from.b)*amount,1);
    }
}
