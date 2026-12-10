using NUnit.Framework;
using ResortEmpire.Vip;
using ResortEmpire.Waves;
using UnityEditor;

namespace ResortEmpire.Tests
{
    [Category("Vip")]
    public sealed class VipTests
    {
        [TestCase(0, 1, VipReview.Bad, 2000, false)]
        [TestCase(2499, 1, VipReview.Bad, 2000, false)]
        [TestCase(2500, 2, VipReview.Bad, 2000, false)]
        [TestCase(4999, 2, VipReview.Bad, 2000, false)]
        [TestCase(5000, 3, VipReview.Bad, 2000, false)]
        [TestCase(6999, 3, VipReview.Bad, 2000, false)]
        [TestCase(7000, 4, VipReview.Neutral, 2500, false)]
        [TestCase(8999, 4, VipReview.Neutral, 2500, false)]
        [TestCase(9000, 5, VipReview.Good, 3000, false)]
        [TestCase(9999, 5, VipReview.Good, 3000, false)]
        [TestCase(10000, 5, VipReview.Good, 3000, true)]
        public void UsesUnroundedThresholds(int qualityHundredths, int stars, VipReview review, long coins, bool perfect)
        {
            VipResult result = VipResult.Calculate(new[] { qualityHundredths / 100m }, 2500);

            Assert.That(result.Stars, Is.EqualTo(stars));
            Assert.That(result.Review, Is.EqualTo(review));
            Assert.That(result.Coins, Is.EqualTo(coins));
            Assert.That(result.IsPerfectStay, Is.EqualTo(perfect));
        }


        [Test]
        public void AveragesEveryRequiredRequestIncludingUnfinishedRequests()
        {
            VipResult neutral = VipResult.Calculate(new[] { 100m, 100m, 50m }, 2500);
            VipResult bad = VipResult.Calculate(new[] { 100m, 100m, 0m }, 2500);

            Assert.That(neutral.Satisfaction, Is.EqualTo(250m / 3m));
            Assert.That(neutral.Review, Is.EqualTo(VipReview.Neutral));
            Assert.That(bad.Satisfaction, Is.EqualTo(200m / 3m));
            Assert.That(bad.Review, Is.EqualTo(VipReview.Bad));
        }


        [Test]
        public void OfferCanBeDeferredThenDeclinedAndRequiresNewSuccessfulWaves()
        {
            var visit = new VipVisit(2, 90f, 2500);

            visit.RecordSuccessfulWave();
            Assert.That(visit.HasOffer, Is.False);
            visit.RecordSuccessfulWave();
            Assert.That(visit.State, Is.EqualTo(VipVisitState.Offered));
            Assert.That(visit.MinimumCoins, Is.EqualTo(2000L));
            Assert.That(visit.MaximumCoins, Is.EqualTo(3000L));
            Assert.That(visit.TryDefer(), Is.True);
            visit.AdvanceTime(500f);
            Assert.That(visit.State, Is.EqualTo(VipVisitState.Deferred));
            Assert.That(visit.TryDecline(), Is.True);
            Assert.That(visit.Result, Is.Null);
            visit.RecordSuccessfulWave();
            Assert.That(visit.HasOffer, Is.False);
            visit.RecordSuccessfulWave();
            Assert.That(visit.HasOffer, Is.True);
        }


        [TestCase(true)]
        [TestCase(false)]
        public void DeferredOfferCanBeAcceptedAndVisitFinishesOnce(bool manual)
        {
            var visit = new VipVisit(1, 10f, 2500);
            visit.RecordSuccessfulWave();
            Assert.That(visit.TryDefer(), Is.True);
            Assert.That(visit.TryAccept(), Is.True);
            Assert.That(visit.TryAccept(), Is.False);
            visit.AdvanceTime(0f);
            Assert.That(visit.RemainingSeconds, Is.EqualTo(10f));
            visit.AdvanceTime(5f);
            Assert.That(visit.RemainingSeconds, Is.EqualTo(5f));

            if (manual)
                Assert.That(visit.TryFinish(), Is.True);
            else
                visit.AdvanceTime(5f);

            Assert.That(visit.State, Is.EqualTo(VipVisitState.Completed));
            Assert.That(visit.Result.Value.Coins, Is.EqualTo(2000L));
            Assert.That(visit.TryFinish(), Is.False);
            visit.AdvanceTime(10f);
            Assert.That(visit.Result.Value.Coins, Is.EqualTo(2000L));
        }


        [Test]
        public void VisitUsesWaveSpeedAndKeepsRunningWhenTheWaveEnds()
        {
            WaveCatalog catalog = AssetDatabase.LoadAssetAtPath<WaveCatalog>("Assets/Data/Waves/PrototypeWaves.asset");
            var wave = new WaveController(catalog);
            var visit = new VipVisit(1, 10f, 2500);
            visit.RecordSuccessfulWave();
            Assert.That(visit.TryAccept(), Is.True);
            Assert.That(wave.TryStartWave(), Is.True);
            Assert.That(wave.TrySetSpeed(5), Is.True);
            wave.AdvanceTime(1f);
            visit.AdvanceTime(wave.SimulationDeltaSeconds);
            Assert.That(visit.RemainingSeconds, Is.EqualTo(5f));

            Assert.That(wave.TryPause(), Is.True);
            wave.AdvanceTime(2f);
            visit.AdvanceTime(wave.SimulationDeltaSeconds);
            Assert.That(visit.RemainingSeconds, Is.EqualTo(5f));

            Assert.That(wave.TryResume(), Is.True);
            Assert.That(wave.TryReportProgress(new WaveProgress(wave.CurrentWaveNumber, true, 0)), Is.True);
            Assert.That(wave.State, Is.EqualTo(WaveState.WaveComplete));
            wave.AdvanceTime(1f);
            visit.AdvanceTime(wave.SimulationDeltaSeconds);
            Assert.That(visit.State, Is.EqualTo(VipVisitState.Active));
            Assert.That(visit.RemainingSeconds, Is.EqualTo(4f));
        }


        [Test]
        public void WaveResultsPauseDoesNotConsumeVisitTime()
        {
            var visit = new VipVisit(1, 10f, 2500);
            visit.RecordSuccessfulWave();
            Assert.That(visit.TryAccept(), Is.True);

            visit.SetPaused(true);
            visit.AdvanceTime(30f);
            Assert.That(visit.State, Is.EqualTo(VipVisitState.Active));
            Assert.That(visit.RemainingSeconds, Is.EqualTo(10f));

            visit.SetPaused(false);
            visit.AdvanceTime(1f);
            Assert.That(visit.RemainingSeconds, Is.EqualTo(9f));
        }
    }
}
