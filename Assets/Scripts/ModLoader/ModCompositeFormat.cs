using System.Collections.Generic;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Reads .NET composite format strings (<c>string.Format</c>): whether a text is well
	/// formed and which argument indices its items use. Stricter than .NET in one place:
	/// an item's format section may not contain braces at all, so anything accepted here
	/// is accepted by <c>string.Format</c> too.
	/// </summary>
	internal static class ModCompositeFormat
	{
		// string.Format rejects larger indices.
		private const int MaxIndex = 1000000;

		private const int DecimalBase = 10;

		/// <summary>
		/// True when <paramref name="text" /> is a well-formed composite format string;
		/// <paramref name="indices" /> then holds the argument indices it uses.
		/// </summary>
		public static bool TryGetIndices(string text, out SortedSet<int> indices)
		{
			indices = new SortedSet<int>();
			int i = 0;
			while (i < text.Length)
			{
				char c = text[i];
				if (c == '}')
				{
					if (i + 1 < text.Length && text[i + 1] == '}')
					{
						i += 2;
						continue;
					}
					return false;
				}
				if (c != '{')
				{
					i++;
					continue;
				}
				if (i + 1 < text.Length && text[i + 1] == '{')
				{
					i += 2;
					continue;
				}
				i++;
				if (!TryReadNumber(text, ref i, out int index) || index >= MaxIndex)
				{
					return false;
				}
				SkipSpaces(text, ref i);
				if (i < text.Length && text[i] == ',')
				{
					i++;
					SkipSpaces(text, ref i);
					if (i < text.Length && text[i] == '-')
					{
						i++;
					}
					if (!TryReadNumber(text, ref i, out _))
					{
						return false;
					}
					SkipSpaces(text, ref i);
				}
				if (i < text.Length && text[i] == ':')
				{
					i++;
					while (i < text.Length && text[i] != '}')
					{
						if (text[i] == '{')
						{
							return false;
						}
						i++;
					}
				}
				if (i >= text.Length || text[i] != '}')
				{
					return false;
				}
				i++;
				indices.Add(index);
			}
			return true;
		}

		private static bool TryReadNumber(string text, ref int i, out int value)
		{
			value = 0;
			int start = i;
			while (i < text.Length && text[i] >= '0' && text[i] <= '9')
			{
				if (value < MaxIndex)
				{
					value = value * DecimalBase + (text[i] - '0');
				}
				i++;
			}
			return i > start;
		}

		private static void SkipSpaces(string text, ref int i)
		{
			while (i < text.Length && text[i] == ' ')
			{
				i++;
			}
		}
	}
}
