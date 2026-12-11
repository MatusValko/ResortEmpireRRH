using System;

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
        public decimal Satisfaction { get; }
        public int Stars { get; }
        public bool IsPerfectStay => Satisfaction == 100m;
        public VipReview Review { get; }
        public long Coins { get; }
        public int BonusCoins { get; }
        public int PerfectStayBonusCoins { get; }
        public VipAdditionalRewards AdditionalRewards { get; }
        public long TotalCoins => Coins + BonusCoins + PerfectStayBonusCoins;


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
