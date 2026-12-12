using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks that NeatLayout no longer runs in Edit mode.</summary>
	// NeatLayout lays out its children in OnEnable. With [ExecuteInEditMode] that
	// also ran when MainMenu was opened or saved, moving three buttons by 1.5
	// local units and writing the positions back. Runtime layout must stay, so the
	// guard is that the component no longer runs in edit mode at all.
	public sealed class NeatLayoutEditModeTests
	{
		[Test]
		public void NeatLayoutDoesNotRunInEditMode()
		{
			Type type = Type.GetType("RiseAndSwine.Ui.NeatLayout, Assembly-CSharp", throwOnError: true);
			Assert.IsNull(type.GetCustomAttribute<ExecuteInEditMode>(), "NeatLayout must not run in edit mode");

			var root = new GameObject("NeatLayoutProbe");
			try
			{
				var child = new GameObject("Child");
				child.transform.SetParent(root.transform, false);
				child.AddComponent<MeshRenderer>();
				var position = new Vector3(1.25f, 2.5f, 0.5f);
				child.transform.localPosition = position;

				root.AddComponent(type);

				Assert.AreEqual(position, child.transform.localPosition, "edit mode must leave serialized positions alone");
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(root);
			}
		}
	}
}
