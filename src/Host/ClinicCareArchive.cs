using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class ClinicCareArchive
    {
        private const string IndexKey = "clinic.care-reports-v1";
        internal const int Limit = 12;

        private static string ReportKey(string receipt) => receipt + ".care-report-v1";
        private static string StripsKey(string receipt) => receipt + ".care-strips-v1";
        private static string ExamsKey(string receipt) => receipt + ".care-exams-v1";
        private static string SymptomsKey(string receipt) => receipt + ".care-symptoms-v1";
        private static string SatisfactionKey(string receipt) => receipt + ".care-satisfaction-v1";

        internal static string[] Recent()
        {
            return ModHelper.GetModData(DoctorMod.ModId,IndexKey,"").Split(new[]{';'},StringSplitOptions.RemoveEmptyEntries);
        }

        internal static ClinicCareJournal Read(string receipt,bool indexed = false)
        {
            var journal = ClinicCareJournal.Decode(ModHelper.GetModData(DoctorMod.ModId,ReportKey(receipt),""));
            if (journal == null)
            {
                journal = ReadLegacy(receipt,indexed);
                if (journal != null) journal.ArchiveReceiptKey = receipt;
                return journal;
            }
            journal.ArchiveReceiptKey = receipt;
            journal.RestoreExams(ModHelper.GetModData(DoctorMod.ModId,ExamsKey(receipt),""));
            journal.RestoreSymptoms(ModHelper.GetModData(DoctorMod.ModId,SymptomsKey(receipt),""));
            journal.RestoreSatisfaction(ModHelper.GetModData(DoctorMod.ModId,SatisfactionKey(receipt),""));
            if (!journal.ReviewSatisfactionScore.HasValue)
                RestoreArchivedSatisfactionScore(receipt,journal);
            journal.AttachSignedWardUpdate(DoctorNightDesk.SignedUpdateForReview(receipt));
            var archived = ModHelper.GetModData(DoctorMod.ModId,StripsKey(receipt),"");
            journal.RestoreStrips(archived);
            if (journal.Strips.Count == 0)
                journal.RestoreLegacyStrip(ModHelper.GetModData(DoctorMod.ModId,receipt+".strip-samples",""),
                    ModHelper.GetModDataInt(DoctorMod.ModId,receipt+".strip-at",-1));
            return journal;
        }

        internal static void Write(string receipt,ClinicCareJournal journal)
        {
            if (journal.IsLegacySummary || journal.Disposition == VisitDisposition.Unknown || journal.Disposition == VisitDisposition.Practice) return;
            var recent = new List<string>(Recent());
            if (recent.Contains(receipt)) return;
            ModHelper.SetModData(DoctorMod.ModId,ReportKey(receipt),journal.Encode());
            ModHelper.SetModData(DoctorMod.ModId,StripsKey(receipt),journal.EncodeStrips());
            ModHelper.SetModData(DoctorMod.ModId,ExamsKey(receipt),journal.EncodeExams());
            ModHelper.SetModData(DoctorMod.ModId,SymptomsKey(receipt),journal.EncodeSymptoms());
            ModHelper.SetModData(DoctorMod.ModId,SatisfactionKey(receipt),journal.EncodeSatisfaction());
            recent.Insert(0,receipt);
            var expired = recent.Count > Limit ? recent.GetRange(Limit,recent.Count-Limit) : null;
            if (expired != null) recent.RemoveRange(Limit,expired.Count);
            ModHelper.SetModData(DoctorMod.ModId,IndexKey,String.Join(";",recent));
            if (expired != null)
                foreach (string oldReceipt in expired)
                {
                    ModHelper.SetModData(DoctorMod.ModId,ReportKey(oldReceipt),"");
                    ModHelper.SetModData(DoctorMod.ModId,StripsKey(oldReceipt),"");
                    ModHelper.SetModData(DoctorMod.ModId,ExamsKey(oldReceipt),"");
                    ModHelper.SetModData(DoctorMod.ModId,SymptomsKey(oldReceipt),"");
                    ModHelper.SetModData(DoctorMod.ModId,SatisfactionKey(oldReceipt),"");
                }
        }
    }
}
