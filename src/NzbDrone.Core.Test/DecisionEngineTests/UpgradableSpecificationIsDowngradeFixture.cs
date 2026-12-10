using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Profiles;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    // IsDowngrade mirrors the import's refusals (quality, revision at equal quality, Custom Format score at equal quality).
    [TestFixture]
    public class UpgradableSpecificationIsDowngradeFixture : CoreTest<UpgradableSpecification>
    {
        private CustomFormat _low;
        private CustomFormat _high;
        private QualityProfile _profile;

        [SetUp]
        public void Setup()
        {
            _low = new CustomFormat("Low") { Id = 1 };
            _high = new CustomFormat("High") { Id = 2 };

            _profile = new QualityProfile
            {
                UpgradeAllowed = true,
                Cutoff = Quality.Bluray1080p.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                FormatItems = new List<ProfileFormatItem>
                {
                    new ProfileFormatItem { Format = _low, Score = 5 },
                    new ProfileFormatItem { Format = _high, Score = 50 }
                }
            };
        }

        private UpgradeableRejectReason Check(QualityModel current, List<CustomFormat> currentFormats, QualityModel next, List<CustomFormat> nextFormats)
        {
            return Subject.IsDowngrade(_profile, current, currentFormats, next, nextFormats);
        }

        private static List<CustomFormat> None()
        {
            return new List<CustomFormat>();
        }

        [Test]
        public void should_report_better_quality_when_the_existing_quality_is_higher()
        {
            Check(new QualityModel(Quality.Bluray1080p), None(), new QualityModel(Quality.WEBDL1080p), None())
                .Should().Be(UpgradeableRejectReason.BetterQuality);
        }

        [Test]
        public void should_accept_equal_quality_and_equal_formats()
        {
            Check(new QualityModel(Quality.WEBDL1080p), new List<CustomFormat> { _low }, new QualityModel(Quality.WEBDL1080p), new List<CustomFormat> { _low })
                .Should().Be(UpgradeableRejectReason.None);
        }

        [Test]
        public void should_accept_a_better_quality_even_with_a_lower_custom_format_score()
        {
            Check(new QualityModel(Quality.WEBDL1080p), new List<CustomFormat> { _high }, new QualityModel(Quality.Bluray1080p), None())
                .Should().Be(UpgradeableRejectReason.None);
        }

        [Test]
        public void should_report_better_revision_when_propers_are_preferred()
        {
            Check(new QualityModel(Quality.WEBDL1080p, new Revision(2)), None(), new QualityModel(Quality.WEBDL1080p), None())
                .Should().Be(UpgradeableRejectReason.BetterRevision);
        }

        [Test]
        public void should_ignore_revision_when_propers_are_not_preferred()
        {
            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.DownloadPropersAndRepacks)
                  .Returns(ProperDownloadTypes.DoNotPrefer);

            Check(new QualityModel(Quality.WEBDL1080p, new Revision(2)), None(), new QualityModel(Quality.WEBDL1080p), None())
                .Should().Be(UpgradeableRejectReason.None);
        }

        [Test]
        public void should_report_custom_format_score_when_the_existing_score_is_higher()
        {
            Check(new QualityModel(Quality.WEBDL1080p), new List<CustomFormat> { _high }, new QualityModel(Quality.WEBDL1080p), new List<CustomFormat> { _low })
                .Should().Be(UpgradeableRejectReason.CustomFormatScore);
        }

        [Test]
        public void should_accept_a_higher_custom_format_score()
        {
            Check(new QualityModel(Quality.WEBDL1080p), new List<CustomFormat> { _low }, new QualityModel(Quality.WEBDL1080p), new List<CustomFormat> { _high })
                .Should().Be(UpgradeableRejectReason.None);
        }

        [Test]
        public void should_not_depend_on_whether_upgrades_are_allowed()
        {
            _profile.UpgradeAllowed = false;

            Check(new QualityModel(Quality.WEBDL1080p), new List<CustomFormat> { _low }, new QualityModel(Quality.WEBDL1080p), new List<CustomFormat> { _low })
                .Should().Be(UpgradeableRejectReason.None);

            Check(new QualityModel(Quality.Bluray1080p), None(), new QualityModel(Quality.WEBDL1080p), None())
                .Should().Be(UpgradeableRejectReason.BetterQuality);
        }
    }
}
