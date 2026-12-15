using FakeItEasy;
using NUnit.Framework;
using Unleash.Communication;
using Unleash.Internal;
using Unleash.Scheduling;
using Yggdrasil;

namespace Unleash.Tests.Scheduling
{
    public class FetchFeatureTogglesTaskTests
    {
        private const string State = @"{ ""version"": 2, ""features"": [] }";

        [Test]
        public async Task Refresh_Started_While_Another_Is_Running_Is_Skipped()
        {
            var fetchInProgress = new TaskCompletionSource<FetchTogglesResult>();
            var apiClient = A.Fake<IUnleashApiClient>();
            A.CallTo(() => apiClient.FetchToggles(A<string>._, A<CancellationToken>._, A<bool>._))
                .ReturnsLazily(() => fetchInProgress.Task);
            var task = new FetchFeatureTogglesTask(BuildConfig(apiClient));

            var firstRefresh = task.ExecuteAsync(CancellationToken.None);
            var overlappingRefresh = task.ExecuteAsync(CancellationToken.None);
            Assert.That(firstRefresh.IsCompleted, Is.False);
            Assert.That(overlappingRefresh.IsCompleted, Is.True);
            fetchInProgress.SetResult(new FetchTogglesResult { HasChanged = true, State = State, Etag = "one" });
            await Task.WhenAll(firstRefresh, overlappingRefresh);

            A.CallTo(() => apiClient.FetchToggles(A<string>._, A<CancellationToken>._, A<bool>._))
                .MustHaveHappenedOnceExactly();
        }

        [Test]
        public async Task Refresh_Runs_Again_After_A_Failed_Refresh()
        {
            var apiClient = A.Fake<IUnleashApiClient>();
            A.CallTo(() => apiClient.FetchToggles(A<string>._, A<CancellationToken>._, A<bool>._))
                .Throws(new HttpRequestException("upstream unavailable")).Once()
                .Then
                .Returns(Task.FromResult(new FetchTogglesResult { HasChanged = true, State = State, Etag = "one" }));
            var task = new FetchFeatureTogglesTask(BuildConfig(apiClient));

            Assert.ThrowsAsync<UnleashException>(() => task.ExecuteAsync(CancellationToken.None));
            await task.ExecuteAsync(CancellationToken.None);

            A.CallTo(() => apiClient.FetchToggles(A<string>._, A<CancellationToken>._, A<bool>._))
                .MustHaveHappenedTwiceExactly();
            Assert.That(task.Etag, Is.EqualTo("one"));
        }

        private static UnleashConfig BuildConfig(IUnleashApiClient apiClient)
        {
            return new UnleashConfig
            {
                Engine = new YggdrasilEngine(),
                EventConfig = new EventCallbackConfig(),
                BackupManager = new NoOpBackupManager(),
                ApiClient = apiClient,
            };
        }
    }
}
