using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ProbablyStolenDoctor.Clinic
{
    internal readonly struct BodyExamFinding
    {
        internal readonly string Observation;
        internal readonly PartInjury Injury;
        internal readonly bool Limited;
        internal readonly bool Absent;
        internal readonly bool SalveComfort;

        internal BodyExamFinding(string observation, PartInjury injury, bool limited = false, bool absent = false, bool salveComfort = false)
        {
            Observation = observation;
            Injury = injury;
            Limited = limited;
            Absent = absent;
            SalveComfort = salveComfort;
        }

        internal bool Notable => Limited || SalveComfort || !String.IsNullOrEmpty(Observation) || Injury != PartInjury.None;
    }

    internal sealed class BodyExamSnapshot
    {
        private const PartInjury KnownInjuries = PartInjury.Bleeding | PartInjury.Fracture | PartInjury.Dressed |
            PartInjury.Splinted | PartInjury.Dislocation | PartInjury.Reduced | PartInjury.Water |
            PartInjury.Burn | PartInjury.InfectedWound;
        private readonly BodyExamFinding[] _findings;
        internal double Time { get; }

        internal BodyExamSnapshot(double time,BodyExamFinding[] findings)
        { Time = time; _findings = findings; }

        internal static string AppointmentKey(string visitKey,int seed) =>
            visitKey + ".body-exam-v1." + seed.ToString(CultureInfo.InvariantCulture);

        internal BodyExamFinding At(BodyPart part) => part == BodyPart.None ? default : _findings[(int)part];

        internal string Encode()
        {
            var data = new StringBuilder(Time.ToString("R",CultureInfo.InvariantCulture));
            foreach (var part in ClinicSession.BodyExamOrder)
            {
                var finding = At(part);
                data.Append('\n').Append((int)finding.Injury).Append(',').Append(finding.Absent ? '2' : finding.Limited ? '1' : '0').Append(',');
                if (!String.IsNullOrEmpty(finding.Observation))
                    data.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(finding.Observation)));
                if (finding.SalveComfort) data.Append(",1");
            }
            return data.ToString();
        }

        internal static BodyExamSnapshot Decode(string text)
        {
            if (String.IsNullOrEmpty(text) || text.Length > 16384) return null;
            string[] lines = text.Split('\n');
            var parts = ClinicSession.BodyExamOrder;
            if (lines.Length != parts.Count + 1 ||
                !Double.TryParse(lines[0],NumberStyles.Float,CultureInfo.InvariantCulture,out double time) ||
                Double.IsNaN(time) || Double.IsInfinity(time) || time < 0) return null;
            var findings = new BodyExamFinding[(int)BodyPart.LeftFoot + 1];
            for (int i = 0; i < parts.Count; i++)
            {
                string[] fields = lines[i+1].Split(',');
                bool salveComfort = fields.Length == 4 && fields[1] == "0" && fields[3] == "1";
                if ((fields.Length != 3 && !salveComfort) || (fields[1] != "0" && fields[1] != "1" && fields[1] != "2") ||
                    !Int32.TryParse(fields[0],NumberStyles.None,CultureInfo.InvariantCulture,out int injury) ||
                    ((PartInjury)injury & ~KnownInjuries) != 0) return null;
                string observation;
                try { observation = Encoding.UTF8.GetString(Convert.FromBase64String(fields[2])); }
                catch (FormatException) { return null; }
                findings[(int)parts[i]] = new BodyExamFinding(observation,(PartInjury)injury,fields[1]=="1",fields[1]=="2",salveComfort);
            }
            return new BodyExamSnapshot(time,findings);
        }
    }

    public sealed partial class ClinicSession
    {
        internal const double BodyExamSeconds = 2.5;
        private const double AlertBrainReserve = .72;
        internal static readonly IReadOnlyList<BodyPart> BodyExamOrder = Array.AsReadOnly(new[]
        {
            BodyPart.Head, BodyPart.Chest, BodyPart.Abdomen,
            BodyPart.RightUpperArm, BodyPart.RightForearm, BodyPart.RightHand,
            BodyPart.LeftUpperArm, BodyPart.LeftForearm, BodyPart.LeftHand,
            BodyPart.RightThigh, BodyPart.RightLowerLeg, BodyPart.RightFoot,
            BodyPart.LeftThigh, BodyPart.LeftLowerLeg, BodyPart.LeftFoot
        });

        private double _bodyExamEnd = -1;
        internal BodyExamSnapshot CompletedBodyExam { get; private set; }
        internal BodyExamSnapshot PreviousBodyExam { get; private set; }
        internal double BodyExamAt => CompletedBodyExam?.Time ?? -1;
        internal bool BodyExamRunning => _bodyExamEnd >= 0;
        internal double BodyExamProgress => BodyExamRunning ? Clamp(1 - (_bodyExamEnd - _time) / BodyExamSeconds, 0, 1) : 0;
        internal BodyExamFinding LastBodyFinding(BodyPart part) => CompletedBodyExam?.At(part) ?? default;

        private string BodyExamAccessIssue => _view.Stage == ClinicStage.AwaitingAdmission ? "Admit the patient first." :
            IsTerminal ? "This encounter has ended." : PowerNeedsIsolation ? "Disconnect the power cable first." :
            HandsOccupied || _view.CprActive && !_view.PoweredCprActive ? "Your hands are busy. Finish the current task first." : null;
        internal string BodyExamIssue => BodyExamRunning ? "Body exam in progress." : BodyExamAccessIssue;

        internal bool TryStartBodyExam()
        {
            if (BodyExamIssue != null) return false;
            _bodyExamEnd = _time + BodyExamSeconds;
            Emit(ClinicEventKind.ExamStarted,"");
            return true;
        }

        internal void CancelBodyExam() => _bodyExamEnd = -1;

        private void AdvanceBodyExam()
        {
            if (!BodyExamRunning) return;
            if (BodyExamAccessIssue != null) { CancelBodyExam(); return; }
            if (_time + 1e-8 < _bodyExamEnd) return;
            CancelBodyExam();

            if (GrateVisit) { _bootOpened = true; _palmOpened = true; }
            ObserveWorkOrder();
            if (StoryLimb && UsesLimbHandover) RecordStoryExam();
            if (IsMedicalReferral && CanObserve(MedicalExamSite)) RecordMedicalExam();
            bool readDialysisCard = IsCriticalReferral && RecordCriticalBodyExam();
            RecordComplicationBreathingCheck(BodyPart.Chest);

            var findings = new BodyExamFinding[(int)BodyPart.LeftFoot + 1];
            foreach (var part in BodyExamOrder)
                findings[(int)part] = ObserveBodySite(part);
            PreviousBodyExam = CompletedBodyExam;
            CompletedBodyExam = new BodyExamSnapshot(_time,findings);
            foreach (var part in BodyExamOrder)
            {
                var finding = findings[(int)part];
                if (!finding.Absent && CanObserve(part))
                {
                    RecordDreamDustFinding(part);
                    ObserveBedsideExam(part,finding.Injury);
                }
            }
            CareJournal.RecordExam(CompletedBodyExam);
            RecordBillableMeasurement(ClinicEquipmentUse.Exam,true,_hasPulse ? 1 : 0,1);
            Emit(ClinicEventKind.ExamCompleted,"");
            Accept(RevealBleed(BodyPart.None) ?? (readDialysisCard ? SourceFinding(BodyPart.LeftForearm) : "Body exam recorded."),finding:true);
        }

        private bool CanObserve(BodyPart part) => part != BodyPart.Chest || !_view.CompressorAttached;

        private bool RecordCriticalBodyExam()
        {
            bool readDialysisCard = DialysisArrest && RecordDialysisCard();
            if (!DialysisArrest && CanObserve(_critical.Site) && _criticalExam < 0) _criticalExam = _time;
            if (SealantReferral)
                _sealantSitesChecked |= (1u << (int)BodyPart.Head) | (1u << (int)BodyPart.RightHand) |
                    (1u << (int)BodyPart.RightForearm) | (1u << (int)BodyPart.LeftHand) | (1u << (int)BodyPart.LeftForearm);
            foreach (var part in BodyExamOrder)
            {
                if (CanObserve(part)) RecordFieldExamSite(part);
            }
            return readDialysisCard;
        }

        private BodyExamFinding ObserveBodySite(BodyPart part)
        {
            if (SiteAbsent(part)) return new BodyExamFinding(LimbLossFinding(part),PartInjury.None,absent:true);
            if (!CanObserve(part)) return new BodyExamFinding("Chest covered by the compression frame.", PartInjury.None, true);
            var injury = _isolatedDislocation ? InjuryAt(part) : VisibleInjury(part);
            string observation = StoryLimb && _storyExamined && part == StorySite ? StoryFinding :
                IsCriticalReferral ? SourceFinding(part) : IsMedicalReferral ? MedicalFinding(part) : GrateFinding(part);
            if (Manikin && part == BodyPart.Chest)
                observation = _view.AirwaySupported ? "The chest plate lifts with the bag." : "The chest plate is still.";
            if (_recoveryMonitor && part == BodyPart.Chest)
                observation = _view.AirwaySupported ? "Both sides of the chest rise evenly." : "The chest barely rises. The finger clip is in place.";
            if (_recoveryMonitor && part == BodyPart.RightHand)
                observation = _oxGood ? "The clip is seated flat against the finger." : "The finger clip twists loose.";
            if (!_hasPulse && !Manikin && String.IsNullOrEmpty(observation) && injury == PartInjury.None &&
                (part == BodyPart.Head || part == BodyPart.LeftHand || part == BodyPart.RightHand ||
                 part == BodyPart.LeftUpperArm || part == BodyPart.RightUpperArm))
                return new BodyExamFinding("The patient cannot follow commands.", injury, true);
            if (_hasPulse && !Manikin && part == BodyPart.Head && String.IsNullOrEmpty(observation) && _organs.Brain < AlertBrainReserve)
                observation = "They open their eyes when I call, then drift off again.";
            if (_hasPulse && PressureInjury && part == BodyPart.Head)
                observation = NewFocalChange;
            if (_hasPulse && (part == BodyPart.LeftUpperArm || part == BodyPart.RightUpperArm))
            {
                if (PressureInjury || _medicalCase == MedicalCase.Stroke || _medicalCase == MedicalCase.Headache && _headacheFinding == HeadacheFocalExam)
                    observation = part == BodyPart.LeftUpperArm ? "The left arm drifts down." : "The right arm holds steady.";
                else if (_medicalCase == MedicalCase.LowGlucose)
                    observation = OrdinaryGlucose < StableGlucose ? "The arm shakes when they try to hold it up." : "They hold the arm steady.";
            }
            if (_nativePainRelief!=null && BreathingUnaided && _organs.Brain>=AlertBrainReserve &&
                ((injury & (PartInjury.Splinted|PartInjury.Reduced))!=0 || ChestWallVisit && part==BodyPart.Chest) &&
                string.IsNullOrEmpty(observation))
                observation = _nativePainRelief==NativeMedicine.Oxymore ?
                    "It hurts less. They look sleepy. Keep an eye on breathing." :
                    "They relax their grip. Moving still hurts a little.";
            if (_minorWound && (injury&PartInjury.Bleeding)!=0 && string.IsNullOrEmpty(observation))
            {
                if (_nativeRoe) observation="The graft roe has settled evenly over the scrape.";
                else if (_nativePrep) observation="The skin around the scrape is clean.";
            }
            bool salveComfort = part == _nativeSalveSite && !Manikin && BreathingUnaided && !_ventRunning &&
                _organs.Brain >= AlertBrainReserve;
            if (BleedAlert && BleedSite(part)) observation=BleedFinding;
            return new BodyExamFinding(observation, injury, salveComfort:salveComfort);
        }

        internal bool ReadDialysisCard() =>
            RecordDialysisCard() && Accept(SourceFinding(BodyPart.LeftForearm));

        private bool RecordDialysisCard()
        {
            if (!DialysisArrest || !IsCriticalAlive || DialysisCardChecked) return false;
            CareJournal.Filings.Add(ChartFilingKind.History);
            _criticalExam = _time;
            return true;
        }
    }
}
