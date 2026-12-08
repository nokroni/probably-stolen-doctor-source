using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private void DrawBleedingCare(Rect row, bool active, bool dressingVisible = true)
        {
            var pad = new Rect(row.x,row.y,dressingVisible ? 133 : row.width,row.height);
            LocalTreatment(pad,Texts.T(ClinicSession.HoldPressureCaption),PartTreatment.HoldPressure,active);
            if (dressingVisible)
                DrawDressingChoices(new Rect(row.x+139,row.y,row.width-139,row.height),
                    Texts.T(_session.PartTreatmentIssue(_selectedPart,PartTreatment.Dress) == ClinicSession.PressureFirst ?
                        "Wrap after pressure" : "Apply dressing"),PartTreatment.Dress,active);
        }

        private void DrawLooseDebrisAction(Rect row,bool active)
        {
            if (!_session.LooseDebrisVisible(_selectedPart)) return;
            if (!HasDayOneVisit || !_shopContext || !_session.MayUseToolsetCleanup(_selectedPart))
            {
                LocalTreatment(row,Texts.T(ClinicSession.ClearDebrisCaption),PartTreatment.ClearDebris,active);
                return;
            }
            LocalTreatment(new Rect(row.x,row.y,175,row.height),Texts.T("Clear chips"),PartTreatment.ClearDebris,active);
            string kit=NativeMedicine.CleanupKit;
            var lots=MedicineLots(kit);
            var selected=lots==null || lots.Count==0 ? default : lots[0];
            string issue=_session.PartTreatmentIssue(_selectedPart,PartTreatment.ClearDebris) ??
                (!HasStock(NativeMedicine.SurgeryToolset) ? "Place a Surgery Toolset in shop stock." :
                 selected.Pack==null ? "A sterile procedure kit is needed for the toolset." : null);
            string label=selected.Pack!=null ? Format("Toolset · {0} Cr",selected.Price) : Texts.T("Use toolset");
            if (ProcedureControl(new Rect(row.x+181,row.y,187,row.height),label,active,issue) &&
                _session.StartToolsetCleanup(_selectedPart,Commit)) ShowProcedureResult();

            bool Commit()
            {
                if (!HasStock(NativeMedicine.SurgeryToolset)) return false;
                var current=MedicineLots(kit);
                if (current==null) return false;
                foreach (var lot in current)
                    if (lot.Pack==selected.Pack && lot.Price==selected.Price)
                        return Administer(kit,lot.Pack)==DoseResult.Responded;
                return false;
            }
        }

        private void DrawPressureDressingOptions(Rect row, ProcedureGesture gesture)
        {
            bool ownedStock = _shopContext && HasDayOneVisit && _quote != null;
            float width = (row.width-14)/4;
            bool hasUsableStock = false, hasBasic = false;
            if (ownedStock)
            {
                for (DressingKind kind = DressingKind.Basic; kind <= DressingKind.Topical; kind++)
                {
                    string key = ClinicSession.DressingKey(gesture.Part,kind);
                    var offers = MedicineLots(key);
                    if (offers == null || offers.Count == 0) continue;
                    if (kind == DressingKind.Basic) hasBasic = true;
                    var offered = offers[0];
                    int index = (int)kind - (int)DressingKind.Basic;
                    string name = kind == DressingKind.Basic ? "Basic wrap" : kind == DressingKind.Hemostatic ? "Hemostatic wrap" : "Topical wrap";
                    var slot = new Rect(row.x+(width+4)*index,row.y,width,row.height);
                    string shown = Format("{0} · {1} Cr",Texts.T(name),offered.Price);
                    if (ProcedureControl(slot,shown,!Paused && !_hostPaused && ControlsAvailable))
                    {
                        bool SpendExact(BodyPart part, DressingKind selected)
                        {
                            string selectedKey = ClinicSession.DressingKey(part,selected);
                            var current = MedicineLots(selectedKey);
                            if (current == null) return false;
                            foreach (var lot in current)
                                if (lot.Pack == offered.Pack && lot.Price == offered.Price)
                                    return Administer(selectedKey,lot.Pack) == DoseResult.Responded;
                            return false;
                        }
                        if (_session.TryWrapAfterPressure(gesture,kind,SpendExact)) { _bandageLot = offered.Pack; return; }
                    }
                    hasUsableStock = true;
                }
            }
            bool included = !_session.NeedsNativeDressing && !_session.LimbDressingStockRequired && !hasBasic;
            var fallback = new Rect(hasUsableStock ? row.x+(width+4)*3 : row.x,row.y,
                hasUsableStock ? width : row.width,row.height);
            if (included && ProcedureControl(fallback,Texts.T("Supplied dressing"),!Paused && !_hostPaused && ControlsAvailable))
                _session.TryWrapAfterPressure(gesture,DressingKind.Included,null);
            else if (!included && !hasUsableStock)
                ReadableLabel(row,Texts.T("A bandage from shop stock is needed."),_small);
        }
    }
}
