using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private static readonly int[] ManualSettings = { 100, 150, 200, 300, 360 };
        private bool _practiceManual, _identityKnown;
        private int _defibIdentity, _monitorCellId;
        private readonly Dictionary<int, double> _monitorMinutesInProgress = new Dictionary<int, double>();
        private string _defibId, _monitorId;
        private double _loanAed = 100, _loanManual = 100, _loanMonitor = 100;
        private double _defibPower, _monitorPower, _stationPower, _monitorRunSeconds;
        private int _defibCapacity, _monitorCapacity, _stationCapacity;
        private DoctorPower.Supply _defibSupply, _monitorSupply, _stationSupply, _hubSupply;

        private void ReadDevicePower()
        {
            var store = DoctorRack.ActiveStore;
            bool physical = PhysicalEquipment && store != null;
            string current = physical ? DoctorRack.DefibId : (_silvaVisit == SilvaEncounter.StripLesson || !HasSilvaVisit && _practiceManual) ? DoctorKit.ManualDefib : DoctorKit.Aed;
            if (physical && _session != null && LiveCare && _defibId != null &&
                (_defibId == DoctorKit.ManualDefib ? _fitted[8] : _fitted[4]))
                current = _defibId;
            string monitor = physical ? DoctorRack.MonitorId : _model == 4 ? DoctorKit.Monitor4 : _model == 3 ? DoctorKit.Monitor3 : DoctorKit.Monitor;
            _monitorSupply = physical ? DoctorPower.ReadSupply(store,monitor) : default;
            TrackMonitorSource();
            if (PhysicalEquipment && store == null) current = monitor = null;
            if (_silvaVisit == SilvaEncounter.CuffLesson) current = null;
            _monitorId = monitor;
            int token = physical && current != null ? DoctorPower.Identity(store, current) : 0;
            if (_session != null && _identityKnown && (_defibId != current || token != _defibIdentity))
            {
                _session.ConfigureDefibrillator(false, false, 0, 0, null);
                ResetDefibPads();
                _defibOpen = _manualShockConfirmation = false;
            }
            _defibId = current;
            _defibIdentity = token;
            _identityKnown = true;
            bool manual = current == DoctorKit.ManualDefib;
            _defibSupply = physical ? DoctorPower.ReadSupply(store,current) : default;
            _stationSupply = physical && _fitted[7] ? DoctorPower.ReadSupply(store,DoctorKit.Station) : default;
            _hubSupply = physical ? DoctorPower.ReadSupply(store,DoctorKit.PowerHub) : default;
            _defibPower = current == null ? 0 : physical ? _defibSupply.Charge : manual ? _loanManual : _loanAed;
            _defibCapacity = current == null ? 0 : physical ? _defibSupply.Capacity : 100;
            _monitorPower = _monitorId == null ? 0 : physical ? _monitorSupply.Charge : _loanMonitor;
            _monitorCapacity = _monitorId == null ? 0 : physical ? _monitorSupply.Capacity : 100;
            _stationPower = _stationSupply.Charge;
            _stationCapacity = _stationSupply.Capacity;
            if (_session != null)
            {
                _session.ConfigureNativeMonitor(physical ? DoctorPower.PerformancePercent(store,monitor) : 0,
                    physical ? DoctorPower.QualityPercent(store,monitor) : 0);
                _session.ConfigureNativeDefibrillator(current != null && DevicePowerIssue(current,_defibPower) == null, manual,
                    physical ? DoctorPower.PerformancePercent(store,current) : 0,
                    physical ? DoctorPower.QualityPercent(store,current) : 0, SpendDefibPower);
                DisconnectUnpoweredSensors();
            }
        }

        private void TrackMonitorSource()
        {
            int cell = _monitorSupply.IdentityFor(1);
            if (cell == _monitorCellId) return;
            if (_monitorCellId != 0 && _monitorRunSeconds > 0)
                _monitorMinutesInProgress[_monitorCellId] = _monitorRunSeconds;
            _monitorMinutesInProgress.TryGetValue(cell, out _monitorRunSeconds);
            _monitorMinutesInProgress.Remove(cell);
            _monitorCellId = cell;
        }

        private bool PowerHubFitted => PhysicalEquipment && DoctorRack.Mounted(DoctorKit.PowerHub);

        private void DrawHubPower(Rect rect)
        {
            if (!PowerHubFitted) return;
            string status = Format("Rack power · {0}",PowerText(_hubSupply.Charge,_hubSupply.Capacity,DoctorKit.PowerHub));
            ReadableLabel(rect,status,_hubSupply.Issue(1) == null ? _small : _warning);
        }

        private void DisconnectUnpoweredSensors()
        {
            _session.ConfigureThermometers(_fitted[ThermometerSlot],_fitted[DigitalThermometerSlot],
                _fitted[ThermalMonitorSlot] && ThermalPowerIssue == null);
            // A prepaid cuff cycle can finish on the last unit, but pulling its cell stops the pump.
            bool monitorPowered = MonitorIssue == null;
            if (_session.IsEquipmentEligible || _session.IsCriticalReferral)
                _session.SetCriticalSensorPower(monitorPowered);
            bool cuffInterrupted = _session.View.CuffMeasuring && DevicePowerIssue(_monitorId,_monitorPower) != null;
            if (cuffInterrupted || (!monitorPowered && (_session.View.EcgConnected || _session.View.OximeterConnected)))
                _session.DropMissingEquipment(false, false, !cuffInterrupted && _model >= 2 && _fitted[2], _fitted[3], _fitted[4] || _fitted[8],powerLoss:true);
        }

        private bool SpendDefibPower(double units)
        {
            if (PhysicalEquipment)
            {
                if (_defibId == null || DoctorRack.ActiveStore == null ||
                    !DoctorPower.TrySpendEnergy(DoctorRack.ActiveStore, _defibId, units)) return false;
            }
            else if (IsLesson) return true;
            else if (_defibId == DoctorKit.ManualDefib)
            {
                if (_loanManual < units) return false;
                _loanManual -= units;
            }
            else
            {
                if (_loanAed < units) return false;
                _loanAed -= units;
            }
            _defibPower = PhysicalEquipment ? _defibSupply.Charge : _defibPower - units;
            return true;
        }

        private bool BeginCuff(BodyPart site = BodyPart.None)
        {
            if (!LiveCare || Paused || _confirmReset || !MayUse(ClinicalAction.MeasureCuff)) return false;
            BodyPart arm = site == BodyPart.LeftUpperArm || site == BodyPart.RightUpperArm ? site :
                _cuffWrappedAt == BodyPart.None ? _session.PreferredUpperArm : _cuffWrappedAt;
            bool started = _session.TryStartCuff(SpendMonitorUnit,arm);
            if (started) DisconnectUnpoweredSensors();
            return started;
        }

        private bool SpendMonitorUnit()
        {
            if (PhysicalEquipment)
            {
                if (_monitorId == null || DoctorRack.ActiveStore == null ||
                    !DoctorPower.TrySpendEnergy(DoctorRack.ActiveStore, _monitorId, 1)) return false;
            }
            else if (IsLesson) return true;
            else
            {
                if (_loanMonitor < 1) return false;
                _loanMonitor--;
            }
            _monitorPower = PhysicalEquipment ? _monitorSupply.Charge : _monitorPower - 1;
            return true;
        }

        private void AdvancePoweredCare(double remaining)
        {
            // Stop the traces at the exact battery boundary even if a slow frame spans it.
            bool sharedPower = PowerHubFitted;
            if (sharedPower)
            {
                TrackMonitorSource();
                DisconnectUnpoweredSensors();
            }
            while (remaining > 0 && LiveCare)
            {
                bool connected = MonitorIssue == null && (_session.View.EcgConnected || _session.View.OximeterConnected ||
                    _session.ArtConnected || _session.VentilatorRunning || _session.CapnographyConnected || _session.TemperatureRunning);
                double slice = connected ? Math.Min(remaining, 60 - _monitorRunSeconds) : remaining;
                double before = _session.WaveformTime;
                _session.Advance(slice);
                remaining -= slice;
                if (!connected) break;
                _monitorRunSeconds += Math.Max(0, _session.WaveformTime - before);
                if (_monitorRunSeconds + .000001 < 60) continue;
                _monitorRunSeconds = 0;
                if (!SpendMonitorUnit() && PhysicalEquipment) ReadDevicePower();
                else DisconnectUnpoweredSensors();
                if (sharedPower) TrackMonitorSource();
            }
            if (sharedPower) DisconnectUnpoweredSensors();
        }

        private string DevicePowerIssue(string id, double loanCharge, double units = 0)
        {
            if (id == null) return NeedCell;
            return PhysicalEquipment ? SupplyFor(id).Issue(units) :
                loanCharge + .000001 < units ? NeedCell : null;
        }

        private DoctorPower.Supply SupplyFor(string id) => id == DoctorKit.PowerHub ? _hubSupply :
            id == _monitorId ? _monitorSupply : id == _defibId ? _defibSupply : _stationSupply;

        private string DefibPowerIssue(double units) => DevicePowerIssue(_defibId,_defibPower,units);

        private string PowerText(double charge, int capacity, string id = null)
        {
            if (PhysicalEquipment && id != null)
            {
                var supply = SupplyFor(id);
                if (supply.RatedOutput >= 0)
                    return Format(supply.IsShared ? "Hub · {0} kJ/cycle" : "{0} kJ/cycle",supply.RatedOutput);
                if (supply.IsShared) return Texts.T("Hub");
                if (supply.IsConverter) return Texts.T(supply.Issue(1) == null ? "Grid on" : "Grid off");
                charge = supply.Charge;
                capacity = supply.Capacity;
            }
            return capacity <= 0 ? Texts.T("No cell") : Format("{0:0.#}/{1} u", charge, capacity);
        }

        private string ManualDefibrillatorStatus(ClinicView v)
        {
            if (_session.WaitingForR) return Texts.T("Waiting for an R wave.");
            string mode = _session.SyncEnabled ? Texts.T("SYNC on") + " · " : "";
            if (v.DefibCharging) return mode + Format("Charging · {0:0.0}s",v.ChargeSecondsRemaining);
            if (v.ChargedJoules > 0) return mode + Format("Stored · {0} J",v.ChargedJoules);
            if (v.LastShockTime >= 0 && (v.SettlementReady || v.Time - v.LastShockTime < 3))
                return mode + Texts.T(v.LastShockPersisted ? "Shock delivered · no conversion" : "Shock delivered.");
            if (DefibPowerIssue(v.SelectedJoules / 50.0) != null) return Texts.T("Insufficient energy");
            return mode + Format("Selected · {0} J",v.SelectedJoules);
        }

        private string AedStatus(ClinicView v)
        {
            if (v.DefibCharging) return Format("Charging · {0:0.0}s",v.ChargeSecondsRemaining);
            if (v.AedAnalyzing) return Format("Analyzing · {0:0.0}s",v.AnalysisSecondsRemaining);
            if (v.PoweredCprActive && v.CanShock) return Format("READY · {0} J · Compressor running",v.ChargedJoules);
            if (v.ChargedJoules > 0 && v.CprActive && !v.PoweredCprActive)
                return Format("{0} J stored · stop CPR",v.ChargedJoules);
            if (v.ChargedJoules == 0 && v.LastShockTime >= 0 && (v.SettlementReady || v.Time - v.LastShockTime < 3))
                return Texts.T(v.LastShockPersisted ? "Shock delivered · no conversion" : v.ActionFeedback == ClinicSession.ManualShockPulseLost || v.ActionFeedback == ClinicSession.ShockFailed ?
                    v.ActionFeedback : "Shock delivered.");
            if (v.ChargedJoules > 0) return Format("READY · {0} J",v.ChargedJoules);
            bool canCharge = v.CanCharge && EquipmentIssue(ClinicalAction.ChargeDefibrillator) == null;
            return Format(canCharge ? "Charge · {0} J" : "Selected · {0} J",v.SelectedJoules);
        }

        private void SelectPracticeMachine(bool manual)
        {
            _practiceManual = manual;
            ReadEquipment();
            RefreshText();
        }
    }
}
