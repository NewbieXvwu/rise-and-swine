using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>
	/// Every field that replaced a transform.Find (H5 3a, [FormerFindPath])
	/// is listed in FindMigrations.txt, which FindClassifier's `rewrite`
	/// writes with the fields and its `check-migrations` compares with the
	/// code too, so a guard that finds no field passes only when none is
	/// listed. Each one is set on every prefab that uses its script, nested
	/// instances and variants included, and is the object
	/// Transform.Find(path) returns from the component's transform there,
	/// with no other sibling of that name. The check lives in the predefined
	/// Editor assembly, which an asmdef test cannot reference, so it is
	/// called through reflection, as PressActionTests does. It reads prefabs
	/// as assets and runs no game code. Scenes are not opened: a scene
	/// object with a migrated script is reported here, and
	/// `check-migrations` checks the prefab instances in scenes from their
	/// YAML.
	/// </summary>
	public sealed class FindMigrationTests : NameGuardTest
	{
		private const string ManifestPath = "Assets/Tests/NameGuards/FindMigrations.txt";

		private static readonly Type s_checks = Type.GetType("RiseAndSwine.EditorTools.FindMigration, Assembly-CSharp-Editor", true);

		[Test]
		public void MigratedFieldsAreTheListedOnesAndPointAtTheFindTarget()
		{
			string[] expected = File.ReadAllLines(ManifestPath)
				.Where(line => line.Length > 0 && !line.StartsWith("#", StringComparison.Ordinal))
				.ToArray();
			string error = (string)s_checks.GetMethod("CheckPrefabs").Invoke(null, new object[] { expected });
			Assert.IsNull(error, error);
		}
	}
}
