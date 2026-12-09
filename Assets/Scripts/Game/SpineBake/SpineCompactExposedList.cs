using System;

namespace RiseAndSwine.SpineBake
{
	/// <summary>A list whose array callers index directly.</summary>
	// The parts of Spine's ExposedList (Assets/Scripts/Assembly-CSharp/Spine/ExposedList.cs)
	// that AnimationState relies on: callers index Items directly, past Count
	// when a listener has cleared the list, and Clear(true) zeroes the array.
	// A List<T> would throw there; the original writes and returns, so the port
	// keeps the same storage and growth.
	public sealed class SpineCompactExposedList<T>
	{
		public T[] Items = Array.Empty<T>();

		public int Count;

		public void Add(T item)
		{
			if (Count == Items.Length)
			{
				int needed = Count + 1;
				if (needed > Items.Length)
				{
					Array.Resize(ref Items, Math.Max(Math.Max(Items.Length * 2, 4), needed));
				}
			}
			Items[Count++] = item;
		}

		public void Clear(bool clearArray = true)
		{
			if (clearArray)
			{
				Array.Clear(Items, 0, Items.Length);
			}
			Count = 0;
		}
	}
}
