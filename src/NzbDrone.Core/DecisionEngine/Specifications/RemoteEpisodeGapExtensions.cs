using System;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    public static class RemoteEpisodeGapExtensions
    {
        // A release "fills a gap" when it covers at least one monitored episode that has no file yet and has
        // already aired. Cumulative packs (E01-09, later E01-10, ...) are the typical case: their first episodes
        // are already in the library, the new tail is what is missing.
        // An episode that has not aired is not a gap: no torrent can contain it, so a release that merely names it
        // in its title (E01-12 while only E01-09 exists) would be grabbed for episodes it cannot deliver and then
        // sit in ImportBlocked. "Aired" is judged the way the missing-episode and series searches do it: the air
        // date is known and not in the future. An episode without an air date counts as not aired.
        public static bool FillsMissingEpisode(this RemoteEpisode remoteEpisode)
        {
            if (remoteEpisode.Episodes == null)
            {
                return false;
            }

            var now = DateTime.UtcNow;

            return remoteEpisode.Episodes.Any(e => e.Monitored && !e.HasFile && e.HasAired(now));
        }

        // Shared with the completion check of a download (CompletedDownloadService), which must judge "aired" the same way.
        public static bool HasAired(this Episode episode, DateTime now)
        {
            return episode.AirDateUtc.HasValue && episode.AirDateUtc.Value.Before(now);
        }
    }
}
