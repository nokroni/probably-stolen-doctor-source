using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private int _libraryPage;
        private const int PracticeShortcutsPage = -1;

        private void DrawCaseLibrary()
        {
            Frame(new Rect(242,96,796,552));
            ReadableLabel(new Rect(263,115,_libraryPage == PracticeShortcutsPage || _titleIndex ? 398 : 227,45),Texts.T(_libraryPage == PracticeShortcutsPage ?
                "Doctor practice" : _titleIndex ? "Title index" : "Practice charts"),_title);
            if (Control(new Rect(893,115,123,42),Texts.T("Close"),true)) { Visible = false; return; }
            if (_libraryPage == PracticeShortcutsPage)
            {
                if (Button(ChartSlot(0),_patientA,true)) RequestPatient(SuddenCollapsePracticeSeed);
                if (Button(ChartSlot(1),_patientB,true)) RequestPatient(PumpRoomCollapsePracticeSeed);
                if (Control(ChartSlot(2),Texts.T("Loading dock fall"),true)) RequestPatient(DislocationPracticeSeed);
                if (Control(ChartSlot(3),Texts.T("Freight cart accident"),true)) RequestPatient(TraumaPracticeSeed);
                for (int i=0;i<4;i++)
                    if (Control(ChartSlot(i+4),Texts.T(MedicalPracticeName((MedicalCase)(i+1))),true))
                        RequestPatient(ClinicSession.NewMedicalReferralSeed(1,i));
                if (Control(new Rect(263,548,364,54),Texts.T("Practice charts"),true)) _libraryPage = 0;
                if (_hasTitlePracticePatient && Control(new Rect(647,548,364,54),Texts.T("Resume case"),true))
                    _caseLibrary = false;
                return;
            }
            if (Control(new Rect(716,115,158,42),Texts.T("Back"),true)) { BackFromPracticeCatalogue(); return; }
            LoadPracticeTitles();
            if (_titleIndex) { DrawPracticeIndex(); return; }
            if (Control(new Rect(497,115,205,42),Texts.T("Title index"),true))
            { _titleIndex=true; _libraryPage=0; return; }
            DrawPracticePage(_alphabetical ? _sortedCharts : _charts,185);
        }

        private sealed class PracticeChart
        {
            internal readonly string Title, Alternate;
            internal readonly int Seed;
            internal PracticeChart(string title,int seed,string alternate = null)
            { Title=title; Seed=seed; Alternate=alternate; }
        }

        private const int SecondSmoke = CriticalCatalog.VentSmoke + 3;
        private const int FirstExtra = CriticalCatalog.NightBreathing + 6;
        private const int FirstTrauma = FirstExtra + 11;
        private const int FirstLimbLoss = FirstTrauma + CriticalCatalog.FallenSupportRod - CriticalCatalog.ServiceRailFall + 1;
        private const int FirstNativeMedicine = FirstLimbLoss + CriticalCatalog.GloveLeftBehind - CriticalCatalog.SpareStamp + 1;
        private const int FirstNightmare = FirstNativeMedicine + 4;
        private const int FirstAid = FirstNightmare + 2 + CriticalCatalog.RevolutionCompanion - CriticalCatalog.RedTag + 1;
        private const int FirstQuiet = FirstAid + 1;
        private const int FirstPatrol = FirstQuiet + 2;
        private const int FirstLaundry = FirstPatrol + 2;
        private const int FirstBuilding = FirstLaundry + 2;
        private const int ServiceGantrySecondShift = FirstBuilding + 2;
        private const int FirstPulmonary = ServiceGantrySecondShift+1;
        private const int FirstCardiovascular = FirstPulmonary+4;
        private const int FirstEsophageal = FirstCardiovascular+ClinicSession.CardiovascularCount;
        private const int FirstGradeFourChallenge = FirstEsophageal+2;
        private const int FirstAdditionalShift = FirstGradeFourChallenge+CriticalCatalog.GradeFourChallengeCount;
        private static readonly (int Chart,int Draw,string TitleFormat)[] AdditionalShifts =
        {
            (40,2,"{0} · second shift"),
            (42,3,"{0} · second shift"),
            (CriticalCatalog.EastDeep,139,"{0} · third shift"),
            (CriticalCatalog.NightBreathing,139,"{0} · third shift"),
            (CriticalCatalog.RedTag,5,"{0} · second shift"),
            (CriticalCatalog.SecondWorkOrder,5,"{0} · second shift"),
            (CriticalCatalog.OneNameMissing,2,"{0} · second shift"),
            (CriticalCatalog.OneNameMissing,6,"{0} · third shift"),
            (CriticalCatalog.PumpRoomCramps,713,"{0} · second shift"),
        };
        private const int PracticePageSize = 8;
        private bool _titleIndex, _alphabetical;
        private string _catalogueLocale;
        private GUIStyle _titleField, _titleRangeStyle;
        private string _titleQuery = "", _previousQuery;
        private int _compositionFrame = int.MinValue, _compositionBackFrame = int.MinValue;
        private PracticeChart[] _charts, _sortedCharts;
        private readonly List<PracticeChart> _matches = new List<PracticeChart>();

        private PracticeChart PracticeChartAt(int entry)
        {
            if (entry >= FirstAdditionalShift)
            {
                var shift = AdditionalShifts[entry-FirstAdditionalShift];
                string caption = Texts.T(CriticalCatalog.Title(shift.Chart));
                return new PracticeChart(Format(shift.TitleFormat,caption),CriticalCatalog.Seed(shift.Draw,shift.Chart));
            }
            if (entry >= FirstGradeFourChallenge)
            {
                int chart = CriticalCatalog.BackupAirLine + entry - FirstGradeFourChallenge;
                return new PracticeChart(Texts.T(CriticalCatalog.Title(chart)),CriticalCatalog.Seed(0,chart));
            }
            if (entry >= FirstEsophageal)
            {
                int shift = entry - FirstEsophageal;
                string esophagealTitle = Texts.T(ClinicSession.EsophagealRupturePracticeTitle);
                return new PracticeChart(shift == 0 ? esophagealTitle : Format("{0} · second shift",esophagealTitle),ClinicSession.NewEsophagealRuptureSeed(shift));
            }
            if (entry>=FirstCardiovascular)
            {
                int cardiacIndex=entry-FirstCardiovascular;
                return new PracticeChart(Texts.T(ClinicSession.CardiovascularTitle(cardiacIndex)),ClinicSession.CardiovascularSeed(0,cardiacIndex));
            }
            if (entry>=FirstPulmonary)
            {
                int presentation=entry-FirstPulmonary;
                string name=Texts.T(ClinicSession.PulmonaryPracticeTitle);
                if (presentation == 3)
                    return new PracticeChart(Format("{0} · irregular rhythm",name),ClinicSession.NewPulmonaryEmbolismSeed(13));
                if (presentation!=0) name=Format(presentation==1 ? "{0} · second shift" : "{0} · third shift",name);
                return new PracticeChart(name,ClinicSession.NewPulmonaryEmbolismSeed(presentation==0 ? 1 : presentation==1 ? 0 : 2));
            }
            if (entry == ServiceGantrySecondShift)
            {
                var caption = Format("{0} · second shift",Texts.T(CriticalCatalog.Title(CriticalCatalog.ServiceGantry)));
                return new PracticeChart(caption,CriticalCatalog.ServiceGantrySecondShiftSeed);
            }
            if (entry >= FirstQuiet)
            {
                int seed;
                string caption;
                if (entry >= FirstBuilding)
                {
                    int variation = entry-FirstBuilding;
                    seed = ClinicSession.BuildingSecondOpinionSeed(variation);
                    caption = Texts.T(ClinicSession.BuildingSecondOpinionTitle);
                    if (variation != 0) caption = Format("{0} · second shift",caption);
                }
                else if (entry >= FirstLaundry)
                {
                    int variation = entry-FirstLaundry;
                    seed = CriticalCatalog.Seed(714+variation,CriticalCatalog.LaundryQueue);
                    caption = Texts.T(variation == 0 ? CriticalCatalog.LaundryQueueTitle : "A queue that never moves · Alternate record");
                }
                else if (entry >= FirstPatrol)
                {
                    int variation = entry-FirstPatrol;
                    seed = CriticalCatalog.Seed(714+variation,CriticalCatalog.PatrolBlackout);
                    caption = Texts.T(variation == 0 ? CriticalCatalog.PatrolTitle : "Two names on a report · Alternate record");
                }
                else
                {
                    int variation = entry-FirstQuiet;
                    seed = CriticalCatalog.Seed(714+variation,CriticalCatalog.QuietPurchase);
                    caption = Texts.T(CriticalCatalog.Title(CriticalCatalog.QuietPurchase));
                    if (variation != 0) caption = Format("{0} · second shift",caption);
                }
                return new PracticeChart(caption,seed);
            }
            if (entry >= FirstNightmare)
            {
                int night = entry-FirstNightmare;
                int appointment = entry == FirstAid ? CriticalCatalog.BriefFaint :
                    night < 2 ? CriticalCatalog.ChaseClustered+night : CriticalCatalog.RedTag+night-2;
                string caption = Texts.T(CriticalCatalog.Title(appointment));
                string alternate = appointment == CriticalCatalog.ChaseIncessant ? Texts.T("Alternate referral record") : null;
                return new PracticeChart(caption,CriticalCatalog.Seed(713,appointment),alternate);
            }
            if (entry >= FirstNativeMedicine)
            {
                int variation = entry-FirstNativeMedicine;
                int nativeChart = variation < 2 ? CriticalCatalog.LastKettle : CriticalCatalog.ContractLocker + variation-2;
                string caption = Texts.T(CriticalCatalog.Title(nativeChart));
                if (variation == 1) caption = Format("{0} · second shift",caption);
                return new PracticeChart(caption,CriticalCatalog.Seed(variation,nativeChart));
            }
            if (entry >= FirstTrauma)
            {
                int trauma = entry >= FirstLimbLoss ? CriticalCatalog.SpareStamp + entry - FirstLimbLoss :
                    CriticalCatalog.ServiceRailFall + entry - FirstTrauma;
                return new PracticeChart(Texts.T(CriticalCatalog.Title(trauma)),CriticalCatalog.Seed(712,trauma));
            }
            if (entry >= FirstExtra)
            {
                int seed;
                string labelForExtra;
                switch (entry - FirstExtra)
                {
                    case 0:
                        seed = ClinicSession.SickScavengerSeed;
                        labelForExtra = Texts.T(MedicalPracticeName(MedicalCase.SickScavenger));
                        break;
                    case 1:
                        seed = CriticalCatalog.Seed(713,0);
                        labelForExtra = Texts.T("Breaker cabinet");
                        break;
                    case 2:
                        seed = ClinicSession.NewMedicalReferralSeed(1,4);
                        labelForExtra = Texts.T(MedicalPracticeName(MedicalCase.ChestWall));
                        break;
                    case 3:
                        seed = CriticalCatalog.Seed(713,CriticalCatalog.CargoStrap);
                        labelForExtra = Format("{0} · second shift",Texts.T(CriticalCatalog.Title(CriticalCatalog.CargoStrap)));
                        break;
                    case 10:
                        seed = ClinicSession.NewKidneyComplaintSeed(0);
                        labelForExtra = Format("{0} · third shift",Texts.T(ClinicSession.AbdominalPracticeTitle));
                        break;
                    default:
                        int slot = entry - FirstExtra - 4;
                        var complaint = slot < 2 ? MedicalCase.AbdominalPain : slot < 4 ? MedicalCase.Headache : MedicalCase.ChestDiscomfort;
                        bool secondShift = (slot & 1) != 0;
                        seed = ClinicSession.NewComplaintSeed(0,complaint,secondShift);
                        labelForExtra = Format(secondShift ? "{0} · second shift" : "{0} · first shift",
                            Texts.T(MedicalPracticeName(complaint)));
                        break;
                }
                return new PracticeChart(labelForExtra,seed);
            }
            int index = entry - 2 - (entry >= SecondSmoke ? 1 : 0);
            bool extraScar=index>CriticalCatalog.NightBreathing;
            string title = entry == 0 ? "Tank ladder · first shift" : entry == 1 ? "Tank ladder · second shift" :
                extraScar ? "Scar revision" : CriticalCatalog.Title(index);
            string label = Texts.T(title);
            if (index>=CriticalCatalog.LunchPlain) label=Format((index & 1)==0 ? "{0} · first shift" : "{0} · second shift",label);
            if (index==CriticalCatalog.VentSmoke) label=Format(entry == SecondSmoke ? "{0} · second shift" : "{0} · first shift",label);
            if (index==CriticalCatalog.CargoStrap) label=Format("{0} · first shift",label);
            return new PracticeChart(label,entry == 0 ? ClinicSession.GrateFootSeed : entry == 1 ? ClinicSession.GratePalmSeed :
                extraScar ? CriticalCatalog.ScarSeed(712,index-CriticalCatalog.NightBreathing) : CriticalCatalog.Seed(entry == SecondSmoke ? 713 : 712,index));
        }

        private void LoadPracticeTitles()
        {
            if (_charts != null && _catalogueLocale == Texts.Locale) return;
            _catalogueLocale = Texts.Locale;
            _charts = new PracticeChart[FirstAdditionalShift + AdditionalShifts.Length];
            for (int i=0;i<_charts.Length;i++) _charts[i] = PracticeChartAt(i);
            _sortedCharts = (PracticeChart[])_charts.Clone();
            var comparer = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo(_catalogueLocale),true);
            Array.Sort(_sortedCharts,(left,right) =>
            {
                int order = comparer.Compare(left.Title,right.Title);
                return order != 0 ? order : left.Seed.CompareTo(right.Seed);
            });
            _previousQuery = null;
        }

        private string PracticeSelectionTitle(int seed)
        {
            if (seed == SuddenCollapsePracticeSeed) return Texts.T("Sudden collapse");
            if (seed == PumpRoomCollapsePracticeSeed) return Texts.T("Pump-room collapse");
            if (seed == DislocationPracticeSeed) return Texts.T("Loading dock fall");
            if (seed == TraumaPracticeSeed) return Texts.T("Freight cart accident");
            LoadPracticeTitles();
            foreach (var item in _charts)
                if (item.Seed == seed) return item.Alternate == null ? item.Title : item.Title+" · "+item.Alternate;
            return Texts.T(MedicalPracticeName(ClinicSession.MedicalCaseForSeed(seed)));
        }

        private void ResetPracticeIndex()
        {
            _titleIndex = _alphabetical = false;
            _titleQuery = "";
            _previousQuery = null;
            _compositionFrame = _compositionBackFrame = int.MinValue;
        }

        private bool TitleCompositionHandlesBack(int frame)
        {
            if (!_caseLibrary || !_titleIndex || _confirmReset) return false;
            if (_compositionBackFrame == frame) return true;
            // Windows may have cleared the pre-edit before the native Back binding runs in this frame.
            if (string.IsNullOrEmpty(Input.compositionString) && _compositionFrame < frame-1) return false;
            _compositionFrame = int.MinValue;
            _compositionBackFrame = frame;
            return true;
        }

        private void BackFromPracticeCatalogue()
        {
            if (_alphabetical && !_titleIndex) { _titleIndex = true; _libraryPage = 0; }
            else if (_titleIndex) { ResetPracticeIndex(); _libraryPage = 0; }
            else _libraryPage = PracticeShortcutsPage;
        }

        private void DrawPracticeChart(PracticeChart item,Rect chart)
        {
            if (item.Alternate != null)
            {
                ReadableLabel(new Rect(chart.x+10,chart.y,chart.width-20,22),item.Title,_small);
                chart = new Rect(chart.x,chart.y+24,chart.width,38);
            }
            if (Control(chart,item.Alternate ?? item.Title,true)) RequestPatient(item.Seed);
        }

        private void DrawPracticeIndex()
        {
            ReadableLabel(new Rect(263,164,145,38),Texts.T("Find by title"),_label);
            var field = new Rect(414,164,435,38);
            Fill(field,Edge);
            Fill(new Rect(field.x+2,field.y+2,field.width-4,field.height-4),Background);
            if (_titleField == null || _titleField.font != _label.font)
                _titleField = new GUIStyle(_label) { wordWrap=false, padding=new RectOffset(9,9,1,1) };
            if (_compositionBackFrame != Time.frameCount && !string.IsNullOrEmpty(Input.compositionString))
                _compositionFrame = Time.frameCount;
            string edited = GUI.TextField(field,_titleQuery,80,_titleField);
            if (edited != _titleQuery) _compositionFrame=int.MinValue;
            _titleQuery = edited;
            if (Control(new Rect(863,164,149,38),Texts.T("Clear"),_titleQuery.Length>0)) _titleQuery="";
            string query = _titleQuery.Trim();
            if (query.Length == 0)
            {
                if (_titleRangeStyle == null || _titleRangeStyle.font != _button.font)
                    _titleRangeStyle = new GUIStyle(_button) {
                        alignment=TextAnchor.MiddleLeft, fontSize=18, wordWrap=true,
                        padding=new RectOffset(12,10,3,3)
                    };
                int groups = (_sortedCharts.Length+PracticePageSize-1)/PracticePageSize;
                for (int i=0;i<groups;i++)
                {
                    int first = i*PracticePageSize;
                    string start = _sortedCharts[first].Title;
                    string end = _sortedCharts[Math.Min(first+PracticePageSize,_sortedCharts.Length)-1].Title;
                    Rect range = new Rect(263+i%2*384,208+i/2*54,364,53);
                    string caption = start == end ? start : start+"  –  "+end;
                    string visibleCaption = start == end ? start : start+"\n– "+end;
                    if (Control(range,caption,true,visibleCaption:visibleCaption,captionStyle:_titleRangeStyle))
                    { _titleIndex=false; _alphabetical=true; _libraryPage=i; }
                }
                _previousQuery = null;
                return;
            }
            if (_previousQuery != query)
            {
                _previousQuery=query;
                _libraryPage=0;
                _matches.Clear();
                foreach (var item in _sortedCharts)
                    if (item.Title.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 ||
                        item.Alternate?.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0) _matches.Add(item);
            }
            if (_matches.Count == 0)
                ReadableLabel(new Rect(263,230,747,54),Texts.T("No matching titles"),_label);
            else DrawPracticePage(_matches,230);
        }

        private static Rect ChartSlot(int slot,float top = 185) =>
            new Rect(263+slot%2*384,top+slot/2*78,364,62);

        private void DrawPracticePage(IReadOnlyList<PracticeChart> charts,float top)
        {
            for (int i=0;i<PracticePageSize;i++)
            {
                int entry=_libraryPage*PracticePageSize+i;
                if (entry>=charts.Count) break;
                DrawPracticeChart(charts[entry],ChartSlot(i,top));
            }
            if (Control(new Rect(263,548,175,53),"‹",_libraryPage > 0)) _libraryPage--;
            int pages = (charts.Count + PracticePageSize - 1) / PracticePageSize;
            int tabStep = Math.Min(43,390/pages);
            for (int page=0; page<pages; page++)
            {
                var tab = new Rect(442+page*tabStep,553,tabStep-4,43);
                string number = (page+1).ToString();
                if (page == _libraryPage)
                {
                    ReadableLabel(tab,number,_label);
                    Fill(new Rect(tab.x+4,tab.y+tab.height-4,tab.width-8,2),EcgInk);
                }
                else if (Control(tab,number,true)) _libraryPage=page;
            }
            if (Control(new Rect(836,548,175,53),"›",_libraryPage + 1 < pages)) _libraryPage++;
        }
    }
}
