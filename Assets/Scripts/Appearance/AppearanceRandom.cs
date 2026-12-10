namespace ResortEmpire.Appearance
{
    /// <summary>
    /// Small deterministic PRNG (SplitMix64). Unlike UnityEngine.Random it has no global state and,
    /// unlike System.Random, its algorithm is fixed by this file, so saved seeds stay valid across
    /// platforms and .NET versions.
    /// </summary>
    public struct AppearanceRandom
    {
        private ulong _state;

        public AppearanceRandom(ulong seed)
        {
            _state = seed;
        }

        public AppearanceRandom(int seed) : this(unchecked((ulong)(uint)seed * 0x9E3779B97F4A7C15UL))
        {
        }

        public ulong NextULong()
        {
            unchecked
            {
                _state += 0x9E3779B97F4A7C15UL;
                return Mix(_state);
            }
        }

        /// <summary>Uniform double in [0, 1).</summary>
        public double NextDouble()
        {
            return (NextULong() >> 11) * (1.0 / (1UL << 53));
        }

        /// <summary>Any 32-bit value; used as an NPC seed.</summary>
        public int NextSeed()
        {
            return unchecked((int)(NextULong() >> 32));
        }

        /// <summary>SplitMix64 finaliser: a good 64-bit hash of <paramref name="value"/>.</summary>
        public static ulong Mix(ulong value)
        {
            unchecked
            {
                value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
                value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
                return value ^ (value >> 31);
            }
        }

        /// <summary>FNV-1a 64-bit hash: stable for a string on every platform (string.GetHashCode is not).</summary>
        public static ulong StableHash(string text)
        {
            unchecked
            {
                ulong hash = 14695981039346656037UL;
                if (text != null)
                {
                    foreach (char ch in text)
                    {
                        hash ^= ch;
                        hash *= 1099511628211UL;
                    }
                }

                return hash;
            }
        }

        /// <summary>
        /// Independent random stream for one trait slot of one NPC. Each slot has its own stream,
        /// so adding a new slot later does not change the traits rolled for existing slots.
        /// </summary>
        public static AppearanceRandom ForSlot(int npcSeed, string slotId)
        {
            unchecked
            {
                return new AppearanceRandom(Mix((ulong)(uint)npcSeed * 0x9E3779B97F4A7C15UL ^ StableHash(slotId)));
            }
        }

        /// <summary>Seed of the n-th NPC generated from a master seed (reproducible NPC sequence).</summary>
        public static int SequenceSeed(int masterSeed, int index)
        {
            unchecked
            {
                ulong value = Mix(((ulong)(uint)masterSeed << 32) | (uint)index);
                return (int)(value >> 32);
            }
        }
    }
}
