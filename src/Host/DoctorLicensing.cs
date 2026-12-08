using System;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        internal const string OfficerId = DoctorMod.ModId + ".licensing-officer";
        private StoreClient licensingOfficer;
        private bool officerReadyToLeave;
        // A choice with a callback does not play the reply chained to it (pilot finding D13), so the promotion
        // visit opens each reply on the next Update, as Silva's and Mara's scenes do.
        private Action officerReply;
        private const string LastReplacementVisit = "clinic.last-plate-office-visit";

        private bool OfficerAtCounter()
        {
            return licensingOfficer != null && doctorStore != null && doctorStore.currentClientInstance != null &&
                doctorStore.currentClientInstance.GetClientBlueprint() == licensingOfficer;
        }

        private void RemoveQueuedOfficer()
        {
            officerReply = null;
            if (licensingOfficer == null) return;
            licensingOfficer.OnArrival = null;
            licensingOfficer.OnDismiss = null;
            if (doctorStore != null) doctorStore.storeClientManager.clientStack.Remove(licensingOfficer);
            licensingOfficer = null;
            officerReadyToLeave = false;
        }

        private void QueueOfficer(StoreClientManager manager)
        {
            // R3: never on the day Silva died, at any grade, nor on a morning that still waits for his farewell (a
            // deferred Grade II or III fee, or a lost Grade I plate, can fall due that morning). The morning queue asks
            // for him again tomorrow.
            if (ModHelper.GetModDataInt(DoctorMod.ModId, FarewellDay, 0) == visitDay || DueSilvaVisit() == 4) return;
            bool promotion = DoctorRack.OfficerDue(visitDay);
            bool lostPlate = DoctorRack.Tier == 1 && DoctorKit.NeedsLicenseReplacement &&
                ModHelper.GetModDataInt(DoctorMod.ModId, LastReplacementVisit, 0) != visitDay;
            if (licensingOfficer != null || (!promotion && !lostPlate) || (DoctorRack.Tier == 3 && !SilvaFarewellComplete) ||
                manager.clientStack.Exists(c => c != null && c.identifier == OfficerId)) return;
            int generation = visitGeneration;
            var client = new StoreClient
            {
                identifier = OfficerId, displayName = Texts.T("Medical licensing officer"), spriteName = SpriteDict.GetClerkSpriteName(),
                clientIntent = StoreClient.ClientIntent.DIALOGUE, dismissable = false, arrestable = false,
                nonShootable = true, CanReturn = false, CanReturnAsBuyer = false
            };
            ModHelper.SetClientSource(client, DoctorMod.ModId);
            bool answered = false;
            bool Current() => generation == visitGeneration && licensingOfficer == client && OfficerAtCounter();
            client.OnArrival = () =>
            {
                if (generation != visitGeneration || licensingOfficer != client) return;
                int tier = DoctorRack.Tier, fee = DoctorRack.NextFee;
                string speaker = client.displayName = Texts.T("Medical licensing officer");
                if (!promotion)
                {
                    ModHelper.SetModDataInt(DoctorMod.ModId, LastReplacementVisit, visitDay);
                    var issue = new Dialogue().SetText(speaker, Texts.T("Medbay licensing. Your plate's been reported missing. A replacement is 20 Credits."));
                    client.mainDialogue = issue;
                    string reissue = Texts.T("Have a new plate issued (20 Credits).");
                    var request = new Dialogue().SetText("PLAYER", reissue);
                    var result = request.NextDialogue();
                    result.SetEndAction(() => { if (Current()) officerReadyToLeave = true; });
                    bool CanReplace() => Current() && !answered && DoctorRack.Tier == 1 && DoctorKit.NeedsLicenseReplacement && DoctorRack.Balance >= 20;
                    issue.AddChoice(DirectoryMaster.Item("$", true), reissue, "", request, () =>
                    {
                        if (!Current() || answered) return;
                        bool permitted = CanReplace();
                        answered = true;
                        bool delivered = false;
                        if (permitted)
                        {
                            int balance = doctorStore.playerCash;
                            try
                            {
                                ModHelper.AddCredit(-20, false);
                                delivered = DoctorKit.ReplaceLostLicense();
                            }
                            catch (Exception error)
                            {
                                if (log != null) log.Warning("Plate replacement deferred: " + error.Message);
                            }
                            finally { if (!delivered) doctorStore.playerCash = balance; }
                        }
                        result.SetText(speaker, Texts.T(delivered ? "There's your new plate. Put it in the display case when you're taking patients." :
                            "Make room for the plate and keep 20 Credits ready. I'll come back another day."));
                    }, CanReplace);
                    string pass = Texts.T("I'll manage for now.");
                    var response = new Dialogue().SetText("PLAYER", pass);
                    response.SetEndAction(() => { if (Current()) officerReadyToLeave = true; });
                    issue.AddChoice(DirectoryMaster.Item("yes", true), pass, "", response, () => { if (Current()) answered = true; });
                    return;
                }
                // R3: the first promotion visit after the farewell carries Silva's folded page. On the crew route he
                // mentions Silva only once the ward report has been heard; until then the shipped opening stands.
                bool notePage = SilvaNoteDue, deathStated = DeathStated;
                var route = SilvaRoute;
                var intro = new Dialogue().SetText(speaker, Texts.T(notePage && deathStated ?
                    "Medbay licensing. I heard about Dr. Silva. May I see your case register?" :
                    "Medbay licensing. May I see your case register?"));
                client.mainDialogue = intro;
                Dialogue line = intro;
                if (notePage && !deathStated)
                    line = line.NextDialogue().SetText(speaker, Texts.T("The last page still says “Ward update pending.”"));
                else if (notePage && route == FarewellRoute.Bedside && !CaseAfterFarewell)
                    line = line.NextDialogue().SetText(speaker,
                        Texts.T("The last page in your register is Dr. Silva's. No fee on it. No hurry. Show me the rest when you're ready."));
                string later = Texts.T("Come back next week.");
                string paid = string.Format(Texts.T("Pay the filing fee ({0} Credits)."), fee);
                void Add(Dialogue offer, string label, string icon, bool pay)
                {
                    offer.AddChoice(DirectoryMaster.Item(icon, true), label, "", new Dialogue().SetText("", label), () =>
                    {
                        if (!Current() || answered) return;
                        answered = true;
                        bool promoted = pay && DoctorRack.PayOfficer(tier);
                        if (promoted && DoctorRack.Tier == 4) ModHelper.SetModDataInt(DoctorMod.ModId, DoctorKit.GradeFourDayKey, visitDay);
                        if (!promoted && DoctorRack.Tier == tier) DoctorRack.DeferOfficer(visitDay);
                        // The page is handed over whether or not the fee is paid. Research still waits for Grade IV.
                        if (notePage) DeliverSilvaNote();
                        if (promoted)
                        {
                            IssueSilvaJournal();
                            ModHelper.SetModDataInt(DoctorMod.ModId, DoctorMerchant.PromotionDay, visitDay);
                            QueueMerchant(manager);
                        }
                        string reply = promoted ?
                            string.Format(Texts.T("Here's your grade {0} license. The supplier can sell you the new equipment now."), DoctorRack.Tier) :
                            string.Format(Texts.T("Keep your Credits. I'll come back on day {0}."), visitDay + 7);
                        bool independent = promoted && DoctorRack.Tier == 4;
                        officerReply = () =>
                        {
                            if (!Current()) return;
                            var result = new Dialogue().SetText(speaker, reply);
                            var last = result;
                            // D-027: the supervising line on the plate now carries the doctor's own name.
                            if (independent)
                                last = last.NextDialogue().SetText(speaker,
                                    Texts.T("One change on this plate. Where it says supervising doctor, you sign for yourself now."));
                            void Leave()
                            {
                                if (!Current()) return;
                                if (notePage) MarkSilvaRequestShown();
                                officerReadyToLeave = true;
                            }
                            if (notePage)
                            {
                                last = last.NextDialogue().SetText("PLAYER",
                                    Texts.T("When the licensing officer has gone, you unfold the page. It's Silva's handwriting."));
                                last = last.NextDialogue().SetText("PLAYER", Texts.T(SilvaRequestLine));
                                StoryChoice(last, "Continue.", Leave, Current);
                            }
                            else last.SetEndAction(Leave);
                            DialogUIManager.Instance.StartDialogue(result, true);
                        };
                    }, pay ? (Func<bool>)(() => Current() && !answered && DoctorRack.Tier == tier &&
                        DoctorRack.OfficerDue(visitDay) && DoctorRack.Balance >= fee) : null);
                }
                Dialogue Quote(Dialogue before)
                {
                    if (notePage)
                    {
                        before = before.NextDialogue().SetText(speaker, Texts.T(
                            "There's a folded page in here that isn't one of ours. It says “For the doctor on duty.” That's yours, then."));
                        // R2: in Visit B the doctor wrote that address for Silva, so the hand is known before the page is unfolded.
                        if (CounterVisitSeen(VisitB))
                            before = before.NextDialogue().SetText("PLAYER", Texts.T("The line on the fold is in my own handwriting."));
                    }
                    var offer = before.NextDialogue().SetText(speaker, string.Format(
                        Texts.T("That's {0} handovers. You qualify for grade {1}. The filing fee is {2} Credits."), DoctorRack.Cases, tier + 1, fee));
                    Add(offer, paid, "$", true);
                    Add(offer, later, "yes", false);
                    return offer;
                }
                // D-022: on the counter route the examiner brings the death registration; both answers end in one signature.
                if (notePage && route == FarewellRoute.Counter && !ModHelper.GetModDataBool(DoctorMod.ModId, RegistrationSigned, false))
                {
                    var form = line.NextDialogue().SetText(speaker,
                        Texts.T("One thing first. Dr. Silva's death registration. The line for “doctor present” is still blank."));
                    void Sign(string caption, bool stayed)
                    {
                        string label = Texts.T(caption);
                        form.AddChoice(DirectoryMaster.Item("yes", true), label, "", new Dialogue().SetText("PLAYER", label), () =>
                        {
                            if (!Current() || answered || officerReply != null ||
                                ModHelper.GetModDataBool(DoctorMod.ModId, RegistrationSigned, false)) return;
                            ModHelper.SetModDataBool(DoctorMod.ModId, RegistrationSigned, true);
                            officerReply = () =>
                            {
                                if (!Current()) return;
                                var signature = new Dialogue().SetText("PLAYER", Texts.T("You sign your name at the bottom of the form."));
                                var first = signature;
                                if (stayed)
                                {
                                    first = new Dialogue().SetText(speaker, Texts.T("There's a line for that. Sign here."));
                                    first.nextDialogue = signature;
                                }
                                Quote(signature);
                                DialogUIManager.Instance.StartDialogue(first, true);
                            };
                        });
                    }
                    Sign("I'll sign it.", false);
                    Sign("I wasn't his doctor that day. Put me down as the one who stayed.", true);
                }
                else Quote(line);
            };
            client.OnDismiss = () =>
            {
                if (licensingOfficer != client) return;
                if (promotion && !answered && generation == visitGeneration) DoctorRack.DeferOfficer(visitDay);
                licensingOfficer = null;
                officerReadyToLeave = false;
                officerReply = null;
            };
            client.CompleteClientCreation(false);
            manager.AddClient(client);
            int position = manager.clientStack.IndexOf(client);
            if (position < 0) return;
            licensingOfficer = client;
            int supplier = medicalSupplier == null ? -1 : manager.clientStack.IndexOf(medicalSupplier);
            if (supplier >= 0 && supplier < position)
            {
                manager.clientStack.RemoveAt(position);
                manager.clientStack.Insert(supplier, client);
            }
        }
    }
}
