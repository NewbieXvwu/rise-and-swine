using System;
using NUnit.Framework;
using UnityEngine;

namespace RiseAndSwine.Modding.Tests
{
	/// <summary>Verifies that Unity's serializer preserves a resource ID.</summary>
	public sealed class ResourceIdSerializationTests
	{
		/// <summary>Holds one resource ID for the JsonUtility round trip.</summary>
		[Serializable]
		public sealed class Holder
		{
			public ResourceId Id;
		}

		[Test]
		public void JsonUtilityRoundTripsAValidValue()
		{
			Holder holder = new Holder { Id = ResourceId.Parse("rs:episode_1/level_05") };

			string json = JsonUtility.ToJson(holder);
			StringAssert.Contains("rs:episode_1/level_05", json);

			Holder restored = JsonUtility.FromJson<Holder>(json);

			Assert.IsTrue(restored.Id.IsValid);
			Assert.AreEqual(holder.Id, restored.Id);
			Assert.AreEqual("rs:episode_1/level_05", restored.Id.ToString());
		}

		[Test]
		public void JsonUtilityRoundTripsNone()
		{
			Holder holder = new Holder { Id = ResourceId.None };

			Holder restored = JsonUtility.FromJson<Holder>(JsonUtility.ToJson(holder));

			Assert.IsFalse(restored.Id.IsValid);
			Assert.AreEqual(ResourceId.None, restored.Id);
			Assert.IsTrue(restored.Id == ResourceId.None);
			Assert.AreEqual(ResourceId.None.GetHashCode(), restored.Id.GetHashCode());
			Assert.AreEqual(string.Empty, restored.Id.ToString());
		}

		[Test]
		public void JsonUtilityRoundTripsDefault()
		{
			Holder holder = new Holder();
			Assert.AreEqual(default(ResourceId), holder.Id);

			Holder restored = JsonUtility.FromJson<Holder>(JsonUtility.ToJson(holder));

			Assert.IsFalse(restored.Id.IsValid);
			Assert.AreEqual(default(ResourceId), restored.Id);
			Assert.IsTrue(restored.Id == default(ResourceId));
			Assert.AreEqual(0, restored.Id.GetHashCode());
		}

		[Test]
		public void AValueLoadedFromJsonEqualsTheParsedValue()
		{
			Holder holder = new Holder { Id = ResourceId.Parse("rs:balloon") };

			ResourceId loaded = JsonUtility.FromJson<Holder>(JsonUtility.ToJson(holder)).Id;
			ResourceId parsed = ResourceId.Parse("rs:balloon");

			Assert.AreEqual(parsed, loaded);
			Assert.IsTrue(parsed == loaded);
			Assert.AreEqual(parsed.GetHashCode(), loaded.GetHashCode());
		}

		[Test]
		public void AValueLoadedFromJsonIsInterned()
		{
			// Built at run time and interned before the load, as another
			// instance than the one the parser makes: the field holds the pooled
			// instance only if the interned string was written back into it.
			// With an empty pool entry the parser's own string would be pooled,
			// and a callback run on a copy of the struct would still pass.
			string pooled = string.Intern("rs:interning_probe_" + Guid.NewGuid().ToString("N"));

			ResourceId loaded = JsonUtility.FromJson<Holder>("{\"Id\":{\"m_value\":\"" + pooled + "\"}}").Id;

			Assert.AreEqual(pooled, loaded.ToString());
			Assert.AreSame(pooled, loaded.ToString());
		}
	}
}
