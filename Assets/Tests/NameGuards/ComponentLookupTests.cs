using System;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Tests.NameGuards.Probes;
using UnityEngine;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>Checks that level data finds components by their short class name.</summary>
	// ObjectDeserializer.ReadObject strips a level data component name to its
	// class name, calls obj.GetComponent(text), and falls back to
	// ComponentHelper.GetComponentTypeByName(text); LevelLoader reaches the same
	// path through ObjectDeserializer.ReadFile. Both look the class up by its
	// short name, which the H3 namespace pass depends on (prerequisite P4). The
	// probe is in the test-only Probes assembly so the game never references it.
	public sealed class ComponentLookupTests : NameGuardTest
	{
		private const string ProbeName = nameof(NamespacedLookupProbe);

		[Test]
		public void GetComponentFindsANamespacedComponentByShortName()
		{
			GameObject gameObject = new GameObject("namespaced lookup probe");
			try
			{
				NamespacedLookupProbe probe = gameObject.AddComponent<NamespacedLookupProbe>();
				Assert.AreSame(probe, gameObject.GetComponent(ProbeName), "GameObject.GetComponent(string) did not find a namespaced component by its class name");
				Assert.AreSame(probe, gameObject.GetComponent(typeof(NamespacedLookupProbe)), "GetComponent(Type) found another component");
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(gameObject);
			}
		}

		[Test]
		public void ComponentHelperFindsANamespacedComponentByShortName()
		{
			Type helper = Type.GetType("RiseAndSwine.Core.ComponentHelper, Assembly-CSharp", throwOnError: true);
			MethodInfo lookup = helper.GetMethod("GetComponentTypeByName", BindingFlags.Public | BindingFlags.Static);
			Assert.IsNotNull(lookup, "ComponentHelper.GetComponentTypeByName was not found");
			Assert.AreSame(typeof(NamespacedLookupProbe), lookup.Invoke(null, new object[] { ProbeName }), "ComponentHelper.GetComponentTypeByName did not find a namespaced component by its class name");
		}
	}
}
