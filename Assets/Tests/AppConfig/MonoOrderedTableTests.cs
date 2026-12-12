using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;

namespace RiseAndSwine.Tests
{
	/// <summary>Checks MonoOrderedTable's model of Mono's Hashtable order against the real Hashtable.</summary>
	// Unity 6.7's Mono Hashtable enumerates string keys in a bucket order that the
	// app config and Cake Race replay readers must reproduce on every runtime.
	// MonoOrderedTable models that order; this test proves the model against the
	// real Hashtable on Mono. On CoreCLR the runtime Hashtable is the thing being
	// replaced, and its string hash is randomised per process, so the comparison
	// is skipped there; the snapshot tests cover the readers on both runtimes.
	public sealed class MonoOrderedTableTests
	{
		private static readonly Type SupportType = Type.GetType("RiseAndSwine.TestSupport.AppConfigTestSupport, Assembly-CSharp", throwOnError: true);

		[Test]
		public void ModelMatchesTheRuntimeHashtableOnMono()
		{
			if (Type.GetType("Mono.Runtime") == null)
			{
				Assert.Ignore("MonoOrderedTable models Unity 6.7's Mono Hashtable; on CoreCLR the runtime Hashtable is what it replaces.");
			}
			if (IntPtr.Size != 8)
			{
				Assert.Ignore("The model uses Mono's 64-bit string hash; Unity 6.7's players are 64-bit.");
			}

			var random = new Random(20261201);
			int index = 0;
			foreach (string[] keys in KeySets(random))
			{
				AssertMatches(keys, false, index);
				AssertMatches(keys, true, index);
				index++;
			}
		}

		private static void AssertMatches(string[] keys, bool twice, int index)
		{
			string[] expected = RuntimeOrder(keys, twice);
			string[] actual = (string[])SupportType.GetMethod("MonoOrder").Invoke(null, new object[] { keys, twice });
			Assert.That(actual, Is.EqualTo(expected), "key set " + index + ": " + keys.Length + " assignments, twice=" + twice);
		}

		// The same assignments in a runtime Hashtable, enumerated one or two
		// passes, as MiniJSON's source table and the rebuilt second table were.
		private static string[] RuntimeOrder(string[] keys, bool twice)
		{
			var table = new Hashtable();
			for (int i = 0; i < keys.Length; i++)
			{
				table[keys[i]] = i.ToString(CultureInfo.InvariantCulture);
			}
			if (twice)
			{
				var second = new Hashtable();
				foreach (DictionaryEntry entry in table)
				{
					second[entry.Key] = entry.Value;
				}
				table = second;
			}
			var pairs = new List<string>(table.Count * 2);
			foreach (DictionaryEntry entry in table)
			{
				pairs.Add((string)entry.Key);
				pairs.Add((string)entry.Value);
			}
			return pairs.ToArray();
		}

		private static IEnumerable<string[]> KeySets(Random random)
		{
			// The empty key, and a duplicate assignment before the first expansion.
			yield return new[] { "", "" };
			yield return new[] { "", "a", "", "b" };

			// Embedded NULs give distinct keys the same hash, because Mono stops
			// hashing at the NUL but compares the whole string.
			yield return new[] { "same\0a", "same\0b", "same\0c", "same\0a" };
			yield return new[] { "a\0b", "a\0c", "a\0b", "a", "a\0" };

			// A leading NUL is never hashed either: these keys hash like the empty
			// string, so an implementation that hashes the first code unit
			// unconditionally would place them in different buckets.
			yield return new[] { "0", "\0x", "2" };
			yield return new[] { "\0", "0", "\0x", "2", "-1" };
			yield return new[] { "\0abc", "\0", "", "1", "10" };

			// A duplicate assignment at every load threshold: the assignment
			// itself triggers the expansion, because Mono checks the load size
			// before it looks for the key.
			foreach (int threshold in new[] { 2, 5, 12, 26, 64, 141, 310 })
			{
				var keys = new List<string>(threshold + 1);
				for (int i = 0; i < threshold; i++)
				{
					keys.Add("threshold" + i);
				}
				keys.Add(keys[0]);
				yield return keys.ToArray();
			}

			// Fixed-seed sets with random insertion order, repeated keys and keys
			// from several scripts.
			string[] pool = { "", "a", "b", "0", "01", "-1", "é", "Ü", "✓", "\U0001F600", "same\0x", "same\0y", "loot", "rare" };
			for (int set = 0; set < 120; set++)
			{
				int length = random.Next(0, 230);
				var keys = new List<string>(length);
				for (int i = 0; i < length; i++)
				{
					keys.Add(random.Next(3) == 0 ? pool[random.Next(pool.Length)] : "key" + random.Next(length + 1));
				}
				for (int i = keys.Count - 1; i > 0; i--)
				{
					int j = random.Next(i + 1);
					string swap = keys[i];
					keys[i] = keys[j];
					keys[j] = swap;
				}
				yield return keys.ToArray();
			}
		}
	}
}
