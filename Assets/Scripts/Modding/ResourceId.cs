using System;
using UnityEngine;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// Stable identity of one piece of content: a lowercase
	/// <c>namespace:path</c> string such as <c>rs:balloon</c> or
	/// <c>rs:episode_1/level_05</c>.
	/// </summary>
	/// <remarks>
	/// <see cref="Parse" /> validates the format and interns the string, so
	/// equality usually succeeds on the reference and does not allocate.
	/// Values that came from Unity serialization are compared ordinally.
	/// The hash code is the string's, so no ordering may depend on it; use
	/// <see cref="Registry{T}.All" /> when an order is needed.
	/// </remarks>
	[Serializable]
	public struct ResourceId : IEquatable<ResourceId>
	{
		/// <summary>Longest accepted identifier, in characters.</summary>
		private const int MaxLength = 128;

		private const char NamespaceSeparator = ':';
		private const char PathSeparator = '/';
		private const char CharacterLow = 'a';
		private const char CharacterHigh = 'z';
		private const char DigitLow = '0';
		private const char DigitHigh = '9';
		private const char WordSeparator = '_';

		[SerializeField] private string m_value;

		/// <summary>The identity that means "no content"; it is never valid.</summary>
		public static readonly ResourceId None = default;

		/// <summary>
		/// Whether this value holds a well-formed identifier. The default value
		/// is not valid; every value returned by <see cref="Parse" /> is.
		/// </summary>
		public readonly bool IsValid => IsValidFormat(m_value);

		/// <summary>
		/// Validates <paramref name="value" /> and returns its interned identity.
		/// </summary>
		/// <exception cref="ArgumentNullException"><paramref name="value" /> is null.</exception>
		/// <exception cref="FormatException"><paramref name="value" /> is not a valid identifier.</exception>
		public static ResourceId Parse(string value)
		{
			if (value == null)
			{
				throw new ArgumentNullException(nameof(value));
			}
			if (!IsValidFormat(value))
			{
				throw new FormatException($"'{value}' is not a resource ID; expected 'namespace:path' with lowercase letters, digits, underscores and '/' between path segments, at most {MaxLength} characters.");
			}
			return new ResourceId { m_value = string.Intern(value) };
		}

		/// <summary>Returns the identifier, or an empty string for <see cref="None" />.</summary>
		public readonly override string ToString()
		{
			return m_value ?? string.Empty;
		}

		public readonly bool Equals(ResourceId other)
		{
			return ReferenceEquals(m_value, other.m_value) || string.Equals(m_value, other.m_value, StringComparison.Ordinal);
		}

		public readonly override bool Equals(object obj)
		{
			return obj is ResourceId other && Equals(other);
		}

		public readonly override int GetHashCode()
		{
			return m_value == null ? 0 : StringComparer.Ordinal.GetHashCode(m_value);
		}

		public static bool operator ==(ResourceId left, ResourceId right)
		{
			return left.Equals(right);
		}

		public static bool operator !=(ResourceId left, ResourceId right)
		{
			return !left.Equals(right);
		}

		private static bool IsValidFormat(string value)
		{
			if (string.IsNullOrEmpty(value) || value.Length > MaxLength)
			{
				return false;
			}
			int separator = value.IndexOf(NamespaceSeparator);
			if (separator <= 0)
			{
				return false;
			}
			for (int index = 0; index < separator; index++)
			{
				if (!IsNameCharacter(value[index]))
				{
					return false;
				}
			}
			int segmentStart = separator + 1;
			for (int index = segmentStart; index < value.Length; index++)
			{
				char character = value[index];
				if (character == PathSeparator)
				{
					if (index == segmentStart)
					{
						return false;
					}
					segmentStart = index + 1;
				}
				else if (!IsNameCharacter(character))
				{
					return false;
				}
			}
			return segmentStart < value.Length;
		}

		private static bool IsNameCharacter(char character)
		{
			return character >= CharacterLow && character <= CharacterHigh
				|| character >= DigitLow && character <= DigitHigh
				|| character == WordSeparator;
		}
	}
}
