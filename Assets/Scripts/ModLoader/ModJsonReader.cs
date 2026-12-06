using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RiseAndSwine.ModLoader
{
	internal enum ModJsonReadFailure
	{
		None = 0,
		SymlinkNotAllowed = 1,
		ReadError = 2,
		TooLarge = 3,
		TooDeep = 4,
		InvalidJson = 5,
		InvalidPath = 6,
	}

	internal static class ModJsonReader
	{
		private static readonly byte[] s_utf8Bom = { 0xEF, 0xBB, 0xBF };

		private static readonly Encoding s_strictUtf8 = new UTF8Encoding(
			encoderShouldEmitUTF8Identifier: false,
			throwOnInvalidBytes: true);

		private static readonly JsonLoadSettings s_loadSettings = new JsonLoadSettings
		{
			CommentHandling = CommentHandling.Ignore,
			DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
		};

		public static bool TryReadBoundedUtf8File(
			string path,
			int maxBytes,
			string label,
			out string jsonText,
			out ModJsonReadFailure failure,
			out string error)
		{
			jsonText = null;
			failure = ModJsonReadFailure.None;
			error = null;

			if (!ModPathSafety.TryHasReparsePoint(path, out bool isSymlink, out ModDisableReasonKind attrKind, out string attrError))
			{
				failure = attrKind == ModDisableReasonKind.InvalidPath
					? ModJsonReadFailure.InvalidPath
					: ModJsonReadFailure.ReadError;
				error = attrError;
				return false;
			}
			if (isSymlink)
			{
				failure = ModJsonReadFailure.SymlinkNotAllowed;
				error = label + " file '" + path + "' must not be a symbolic link.";
				return false;
			}
			if (Directory.Exists(path))
			{
				failure = ModJsonReadFailure.ReadError;
				error = "Expected " + label + " file at '" + path + "', found a directory.";
				return false;
			}
			if (!File.Exists(path))
			{
				failure = ModJsonReadFailure.ReadError;
				error = label + " file '" + path + "' does not exist.";
				return false;
			}

			try
			{
				using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
				{
					if (stream.CanSeek && stream.Length > maxBytes)
					{
						failure = ModJsonReadFailure.TooLarge;
						error = label + " exceeds maximum size of " + maxBytes + " bytes.";
						return false;
					}

					byte[] buffer = new byte[maxBytes + 1];
					int totalRead = 0;
					while (totalRead < buffer.Length)
					{
						int bytesRead = stream.Read(buffer, totalRead, buffer.Length - totalRead);
						if (bytesRead == 0)
						{
							break;
						}
						totalRead += bytesRead;
					}

					if (totalRead > maxBytes)
					{
						failure = ModJsonReadFailure.TooLarge;
						error = label + " exceeds maximum size of " + maxBytes + " bytes.";
						return false;
					}

					jsonText = DecodeStrictUtf8(buffer, totalRead);
					return true;
				}
			}
			catch (DecoderFallbackException ex)
			{
				failure = ModJsonReadFailure.InvalidJson;
				error = label + " file '" + path + "' is not valid UTF-8: " + ex.Message;
				return false;
			}
			catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException)
			{
				failure = ModJsonReadFailure.InvalidPath;
				error = "Invalid " + label.ToLowerInvariant() + " path '" + path + "': " + ex.Message;
				return false;
			}
			catch (UnauthorizedAccessException ex)
			{
				failure = ModJsonReadFailure.ReadError;
				error = "Access denied reading " + label.ToLowerInvariant() + " '" + path + "': " + ex.Message;
				return false;
			}
			catch (IOException ex)
			{
				failure = ModJsonReadFailure.ReadError;
				error = "I/O error reading " + label.ToLowerInvariant() + " '" + path + "': " + ex.Message;
				return false;
			}
		}

		public static bool TryParseBoundedObject(
			string json,
			int maxBytes,
			int maxDepth,
			string label,
			out JObject root,
			out ModJsonReadFailure failure,
			out string error)
		{
			root = null;
			failure = ModJsonReadFailure.None;
			error = null;

			if (json == null)
			{
				failure = ModJsonReadFailure.InvalidJson;
				error = label + " JSON must not be null.";
				return false;
			}

			if (Encoding.UTF8.GetByteCount(json) > maxBytes)
			{
				failure = ModJsonReadFailure.TooLarge;
				error = label + " exceeds maximum size of " + maxBytes + " bytes.";
				return false;
			}

			try
			{
				using (var stringReader = new StringReader(json))
				using (var reader = new JsonTextReader(stringReader))
				{
					reader.DateParseHandling = DateParseHandling.None;
					reader.FloatParseHandling = FloatParseHandling.Double;
					reader.MaxDepth = maxDepth;

					if (!ReadNextContentToken(reader))
					{
						failure = ModJsonReadFailure.InvalidJson;
						error = label + " JSON is empty.";
						return false;
					}
					if (reader.TokenType != JsonToken.StartObject)
					{
						failure = ModJsonReadFailure.InvalidJson;
						error = label + " JSON root must be an object.";
						return false;
					}

					root = JObject.Load(reader, s_loadSettings);
					if (ReadNextContentToken(reader))
					{
						failure = ModJsonReadFailure.InvalidJson;
						error = label + " JSON has unexpected trailing content.";
						root = null;
						return false;
					}
					return true;
				}
			}
			catch (JsonReaderException ex)
			{
				failure = IsDepthExceeded(ex)
					? ModJsonReadFailure.TooDeep
					: ModJsonReadFailure.InvalidJson;
				error = ex.Message;
				return false;
			}
			catch (JsonException ex)
			{
				failure = ModJsonReadFailure.InvalidJson;
				error = ex.Message;
				return false;
			}
		}

		public static List<string> CollectUnknownFieldWarnings(
			JObject root,
			HashSet<string> knownFields,
			string subject)
		{
			var unknownNames = new List<string>();
			foreach (JProperty property in root.Properties())
			{
				if (!knownFields.Contains(property.Name))
				{
					unknownNames.Add(property.Name);
				}
			}
			if (unknownNames.Count == 0)
			{
				return new List<string>();
			}
			unknownNames.Sort(StringComparer.Ordinal);
			var warnings = new List<string>(unknownNames.Count);
			for (int index = 0; index < unknownNames.Count; index++)
			{
				warnings.Add("Unknown " + subject + " field '" + unknownNames[index] + "'.");
			}
			return warnings;
		}

		public static bool TryReadFormatVersion(
			JObject root,
			int supportedFormat,
			string subject,
			string idDetail,
			out int format,
			out bool isTooNew,
			out bool isInvalidType,
			out string error)
		{
			format = 0;
			isTooNew = false;
			isInvalidType = false;
			error = null;

			if (!root.TryGetValue("format", StringComparison.Ordinal, out JToken token))
			{
				error = "Missing required integer field 'format'.";
				return false;
			}
			if (token.Type != JTokenType.Integer)
			{
				isInvalidType = true;
				error = "Field 'format' must be an integer.";
				return false;
			}

			object rawValue = ((JValue)token).Value;
			if (rawValue is BigInteger bigValue)
			{
				if (bigValue <= 0)
				{
					error = subject + " format must be a positive integer.";
					return false;
				}
				if (bigValue > supportedFormat)
				{
					isTooNew = true;
					error = subject + " format " + bigValue + (idDetail ?? string.Empty)
						+ " requires updating the game (supported format: " + supportedFormat + ").";
					return false;
				}
				format = (int)bigValue;
				return true;
			}

			long longValue = Convert.ToInt64(rawValue);
			if (longValue <= 0)
			{
				error = subject + " format must be a positive integer.";
				return false;
			}
			if (longValue > supportedFormat)
			{
				isTooNew = true;
				error = subject + " format " + longValue + (idDetail ?? string.Empty)
					+ " requires updating the game (supported format: " + supportedFormat + ").";
				return false;
			}
			format = (int)longValue;
			return true;
		}

		public static void WriteAtomicUtf8(string path, string content)
		{
			string directory = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(directory))
			{
				Directory.CreateDirectory(directory);
			}
			string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
			try
			{
				byte[] bytes = s_strictUtf8.GetBytes(content ?? string.Empty);
				using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
				{
					stream.Write(bytes, 0, bytes.Length);
					// Flush to disk before replacing so a sudden power loss cannot leave a zero-length JSON file.
					stream.Flush(flushToDisk: true);
				}
				if (File.Exists(path))
				{
					File.Replace(tempPath, path, null);
				}
				else
				{
					File.Move(tempPath, path);
				}
			}
			catch
			{
				try
				{
					if (File.Exists(tempPath))
					{
						File.Delete(tempPath);
					}
				}
				catch
				{
				}
				throw;
			}
		}

		private static string DecodeStrictUtf8(byte[] buffer, int length)
		{
			int offset = 0;
			if (length >= s_utf8Bom.Length)
			{
				bool hasBom = true;
				for (int index = 0; index < s_utf8Bom.Length; index++)
				{
					if (buffer[index] != s_utf8Bom[index])
					{
						hasBom = false;
						break;
					}
				}
				if (hasBom)
				{
					offset = s_utf8Bom.Length;
				}
			}
			return s_strictUtf8.GetString(buffer, offset, length - offset);
		}

		private static bool ReadNextContentToken(JsonTextReader reader)
		{
			while (reader.Read())
			{
				if (reader.TokenType != JsonToken.Comment)
				{
					return true;
				}
			}
			return false;
		}

		private static bool IsDepthExceeded(JsonReaderException exception)
		{
			// Relies on Newtonsoft.Json 13.x's "MaxDepth of <N> has been exceeded" wording
			// because JsonReaderException does not expose a separate error code.
			return exception.Message != null
				&& exception.Message.IndexOf("MaxDepth", StringComparison.Ordinal) >= 0;
		}
	}
}
