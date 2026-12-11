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
	/// equality usually succeeds on the reference and does not allocate. A
	/// value Unity deserializes from an asset is interned as it is loaded
	/// (OnAfterDeserialize), so a prefab's ID compares by reference too
	/// (invariant 8 of the resource IDs note); only a value built some other
	/// way, such as by reflection, falls back to the ordinal comparison. Unity
	/// writes a missing ID as an empty string, so
	/// null and the empty string are the same value here. The hash code is the
	/// string's, so no ordering may depend on it; use
	/// <see cref="Registry{T}.All" /> when an order is needed.
	/// </remarks>
	[Serializable]
	public struct ResourceId : IEquatable<ResourceId>, ISerializationCallbackReceiver
	{
		/// <summary>Longest accepted identifier, in characters.</summary>
		private const int MaxLength = 128;

		/// <summary>Longest input echoed in a parse error message.</summary>
		private const int MaxErrorEchoLength = 64;

		private const string ErrorEchoTruncation = "...";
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
		/// and the empty string are not valid; every value returned by
		/// <see cref="Parse" /> is.
		/// </summary>
		public readonly bool IsValid => IsValidFormat(m_value);

		/// <summary>The stored string, treating a missing value as an empty one.</summary>
		private readonly string Value => m_value ?? string.Empty;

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
				throw new FormatException($"'{Echo(value)}' is not a resource ID; expected 'namespace:path' with lowercase letters, digits, underscores and '/' between path segments, at most {MaxLength} characters.");
			}
			return new ResourceId { m_value = string.Intern(value) };
		}

		/// <summary>
		/// Tries to validate <paramref name="value" /> without throwing. On
		/// success <paramref name="id" /> is the interned identity; otherwise it
		/// is <see cref="None" />.
		/// </summary>
		public static bool TryParse(string value, out ResourceId id)
		{
			if (!IsValidFormat(value))
			{
				id = None;
				return false;
			}
			id = new ResourceId { m_value = string.Intern(value) };
			return true;
		}

		/// <summary>Returns the identifier, or an empty string for <see cref="None" />.</summary>
		public readonly override string ToString()
		{
			return Value;
		}

		/// <summary>Compares the stored strings, treating null and empty alike.</summary>
		public readonly bool Equals(ResourceId other)
		{
			return ReferenceEquals(Value, other.Value) || string.Equals(Value, other.Value, StringComparison.Ordinal);
		}

		/// <summary>Returns whether <paramref name="obj" /> is an equal <see cref="ResourceId" />.</summary>
		public readonly override bool Equals(object obj)
		{
			return obj is ResourceId other && Equals(other);
		}

		/// <summary>
		/// Returns the ordinal hash of the stored string, or zero for
		/// <see cref="None" />. The value is process-specific and never orders
		/// content.
		/// </summary>
		public readonly override int GetHashCode()
		{
			return Value.Length == 0 ? 0 : StringComparer.Ordinal.GetHashCode(Value);
		}

		/// <summary>Returns whether two IDs are equal.</summary>
		public static bool operator ==(ResourceId left, ResourceId right)
		{
			return left.Equals(right);
		}

		/// <summary>Returns whether two IDs are different.</summary>
		public static bool operator !=(ResourceId left, ResourceId right)
		{
			return !left.Equals(right);
		}

		/// <summary>
		/// Returns a value that shares the interned string for this ID. Used when
		/// a value that came from serialization first reaches a registry.
		/// </summary>
		internal readonly ResourceId Interned()
		{
			return Value.Length == 0 ? None : new ResourceId { m_value = string.Intern(Value) };
		}

		void ISerializationCallbackReceiver.OnBeforeSerialize()
		{
		}

		// Unity may call this on its loading thread: string.Intern is
		// thread-safe (Mono, CoreCLR and IL2CPP's locked table) and no Unity
		// API is touched. The format is not checked here; a registry does that.
		void ISerializationCallbackReceiver.OnAfterDeserialize()
		{
			if (!string.IsNullOrEmpty(m_value))
			{
				m_value = string.Intern(m_value);
			}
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

		private static string Echo(string value)
		{
			return value.Length <= MaxErrorEchoLength
				? value
				: value.Substring(0, MaxErrorEchoLength) + ErrorEchoTruncation;
		}
	}
}
