using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private bool _compressorOpen;
        private int _compressorIdentity;
        private int _loanCompressorPower = 100;
        private DoctorPower.Supply _compressorSupply;
        private static readonly Color CompressorCase = new Color(.24f,.31f,.30f,1);
        private static readonly Color CompressorMetal = new Color(.55f,.61f,.55f,1);

        private bool HasCompressorDevice => _compressorIdentity != 0;
        private string CompressorChestExamNote
        {
            get
            {
                if (_selectedPart != BodyPart.Chest) return null;
                if (_session.CompressorAttached) return ClinicSession.CompressorClearChest;
                return _session.LastBodyFinding(BodyPart.Chest).Observation is
                    "Chest covered by the compression frame." or ClinicSession.CompressorClearChest
                    ? "Repeat Body exam to check the chest." : null;
            }
        }

        private void ReadCompressorPower()
        {
            var store = DoctorRack.ActiveStore;
            bool mounted = PhysicalEquipment && !HasSilvaVisit && DoctorRack.Mounted(DoctorKit.Compressor);
            int chart = CriticalCatalog.IndexForSeed(_patientSeed);
            bool loan = !_shopContext && !HasSilvaVisit && !HasCriticalDrill && chart >= 0 && CriticalCatalog.Tier(chart) >= 3;
            _compressorIdentity = mounted ? DoctorPower.Identity(store,DoctorKit.Compressor) : loan ? -1 : 0;
            _compressorSupply = mounted ? DoctorPower.ReadSupply(store,DoctorKit.Compressor) : default;
            _session.ConfigureCompressor(_compressorIdentity,loan ||
                _compressorIdentity != 0 && _compressorSupply.Issue(0) == null,SpendCompressorPower);
        }

        private bool SpendCompressorPower()
        {
            if (_compressorIdentity == -1)
            {
                if (_loanCompressorPower < 1) return false;
                _loanCompressorPower--;
                return true;
            }
            var store = DoctorRack.ActiveStore;
            if (store == null || !HasCompressorDevice ||
                !DoctorPower.TrySpendEnergy(store,DoctorKit.Compressor,1)) return false;
            _compressorSupply = DoctorPower.ReadSupply(store,DoctorKit.Compressor);
            return true;
        }

        private string CompressorPowerIssue()
        {
            if (_session.CompressorHasPrepaidTime) return null;
            if (_compressorIdentity == -1) return _loanCompressorPower >= 1 ? null : NeedCell;
            return _compressorSupply.Issue(1);
        }

        private void DrawChestCompressions(Rect rect,bool active)
        {
            if (_session.ManualCompressionsAvailable)
            {
                if (!_session.CprEngaged) BodyAction(rect,_startCpr,active,ClinicalAction.StartCpr);
                return;
            }
            if (HasCompressorDevice &&
                Control(rect,Texts.T(_compressorIdentity == -1 ? "Compressor" : "Automatic compressions"),active,
                    visibleCaption:rect.width < 130 ? Texts.T("Auto") : null,tone:ControlTone.Resuscitation))
                OpenCompressorPanel();
        }

        private void OpenCompressorPanel()
        {
            CloseAccessoryFace();
            _defibOpen = _manualShockConfirmation = _criticalOpen = false;
            _compressorOpen = true;
            RefreshText();
        }

        private void DrawCompressorPopup(bool active)
        {
            Frame(new Rect(811,470,454,223));
            Fill(new Rect(826,519,417,1),CompressorMetal);
            ReadableLabel(new Rect(826,477,380,39),Texts.T("Chest compressor"),_title);
            if (Button(new Rect(1210,479,42,36),_close,true)) { _compressorOpen = false; return; }
            bool running = _session.View.PoweredCprActive;
            bool fitted = _session.CompressorAttached;
            bool fitting = _session.CompressorFitting;
            var drawing = new Rect(830,532,158,101);
            Fill(drawing,Background);
            Fill(new Rect(852,546,114,13),CompressorMetal);
            Fill(new Rect(850,557,10,63),CompressorMetal);
            Fill(new Rect(958,557,10,63),CompressorMetal);
            Fill(new Rect(842,617,134,8),CompressorCase);
            Fill(new Rect(885,556,48,21),CompressorCase);
            Fill(new Rect(904,576,10,(float)(12 + 9 * _session.View.CompressionDepth)),CompressorMetal);
            Fill(new Rect(893,(float)(586 + 9 * _session.View.CompressionDepth),32,7),CompressorMetal);
            Fill(new Rect(924,560,5,5),running ? EcgInk : fitted ? WarningInk : Grid);
            string supply = _compressorIdentity == -1 ? Format("{0:0.#}/{1} u",_loanCompressorPower,100) :
                _compressorSupply.RatedOutput >= 0 ? Format("{0} kJ/cycle",_compressorSupply.RatedOutput) :
                _compressorSupply.IsConverter ? Texts.T(_compressorSupply.Issue(1) == null ? "Grid on" : "Grid off") :
                _compressorSupply.Capacity > 0 ? Format("{0:0.#}/{1} u",_compressorSupply.Charge,_compressorSupply.Capacity) : Texts.T("No cell");
            if (_compressorSupply.IsShared) supply = Format("Rack power · {0}",supply);
            ReadableLabel(new Rect(1003,534,240,26),supply,_label);
            string issue = _session.CompressorStartIssue ?? CompressorPowerIssue();
            string status = running ? "Chest compressor running." : fitting ? "Fitting the compressor frame." :
                issue ?? (fitted ? "Frame fitted. Start the motor." : "Fit the frame, then start the motor.");
            ReadableLabel(new Rect(1003,566,240,64),Texts.T(status),issue == null || running || fitting ? _small : _warning);
            if (fitting)
                Fill(new Rect(830,635,(float)(158 * _session.CompressorFitProgress),3),EcgInk);
            bool removable = fitted || fitting;
            var primary = new Rect(829,643,removable ? 203 : 414,40);
            if (running)
            {
                if (ProcedureControl(primary,Texts.T("Stop compressor"),active,tone:ControlTone.Resuscitation))
                    Act(ClinicalAction.StopCpr);
            }
            else if (!fitting &&
                ProcedureControl(primary,Texts.T(fitted ? "Start compressor" : "Fit compressor frame"),
                    active,issue,tone:ControlTone.Resuscitation))
            {
                ReadCompressorPower();
                if (fitted)
                {
                    if (_session.TryStartCompressor()) _compressorOpen = false;
                }
                else _session.TryFitCompressor();
                ShowProcedureResult();
            }
            if (removable && ProcedureControl(new Rect(1040,643,203,40),Texts.T("Remove compressor"),
                active,_session.CompressorRemovalIssue,tone:ControlTone.Assessment))
            {
                if (_session.TryRemoveCompressor())
                {
                    _compressorOpen = false;
                    _selectedPart = BodyPart.Chest;
                }
                ShowProcedureResult();
            }
        }
    }
}
