using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum CardiovascularPresentation { StableSvt, StableAf, PumpFailure, AorticDissection, CardiogenicShock, AorticRupture, Nstemi, UnstableAngina }

    public sealed partial class ClinicSession
    {
        // This range neither overlaps the legacy pulmonary transfer seeds nor the first critical trauma range.
        private const int CardiacSeedBase = 73600000, CardiacBand = 10000;
        internal const int CardiovascularCount = 8;
        private static readonly string[] CardiacTitles =
        {
            "A racing pulse at the turnstile", "Skipped beats on the tram", "Three pillows at night",
            "Pain on the upper walkway", "The last steps to the lift", "A collapse on the footbridge",
            "Pressure at the lockers", "A pause on the stairs"
        };
        private static readonly string[] CardiacDiagnoses =
        {
            "Regular narrow-complex SVT", "Atrial fibrillation with rapid ventricular response",
            "Acute decompensated heart failure", "Acute ascending aortic dissection",
            "Cardiogenic shock from pump failure", "Ruptured ascending aortic dissection", NstemiDiagnosis, UnstableAnginaDiagnosis
        };
        internal const string UncertainCardiac = "Cardiovascular cause uncertain";
        private static readonly IReadOnlyList<string> CardiacDifferential = Array.AsReadOnly(new[]
        { UncertainCardiac, "Acute aortic syndrome suspected", "Suspected pump failure", "Rapid arrhythmia", "Coronary syndrome" });
        internal static int CardiovascularSeed(int draw,int index)
        {
            if (index<0 || index>=CardiovascularCount) throw new ArgumentOutOfRangeException(nameof(index));
            return CardiacSeedBase+index*CardiacBand+(int)((uint)draw%CardiacBand);
        }
        internal static int CardiovascularIndex(int seed) =>
            seed>=CardiacSeedBase && seed<CardiacSeedBase+CardiovascularCount*CardiacBand ? (seed-CardiacSeedBase)/CardiacBand : -1;
        internal static int CardiovascularGrade(int index) => index<2 ? 2 : index is 4 or 5 ? 4 : 3;
        internal static string CardiovascularTitle(int index) => CardiacTitles[index];
        internal bool CardiovascularVisit => CardiovascularIndex(_seed)>=0;
        private CardiovascularPresentation CardiacPresentation => (CardiovascularPresentation)CardiovascularIndex(_seed);
        internal bool AorticSurgeryVisit => CardiacPresentation is CardiovascularPresentation.AorticDissection or CardiovascularPresentation.AorticRupture;
        internal bool AorticRuptureVisit => CardiacPresentation==CardiovascularPresentation.AorticRupture;
        internal bool PumpFailureVisit => CardiacPresentation is CardiovascularPresentation.PumpFailure or CardiovascularPresentation.CardiogenicShock;
        internal bool CardiogenicShockVisit => CardiacPresentation==CardiovascularPresentation.CardiogenicShock;
        internal bool StableSvtVisit => CardiacPresentation==CardiovascularPresentation.StableSvt;
        internal bool StableAfVisit => CardiacPresentation==CardiovascularPresentation.StableAf;
        private bool CardiacArrhythmia => StableSvtVisit || StableAfVisit;
        private bool _cardiacCtRead, _cardiacEchoSeen, _cardiacRhythmFiled, _cardiacFollowup, _cardiacElectricalConversion;
        private double _cardiacTreatedAt=-1, _cardiacConsultAt=-1;
        internal bool CardiovascularFollowupArranged => _cardiacFollowup;
        internal bool CardiovascularRhythmTreated => _cardiacTreatedAt>=0;
        internal bool CardiovascularRateControlled => StableAfVisit && _cardiacTreatedAt>=0 && !_cardiacElectricalConversion;
        internal bool CardiovascularReassessed { get; private set; }
        internal string CardiovascularEchoFinding => CardiogenicShockVisit ?
            "The left ventricle barely contracts. Fluid lines fill both lung fields." :
            "The left ventricle contracts poorly. Fluid lines extend up both lung fields.";
        private string AorticCtFinding => AorticRuptureVisit ?
            "CT shows a torn ascending aorta with blood outside its wall." :
            "CT shows an intimal flap in the ascending aorta.";
        internal bool CardiovascularDiagnosisEstablished => CardiovascularVisit && _chestComplaintHistoryTaken && _examAt>=0 &&
            (NonElevationAcsVisit ? CardiacMarkerRecorded && _cardiacIschemicTrace :
             AorticSurgeryVisit ? _cardiacCtRead : PumpFailureVisit ? _cardiacEchoSeen :
             _cardiacRhythmFiled || StableAfVisit && PrintedAtrialFibrillation || StableSvtVisit && PrintedSupraventricularTachycardia);
        private string CardiacDiagnosis => CardiacDiagnoses[(int)CardiacPresentation];
        private IReadOnlyList<string> CardiovascularDiagnoses => !CardiovascularDiagnosisEstablished ? CardiacDifferential :
            NonElevationAcsVisit ? IschemicEvidenceDifferential :
            Array.AsReadOnly(new[]{UncertainCardiac,"Acute aortic syndrome suspected","Suspected pump failure","Rapid arrhythmia",CardiacDiagnosis});
        private string CardiacHistory => NonElevationAcsVisit ? IschemicHistory :
            AorticSurgeryVisit ? "The pain hit all at once between my chest and my back." :
            PumpFailureVisit ? "I have been sleeping upright. Today I could not walk across the room." :
            StableAfVisit ? "It flutters and skips. I cannot tell when it actually started." : "It started racing all at once while I was standing still.";
        private string CardiacExam => NonElevationAcsVisit ? IschemicExam :
            AorticSurgeryVisit ? "The wrist pulses are unequal. The patient is pale and in pain." :
            PumpFailureVisit ? "Crackles at both lung bases. The hands are cold and the ankles are swollen." :
            StableAfVisit ? "The wrist pulse is irregular, with unequal beats." :
            _cardiacTreatedAt>=0 ? "The pulse is regular and slower. The patient can speak comfortably." :
            "The pulse is rapid and regular. The patient is alert and talking.";
        private string CardiacArrival => NonElevationAcsVisit ? ChestComplaintHistory :
            AorticSurgeryVisit ? "My chest and back hurt. The transfer envelope is here." :
            PumpFailureVisit ? "I cannot catch my breath lying down." : "My heart will not settle down.";
        private void InitializeCardiovascular()
        {
            _view.Complaint=CardiacArrival;
            _rhythm=StableSvtVisit ? ElectricalRhythm.SVT : StableAfVisit ? ElectricalRhythm.AF : ElectricalRhythm.Sinus;
            _oxygen=PumpFailureVisit ? CardiogenicShockVisit ? 79 : 87 : 96;
        }
        private void AdvanceCardiovascular()
        {
            if (NonElevationAcsVisit) AdvanceCardiacMarker();
            if (StableAfVisit && _rhythm == ElectricalRhythm.AF && _time>=_nextAfInterval)
            {
                uint sample=unchecked((uint)(_seed+911*++_afBeat)*2654435761u);
                _nextAfRate=(CardiovascularRateControlled ? 74 : 125)+(sample>>23)%34;
                _nextAfInterval=_time+60/_nextAfRate;
            }
            if (CardiacArrhythmia && CardiovascularDiagnosisEstablished) _cardiacRhythmFiled=true;
            if (AorticRuptureVisit)
            {
                double saturation=94-10*RuptureProgress+(_ventRunning || _view.AirwaySupported ? 3 : 0);
                _oxygen+=Clamp(saturation-_oxygen,-Step,Step);
            }
            if (!PumpFailureVisit) return;
            double target=(CardiogenicShockVisit ? 78 : 87)+(_ventRunning || _view.AirwaySupported ? 9 : 0);
            _oxygen+=Clamp(target-_oxygen,-1.2*Step,1.2*Step);
        }
        private double RuptureProgress => Clamp(_time/95,0,1);
        private double CardiacRate => _cardiacElectricalConversion && _rhythm == ElectricalRhythm.Sinus ? 84 :
            StableAfVisit ? _nextAfRate : StableSvtVisit ? (_cardiacTreatedAt<0 ? 172 : 84) :
            AorticRuptureVisit ? 110+30*RuptureProgress : CardiogenicShockVisit ? 122 : 106;
        private void CardiacPressure(out double systolic,out double diastolic)
        {
            systolic=AorticRuptureVisit ? 94-34*RuptureProgress : AorticSurgeryVisit ? 149 : CardiogenicShockVisit ? 71 : PumpFailureVisit ? 105 : 116;
            diastolic=AorticRuptureVisit ? 59-25*RuptureProgress : AorticSurgeryVisit ? 88 : CardiogenicShockVisit ? 43 : PumpFailureVisit ? 66 : 74;
        }
        private string CardiacNextResult => _cardiacElectricalConversion ? "Synchronized discharge. Reassess the wrist and pressure." :
            StableSvtVisit ? "Sinus rhythm returned after the coached maneuver." :
            "The ventricular rate has slowed. Atrial fibrillation is still present.";
        internal const string CardiacCtAction="Read transfer scan";
        internal const string SvtAction="Coach a vagal maneuver";
        internal const string AfAction="Book rhythm consult · 18 credits";
        internal const string AfGiveAction="Start prescribed rate control";
        internal const string AfFollowupAction="Arrange AF follow-up";
        internal string CardiacTreatmentCaption => StableSvtVisit ? SvtAction : StableAfVisit ? (_cardiacConsultAt<0 ? AfAction : AfGiveAction) : null;
        private bool CardiacObservationsReady => _chestComplaintHistoryTaken && _examAt>=0;
        internal string CardiacInvestigationIssue => CardiacObservationsReady ? null : "Take the history and examine the chest.";
        internal string CardiacTreatmentIssue => !MedicalHandsFree || !_hasPulse || _view.CprActive ? "Recheck the patient before rhythm care." :
            !MonitorReadable || !_monitorChannelPowered ? "Connect ECG first." : !CardiovascularDiagnosisEstablished ? "Acquire the diagnostic tracing." :
            !RecentPressure ? "Check blood pressure with the cuff or arterial line." :
            LowPressureObserved ? "Pressure is unstable. Request monitored transfer." :
            StableAfVisit && _cardiacConsultAt>=0 && _time-_cardiacConsultAt<8 ? "Medbay is reviewing the tracing and current pressure." :
            _cardiacTreatedAt>=0 ? CardiacNextResult : WorkingDiagnosis!=CardiacDiagnosis ? "Record the measured rhythm on the chart." : null;
        internal bool ReadAorticCt()
        {
            if (!AorticSurgeryVisit || !MedicalHandsFree || !CardiacObservationsReady || _cardiacCtRead) return false;
            _cardiacCtRead=true;
            CareJournal.Filings.Add(ChartFilingKind.Imaging);
            return RecordCardiac(AorticCtFinding);
        }
        internal bool TryCardiacRhythmCare()
        {
            if (!CardiacArrhythmia || CardiacTreatmentIssue!=null) return false;
            _cardiacRhythmFiled=true;
            if (StableAfVisit && _cardiacConsultAt<0)
            {
                _cardiacConsultAt=_time;
                return RecordCardiac("Medbay received the ECG and pressure. The rhythm consult costs 18 credits.");
            }
            _cardiacTreatedAt=_time;
            if (StableSvtVisit) _rhythm=ElectricalRhythm.Sinus;
            else
            {
                _nextAfRate=89;
                _nextAfInterval=_time;
                RecordBillableTreatment(ClinicEquipmentUse.CardiologyConsult);
            }
            return RecordCardiac(CardiacNextResult);
        }
        internal bool ArrangeAfFollowup()
        {
            if (!StableAfVisit || !CardiovascularRhythmTreated || !CardiovascularReassessed || _cardiacFollowup || !MedicalHandsFree) return false;
            _cardiacFollowup=true;
            return RecordCardiac(_cardiacElectricalConversion ? "Medbay will review stroke risk after rhythm conversion." :
                "Medbay will review stroke risk and the uncertain onset. Rhythm conversion was deferred.");
        }

        private void RecordCardiacElectricalConversion(ElectricalRhythm rhythm)
        {
            if (!(StableSvtVisit && rhythm == ElectricalRhythm.SVT || StableAfVisit && rhythm == ElectricalRhythm.AF)) return;
            _cardiacRhythmFiled = true;
            _cardiacElectricalConversion = true;
            _cardiacTreatedAt = _time;
            CardiovascularReassessed = false;
        }
        private bool RecordCardiac(string text)
        {
            CareJournal.Add(CareRecordKind.CardiovascularCare,_time,diagnosis:text);
            return Accept(text,finding:true);
        }
        private void RecheckCardiovascular()
        {
            if (CardiovascularReassessed || !CardiacArrhythmia || _cardiacTreatedAt<0 || _time<_cardiacTreatedAt+8 ||
                _cardiacElectricalConversion && _rhythm != ElectricalRhythm.Sinus ||
                !MonitorReadable || !_monitorChannelPowered || !RecentPressure || _cuffMeasuredAt<_cardiacTreatedAt && !_arterialConnected) return;
            CardiovascularReassessed=true;
            RecordCardiac(StableSvtVisit || _cardiacElectricalConversion ? "Sinus rhythm held and the repeat pressure is steady." :
                "The repeat pressure is steady with a controlled, irregular pulse.");
        }
        private string CardiacDispositionIssue()
        {
            if (NonElevationAcsVisit) return IschemicDispositionIssue();
            if (!CardiacObservationsReady) return "Take the history and examine the chest.";
            if (AorticSurgeryVisit)
            {
                if (!TransferBooked) return "Request urgent transfer to aortic surgery.";
            }
            else if (CardiacArrhythmia || EcmoRunning || !TransferBooked)
            {
                if (!MonitorReadable || !_monitorChannelPowered) return "Connect ECG first.";
                if (!RecentPressure) return BloodPressureCue;
            }
            if (PumpFailureVisit && !_cardiacEchoSeen && !TransferBooked) return "Scan the heart or request monitored transfer.";
            if (CardiacArrhythmia && !TransferBooked)
            {
                if (!CardiovascularDiagnosisEstablished) return "Acquire the diagnostic tracing.";
                if (WorkingDiagnosis!=CardiacDiagnosis) return "Record the measured rhythm on the chart.";
                if (_cardiacTreatedAt<0) return CardiacTreatmentCaption;
                if (!CardiovascularReassessed) return "Repeat the pressure and body exam after rhythm care.";
                if (StableAfVisit && !_cardiacFollowup) return AfFollowupAction;
                return "";
            }
            if (WorkingDiagnosis!=CardiacDiagnosis && WorkingDiagnosis!=UncertainCardiac &&
                !(PumpFailureVisit && WorkingDiagnosis=="Suspected pump failure") &&
                !(AorticSurgeryVisit && WorkingDiagnosis=="Acute aortic syndrome suspected") &&
                !(CardiacArrhythmia && WorkingDiagnosis=="Rapid arrhythmia")) return "Record a working diagnosis for monitored transfer.";
            if (!TransferBooked) return "Request monitored transfer to Medbay.";
            if (TransferSeconds>0) return "The Medbay crew is on its way.";
            if (PumpFailureVisit && !EcmoCirculationSupported && !_ventRunning && !_view.AirwaySupported)
                return "Support breathing while the critical-care crew takes over.";
            if (EcmoRunning && !EcmoCirculationSupported && CardiogenicShockVisit)
                return "VV supports oxygen only. Circulation still needs support.";
            return "";
        }
        private void ScoreCardiovascular()
        {
            SetReviewedSatisfaction(100);
            _view.SettlementNote=NonElevationAcsVisit ? IschemicHandoverNote :
                AorticSurgeryVisit ? "Medbay took the patient directly to aortic surgery." :
                PumpFailureVisit ? _ecmoMode == EcmoMode.VenoArterial ? "The critical-care crew assumed VA ECMO for pump failure." :
                    "The critical-care crew continued breathing support for pump failure." :
                TransferBooked ? "Medbay received the monitored rhythm case." : CardiacNextResult;
        }
    }
}
