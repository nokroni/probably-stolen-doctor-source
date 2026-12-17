using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private ClinicSession _injectionPatient;
        private BodyPart _injectionSite;
        private float _injectionStarted;
        private const float InjectionDuration = .5f;
        private ClinicSession _skinPrepPatient;
        private BodyPart _skinPrepSite;
        private float _skinPrepStarted;
        private const float SkinPrepDuration = .59f;

        private bool FindTreatmentSite(BodyPart site,out Vector2 point)
        {
            if (InteractiveWard) return TryProjectPatientSite(site,out point);
            point = AnatomyMap.Center(ChartRect,site,_session.VisibleLimbLoss);
            return true;
        }

        private void DrawCommittedSkinPrep()
        {
            if (_skinPrepPatient == null || Event.current.type != EventType.Repaint) return;
            float age=Time.unscaledTime-_skinPrepStarted;
            if (_skinPrepPatient!=_session || age<0 || age>=SkinPrepDuration)
            {
                _skinPrepPatient=null;
                return;
            }
            if (!FindTreatmentSite(_skinPrepSite,out var site)) return;
            float across=age<.24f ? Mathf.Clamp01(age/.24f) : 1-Mathf.Clamp01((age-.24f)/.22f);
            float lift=Mathf.Clamp01((age-.46f)/.13f);
            float x=(float)Math.Round(site.x-8+16*across), y=(float)Math.Round(site.y+2-4*across-8*lift);
            Color outline=new Color(.16f,.20f,.18f,1), cloth=new Color(.84f,.86f,.76f,1),
                  weave=new Color(.99f,.98f,.85f,1), glove=new Color(.42f,.64f,.60f,1);
            // The damp mark follows the first pass. On the return the folded pad lifts at the edge of the site.
            float wet=age<.24f ? across : 1;
            Fill(new Rect(site.x-8,site.y+2,16*wet,2),new Color(.55f,.79f,.75f,.45f*(1-lift)));
            Fill(new Rect(x-7,y-5,14,8),outline);
            Fill(new Rect(x-6,y-5,12,6),cloth);
            Fill(new Rect(x-4,y-3,6,1),weave);
            Fill(new Rect(x+2,y-2,3,1),weave);
            Fill(new Rect(x-1,y-10,13,6),outline);
            Fill(new Rect(x,y-9,11,4),glove);
            Fill(new Rect(x+7,y-12,7,6),outline);
            Fill(new Rect(x+8,y-11,6,4),glove);
        }

        private void DrawCommittedInjection()
        {
            if (_injectionPatient == null || Event.current.type != EventType.Repaint) return;
            float age = Time.unscaledTime - _injectionStarted;
            if (_injectionPatient != _session || age < 0 || age >= InjectionDuration)
            {
                _injectionPatient = null;
                return;
            }
            if (!FindTreatmentSite(_injectionSite,out var tip)) return;

            Rect area = InteractiveWard ? PatientViewport : ChartRect;
            float side = tip.x < area.x + area.width * .5f ? -1 : 1;
            float stroke = Mathf.Clamp01(age / .18f);
            float lift = Mathf.Clamp01((age - .25f) / (InjectionDuration - .25f));
            tip.x += side * 16 * lift;
            tip.y -= 5 * lift;
            float piston = (float)Math.Round(12 * (1 - stroke));
            var outline = new Color(.13f,.17f,.18f,1);
            var steel = new Color(.72f,.78f,.76f,1);
            var barrel = new Color(.84f,.88f,.8f,1);
            var fluid = new Color(.27f,.57f,.59f,1);
            void Strip(float from,float y,float width,float height,Color ink)
            {
                float x = side > 0 ? tip.x+from : tip.x-from-width;
                Fill(new Rect(x,tip.y+y,width,height),ink);
            }
            if (!CpImage(6,new Rect(side>0 ? tip.x : tip.x-33,tip.y-8,33,16),flip:side<0))
            {
                Strip(0,0,10,2,outline);
                Strip(12,-5,20,11,outline);
                Strip(13,-4,18,9,barrel);
            }
            if (piston > 0) Strip(14,-2,piston,5,fluid);
            Strip(14+piston,-3,3,7,outline);
            Strip(17+piston,-1,15,3,steel);
            Strip(30,-7,3,15,outline);
            Strip(32+piston,-5,3,11,outline);
            Strip(32+piston,-4,2,9,steel);
            for (int i = 0; i < 3; i++) Strip(16+5*i,-4,1,2,outline);
        }

        private Func<string,bool> _checkStock;
        private Func<string,int> _previewPurity;
        private Func<string,int> _failedDoseChance;
        private Func<string,DoseResult> _administer;
        private Func<string,IReadOnlyList<(GameItem Pack,int Purity,int Price)>> _medicineLots;
        private Func<string,GameItem,BodyPart,DoseResult> _administerLot;
        private Func<string,IReadOnlyList<(GameItem Pack,int Purity,int Price)>> _extraMedicineLots;
        private Func<string,GameItem,DoseResult> _administerExtra;
        private Func<string> _receiptStanding;
        private int _budget;
        private Func<int> _expense;
        private Func<string,int> _quote;
        private string _payer;
        private int _serviceBase;
        private string _bandageEncounter;
        private ClinicSession _bandagePatient;
        private GameItem _bandageLot;
        private bool UsesBandageStock => _session != null && _session == _bandagePatient && HasDayOneVisit;

        internal void BindBandageStock(string encounter)
        {
            _bandagePatient = _session;
            _bandageEncounter = encounter;
            _bandageLot = null;
            _session.BindBandageLayers(part => DoctorSupplies.SavedLayers(encounter,part),
                (part,kind,next,required) => UsesBandageStock && DoctorSupplies.LayBandage(encounter,part,kind,next,required,_bandageLot),
                (part,kind) => UsesBandageStock && DoctorSupplies.SecureBandage(encounter,part,kind,_session.LayerRequirement(part,kind)),
                part => DoctorSupplies.SuppliedWrapSecured(encounter,part),
                (part,kind) => DoctorSupplies.RollRemainder(encounter,part,kind),
                part => { if (UsesBandageStock) DoctorSupplies.RemoveBandage(encounter,part); });
        }
        internal int EquipmentCharge => _session?.EquipmentCharge ?? 0;
        private int ReceiptExpenses => (_expense?.Invoke() ?? 0) + EquipmentCharge;

        internal void BindEquipmentCharges(string visitKey)
        {
            string key = visitKey + ".equipment-v1";
            _session.BindEquipmentCharges(ModHelper.GetModData(DoctorMod.ModId,key,""),
                saved => ModHelper.SetModData(DoctorMod.ModId,key,saved));
        }

        internal void FileObservations(string key)
        {
            if (_session==null) return;
            ClinicCareArchive.Write(key,_session.CareJournal);
            foreach (var record in _session.CareJournal.Records)
                if (record.Kind == CareRecordKind.TissueCustody && record.Value == (int)SegmentCustody.WithCrew)
                {
                    ModHelper.SetModDataBool(DoctorMod.ModId,key+".limb-cassette-with-crew",true);
                    break;
                }
            var v=_session.View;
            if (_session.WardMovedAt >= 0)
                ModHelper.SetModDataInt(DoctorMod.ModId,key+".ward-cot-at",(int)_session.WardMovedAt);
            if (v.SuccessfulCuffReadings>0 && !double.IsNaN(v.Systolic.Value) && !double.IsNaN(v.Diastolic.Value))
            {
                ModHelper.SetModDataInt(DoctorMod.ModId,key+".pressure-at",(int)v.Systolic.LastUpdated);
                ModHelper.SetModDataInt(DoctorMod.ModId,key+".systolic",(int)v.Systolic.Value);
                ModHelper.SetModDataInt(DoctorMod.ModId,key+".diastolic",(int)v.Diastolic.Value);
            }
            if (_session.PrintSamples!=null) {
                ModHelper.SetModData(DoctorMod.ModId,key+".strip",_session.PrintFinding);
                ModHelper.SetModDataInt(DoctorMod.ModId,key+".strip-at",(int)_session.PrintedAt);
                ClinicCareArchive.WriteLegacyPaper(key,ClinicSession.EncodeStrip(_session.PrintSamples));
            }
            else if (_stripTime>=0)
            {
                var strips = _session.CareJournal.Strips;
                for (int i=strips.Count-1; i>=0; i--)
                {
                    var strip = strips[i];
                    if (strip.Kind != CareStripKind.Monitor) continue;
                    ModHelper.SetModDataInt(DoctorMod.ModId,key+".strip-at",(int)strip.Time);
                    ClinicCareArchive.WriteLegacyPaper(key,strip.Paper);
                    break;
                }
            }
        }
        private Func<string> _billItems;
        internal string RecoveryKey { get; set; }
        internal string RecoveryEncounter { get; set; }
        internal int RecoveryDate { get; set; }
        internal bool ReturnAgreed { get; set; }
        internal int RecentWork
        {
            get
            {
                int result=0;
                foreach (var entry in _session.CareJournal.Records)
                {
                    if (entry.Kind is CareRecordKind.PoweredCompressions or CareRecordKind.ManualCompressions) return 3;
                    if (entry.Kind==CareRecordKind.Dressing) result=1;
                    else if (entry.Kind==CareRecordKind.MedicineDose && !entry.HandedOverWithoutDose && result==0) result=2;
                }
                return result;
            }
        }
        private int AidPaid(int fee,int supplies) => RecoveryEncounter!=null && _payer=="Clinic patient" ?
            ClinicInvoice.PostedGrant(RecoveryKey,RecoveryEncounter,fee,_budget,supplies) : 0;
        public void ConfigureInvoice(int budget,Func<int> expense,Func<string,int> quote=null,string payer=null,Func<string> items=null)
            => ConfigureInvoice(budget,expense,quote,payer,items,0);

        internal void ConfigureInvoice(int budget,Func<int> expense,Func<string,int> quote,string payer,Func<string> items,int serviceBase)
        { _budget=budget; _expense=expense; _quote=quote; _payer=payer; _billItems=items; _serviceBase=serviceBase; }
        private string StockQuote(string key)
        {
            return StockQuote(key == null ? -1 : _quote?.Invoke(key) ?? -1);
        }
        private string StockQuote(int price) => price < 0 ? "" :
            Format("This item {0}  ·  Supplies {1}  ·  Budget {2}",price,(_expense?.Invoke() ?? 0)+price,_budget);
        private bool _trayOpen, _directDose;
        private string _traySelection;
        private GameItem _selectedMedicineLot;
        private static readonly string[] PackIds = { "broadguard","glucorescue","clearflow","pulselift" };
        private static readonly string[] PackNames = { "BroadGuard","GlucoRescue","ClearFlow","PulseLift" };
        // PulseLift's name says circulation only. The trays also name its other uses. Where infection
        // care offers the pack as a short bridge for low pressure, they name that use instead.
        internal const string PulseLiftUses = "Slow pulse, allergy, airway spasm";
        internal const string PulseLiftBridgeUse = "Low pressure during infection care";
        private string PulseLiftUsesText => Texts.T(_session.ShowCirculationPackAdjunct ? PulseLiftBridgeUse : PulseLiftUses);
        private string PulseLiftUsesNote => Texts.T("PulseLift") + " · " + PulseLiftUsesText;

        public void ConfigureMedicalSupplies(Func<string,bool> available,Func<string,int> previewPurity,Func<string,DoseResult> administer,
            Func<string,int> failedDoseChance = null)
        {
            _checkStock = available;
            _previewPurity = previewPurity;
            _administer = administer;
            _failedDoseChance = failedDoseChance;
            _extraMedicineLots = null;
            _administerExtra = null;
        }
        internal void ConfigureMedicineLots(Func<string,IReadOnlyList<(GameItem Pack,int Purity,int Price)>> lots,
            Func<string,GameItem,DoseResult> administer) =>
            ConfigureMedicineLots(lots,(key,pack,_) => administer?.Invoke(key,pack) ?? DoseResult.Unavailable);

        internal void ConfigureMedicineLots(Func<string,IReadOnlyList<(GameItem Pack,int Purity,int Price)>> lots,
            Func<string,GameItem,BodyPart,DoseResult> administer)
        {
            _medicineLots = lots;
            _administerLot = administer;
            _selectedMedicineLot = null;
        }

        internal void ConfigureExtraMedicines(Func<string,IReadOnlyList<(GameItem Pack,int Purity,int Price)>> lots,
            Func<string,GameItem,DoseResult> administer)
        {
            _extraMedicineLots = lots;
            _administerExtra = administer;
        }

        private IReadOnlyList<(GameItem Pack,int Purity,int Price)> ExtraMedicineLots(string key) =>
            _shopContext && !HasCriticalDrill && key != null ? _extraMedicineLots?.Invoke(key) : null;

        private DoseResult AdministerExtra(string key,GameItem pack) =>
            !_shopContext || HasCriticalDrill ? DoseResult.Responded :
            _administerExtra?.Invoke(key,pack) ?? DoseResult.Unavailable;
        public void RestoreMedicalDoses(Func<string,DoseResult> saved) => RestoreMedicalDoses(saved,0);

        internal void RestoreMedicalDoses(Func<string,DoseResult> saved,int epinephrineAttempts,BodyPart salveSite = BodyPart.None)
        {
            _session.RestoreCoronaryDose(saved);
            _session.RestoreMedicalDoses(saved);
            _session.RestoreEpinephrine(saved,epinephrineAttempts);
            _session.RestoreNativeMedicine(saved,salveSite);
            _session.RestoreGraftCare(saved);
            _session.RestoreBandageCare(saved);
            _session.RestorePrescription(saved);
            RefreshText();
        }

        private bool DrawDischargePrescription(bool active)
        {
            if (!HasDayOneVisit || !_session.DischargeInShop) return false;
            string issued = _session.IssuedPrescription;
            string key = issued ?? _session.DischargePrescription;
            if (key == null || issued == null && !_session.CanPrescribe) return false;
            string name = Texts.T(key == ClinicSession.TakeHomePhagimycin ? "Phagimycin Pill" : "PainEase");
            // At the ward, the discharge instructions and an optional prescription share one footer plate.
            if (InteractiveWard && (!_session.View.CanHandover || !WardDeviceLayerExposed)) return true;
            var row = InteractiveWard ? WardFinishReason : new Rect(817,367,441,39);
            if (issued != null)
            {
                string packed = Format("Take-home · {0}",name);
                if (InteractiveWard) DrawStatusPlate(row,packed);
                else ReadableLabel(row,packed,_small);
                return true;
            }
            int price = _quote?.Invoke(key) ?? -1;
            if (price < 0)
            {
                DrawUnavailable(row,Format("{0} · Out of stock",name),tone:ControlTone.Treatment);
                return true;
            }
            if (ProcedureControl(row,Format("Prescribe {0} · {1} Cr",name,price),active && GUI.enabled) &&
                _session.TryPrescribe(key,drug => Administer(drug))) ShowProcedureResult();
            if (row.Contains(_pointer)) _hoverReason = StockQuote(price);
            return true;
        }
        public void ConfigureReceiptStanding(Func<string> label) { _receiptStanding = label; }
        private bool HasStock(string key) { return !_shopContext || _checkStock != null && _checkStock(key); }
        private int PreviewPurity(string key) { return !_shopContext ? 100 : _previewPurity != null ? _previewPurity(key) : -1; }
        private int PreviewDoseChance(string key,int purity) => MedicinePotency.NextChance(purity,
            _shopContext && !HasCriticalDrill ? _failedDoseChance?.Invoke(key) ?? 0 : 0);
        private DoseResult Administer(string key,GameItem pack = null,BodyPart site = BodyPart.None)
        {
            if (!_shopContext) return DoseResult.Responded;
            if (pack != null) return _administerLot?.Invoke(key,pack,site) ?? DoseResult.Unavailable;
            return _administer?.Invoke(key) ?? DoseResult.Unavailable;
        }
        private bool SpendGraft(BodyPart part) { return Administer(ClinicSession.GraftKey(part)) == DoseResult.Responded; }
        private int GraftPrice(BodyPart part) => _shopContext && _session.CanTreatPart(part,PartTreatment.Graft)
            ? _quote?.Invoke(ClinicSession.GraftKey(part)) ?? -1 : -1;
        private BodyPart _dressingSite;
        private PartTreatment _dressingTreatment;

        private void DrawDressingChoices(Rect row,string caption,PartTreatment treatment,bool active)
        {
            int price = GraftPrice(_selectedPart);
            bool practiceGraft = GraftPractice && _session.CanTreatPart(_selectedPart,PartTreatment.Graft);
            if (price >= 0 || practiceGraft)
            {
                float split = row.width * .52f;
                var graft = new Rect(row.x+split+3,row.y,row.width-split-3,row.height);
                row.width = split-3;
                LocalTreatment(graft,Texts.T("Fish skin")+(practiceGraft ? "" : " · "+price),PartTreatment.Graft,active);
                if (!practiceGraft && active && graft.Contains(_pointer)) _hoverReason = StockQuote(ClinicSession.GraftKey(_selectedPart));
            }
            if (GraftPractice)
            {
                if (ProcedureControl(row,caption,active,_session.DressingIssue(_selectedPart,treatment,DressingKind.Basic)))
                    StartDressing(_selectedPart,treatment,DressingKind.Basic);
                return;
            }
            if (!HasDayOneVisit || _quote == null)
            {
                LocalTreatment(row,caption,treatment,active);
                return;
            }
            if (ProcedureControl(row,caption,active,_session.PartTreatmentIssue(_selectedPart,treatment)))
            {
                _dressingSite = _selectedPart;
                _dressingTreatment = treatment;
                _accessoryFace = AccessoryFace.Dressing;
            }
        }

        private int DressingPrice(BodyPart part,DressingKind kind)
        {
            if (!UsesBandageStock) return _quote?.Invoke(ClinicSession.DressingKey(part,kind)) ?? -1;
            var lots = MedicineLots(ClinicSession.DressingKey(part,kind));
            return lots.Count > 0 ? lots[0].Price : -1;
        }

        private void DrawDressingFace(bool active)
        {
            int basicPrice = DressingPrice(_dressingSite,DressingKind.Basic);
            bool heavy = _session.HeavyBleeding(_dressingSite);
            DrawDressingOption(338,active,DressingKind.Basic,basicPrice,
                heavy ? "Heavy bleeding needs more gauze." : "Covers cuts and burns.");
            if (_accessoryFace != AccessoryFace.Dressing) return;
            DrawDressingOption(406,active,DressingKind.Hemostatic,DressingPrice(_dressingSite,DressingKind.Hemostatic),
                "Uses less gauze if chosen from the start.");
            if (_accessoryFace != AccessoryFace.Dressing) return;
            DrawDressingOption(474,active,DressingKind.Topical,DressingPrice(_dressingSite,DressingKind.Topical),
                heavy ? "Recheck at the usual time." : "Recheck shallow cuts sooner.");
            if (_accessoryFace != AccessoryFace.Dressing) return;
            if (basicPrice < 0 && !_session.NeedsNativeDressing && !_session.LimbDressingStockRequired)
            {
                string issue = _session.DressingIssue(_dressingSite,_dressingTreatment,DressingKind.Included);
                if (ProcedureControl(WardAccessoryField(new Rect(443,545,331,34)),Texts.T("Supplied dressing"),active && issue == null))
                    StartDressing(_dressingSite,_dressingTreatment,DressingKind.Included);
            }
        }

        private void DrawDressingOption(float y,bool active,DressingKind kind,int price,string use)
        {
            var row = WardAccessoryField(new Rect(443,y,331,46));
            string name = Texts.T(DressingName(kind));
            string issue = _session.DressingIssue(_dressingSite,_dressingTreatment,kind);
            string caption = price < 0 ? Format("{0} · Out of stock",name) : Format("{0} · {1} Cr",name,price);
            if (ProcedureControl(row,caption,active && price >= 0 && issue == null))
                StartDressing(_dressingSite,_dressingTreatment,kind);
            ProcedureWindow.DrawBandageSwatch(row,kind);
            ReadableLabel(WardAccessoryField(new Rect(445,y+46,327,22)),Texts.T(issue ?? use),_monitorCaption);
            if (active && row.Contains(_pointer))
                _hoverReason = issue ?? (price < 0 ? "Out of stock" : StockQuote(price));
        }

        private void StartDressing(BodyPart site,PartTreatment treatment,DressingKind kind,
            Func<BodyPart,DressingKind,bool> spend = null, GameItem lot = null)
        {
            if (UsesBandageStock && kind != DressingKind.Included && lot == null)
            {
                var offered = MedicineLots(ClinicSession.DressingKey(site,kind));
                if (offered.Count == 0) return;
                lot = offered[0].Pack;
            }
            if (!_session.TryTreatPart(site,treatment,kind,spend ?? SpendDressing)) return;
            _bandageLot = lot;
            CloseAccessoryFace();
            _feedbackUntil = 0;
            RefreshText();
        }

        internal static string DressingName(DressingKind kind) => kind == DressingKind.Basic ? "Basic Bandage" :
            kind == DressingKind.Hemostatic ? "Hemostatic Bandage" :
            kind == DressingKind.Topical ? "Topical Medication Bandage" : "Supplied dressing";

        private bool SpendDressing(BodyPart part,DressingKind kind) =>
            Administer(ClinicSession.DressingKey(part,kind)) == DoseResult.Responded;
        private static string MedicalPracticeName(MedicalCase kind)
        {
            switch (kind)
            {
                case MedicalCase.Coronary: return "Lift platform";
                case MedicalCase.Stroke: return "Dropped keys";
                case MedicalCase.LowGlucose: return "Roll call";
                case MedicalCase.SickScavenger: return "A second opinion";
                case MedicalCase.ChestWall: return "Freight lift";
                case MedicalCase.AbdominalPain: return ClinicSession.AbdominalPracticeTitle;
                case MedicalCase.Headache: return ClinicSession.HeadachePracticeTitle;
                case MedicalCase.ChestDiscomfort: return ClinicSession.ChestComplaintPracticeTitle;
                default: return "Steam-pipe burn";
            }
        }
        private void DrawMedicalSiteActions(Rect first,Rect second,Rect third,bool enabled)
        {
            BodyPart site = _selectedPart;
            if (_session.IsComplaintVisit && site == _session.ComplaintSite)
            {
                DrawComplaintActions(first,second,third,enabled && !_session.View.HandsBusy);
                return;
            }
            if (site==BodyPart.Head)
                BodyAction(first,_airway,enabled && !_session.View.AirwaySupported,ClinicalAction.SupportAirway);
            if (site==BodyPart.Chest && _session.RestOffered &&
                ProcedureControl(third,Texts.T(_session.ChestWallVisit ? "Rest and reassess" : "Offer water and rest"),
                    enabled && !_session.View.HandsBusy))
            { _session.OfferWarmRest(); ShowProcedureResult(); }
            if (site==BodyPart.Chest)
            {
                DrawChestCompressions(first,enabled);
                if (!_session.RestOffered) DrawChestMonitorActions(second,third,enabled);
                else BodyAction(second,_attachEcg,enabled && !_session.View.EcgConnected,ClinicalAction.AttachEcg);
            }
            if (site==BodyPart.LeftHand || site==BodyPart.RightHand)
            {
                BodyAction(first,_assess,enabled,ClinicalAction.AssessPulse);
                if (!_session.ScavengerVisit && Control(second,Texts.T("Check glucose"),enabled,
                    HasStock("glucose") ? null : "Fit the glucose sampler.",tone:ControlTone.Assessment))
                { _session.TryMeasureGlucose(site,HasStock); ShowProcedureResult(); }
                BodyAction(third,_attachOx,enabled && !_session.View.OximeterConnected,ClinicalAction.AttachOximeter);
            }
            if (site==BodyPart.LeftUpperArm || site==BodyPart.RightUpperArm)
                DrawCuffOpener(third,enabled);
            if (ForearmLineVisible) WorkTest(first,CriticalAction.Arterial,enabled);
            if (!_session.ScavengerVisit && !_session.IsCoronaryReferral && (site==BodyPart.LeftForearm || site==BodyPart.RightForearm) &&
                Control(second,Texts.T("Syringe tray"),enabled && !_session.View.HandsBusy,
                    HasStock("tray") ? null : "Fit the syringe tray.",tone:ControlTone.Treatment))
                OpenMedicineTray();
            if ((site==BodyPart.RightForearm || site==BodyPart.LeftForearm) &&
                (_session.BurnMedicinePending || _session.KidneyAntimicrobialOffered))
                DrawBroadGuard(third,enabled && !_session.View.HandsBusy,HasStock("tray") ? null : "Fit the syringe tray.");
            if ((site==BodyPart.RightForearm || site==BodyPart.LeftForearm) && _session.NonElevationAcsVisit &&
                !_session.CardiacMarkerRecorded && !_session.CardiacMarkerSamplePending)
                DrawGuidedInstrument(third,CriticalAction.SampleChemistry,enabled && !_session.View.HandsBusy);
            if ((site==BodyPart.RightForearm || site==BodyPart.LeftForearm) && _session.PulmonaryTransferVisit)
            {
                bool stocked=CriticalStock("heparin") && CriticalEquipmentIssue(CriticalAction.GiveHeparin)==null;
                if (_session.PulmonaryStockReferralOffered && !stocked)
                {
                    if (ProcedureControl(third,Texts.T("Refer without heparin"),enabled && !_session.View.HandsBusy) &&
                        _session.ReferPulmonaryStockShortage(stocked)) ShowProcedureResult();
                }
                else DrawCoronaryHeparin(third,enabled && !_session.View.HandsBusy);
            }
        }
        private void DrawStrokeSiteCare(bool active)
        {
            if (!_session.ShowStrokeWorkup) return;
            var row = WardSiteField(new Rect(425,411,368,42));
            if (_selectedPart == BodyPart.Head)
            {
                var note = _session.StrokeReviewNote;
                if (note.Length > 0) ReadableLabel(row,Texts.T(note),_small);
                else if (Control(row,Texts.T("Medbay scan review"),active,_session.StrokeReviewIssue,
                    tone:ControlTone.Handover) &&
                    _session.RequestStrokeReview())
                    ShowProcedureResult();
                return;
            }
            if (!_session.ShowStrokeBloodAccess || _selectedPart != BodyPart.LeftForearm && _selectedPart != BodyPart.RightForearm)
                return;
            if (WardBloodConsole)
            {
                ReadableLabel(row,Texts.T(WardBloodGuide),_small);
                return;
            }

            const CriticalAction treatment = CriticalAction.Biogel;
            string rule = _session.StrokeBloodIssue();
            string issue = rule ?? CriticalEquipmentIssue(treatment) ?? _session.CriticalActionIssue(treatment,_selectedPart);
            if (issue == null && !CriticalStock("blueblood")) issue = "A sealed Blue Blood bag is needed.";
            if (ProcedureControl(row,Texts.T("Blue Blood"),active && issue == null))
            {
                _criticalOpen = true;
                _criticalPage = 2;
                SelectCriticalTreatment(treatment);
                _deviceNotice = "";
            }
            if (issue != null) ReadableLabel(WardSiteField(new Rect(427,455,362,39)),Texts.T(issue),_monitorCaption);
        }

        private void DrawStrokeCareShortcut(bool active)
        {
            if (!_session.ShowStrokeBloodAccess) return;
            var row = CareNavigationBounds;
            if (_session.StrokeSupportRecorded)
            {
                if (_selectedPart == BodyPart.Head)
                    ReadableLabel(new Rect(row.x,row.y,row.width,45),Texts.T(ClinicSession.StrokeSupportNote),_small);
                return;
            }
            if (_selectedPart != BodyPart.LeftForearm && _selectedPart != BodyPart.RightForearm &&
                Control(row,Texts.T("Go to forearm for Blue Blood"),active))
            {
                CloseAccessoryFace();
                _selectedPart = BodyPart.LeftForearm;
            }
        }

        private void ReadTransferScan()
        {
            if (_session.ReadPulmonaryTransferScan()) ShowProcedureResult();
        }

        private void DrawComplaintActions(Rect first, Rect second, Rect third, bool active)
        {
            if (_session.ChestComplaintVisit) DrawChestMonitorActions(second,third,active);
            if (_session.ChestResuscitationNeeded)
            {
                DrawChestCompressions(first,active);
                return;
            }
            if (_session.CardiovascularVisit)
            {
                if (_session.AorticSurgeryVisit && !_session.CardiovascularDiagnosisEstablished)
                {
                    if (ProcedureControl(first,Texts.T(ClinicSession.CardiacCtAction),active,_session.CardiacInvestigationIssue) &&
                        _session.ReadAorticCt()) ShowProcedureResult();
                }
                else if (_session.PumpFailureVisit && !_session.CardiovascularDiagnosisEstablished)
                    DrawGuidedInstrument(first,CriticalAction.Scan,active);
                else if (_session.StableAfVisit && _session.CardiovascularReassessed && !_session.CardiovascularFollowupArranged)
                {
                    if (ProcedureControl(first,Texts.T(ClinicSession.AfFollowupAction),active) && _session.ArrangeAfFollowup())
                        ShowProcedureResult();
                }
                else if (_session.CardiovascularDiagnosisEstablished && _session.CardiacTreatmentCaption is string caption &&
                    !_session.CardiovascularRhythmTreated &&
                    ProcedureControl(first,Texts.T(caption),active,_session.CardiacTreatmentIssue) && _session.TryCardiacRhythmCare())
                    ShowProcedureResult();
                return;
            }
            if (_session.PulmonaryTransferVisit)
            {
                if (!_session.PulmonaryScanRead)
                {
                    if (_session.CanReadPulmonaryScan && ProcedureControl(first,Texts.T("Read transfer scan"),active && !_session.View.HandsBusy))
                        ReadTransferScan();
                }
                else if (!_session.PulmonaryBleedingChecked)
                {
                    if (ProcedureControl(first,Texts.T("Review bleeding history"),active,_session.View.HandsBusy ?
                        "Finish the current task first." : null) && _session.CheckPulmonaryBleedingHistory())
                        ShowProcedureResult();
                }
                else if (_session.PulmonaryCatheterTeamNeeded && !_session.PulmonaryTeamRequested)
                {
                    string issue=_session.WorkingDiagnosis==ClinicSession.ConfirmedEmbolismDiagnosis ? null : "Review the transfer CT and record the working diagnosis.";
                    if (ProcedureControl(first,Texts.T("Call the PE catheter team"),active,issue) && _session.RequestPulmonaryCatheterTeam())
                        ShowProcedureResult();
                }
                return;
            }
            if (_session.ComplaintRestOffered &&
                ProcedureControl(first,Texts.T(_selectedPart == BodyPart.Abdomen ? "Offer water and rest" :
                    _session.ChestComplaintVisit ? "Rest upright" : "Quiet rest"),active) &&
                _session.OfferComplaintRest()) ShowProcedureResult();
        }
        private void DrawBroadGuard(Rect rect,bool active,string issue)
        {
            if (issue==null && !(HasCriticalDrill || HasStock("broadguard"))) issue="A sealed pack and a syringe are needed.";
            if (ProcedureControl(rect,Texts.T("BroadGuard"),active,issue))
                OpenMedicineTray("broadguard");
            LoadCriticalIcons();
            var icon = _criticalPacks[0] ?? _trayIcon;
            if (issue==null && icon != null && icon.texture != null)
                GUI.DrawTexture(new Rect(rect.x+8,rect.y+(rect.height-24)*.5f,24,24),icon.texture,ScaleMode.ScaleToFit);
        }
        private string DrawPulseLift(Rect rect,bool active)
        {
            const string key = "pulselift";
            const CriticalAction action = CriticalAction.GiveSupport;
            string issue = _session.IsCriticalReferral ? CriticalEquipmentIssue(action) ??
                _session.CriticalActionIssue(action,_selectedPart) : _session.MedicalPackIssue(key);
            if (issue == null && !CriticalStock(key)) issue = "A sealed pack and a syringe are needed.";
            if (ProcedureControl(rect,Texts.T("PulseLift"),active,issue)) OpenMedicineTray(key);
            return issue;
        }

        private void DrawCirculationMedicine(bool active)
        {
            if (_selectedPart != BodyPart.LeftForearm && _selectedPart != BodyPart.RightForearm) return;
            var rect = WardSiteField(new Rect(425,454,368,40));
            if (DrawEpinephrineShortcut(rect,active)) return;
            if (_session.ShowCirculationPackAdjunct)
            {
                DrawPulseLift(rect,active);
                return;
            }
            if (!_session.ShowKidneyClearFlow) return;
            const string key = "clearflow";
            string issue = _session.MedicalPackIssue(key);
            if (issue == null && !HasStock(key)) issue = "A sealed pack and a syringe are needed.";
            if (ProcedureControl(rect,Texts.T("ClearFlow"),active,issue)) OpenMedicineTray(key);
        }
        private void DrawGlucoseReadout()
        {
            if (Double.IsNaN(_session.MeasuredGlucose)) return;
            Rect box = WardUpright ? new Rect(731,544,160,44) :
                RoomBedside ? new Rect(26,366,213,43) : new Rect(909,639,345,56);
            if (!DrawWardPlate(box)) Frame(box);
            ReadableLabel(new Rect(box.x+8,box.y+3,box.width-14,box.height-6),Format("Glucose · {0:0.0} mmol/L",_session.MeasuredGlucose),_label);
        }
        private void OpenMedicineTray(string drug = null)
        {
            _trayOpen = true;
            _directDose = drug != null;
            _traySelection = drug;
            _selectedMedicineLot = null;
        }
        private IReadOnlyList<(GameItem Pack,int Purity,int Price)> MedicineLots(string key)
        {
            if (!_shopContext || HasCriticalDrill || key == null) return null;
            var kind = ClinicSession.DressingKindFor(key);
            if (UsesBandageStock && kind != DressingKind.Included)
            {
                var site = (BodyPart)int.Parse(key.Substring(key.LastIndexOf('.')+1));
                return DoctorSupplies.BandageLots(_bandageEncounter,site,kind,_session.LayerRequirement(site,kind));
            }
            return _medicineLots?.Invoke(key);
        }

        private bool MissingMedicineLot(IReadOnlyList<(GameItem Pack,int Purity,int Price)> lots)
        {
            if (_selectedMedicineLot == null || lots == null) return false;
            foreach (var lot in lots)
                if (lot.Pack == _selectedMedicineLot) return false;
            return true;
        }

        private bool HasBatchChoice(IReadOnlyList<(GameItem Pack,int Purity,int Price)> lots) =>
            lots != null && (lots.Count > 1 || lots.Count == 1 && MissingMedicineLot(lots));

        private (GameItem Pack,int Purity,int Price) DrawMedicineLot(
            IReadOnlyList<(GameItem Pack,int Purity,int Price)> lots, Rect change, bool active)
        {
            if (lots == null || lots.Count == 0) return (null,-1,-1);
            int index = _selectedMedicineLot == null ? 0 : -1;
            for (int i = 0; i < lots.Count; i++)
                if (lots[i].Pack == _selectedMedicineLot) { index = i; break; }
            if ((lots.Count > 1 || index < 0) && Control(change,
                Format("Change batch · {0}/{1}  ›",Math.Max(1,index+1),lots.Count),active,tone:ControlTone.Treatment))
                index = (index+1) % lots.Count;
            if (index < 0) return (null,-1,-1);
            _selectedMedicineLot = lots[index].Pack;
            return lots[index];
        }
        private void DrawSyringeTray()
        {
            if (_directDose)
            {
                DrawDoseConfirmation();
                return;
            }
            var lots = MedicineLots(_traySelection);
            int extra = HasBatchChoice(lots) ? 54 : 0;
            Frame(new Rect(56,164,715,310+extra));
            ReadableLabel(new Rect(72,178,678,39),Texts.T("Syringe tray")+" · "+PartName(_selectedPart),_title);
            _hoverReason=null;
            for (int i=0; i<PackIds.Length; i++)
            {
                string key=PackIds[i];
                var slot=new Rect(73+344*(i%2),228+54*(i/2),330,44);
                if (ProcedureControl(slot,Texts.T(PackNames[i]),true,HasStock(key) ? null : "A sealed pack and a syringe are needed.") &&
                    _traySelection != key)
                {
                    _traySelection=key;
                    _selectedMedicineLot=null;
                    lots=MedicineLots(key);
                }
                if (key == "pulselift" && _hoverReason == null && slot.Contains(_pointer)) _hoverReason = PulseLiftUsesNote;
                if (_traySelection==key) Fill(new Rect(slot.x+3,slot.y+slot.height-4,slot.width-6,3),EcgInk);
            }
            bool batchChoice = HasBatchChoice(lots);
            var lot = DrawMedicineLot(lots,new Rect(73,397,674,44),true);
            string stockIssue = MissingMedicineLot(lots) ? "Select a current batch before giving it." : null;
            int purity = lot.Pack != null ? lot.Purity : _traySelection == null || lots != null ? -1 : PreviewPurity(_traySelection);
            if (_hoverReason!=null)
                ReadableLabel(new Rect(76,341,668,42),Texts.T(_hoverReason),_small);
            else if (stockIssue != null)
                ReadableLabel(new Rect(76,341,668,42),Texts.T(stockIssue),_small);
            else if (purity >= 0)
                ReadableLabel(new Rect(76,341,668,42),Format("{0} · Purity {1}% · Response chance {2}%",Texts.T(PackNames[Array.IndexOf(PackIds,_traySelection)]),purity,PreviewDoseChance(_traySelection,purity)),_label);
            if (purity>=0 && _quote!=null) ReadableLabel(new Rect(76,371,668,24),
                lot.Pack != null ? StockQuote(lot.Price) : StockQuote(_traySelection),_small);
            int buttons = batchChoice ? 451 : 397;
            if (Control(new Rect(73,buttons,330,52),Texts.T("Cancel"),true)) _trayOpen=false;
            if (ProcedureControl(new Rect(417,buttons,330,52),Texts.T("Give selected pack"),purity >= 0,stockIssue)) GiveTrayDose(lot.Pack);
        }

        private void DrawDoseConfirmation()
        {
            var lots = MedicineLots(_traySelection);
            int extra = HasBatchChoice(lots) ? 49 : 0;
            Frame(new Rect(418,253-extra,380,210+extra));
            string medicine = _traySelection == "heparin" ? "Heparin" : PackNames[Array.IndexOf(PackIds,_traySelection)];
            ReadableLabel(new Rect(431,264-extra,354,34),Texts.T(medicine)+" · "+PartName(_selectedPart),_title);
            var lot = DrawMedicineLot(lots,new Rect(431,356,354,44),true);
            string stockIssue = MissingMedicineLot(lots) ? "Select a current batch before giving it." : null;
            int purity = lot.Pack != null ? lot.Purity : lots != null ? -1 : HasCriticalDrill ? 100 : PreviewPurity(_traySelection);
            var detail = new Rect(431,307-extra,354,48);
            if (purity >= 0)
                ReadableLabel(detail,Format("Purity {0}% · Response chance {1}%",purity,PreviewDoseChance(_traySelection,purity)),_label);
            else
                ReadableLabel(detail,Texts.T(stockIssue ?? "A sealed pack and a syringe are needed."),_small);
            if (purity >= 0 && _quote != null)
                ReadableLabel(new Rect(431,361-extra,354,39),
                    lot.Pack != null ? StockQuote(lot.Price) : StockQuote(_traySelection),_small);
            if (Control(new Rect(431,408,132,41),Texts.T("Cancel"),true)) _trayOpen=false;
            var critical = CriticalTrayAction;
            string issue = _session.IsCriticalReferral || critical == CriticalAction.GiveHeparin ?
                CriticalEquipmentIssue(critical) ?? _session.CriticalActionIssue(critical,_selectedPart) : _session.MedicalPackIssue(_traySelection);
            if (ProcedureControl(new Rect(572,408,213,41),Texts.T("Give selected pack"),purity >= 0 && !_session.View.HandsBusy,issue ?? stockIssue))
                GiveTrayDose(lot.Pack);
        }

        private CriticalAction CriticalTrayAction => _traySelection == "heparin" ? CriticalAction.GiveHeparin :
            _traySelection == "clearflow" ? _session.ClearFlowTreatmentAction :
            _traySelection == "pulselift" ? CriticalAction.GiveSupport :
            CriticalAction.GiveAntimicrobial;

        private void GiveTrayDose(GameItem pack)
        {
            _trayOpen=false;
            if (_traySelection == "heparin" || _session.IsCriticalReferral) RunCritical(CriticalTrayAction,pack);
            else
            {
                _session.TryGivePack(_selectedPart,_traySelection,key => Administer(key,pack));
                ShowProcedureResult();
            }
        }
    }
}
