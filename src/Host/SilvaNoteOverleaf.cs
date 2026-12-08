namespace ProbablyStolenDoctor.Host
{
    // R4 item 4 of the second reading: the back of Silva's note carries the line the doctor wrote on the Ward archive
    // tab, in the doctor's hand. A native paper builds all its pages when it opens, and its close button only hides it,
    // so the line is set every time a page is shown: opened from the File Box or from the plate, reopened, rebuilt for
    // another language or loaded from a save.
    internal static class SilvaNoteOverleaf
    {
        internal const string LineElement = "doctor_line";
        internal const string PressureSlipHeard = "silva.pressure-slip-heard";
        internal const string PlainOpening =
            "I looked after the woman in file S-17. Her chart ends when we sent her to recovery, but the recorder went with her. Someone kept a copy of that strip. Ask the man with the parts cart for the S-17 carbon copy.";
        internal const string RecalledOpening =
            "I told you about the next reading I never saw. It was for a woman I looked after. Her file is S-17. The recorder went with her into recovery. Someone kept a copy of that strip. Ask the man with the parts cart for the S-17 carbon copy.";

        internal static bool Bind(string id, PaperUI book)
        {
            if (book == null || id != PaperBookRegistry.FullId(DoctorMod.ModId, DoctorGuide.SilvaNoteId)) return false;
            book.OnPageShown(Write);
            Write(book, book.CurrentPage);
            return true;
        }

        private static void Write(PaperUI book, int page)
        {
            bool heard = ModHelper.GetModDataBool(DoctorMod.ModId, PressureSlipHeard, false);
            book.SetText("paragraph_one", Texts.T(heard ? RecalledOpening : PlainOpening));
            book.SetText(LineElement, DoctorSentinel.WrittenLine ?? "");
        }
    }
}
