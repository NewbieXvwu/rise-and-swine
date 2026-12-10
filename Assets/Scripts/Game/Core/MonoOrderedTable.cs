using System;
using System.Collections.Specialized;

namespace RiseAndSwine.Core
{
	// Reproduces the bucket layout and enumeration order of the Hashtable in
	// Unity 6.7's Mono, for string keys. Unity 7.0 runs on CoreCLR, whose
	// Hashtable layout differs and whose string hash is randomised per process,
	// so the app config and Cake Race replay order must not depend on the runtime
	// that reads them. See docs/research/json-unification.md and issue #128.
	internal sealed class MonoOrderedTable
	{
		// mono/corefx HashHelpers: 0.72 load factor, primes for every capacity.
		private static readonly int[] Primes =
		{
			3, 7, 11, 17, 23, 29, 37, 47, 59, 71, 89, 107, 131, 163, 197, 239, 293, 353, 431, 521, 631, 761, 919,
			1103, 1327, 1597, 1931, 2333, 2801, 3371, 4049, 4861, 5839, 7013, 8419, 10103, 12143, 14591,
			17519, 21023, 25229, 30293, 36353, 43627, 52361, 62851, 75431, 90523, 108631, 130363, 156437,
			187751, 225307, 270371, 324449, 389357, 467237, 560689, 672827, 807403, 968897, 1162687, 1395263,
			1674319, 2009191, 2411033, 2893249, 3471899, 4166287, 4999559, 5999471, 7199369
		};

		private const float LoadFactor = 0.72f;
		private const uint HashPrime = 101;

		// A new Hashtable starts with the smallest prime, three buckets.
		private const int InitialBucketCount = 3;

		// The smallest odd number to try as a divisor in the primality test.
		private const int FirstOddDivisor = 3;

		// djb2 string hash: both accumulators start at 5381 and multiply by 33
		// as (h << 5) + h.
		private const int StringHashSeed = 5381;

		private const int StringHashShift = 5;

		// Mono mixes the second accumulator in with this multiplier.
		private const int SecondHashMultiplier = 1566083941;

		private string[] keys;
		private object[] values;
		private int[] hashes;
		private int count;
		private int loadSize;

		public MonoOrderedTable()
		{
			keys = new string[InitialBucketCount];
			values = new object[InitialBucketCount];
			hashes = new int[InitialBucketCount];
			loadSize = (int)(LoadFactor * keys.Length);
		}

		public void Set(string key, object value)
		{
			// Mono expands before it looks the key up, so assigning a key that is
			// already present can resize the table too.
			if (count >= loadSize)
			{
				Expand();
			}

			int hash = Hash(key) & int.MaxValue;
			int bucket = (int)((uint)hash % (uint)keys.Length);
			int increment = Increment(hash, keys.Length);
			while (true)
			{
				if (keys[bucket] == null)
				{
					keys[bucket] = key;
					values[bucket] = value;
					hashes[bucket] = hash;
					count++;
					return;
				}
				if (hashes[bucket] == hash && string.Equals(keys[bucket], key, StringComparison.Ordinal))
				{
					values[bucket] = value;
					return;
				}
				bucket = (int)(((long)bucket + increment) % (uint)keys.Length);
			}
		}

		// Mono enumerates its buckets from the highest index down.
		public OrderedDictionary ToOrderedDictionary()
		{
			var table = new OrderedDictionary(count);
			for (int i = keys.Length - 1; i >= 0; i--)
			{
				if (keys[i] != null)
				{
					table.Add(keys[i], values[i]);
				}
			}
			return table;
		}

		private void Expand()
		{
			int size = GetPrime(2 * keys.Length);
			string[] oldKeys = keys;
			object[] oldValues = values;
			int[] oldHashes = hashes;
			keys = new string[size];
			values = new object[size];
			hashes = new int[size];
			for (int i = 0; i < oldKeys.Length; i++)
			{
				if (oldKeys[i] != null)
				{
					Put(oldKeys[i], oldValues[i], oldHashes[i]);
				}
			}
			loadSize = (int)(LoadFactor * size);
		}

		private void Put(string key, object value, int hash)
		{
			int bucket = (int)((uint)hash % (uint)keys.Length);
			int increment = Increment(hash, keys.Length);
			while (keys[bucket] != null)
			{
				bucket = (int)(((long)bucket + increment) % (uint)keys.Length);
			}
			keys[bucket] = key;
			values[bucket] = value;
			hashes[bucket] = hash;
		}

		private static int Increment(int hash, int bucketCount)
		{
			unchecked
			{
				return (int)(1 + ((uint)hash * HashPrime % ((uint)bucketCount - 1)));
			}
		}

		// Mono's 64-bit GetLegacyNonRandomizedHashCode: two 5381 accumulators,
		// alternating UTF-16 code units, stopping at the first NUL. The key
		// comparison above still uses the whole string, as Hashtable did, so keys
		// that share a prefix before a NUL collide but stay distinct.
		private static int Hash(string key)
		{
			unchecked
			{
				int hash1 = StringHashSeed;
				int hash2 = StringHashSeed;
				int index = 0;
				while (index < key.Length)
				{
					int codeUnit = key[index];
					if (codeUnit == 0)
					{
						break;
					}
					hash1 = ((hash1 << StringHashShift) + hash1) ^ codeUnit;
					index++;
					if (index >= key.Length)
					{
						break;
					}
					codeUnit = key[index];
					if (codeUnit == 0)
					{
						break;
					}
					hash2 = ((hash2 << StringHashShift) + hash2) ^ codeUnit;
					index++;
				}
				return hash1 + hash2 * SecondHashMultiplier;
			}
		}

		private static int GetPrime(int minimum)
		{
			for (int i = 0; i < Primes.Length; i++)
			{
				if (Primes[i] >= minimum)
				{
					return Primes[i];
				}
			}
			for (int candidate = minimum | 1; candidate < int.MaxValue; candidate += 2)
			{
				if (IsPrime(candidate) && (candidate - 1) % HashPrime != 0)
				{
					return candidate;
				}
			}
			return minimum;
		}

		private static bool IsPrime(int candidate)
		{
			if ((candidate & 1) == 0)
			{
				return candidate == 2;
			}
			int limit = (int)Math.Sqrt(candidate);
			for (int divisor = FirstOddDivisor; divisor <= limit; divisor += 2)
			{
				if (candidate % divisor == 0)
				{
					return false;
				}
			}
			return true;
		}
	}
}
