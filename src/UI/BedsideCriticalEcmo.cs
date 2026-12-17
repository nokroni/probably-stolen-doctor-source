using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private static readonly int EcmoSlot = Array.FindIndex(DoctorRack.Instruments,item => item.Id == "doctor_ecmo");
        private bool EcmoConsoleVisible => _session.EcmoRunning || WardFitted(CriticalGear.Ecmo);
        private string EcmoSupplyIssue => _criticalPowerIssues.TryGetValue(CriticalGear.Ecmo,out string why) ? why : null;
        private bool _confirmEcmoWithdrawal;

        private void DrawEcmoFace(bool active)
        {
            var display = Workflow ? new Rect(23,149,456,140) : new Rect(33,349,728,109);
            Fill(display,DefibScreen);
            Fill(new Rect(display.x+12,display.y+16,6,75),_session.EcmoRunning ? EcgInk : WarningInk);
            ReadableLabel(Workflow ? new Rect(49,163,414,53) : new Rect(66,360,675,36),Texts.T(_session.EcmoStatus),_title);
            string secondLine = _session.EcmoRunning ? Format("Circuit oxygen · {0:0}%",_session.EcmoOutletOxygen) :
                Texts.T(EcmoSupplyIssue ?? "Ashvin Medical");
            ReadableLabel(Workflow ? new Rect(49,222,414,50) : new Rect(66,404,675,34),secondLine,_label);
            DrawEcmoSwitch(Workflow ? new Rect(23,301,225,57) : new Rect(33,469,351,44),"VV oxygen support",EcmoMode.VenoVenous,active);
            DrawEcmoSwitch(Workflow ? new Rect(253,301,226,57) : new Rect(407,469,354,44),"VA circulation support",EcmoMode.VenoArterial,active);
            if (_session.EcmoRunning)
            {
                string reason = _session.EcmoIssue(EcmoMode.Clamped);
                ReadableLabel(Workflow ? new Rect(23,372,455,109) : new Rect(33,523,728,40),Texts.T(reason ?? "Ready to disconnect from the patient."),_label);
                if (reason == null)
                {
                    _confirmEcmoWithdrawal = false;
                    DrawEcmoSwitch(Workflow ? new Rect(23,512,456,63) : new Rect(33,571,728,46),"Disconnect ECMO",EcmoMode.Clamped,active);
                }
                else if (!_confirmEcmoWithdrawal)
                {
                    if (ProcedureControl(Workflow ? new Rect(253,512,226,63) : new Rect(407,571,354,46),Texts.T("Disconnect ECMO"),active,tone:ControlTone.Resuscitation))
                        _confirmEcmoWithdrawal = true;
                }
                else
                {
                    // Confirm away from the original target so a double click keeps the circuit running.
                    if (ProcedureControl(Workflow ? new Rect(23,512,225,63) : new Rect(33,571,351,46),Texts.T("Confirm disconnect"),active,tone:ControlTone.Resuscitation))
                    {
                        _confirmEcmoWithdrawal = false;
                        _session.TryWithdrawEcmo();
                        ShowProcedureResult();
                    }
                    if (ProcedureControl(Workflow ? new Rect(253,512,226,63) : new Rect(407,571,354,46),Texts.T("Keep ECMO running"),active,tone:ControlTone.Navigation))
                        _confirmEcmoWithdrawal = false;
                }
            }
            else _confirmEcmoWithdrawal = false;
        }

        private void DrawEcmoSwitch(Rect bounds,string label,EcmoMode mode,bool active)
        {
            string issue = _session.EcmoIssue(mode);
            if (!_session.EcmoRunning) issue = EcmoSupplyIssue ?? issue;
            if (!ProcedureControl(bounds,Texts.T(label),active,issue,tone:mode == EcmoMode.Clamped ?
                ControlTone.Handover : ControlTone.Resuscitation)) return;
            if (mode != EcmoMode.Clamped) PollCriticalGear();
            _confirmEcmoWithdrawal = false;
            _session.TryEcmo(mode,units => CriticalPower(CriticalGear.Ecmo,units));
            ShowProcedureResult();
        }
    }
}
