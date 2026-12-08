using System;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private sealed class FilingCursor
        {
            private ChartFilings _source;
            private readonly int[] _seen = new int[ChartFilings.KindCount];

            internal void Observe(ChartFilings source,Action<ChartFilingKind,int> notify)
            {
                if (_source != source)
                {
                    _source = source;
                    notify = null;
                }
                source?.Read(_seen,notify);
            }
        }

        private readonly FilingCursor _bedsideFilings = new FilingCursor();
        private readonly FilingCursor _sentinelFilings = new FilingCursor();
        private readonly FilingCursor _recoveryFilings = new FilingCursor();

        private void ResetChartFilingObserver() => ObserveChartFilings(null);

        private void ObserveChartFilings(Action<ChartFilingKind,int> onFiled)
        {
            _bedsideFilings.Observe(_session?.CareJournal.Filings,onFiled);
            _sentinelFilings.Observe(_sentinel?.Filings,onFiled);
            _recoveryFilings.Observe(_sentinel?.Procedure?.Monitor.CareJournal.Filings,onFiled);
        }
    }
}
