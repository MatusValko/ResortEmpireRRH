using System;
using System.Globalization;

namespace ResortEmpire.Vip
{
    public enum VipReview
    {
        Bad,
        Neutral,
        Good
    }

    public readonly struct VipResult
    {
        [Serializable]
        internal sealed class Snapshot
        {
            public string Satisfaction;
            public int Stars;
            public VipReview Review;
            public long Coins;
            public int BonusCoins;
            public int PerfectStayBonusCoins;
            public int Reputation;
            public int Energy;
            public int Materials;
            public int ResortValue;
        }


        public decimal Satisfaction { get; }
        public int Stars { get; }
        public bool IsPerfectStay => Satisfaction == 100m;
        public VipReview Review { get; }
        public long Coins { get; }
        public int BonusCoins { get; }
        public int PerfectStayBonusCoins { get; }
        public VipAdditionalRewards AdditionalRewards { get; }
        public long TotalCoins => Coins + BonusCoins + PerfectStayBonusCoins;


        internal Snapshot Capture() => new()
        {
            Satisfaction = Satisfaction.ToString(CultureInfo.InvariantCulture),
            Stars = Stars,
            Review = Review,
            Coins = Coins,
            BonusCoins = BonusCoins,
            PerfectStayBonusCoins = PerfectStayBonusCoins,
            Reputation = AdditionalRewards.ReputationGain,
            Energy = AdditionalRewards.EnergyGain,
            Materials = AdditionalRewards.MaterialsGain,
            ResortValue = AdditionalRewards.ResortValueGain
        };


        internal static bool TryRestore(Snapshot snapshot, out VipResult result)
        {
            result = default;
            if (snapshot == null || !decimal.TryParse(snapshot.Satisfaction, NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out decimal satisfaction)
                || satisfaction is < 0m or > 100m || snapshot.Stars is < 1 or > 5
                || !Enum.IsDefined(typeof(VipReview), snapshot.Review)
                || snapshot.Coins < 0 || snapshot.BonusCoins < 0 || snapshot.PerfectStayBonusCoins < 0
                || snapshot.Coins > long.MaxValue - snapshot.BonusCoins - snapshot.PerfectStayBonusCoins
                || snapshot.Reputation < 0 || snapshot.Energy < 0 || snapshot.Materials < 0 || snapshot.ResortValue < 0)
                return false;

            result = new VipResult(snapshot, satisfaction);
            return true;
        }


        private VipResult(Snapshot snapshot, decimal satisfaction)
        {
            Satisfaction = satisfaction;
            Stars = snapshot.Stars;
            Review = snapshot.Review;
            Coins = snapshot.Coins;
            BonusCoins = snapshot.BonusCoins;
            PerfectStayBonusCoins = snapshot.PerfectStayBonusCoins;
            AdditionalRewards = new VipAdditionalRewards(snapshot.Reputation, snapshot.Energy, snapshot.Materials, snapshot.ResortValue);
        }


        private VipResult(decimal satisfaction, int baseCoins, int bonusCoins, int perfectStayBonusCoins,
            VipAdditionalRewards additionalRewards)
        {
            Satisfaction = satisfaction;
            Stars = satisfaction switch
            {
                >= 90m => 5,
                >= 70m => 4,
                >= 50m => 3,
                >= 25m => 2,
                _ => 1
            };
            Review = Stars switch
            {
                5 => VipReview.Good,
                4 => VipReview.Neutral,
                _ => VipReview.Bad
            };

            decimal multiplier = Review switch
            {
                VipReview.Good => 1.2m,
                VipReview.Neutral => 1m,
                _ => 0.8m
            };
            Coins = (long)decimal.Round(baseCoins * multiplier, 0, MidpointRounding.AwayFromZero);
            BonusCoins = bonusCoins;
            PerfectStayBonusCoins = satisfaction == 100m ? perfectStayBonusCoins : 0;
            AdditionalRewards = additionalRewards;
        }


        // Provide one quality per required request, including zero for unfinished requests.
        public static VipResult Calculate(ReadOnlySpan<decimal> requiredQualities, int baseCoins, int bonusCoins = 0,
            int perfectStayBonusCoins = 0, VipAdditionalRewards additionalRewards = default)
        {
            if (requiredQualities.IsEmpty)
                throw new ArgumentException("A VIP visit needs at least one required request.", nameof(requiredQualities));
            if (baseCoins < 0)
                throw new ArgumentOutOfRangeException(nameof(baseCoins));
            if (bonusCoins < 0)
                throw new ArgumentOutOfRangeException(nameof(bonusCoins));
            if (perfectStayBonusCoins < 0)
                throw new ArgumentOutOfRangeException(nameof(perfectStayBonusCoins));

            decimal total = 0m;
            foreach (decimal quality in requiredQualities)
            {
                if (quality is < 0m or > 100m)
                    throw new ArgumentOutOfRangeException(nameof(requiredQualities));

                total += quality;
            }

            return new VipResult(total / requiredQualities.Length, baseCoins, bonusCoins, perfectStayBonusCoins, additionalRewards);
        }
    }
}
