#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Replay;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Edit mode checks of the names the replay tools give parts since they
	/// read resource IDs (I2-5g of the resource IDs note), for SimNameTests,
	/// which lives in an asmdef and calls these through reflection. Each check
	/// compares the new code with a copy of the code it replaced, run on the
	/// same input in the same process: the enum's ToString() for a name, and
	/// SimHost.ParseEnum over the part enum for an action's part. Each check
	/// returns what went wrong, or null.
	/// </summary>
	public static class SimNameTestSupport
	{
		private const string GameDataPath = "Assets/ScriptableObject/GameData.asset";

		// A grid cell for the part ids, negative on one axis.
		private const int CoordX = -3;
		private const int CoordY = 7;

		// A number token, which an action refuses whatever it names.
		private const int PigNumber = 10;

		// The part enum, by reflection: new code must not name the enum
		// (tools/namecheck, known-part-type-uses.txt).
		private static readonly Type s_partType = typeof(LegacyPartIds.Row).GetProperty(nameof(LegacyPartIds.Row.LegacyType))?.PropertyType is { IsEnum: true } partType
			? partType
			: throw new InvalidOperationException("LegacyPartIds.Row.LegacyType is missing or not the part enum; update SimNameTestSupport");

		// Numbers no member has, beside every member (MAX included).
		private static readonly int[] s_undefinedParts = { -1, 99, int.MaxValue, int.MinValue };

		// Action texts that are not member names, or members in other forms.
		private static readonly string[] s_otherPartTexts =
		{
			" Bellows ", "bellows", "BELLOWS", "10", "+10", "-1", "0x0A", "Bellows, Fan", "Bogus", string.Empty, " ",
			"rs:", "Bellows:", ":bellows",
		};

		// Resource IDs in an action: parts of the registry, a table row without
		// a prefab (Basket), and IDs no part has.
		private static readonly string[] s_partIdTexts = { "rs:bellows", "rs:pig", "rs:basket", "rs:max", "rs:Bellows", "mod:part" };

		/// <summary>
		/// For every part value: a blueprint's part name is the enum's
		/// ToString(), a number no member has included; and for every value
		/// with an ID (Unknown is None), the name of the part's ID and the id
		/// of a part with that value are what ToString() gave. A mod's part is
		/// named by its full ID, without an error.
		/// </summary>
		public static string CheckPartNames()
		{
			List<string> errors = new List<string>();
			GameObject host = EditorUtility.CreateGameObjectWithHideFlags("SimNameTest", HideFlags.HideAndDontSave, typeof(BasePart));
			try
			{
				BasePart part = host.GetComponent<BasePart>();
				part.m_coordX = CoordX;
				part.m_coordY = CoordY;
				foreach (int value in Values())
				{
					string expected = Enum.ToObject(s_partType, value).ToString();
					if (SimIds.BlueprintPartName(value) != expected)
					{
						errors.Add($"{expected}: BlueprintPartName gives {SimIds.BlueprintPartName(value)}");
					}
					if (!HasId(value))
					{
						continue;
					}
					if (SimIds.PartName(LegacyPartIds.ToId(value)) != expected)
					{
						errors.Add($"{expected}: PartName gives {SimIds.PartName(LegacyPartIds.ToId(value))}");
					}
					s_partIdField.SetValue(part, LegacyPartIds.ToId(value));
					foreach (bool isProto in new[] { true, false })
					{
						// The id format the replaced code wrote with the enum.
						string expectedId = $"{(isProto ? "proto" : "part")}:{part.m_coordX},{part.m_coordY}:{Enum.ToObject(s_partType, value)}";
						if (SimIds.PartId(part, isProto) != expectedId)
						{
							errors.Add($"{expected}: PartId gives {SimIds.PartId(part, isProto)}, not {expectedId}");
						}
					}
				}
			}
			finally
			{
				Object.DestroyImmediate(host);
			}
			ResourceId modPart = ResourceId.Parse("mod:part");
			if (SimIds.PartName(modPart) != "mod:part")
			{
				errors.Add($"mod:part: PartName gives {SimIds.PartName(modPart)}");
			}
			return Report(errors);
		}

		/// <summary>
		/// An action's part, parsed by SimAttempt.ParsePart, is what
		/// SimHost.ParseEnum over the part enum gave for every text that is not
		/// a resource ID: the same member's name, or the same error. Each gadget
		/// button of the flight menu prefab matches a parsed name exactly when
		/// its stored enum value equalled the parsed value, as the run bar
		/// matched it. A resource ID of a registry part is that part's name;
		/// any other resource ID is refused.
		/// </summary>
		public static string CheckActionParts(Object flightMenu)
		{
			List<string> errors = new List<string>();
			MethodInfo parseEnum = typeof(SimHost).GetMethod(nameof(SimHost.ParseEnum), BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(s_partType);
			GadgetButton[] buttons = ((GameObject)flightMenu).GetComponentsInChildren<GadgetButton>(true);
			if (buttons.Length == 0)
			{
				errors.Add($"{flightMenu.name} has no gadget buttons");
			}
			List<JToken> tokens = Enum.GetNames(s_partType).Concat(s_otherPartTexts).Select(text => (JToken)new JValue(text)).ToList();
			tokens.Add(JValue.CreateNull());
			tokens.Add(null);
			tokens.Add(new JValue(PigNumber));
			foreach (JToken token in tokens)
			{
				string label = token == null ? "(none)" : token.ToString(Newtonsoft.Json.Formatting.None);
				(object parsed, string refused) = Outcome(() => Invoke(parseEnum, token, "type"));
				(object name, string nameRefused) = Outcome(() => SimAttempt.ParsePart(token, "type"));
				if (refused != nameRefused || refused == null && parsed.ToString() != (string)name)
				{
					errors.Add($"{label}: ParseEnum gives {parsed ?? refused}, ParsePart {name ?? nameRefused}");
					continue;
				}
				if (refused != null)
				{
					continue;
				}
				int value = Convert.ToInt32(parsed, CultureInfo.InvariantCulture);
				foreach (GadgetButton button in buttons)
				{
					bool before = Convert.ToInt32(button.m_partType, CultureInfo.InvariantCulture) == value;
					bool after = SimIds.PartName(button.Id) == (string)name;
					if (before != after)
					{
						errors.Add($"{label}: {button.name} matched {before} with the enum and {after} by name");
					}
				}
			}
			WithRegistry(() =>
			{
				foreach (string text in s_partIdTexts)
				{
					(object name, string refused) = Outcome(() => SimAttempt.ParsePart(new JValue(text), "type"));
					bool known = ResourceId.TryParse(text, out ResourceId id) && PartRegistry.Parts.TryGet(id, out _);
					if (known ? (string)name != SimIds.PartName(id) : refused == null)
					{
						errors.Add($"{text}: ParsePart gives {name ?? refused}");
					}
				}
			});
			return Report(errors);
		}

		// The part's ID as a prefab stores it (I2-7a).
		private static readonly FieldInfo s_partIdField = typeof(BasePart).GetField("m_partId", BindingFlags.Instance | BindingFlags.NonPublic);

		// What a parse gives, or the message it refused the text with.
		private static (object Value, string Refused) Outcome(Func<object> parse)
		{
			try
			{
				return (parse(), null);
			}
			catch (InvalidOperationException exception)
			{
				return (null, exception.Message);
			}
		}

		private static object Invoke(MethodInfo method, params object[] arguments)
		{
			try
			{
				return method.Invoke(null, arguments);
			}
			catch (TargetInvocationException exception) when (exception.InnerException != null)
			{
				System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
				throw;
			}
		}

		// Runs check with the registry of the GameData asset, then puts back the
		// registry the Editor had and destroys the definitions it made.
		private static void WithRegistry(Action check)
		{
			GameData gameData = AssetDatabase.LoadAssetAtPath<GameData>(GameDataPath);
			if (gameData == null)
			{
				throw new InvalidOperationException(GameDataPath + " was not found");
			}
			Registry<PartDefinition> parts = PartRegistry.Build(gameData);
			(GameData Source, Registry<PartDefinition> Parts) previous = PartRegistry.Swap(gameData, parts);
			try
			{
				check();
			}
			finally
			{
				PartRegistry.Swap(previous.Source, previous.Parts);
				foreach (PartDefinition definition in parts.All)
				{
					Object.DestroyImmediate(definition);
				}
			}
		}

		private static IEnumerable<int> Values()
		{
			return Enum.GetValues(s_partType).Cast<object>().Select(value => Convert.ToInt32(value, CultureInfo.InvariantCulture)).Concat(s_undefinedParts);
		}

		// Unknown (None) and every row of the table: the values a part can hold.
		private static bool HasId(int value)
		{
			return value == 0 || LegacyPartIds.InLegacyOrder.Any(row => row.Integer == value);
		}

		private static string Report(List<string> errors)
		{
			return errors.Count == 0 ? null : string.Join("\n", errors);
		}
	}
}
#endif
