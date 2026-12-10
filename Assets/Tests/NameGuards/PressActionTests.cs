using System;
using System.Reflection;
using NUnit.Framework;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>
	/// A button's PressAction as Unity binds it in prefabs
	/// (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md).
	/// The check lives in the predefined Editor assembly, which an asmdef test
	/// cannot reference, so it is called through reflection, as LevelBakeTests
	/// does. It reads prefabs as assets and runs no game code. Scenes are not
	/// opened; namecheck checks their YAML.
	/// </summary>
	public sealed class PressActionTests : NameGuardTest
	{
		private static readonly Type s_checks = Type.GetType("RiseAndSwine.EditorTools.PressActionAssetChecks, Assembly-CSharp-Editor", true);

		[Test]
		public void PrefabActionsAreBound()
		{
			AssertPasses(s_checks.GetMethod("CheckPrefabs"));
		}

		private static void AssertPasses(MethodInfo check, params object[] arguments)
		{
			string error = (string)check.Invoke(null, arguments);
			Assert.IsNull(error, error);
		}
	}
}
