using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class RemoteEpisodeGapExtensionsFixture : CoreTest
    {
        private static RemoteEpisode Release(params Episode[] episodes)
        {
            return new RemoteEpisode { Episodes = new List<Episode>(episodes) };
        }

        private static Episode Missing(bool monitored = true)
        {
            return new Episode { Monitored = monitored, EpisodeFileId = 0 };
        }

        private static Episode OnDisk(bool monitored = true)
        {
            return new Episode { Monitored = monitored, EpisodeFileId = 5 };
        }

        [Test]
        public void should_fill_a_gap_when_a_monitored_episode_has_no_file()
        {
            Release(OnDisk(), Missing()).FillsMissingEpisode().Should().BeTrue();
        }

        [Test]
        public void should_not_fill_a_gap_when_every_episode_has_a_file()
        {
            Release(OnDisk(), OnDisk(false)).FillsMissingEpisode().Should().BeFalse();
        }

        [Test]
        public void should_not_fill_a_gap_when_the_missing_episode_is_not_monitored()
        {
            Release(OnDisk(), Missing(false)).FillsMissingEpisode().Should().BeFalse();
        }

        [Test]
        public void should_not_fill_a_gap_when_the_release_has_no_episodes()
        {
            Release().FillsMissingEpisode().Should().BeFalse();
        }
    }
}
