using UnityEngine;

namespace RiseAndSwine.Modding.Tests
{
	/// <summary>An in-memory definition the registry tests can register.</summary>
	public sealed class TestContent : ContentDefinition
	{
		/// <summary>Creates a definition with the given identity.</summary>
		public static TestContent Create(string id)
		{
			return Create(ResourceId.Parse(id));
		}

		/// <summary>Creates a definition with an identity that may not be interned.</summary>
		public static TestContent Create(ResourceId id)
		{
			TestContent content = CreateInstance<TestContent>();
			content.SetId(id);
			return content;
		}

		/// <summary>Creates a definition with no identity.</summary>
		public static TestContent Create()
		{
			return CreateInstance<TestContent>();
		}

		/// <summary>Calls the protected setter so the tests can check its contract.</summary>
		public void AssignId(ResourceId id)
		{
			SetId(id);
		}
	}
}
