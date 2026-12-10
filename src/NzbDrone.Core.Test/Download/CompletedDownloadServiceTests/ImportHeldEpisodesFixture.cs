using System;
using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.History;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.EpisodeImport;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Download.CompletedDownloadServiceTests
{
    // A cumulative pack (E01-09) grabbed to fill E07-09. The library already holds E01-06; when the pack's copies of
    // those are worse the import refuses them as "not an upgrade". The download is done once E07-09 are in.
    [TestFixture]
    public class ImportHeldEpisodesFixture : CoreTest<CompletedDownloadService>
    {
        private TrackedDownload _trackedDownload;
        private List<Episode> _episodes;

        [SetUp]
        public void Setup()
        {
            _episodes = Enumerable.Range(1, 9)
                                  .Select(i => new Episode { Id = i, SeasonNumber = 1, EpisodeNumber = i, EpisodeFileId = i <= 6 ? 100 + i : 0, AirDateUtc = DateTime.UtcNow.AddDays(-30) })
                                  .ToList();

            var completed = Builder<DownloadClientItem>.CreateNew()
                                                    .With(h => h.Status = DownloadItemStatus.Completed)
                                                    .With(h => h.OutputPath = new OsPath(@"C:\DropFolder\MyDownload".AsOsAgnostic()))
                                                    .With(h => h.Title = "Witch.S01E01-09")
                                                    .With(h => h.DownloadId = "pack")
                                                    .Build();

            var remoteEpisode = new RemoteEpisode
            {
                Series = new Series { Id = 1 },
                Episodes = _episodes.ToList()
            };

            _trackedDownload = Builder<TrackedDownload>.CreateNew()
                    .With(c => c.State = TrackedDownloadState.Downloading)
                    .With(c => c.DownloadItem = completed)
                    .With(c => c.RemoteEpisode = remoteEpisode)
                    .Build();

            Mocker.GetMock<IProvideImportItemService>()
                  .Setup(s => s.ProvideImportItem(It.IsAny<DownloadClientItem>(), It.IsAny<DownloadClientItem>()))
                  .Returns<DownloadClientItem, DownloadClientItem>((i, p) => i);

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.FindByDownloadId(It.IsAny<string>()))
                  .Returns(new List<EpisodeHistory>());

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodes(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<Episode>());
        }

        private Episode EpisodeOf(int number)
        {
            return _episodes[number - 1];
        }

        private LocalEpisode LocalFile(params int[] numbers)
        {
            return new LocalEpisode
            {
                Path = $@"C:\TestPath\Witch.S01E{numbers[0]:00}.mkv",
                Episodes = numbers.Select(EpisodeOf).ToList()
            };
        }

        private IEnumerable<ImportResult> Imported(int first, int last)
        {
            return Enumerable.Range(first, last - first + 1)
                             .Select(n => new ImportResult(new ImportDecision(LocalFile(n)), new EpisodeFile { Id = 200 + n }));
        }

        private ImportResult RefusedFile(ImportRejectionReason reason, params int[] numbers)
        {
            return new ImportResult(new ImportDecision(LocalFile(numbers), new ImportRejection(reason, "Refused")), "Refused");
        }

        private IEnumerable<ImportResult> Refused(ImportRejectionReason reason, int first, int last)
        {
            return Enumerable.Range(first, last - first + 1).Select(n => RefusedFile(reason, n));
        }

        private IEnumerable<ImportResult> NotAnUpgrade(int first, int last)
        {
            return Refused(ImportRejectionReason.NotQualityUpgrade, first, last);
        }

        private void GivenImportResults(IEnumerable<ImportResult> results)
        {
            Mocker.GetMock<IDownloadedEpisodesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Series>(), It.IsAny<DownloadClientItem>()))
                  .Returns(results.ToList());
        }

        private void GivenHistory(IEnumerable<EpisodeHistory> history)
        {
            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.FindByDownloadId(It.IsAny<string>()))
                  .Returns(history.ToList());
        }

        private static EpisodeHistory Event(int episodeId, EpisodeHistoryEventType type, int minutesAgo)
        {
            return new EpisodeHistory
            {
                EpisodeId = episodeId,
                EventType = type,
                Date = DateTime.UtcNow.AddMinutes(-minutesAgo),
                DownloadId = "pack"
            };
        }

        private IEnumerable<EpisodeHistory> GrabbedAll()
        {
            return _episodes.Select(e => Event(e.Id, EpisodeHistoryEventType.Grabbed, 60));
        }

        private void AssertImported(int expectedFiles)
        {
            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.Is<DownloadCompletedEvent>(e => e.EpisodeFiles.Count == expectedFiles)), Times.Once());

            _trackedDownload.State.Should().Be(TrackedDownloadState.Imported);
        }

        private void AssertBlocked()
        {
            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<DownloadCompletedEvent>()), Times.Never());

            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportBlocked);
        }

        [TestCase(ImportRejectionReason.NotQualityUpgrade)]
        [TestCase(ImportRejectionReason.NotRevisionUpgrade)]
        [TestCase(ImportRejectionReason.NotCustomFormatUpgrade)]
        public void should_mark_as_imported_when_missing_episodes_were_imported_and_the_rest_are_not_an_upgrade(ImportRejectionReason reason)
        {
            GivenImportResults(Refused(reason, 1, 6).Concat(Imported(7, 9)));

            Subject.Import(_trackedDownload);

            AssertImported(3);
        }

        [Test]
        public void should_mark_as_imported_on_the_retry_pass_when_missing_episodes_are_already_imported_in_history()
        {
            // The first pass imported E07-09; this pass only sees them as already imported.
            var importedBefore = Enumerable.Range(7, 3).Select(n => Event(n, EpisodeHistoryEventType.DownloadFolderImported, 30));

            GivenHistory(GrabbedAll().Concat(importedBefore));

            GivenImportResults(NotAnUpgrade(1, 6).Concat(Refused(ImportRejectionReason.EpisodeAlreadyImported, 7, 9)));

            // Nothing was imported in this pass, so the event carries the library files of E07-09 (never an empty list:
            // the notification handler takes the first path of the list).
            var importedEpisodes = Enumerable.Range(7, 3).Select(n => new Episode { Id = n, EpisodeFileId = 200 + n }).ToList();

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodes(It.Is<IEnumerable<int>>(ids => ids.OrderBy(i => i).SequenceEqual(new[] { 7, 8, 9 }))))
                  .Returns(importedEpisodes);

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFiles(It.Is<IEnumerable<int>>(ids => ids.OrderBy(i => i).SequenceEqual(new[] { 207, 208, 209 }))))
                  .Returns(Enumerable.Range(7, 3).Select(n => new EpisodeFile { Id = 200 + n }).ToList());

            Subject.Import(_trackedDownload);

            AssertImported(3);
        }

        [Test]
        public void should_not_mark_as_imported_on_the_retry_pass_when_a_missing_episode_is_not_imported_in_history()
        {
            var importedBefore = Enumerable.Range(7, 2).Select(n => Event(n, EpisodeHistoryEventType.DownloadFolderImported, 30));

            GivenHistory(GrabbedAll().Concat(importedBefore));

            var results = NotAnUpgrade(1, 6)
                .Concat(Refused(ImportRejectionReason.EpisodeAlreadyImported, 7, 8))
                .Append(RefusedFile(ImportRejectionReason.Sample, 9));

            GivenImportResults(results);

            Subject.Import(_trackedDownload);

            AssertBlocked();
        }

        [Test]
        public void should_not_mark_as_imported_when_a_missing_episode_was_not_imported()
        {
            GivenImportResults(NotAnUpgrade(1, 6).Concat(Imported(7, 8)));

            Subject.Import(_trackedDownload);

            AssertBlocked();
        }

        [Test]
        public void should_not_mark_as_imported_when_nothing_was_imported()
        {
            GivenImportResults(NotAnUpgrade(1, 9));

            Subject.Import(_trackedDownload);

            AssertBlocked();
        }

        [Test]
        public void should_not_mark_as_imported_when_a_refused_file_has_another_reason_as_well()
        {
            var refusedTwice = new ImportResult(
                new ImportDecision(LocalFile(6), new ImportRejection(ImportRejectionReason.NotQualityUpgrade, "Refused"), new ImportRejection(ImportRejectionReason.Sample, "Sample")),
                "Refused",
                "Sample");

            GivenImportResults(NotAnUpgrade(1, 5).Append(refusedTwice).Concat(Imported(7, 9)));

            Subject.Import(_trackedDownload);

            AssertBlocked();
        }

        [Test]
        public void should_not_mark_as_imported_when_a_refused_file_also_covers_a_missing_episode()
        {
            // One double-episode file for E06+E07: E06 has a file, E07 does not, so refusing it leaves E07 missing.
            var results = NotAnUpgrade(1, 5)
                .Append(RefusedFile(ImportRejectionReason.NotQualityUpgrade, 6, 7))
                .Concat(Imported(8, 9));

            GivenImportResults(results);

            Subject.Import(_trackedDownload);

            AssertBlocked();
        }

        [Test]
        public void should_mark_as_imported_when_the_imported_gap_is_followed_by_episodes_that_have_not_aired()
        {
            // The pack is titled E01-09 but E08-09 have not aired: the torrent holds E01-07 only.
            EpisodeOf(8).AirDateUtc = DateTime.UtcNow.AddDays(3);
            EpisodeOf(9).AirDateUtc = DateTime.UtcNow.AddDays(10);

            GivenImportResults(NotAnUpgrade(1, 6).Concat(Imported(7, 7)));

            Subject.Import(_trackedDownload);

            AssertImported(1);
        }

        [Test]
        public void should_mark_as_imported_when_the_unaired_episodes_have_no_air_date()
        {
            EpisodeOf(8).AirDateUtc = null;
            EpisodeOf(9).AirDateUtc = null;

            GivenImportResults(NotAnUpgrade(1, 6).Concat(Imported(7, 7)));

            Subject.Import(_trackedDownload);

            AssertImported(1);
        }

        [Test]
        public void should_not_mark_as_imported_when_the_file_of_an_unaired_episode_was_refused()
        {
            // The torrent does hold a file for E08 (unaired or TBA), but it was refused for a real reason:
            // being unaired must not excuse it.
            EpisodeOf(8).AirDateUtc = null;
            EpisodeOf(9).AirDateUtc = DateTime.UtcNow.AddDays(3);

            GivenImportResults(NotAnUpgrade(1, 6).Concat(Imported(7, 7)).Concat(Refused(ImportRejectionReason.Sample, 8, 8)));

            Subject.Import(_trackedDownload);

            AssertBlocked();
        }

        [Test]
        public void should_not_mark_as_imported_when_a_missing_episode_has_aired_even_if_a_later_one_has_not()
        {
            // E08 aired and the torrent lacked it: only E09 is excused.
            EpisodeOf(9).AirDateUtc = DateTime.UtcNow.AddDays(3);

            GivenImportResults(NotAnUpgrade(1, 6).Concat(Imported(7, 7)));

            Subject.Import(_trackedDownload);

            AssertBlocked();
        }

        [Test]
        public void should_not_mark_as_imported_when_only_unaired_episodes_are_left_but_nothing_was_imported()
        {
            EpisodeOf(7).AirDateUtc = DateTime.UtcNow.AddDays(1);
            EpisodeOf(8).AirDateUtc = DateTime.UtcNow.AddDays(2);
            EpisodeOf(9).AirDateUtc = DateTime.UtcNow.AddDays(3);

            GivenImportResults(NotAnUpgrade(1, 6));

            Subject.Import(_trackedDownload);

            AssertBlocked();
        }

        [Test]
        public void should_not_count_a_refused_file_that_has_no_episodes()
        {
            var unmatched = new ImportResult(
                new ImportDecision(new LocalEpisode { Path = @"C:\TestPath\Extra.mkv" }, new ImportRejection(ImportRejectionReason.NotQualityUpgrade, "Refused")),
                "Refused");

            GivenImportResults(Imported(7, 9).Append(unmatched));

            Subject.Import(_trackedDownload);

            AssertBlocked();
        }
    }
}
