using System.Text;
using NUnit.Framework;
using RiseAndSwine.ModLoader;

namespace RiseAndSwine.ModLoaderTests
{
	/// <summary>
	/// Unit tests for <see cref="ModManifestParser" /> covering valid format-1 manifests,
	/// unknown field warnings, size/depth bounds, self-reference errors, and path/field validation.
	/// </summary>
	public sealed class ModManifestParserTests
	{
		private const int DepthOverLimit = 9;
		private const int ExceededStringPadding = 1;

		[Test]
		public void ParsesCompleteValidFormat1Manifest()
		{
			const string Json = @"{
				""format"": 1,
				""id"": ""bigwheels"",
				""version"": ""1.2.0-rc.1+42"",
				""name"": ""Big Wheels"",
				""description"": ""Heavier wheels."",
				""authors"": [""Alice"", ""Bob""],
				""api"": ""^0.1.0"",
				""game"": "">=1.0.0 <3.0.0"",
				""dependencies"": { ""otherlib"": ""^0.3.0"" },
				""loadAfter"": [""somemod""],
				""bundles"": [""bigwheels""],
				""assemblies"": [""BigWheels.dll""]
			}";

			ModManifestParseResult result = ModManifestParser.Parse(Json, "bigwheels");
			Assert.That(result.IsSuccess, Is.True, result.ErrorMessage);
			Assert.That(result.Warnings, Is.Empty);
			Assert.That(result.Manifest.Format, Is.EqualTo(1));
			Assert.That(result.Manifest.Id, Is.EqualTo("bigwheels"));
			Assert.That(result.Manifest.Version, Is.EqualTo(SemVer.Parse("1.2.0-rc.1")));
			Assert.That(result.Manifest.Name, Is.EqualTo("Big Wheels"));
			Assert.That(result.Manifest.Description, Is.EqualTo("Heavier wheels."));
			CollectionAssert.AreEqual(new[] { "Alice", "Bob" }, result.Manifest.Authors);
			Assert.That(result.Manifest.Api.Raw, Is.EqualTo("^0.1.0"));
			Assert.That(result.Manifest.Game.Value.Raw, Is.EqualTo(">=1.0.0 <3.0.0"));
			Assert.That(result.Manifest.DependencyMap["otherlib"].Raw, Is.EqualTo("^0.3.0"));
			CollectionAssert.AreEqual(new[] { "somemod" }, result.Manifest.LoadAfter);
			CollectionAssert.AreEqual(new[] { "bigwheels" }, result.Manifest.Bundles);
			CollectionAssert.AreEqual(new[] { "BigWheels.dll" }, result.Manifest.Assemblies);
			Assert.That(result.Manifest.DeclaresAssemblies, Is.True);
		}

		[Test]
		public void UnknownFieldsEmitWarningsWithoutFailing()
		{
			const string Json = @"{
				""format"": 1,
				""id"": ""warnmod"",
				""version"": ""1.0.0"",
				""name"": ""Warn Mod"",
				""api"": ""^0.1.0"",
				""futureA"": 1,
				""futureB"": { ""nested"": true }
			}";

			ModManifestParseResult result = ModManifestParser.Parse(Json, "warnmod");
			Assert.That(result.IsSuccess, Is.True, result.ErrorMessage);
			Assert.That(result.Warnings.Count, Is.EqualTo(2));
			Assert.That(result.Warnings[0], Does.Contain("futureA"));
			Assert.That(result.Warnings[1], Does.Contain("futureB"));
		}

		[Test]
		public void AcceptsDepthAtLimitAndRejectsTooDeepJson()
		{
			string atLimit = BuildNestedJson("deep_ok", ModManifest.MaxJsonDepth);
			ModManifestParseResult okResult = ModManifestParser.Parse(atLimit, "deep_ok");
			Assert.That(okResult.IsSuccess, Is.True, okResult.ErrorMessage);

			string overLimit = BuildNestedJson("deep_bad", DepthOverLimit);
			ModManifestParseResult failResult = ModManifestParser.Parse(overLimit, "deep_bad");
			Assert.That(failResult.IsSuccess, Is.False);
			Assert.That(failResult.ErrorKind, Is.EqualTo(ModDisableReasonKind.JsonTooDeep));
		}

		[Test]
		public void RejectsFieldLengthsOverLimits()
		{
			string overName = new string('a', ModManifest.MaxNameLength + ExceededStringPadding);
			string badNameJson = "{\"format\":1,\"id\":\"long_name\",\"version\":\"1.0.0\",\"name\":\"" + overName + "\",\"api\":\"^0.1.0\"}";
			ModManifestParseResult nameResult = ModManifestParser.Parse(badNameJson, "long_name");
			Assert.That(nameResult.IsSuccess, Is.False);
			Assert.That(nameResult.ErrorKind, Is.EqualTo(ModDisableReasonKind.FieldTooLong));

			string overDesc = new string('d', ModManifest.MaxDescriptionLength + ExceededStringPadding);
			string badDescJson = "{\"format\":1,\"id\":\"long_desc\",\"version\":\"1.0.0\",\"name\":\"Desc\",\"description\":\"" + overDesc + "\",\"api\":\"^0.1.0\"}";
			ModManifestParseResult descResult = ModManifestParser.Parse(badDescJson, "long_desc");
			Assert.That(descResult.IsSuccess, Is.False);
			Assert.That(descResult.ErrorKind, Is.EqualTo(ModDisableReasonKind.FieldTooLong));

			var authors = new string[ModManifest.MaxAuthorsCount + ExceededStringPadding];
			for (int index = 0; index < authors.Length; index++)
			{
				authors[index] = "\"a" + index + "\"";
			}
			string badAuthorsJson = "{\"format\":1,\"id\":\"many_authors\",\"version\":\"1.0.0\",\"name\":\"Authors\",\"authors\":[" + string.Join(",", authors) + "],\"api\":\"^0.1.0\"}";
			ModManifestParseResult authorsResult = ModManifestParser.Parse(badAuthorsJson, "many_authors");
			Assert.That(authorsResult.IsSuccess, Is.False);
			Assert.That(authorsResult.ErrorKind, Is.EqualTo(ModDisableReasonKind.FieldTooLong));
		}

		[Test]
		public void RejectsWrongFieldTypesAndAbsolutePaths()
		{
			const string WrongTypeJson = @"{
				""format"": ""1"",
				""id"": ""bad_type"",
				""version"": ""1.0.0"",
				""name"": ""Bad Type"",
				""api"": ""^0.1.0""
			}";
			ModManifestParseResult typeResult = ModManifestParser.Parse(WrongTypeJson, "bad_type");
			Assert.That(typeResult.IsSuccess, Is.False);
			Assert.That(typeResult.ErrorKind, Is.EqualTo(ModDisableReasonKind.InvalidFieldType));

			const string AbsPathJson = @"{
				""format"": 1,
				""id"": ""abs_path"",
				""version"": ""1.0.0"",
				""name"": ""Abs Path"",
				""api"": ""^0.1.0"",
				""bundles"": [""/etc/passwd""]
			}";
			ModManifestParseResult absResult = ModManifestParser.Parse(AbsPathJson, "abs_path");
			Assert.That(absResult.IsSuccess, Is.False);
			Assert.That(absResult.ErrorKind, Is.EqualTo(ModDisableReasonKind.InvalidPath));
		}

		[Test]
		public void RejectsSelfReferenceInLoadAfterAndDependencies()
		{
			const string SelfLoadAfterJson = @"{
				""format"": 1,
				""id"": ""self_after"",
				""version"": ""1.0.0"",
				""name"": ""Self After"",
				""api"": ""^0.1.0"",
				""loadAfter"": [""self_after""]
			}";
			ModManifestParseResult afterResult = ModManifestParser.Parse(SelfLoadAfterJson, "self_after");
			Assert.That(afterResult.IsSuccess, Is.False);
			Assert.That(afterResult.ErrorKind, Is.EqualTo(ModDisableReasonKind.InvalidId));
			Assert.That(afterResult.ErrorMessage, Does.Contain("loadAfter"));

			const string SelfDepJson = @"{
				""format"": 1,
				""id"": ""self_dep"",
				""version"": ""1.0.0"",
				""name"": ""Self Dep"",
				""api"": ""^0.1.0"",
				""dependencies"": { ""self_dep"": ""^1.0.0"" }
			}";
			ModManifestParseResult depResult = ModManifestParser.Parse(SelfDepJson, "self_dep");
			Assert.That(depResult.IsSuccess, Is.False);
			Assert.That(depResult.ErrorKind, Is.EqualTo(ModDisableReasonKind.InvalidId));
			Assert.That(depResult.ErrorMessage, Does.Contain("dependencies"));
		}

		[TestCase("a|b")]
		[TestCase("a<b>c")]
		[TestCase("a\"b")]
		[TestCase("a*b")]
		[TestCase("a?b")]
		[TestCase("a\nb")]
		[TestCase("pack.")]
		[TestCase("pack ")]
		[TestCase("NUL")]
		[TestCase("con")]
		[TestCase("sub/pack")]
		public void RejectsInvalidCharactersReservedNamesAndSubfoldersInBundleNames(string bundleName)
		{
			string json = "{\"format\":1,\"id\":\"bad_bundle\",\"version\":\"1.0.0\",\"name\":\"Bad Bundle\",\"api\":\"^0.1.0\",\"bundles\":[\""
				+ bundleName.Replace("\"", "\\\"").Replace("\n", "\\n")
				+ "\"]}";
			ModManifestParseResult result = ModManifestParser.Parse(json, "bad_bundle");
			Assert.That(result.IsSuccess, Is.False);
			Assert.That(result.ErrorKind, Is.EqualTo(ModDisableReasonKind.InvalidPath));
		}

		[TestCase("a|b.dll")]
		[TestCase("a<b>c.dll")]
		[TestCase("a\"b.dll")]
		[TestCase("a\nb.dll")]
		[TestCase("NUL.dll")]
		[TestCase("sub/COM1.dll")]
		[TestCase("bad.dll ")]
		[TestCase("bad.dll.")]
		public void RejectsInvalidCharactersAndReservedDeviceNamesInAssemblies(string assemblyPath)
		{
			string json = "{\"format\":1,\"id\":\"bad_asm\",\"version\":\"1.0.0\",\"name\":\"Bad Asm\",\"api\":\"^0.1.0\",\"assemblies\":[\""
				+ assemblyPath.Replace("\"", "\\\"").Replace("\n", "\\n")
				+ "\"]}";
			ModManifestParseResult result = ModManifestParser.Parse(json, "bad_asm");
			Assert.That(result.IsSuccess, Is.False);
			Assert.That(result.ErrorKind, Is.EqualTo(ModDisableReasonKind.InvalidPath));
		}

		private static string BuildNestedJson(string id, int nestedLevels)
		{
			var builder = new StringBuilder();
			builder.Append("{\"format\":1,\"id\":\"");
			builder.Append(id);
			builder.Append("\",\"version\":\"1.0.0\",\"name\":\"Deep\",\"api\":\"^0.1.0\",\"extra\":");
			for (int level = 2; level <= nestedLevels; level++)
			{
				builder.Append("{\"n\":");
			}
			builder.Append("1");
			for (int level = 2; level <= nestedLevels; level++)
			{
				builder.Append("}");
			}
			builder.Append("}");
			return builder.ToString();
		}
	}
}
