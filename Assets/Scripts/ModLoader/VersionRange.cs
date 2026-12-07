using System;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Version range supporting exact (<c>1.2.0</c>), caret (<c>^1.2.0</c>, with
	/// <c>0.x</c> locking the minor version per npm/SemVer rules), lower-bound
	/// (<c>&gt;=1.2.0</c>), and bounded (<c>&gt;=1.2.0 &lt;2.0.0</c>) expressions.
	/// </summary>
	public readonly struct VersionRange : IEquatable<VersionRange>
	{
		private enum RangeKind
		{
			Invalid = 0,
			Exact = 1,
			LowerBound = 2,
			Bounded = 3,
			Caret = 4,
		}

		private const string CaretPrefix = "^";
		private const string GreaterOrEqualPrefix = ">=";
		private const string LessThanPrefix = "<";
		private const string LessOrEqualPrefix = "<=";

		private readonly RangeKind m_kind;
		private readonly SemVer m_lower;
		private readonly SemVer m_upperExclusive;
		private readonly string m_raw;

		private VersionRange(RangeKind kind, SemVer lower, SemVer upperExclusive, string raw)
		{
			m_kind = kind;
			m_lower = lower;
			m_upperExclusive = upperExclusive;
			m_raw = raw;
		}

		/// <summary>Canonical string representation of this range.</summary>
		public string Raw => m_raw ?? string.Empty;

		/// <summary>Parses one of the four supported range syntaxes or throws <see cref="FormatException" />.</summary>
		public static VersionRange Parse(string text)
		{
			if (!TryParse(text, out VersionRange range, out string error))
			{
				throw new FormatException(error);
			}
			return range;
		}

		/// <summary>Attempts to parse one of the four supported version range forms.</summary>
		public static bool TryParse(string text, out VersionRange range)
		{
			return TryParse(text, out range, out _);
		}

		/// <summary>Attempts to parse one of the four supported version range forms and reports the failure reason.</summary>
		public static bool TryParse(string text, out VersionRange range, out string error)
		{
			range = default;
			if (string.IsNullOrEmpty(text))
			{
				error = "Version range must not be empty.";
				return false;
			}
			if (char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[text.Length - 1]))
			{
				error = "Version range '" + text + "' must not have leading or trailing whitespace.";
				return false;
			}

			int spaceIndex = text.IndexOf(' ');
			if (spaceIndex >= 0)
			{
				return TryParseBounded(text, spaceIndex, out range, out error);
			}

			if (text.StartsWith(CaretPrefix, StringComparison.Ordinal))
			{
				return TryParseCaret(text, out range, out error);
			}

			if (text.StartsWith(GreaterOrEqualPrefix, StringComparison.Ordinal))
			{
				string versionText = text.Substring(GreaterOrEqualPrefix.Length);
				if (!SemVer.TryParse(versionText, out SemVer lower, out error))
				{
					return false;
				}
				range = new VersionRange(RangeKind.LowerBound, lower, default, text);
				return true;
			}

			if (!SemVer.TryParse(text, out SemVer exact, out error))
			{
				error = "Unsupported version range '" + text + "'. Expected 'X.Y.Z', '^X.Y.Z', '>=X.Y.Z', or '>=X.Y.Z <A.B.C'.";
				return false;
			}
			range = new VersionRange(RangeKind.Exact, exact, default, text);
			return true;
		}

		/// <summary>Returns true when <paramref name="version" /> satisfies this range.</summary>
		public bool IsSatisfiedBy(SemVer version)
		{
			switch (m_kind)
			{
				case RangeKind.Exact:
					return version.ComparePrecedence(m_lower) == 0;
				case RangeKind.LowerBound:
					if (version.ComparePrecedence(m_lower) < 0)
					{
						return false;
					}
					return PreReleaseMatchesComparator(version);
				case RangeKind.Bounded:
				case RangeKind.Caret:
					if (version.ComparePrecedence(m_lower) < 0 || version.ComparePrecedence(m_upperExclusive) >= 0)
					{
						return false;
					}
					return PreReleaseMatchesComparator(version);
				default:
					return false;
			}
		}

		/// <inheritdoc />
		public bool Equals(VersionRange other)
		{
			if (m_kind != other.m_kind || m_lower != other.m_lower)
			{
				return false;
			}
			if (m_kind == RangeKind.Bounded || m_kind == RangeKind.Caret)
			{
				return m_upperExclusive == other.m_upperExclusive;
			}
			return true;
		}

		/// <inheritdoc />
		public override bool Equals(object obj)
		{
			return obj is VersionRange other && Equals(other);
		}

		/// <inheritdoc />
		public override int GetHashCode()
		{
			unchecked
			{
				const int HashMultiplier = 397;
				int hash = (int)m_kind;
				hash = (hash * HashMultiplier) ^ m_lower.GetHashCode();
				if (m_kind == RangeKind.Bounded || m_kind == RangeKind.Caret)
				{
					hash = (hash * HashMultiplier) ^ m_upperExclusive.GetHashCode();
				}
				return hash;
			}
		}

		/// <inheritdoc />
		public override string ToString() => Raw;

		private bool PreReleaseMatchesComparator(SemVer version)
		{
			if (!version.IsPreRelease)
			{
				return true;
			}
			// Per SemVer/npm range rules, a pre-release version only satisfies a
			// comparator set if at least one comparator carries a pre-release tag on
			// the exact same major.minor.patch tuple, preventing e.g. 2.0.0-alpha from
			// matching ^1.0.0 or >=1.0.0 <2.0.0.
			if (MatchesTupleWithPreRelease(m_lower, version))
			{
				return true;
			}
			if ((m_kind == RangeKind.Bounded || m_kind == RangeKind.Caret) && MatchesTupleWithPreRelease(m_upperExclusive, version))
			{
				return true;
			}
			return false;
		}

		private static bool MatchesTupleWithPreRelease(SemVer comparator, SemVer candidate)
		{
			return comparator.IsPreRelease
				&& comparator.Major == candidate.Major
				&& comparator.Minor == candidate.Minor
				&& comparator.Patch == candidate.Patch;
		}

		private static bool TryParseCaret(string text, out VersionRange range, out string error)
		{
			range = default;
			string versionText = text.Substring(CaretPrefix.Length);
			if (!SemVer.TryParse(versionText, out SemVer lower, out error))
			{
				return false;
			}

			SemVer upper;
			if (lower.Major > 0)
			{
				if (lower.Major == int.MaxValue)
				{
					error = "Caret major version overflows supported range.";
					return false;
				}
				upper = new SemVer(lower.Major + 1, 0, 0);
			}
			else if (lower.Minor > 0)
			{
				if (lower.Minor == int.MaxValue)
				{
					error = "Caret minor version overflows supported range.";
					return false;
				}
				upper = new SemVer(0, lower.Minor + 1, 0);
			}
			else
			{
				if (lower.Patch == int.MaxValue)
				{
					error = "Caret patch version overflows supported range.";
					return false;
				}
				upper = new SemVer(0, 0, lower.Patch + 1);
			}

			range = new VersionRange(RangeKind.Caret, lower, upper, text);
			error = null;
			return true;
		}

		private static bool TryParseBounded(string text, int spaceIndex, out VersionRange range, out string error)
		{
			range = default;
			string leftPart = text.Substring(0, spaceIndex);
			string rightPart = text.Substring(spaceIndex + 1);
			if (rightPart.IndexOf(' ') >= 0
				|| !leftPart.StartsWith(GreaterOrEqualPrefix, StringComparison.Ordinal)
				|| !rightPart.StartsWith(LessThanPrefix, StringComparison.Ordinal)
				|| rightPart.StartsWith(LessOrEqualPrefix, StringComparison.Ordinal))
			{
				error = "Unsupported version range '" + text + "'. Expected '>=X.Y.Z <A.B.C'.";
				return false;
			}

			string lowerText = leftPart.Substring(GreaterOrEqualPrefix.Length);
			string upperText = rightPart.Substring(LessThanPrefix.Length);
			if (!SemVer.TryParse(lowerText, out SemVer lower, out error)
				|| !SemVer.TryParse(upperText, out SemVer upper, out error))
			{
				return false;
			}
			if (lower.ComparePrecedence(upper) >= 0)
			{
				error = "Version range '" + text + "' has lower bound >= upper bound.";
				return false;
			}

			range = new VersionRange(RangeKind.Bounded, lower, upper, text);
			error = null;
			return true;
		}
	}
}
