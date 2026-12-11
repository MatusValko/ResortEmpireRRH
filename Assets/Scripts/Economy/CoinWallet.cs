using System;

namespace ResortEmpire.Economy
{
    public sealed class CoinWallet
    {
        public CoinWallet(long startingBalance)
        {
            if (startingBalance < 0)
                throw new ArgumentOutOfRangeException(nameof(startingBalance), startingBalance, "Starting balance must not be negative.");

            Balance = startingBalance;
        }


        public long Balance { get; private set; }

        // Raised after the balance has changed, with the new balance
        public event Action<long> BalanceChanged;


        public bool CanAfford(long amount)
        {
            return amount >= 0 && amount <= Balance;
        }


        public bool TryAdd(long amount)
        {
            return TryAdd(amount, notify: true);
        }


        internal bool TryAdd(long amount, bool notify)
        {
            if (amount <= 0 || amount > long.MaxValue - Balance)
                return false;

            Balance += amount;
            if (notify)
                PublishBalance();

            return true;
        }


        internal void PublishBalance()
        {
            BalanceChanged?.Invoke(Balance);
        }


        public bool TrySpend(long amount)
        {
            return TrySpend(amount, notify: true);
        }


        internal bool TrySpend(long amount, bool notify)
        {
            if (amount <= 0 || amount > Balance)
                return false;

            Balance -= amount;
            if (notify)
                PublishBalance();

            return true;
        }


        internal void RestoreBalance(long balance)
        {
            if (balance < 0)
                throw new ArgumentOutOfRangeException(nameof(balance));

            Balance = balance;
        }
    }
}
