using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        internal void BeginStoryCare(StoryVisit visit, Func<string,bool> use, bool dressed, bool adjunct,bool comfort=false,bool waterSample=false)
        {
            _session.ConfigureStory(visit, use, dressed, adjunct,comfort,waterSample);
            RefreshText();
        }
        private bool StorySupplyButton(Rect rect,string caption,string key,bool enabled)
        {
            int price = _quote==null ? -1 : _quote(key);
            if (rect.Contains(_pointer) && price>=0) _hoverReason=StockQuote(key);
            else if (rect.Contains(_pointer) && key=="water-strip") _hoverReason="Stock an AquaScan, a chemical scanner or a fresh Water Test Strip.";
            return Control(rect,Texts.T(caption),enabled && price>=0,
                tone:key == "water-strip" ? ControlTone.Assessment : ControlTone.Treatment);
        }
        private void DrawStoryActions(Rect first, Rect second, Rect third, bool enabled)
        {
            Rect instrument = third;
            bool hasInstrument = _selectedPart is BodyPart.Chest or BodyPart.RightHand or BodyPart.LeftHand or
                BodyPart.RightUpperArm or BodyPart.LeftUpperArm;
            if (hasInstrument && (_session.ComfortOffered || _session.StoryVascular && _session.StoryExamined))
            {
                // Keep the cuff, probe or ECG available beside the story treatments and observation.
                float gap = second.x - first.xMax;
                float width = (third.xMax - first.x - 3 * gap) / 4;
                first.width = width;
                second.width = width;
                third.width = width;
                instrument.width = width;
                second.x = first.xMax + gap;
                third.x = second.xMax + gap;
                instrument.x = third.xMax + gap;
            }
            if (_session.MayUseAdjunct && StorySupplyButton(first,"Use clinic-made biogel","gel",enabled)) _session.UseStoryAdjunct(true);
            else if (!_session.MayUseAdjunct && _session.CanCheckLimb(_selectedPart) &&
                Control(first,Texts.T("Check circulation"),enabled,tone:ControlTone.Assessment))
                _session.TryCheckLimb(_selectedPart);
            if (_session.ComfortOffered && StorySupplyButton(third,"Offer PainEase","painease",enabled)) _session.GiveComfort();
            if (!_session.DischargeInShop && Control(second,Texts.T("Call the Medbay crew"),
                enabled && !_session.StoryBooked,tone:ControlTone.Handover))
                _session.BookStoryCrew();
            if (_session.StoryVascular)
            {
                if (_session.MayUseAdjunct && StorySupplyButton(third,"Use the sponsored Blue Blood","blue",enabled))
                    _session.UseStoryAdjunct();
                else if (!_session.MayUseAdjunct && _session.StoryExamined)
                    ReadableLabel(third,StoryObservationCaption(),_small);
            }
            ClinicView view = _session.View;
            if (_selectedPart == BodyPart.Chest)
            {
                if (!_session.MayUseAdjunct) DrawChestCompressions(first,enabled);
                BodyAction(instrument,_attachEcg,enabled && !view.EcgConnected,ClinicalAction.AttachEcg);
            }
            else if (_selectedPart == BodyPart.Head && !_session.MayUseAdjunct)
                BodyAction(first,_airway,enabled && !view.AirwaySupported,ClinicalAction.SupportAirway);
            else if (_selectedPart is BodyPart.RightHand or BodyPart.LeftHand)
                BodyAction(instrument,_attachOx,enabled && !view.OximeterConnected,ClinicalAction.AttachOximeter);
            else if (_selectedPart is BodyPart.RightUpperArm or BodyPart.LeftUpperArm)
                DrawCuffOpener(instrument,enabled);
        }

        private string StoryObservationCaption() => _session.ObservationInterrupted ? Texts.T("Watch paused") :
            string.Format(Texts.T("Observation · {0}s"),_session.StoryWatch);
    }
}
