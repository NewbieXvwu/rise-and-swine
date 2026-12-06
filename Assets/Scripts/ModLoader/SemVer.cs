using System;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Semantic Version 2.0.0 value (major.minor.patch, optional pre-release
	/// identifiers, and optional build metadata ignored in precedence checks).
	/// </summary>
	public readonly struct SemVer : IEquatable<SemVer>, IComparable<SemVer>
	{
		private const int CorePartCount = 3;

		private readonly int m_major;
		private readonly int m_minor;
		private readonly int m_patch;
		private readonly string m_preRelease;
		private readonly string m_buildMetadata;
		private readonly string[] m_preReleaseParts;

		/// <summary>
		/// Creates a semantic version without pre-release or build metadata.
		/// </summary>
		public SemVer(int major, int minor, int patch)
		{
			if (major < 0 || minor < 0 || patch < 0)
			{
				throw new ArgumentOutOfRangeException("Version components must be non-negative.");
			}
			m_major = major;
			m_minor = minor;
			m_patch = patch;
			m_preRelease = string.Empty;
			m_buildMetadata = string.Empty;
			m_preReleaseParts = Array.Empty<string>();
		}

		private SemVer(int major, int minor, int patch, string preRelease, string[] preReleaseParts, string buildMetadata)
		{
			m_major = major;
			m_minor = minor;
			m_patch = patch;
			m_preRelease = preRelease;
			m_preReleaseParts = preReleaseParts;
			m_buildMetadata = buildMetadata;
		}

		/// <summary>Major version number.</summary>
		public int Major => m_major;

		/// <summary>Minor version number.</summary>
		public int Minor => m_minor;

		/// <summary>Patch version number.</summary>
		public int Patch => m_patch;

		/// <summary>Pre-release string without leading '-', or empty if stable.</summary>
		public string PreRelease => m_preRelease ?? string.Empty;

		/// <summary>Build metadata string without leading '+', or empty if omitted.</summary>
		public string BuildMetadata => m_buildMetadata ?? string.Empty;

		/// <summary>True when this version carries a pre-release tag.</summary>
		public bool IsPreRelease => !string.IsNullOrEmpty(m_preRelease);

		/// <summary>Parses a strict SemVer 2.0.0 string or throws <see cref="FormatException" />.</summary>
		public static SemVer Parse(string text)
		{
			if (!TryParse(text, out SemVer version, out string error))
			{
				throw new FormatException(error);
			}
			return version;
		}

		/// <summary>Attempts to parse a strict SemVer 2.0.0 string.</summary>
		public static bool TryParse(string text, out SemVer version)
		{
			return TryParse(text, out version, out _);
		}

		/// <summary>Attempts to parse a strict SemVer 2.0.0 string and reports the failure reason.</summary>
		public static bool TryParse(string text, out SemVer version, out string error)
		{
			version = default;
			if (string.IsNullOrEmpty(text))
			{
				error = "Version string must not be empty.";
				return false;
			}

			string coreAndPre = text;
			string buildMetadata = string.Empty;
			int plusIndex = text.IndexOf('+');
			if (plusIndex >= 0)
			{
				buildMetadata = text.Substring(plusIndex + 1);
				if (!AreValidMetadataIdentifiers(buildMetadata, rejectLeadingZerosInNumeric: false, out error))
				{
					return false;
				}
				coreAndPre = text.Substring(0, plusIndex);
			}

			string corePart = coreAndPre;
			string preRelease = string.Empty;
			string[] preReleaseParts = Array.Empty<string>();
			int hyphenIndex = coreAndPre.IndexOf('-');
			if (hyphenIndex >= 0)
			{
				preRelease = coreAndPre.Substring(hyphenIndex + 1);
				if (!AreValidMetadataIdentifiers(preRelease, rejectLeadingZerosInNumeric: true, out error))
				{
					return false;
				}
				preReleaseParts = preRelease.Split('.');
				corePart = coreAndPre.Substring(0, hyphenIndex);
			}

			string[] parts = corePart.Split('.');
			if (parts.Length != CorePartCount)
			{
				error = "Version '" + text + "' must have major.minor.patch components.";
				return false;
			}

			if (!TryParseCoreNumber(parts[0], out int major, out error)
				|| !TryParseCoreNumber(parts[1], out int minor, out error)
				|| !TryParseCoreNumber(parts[2], out int patch, out error))
			{
				return false;
			}

			version = new SemVer(major, minor, patch, preRelease, preReleaseParts, buildMetadata);
			error = null;
			return true;
		}

		/// <summary>
		/// Compares precedence against <paramref name="other" /> according to SemVer 2.0.0
		/// (ignoring build metadata).
		/// </summary>
		public int ComparePrecedence(SemVer other)
		{
			int cmp = m_major.CompareTo(other.m_major);
			if (cmp != 0)
			{
				return cmp;
			}
			cmp = m_minor.CompareTo(other.m_minor);
			if (cmp != 0)
			{
				return cmp;
			}
			cmp = m_patch.CompareTo(other.m_patch);
			if (cmp != 0)
			{
				return cmp;
			}

			bool hasPre = IsPreRelease;
			bool otherHasPre = other.IsPreRelease;
			if (!hasPre && !otherHasPre)
			{
				return 0;
			}
			if (hasPre && !otherHasPre)
			{
				return -1;
			}
			if (!hasPre && otherHasPre)
			{
				return 1;
			}

			string[] leftParts = m_preReleaseParts ?? Array.Empty<string>();
			string[] rightParts = other.m_preReleaseParts ?? Array.Empty<string>();
			int minCount = Math.Min(leftParts.Length, rightParts.Length);
			for (int index = 0; index < minCount; index++)
			{
				int partCmp = CompareIdentifier(leftParts[index], rightParts[index]);
				if (partCmp != 0)
				{
					return partCmp;
				}
			}
			return leftParts.Length.CompareTo(rightParts.Length);
		}

		/// <inheritdoc />
		public int CompareTo(SemVer other)
		{
			return ComparePrecedence(other);
		}

		/// <inheritdoc />
		public bool Equals(SemVer other)
		{
			return ComparePrecedence(other) == 0;
		}

		/// <inheritdoc />
		public override bool Equals(object obj)
		{
			return obj is SemVer other && Equals(other);
		}

		/// <inheritdoc />
		public override int GetHashCode()
		{
			unchecked
			{
				const int HashMultiplier = 397;
				int hash = m_major;
				hash = (hash * HashMultiplier) ^ m_minor;
				hash = (hash * HashMultiplier) ^ m_patch;
				hash = (hash * HashMultiplier) ^ StringComparer.Ordinal.GetHashCode(PreRelease);
				return hash;
			}
		}

		/// <inheritdoc />
		public override string ToString()
		{
			string core = m_major.ToString() + "." + m_minor.ToString() + "." + m_patch.ToString();
			if (!string.IsNullOrEmpty(m_preRelease))
			{
				core += "-" + m_preRelease;
			}
			if (!string.IsNullOrEmpty(m_buildMetadata))
			{
				core += "+" + m_buildMetadata;
			}
			return core;
		}

		/// <summary>Precedence equality (build metadata is ignored).</summary>
		public static bool operator ==(SemVer left, SemVer right) => left.ComparePrecedence(right) == 0;

		/// <summary>Precedence inequality (build metadata is ignored).</summary>
		public static bool operator !=(SemVer left, SemVer right) => left.ComparePrecedence(right) != 0;

		/// <summary>Precedence less-than comparison.</summary>
		public static bool operator <(SemVer left, SemVer right) => left.ComparePrecedence(right) < 0;

		/// <summary>Precedence less-than-or-equal comparison.</summary>
		public static bool operator <=(SemVer left, SemVer right) => left.ComparePrecedence(right) <= 0;

		/// <summary>Precedence greater-than comparison.</summary>
		public static bool operator >(SemVer left, SemVer right) => left.ComparePrecedence(right) > 0;

		/// <summary>Precedence greater-than-or-equal comparison.</summary>
		public static bool operator >=(SemVer left, SemVer right) => left.ComparePrecedence(right) >= 0;

		private static bool TryParseCoreNumber(string segment, out int value, out string error)
		{
			value = 0;
			if (string.IsNullOrEmpty(segment))
			{
				error = "Version core component must not be empty.";
				return false;
			}
			if (!IsAsciiDigits(segment))
			{
				error = "Version core component '" + segment + "' must contain only ASCII digits.";
				return false;
			}
			if (segment.Length > 1 && segment[0] == '0')
			{
				error = "Version core component '" + segment + "' must not have leading zeros.";
				return false;
			}
			if (!int.TryParse(segment, out value))
			{
				error = "Version core component '" + segment + "' is out of range.";
				return false;
			}
			error = null;
			return true;
		}

		private static bool AreValidMetadataIdentifiers(string text, bool rejectLeadingZerosInNumeric, out string error)
		{
			if (string.IsNullOrEmpty(text))
			{
				error = "Pre-release or build metadata must not be empty.";
				return false;
			}
			string[] parts = text.Split('.');
			for (int index = 0; index < parts.Length; index++)
			{
				string part = parts[index];
				if (string.IsNullOrEmpty(part))
				{
					error = "Version metadata identifier must not be empty.";
					return false;
				}
				for (int charIndex = 0; charIndex < part.Length; charIndex++)
				{
					char ch = part[charIndex];
					bool valid = (ch >= '0' && ch <= '9')
						|| (ch >= 'A' && ch <= 'Z')
						|| (ch >= 'a' && ch <= 'z')
						|| ch == '-';
					if (!valid)
					{
						error = "Invalid character '" + ch + "' in version metadata '" + part + "'.";
						return false;
					}
				}
				if (rejectLeadingZerosInNumeric && IsAsciiDigits(part) && part.Length > 1 && part[0] == '0')
				{
					error = "Numeric pre-release identifier '" + part + "' must not have leading zeros.";
					return false;
				}
			}
			error = null;
			return true;
		}

		private static bool IsAsciiDigits(string text)
		{
			for (int index = 0; index < text.Length; index++)
			{
				char ch = text[index];
				if (ch < '0' || ch > '9')
				{
					return false;
				}
			}
			return text.Length > 0;
		}

		private static int CompareIdentifier(string left, string right)
		{
			bool leftNumeric = IsAsciiDigits(left);
			bool rightNumeric = IsAsciiDigits(right);
			if (leftNumeric && rightNumeric)
			{
				int lengthCmp = left.Length.CompareTo(right.Length);
				return lengthCmp != 0 ? lengthCmp : string.CompareOrdinal(left, right);
			}
			if (leftNumeric != rightNumeric)
			{
				return leftNumeric ? -1 : 1;
			}
			return string.CompareOrdinal(left, right);
		}
	}
}
