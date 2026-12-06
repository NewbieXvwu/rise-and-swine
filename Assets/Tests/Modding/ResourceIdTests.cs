using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;

namespace RiseAndSwine.Modding.Tests
{
	/// <summary>Tests the resource ID format, interning, equality and default value.</summary>
	public sealed class ResourceIdTests
	{
		private const int MaxIdLength = 128;
		private const string VanillaNamespace = "rs";
		private const string VanillaPartPath = "balloon";

		private static readonly FieldInfo s_valueField = typeof(ResourceId).GetField("m_value", BindingFlags.Instance | BindingFlags.NonPublic);

		[Test]
		public void ParseAcceptsVanillaAndModIds()
		{
			AssertValid("rs:balloon");
			AssertValid("rs:episode_1/level_05");
			AssertValid("mymod:jetpack");
			AssertValid("a:0");
			AssertValid("1_mod:part_2/skin_3");
		}

		[Test]
		public void ParseAcceptsTheMaximumLength()
		{
			string id = VanillaNamespace + ":" + new string('a', MaxIdLength - VanillaNamespace.Length - 1);
			Assert.AreEqual(MaxIdLength, id.Length);
			AssertValid(id);
		}

		[Test]
		public void ParseRejectsAnIdOneCharacterTooLong()
		{
			string id = VanillaNamespace + ":" + new string('a', MaxIdLength - VanillaNamespace.Length);
			Assert.AreEqual(MaxIdLength + 1, id.Length);
			Assert.Throws<FormatException>(() => ResourceId.Parse(id));
		}

		[Test]
		public void ParseRejectsNull()
		{
			Assert.Throws<ArgumentNullException>(() => ResourceId.Parse(null));
		}

		[Test]
		public void ParseErrorMessageTruncatesLongInput()
		{
			string input = new string('A', MaxIdLength * 2);

			FormatException error = Assert.Throws<FormatException>(() => ResourceId.Parse(input));

			StringAssert.Contains("...", error.Message);
			Assert.Less(error.Message.Length, input.Length);
		}

		[TestCase("")]
		[TestCase("rs")]
		[TestCase("rs:")]
		[TestCase(":balloon")]
		[TestCase("rs:balloon/")]
		[TestCase("rs:/balloon")]
		[TestCase("rs:balloon//skin")]
		[TestCase("rs:Balloon")]
		[TestCase("RS:balloon")]
		[TestCase("rs:balloon-skin")]
		[TestCase("rs:balloon skin")]
		[TestCase("rs:balloon:skin")]
		[TestCase("rs:balloon.skin")]
		[TestCase("rs:\u00e9")]
		[TestCase("/balloon")]
		public void ParseRejectsMalformedIds(string value)
		{
			Assert.Throws<FormatException>(() => ResourceId.Parse(value));
		}

		[Test]
		public void TryParseMatchesParseWithoutThrowing()
		{
			Assert.IsTrue(ResourceId.TryParse("rs:balloon", out ResourceId id));
			Assert.AreEqual(ResourceId.Parse("rs:balloon"), id);

			Assert.IsFalse(ResourceId.TryParse("rs:Balloon", out ResourceId invalid));
			Assert.AreEqual(ResourceId.None, invalid);

			Assert.IsFalse(ResourceId.TryParse(null, out ResourceId missing));
			Assert.AreEqual(ResourceId.None, missing);
		}

		[Test]
		public void ParseInternsEqualValues()
		{
			string first = new string((VanillaNamespace + ":" + VanillaPartPath).ToCharArray());
			string second = new string((VanillaNamespace + ":" + VanillaPartPath).ToCharArray());
			Assert.AreNotSame(first, second);

			ResourceId left = ResourceId.Parse(first);
			ResourceId right = ResourceId.Parse(second);

			Assert.AreSame(ValueOf(left), ValueOf(right));
			Assert.AreEqual(left, right);
		}

		[Test]
		public void DefaultValueIsNone()
		{
			ResourceId none = default;

			Assert.IsFalse(none.IsValid);
			Assert.AreEqual(ResourceId.None, none);
			Assert.IsTrue(none == ResourceId.None);
			Assert.IsFalse(none != ResourceId.None);
			Assert.AreEqual(string.Empty, none.ToString());
			Assert.AreEqual(0, none.GetHashCode());
		}

		[Test]
		public void AnEmptyStringValueEqualsNone()
		{
			ResourceId empty = WithValue(string.Empty);

			Assert.IsFalse(empty.IsValid);
			Assert.AreEqual(ResourceId.None, empty);
			Assert.IsTrue(empty == ResourceId.None);
			Assert.AreEqual(ResourceId.None.GetHashCode(), empty.GetHashCode());
			Assert.AreEqual(string.Empty, empty.ToString());
		}

		[Test]
		public void EqualityAndHashCodeUseTheValue()
		{
			ResourceId first = ResourceId.Parse("rs:balloon");
			ResourceId second = ResourceId.Parse("rs:balloon");
			ResourceId other = ResourceId.Parse("rs:balloons_2");

			Assert.IsTrue(first.Equals(second));
			Assert.IsTrue(first.Equals((object)second));
			Assert.IsTrue(first == second);
			Assert.IsFalse(first != second);
			Assert.AreEqual(first.GetHashCode(), second.GetHashCode());

			Assert.IsFalse(first.Equals(other));
			Assert.IsFalse(first.Equals("rs:balloon"));
			Assert.IsTrue(first != other);
		}

		[Test]
		public void DictionaryLookupUsesAnIdenticalValue()
		{
			Dictionary<ResourceId, string> names = new Dictionary<ResourceId, string>
			{
				{ ResourceId.Parse("rs:balloon"), "balloon" },
			};

			Assert.AreEqual("balloon", names[ResourceId.Parse("rs:balloon")]);
		}

		private static void AssertValid(string value)
		{
			ResourceId id = ResourceId.Parse(value);

			Assert.IsTrue(id.IsValid);
			Assert.AreEqual(value, id.ToString());
		}

		private static ResourceId WithValue(string value)
		{
			object box = new ResourceId();
			s_valueField.SetValue(box, value);
			return (ResourceId)box;
		}

		private static string ValueOf(ResourceId id)
		{
			return (string)s_valueField.GetValue(id);
		}
	}
}
