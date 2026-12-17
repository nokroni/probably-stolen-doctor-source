using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private const string QuickPinSetting = "clinic.quick-care-pin";
        private const string QuickDressing = "basic-dressing";
        private const string QuickDressingName = "Apply dressing";
        private const int QuickRows = 7;
        private const int QuickPanelInset = 12;
        private static readonly string[] QuickMedicineIds = { "broadguard", "glucorescue", "clearflow", "pulselift", "heparin",
            ClinicSession.PressorBridgeKey, ClinicSession.RhythmBufferKey, ClinicSession.EpinephrineKey };
        private enum QuickPanel { None, Medicines, Dose, DressingSite, Pins }
        private struct QuickDose
        {
            internal GameItem Pack;
            internal int Purity, Price, Chance;
            internal bool Extra;
        }

        private struct QuickWrap
        {
            internal DressingKind Kind;
            internal bool Graft;
            internal GameItem Pack;
            internal int Price;
        }

        private QuickPanel _quickPanel;
        private ClinicSession _quickEncounter;
        private string _quickMedicine;
        private BodyPart _quickAccess;
        private string _practicePin = QuickDressing;
        private string _quickNotice;
        private string _quickConfirmExtra;
        private int _quickStart, _suggestedCount;
        private bool _quickStockOnly, _quickExamHere;
        private readonly List<string> _quickStockList = new List<string>();
        private bool _examLinkOffered;
        private List<string> QuickPage => _quickStockOnly ? _quickStockList : _quickList;
        private readonly Dictionary<string, QuickDose> _quickDoses = new Dictionary<string, QuickDose>();
        private readonly List<string> _quickList = new List<string>();
        private readonly List<BodyPart> _quickSites = new List<BodyPart>();
        private readonly Sprite[] _compoundIcons = new Sprite[3];
        private GUIStyle _quickUtilityButton, _quickUtilityDisabled;

        private string QuickPinned => _shopContext ? ModHelper.GetModData(DoctorMod.ModId,QuickPinSetting,QuickDressing) : _practicePin;
        private bool QuickCareOpen => _quickPanel != QuickPanel.None && _quickEncounter == _session;

        private bool DrawEpinephrineShortcut(Rect row,bool active)
        {
            if (!_session.ShowEpinephrineShortcut) return false;
            string blocked = CriticalEquipmentIssue(CriticalAction.GiveEpinephrine) ??
                _session.CriticalActionIssue(CriticalAction.GiveEpinephrine,_selectedPart);
            if (blocked == null && !CriticalStock(ClinicSession.EpinephrineKey))
                blocked = "A sealed pack and a syringe are needed.";
            if (Control(row,Texts.T("Epinephrine"),active,blocked,tone:ControlTone.Resuscitation))
                OpenQuickCare(QuickPanel.Dose,ClinicSession.EpinephrineKey);
            return true;
        }

        private void DrawAvailableCompoundActions(Rect row,bool active)
        {
            if (_selectedPart != BodyPart.LeftForearm && _selectedPart != BodyPart.RightForearm) return;
            var bridge = CriticalAction.GivePressorBridge;
            var buffer = CriticalAction.GiveRhythmBuffer;
            bool Ready(CriticalAction action) => CriticalEquipmentIssue(action) == null &&
                _session.CriticalActionIssue(action,_selectedPart) == null && CriticalStock(ClinicSession.StockFor(action));
            bool showBridge = Ready(bridge), showBuffer = Ready(buffer);
            if (showBridge && showBuffer) row.width = (row.width-6)/2;
            if (showBridge && Control(row,Texts.T("Pressor Bridge"),active,tone:ControlTone.Treatment))
                OpenQuickCare(QuickPanel.Dose,ClinicSession.PressorBridgeKey);
            if (showBridge && showBuffer) row.x += row.width+6;
            if (showBuffer && Control(row,Texts.T("Rhythm Buffer"),active,tone:ControlTone.Treatment))
                OpenQuickCare(QuickPanel.Dose,ClinicSession.RhythmBufferKey);
        }

        private static string QuickName(string key)
        {
            if (key == "heparin") return "Heparin";
            if (key == "redblood") return "Blood Bag";
            if (key == "blueblood") return "Blue Blood";
            if (key == "naloxgone") return "Naloxgone";
            if (key == ClinicSession.PressorBridgeKey) return "Pressor Bridge";
            if (key == ClinicSession.RhythmBufferKey) return "Rhythm Buffer";
            if (key == ClinicSession.EpinephrineKey) return "Epinephrine";
            if (NativeMedicine.CareItem(key) is string native) return NativeMedicine.MedicalName(native);
            int index = Array.IndexOf(PackIds,key);
            return index >= 0 ? PackNames[index] : QuickDressingName;
        }

        private void CloseQuickCare()
        {
            _quickPanel = QuickPanel.None;
            _quickEncounter = null;
            _quickMedicine = null;
            _quickNotice = null;
            _quickConfirmExtra = null;
            _quickStart = _suggestedCount = 0;
            _quickDoses.Clear();
            _quickList.Clear();
            _quickStockList.Clear();
            _quickStockOnly=_quickExamHere=false;
            _quickSites.Clear();
        }

        private readonly HashSet<string> _lowForBooking=new HashSet<string>();
        private string _fundItem;
        private static string StockId(string drug) => drug switch {
            "redblood"=>DoctorKit.Blood,"blueblood"=>DoctorKit.BlueBlood,"sterile" or "pleuraldrain"=>"doctor_sterile_kit",
            _=>"doctor_"+drug };
        private void OpenQuickCare(QuickPanel panel, string key = null)
        {
            CloseQuickCare();
            _lowForBooking.Clear();
            _fundItem=null;
            if (_shopContext && HasDayOneVisit && panel is QuickPanel.Medicines or QuickPanel.Dose)
            {
                foreach (var item in DoctorNightDesk.ExpectedStock(StoreStation.Instance.dayCounter))
                    if (DoctorSupplies.NightShelfUnits(item.Key)<=item.Value) _lowForBooking.Add(item.Key);
                if (RecoveryEncounter!=null)
                {
                    string bill="clinic.expense."+RecoveryEncounter;
                    string item=ModHelper.GetModData(DoctorMod.ModId,bill+".approved","");
                    if (item.Length>0 && ModHelper.GetModDataInt(DoctorMod.ModId,bill+"."+item,0)==0) _fundItem=item;
                }
            }
            _quickEncounter = _session;
            _quickPanel = panel;
            _quickMedicine = key;
            _quickAccess = (_selectedPart == BodyPart.RightForearm || _session.ForearmAccessIssue(BodyPart.LeftForearm) != null) &&
                _session.ForearmAccessIssue(BodyPart.RightForearm) == null ?
                BodyPart.RightForearm : BodyPart.LeftForearm;
            if (panel == QuickPanel.Medicines)
            {
                var medicines = new List<string>(QuickMedicineIds);
                medicines.Remove(ClinicSession.EpinephrineKey);
                if (_session.EpinephrineLicensed)
                    medicines.Insert(_session.ShowEpinephrineShortcut || _session.ChaseDispatch ? 0 : medicines.Count,ClinicSession.EpinephrineKey);
                if (_extraMedicineLots != null)
                {
                    medicines.Add("naloxgone");
                    if (!WardBloodConsole) medicines.AddRange(new[] { "redblood", "blueblood" });
                }
                foreach (string id in NativeMedicine.BedsideItems) medicines.Add(NativeMedicine.CareKey(id));
                foreach (string drug in medicines) SelectQuickLot(drug,0);
                // Only promote native medicines after a visible finding or an interview.
                // Keep urgent shortcuts first. Do not sort by the hidden diagnosis.
                if (_session.BodyExamAt>=0 && !_session.ShowEpinephrineShortcut && !_session.ChaseDispatch &&
                    !_session.View.CprActive && !_session.View.HandsBusy)
                {
                    foreach (string id in NativeMedicine.BedsideItems)
                    {
                        string drug=NativeMedicine.CareKey(id);
                        if (id==NativeMedicine.Synaprest && _session.CanDiscussRecovery ||
                            _quickDoses.ContainsKey(drug) && QuickDoseIssue(drug,true,false)==null)
                            _quickList.Add(drug);
                    }
                    _suggestedCount=_quickList.Count;
                }
                foreach (bool inStock in new[] { true, false })
                    foreach (string drug in medicines)
                        if (_quickDoses.ContainsKey(drug)==inStock && !_quickList.Contains(drug)) _quickList.Add(drug);
                foreach (string drug in _quickList)
                    if (_quickDoses.ContainsKey(drug)) _quickStockList.Add(drug);
            }
            else if (panel == QuickPanel.Dose) SelectQuickLot(key,0);
            else if (panel == QuickPanel.DressingSite) _quickSites.AddRange(QuickDressingSites());
        }

        private void DrawQuickCareRail(bool active)
        {
            var rail = WardUpright ? new Rect(220,99,203,32) :
                InteractiveWard ? new Rect(179,99,183,32) : new Rect(809,603,459,32);
            if (!DrawWardPlate(rail)) Frame(rail);
            string pin = QuickPinned;
            if (Array.IndexOf(QuickMedicineIds,pin) < 0 || pin == ClinicSession.EpinephrineKey && !_session.EpinephrineLicensed)
                pin = QuickDressing;
            var shortcut = new Rect(rail.x+6,rail.y+2,rail.width-13,28);
            if (pin == QuickDressing)
            {
                var sites = QuickDressingSites();
                bool pressureFirst = sites.Count == 1 && QuickNeedsPressure(sites[0]);
                string caption = Format("Quick · {0}",Texts.T(pressureFirst ? ClinicSession.HoldPressureCaption : QuickDressingName));
                if (sites.Count == 1 && TryQuickWrap(sites[0],out var wrap) && wrap.Price >= 0)
                {
                    if (wrap.Graft) caption=Format("Quick · {0}",Texts.T("Fish skin"));
                    caption += " · " + Format("{0} Cr",wrap.Price);
                }
                if (Control(shortcut,caption,active && sites.Count > 0,tone:ControlTone.Treatment))
                {
                    if (sites.Count == 1) StartQuickDressing(sites[0]);
                    else OpenQuickCare(QuickPanel.DressingSite);
                }
                if (sites.Count == 0 && shortcut.Contains(_pointer))
                    _hoverReason = _session.View.HandsBusy ? "Finish the current task first." : "No observed wound has an available dressing.";
                return;
            }

            var tone = pin == ClinicSession.EpinephrineKey ? ControlTone.Resuscitation : ControlTone.Treatment;
            if (Control(shortcut,Format("Quick · {0}",Texts.T(QuickName(pin))),active,tone:tone)) OpenQuickCare(QuickPanel.Dose,pin);
        }

        private void DrawQuickPinOpening(bool empty)
        {
            float top = empty ? 410 : 601;
            Rect rect = InteractiveWard ? (empty ? new Rect(216,192,204,38) : CareNavigationBounds) :
                new Rect(423,top,364,36);
            if (Control(rect,Texts.T("Pin Quick care action"),true)) OpenQuickCare(QuickPanel.Pins);
        }

        private List<BodyPart> QuickDressingSites()
        {
            var sites = new List<BodyPart>();
            foreach (BodyPart part in ClinicSession.BodyExamOrder)
            {
                PartInjury visible = _session.VisibleInjury(part);
                if ((visible & (PartInjury.Bleeding | PartInjury.Burn | PartInjury.InfectedWound)) == 0 || (visible & PartInjury.Dressed) != 0) continue;
                if (TryQuickWrap(part,out _)) sites.Add(part);
            }
            return sites;
        }

        private PartTreatment QuickDressingTreatment(BodyPart part) =>
            (_session.VisibleInjury(part) & (PartInjury.Burn | PartInjury.InfectedWound)) != 0 ?
                _session.SourceDressingTreatment : PartTreatment.Dress;

        private bool QuickNeedsPressure(BodyPart part) =>
            _session.PartTreatmentIssue(part,PartTreatment.Dress) == ClinicSession.PressureFirst &&
            _session.CanTreatPart(part,PartTreatment.HoldPressure);

        private bool TryQuickWrap(BodyPart part,out QuickWrap wrap)
        {
            var treatment = QuickDressingTreatment(part);
            wrap = new QuickWrap { Kind = DressingKind.Included, Price = -1 };
            if (QuickNeedsPressure(part)) return true;
            if (GraftPractice)
            {
                wrap.Kind=DressingKind.Basic;
                return _session.DressingIssue(part,treatment,wrap.Kind)==null;
            }
            if (_quote != null)
            {
                for (var kind = DressingKind.Basic; kind <= DressingKind.Topical; kind++)
                {
                    if (_session.DressingIssue(part,treatment,kind) != null) continue;
                    string key = ClinicSession.DressingKey(part,kind);
                    var lots = MedicineLots(key);
                    if (lots != null && lots.Count > 0)
                    {
                        wrap = new QuickWrap { Kind = kind, Pack = lots[0].Pack, Price = lots[0].Price };
                        return true;
                    }
                    int price = lots == null ? DressingPrice(part,kind) : -1;
                    if (price < 0) continue;
                    wrap = new QuickWrap { Kind = kind, Price = price };
                    return true;
                }
            }
            if (_session.DressingIssue(part,treatment,DressingKind.Included) == null) return true;
            int graftPrice=GraftPrice(part);
            if (graftPrice<0) return false;
            wrap=new QuickWrap { Graft=true, Price=graftPrice };
            return true;
        }

        private void StartQuickDressing(BodyPart part)
        {
            if (QuickNeedsPressure(part))
            {
                if (!_session.TryTreatPart(part,PartTreatment.HoldPressure)) return;
                CloseQuickCare();
                _selectedPart = part;
                if (_replaying && !Application.isFocused) _pendingPlaytestPressure = _session.ActiveProcedure;
                _feedbackUntil = 0;
                RefreshText();
                return;
            }
            if (!TryQuickWrap(part,out var selected)) return;
            if (selected.Graft)
            {
                if (!_session.TryTreatPart(part,PartTreatment.Graft,SpendGraft)) return;
                CloseQuickCare();
                _selectedPart=part;
                _feedbackUntil=0;
                RefreshText();
                return;
            }
            var treatment = QuickDressingTreatment(part);
            bool SpendExact(BodyPart site,DressingKind kind)
            {
                if (GraftPractice) return true;
                var lots = MedicineLots(ClinicSession.DressingKey(site,kind));
                if (lots == null)
                    return selected.Pack == null && DressingPrice(site,kind) == selected.Price && SpendDressing(site,kind);
                foreach (var lot in lots)
                    if (lot.Pack == selected.Pack && lot.Price == selected.Price)
                        return Administer(ClinicSession.DressingKey(site,kind),lot.Pack) == DoseResult.Responded;
                return false;
            }
            CloseQuickCare();
            StartDressing(part,treatment,selected.Kind,SpendExact,selected.Pack);
        }

        private void SelectQuickLot(string key, int index)
        {
            bool extra = QuickUsesExtra(key);
            var lots = QuickMedicineLots(key,extra);
            if (lots != null && lots.Count > 0)
            {
                var lot = lots[index];
                _quickDoses[key] = new QuickDose
                { Pack = lot.Pack, Purity = lot.Purity, Price = lot.Price, Extra = extra,
                    Chance = extra ? MedicinePotency.Chance(lot.Purity) : PreviewDoseChance(key,lot.Purity) };
                return;
            }
            if (lots != null || !CriticalStock(key)) { _quickDoses.Remove(key); return; }
            int purity = HasCriticalDrill ? 100 : PreviewPurity(key);
            if (purity < 0) { _quickDoses.Remove(key); return; }
            _quickDoses[key] = new QuickDose
            { Purity = purity, Price = _quote?.Invoke(key) ?? -1, Chance = PreviewDoseChance(key,purity) };
        }

        private bool CurrentQuickLot(string key, QuickDose dose, IReadOnlyList<(GameItem Pack,int Purity,int Price)> lots,
            out int index, out int count)
        {
            index = -1;
            count = 0;
            if (lots == null)
            {
                count = CriticalStock(key) ? 1 : 0;
                int purity = HasCriticalDrill ? 100 : PreviewPurity(key);
                return count != 0 && dose.Pack == null && dose.Purity == purity &&
                    dose.Price == (_quote?.Invoke(key) ?? -1) && dose.Chance == PreviewDoseChance(key,purity);
            }
            for (int i = 0; i < lots.Count; i++)
            {
                var lot = lots[i];
                count += lot.Pack == null ? 0 : Math.Max(0,lot.Pack.unitCount);
                if (lot.Pack == dose.Pack) index = i;
            }
            return index >= 0 && lots[index].Pack != null && lots[index].Pack.unitCount > 0 &&
                lots[index].Purity == dose.Purity && lots[index].Price == dose.Price &&
                dose.Chance == (dose.Extra ? MedicinePotency.Chance(dose.Purity) : PreviewDoseChance(key,dose.Purity));
        }

        private bool QuickUsesExtra(string key) => !(_session.RecoveryVisit && NativeMedicine.CareItem(key) == NativeMedicine.Synaprest) &&
            _extraMedicineLots != null && !HasCriticalDrill &&
            _session.IsEquipmentEligible && ClinicSession.AllowsExtraDose(key) && QuickIndicationIssue(key) != null;

        private IReadOnlyList<(GameItem Pack,int Purity,int Price)> QuickMedicineLots(string key,bool extra) =>
            extra ? ExtraMedicineLots(key) : MedicineLots(key);

        private string QuickDoseIssue(string key,bool stocked,bool extra)
        {
            if (!LiveCare || _session.PowerNeedsIsolation) return "This action is unavailable now.";
            if (_session.View.HandsBusy) return "Finish the current task first.";
            bool needsNeedle = ClinicSession.ExtraMedicineNeedsNeedle(key);
            if (PhysicalEquipment && needsNeedle && (!_hasRack || !_trayFitted)) return "Fit the syringe tray.";
            if (!stocked) return needsNeedle ? "A sealed pack and a syringe are needed." : "Out of stock";
            if (extra)
                return (ClinicSession.ExtraMedicineDevice(key) != CriticalGear.None ? CriticalEquipmentIssue(QuickCriticalAction(key)) : null) ??
                    _session.ExtraMedicineIssue(key,QuickDrugSite(key));
            return QuickIndicationIssue(key);
        }

        private string QuickIndicationIssue(string key)
        {
            if (NativeMedicine.CareItem(key) is string native)
                return _session.NativeMedicineIssue(native,NativeMedicineSite(native));
            if (_session.BodyExamAt < 0 && !ClinicSession.IsCompoundKey(key) &&
                (key != "clearflow" || !_session.IsCriticalReferral) &&
                (key != "glucorescue" || double.IsNaN(_session.MeasuredGlucose)))
                return "Use Body exam to check all sites.";
            if (key == "heparin" && !_session.PulmonaryTransferVisit && _session.PrintSamples == null) return "Acquire a 12-lead ECG.";
            if (QuickUsesCriticalAction(key))
            {
                var action = QuickCriticalAction(key);
                string issue = CriticalEquipmentIssue(action) ?? _session.CriticalActionIssue(action,_quickAccess);
                if (issue == "Action is unavailable.")
                {
                    if (key == ClinicSession.PressorBridgeKey) return "For critical referrals with measured low pressure.";
                    if (key == ClinicSession.RhythmBufferKey) return "For recorded recurrent rhythms on a CHASE transfer.";
                }
                return issue;
            }
            return _session.OrdinaryDoseIssue(_quickAccess,key);
        }

        private BodyPart NativeMedicineSite(string id) => NativeMedicine.UsesForearmAccess(id) ? _quickAccess : _selectedPart;

        private BodyPart QuickDrugSite(string key) => NativeMedicine.CareItem(key) is string native ?
            NativeMedicineSite(native) : _quickAccess;

        private bool QuickUsesCriticalAction(string key) =>
            _session.IsCriticalReferral || key is "heparin" or "naloxgone" or "redblood" or "blueblood" || ClinicSession.IsCompoundKey(key);

        private CriticalAction QuickCriticalAction(string key) => key switch
        {
            "heparin" => CriticalAction.GiveHeparin,
            "redblood" => CriticalAction.Blood,
            "blueblood" => CriticalAction.Biogel,
            "naloxgone" => CriticalAction.GiveAntidote,
            "clearflow" => _session.ClearFlowTreatmentAction,
            "glucorescue" => CriticalAction.GiveGlucose,
            "pulselift" => CriticalAction.GiveSupport,
            ClinicSession.PressorBridgeKey => CriticalAction.GivePressorBridge,
            ClinicSession.RhythmBufferKey => CriticalAction.GiveRhythmBuffer,
            ClinicSession.EpinephrineKey => CriticalAction.GiveEpinephrine,
            _ => CriticalAction.GiveAntimicrobial
        };

        private void ConfirmQuickDose(string key, QuickDose dose)
        {
            ReadEquipment();
            bool extra = QuickUsesExtra(key);
            if (!QuickCareOpen || extra != dose.Extra || !CurrentQuickLot(key,dose,QuickMedicineLots(key,extra),out _,out int count) ||
                QuickDoseIssue(key,count > 0,extra) != null)
            { _quickNotice = "The stock or care state changed. Check the dose again."; return; }
            if (extra && _quickConfirmExtra != key)
            {
                _quickConfirmExtra = key;
                _quickNotice = "Extra doses can harm. Confirm to give.";
                return;
            }

            string native = NativeMedicine.CareItem(key);
            BodyPart site = QuickDrugSite(key);
            bool accepted = extra ?
                _session.TryExtraMedicine(key,site,() => AdministerExtra(key,dose.Pack),RunPoweredCriticalOperation) :
                native != null ? _session.GiveNativeMedicine(native,site,drug => Administer(drug,dose.Pack,site)) :
                QuickUsesCriticalAction(key) ?
                _session.TryCritical(QuickCriticalAction(key),_quickAccess,CriticalStock,
                    part => HasCriticalDrill ? DoseResult.Responded : Administer(part,dose.Pack),CriticalPower) :
                _session.TryGivePack(_quickAccess,key,part => Administer(part,dose.Pack));
            if (accepted) CloseQuickCare();
            else _quickNotice = _session.View.ActionFeedback;
            ShowProcedureResult();
        }

        private void DrawQuickCarePanel(bool active)
        {
            if (!QuickCareOpen) return;
            var sites = _quickPanel == QuickPanel.DressingSite ? _quickSites : null;
            float height = _quickPanel == QuickPanel.Medicines ? 550 : sites != null ? Math.Max(96,54+sites.Count*32) :
                _quickPanel == QuickPanel.Pins ? 377 : 349;
            bool chartPins = _wardChartOpen && InteractiveWard && _quickPanel == QuickPanel.Pins;
            bool medicine = _quickPanel == QuickPanel.Medicines || _quickPanel == QuickPanel.Dose;
            float width = medicine ? 480 : 382;
            var panel = new Rect(chartPins ? WardChartLeft : Workflow ? 12 : 801-width,_quickPanel == QuickPanel.Medicines ? 97 : 144,width,height);
            Frame(panel);
            string title = _quickPanel == QuickPanel.Pins ? "Pin Quick care action" :
                _quickPanel == QuickPanel.DressingSite ? "Choose a wound" :
                _quickPanel == QuickPanel.Dose ? QuickName(_quickMedicine) : "Medicines";
            bool list=_quickPanel==QuickPanel.Medicines;
            bool suggestions=list && _suggestedCount>0 && !_quickStockOnly;
            if (suggestions)
            {
                if (QuickUtilityControl(new Rect(panel.x+10,panel.y+7,Workflow ? 139 : 196,31),Texts.T("For this visit"),active && _quickStart>0))
                    _quickStart=0;
                if (QuickUtilityControl(new Rect(panel.x+(Workflow ? 154 : 212),panel.y+7,Workflow ? 138 : 200,31),Texts.T("Other medicines"),active && _quickStart==0))
                    _quickStart=_suggestedCount;
            }
            else ReadableLabel(new Rect(panel.x+12,panel.y+6,list ? 276 : panel.width-67,34),Texts.T(title),_title);
            if (list && Workflow && QuickUtilityControl(new Rect(panel.x+297,panel.y+7,130,31),
                Texts.T(_quickStockOnly ? "All medicines" : "In stock"),active && (_quickStockOnly || _quickStockList.Count>0)))
            {
                _quickStockOnly=!_quickStockOnly;
                _quickStart=0;
                _quickConfirmExtra=null;
                return;
            }
            if (Button(new Rect(panel.x+panel.width-46,panel.y+6,36,33),_close,true)) { CloseQuickCare(); return; }

            if (_quickPanel == QuickPanel.Pins)
            {
                DrawQuickPins(panel);
                return;
            }
            if (_quickPanel == QuickPanel.DressingSite)
            {
                if (sites.Count == 0)
                    ReadableLabel(new Rect(panel.x+13,190,356,41),Texts.T("No observed wound has an available dressing."),_small);
                for (int i = 0; i < sites.Count; i++)
                {
                    BodyPart site = sites[i];
                    if (Control(new Rect(panel.x+13,190+i*32,356,30),PartName(site),active && TryQuickWrap(site,out _)))
                    { StartQuickDressing(site); return; }
                }
                return;
            }

            LoadCriticalIcons();
            DrawQuickAccess(panel,panel.y+(Workflow ? 68 : 54),active);
            if (_quickPanel == QuickPanel.Dose)
            {
                if (_session.RecoveryVisit && NativeMedicine.CareItem(_quickMedicine) == NativeMedicine.Synaprest)
                    DrawRecoveryChoice(panel,active);
                if (QuickCareOpen) DrawQuickMedicineRow(panel,_quickMedicine,Workflow ? 249 : 240,active && !_session.CanDiscussRecovery);
            }
            else
            {
                // Keep the row positions fixed while the panel is open, including across a stock update.
                if (_quickExamHere && !_session.BodyExamRunning)
                {
                    _quickExamHere=false;
                    // The exam can change indications and invalidate an extra-dose preview.
                    foreach (string drug in _quickList)
                        if (_quickDoses.TryGetValue(drug,out var old) && old.Extra!=QuickUsesExtra(drug))
                            SelectQuickLot(drug,0);
                    _quickConfirmExtra=null;
                }
                _examLinkOffered=false;
                int limit=suggestions && _quickStart==0 ? _suggestedCount : QuickPage.Count;
                for (int row = 0; row < QuickRows && row+_quickStart < limit && QuickCareOpen; row++)
                    DrawQuickMedicineRow(panel,QuickPage[row+_quickStart],panel.y+(Workflow ? 105+row*58 : 95+row*59),active);
                if (QuickCareOpen) DrawQuickPaging(panel,active);
            }
            if (QuickCareOpen && Workflow)
            {
                var line=new Rect(panel.x+11,panel.y+41,panel.width-24,25);
                string note=_quickExamHere ? Texts.T("Body exam in progress.")+"  "+(int)(_session.BodyExamProgress*100)+"%" :
                    !String.IsNullOrEmpty(_quickNotice) ? Texts.T(_quickNotice) : VisitCostLine();
                ReadableLabel(line,note,_monitorCaption,fit:true);
            }
            else if (QuickCareOpen && !String.IsNullOrEmpty(_quickNotice))
                ReadableLabel(new Rect(panel.x+11,panel.y+43,panel.width-24,16),Texts.T(_quickNotice),_monitorCaption);
        }

        private void DrawRecoveryChoice(Rect panel,bool active)
        {
            const float xInset = 14;
            bool stocked = _quickDoses.TryGetValue(_quickMedicine,out var dose);
            string summary = !_session.RecoveryLicensed ? "Grade III license required." :
                !stocked ? "No Synaprest in stock. Rest is still an option." :
                _session.RecoveryDosePending ? "Patient agreed. Choose a forearm and confirm the dose." :
                "Can you tell me what the shot will cost first?";
            ReadableLabel(new Rect(panel.x+xInset,308,panel.width-28,40),Texts.T(summary),_small);
            if (stocked && dose.Price >= 0 && _expense != null)
            {
                int expenses = ReceiptExpenses;
                int score = _session.ReviewedScore(100);
                var before = ClinicInvoice.ScoredPayment(100,score,_payer,_serviceBase,expenses,_budget);
                var after = ClinicInvoice.ScoredPayment(100,score,_payer,_serviceBase,expenses+dose.Price,_budget);
                int grant=0;
                if (RecoveryKey!=null && ModHelper.GetModDataInt(DoctorMod.ModId,RecoveryKey+".eligible-aid",0)>0)
                {
                    int limit=ModHelper.GetModDataInt(DoctorMod.ModId,RecoveryKey+".aid-ceiling",-1);
                    grant=ClinicInvoice.RecoveryGrant(dose.Price,before.Fee,_budget,expenses+dose.Price,limit<0 ? 80 : limit);
                }
                ReadableLabel(new Rect(panel.x+xInset,350,panel.width-28,30),
                    Format("Room {0} · Shot {1} · Est. extra paid {2}",
                        Math.Max(0,_budget-before.Fee-expenses),dose.Price,after.Paid+grant-before.Paid),_small);
                ReadableLabel(new Rect(panel.x+xInset,382,panel.width-28,31),
                    Format("Estimated total {0} → {1} incl. bonus",before.Paid,after.Paid+grant)+" · "+
                    Format("Fund {0} · Shop {1}",grant,Math.Max(0,dose.Price-grant-Math.Max(0,_budget-before.Fee-expenses))),_small,fit:true);
            }
            var (agree,rest) = QuickColumns(panel,426,44);
            bool ready = active && LiveCare && !_session.View.HandsBusy;
            if (_session.CanDiscussRecovery && Control(agree,Texts.T("Ask about Synaprest"),
                ready && stocked && _session.RecoveryLicensed) && _session.DiscussRecovery())
            {
                if (RecoveryKey!=null && ModHelper.GetModDataInt(DoctorMod.ModId,RecoveryKey+".eligible-aid",0)>0 &&
                    ModHelper.GetModDataInt(DoctorMod.ModId,RecoveryKey+".aid-ceiling",-1)<0)
                {
                    int fee=ClinicInvoice.ScoredPayment(100,100,_payer,_serviceBase,ReceiptExpenses,_budget).Fee;
                    ModHelper.SetModDataInt(DoctorMod.ModId,RecoveryKey+".aid-ceiling",
                        ClinicInvoice.RecoveryGrant(dose.Price,fee,_budget,dose.Price,80));
                }
                _wardHistoryReply = AppendWardNote(_wardHistoryReply,Texts.T(_session.View.ActionFeedback));
                ShowProcedureResult();
            }
            else if (Control(rest,Texts.T("Rest without a shot"),ready) && _session.RestWithoutDose())
            {
                _wardHistoryReply = AppendWardNote(_wardHistoryReply,Texts.T(_session.View.ActionFeedback));
                CloseQuickCare();
                ShowProcedureResult();
            }
        }

        private void DrawQuickPaging(Rect panel,bool active)
        {
            var (previous,next) = QuickColumns(panel,panel.yMax-37,30);
            int featured=_quickStockOnly ? 0 : _suggestedCount;
            if (QuickUtilityControl(previous,Texts.T("Previous medicines"),active && _quickStart > 0))
                _quickStart = _quickStart==featured ? 0 : Math.Max(featured,_quickStart-QuickRows);
            bool first=featured>0 && _quickStart==0;
            if (QuickUtilityControl(next,Texts.T("More medicines"),active && (first || _quickStart+QuickRows < QuickPage.Count)))
                _quickStart += first ? featured : QuickRows;
        }

        private static (Rect Left,Rect Right) QuickColumns(Rect panel,float y,float height)
        {
            const int gap = 8;
            float width = (panel.width-2*QuickPanelInset-gap)/2;
            float left = panel.x+QuickPanelInset;
            return (new Rect(left,y,width,height),new Rect(left+width+gap,y,width,height));
        }

        private bool QuickUtilityControl(Rect rect,string caption,bool enabled)
        {
            if (enabled) return Pressed(rect,caption,_quickUtilityButton);
            DrawUnavailable(rect,caption,captionStyle:_quickUtilityDisabled);
            return false;
        }

        private void DrawQuickPins(Rect panel)
        {
            if (Control(new Rect(panel.x+13,panel.y+44,355,39),Texts.T(QuickDressingName),true)) SetQuickPin(QuickDressing);
            for (int i = 0; i < QuickMedicineIds.Length && QuickCareOpen; i++)
            {
                string key = QuickMedicineIds[i];
                if (key == ClinicSession.EpinephrineKey && !(_shopContext ? DoctorRack.Tier >= 4 : _session.EpinephrineLicensed))
                    continue;
                if (Control(new Rect(panel.x+13,panel.y+87+i*36,355,33),Texts.T(QuickName(key)),true)) SetQuickPin(key);
            }
        }

        private void SetQuickPin(string pin)
        {
            if (_shopContext) ModHelper.SetModData(DoctorMod.ModId,QuickPinSetting,pin);
            else _practicePin = pin;
            CloseQuickCare();
        }

        private void DrawQuickAccess(Rect panel,float y,bool active)
        {
            var (left,right) = QuickColumns(panel,y,34);
            if (Control(left,PartName(BodyPart.LeftForearm),active && _quickAccess != BodyPart.LeftForearm,
                _session.ForearmAccessIssue(BodyPart.LeftForearm)))
            { if (Workflow) _selectedPart = BodyPart.LeftForearm; _quickAccess = BodyPart.LeftForearm; _quickConfirmExtra = null; _quickNotice = null; }
            if (Control(right,PartName(BodyPart.RightForearm),active && _quickAccess != BodyPart.RightForearm,
                _session.ForearmAccessIssue(BodyPart.RightForearm)))
            { if (Workflow) _selectedPart = BodyPart.RightForearm; _quickAccess = BodyPart.RightForearm; _quickConfirmExtra = null; _quickNotice = null; }
            Rect selected = _quickAccess == BodyPart.LeftForearm ? left : right;
            Fill(new Rect(selected.x+1,y+32,selected.width-2,2),EcgInk);
        }

        // The pack's name only says circulation. Its row names the pack's uses under the name
        // and keeps purity, chance and price together on the line below.
        private void DrawPulseLiftDetails(Rect area,QuickDose dose)
        {
            var uses = new GUIContent(PulseLiftUsesText);
            ReadableLabel(new Rect(area.x,area.y,area.width,17),uses.text,
                MeasureTextWidth(_monitorCaption,uses) <= area.width ? _monitorCaption : _monitorNote);
            var status = new GUIContent(Format("Purity {0}% · Chance {1}%",dose.Purity,dose.Chance));
            var price = new GUIContent(dose.Price >= 0 ? Format("{0} Cr",dose.Price) : "");
            const float gap = 8;
            float Width(GUIStyle style,GUIContent text) => text.text.Length == 0 ? 0 : (float)Math.Ceiling(MeasureTextWidth(style,text));
            var style = Width(_monitorCaption,status) + gap + Width(_monitorCaption,price) <= area.width ? _monitorCaption : _monitorNote;
            float priceWidth = Width(style,price);
            ReadableLabel(new Rect(area.x,area.y+17,area.width-(priceWidth > 0 ? priceWidth+gap : 0),17),status.text,style);
            if (priceWidth > 0) ReadableLabel(new Rect(area.xMax-priceWidth,area.y+17,priceWidth,17),price.text,style);
        }

        private void DrawQuickMedicineRow(Rect panel,string key,float y,bool active)
        {
            bool listed = _quickDoses.TryGetValue(key,out var dose);
            bool extra = QuickUsesExtra(key);
            var lots = QuickMedicineLots(key,extra);
            bool unchanged = CurrentQuickLot(key,dose,lots,out int selected,out int count) && dose.Extra == extra;
            var box = new Rect(panel.x+QuickPanelInset,y,panel.width-2*QuickPanelInset,57);
            Fill(box,Background);
            var confirm = new Rect(box.x+box.width-96,y+4,96,48);
            float detailX = box.x+4;
            float detailWidth = confirm.x-5-detailX;
            int icon = Array.IndexOf(PackIds,key);
            Sprite medicalIcon = icon >= 0 ? _criticalPacks[icon] : key == ClinicSession.PressorBridgeKey ? _compoundIcons[0] :
                key == ClinicSession.RhythmBufferKey ? _compoundIcons[1] : key == ClinicSession.EpinephrineKey ? _compoundIcons[2] : _trayIcon;
            int batches = lots?.Count ?? 0;
            bool showBatches = batches > 1 || batches == 1 && (!listed || !unchanged);
            string name = Texts.T(QuickName(key));
            string stock = Format("{0} ×{1}",name,count);
            var stockCaption = new GUIContent(stock);
            var batchBounds = new Rect(confirm.x-99,y+1,94,24);
            float nameWidth = showBatches ? batchBounds.x-detailX-4 : detailWidth;
            int inset = medicalIcon != null && medicalIcon.texture != null &&
                MeasureTextHeight(_monitorCaption,stockCaption,nameWidth-31) <= 23 ? 31 : 0;
            if (inset > 0) GUI.DrawTexture(new Rect(detailX-2,y+3,25,25),medicalIcon.texture,ScaleMode.ScaleToFit);
            var nameRect = new Rect(detailX+inset,y+1,nameWidth-inset,23);
            var nameStyle = _monitorCaption;
            if (MeasureTextHeight(nameStyle,stockCaption,nameRect.width) > nameRect.height)
            {
                nameStyle = new GUIStyle(nameStyle);
                while (nameStyle.fontSize > 11 && MeasureTextHeight(nameStyle,stockCaption,nameRect.width) > nameRect.height)
                    nameStyle.fontSize--;
            }
            ReadableLabel(nameRect,stock,nameStyle);

            if (_quickPanel==QuickPanel.Medicines && NativeMedicine.CareItem(key)==NativeMedicine.Synaprest &&
                _session.CanDiscussRecovery)
            {
                ReadableLabel(new Rect(detailX,y+25,detailWidth,30),Texts.T("Ask the patient and review costs."),_monitorCaption);
                if (QuickUtilityControl(confirm,Texts.T("Discuss"),active))
                    OpenQuickCare(QuickPanel.Dose,key);
                return;
            }
            if (listed && box.Contains(_pointer) && string.IsNullOrEmpty(_quickNotice) && dose.Price>0 && !extra)
            {
                string id=StockId(key);
                bool needed=_lowForBooking.Contains(id);
                if (needed || id==_fundItem)
                {
                    string alert=(needed ? Texts.T("Needed for a booking") : "")+
                        (needed && id==_fundItem ? " · " : "")+(id==_fundItem ? Texts.T("First effective pack · fund up to 45") : "");
                    if (Workflow) _hoverReason=alert;
                    else ReadableLabel(new Rect(panel.x+11,panel.y+43,panel.width-24,16),alert,_monitorCaption,fit:true);
                }
            }
            string issue = QuickDoseIssue(key,count > 0,extra);
            if (issue == null && (!listed || !unchanged)) issue = "Select a current batch before giving it.";
            if (issue != null)
            {
                // The confirmation sits on the title line when blocked so the complete reason can use both columns.
                confirm = new Rect(confirm.x,y+1,confirm.width,23);
                var reason = new Rect(detailX,y+25,box.xMax-detailX-4,32);
                bool grouped=Workflow && _quickPanel==QuickPanel.Medicines;
                bool exam=grouped && issue=="Use Body exam to check all sites.";
                if (exam && !_examLinkOffered)
                {
                    _examLinkOffered=true;
                    var examButton=new Rect(reason.x,reason.y,reason.width,29);
                    if (ProcedureControl(examButton,Texts.T("Examine before dosing"),active,_session.BodyExamIssue,
                        tone:ControlTone.Assessment) && _session.TryStartBodyExam())
                    {
                        _quickExamHere=true;
                        _quickNotice=_quickConfirmExtra=null;
                        _bodyExamReportStart=0;
                        _showEarlierBodyExam=false;
                        RefreshText();
                    }
                }
                else
                {
                    string caption = Texts.T(exam ? "Exam needed" : issue);
                    var style = MeasureTextHeight(_monitorCaption,new GUIContent(caption),reason.width-2)+3 <= reason.height ?
                        _monitorCaption : _monitorNote;
                    ReadableLabel(reason,caption,style);
                }
            }
            else if (key == "pulselift" && !extra) DrawPulseLiftDetails(new Rect(detailX,y+25,detailWidth,34),dose);
            else
            {
                string status = Format("Purity {0}% · Chance {1}%",dose.Purity,dose.Chance);
                if (NativeMedicine.CareItem(key) is NativeMedicine.Salve or NativeMedicine.Alcohol or NativeMedicine.FishRoe)
                    status = PartName(_selectedPart);
                ReadableLabel(new Rect(detailX,y+25,detailWidth,17),status,_monitorCaption);
                if (dose.Price >= 0 || extra)
                    ReadableLabel(new Rect(detailX,y+42,detailWidth,17),extra ?
                        Texts.T(ClinicSession.ExtraMedicineNotice) : Format("{0} Cr",dose.Price),_monitorCaption);
            }
            if (showBatches)
            {
                string change = listed && unchanged ? Format("Batch {0}/{1}",selected+1,batches) : Texts.T("Select batch");
                if (QuickUtilityControl(batchBounds,change,active))
                {
                    _quickConfirmExtra = null;
                    _quickNotice = null;
                    SelectQuickLot(key,listed && unchanged ? (selected+1)%batches : Math.Max(0,selected));
                }
            }
            if (ProcedureControl(confirm,Format("Give {0}",name),active,issue,
                visibleCaption:Texts.T(extra && _quickConfirmExtra != key ? "Review dose" :
                    extra ? ClinicSession.ExtraMedicineConfirm : "Confirm")))
                ConfirmQuickDose(key,dose);
        }
    }
}
