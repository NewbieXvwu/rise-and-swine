using System;
using System.Threading;

namespace RiseAndSwine.Core
{
	/// <summary>
	/// Creation order key matching Unity 2017.4's ascending signed instance ID
	/// order for runtime-created objects (newest first), used where Unity 6.7's
	/// FindObjectsByType order would otherwise depend on allocation history.
	/// </summary>
	public readonly struct CreationKey
	{
		public const int CreatedAfterLoad = int.MaxValue;

		// Without a domain reload, put back what the type initializer set. A
		// struct cannot hold a [RuntimeInitializeOnLoadMethod] reset.
		static CreationKey()
		{
			StaticState.ResetOnPlay(() =>
			{
				s_created = 0;
				RecordBeingLoaded = CreatedAfterLoad;
			});
		}

		private static long s_created;

		internal static int RecordBeingLoaded { get; set; } = CreatedAfterLoad;

		public int Record { get; }

		public long Sequence { get; }

		private CreationKey(int record, long sequence)
		{
			Record = record;
			Sequence = sequence;
		}

		public static CreationKey Take() =>
			new CreationKey(RecordBeingLoaded, Interlocked.Increment(ref s_created));

		internal CreationKey WithRecord(int record) => new CreationKey(record, Sequence);

		internal static int CompareDescending(CreationKey a, CreationKey b)
		{
			if (a.Record != b.Record)
			{
				return b.Record.CompareTo(a.Record);
			}
			return b.Sequence.CompareTo(a.Sequence);
		}

		internal static T[] SortDescending<T>(T[] items) where T : class, ICreationOrdered
		{
			Array.Sort(items, DescendingComparer<T>.Instance);
			return items;
		}

		private static class DescendingComparer<T> where T : class, ICreationOrdered
		{
			public static readonly Comparison<T> Instance = (a, b) =>
				CompareDescending(a.CreationKey, b.CreationKey);
		}
	}

	internal interface ICreationOrdered
	{
		CreationKey CreationKey { get; }

		void SetLoaderRecord(int record);
	}
}
