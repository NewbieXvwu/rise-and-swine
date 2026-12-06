using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Modding.Tests
{
	/// <summary>Tests registration order, lookup, freezing, duplicates and error logs.</summary>
	public sealed class RegistryTests
	{
		private static readonly FieldInfo s_valueField = typeof(ResourceId).GetField("m_value", BindingFlags.Instance | BindingFlags.NonPublic);

		private readonly List<ContentDefinition> m_created = new List<ContentDefinition>();
		private Registry<TestContent> m_registry;

		[SetUp]
		public void SetUp()
		{
			m_registry = new Registry<TestContent>();
		}

		[TearDown]
		public void TearDown()
		{
			foreach (ContentDefinition definition in m_created)
			{
				UnityEngine.Object.DestroyImmediate(definition);
			}
			m_created.Clear();
			m_registry = null;
		}

		[Test]
		public void AllReturnsDefinitionsInRegistrationOrder()
		{
			TestContent first = Create("rs:first");
			TestContent second = Create("rs:second");
			TestContent third = Create("rs:third");

			m_registry.Register(first);
			m_registry.Register(third);
			m_registry.Register(second);

			CollectionAssert.AreEqual(new[] { first, third, second }, m_registry.All);
		}

		[Test]
		public void TryGetDoesNotLogWhenTheIdIsAbsent()
		{
			Assert.IsFalse(m_registry.TryGet(ResourceId.Parse("rs:missing"), out TestContent definition));
			Assert.IsNull(definition);
			LogAssert.NoUnexpectedReceived();
		}

		[Test]
		public void GetLogsAnErrorWhenTheIdIsAbsent()
		{
			ResourceId missing = ResourceId.Parse("rs:missing");

			LogAssert.Expect(LogType.Error, new Regex("Registry<TestContent> has no definition for 'rs:missing'"));

			Assert.Throws<KeyNotFoundException>(() => m_registry.Get(missing));
		}

		[Test]
		public void RegisteringADuplicateLogsAndThrowsWithoutChangingTheRegistry()
		{
			TestContent first = Create("rs:balloon");
			TestContent duplicate = Create("rs:balloon");
			m_registry.Register(first);

			LogAssert.Expect(LogType.Error, new Regex("already contains a definition for 'rs:balloon'"));

			Assert.Throws<ArgumentException>(() => m_registry.Register(duplicate));
			Assert.AreEqual(1, m_registry.All.Count);
			Assert.AreSame(first, m_registry.Get(ResourceId.Parse("rs:balloon")));
		}

		[Test]
		public void RegisteringAnInvalidIdLogsAndThrows()
		{
			TestContent invalid = Create();

			LogAssert.Expect(LogType.Error, new Regex("invalid resource ID"));

			Assert.Throws<ArgumentException>(() => m_registry.Register(invalid));
			Assert.AreEqual(0, m_registry.All.Count);
		}

		[Test]
		public void RegisteringNullLogsAndThrows()
		{
			LogAssert.Expect(LogType.Error, new Regex("cannot register a null definition"));

			Assert.Throws<ArgumentNullException>(() => m_registry.Register(null));
			Assert.AreEqual(0, m_registry.All.Count);
		}

		[Test]
		public void FreezePreventsFurtherRegistrations()
		{
			TestContent first = Create("rs:first");
			TestContent second = Create("rs:second");
			m_registry.Register(first);
			m_registry.Freeze();

			LogAssert.Expect(LogType.Error, new Regex("is frozen"));

			Assert.Throws<InvalidOperationException>(() => m_registry.Register(second));
			Assert.AreEqual(1, m_registry.All.Count);
			Assert.AreSame(first, m_registry.Get(ResourceId.Parse("rs:first")));
		}

		[Test]
		public void FreezeIsIdempotent()
		{
			TestContent content = Create("rs:first");
			m_registry.Register(content);

			m_registry.Freeze();
			m_registry.Freeze();

			Assert.AreEqual(1, m_registry.All.Count);
			Assert.AreSame(content, m_registry.Get(ResourceId.Parse("rs:first")));
		}

		[Test]
		public void GetWorksAfterFreeze()
		{
			TestContent content = Create("rs:first");
			m_registry.Register(content);
			m_registry.Freeze();

			Assert.AreSame(content, m_registry.Get(ResourceId.Parse("rs:first")));
		}

		[Test]
		public void LookupFindsADefinitionRegisteredWithANonInternedId()
		{
			ResourceId serialized = NonInterned("rs:balloon");
			AssertNotInterned(serialized);

			TestContent content = Create(serialized);
			m_registry.Register(content);

			Assert.AreSame(content, m_registry.Get(ResourceId.Parse("rs:balloon")));
		}

		[Test]
		public void LookupFindsAnInternedDefinitionByANonInternedId()
		{
			TestContent content = Create("rs:balloon");
			m_registry.Register(content);

			ResourceId probe = NonInterned("rs:balloon");
			AssertNotInterned(probe);

			Assert.AreSame(content, m_registry.Get(probe));
		}

		[Test]
		public void SettingTheIdTwiceLogsAndThrows()
		{
			TestContent content = Create("rs:balloon");

			LogAssert.Expect(LogType.Error, new Regex("already has the resource ID"));

			Assert.Throws<InvalidOperationException>(() => content.AssignId(ResourceId.Parse("rs:fan")));
			Assert.AreEqual("rs:balloon", content.Id.ToString());
		}

		[Test]
		public void SettingTheIdAfterRegistrationLogsAndThrows()
		{
			TestContent content = Create("rs:balloon");
			m_registry.Register(content);

			LogAssert.Expect(LogType.Error, new Regex("already has the resource ID"));

			Assert.Throws<InvalidOperationException>(() => content.AssignId(ResourceId.Parse("rs:fan")));
			Assert.AreSame(content, m_registry.Get(ResourceId.Parse("rs:balloon")));
		}

		private TestContent Create(string id)
		{
			return Track(TestContent.Create(id));
		}

		private TestContent Create(ResourceId id)
		{
			return Track(TestContent.Create(id));
		}

		private TestContent Create()
		{
			return Track(TestContent.Create());
		}

		private TestContent Track(TestContent content)
		{
			m_created.Add(content);
			return content;
		}

		private static ResourceId NonInterned(string id)
		{
			// new string(char[]) is never interned. JsonUtility can hand back a
			// value whose content matches an interned literal, and
			// string.IsInterned reports that by value, so it cannot prove the
			// non-interned reference path.
			object box = new ResourceId();
			s_valueField.SetValue(box, new string(id.ToCharArray()));
			return (ResourceId)box;
		}

		private static void AssertNotInterned(ResourceId id)
		{
			// string.IsInterned matches by value and returns the interned literal,
			// so only a reference comparison shows whether this value is interned.
			string stored = ValueOf(id);
			Assert.IsFalse(ReferenceEquals(stored, string.IsInterned(stored)));
		}

		private static string ValueOf(ResourceId id)
		{
			return (string)s_valueField.GetValue(id);
		}
	}
}
