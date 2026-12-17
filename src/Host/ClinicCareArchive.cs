using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class ClinicCareArchive
    {
        private const string IndexKey = "clinic.care-reports-v1";
        internal const int Limit = 12;
        private const string CompressedPaper = "gz1:";
        private const int MaxCompressedPaperBytes = 4 * 1024 * 1024;
        private static readonly Encoding PaperEncoding = new UTF8Encoding(false,true);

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
            journal.RestoreStrips(UnpackPaper(archived));
            if (journal.Strips.Count == 0)
                journal.RestoreLegacyStrip(ReadLegacyPaper(receipt),
                    ModHelper.GetModDataInt(DoctorMod.ModId,receipt+".strip-at",-1));
            return journal;
        }

        internal static void Write(string receipt,ClinicCareJournal journal)
        {
            if (journal.IsLegacySummary || journal.Disposition == VisitDisposition.Unknown || journal.Disposition == VisitDisposition.Practice) return;
            var recent = new List<string>(Recent());
            if (recent.Contains(receipt)) return;
            ModHelper.SetModData(DoctorMod.ModId,ReportKey(receipt),journal.Encode());
            ModHelper.SetModData(DoctorMod.ModId,StripsKey(receipt),PackPaper(journal.EncodeStrips()));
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

        private static string ReadLegacyPaper(string receipt) =>
            UnpackPaper(ModHelper.GetModData(DoctorMod.ModId,receipt+".strip-samples",""));

        internal static void WriteLegacyPaper(string receipt,string paper) =>
            ModHelper.SetModData(DoctorMod.ModId,receipt+".strip-samples",PackPaper(paper));

        private static string PackPaper(string paper)
        {
            // The existing strip payload already specifies every sample and header.
            // Compress the archive string so the native serializer has fewer bytes to write.
            if (paper.Length < 1024 || PaperEncoding.GetByteCount(paper) > MaxCompressedPaperBytes) return paper;
            byte[] original = PaperEncoding.GetBytes(paper);
            using var buffer = new MemoryStream();
            using (var compressor = new GZipStream(buffer,CompressionLevel.Fastest,leaveOpen:true))
                compressor.Write(original,0,original.Length);
            int compressedLength = (int)buffer.Length;
            if (CompressedPaper.Length + 4*((compressedLength+2)/3) >= paper.Length) return paper;
            return CompressedPaper + Convert.ToBase64String(buffer.GetBuffer(),0,compressedLength);
        }

        private static string UnpackPaper(string stored)
        {
            if (!stored.StartsWith(CompressedPaper,StringComparison.Ordinal)) return stored;
            if (stored.Length > CompressedPaper.Length + 4*((MaxCompressedPaperBytes+2)/3)) return "";
            try
            {
                using var input = new MemoryStream(Convert.FromBase64String(stored.Substring(CompressedPaper.Length)));
                using var decompressor = new GZipStream(input,CompressionMode.Decompress);
                using var output = new MemoryStream();
                byte[] chunk = new byte[8192];
                int length;
                while ((length = decompressor.Read(chunk,0,chunk.Length)) > 0)
                {
                    if (output.Length + length > MaxCompressedPaperBytes) return "";
                    output.Write(chunk,0,length);
                }
                return PaperEncoding.GetString(output.GetBuffer(),0,(int)output.Length);
            }
            catch (FormatException) { return ""; }
            catch (InvalidDataException) { return ""; }
            catch (IOException) { return ""; }
            catch (DecoderFallbackException) { return ""; }
        }
    }
}
