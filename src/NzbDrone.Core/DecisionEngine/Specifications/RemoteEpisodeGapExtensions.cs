using System.Linq;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    public static class RemoteEpisodeGapExtensions
    {
        // A release "fills a gap" when it covers at least one monitored episode that has no file yet.
        // Cumulative packs (E01-09, later E01-10, ...) are the typical case: their first episodes are
        // already in the library, the new tail is what is missing.
        public static bool FillsMissingEpisode(this RemoteEpisode remoteEpisode)
        {
            return remoteEpisode.Episodes != null && remoteEpisode.Episodes.Any(e => e.Monitored && !e.HasFile);
        }
    }
}
