using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    // UpgradeAllowedSpecification is deliberately not gap-aware: a profile that forbids upgrades must still refuse a
    // release that is better than a file it covers, gap or not. It passes an equal release, which is all a gap fill needs.
    [TestFixture]
    public class GapFillingUpgradeAllowedSpecificationFixture : CoreTest<UpgradeAllowedSpecification>
    {
        private CustomFormat _format;
        private QualityProfile _profile;
        private List<CustomFormat> _existingFormats;
        private RemoteEpisode _remoteEpisode;

        [SetUp]
        public void Setup()
        {
            Mocker.Resolve<UpgradableSpecification>();

            _format = new CustomFormat("Ukrainian") { Id = 1 };

            _profile = new QualityProfile
            {
                UpgradeAllowed = false,
                Cutoff = Quality.WEBDL1080p.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                FormatItems = new List<ProfileFormatItem> { new ProfileFormatItem { Format = _format, Score = 5 } }
            };

            _existingFormats = new List<CustomFormat> { _format };

            Mocker.GetMock<ICustomFormatCalculationService>()
                  .Setup(x => x.ParseCustomFormat(It.IsAny<EpisodeFile>(), It.IsAny<Series>()))
                  .Returns(() => _existingFormats);

            var existing = new Episode
            {
                Id = 1,
                Monitored = true,
                EpisodeFileId = 11,
                EpisodeFile = new EpisodeFile { Quality = new QualityModel(Quality.WEBDL1080p) }
            };

            var missing = new Episode { Id = 2, Monitored = true, EpisodeFileId = 0 };

            _remoteEpisode = new RemoteEpisode
            {
                Series = new Series { QualityProfile = _profile },
                Episodes = new List<Episode> { existing, missing },
                ParsedEpisodeInfo = new ParsedEpisodeInfo { Quality = new QualityModel(Quality.WEBDL1080p) },
                CustomFormats = new List<CustomFormat> { _format }
            };
        }

        [Test]
        public void should_pass_an_equal_release_that_fills_a_gap_when_upgrades_are_not_allowed()
        {
            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_a_better_quality_release_that_fills_a_gap_when_upgrades_are_not_allowed()
        {
            _remoteEpisode.ParsedEpisodeInfo.Quality = new QualityModel(Quality.Bluray1080p);

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.QualityUpgradesDisabled);
        }

        [Test]
        public void should_reject_a_better_custom_format_release_that_fills_a_gap_when_upgrades_are_not_allowed()
        {
            _existingFormats = new List<CustomFormat>();

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.QualityUpgradesDisabled);
        }

        [Test]
        public void should_pass_a_better_release_that_fills_a_gap_when_upgrades_are_allowed()
        {
            _profile.UpgradeAllowed = true;
            _remoteEpisode.ParsedEpisodeInfo.Quality = new QualityModel(Quality.Bluray1080p);

            Subject.IsSatisfiedBy(_remoteEpisode, null).Accepted.Should().BeTrue();
        }
    }
}
