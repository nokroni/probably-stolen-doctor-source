namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorGuideNavigation
    {
        internal static void Bind(string id, PaperUI book)
        {
            if (SilvaNoteOverleaf.Bind(id, book)) return;
            if (id != PaperBookRegistry.FullId(DoctorMod.ModId, DoctorGuide.BookId)) return;
            book.OnPageShown(UsePrintedSymbols);
            UsePrintedSymbols(book, book.CurrentPage);
            for (int page = 0; page < book.PageCount; page++)
            {
                int target = page;
                string label = book.Data.GetPage(target)?.name;
                if (!string.IsNullOrEmpty(label)) book.OnAction("guide_page_" + label, () => book.FlipTo(target));
            }
        }

        internal static void BindTranslatedLayout(string id,PaperUI book)
        {
            if (!(Texts.Japanese || Texts.Korean) || book?.ModId != DoctorMod.ModId) return;
            book.OnPageShown(FitTranslatedPage);
            FitTranslatedPage(book,book.CurrentPage);
        }

        private static void FitTranslatedPage(PaperUI book,int pageIndex)
        {
            UsePrintedSymbols(book,pageIndex);
            var page = book.Data.GetPage(pageIndex);
            if (page == null) return;
            foreach (var element in page.elements)
            {
                var field = book.GetBinding(element)?.text;
                if (field == null) continue;
                if (Texts.Korean && !string.IsNullOrEmpty(element.loc))
                {
                    // The native reader may still be in the base game's locale.
                    field.text = Texts.Key(element.loc,field.text);
                    var face = FontLoader.Instance?.koreanFont;
                    if (face != null) field.font = face;
                    if (field.textPreprocessor == null && field.text.IndexOfAny(PrintedSymbols.Characters) >= 0)
                        field.textPreprocessor = PrintedSymbols.Instance;
                }
                if (field.enableAutoSizing || element.autoHeight) continue;
                float size = field.fontSize;
                // Native paper uses overflow by default. Keep this translation inside its own box.
                field.fontSizeMin = System.Math.Min(size,11f);
                field.fontSizeMax = size;
                field.enableAutoSizing = true;
                field.overflowMode = TMPro.TextOverflowModes.Truncate;
            }
        }

        private static void UsePrintedSymbols(PaperUI book, int pageIndex)
        {
            var page = book.Data.GetPage(pageIndex);
            if (page == null) return;
            foreach (var element in page.elements)
            {
                var field = book.GetBinding(element)?.text;
                if (field == null || field.textPreprocessor != null) continue;
                var text = field.text;
                if (string.IsNullOrEmpty(text) || text.IndexOfAny(PrintedSymbols.Characters) < 0) continue;
                field.textPreprocessor = PrintedSymbols.Instance;
                field.ForceMeshUpdate(false, true);
            }
        }

        // The paper typefaces lack these glyphs. Keep the source and localized text intact.
        private sealed class PrintedSymbols : TMPro.ITextPreprocessor
        {
            internal static readonly PrintedSymbols Instance = new PrintedSymbols();
            internal static readonly char[] Characters = { '₂', '→' };

            public string PreprocessText(string text) =>
                text.Replace("₂", "<sub>2</sub>").Replace("→", ">");
        }
    }
}
