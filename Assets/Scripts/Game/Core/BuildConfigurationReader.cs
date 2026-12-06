using System.IO;
using Newtonsoft.Json;

namespace RiseAndSwine.Core
{
	// The shipped gameConfig.bytes used to be read by JsonFx. That reader matched
	// member names with exact case, skipped unknown members, left missing members
	// at their defaults and let a later duplicate overwrite an earlier one.
	// Json.NET's default binder is case-insensitive and would bind the shipped
	// "BuildTypeAppup" to BuildTypeAppUp, so every member is assigned explicitly
	// by name here. The explicit switch is also visible to IL2CPP.
	internal static class BuildConfigurationReader
	{
		internal static BuildConfiguration Read(string json)
		{
			var configuration = new BuildConfiguration();
			using (var reader = new JsonTextReader(new StringReader(json)))
			{
				reader.DateParseHandling = DateParseHandling.None;
				if (!reader.Read() || reader.TokenType != JsonToken.StartObject)
				{
					throw new JsonReaderException("gameConfig must be a JSON object.");
				}
				while (reader.Read())
				{
					if (reader.TokenType == JsonToken.EndObject)
					{
						return configuration;
					}
					if (reader.TokenType != JsonToken.PropertyName)
					{
						throw new JsonReaderException("Unexpected token in gameConfig.");
					}
					string name = (string)reader.Value;
					if (!reader.Read())
					{
						throw new JsonReaderException("Unexpected end of gameConfig.");
					}
					switch (name)
					{
						case nameof(BuildConfiguration.EnableRovioNews):
							configuration.EnableRovioNews = ReadBoolean(reader, configuration.EnableRovioNews);
							break;
						case nameof(BuildConfiguration.EnableCheats):
							configuration.EnableCheats = ReadBoolean(reader, configuration.EnableCheats);
							break;
						case nameof(BuildConfiguration.LessCheats):
							configuration.LessCheats = ReadBoolean(reader, configuration.LessCheats);
							break;
						case nameof(BuildConfiguration.EnableTrialModeSimulation):
							configuration.EnableTrialModeSimulation = ReadBoolean(reader, configuration.EnableTrialModeSimulation);
							break;
						case nameof(BuildConfiguration.SvnRevision):
							configuration.SvnRevision = ReadString(reader, configuration.SvnRevision);
							break;
						case nameof(BuildConfiguration.ApplicationVersion):
							configuration.ApplicationVersion = ReadString(reader, configuration.ApplicationVersion);
							break;
						case nameof(BuildConfiguration.BuildTypeChina):
							configuration.BuildTypeChina = ReadBoolean(reader, configuration.BuildTypeChina);
							break;
						case nameof(BuildConfiguration.BuildTypeAppUp):
							configuration.BuildTypeAppUp = ReadBoolean(reader, configuration.BuildTypeAppUp);
							break;
						case nameof(BuildConfiguration.BuildTypeHD):
							configuration.BuildTypeHD = ReadBoolean(reader, configuration.BuildTypeHD);
							break;
						case nameof(BuildConfiguration.BuildTypeContentLimited):
							configuration.BuildTypeContentLimited = ReadBoolean(reader, configuration.BuildTypeContentLimited);
							break;
						case nameof(BuildConfiguration.DevelopmentBuild):
							configuration.DevelopmentBuild = ReadBoolean(reader, configuration.DevelopmentBuild);
							break;
						case nameof(BuildConfiguration.ScriptDebugging):
							configuration.ScriptDebugging = ReadBoolean(reader, configuration.ScriptDebugging);
							break;
						default:
							reader.Skip();
							break;
					}
				}
				throw new JsonReaderException("Unexpected end of gameConfig.");
			}
		}

		private static bool ReadBoolean(JsonTextReader reader, bool fallback)
		{
			if (reader.TokenType == JsonToken.Boolean)
			{
				return (bool)reader.Value;
			}
			if (reader.TokenType == JsonToken.StartObject || reader.TokenType == JsonToken.StartArray)
			{
				reader.Skip();
			}
			return fallback;
		}

		private static string ReadString(JsonTextReader reader, string fallback)
		{
			if (reader.TokenType == JsonToken.String)
			{
				return (string)reader.Value;
			}
			if (reader.TokenType == JsonToken.Null)
			{
				return null;
			}
			if (reader.TokenType == JsonToken.StartObject || reader.TokenType == JsonToken.StartArray)
			{
				reader.Skip();
			}
			return fallback;
		}
	}
}
