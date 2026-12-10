using System;
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    // A cumulative pack (E01-09, later E01-10) covers episodes that already have files. When it also covers a monitored
    // episode without a file it is judged only on whether an existing file is better than the release.
    [TestFixture]
    public class GapFillingUpgradeDiskSpecificationFixture : CoreTest<UpgradeDiskSpecification>
    {
        private const int ExistingScore = 5;
        private const int ExtraScore = 50;

        private CustomFormat _ukrainian;
        private CustomFormat _extra;
        private QualityProfile _profile;
        private Series _series;
        private List<Episode> _episodes;
        private List<CustomFormat> _existingFormats;
        private RemoteEpisode _remoteEpisode;

        [SetUp]
        public void Setup()
        {
            Mocker.Resolve<UpgradableSpecification>();

            _ukrainian = new CustomFormat("Ukrainian") { Id = 1 };
            _extra = new CustomFormat("Extra") { Id = 2 };

            // Mirrors the live profile: upgrades allowed, the format cutoff (5) is met by the existing files.
            _profile = new QualityProfile
            {
                Name = "Any",
                UpgradeAllowed = true,
                Cutoff = Quality.WEBDL1080p.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                MinFormatScore = 0,
                CutoffFormatScore = ExistingScore,
                FormatItems = new List<ProfileFormatItem>
                {
                    new ProfileFormatItem { Format = _ukrainian, Score = ExistingScore },
                    new ProfileFormatItem { Format = _extra, Score = ExtraScore }
                }
            };

            _series = new Series { Id = 1, QualityProfile = _profile, SeriesType = SeriesTypes.Anime };
            _existingFormats = new List<CustomFormat> { _ukrainian };

            Mocker.GetMock<ICustomFormatCalculationService>()
                  .Setup(x => x.ParseCustomFormat(It.IsAny<EpisodeFile>()))
                  .Returns(() => _existingFormats);

            // E01-E06 have files, E07-E09 are monitored, missing and have aired.
            _episodes = new List<Episode>();

            for (var i = 1; i <= 9; i++)
            {
                var hasFile = i <= 6;

                _episodes.Add(new Episode
                {
                    Id = i,
                    SeasonNumber = 1,
                    EpisodeNumber = i,
                    Monitored = true,
                    EpisodeFileId = hasFile ? 100 + i : 0,
                    EpisodeFile = hasFile ? GivenFile(Quality.WEBDL1080p) : null,
                    AirDateUtc = DateTime.UtcNow.AddDays(i - 20)
                });
            }

            _remoteEpisode = new RemoteEpisode
            {
                Series = _series,
                Episodes = _episodes,
                ParsedEpisodeInfo = new ParsedEpisodeInfo { Quality = new QualityModel(Quality.WEBDL1080p), Languages = new List<Language> { Language.Ukrainian } },
                CustomFormats = new List<CustomFormat> { _ukrainian }
            };
        }

        private static EpisodeFile GivenFile(Quality quality, int revision = 1)
        {
            return new EpisodeFile
            {
                Quality = new QualityModel(quality, new Revision(revision)),
                DateAdded = DateTime.Now,
                Languages = new List<Language> { Language.Ukrainian }
            };
        }

        private void GivenExistingFile(int episodeNumber, Quality quality, int revision = 1)
        {
            _episodes[episodeNumber - 1].EpisodeFile = GivenFile(quality, revision);
        }

        private void GivenGapFree()
        {
            _episodes.RemoveAll(e => !e.HasFile);
        }

        private void GivenUnaired(params int[] episodeNumbers)
        {
            foreach (var episodeNumber in episodeNumbers)
            {
                _episodes[episodeNumber - 1].AirDateUtc = DateTime.UtcNow.AddDays(episodeNumber);
            }
        }

        private void GivenReleaseQuality(Quality quality, int revision = 1)
        {
            _remoteEpisode.ParsedEpisodeInfo.Quality = new QualityModel(quality, new Revision(revision));
        }

        [Test]
        public void should_accept_pack_with_equal_files_when_it_fills_a_missing_episode()
        {
            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_the_same_pack_when_no_episode_is_missing()
        {
            GivenGapFree();

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.DiskCutoffMet);
        }

        [Test]
        public void should_accept_better_pack_when_existing_files_meet_cutoff_and_it_fills_a_missing_episode()
        {
            _remoteEpisode.CustomFormats = new List<CustomFormat> { _ukrainian, _extra };

            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_better_pack_when_existing_files_meet_cutoff_and_no_episode_is_missing()
        {
            GivenGapFree();
            _remoteEpisode.CustomFormats = new List<CustomFormat> { _ukrainian, _extra };

            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_pack_when_an_existing_file_has_better_quality()
        {
            GivenExistingFile(3, Quality.Bluray1080p);

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.DiskHigherPreference);
        }

        [Test]
        public void should_accept_pack_when_existing_files_have_worse_quality()
        {
            foreach (var episode in _episodes)
            {
                if (episode.HasFile)
                {
                    episode.EpisodeFile = GivenFile(Quality.HDTV720p);
                }
            }

            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_pack_when_an_existing_file_has_a_higher_revision()
        {
            GivenExistingFile(2, Quality.WEBDL1080p, 2);

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.DiskHigherRevision);
        }

        [Test]
        public void should_ignore_revision_when_propers_are_not_preferred()
        {
            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.DownloadPropersAndRepacks)
                  .Returns(ProperDownloadTypes.DoNotPrefer);

            GivenExistingFile(2, Quality.WEBDL1080p, 2);

            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_pack_when_an_existing_file_has_a_higher_custom_format_score()
        {
            _remoteEpisode.CustomFormats = new List<CustomFormat>();

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.DiskCustomFormatScore);
        }

        [Test]
        public void should_reject_pack_when_only_the_last_of_the_existing_files_is_better()
        {
            GivenExistingFile(6, Quality.Bluray1080p);

            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_not_count_an_unmonitored_missing_episode_as_a_gap()
        {
            _episodes.ForEach(e => e.Monitored = e.HasFile);

            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_the_pack_when_the_only_missing_episodes_have_not_aired()
        {
            // The title names E01-E09 but E07-E09 are in the future: nothing in the torrent can fill them, so the
            // stock checks apply and the equal files on disk reject it.
            GivenUnaired(7, 8, 9);

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.DiskCutoffMet);
        }

        [Test]
        public void should_reject_the_pack_when_the_only_missing_episodes_have_no_air_date()
        {
            _episodes.ForEach(e => e.AirDateUtc = e.HasFile ? e.AirDateUtc : null);

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.DiskCutoffMet);
        }

        [Test]
        public void should_accept_the_pack_when_an_aired_episode_is_missing_next_to_unaired_ones()
        {
            GivenUnaired(8, 9);

            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_still_reject_a_pack_with_a_better_existing_file_when_the_gap_is_aired_and_the_rest_unaired()
        {
            GivenUnaired(8, 9);
            GivenExistingFile(3, Quality.Bluray1080p);

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.DiskHigherPreference);
        }

        [Test]
        public void should_keep_accepting_a_real_upgrade_when_no_episode_is_missing()
        {
            GivenGapFree();
            _episodes.ForEach(e => e.EpisodeFile = GivenFile(Quality.HDTV720p));

            _profile.Cutoff = Quality.Bluray1080p.Id;
            _existingFormats = new List<CustomFormat>();

            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_equal_pack_filling_a_gap_when_upgrades_are_not_allowed()
        {
            _profile.UpgradeAllowed = false;

            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_equal_pack_when_upgrades_are_not_allowed_and_no_episode_is_missing()
        {
            _profile.UpgradeAllowed = false;
            GivenGapFree();

            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_still_reject_pack_with_better_existing_file_when_upgrades_are_not_allowed()
        {
            _profile.UpgradeAllowed = false;
            GivenExistingFile(4, Quality.Bluray1080p);

            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_judge_a_release_the_same_way_during_rss_sync_and_season_search()
        {
            // RSS passes no search criteria; the spec must not depend on it.
            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeTrue();

            var seasonSearch = new SeasonSearchCriteria { Series = _series, SeasonNumber = 1, Episodes = _episodes };
            Subject.IsSatisfiedBy(_remoteEpisode, seasonSearch).Accepted.Should().BeTrue();
        }
    }
}
