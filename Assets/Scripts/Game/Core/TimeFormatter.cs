using System;
using System.Text;
using RiseAndSwine.Localization;

namespace RiseAndSwine.Core
{
	/// <summary>Formats a remaining time with its two largest units (hours and minutes, or minutes and seconds) in the current language.</summary>
	public static class TimeFormatter
	{
		public static string Format2Minutes(TimeSpan time)
		{
			sb.Remove(0, sb.Length);
			if (time.Hours > 1)
			{
				sb.Append(time.Hours);
				sb.Append(' ');
				sb.Append(hours);
				sb.Append(' ');
			}
			else if (time.Hours > 0)
			{
				sb.Append(time.Hours);
				sb.Append(' ');
				sb.Append(hour);
				sb.Append(' ');
			}
			if (time.Minutes > 1)
			{
				sb.Append(time.Minutes);
				sb.Append(' ');
				sb.Append(minutes);
			}
			else if (time.Minutes > 0)
			{
				sb.Append(time.Minutes);
				sb.Append(' ');
				sb.Append(minute);
			}
			return sb.ToString();
		}

		public static string Format2Seconds(TimeSpan time)
		{
			sb.Remove(0, sb.Length);
			if (time.Hours > 1)
			{
				sb.Append(time.Hours);
				sb.Append(' ');
				sb.Append(hours);
				sb.Append(' ');
			}
			else if (time.Hours > 0)
			{
				sb.Append(time.Hours);
				sb.Append(' ');
				sb.Append(hour);
				sb.Append(' ');
			}
			if (time.Minutes > 1)
			{
				sb.Append(time.Minutes);
				sb.Append(' ');
				sb.Append(minutes);
				sb.Append(' ');
			}
			else if (time.Minutes > 0)
			{
				sb.Append(time.Minutes);
				sb.Append(' ');
				sb.Append(minute);
				sb.Append(' ');
			}
			if (time.Seconds > 1)
			{
				sb.Append(time.Seconds);
				sb.Append(' ');
				sb.Append(seconds);
			}
			else
			{
				sb.Append(time.Seconds);
				sb.Append(' ');
				sb.Append(second);
			}
			return sb.ToString();
		}

		private static StringBuilder sb = new StringBuilder();

		private static string hour
		{
			get
			{
				return Singleton<Localizer>.Instance.Resolve("COMMON_HOUR", null).translation;
			}
		}

		private static string hours
		{
			get
			{
				return Singleton<Localizer>.Instance.Resolve("COMMON_HOURS", null).translation;
			}
		}

		private static string minute
		{
			get
			{
				return Singleton<Localizer>.Instance.Resolve("COMMON_MINUTE", null).translation;
			}
		}

		private static string minutes
		{
			get
			{
				return Singleton<Localizer>.Instance.Resolve("COMMON_MINUTES", null).translation;
			}
		}

		private static string second
		{
			get
			{
				return Singleton<Localizer>.Instance.Resolve("COMMON_SECOND", null).translation;
			}
		}

		private static string seconds
		{
			get
			{
				return Singleton<Localizer>.Instance.Resolve("COMMON_SECONDS", null).translation;
			}
		}
	}
}
