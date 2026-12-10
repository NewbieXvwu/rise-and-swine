using System;
using NUnit.Framework;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>
	/// Every field that replaced a transform.Find (H5 3a, [FormerFindPath])
	/// is set on every prefab that uses its script, nested instances and
	/// variants included, and is the object Transform.Find(path) returns from
	/// the component's transform there, with no other sibling of that name.
	/// The check lives in the predefined Editor assembly, which an asmdef test
	/// cannot reference, so it is called through reflection, as
	/// PressActionTests does. It reads prefabs as assets and runs no game
	/// code. Scenes are not opened: a scene object with a migrated script is
	/// reported, and FindClassifier's `rewrite` refuses a script that any
	/// scene uses, prefab instances included.
	/// </summary>
	public sealed class FindMigrationTests : NameGuardTest
	{
		private static readonly Type s_checks = Type.GetType("RiseAndSwine.EditorTools.FindMigration, Assembly-CSharp-Editor", true);

		[Test]
		public void MigratedFieldsPointAtTheFindTarget()
		{
			string error = (string)s_checks.GetMethod("CheckPrefabs").Invoke(null, null);
			Assert.IsNull(error, error);
		}
	}
}
