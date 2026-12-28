using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Platform independent deterministic PRNG (SplitMix64). Fork() derives a child stream from the
    /// construction seed only, so consuming numbers in one part of a tree never reshapes another.
    /// </summary>
    public sealed class TreeRandom
    {
        private readonly ulong _seed;
        private ulong _state;

        public TreeRandom(int seed) : this(Mix((ulong)(uint)seed + 0x9E3779B97F4A7C15UL)) { }

        private TreeRandom(ulong seed)
        {
            _seed = seed;
            _state = seed;
        }

        private static ulong Mix(ulong z)
        {
            unchecked
            {
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        public TreeRandom Fork(int salt)
        {
            unchecked { return new TreeRandom(Mix(_seed ^ ((ulong)(uint)salt * 0xD1B54A32D192ED03UL + 0x632BE59BD9B4E019UL))); }
        }

        /// <summary>Uniform value in [0, 1).</summary>
        public float Value()
        {
            unchecked { _state += 0x9E3779B97F4A7C15UL; }
            return (Mix(_state) >> 40) * (1f / 16777216f);
        }

        public float Range(float min, float max) => min + (max - min) * Value();

        /// <summary>Uniform value in [-amount, amount).</summary>
        public float Signed(float amount = 1f) => (Value() * 2f - 1f) * amount;

        /// <summary>Uniform integer, max exclusive.</summary>
        public int Range(int min, int max) => min + Mathf.Min((int)(Value() * (max - min)), max - min - 1);

        public bool Chance(float p) => Value() < p;

        public Vector3 OnSphere()
        {
            float y = Signed();
            float a = Value() * Mathf.PI * 2f;
            float r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
            return new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
        }
    }
}
