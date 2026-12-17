using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        // Animations consume treatment clocks. They never advance treatment, power or stock.
        internal double BagRemaining(bool blood) => blood
            ? Clamp((_bloodEnd-_time)/TransfusionSeconds,0,1)
            : Clamp((_pumpEnd-_time)/8,0,1);
        internal int CuffStroke => _cuffWork<=0 ? 0 : (int)Math.Round(6*Math.Sin(Math.PI*Clamp(_cuffWork/_cuffCycleSeconds,0,1)));
        internal int BellowsStroke => !VentilatorRunning ? 0 : (int)Math.Round(3-3*Math.Cos(2*Math.PI*VentCycles));
    }
}

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private static readonly string[] CpKeys={"doctor_cp_ecmo","doctor_cp_ventilator","doctor_cp_diagnostics",
            "doctor_cp_dial","doctor_cp_cuff","doctor_cp_core","doctor_cp_barrel",
            "doctor_cp_panel","doctor_cp_cart","doctor_cp_mount","doctor_ward_compressor_fitted","doctor_cp_glow"};
        private Texture2D[] _cpImages;
        private bool CpImage(int slot,Rect r,int index=0,int frames=1,bool flip=false)
        {
            if (Event.current.type!=EventType.Repaint) return false;
            BindCpImages();
            var image=_cpImages[slot];
            if (image==null || frames<=0 || image.width%frames!=0 || index<0 || index>=frames) return false;
            float step=1f/frames;
            GUI.DrawTextureWithTexCoords(r,image,new Rect((flip?index+1:index)*step,0,flip?-step:step,1));
            return true;
        }
        private void BindCpImages()
        {
            if (_cpImages==null)
            {
                _cpImages=new Texture2D[CpKeys.Length];
                foreach (var mod in ModLoader.Mods)
                {
                    if (mod.Manifest?.ID!=DoctorMod.ModId || mod.Textures==null) continue;
                    for (int i=0;i<CpKeys.Length;i++)
                        if (mod.Textures.TryGetValue(CpKeys[i],out var tex) && tex!=null)
                        { tex.filterMode=FilterMode.Point; _cpImages[i]=tex; }
                    break;
                }
            }
        }

        private bool DrawArchDetail(bool running,bool fitting,bool fitted,bool fault)
        {
            if (Event.current.type!=EventType.Repaint) return true;
            const float scale=1.9f;
            var body=MobileFace(833,541,80*scale,44*scale);
            if (fitting) return CpImage(9,body,(int)Math.Round(6*_session.CompressorFitProgress),7);
            BindCpImages();
            var tex=_cpImages[10];
            if (tex==null || tex.width!=104 || tex.height!=48) return false;
            float motion=running ? (float)_session.View.CompressionDepth : 0;
            GUI.DrawTextureWithTexCoords(new Rect(body.x+29*scale,body.y+5.6f*motion*scale,22*scale,32*scale),
                tex,new Rect(82f/104,16f/48,22f/104,32f/48));
            GUI.DrawTextureWithTexCoords(body,tex,new Rect(0,4f/48,80f/104,44f/48));
            Fill(new Rect(body.x+33*scale,body.y+10*scale,5*scale,2*scale),
                fault ? WarningInk : running ? EcgInk : fitted ? ChargeLamp : MutedInk);
            return true;
        }

        private bool AnimatedProp(string id,Rect bounds)
        {
            switch (id)
            {
                case "doctor_ward_ecmo":
                    return _session.EcmoRunning && CpImage(0,bounds,(int)(_session.WaveformTime*12)%8,8);
                case "doctor_ward_ventilator":
                    return _session.VentilatorRunning && CpImage(1,bounds,_session.BellowsStroke,7);
                case "doctor_ward_diagnostics":
                    return _session.MachineSeconds(CriticalAction.Scan)>0 &&
                        CpImage(2,bounds,5-Math.Abs(5-(int)(_session.WaveformTime*7)%10),6);
                default: return false;
            }
        }

        private void WardIndicators(string id,Rect bounds)
        {
            float sx=bounds.width/(id=="doctor_ward_pump" ? 60f : 100f);
            float sy=bounds.height/(id=="doctor_ward_pump" ? 90f : 76f);
            void Pixel(float x,float y,float width,float height,Color ink) =>
                Fill(new Rect(bounds.x+x*sx,bounds.y+y*sy,width*sx,height*sy),ink);
            if (id=="doctor_ward_pump")
            {
                double blood=_session.BagRemaining(true),flow=_session.BagRemaining(false);
                if (blood<=0 && flow<=0) return;
                float quantity=(float)(blood>0 ? blood : flow);
                Color liquid=blood>0 ? new Color(.65f,.24f,.20f,1) : new Color(.69f,.91f,.88f,1);
                float level=(float)Math.Ceiling(14*quantity);
                Pixel(33,40-level,12,level,liquid);
                Pixel(33,40-level,12,1,Ink);
                Pixel(38,42+(float)(1-quantity)*80%5,2,2,liquid);
            }
            if (id=="doctor_ward_ecmo")
            {
                Pixel(33,29,3,2,_session.EcmoRunning ? EcgInk : MutedInk);
                if (!_session.EcmoRunning) return;
                float phase=(float)(_session.WaveformTime*1.25%1);
                Pixel(24+10*phase,45,3,2,new Color(.89f,.45f,.33f,1));
                Pixel(54+5*phase,15,2,2,new Color(1,.70f,.48f,1));
            }
        }

        private bool _turningEnergy;
        private float _energyAnchor;
        private static readonly int DialId=0x435044;
        private void ReleaseEnergyDial()
        {
            if (_turningEnergy && GUIUtility.hotControl==DialId) GUIUtility.hotControl=0;
            _turningEnergy=false;
        }
        private void EnergyDial(Rect r,bool enabled)
        {
            int index=Math.Max(0,Array.IndexOf(ManualSettings,_session.View.SelectedJoules));
            if (!CpImage(3,r,index,5) && Event.current.type==EventType.Repaint)
                ReadableLabel(r,ManualSettings[index]+" J",_small,fit:true);
            Event e=Event.current;
            if (!enabled || !GUI.enabled) { ReleaseEnergyDial(); return; }
            bool inside=r.Contains(_pointer);
            if (inside || _turningEnergy) DrawWardOutline(r,Workflow ? WorkSelectionInk : BedsideHighlightInk);
            int step=0;
            if (inside && e.type==EventType.ScrollWheel)
            {
                step=-Math.Sign(e.delta.y); e.Use();
            }
            else if (inside && e.type==EventType.MouseDown && e.button==0 && GUIUtility.hotControl==0)
            {
                GUIUtility.hotControl=DialId; _turningEnergy=true;
                _energyAnchor=_pointer.x-_pointer.y;
                _audio.AnimationCue(BedsideAudio.InstrumentGrip); e.Use();
            }
            else if (_turningEnergy && e.type==EventType.MouseDrag)
            {
                float travel=_pointer.x-_pointer.y-_energyAnchor;
                if (Math.Abs(travel)>=13) { step=Math.Sign(travel); _energyAnchor=_pointer.x-_pointer.y; }
                e.Use();
            }
            else if (_turningEnergy && e.type==EventType.MouseUp) { ReleaseEnergyDial(); e.Use(); }
            int next=index+step;
            if (step==0 || next<0 || next>=ManualSettings.Length) return;
            ReadEquipment();
            if (DefibPadsAttached && DefibControlsIssue==null && _session.TrySelectShockEnergy(ManualSettings[next]))
            {
                _audio.AnimationCue(BedsideAudio.DeviceSwitch);
                RefreshText();
            }
        }
    }
}
