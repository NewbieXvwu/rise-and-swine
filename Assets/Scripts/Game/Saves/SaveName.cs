using System;
using System.Globalization;

namespace RiseAndSwine.Saves
{
	/// <summary>
	/// The text a save key or a saved value uses for an enum member, as one of
	/// the name tables (LootCrateSaveNames and the others) spells it. A key
	/// family takes a SaveName where it used to take an enum's ToString(), so
	/// a member name cannot reach the save by accident: tools/namecheck allows
	/// `new SaveName` only in the name tables. String concatenation and
	/// string.Format write it through ToString(), as they wrote the member name.
	/// </summary>
	public readonly struct SaveName
	{
		private readonly string m_text;

		internal SaveName(string text)
		{
			m_text = text;
		}

		public override string ToString() => m_text;

		/// <summary>
		/// Enum.Parse(type, text, ignoreCase: true) on the values of one enum,
		/// with the table's text for the member names: the text is trimmed; a
		/// text that starts with a digit or a sign and parses as an int is that
		/// number, defined or not (a number too large for an int throws
		/// OverflowException); otherwise the text must equal a table name,
		/// ignoring case, or it throws ArgumentException. The one input it does
		/// not reproduce is a comma separated list of names, which Enum.Parse
		/// ORs together: the saved values it reads are split on commas first.
		/// </summary>
		internal static T Parse<T>(string text, Func<T, SaveName> nameOf) where T : struct, Enum
		{
			if (text == null)
			{
				throw new ArgumentNullException("value");
			}
			text = text.Trim();
			if (text.Length == 0)
			{
				throw new ArgumentException("Must specify valid information for parsing in the string.");
			}
			if (char.IsDigit(text[0]) || text[0] == '-' || text[0] == '+')
			{
				try
				{
					return (T)Enum.ToObject(typeof(T), int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture));
				}
				catch (FormatException)
				{
					// Not a number after all: Enum.Parse then looks for a name.
				}
			}
			foreach (T value in (T[])Enum.GetValues(typeof(T)))
			{
				if (string.Equals(nameOf(value).m_text, text, StringComparison.OrdinalIgnoreCase))
				{
					return value;
				}
			}
			throw new ArgumentException("Requested value '" + text + "' was not found.");
		}
	}
}
