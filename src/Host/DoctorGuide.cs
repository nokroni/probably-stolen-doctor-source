namespace ProbablyStolenDoctor.Host
{
    /// <summary>Day-one desk delivery of the same native paper item players later file in the dossier.</summary>
    internal static class DoctorGuide
    {
        internal const string BookId = "doctor_handbook";
        internal const string ItemId = "probably_stolen_doctor_handbook";
        internal const string SilvaNoteId = DoctorKit.SilvaNoteId;
        private static string _titleLocale;

        internal static void RefreshTitles(bool force = false)
        {
            string locale = Texts.Locale;
            if (!force && locale == _titleLocale) return;
            int loaded = 0;
            foreach (var entry in PaperBookRegistry.OfMod(DoctorMod.ModId))
            {
                var book = entry.data;
                if (book?.item == null) continue;
                book.title = Texts.Key(book.item.nameLoc,book.item.name);
                loaded++;
            }
            // Book registration can follow the native assets event.
            if (loaded != 0) _titleLocale = locale;
        }

        internal static bool TryIssue(PlayerStore store)
        {
            return TryIssuePaper(store, BookId);
        }

        internal static bool TryIssuePaper(PlayerStore store, string bookId)
        {
            EmporiumEntry shop = EmporiumEntry.Instance;
            if (store == null || shop == null || shop.invElement == null || shop.dossier == null)
                return false;
            // The loader registers Books/*.json and its item factory, including on save reload.
            var book = PaperBookRegistry.Find(DoctorMod.ModId, bookId);
            if (book == null || string.IsNullOrEmpty(book.registeredItemId)) return false;
            if (store.IsPlayerOwnThisItem(book.registeredItemId)) return true;
            GameItem guide = ModHelper.SpawnPaperItem(DoctorMod.ModId, bookId);
            if (guide == null) return false;
            GeneralHelper.SetItemOwned(guide, true);

            // Starting Chemists receive their handbook in invElement. The native mentor
            // contract is filed in the dossier. A full desk can use that same second route.
            bool note = bookId != BookId;
            if (GraphUtils.TryAcceptAll(note ? (GraphNodeStorage)shop.dossier : shop.invElement, guide, 1) == 0 ||
                GraphUtils.TryAcceptAll(note ? (GraphNodeStorage)shop.invElement : shop.dossier, guide, 1) == 0)
            {
                UnityEngine.Debug.Log("[Doctor Training] Paper delivered: " + bookId);
                return true;
            }
            GraphUtils.DestroyIfUnplaced(guide, "Doctor handbook delivery deferred");
            return false;
        }

        internal static bool Open()
        {
            return ModHelper.OpenPaper(DoctorMod.ModId, BookId) != null;
        }
    }
}
