using System;
using NUnit.Framework;
using RiseAndSwine.ModLoader;

namespace RiseAndSwine.Tests.ModLoader
{
	/// <summary>
	/// Unit tests for SemVer 2.0.0 parsing/precedence and the four supported
	/// manifest version range syntaxes.
	/// </summary>
	public sealed class SemVerAndRangeTests
	{
		private const int ExpectedMajor = 1;
		private const int ExpectedMinor = 2;
		private const int ExpectedPatch = 3;

		[Test]
		public void ParsesValidSemVerAndIgnoresBuildMetadataInPrecedence()
		{
			SemVer withBuild = SemVer.Parse("1.2.3-alpha.1+build.42");
			Assert.That(withBuild.Major, Is.EqualTo(ExpectedMajor));
			Assert.That(withBuild.Minor, Is.EqualTo(ExpectedMinor));
			Assert.That(withBuild.Patch, Is.EqualTo(ExpectedPatch));
			Assert.That(withBuild.PreRelease, Is.EqualTo("alpha.1"));
			Assert.That(withBuild.BuildMetadata, Is.EqualTo("build.42"));
			Assert.That(withBuild.IsPreRelease, Is.True);

			SemVer otherBuild = SemVer.Parse("1.2.3-alpha.1+build.999");
			Assert.That(withBuild == otherBuild, Is.True);
			Assert.That(withBuild.CompareTo(otherBuild), Is.EqualTo(0));
		}

		[Test]
		public void FollowsSemVer2PreReleasePrecedence()
		{
			string[] ordered =
			{
				"1.0.0-alpha",
				"1.0.0-alpha.1",
				"1.0.0-alpha.beta",
				"1.0.0-beta",
				"1.0.0-beta.2",
				"1.0.0-beta.11",
				"1.0.0-rc.1",
				"1.0.0",
			};

			for (int index = 0; index < ordered.Length - 1; index++)
			{
				SemVer lower = SemVer.Parse(ordered[index]);
				SemVer higher = SemVer.Parse(ordered[index + 1]);
				Assert.That(lower < higher, Is.True, ordered[index] + " should be < " + ordered[index + 1]);
			}
		}

		[TestCase("")]
		[TestCase("1")]
		[TestCase("1.2")]
		[TestCase("1.2.3.4")]
		[TestCase("01.2.3")]
		[TestCase("1.02.3")]
		[TestCase("1.2.03")]
		[TestCase("1.2.3-01")]
		[TestCase("1.2.3-")]
		[TestCase("1.2.3+")]
		[TestCase("1.2.3-alpha..1")]
		public void RejectsInvalidSemVer(string text)
		{
			Assert.That(SemVer.TryParse(text, out _), Is.False, "Expected failure for '" + text + "'");
		}

		[Test]
		public void ExactRangeMatchesOnlySamePrecedence()
		{
			VersionRange range = VersionRange.Parse("1.2.0");
			Assert.That(range.IsSatisfiedBy(SemVer.Parse("1.2.0")), Is.True);
			Assert.That(range.IsSatisfiedBy(SemVer.Parse("1.2.0+meta")), Is.True);
			Assert.That(range.IsSatisfiedBy(SemVer.Parse("1.2.1")), Is.False);
			Assert.That(range.IsSatisfiedBy(SemVer.Parse("1.2.0-rc.1")), Is.False);
		}

		[Test]
		public void CaretRangeHandlesMajorZeroMinorLockingPerPublicApiSpec()
		{
			VersionRange zeroThree = VersionRange.Parse("^0.3.0");
			Assert.That(zeroThree.IsSatisfiedBy(SemVer.Parse("0.3.0")), Is.True);
			Assert.That(zeroThree.IsSatisfiedBy(SemVer.Parse("0.3.5")), Is.True);
			Assert.That(zeroThree.IsSatisfiedBy(SemVer.Parse("0.2.9")), Is.False);
			Assert.That(zeroThree.IsSatisfiedBy(SemVer.Parse("0.4.0")), Is.False);
			Assert.That(zeroThree.IsSatisfiedBy(SemVer.Parse("0.4.0-alpha.1")), Is.False);
			Assert.That(zeroThree.IsSatisfiedBy(SemVer.Parse("1.0.0")), Is.False);

			VersionRange zeroZeroThree = VersionRange.Parse("^0.0.3");
			Assert.That(zeroZeroThree.IsSatisfiedBy(SemVer.Parse("0.0.3")), Is.True);
			Assert.That(zeroZeroThree.IsSatisfiedBy(SemVer.Parse("0.0.2")), Is.False);
			Assert.That(zeroZeroThree.IsSatisfiedBy(SemVer.Parse("0.0.4")), Is.False);

			VersionRange oneTwo = VersionRange.Parse("^1.2.0");
			Assert.That(oneTwo.IsSatisfiedBy(SemVer.Parse("1.2.0")), Is.True);
			Assert.That(oneTwo.IsSatisfiedBy(SemVer.Parse("1.9.4")), Is.True);
			Assert.That(oneTwo.IsSatisfiedBy(SemVer.Parse("1.1.9")), Is.False);
			Assert.That(oneTwo.IsSatisfiedBy(SemVer.Parse("2.0.0-alpha.1")), Is.False);
			Assert.That(oneTwo.IsSatisfiedBy(SemVer.Parse("2.0.0")), Is.False);
		}

		[Test]
		public void LowerBoundAndBoundedRangesCheckBoundsAndPreReleases()
		{
			VersionRange lowerOnly = VersionRange.Parse(">=1.2.0");
			Assert.That(lowerOnly.IsSatisfiedBy(SemVer.Parse("1.2.0")), Is.True);
			Assert.That(lowerOnly.IsSatisfiedBy(SemVer.Parse("5.0.0")), Is.True);
			Assert.That(lowerOnly.IsSatisfiedBy(SemVer.Parse("1.1.9")), Is.False);
			Assert.That(lowerOnly.IsSatisfiedBy(SemVer.Parse("2.0.0-alpha.1")), Is.False);

			VersionRange bounded = VersionRange.Parse(">=1.2.0 <2.0.0");
			Assert.That(bounded.IsSatisfiedBy(SemVer.Parse("1.2.0")), Is.True);
			Assert.That(bounded.IsSatisfiedBy(SemVer.Parse("1.9.9")), Is.True);
			Assert.That(bounded.IsSatisfiedBy(SemVer.Parse("1.1.9")), Is.False);
			Assert.That(bounded.IsSatisfiedBy(SemVer.Parse("2.0.0-alpha.1")), Is.False);
			Assert.That(bounded.IsSatisfiedBy(SemVer.Parse("2.0.0")), Is.False);
		}

		[TestCase("")]
		[TestCase("~1.2.0")]
		[TestCase("<=1.2.0")]
		[TestCase("<2.0.0")]
		[TestCase(">1.2.0")]
		[TestCase("*")]
		[TestCase("1.2.x")]
		[TestCase("1.0.0 || 2.0.0")]
		[TestCase("^ 1.2.0")]
		[TestCase(">= 1.2.0")]
		[TestCase(">=2.0.0 <1.0.0")]
		[TestCase(" ^1.2.0")]
		public void RejectsUnsupportedRangeForms(string text)
		{
			Assert.That(VersionRange.TryParse(text, out _), Is.False, "Expected range rejection for '" + text + "'");
		}
	}
}
