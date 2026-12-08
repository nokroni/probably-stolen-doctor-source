using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum ClinicEquipmentUse
    {
        Exam = 1, Pulse, Cuff, Ecg, Oximeter, Temperature, Glucose, TwelveLead, Ultrasound, Arterial, Capnography,
        Chemistry, Archive, AedAnalysis, Shock, ManualCpr, PoweredCpr, BagMask, Ventilator, Pressure, Dressing,
        Splint, Reduction, Debris, Brace, Pump, Blood, ChestDrain, Surgery, ThermalCare, Cot, Ecmo, CardiologyConsult
    }

    public sealed partial class ClinicSession
    {
        private readonly Dictionary<(ClinicEquipmentUse Use, BodyPart Site),int> _billedServiceCounts = new();
        private readonly Dictionary<(ClinicEquipmentUse Use, BodyPart Site),int> _currentServiceCounts = new();
        private readonly Dictionary<ClinicEquipmentUse,(double Time,double Value,int Care)> _billedMeasurements = new();
        private Action<string> _saveEquipmentCharges;
        private int _assessmentRevision;
        private int _circulatoryBillingEpisode, _lastManualBilled = -1, _lastPoweredBilled = -1;
        private bool _ecgBilledForRhythm, _pulseOximeterRead;
        internal int EquipmentCharge { get; private set; }
        internal bool CardiologyConsultBilled => _billedServiceCounts.ContainsKey((ClinicEquipmentUse.CardiologyConsult,BodyPart.None));

        private static int EquipmentRate(ClinicEquipmentUse use) => use switch
        {
            ClinicEquipmentUse.Pulse or ClinicEquipmentUse.Pressure => 2,
            ClinicEquipmentUse.Cuff or ClinicEquipmentUse.Ecg or ClinicEquipmentUse.Oximeter or
                ClinicEquipmentUse.Temperature or ClinicEquipmentUse.Archive or ClinicEquipmentUse.Cot => 3,
            ClinicEquipmentUse.Exam or ClinicEquipmentUse.Glucose or ClinicEquipmentUse.Capnography or
                ClinicEquipmentUse.AedAnalysis or ClinicEquipmentUse.Dressing or ClinicEquipmentUse.ThermalCare => 4,
            ClinicEquipmentUse.TwelveLead or ClinicEquipmentUse.Ultrasound or ClinicEquipmentUse.Chemistry or
                ClinicEquipmentUse.ManualCpr or ClinicEquipmentUse.BagMask or ClinicEquipmentUse.Splint or
                ClinicEquipmentUse.Brace or ClinicEquipmentUse.Debris or ClinicEquipmentUse.Pump => 6,
            ClinicEquipmentUse.Shock or ClinicEquipmentUse.PoweredCpr or ClinicEquipmentUse.Ventilator or ClinicEquipmentUse.Reduction or
                ClinicEquipmentUse.Arterial or ClinicEquipmentUse.Blood or ClinicEquipmentUse.Ecmo => 9,
            ClinicEquipmentUse.ChestDrain => 12,
            ClinicEquipmentUse.Surgery or ClinicEquipmentUse.CardiologyConsult => 18,
            _ => 0
        };

        internal void BindEquipmentCharges(string saved,Action<string> commit)
        {
            _saveEquipmentCharges = commit;
            if (string.IsNullOrEmpty(saved) || saved.Length > 4096 || _billedServiceCounts.Count > 0) return;
            foreach (string entry in saved.Split(';'))
            {
                string[] fields = entry.Split(',');
                if (fields.Length != 3 || !int.TryParse(fields[0],NumberStyles.None,CultureInfo.InvariantCulture,out int use) ||
                    !int.TryParse(fields[1],NumberStyles.None,CultureInfo.InvariantCulture,out int site) ||
                    !int.TryParse(fields[2],NumberStyles.None,CultureInfo.InvariantCulture,out int count) ||
                    site < 0 || site > (int)BodyPart.LeftFoot || count < 1 || count > 64) continue;
                var key = ((ClinicEquipmentUse)use,(BodyPart)site);
                int rate = EquipmentRate(key.Item1);
                if (rate > 0 && !_billedServiceCounts.ContainsKey(key))
                {
                    _billedServiceCounts.Add(key,count);
                    EquipmentCharge += rate * count;
                }
            }
        }

        // Only committed, justified uses enter the bill. The current-session count starts
        // over on reload so replaying the same amount of care leaves the total unchanged.
        internal void RecordEquipmentUse(ClinicEquipmentUse use,BodyPart site = BodyPart.None,bool repeat = false)
        {
            if (!IsEquipmentEligible && _view.Stage != ClinicStage.HandedOver ||
                CareJournal.Disposition != VisitDisposition.Unknown || Manikin || _recoveryMonitor) return;
            var key = (use,site);
            _currentServiceCounts.TryGetValue(key,out int count);
            if (count >= (repeat ? 64 : 1)) return;
            _currentServiceCounts[key] = ++count;
            _billedServiceCounts.TryGetValue(key,out int billed);
            if (count <= billed) return;
            int rate = EquipmentRate(use);
            if (rate <= 0) return;
            _billedServiceCounts[key] = count;
            EquipmentCharge += rate;
            if (_saveEquipmentCharges == null) return;
            var saved = new StringBuilder();
            foreach (var entry in _billedServiceCounts)
            {
                if (saved.Length > 0) saved.Append(';');
                saved.AppendFormat(CultureInfo.InvariantCulture,"{0},{1},{2}",
                    (int)entry.Key.Use,(int)entry.Key.Site,entry.Value);
            }
            _saveEquipmentCharges(saved.ToString());
        }

        private const Care FlowWorkup = Care.VF | Care.VT | Care.Arrest | Care.Flat | Care.ST | Care.ACS | Care.AF |
            Care.Sync | Care.Slow | Care.Flow | Care.ART | Care.Blood | Care.ChestRepair | Care.SVT;
        private const Care AirwayWorkup = Care.Air | Care.Vent | Care.Bronch | Care.Circuit | Care.Allergy | Care.ChestRepair | Care.Arrest;
        private bool NeedsPressureWorkup => !_hasPulse || CriticalHas(FlowWorkup | AirwayWorkup | Care.Neuro | Care.Heat | Care.Cold) ||
            IsCoronaryReferral || CardiovascularVisit || ChestComplaintVisit || ChestWallVisit || AbdominalVisit || ScavengerVisit ||
            _medicalCase is MedicalCase.Stroke or MedicalCase.LowGlucose or MedicalCase.Infection ||
            Overdose || RotationRequiresPressure || _view.AirwaySupported || _ventRunning;
        private bool RotationRequiresPressure => RevolutionCompanionVisit || FirstAidFainting || IsElective ||
            FeedStore || WardLift || EastLock || PatrolVisit || MajorLimbLoss || FingerReplantVisit;
        private bool NeedsRhythmWorkup => !_hasPulse || CriticalHas(FlowWorkup | Care.Neuro | Care.Salts) ||
            IsCoronaryReferral || CardiovascularVisit || ChestComplaintVisit || ChestWallVisit || Overdose || ElectricInjury ||
            FirstAidFainting || _medicalCase == MedicalCase.Stroke;
        private bool NeedsOxygenWorkup => _oxygen < 94 || !_hasPulse || CriticalHas(AirwayWorkup | FlowWorkup) ||
            ChestComplaintVisit || IsCoronaryReferral || ScavengerVisit || Overdose || _view.AirwaySupported || _ventRunning;
        private bool NeedsTemperatureWorkup => DreamDustHyperthermia || CriticalHas(Care.Infect | Care.Heat | Care.Cold) ||
            _medicalCase is MedicalCase.Infection or MedicalCase.SickScavenger or MedicalCase.AbdominalPain or MedicalCase.Headache ||
            LaundryVisit;
        private bool NeedsGlucoseWorkup => CriticalHas(Care.Glucose | Care.Neuro) || FirstAidFainting ||
            StimulantOrGlucose || PatrolVisit || _medicalCase is MedicalCase.Stroke or MedicalCase.LowGlucose;

        // One acquisition for a relevant question. Rechecks are chargeable after a
        // meaningful change or an intervention, with time for the reading to settle.
        private void RecordBillableMeasurement(ClinicEquipmentUse use,bool indicated,double value,double significantChange)
        {
            if (!indicated || double.IsNaN(value)) return;
            if (_billedMeasurements.TryGetValue(use,out var prior) &&
                prior.Care == _assessmentRevision &&
                (_time - prior.Time < 8 || Math.Abs(value - prior.Value) < significantChange))
                return;
            _billedMeasurements[use] = (_time,value,_assessmentRevision);
            RecordEquipmentUse(use,repeat:true);
        }

        private void RecordBillableTreatment(ClinicEquipmentUse use,BodyPart site = BodyPart.None)
        {
            RecordEquipmentUse(use,site);
            _assessmentRevision++;
        }

        private void RecordBillableShock()
        {
            RecordEquipmentUse(ClinicEquipmentUse.Shock,BodyPart.Chest,repeat:true);
            _assessmentRevision++;
        }

        private void RecordBillableCompressions()
        {
            ref int lastBilled = ref (_view.PoweredCprActive ? ref _lastPoweredBilled : ref _lastManualBilled);
            if (lastBilled == _circulatoryBillingEpisode) return;
            lastBilled = _circulatoryBillingEpisode;
            RecordEquipmentUse(_view.PoweredCprActive ? ClinicEquipmentUse.PoweredCpr : ClinicEquipmentUse.ManualCpr,repeat:true);
        }

        private void RecordEquipmentUseIf(ClinicEquipmentUse use,bool indicated)
        {
            if (indicated) RecordEquipmentUse(use);
        }

        internal void RecordArchivedObservation()
        {
            CareJournal.Filings.Add(ChartFilingKind.Observation);
            if (NeedsPressureWorkup && FreshHandoverCuff)
                RecordBillableMeasurement(ClinicEquipmentUse.Archive,true,_view.Systolic.Value,12);
            else if (NeedsRhythmWorkup && _view.HeartRate.Validity == MeasurementValidity.Reliable)
                RecordBillableMeasurement(ClinicEquipmentUse.Archive,true,_view.HeartRate.Value,25);
            else if (NeedsOxygenWorkup && _view.OxygenSaturation.Validity == MeasurementValidity.Reliable)
                RecordBillableMeasurement(ClinicEquipmentUse.Archive,true,_view.OxygenSaturation.Value,5);
        }

        private void RecordBillableProcedure(ProcedureGesture procedure)
        {
            ClinicEquipmentUse use = procedure.Treatment switch
            {
                PartTreatment.Reduce => ClinicEquipmentUse.Reduction,
                PartTreatment.Splint => ClinicEquipmentUse.Splint,
                PartTreatment.SecureFragment => ClinicEquipmentUse.Brace,
                PartTreatment.CollectChemistrySample => ClinicEquipmentUse.Chemistry,
                _ => 0
            };
            if (use != 0) RecordBillableTreatment(use,procedure.Part);
        }
    }
}
