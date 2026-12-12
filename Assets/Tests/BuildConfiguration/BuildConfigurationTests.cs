using System;
using System.Reflection;
using NUnit.Framework;

namespace RiseAndSwine.Tests
{
	/// <summary>Checks the build configuration reader against the values captured from the old one.</summary>
	// The test assembly cannot reference the predefined Assembly-CSharp, so every
	// read goes through the editor-only BuildConfigurationTestSupport class.
	public sealed class BuildConfigurationTests
	{
		private const string SupportTypeName = "RiseAndSwine.TestSupport.BuildConfigurationTestSupport, Assembly-CSharp";
		private static readonly Type SupportType = Type.GetType(SupportTypeName, throwOnError: true);

		private static readonly string[] ExpectedShipped =
		{
			"EnableRovioNews=True",
			"EnableCheats=True",
			"LessCheats=False",
			"EnableTrialModeSimulation=False",
			"SvnRevision=12577",
			"ApplicationVersion=2.3.6",
			"BuildTypeChina=False",
			"BuildTypeAppUp=False",
			"BuildTypeHD=True",
			"BuildTypeContentLimited=False",
			"DevelopmentBuild=False",
			"ScriptDebugging=False"
		};

		[Test]
		public void ShippedConfigurationMatchesCapturedValues()
		{
			Assert.That(Read("ShippedNew"), Is.EqualTo(ExpectedShipped),
				"The shipped gameConfig.bytes no longer produces the values captured from the JsonFx reader.");
		}

		[Test]
		public void MismatchedAppUpCaseDoesNotBind()
		{
			string[] actual = Read("ParseNew", "{\"BuildTypeAppup\": true}");
			Assert.That(actual[7], Is.EqualTo("BuildTypeAppUp=False"),
				"BuildTypeAppup must not bind to BuildTypeAppUp.");
		}

		[Test]
		public void ExactAppUpCaseBinds()
		{
			string[] actual = Read("ParseNew", "{\"BuildTypeAppUp\": true}");
			Assert.That(actual[7], Is.EqualTo("BuildTypeAppUp=True"),
				"The exact BuildTypeAppUp member did not bind.");
		}

		[Test]
		public void DuplicateMembersUseTheLastValue()
		{
			string json = "{\"EnableCheats\": true, \"EnableCheats\": false}";
			string[] actual = Read("ParseNew", json);
			Assert.That(actual[1], Is.EqualTo("EnableCheats=False"),
				"A later duplicate must overwrite the earlier value.");
		}

		private static string[] Read(string methodName, params object[] arguments)
		{
			MethodInfo method = null;
			foreach (MethodInfo candidate in SupportType.GetMethods(BindingFlags.Public | BindingFlags.Static))
			{
				if (candidate.Name == methodName && candidate.GetParameters().Length == arguments.Length)
				{
					method = candidate;
					break;
				}
			}
			Assert.That(method, Is.Not.Null, "Missing BuildConfigurationTestSupport." + methodName);
			return (string[])method.Invoke(null, arguments);
		}
	}
}
