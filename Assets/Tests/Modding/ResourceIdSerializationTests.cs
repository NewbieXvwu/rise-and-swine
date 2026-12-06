using System;
using NUnit.Framework;
using RiseAndSwine.Modding;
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
		public void JsonUtilityRoundTripsTheValue()
		{
			Holder holder = new Holder { Id = ResourceId.Parse("rs:episode_1/level_05") };

			string json = JsonUtility.ToJson(holder);
			StringAssert.Contains("rs:episode_1/level_05", json);

			Holder restored = JsonUtility.FromJson<Holder>(json);

			Assert.IsTrue(restored.Id.IsValid);
			Assert.AreEqual(holder.Id, restored.Id);
			Assert.AreEqual("rs:episode_1/level_05", restored.Id.ToString());
		}
	}
}
