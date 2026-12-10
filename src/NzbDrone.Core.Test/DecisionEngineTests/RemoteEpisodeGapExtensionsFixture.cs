using System;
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
            return new Episode { Monitored = monitored, EpisodeFileId = 0, AirDateUtc = DateTime.UtcNow.AddDays(-7) };
        }

        private static Episode MissingAt(DateTime? airDateUtc)
        {
            return new Episode { Monitored = true, EpisodeFileId = 0, AirDateUtc = airDateUtc };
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

        [Test]
        public void should_not_fill_a_gap_when_the_only_missing_episode_has_not_aired()
        {
            Release(OnDisk(), MissingAt(DateTime.UtcNow.AddDays(3))).FillsMissingEpisode().Should().BeFalse();
        }

        [Test]
        public void should_not_fill_a_gap_when_the_only_missing_episode_has_no_air_date()
        {
            Release(OnDisk(), MissingAt(null)).FillsMissingEpisode().Should().BeFalse();
        }

        [Test]
        public void should_not_fill_a_gap_when_every_missing_episode_has_not_aired()
        {
            Release(OnDisk(), MissingAt(DateTime.UtcNow.AddDays(1)), MissingAt(DateTime.UtcNow.AddDays(8)), MissingAt(null))
                .FillsMissingEpisode().Should().BeFalse();
        }

        [Test]
        public void should_fill_a_gap_when_an_aired_episode_is_missing_next_to_unaired_ones()
        {
            Release(OnDisk(), Missing(), MissingAt(DateTime.UtcNow.AddDays(7)), MissingAt(null))
                .FillsMissingEpisode().Should().BeTrue();
        }

        [Test]
        public void should_fill_a_gap_when_the_missing_episode_aired_just_now()
        {
            Release(OnDisk(), MissingAt(DateTime.UtcNow.AddMinutes(-1))).FillsMissingEpisode().Should().BeTrue();
        }

        [Test]
        public void should_not_fill_a_gap_when_the_aired_episode_is_not_monitored_and_the_monitored_one_has_not_aired()
        {
            Release(OnDisk(), Missing(false), MissingAt(DateTime.UtcNow.AddDays(2))).FillsMissingEpisode().Should().BeFalse();
        }
    }
}
