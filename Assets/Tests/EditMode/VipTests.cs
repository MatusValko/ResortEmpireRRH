using NUnit.Framework;
using ResortEmpire.Economy;
using ResortEmpire.Services;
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
            Assert.That(visit.MaximumCoins, Is.EqualTo(3150L));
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
            Assert.That(visit.TryAccept(_ => true), Is.True);
            Assert.That(visit.TryAccept(_ => true), Is.False);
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
            Assert.That(visit.TryAccept(_ => true), Is.True);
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
            Assert.That(visit.TryAccept(_ => true), Is.True);
            VipRequest drinks = visit.Requests[1];
            Assert.That(visit.TryStart(drinks), Is.True);

            visit.SetPaused(true);
            visit.AdvanceTime(30f);
            Assert.That(visit.State, Is.EqualTo(VipVisitState.Active));
            Assert.That(visit.RemainingSeconds, Is.EqualTo(10f));
            Assert.That(drinks.RemainingSeconds, Is.EqualTo(12f));

            visit.SetPaused(false);
            visit.AdvanceTime(1f);
            Assert.That(visit.RemainingSeconds, Is.EqualTo(9f));
            Assert.That(drinks.RemainingSeconds, Is.EqualTo(11f));
        }


        [TestCase(false)]
        [TestCase(true)]
        public void PerfectStayNeedsOnlyRequiredRequestsAndBonusIsSeparate(bool serveBonus)
        {
            var visit = new VipVisit(1, 90f, 2500);
            var coins = new CoinWallet(30);
            visit.RecordSuccessfulWave();
            Assert.That(visit.TryAccept(_ => true), Is.True);
            Assert.That(visit.Requests[0].State, Is.EqualTo(VipRequestState.Ready));
            Assert.That(visit.TryFix(visit.Requests[0], coins), Is.False);
            Assert.That(visit.Materials, Is.EqualTo(1));
            Assert.That(coins.Balance, Is.EqualTo(30L));
            if (serveBonus)
                Assert.That(visit.TryFix(visit.Requests[2], coins), Is.True);

            visit.ServeAll();
            Assert.That(visit.Materials, Is.Zero);
            visit.AdvanceTime(16f);
            Assert.That(visit.AllRequiredCompleted, Is.True);
            Assert.That(visit.TryFinish(), Is.True);

            VipResult result = visit.Result.Value;
            Assert.That(result.IsPerfectStay, Is.True);
            Assert.That(result.Review, Is.EqualTo(VipReview.Good));
            Assert.That(result.Coins, Is.EqualTo(3000L));
            Assert.That(result.BonusCoins, Is.EqualTo(serveBonus ? 150 : 0));
            Assert.That(coins.Balance, Is.EqualTo(serveBonus ? 0L : 30L));
        }


        [Test]
        public void MaterialsAreReservedForRequiredRequestsAndSpentOnlyWhenServiceStarts()
        {
            var visit = new VipVisit(1, 90f, 2500);
            var coins = new CoinWallet(60);
            visit.RecordSuccessfulWave();
            VipRequest food = visit.Requests[0];
            VipRequest bonus = visit.Requests[2];
            Assert.That(food.State, Is.EqualTo(VipRequestState.Ready));
            Assert.That(bonus.State, Is.EqualTo(VipRequestState.Missing));
            Assert.That(visit.TryAccept(_ => true), Is.True);
            Assert.That(visit.TryStart(bonus), Is.False);
            Assert.That(visit.TryFix(food, coins), Is.False);
            Assert.That(visit.Materials, Is.EqualTo(1));

            Assert.That(visit.TryFix(bonus, coins), Is.True);
            Assert.That(visit.TryFix(bonus, coins), Is.False);
            Assert.That(visit.Materials, Is.EqualTo(2));
            Assert.That(coins.Balance, Is.EqualTo(30L));
            Assert.That(visit.TryStart(bonus), Is.True);
            Assert.That(food.State, Is.EqualTo(VipRequestState.Ready));
            Assert.That(visit.Materials, Is.EqualTo(1));
            Assert.That(visit.TryStart(food), Is.True);
            Assert.That(visit.TryStart(food), Is.False);
            Assert.That(visit.Materials, Is.Zero);
        }


        [Test]
        public void MissingMaterialsCanBeSkippedAndOnlyCompletedWorkAtTheDeadlineCounts()
        {
            var visit = new VipVisit(1, 12f, 2500, startingMaterials: 0);
            visit.RecordSuccessfulWave();
            Assert.That(visit.TryAccept(_ => true), Is.True);
            Assert.That(visit.TryFix(visit.Requests[0], new CoinWallet(0)), Is.False);
            visit.ServeAll();
            visit.AdvanceTime(60f);

            Assert.That(visit.Requests[0].State, Is.EqualTo(VipRequestState.Missing));
            Assert.That(visit.Requests[1].State, Is.EqualTo(VipRequestState.Completed));
            Assert.That(visit.State, Is.EqualTo(VipVisitState.Completed));
            Assert.That(visit.Result.Value.Satisfaction, Is.EqualTo(50m));
            Assert.That(visit.Result.Value.Review, Is.EqualTo(VipReview.Bad));
        }


        [Test]
        public void RequestCannotCompleteAfterVisitDeadlineEvenInALargeFrame()
        {
            var visit = new VipVisit(1, 11f, 2500);
            visit.RecordSuccessfulWave();
            Assert.That(visit.TryAccept(_ => true), Is.True);
            visit.ServeAll();
            visit.AdvanceTime(60f);

            Assert.That(visit.Result.Value.Satisfaction, Is.Zero);
            Assert.That(visit.Result.Value.BonusCoins, Is.Zero);
        }


        [TestCase(true, false)]
        [TestCase(false, true)]
        public void MissingReadinessCapsQualityAndEnergyModesApplyOnce(bool buildingReady, bool chefReady)
        {
            var visit = new VipVisit(1, 90f, 2500, chefAvailable: chefReady);
            var energy = new CoinWallet(9);
            visit.RecordSuccessfulWave();
            Assert.That(visit.TryAccept(service => service != ServiceType.Food || buildingReady), Is.True);
            VipRequest food = visit.Requests[0];
            Assert.That(food.IsMissingBuilding, Is.EqualTo(!buildingReady));
            Assert.That(food.IsMissingStaff, Is.EqualTo(!chefReady));
            Assert.That(food.QualityCap, Is.EqualTo(60));
            Assert.That(visit.TryBoost(food, new CoinWallet(0)), Is.False);
            Assert.That(food.QualityCap, Is.EqualTo(60));
            Assert.That(visit.TryBoost(food, energy), Is.True);
            Assert.That(food.QualityCap, Is.EqualTo(80));
            Assert.That(visit.TryBoost(food, energy), Is.False);
            Assert.That(visit.TryStart(food), Is.True);
            Assert.That(food.RemainingSeconds, Is.EqualTo(14f));
            Assert.That(visit.TryBoost(food, energy), Is.True);
            Assert.That(visit.TryBoost(food, energy), Is.False);
            Assert.That(energy.Balance, Is.EqualTo(3L));
            visit.AdvanceTime(7f);
            Assert.That(food.CompletedQuality, Is.EqualTo(80));
            Assert.That(visit.TryBoost(food, energy), Is.False);
        }


        [Test]
        public void VisitUsesConfiguredRequestDurationsAndEnergyParameters()
        {
            VipVisitSettings settings = UnityEngine.ScriptableObject.CreateInstance<VipVisitSettings>();
            try
            {
                var asset = new SerializedObject(settings);
                asset.FindProperty("ChefAvailable").boolValue = false;
                SerializedProperty tuning = asset.FindProperty("RequestTuning");
                tuning.FindPropertyRelative("RestaurantDurationSeconds").floatValue = 24f;
                tuning.FindPropertyRelative("BeachBarDurationSeconds").floatValue = 10f;
                tuning.FindPropertyRelative("PoolBonusDurationSeconds").floatValue = 20f;
                tuning.FindPropertyRelative("MissingReadinessQualityCap").intValue = 40;
                tuning.FindPropertyRelative("QualityBoostPoints").intValue = 15;
                tuning.FindPropertyRelative("SpeedUpReductionPercent").intValue = 25;
                tuning.FindPropertyRelative("BoostEnergyCost").intValue = 2;
                asset.ApplyModifiedPropertiesWithoutUndo();

                VipVisit visit = settings.CreateVisit();
                for (int i = 0; i < 3; i++)
                    visit.RecordSuccessfulWave();
                Assert.That(visit.TryAccept(_ => true), Is.True);
                var energy = new CoinWallet(4);
                VipRequest food = visit.Requests[0];
                Assert.That(food.QualityCap, Is.EqualTo(40));
                Assert.That(visit.TryBoost(food, energy), Is.True);
                Assert.That(food.QualityCap, Is.EqualTo(55));
                Assert.That(visit.TryFix(visit.Requests[2], new CoinWallet(30)), Is.True);
                visit.ServeAll();
                Assert.That(food.RemainingSeconds, Is.EqualTo(24f));
                Assert.That(visit.Requests[1].RemainingSeconds, Is.EqualTo(10f));
                Assert.That(visit.Requests[2].RemainingSeconds, Is.EqualTo(20f));
                Assert.That(visit.TryBoost(food, energy), Is.True);
                Assert.That(energy.Balance, Is.Zero);
                Assert.That(food.RemainingSeconds, Is.EqualTo(18f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }


        [Test]
        public void ClaimAddsFrozenBaseAndBothBonusesInOneTransaction()
        {
            var visit = new VipVisit(1, 90f, 2500, startingMaterials: 2, perfectStayBonusCoins: 75);
            var wallet = new CoinWallet(10);
            Assert.That(visit.TryClaimReward(wallet), Is.False);
            visit.RecordSuccessfulWave();
            Assert.That(visit.TryAccept(_ => true), Is.True);
            visit.ServeAll();
            visit.AdvanceTime(16f);
            Assert.That(visit.TryFinish(), Is.True);

            VipResult result = visit.Result.Value;
            Assert.That(result.PerfectStayBonusCoins, Is.EqualTo(75));
            Assert.That(result.BonusCoins, Is.EqualTo(150));
            Assert.That(visit.MaximumCoins, Is.EqualTo(3225L));
            Assert.That(result.TotalCoins, Is.EqualTo(visit.MaximumCoins));
            Assert.That(wallet.Balance, Is.EqualTo(10L));

            int credits = 0;
            wallet.BalanceChanged += _ =>
            {
                credits++;
                visit.RecordSuccessfulWave();
                Assert.That(visit.TryClaimReward(wallet), Is.False);
                Assert.That(visit.State, Is.EqualTo(VipVisitState.Completed));
            };
            Assert.That(visit.TryClaimReward(wallet), Is.True);
            Assert.That(visit.RewardClaimed, Is.True);
            Assert.That(visit.TryClaimReward(wallet), Is.False);
            Assert.That(wallet.Balance, Is.EqualTo(3235L));
            Assert.That(credits, Is.EqualTo(1));
        }


        [Test]
        public void FullWalletLeavesTheResultAvailableForRetry()
        {
            var visit = new VipVisit(1, 90f, 2500, perfectStayBonusCoins: 75);
            var wallet = new CoinWallet(long.MaxValue - 1999L);
            visit.RecordSuccessfulWave();
            Assert.That(visit.TryAccept(_ => true), Is.True);
            Assert.That(visit.TryFinish(), Is.True);
            Assert.That(visit.Result.Value.PerfectStayBonusCoins, Is.Zero);
            Assert.That(visit.Result.Value.TotalCoins, Is.EqualTo(2000L));

            Assert.That(visit.TryClaimReward(wallet), Is.False);
            Assert.That(visit.RewardClaimed, Is.False);
            Assert.That(wallet.Balance, Is.EqualTo(long.MaxValue - 1999L));

            Assert.That(wallet.TrySpend(1), Is.True);
            Assert.That(visit.TryClaimReward(wallet), Is.True);
            Assert.That(visit.RewardClaimed, Is.True);
            Assert.That(wallet.Balance, Is.EqualTo(long.MaxValue));
        }


        [Test]
        public void ZeroCoinResultCanBeClaimedOnce()
        {
            var visit = new VipVisit(1, 90f, 0);
            var wallet = new CoinWallet(10);
            visit.RecordSuccessfulWave();
            Assert.That(visit.TryAccept(_ => true), Is.True);
            Assert.That(visit.TryFinish(), Is.True);

            Assert.That(visit.TryClaimReward(wallet), Is.True);
            Assert.That(visit.TryClaimReward(wallet), Is.False);
            Assert.That(wallet.Balance, Is.EqualTo(10L));
        }


        [Test]
        public void NextVisitResetsRequestsAndClaimsASeparateRewardAfterNewSuccessfulWaves()
        {
            var visit = new VipVisit(2, 90f, 2500);
            var energy = new CoinWallet(12);
            var coins = new CoinWallet(0);
            visit.RecordSuccessfulWave();
            Assert.That(visit.HasOffer, Is.False);
            visit.RecordSuccessfulWave();
            Assert.That(visit.TryAccept(service => service != ServiceType.Food), Is.True);

            VipRequest food = visit.Requests[0];
            Assert.That(visit.TryBoost(food, energy), Is.True);
            Assert.That(visit.TryStart(food), Is.True);
            Assert.That(visit.TryBoost(food, energy), Is.True);
            visit.RecordSuccessfulWave();
            visit.AdvanceTime(7f);
            Assert.That(food.CompletedQuality, Is.EqualTo(80));
            Assert.That(visit.TryFinish(), Is.True);
            var firstResult = visit.Result.Value;
            visit.RecordSuccessfulWave();
            Assert.That(visit.Result.Value.TotalCoins, Is.EqualTo(firstResult.TotalCoins));
            Assert.That(visit.TryClaimReward(coins), Is.True);

            visit.RecordSuccessfulWave();
            Assert.That(visit.HasOffer, Is.False);
            Assert.That(visit.TryClaimReward(coins), Is.False);
            visit.RecordSuccessfulWave();
            Assert.That(visit.HasOffer, Is.True);
            Assert.That(visit.Result, Is.Null);
            Assert.That(visit.RewardClaimed, Is.False);
            Assert.That(visit.Materials, Is.EqualTo(1));
            Assert.That(visit.Requests[0], Is.SameAs(food));
            Assert.That(food.State, Is.EqualTo(VipRequestState.Ready));
            Assert.That(food.RemainingSeconds, Is.Zero);
            Assert.That(food.CompletedQuality, Is.Zero);
            Assert.That(visit.TryClaimReward(coins), Is.False);

            Assert.That(visit.TryAccept(service => service != ServiceType.Food), Is.True);
            Assert.That(visit.RemainingSeconds, Is.EqualTo(90f));
            Assert.That(visit.TryBoost(food, energy), Is.True);
            visit.ServeAll();
            Assert.That(visit.TryBoost(food, energy), Is.True);
            visit.AdvanceTime(16f);
            Assert.That(visit.TryFinish(), Is.True);
            long secondReward = visit.Result.Value.TotalCoins;
            Assert.That(secondReward, Is.GreaterThan(firstResult.TotalCoins));
            Assert.That(visit.TryClaimReward(coins), Is.True);
            Assert.That(visit.TryClaimReward(coins), Is.False);
            Assert.That(coins.Balance, Is.EqualTo(firstResult.TotalCoins + secondReward));
        }


        [Test]
        public void RegistryDistinguishesUnregisteredLockedAndAvailableFacilities()
        {
            var root = new UnityEngine.GameObject("VIP Test Registry");
            try
            {
                var registry = root.AddComponent<VipServiceRegistry>();
                var building = new UnityEngine.GameObject("VIP Test Facility");
                building.transform.SetParent(root.transform);
                var facility = building.AddComponent<VipFacility>();
                var serializedFacility = new SerializedObject(facility);
                serializedFacility.FindProperty("Service").intValue = (int)ServiceType.Relax;
                serializedFacility.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(registry.IsRegistered(ServiceType.Relax), Is.False);
                Assert.That(registry.IsAvailable(ServiceType.Relax), Is.False);

                var serializedRegistry = new SerializedObject(registry);
                SerializedProperty facilities = serializedRegistry.FindProperty("Facilities");
                facilities.arraySize = 2;
                facilities.GetArrayElementAtIndex(1).objectReferenceValue = facility;
                serializedRegistry.ApplyModifiedPropertiesWithoutUndo();

                Assert.That(registry.IsRegistered(ServiceType.Relax), Is.True);
                Assert.That(registry.IsAvailable(ServiceType.Relax), Is.False);
                facility.SetUnlocked(true);
                Assert.That(registry.IsAvailable(ServiceType.Relax), Is.True);
                Assert.That(registry.IsAvailable(ServiceType.OceanView), Is.False);
                building.SetActive(false);
                Assert.That(registry.IsRegistered(ServiceType.Relax), Is.True);
                Assert.That(registry.IsAvailable(ServiceType.Relax), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }


        [Test]
        public void FacilityRequestIsOmittedUntilRegisteredAndCanBeUnlockedByReputation()
        {
            VipDefinition source = AssetDatabase.LoadAssetAtPath<VipDefinition>("Assets/Data/Vip/WeddingCouple.asset");
            VipDefinition guest = UnityEngine.Object.Instantiate(source);
            var root = new UnityEngine.GameObject("VIP Test Registry");
            try
            {
                var registry = root.AddComponent<VipServiceRegistry>();
                Assert.That(source.CreateRequests(registry).Length, Is.EqualTo(2));
                var guestData = new SerializedObject(guest);
                guestData.FindProperty("Requests").GetArrayElementAtIndex(2)
                    .FindPropertyRelative("RegisteredFacility").stringValue = nameof(ServiceType.Relax);
                guestData.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(guest.CreateRequests(registry).Length, Is.EqualTo(2));

                var facility = new UnityEngine.GameObject("VIP Test Facility").AddComponent<VipFacility>();
                facility.transform.SetParent(root.transform);
                var facilityData = new SerializedObject(facility);
                facilityData.FindProperty("Service").intValue = (int)ServiceType.Relax;
                facilityData.FindProperty("UnlockReputation").intValue = 5;
                facilityData.FindProperty("UnlockCoins").intValue = 40;
                facilityData.ApplyModifiedPropertiesWithoutUndo();
                var registryData = new SerializedObject(registry);
                SerializedProperty facilities = registryData.FindProperty("Facilities");
                facilities.arraySize = 1;
                facilities.GetArrayElementAtIndex(0).objectReferenceValue = facility;
                registryData.ApplyModifiedPropertiesWithoutUndo();

                VipRequest[] requests = guest.CreateRequests(registry);
                Assert.That(requests.Length, Is.EqualTo(3));
                Assert.That(requests[2].Service, Is.EqualTo(ServiceType.Relax));
                Assert.That(registry.IsAvailable(ServiceType.Relax), Is.False);
                var wallet = new CoinWallet(50);
                Assert.That(facility.TryPurchase(4, wallet), Is.False);
                Assert.That(wallet.Balance, Is.EqualTo(50L));
                Assert.That(facility.TryPurchase(5, wallet), Is.True);
                Assert.That(facility.TryPurchase(5, wallet), Is.False);
                Assert.That(wallet.Balance, Is.EqualTo(10L));
                Assert.That(registry.IsAvailable(ServiceType.Relax), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(guest);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
