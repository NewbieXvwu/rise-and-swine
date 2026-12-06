using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Modding.Tests
{
	/// <summary>An in-memory definition the registry tests can register.</summary>
	public sealed class TestContent : ContentDefinition
	{
		/// <summary>Creates a definition with the given identity.</summary>
		public static TestContent Create(string id)
		{
			TestContent content = CreateInstance<TestContent>();
			content.SetId(ResourceId.Parse(id));
			return content;
		}

		/// <summary>Creates a definition with no identity.</summary>
		public static TestContent Create()
		{
			return CreateInstance<TestContent>();
		}
	}

	/// <summary>Tests registration order, lookup, freezing, duplicates and error logs.</summary>
	public sealed class RegistryTests
	{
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

		private TestContent Create(string id)
		{
			TestContent content = TestContent.Create(id);
			m_created.Add(content);
			return content;
		}

		private TestContent Create()
		{
			TestContent content = TestContent.Create();
			m_created.Add(content);
			return content;
		}
	}
}
