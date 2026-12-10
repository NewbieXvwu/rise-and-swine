using System;
using System.Collections.Generic;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Core
{
	public class TimeManager : Singleton<TimeManager>
	{
		// Seconds that must pass after a server time check before another.
		private const float MAX_UPDATE_RATE = 5f;

		// Seconds are counted from the Unix epoch, 1 January 1970 UTC.
		private const int UnixEpochYear = 1970;

		public TimeManager()
		{
		}

		public event OnInitializeHandler OnInitialize;

		private bool HasTime
		{
			get
			{
				return lastServerTime > 0 && lastServerTimeCheck > 0f;
			}
		}

		private bool CanUpdate
		{
			get
			{
				return (float)Singleton<TimeManager>.Instance.TimeFromStart.TotalSeconds - lastServerTimeCheck > MAX_UPDATE_RATE;
			}
		}

		public bool Initialized
		{
			get
			{
				return initialized;
			}
		}

		public TimeSpan TimeFromStart
		{
			get
			{
				return new TimeSpan(0, 0, (int)(TimeManager.realtimeSinceStartup - sessionStart));
			}
		}

		public DateTime CurrentTime
		{
			get
			{
				return DateTime.Now;
			}
		}

		public DateTime ServerTime
		{
			get
			{
				return DateTime.Now;
			}
		}

		public int CurrentEpochTime
		{
			get
			{
				return (int)DateTimeOffset.Now.ToUnixTimeSeconds();
			}
		}

		public static double realtimeSinceStartup
		{
			get
			{
				return TimeManager.m_realtimeSinceStartup;
			}
		}

		private void Awake()
		{
			SetAsPersistant();
			sessionStart = TimeManager.realtimeSinceStartup;
			timers = new Dictionary<string, Timer>();
			lastServerTime = -1;
			lastServerTimeCheck = -1f;
			EventManager.Connect(this, new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		private void OnPlayerChanged(PlayerChangedEvent data)
		{
			initialized = false;
			sessionStart = TimeManager.realtimeSinceStartup;
			timers = new Dictionary<string, Timer>();
			lastServerTime = -1;
			lastServerTimeCheck = -1f;
		}

		private void Initialize()
		{
			if (initialized)
			{
				return;
			}
			string[] timerIds = GameProgress.GetTimerIds();
			for (int i = 0; i < timerIds.Length; i++)
			{
				if (!timers.ContainsKey(timerIds[i]))
				{
					timers.Add(timerIds[i], new Timer(timerIds[i], TimeManager.ConvertSeconds2DateTime(GameProgress.GetTimerData(timerIds[i])), null, this));
				}
			}
			initialized = true;
			if (OnInitialize != null)
			{
				OnInitialize();
			}
		}

		private void Update()
		{
			TimeManager.m_realtimeSinceStartup += (double)Time.unscaledDeltaTime;
			if (!HasTime && !timePending && CanUpdate)
			{
				timePending = true;
				ServerTimeSuccessfullCallback((ulong)lastServerTime);
			}
			else if (HasTime)
			{
				UpdateTimers();
			}
		}

		private void UpdateTimers()
		{
			Action action = null;
			Action action2 = null;
			foreach (string key in timers.Keys)
			{
				Timer timer = timers[key];
				if (timer.Check())
				{
					action += new Action(timer.Fire);
					action2 += new Action(timer.SetRemoved);
				}
			}
			if (action != null || action2 != null)
			{
				action2();
				SaveTimers();
				action();
			}
		}

		private void SaveTimers()
		{
			List<string> list = new List<string>();
			List<string> savedTimerIds = new List<string>();
			foreach (string text in timers.Keys)
			{
				if (timers[text].Remove)
				{
					list.Add(text);
				}
				else
				{
					savedTimerIds.Add(text);
				}
			}
			for (int i = 0; i < list.Count; i++)
			{
				timers.Remove(list[i]);
				GameProgress.RemoveTimerData(list[i]);
			}
			GameProgress.SetTimerIds(savedTimerIds.ToArray());
			for (int j = 0; j < savedTimerIds.Count; j++)
			{
				GameProgress.SetTimerData(savedTimerIds[j], TimeManager.ConvertDateTime2Seconds(timers[savedTimerIds[j]].Date));
			}
		}

		private void ServerTimeSuccessfullCallback(ulong currentTime)
		{
			lastServerTimeCheck = (float)Singleton<TimeManager>.Instance.TimeFromStart.TotalSeconds;
			lastServerTime = (int)currentTime;
			timePending = false;
			if (!initialized)
			{
				Initialize();
			}
		}

		public void Subscribe([SaveKey] string id, OnTimedOut onTimedOut)
		{
			if (timers.ContainsKey(id))
			{
				timers[id].onTimedOut += onTimedOut;
			}
		}

		public void Unsubscribe([SaveKey] string id, OnTimedOut onTimedOut)
		{
			if (timers.ContainsKey(id))
			{
				timers[id].onTimedOut -= onTimedOut;
			}
		}

		public bool HasTimer([SaveKey] string id)
		{
			return timers.ContainsKey(id);
		}

		public float TimeLeft([SaveKey] string id)
		{
			if (!timers.ContainsKey(id))
			{
				return -1f;
			}
			return timers[id].TimeLeft;
		}

		public void CreateTimer([SaveKey] string id, DateTime time, OnTimedOut onTimedOut)
		{
			timers.Add(id, new Timer(id, time, onTimedOut, this));
			SaveTimers();
		}

		public void RemoveTimer([SaveKey] string id)
		{
			timers[id].SetRemoved();
			SaveTimers();
		}

		public void RemoveAllTimers()
		{
			foreach (string key in timers.Keys)
			{
				timers[key].SetRemoved();
			}
			SaveTimers();
		}

		private int GetTimeOffset()
		{
			if (GameProgress.HasKey(ProgressKeys.TimeOffset, GameProgress.Location.Local, null))
			{
				return GameProgress.GetInt(ProgressKeys.TimeOffset, 0, GameProgress.Location.Local, null);
			}
			int timeOffsetSeconds = (int)DateTime.Now.Subtract(ServerTime).TotalSeconds;
			GameProgress.SetInt(ProgressKeys.TimeOffset, timeOffsetSeconds, GameProgress.Location.Local);
			return timeOffsetSeconds;
		}

		public static DateTime ConvertSeconds2DateTime(int seconds)
		{
			DateTime dateTime = new DateTime(UnixEpochYear, 1, 1, 0, 0, 0, DateTimeKind.Utc);
			return dateTime.AddSeconds((double)seconds);
		}

		public static int ConvertDateTime2Seconds(DateTime date)
		{
			double value = date.Subtract(new DateTime(UnixEpochYear, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
#if !UNITY_WEBGL
			return (int)value;
#else
	        try
	        {
	                return Convert.ToInt32(value);
	        }
	        catch (OverflowException ex)
	        {
	                return int.MinValue;
	        }
#endif
		}

		private double sessionStart;

		private Dictionary<string, Timer> timers;

		private bool timePending;

		private int lastServerTime;

		private int offset;

		private float lastServerTimeCheck;

		private bool initialized;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			TimeManager.m_realtimeSinceStartup = 0.0;
		}

		private static double m_realtimeSinceStartup;

		private class Timer
		{
			// Seconds between two server checks of a timed-out timer. A new
			// timer starts one interval in the past, so it may check at once.
			private const float CHECK_INTERVAL = 60f;

			public Timer(string id, DateTime time, OnTimedOut onTimedOut, TimeManager timeMan)
			{
				confirmed = false;
				confirming = false;
				lastCheck = -CHECK_INTERVAL;
				this.id = id;
				this.time = (float)time.Subtract(timeMan.CurrentTime).TotalSeconds;
				inited = (float)timeMan.TimeFromStart.TotalSeconds;
				if (onTimedOut != null)
				{
					this.onTimedOut = (OnTimedOut)Delegate.Combine(this.onTimedOut, onTimedOut);
				}
				date = time;
				fired = false;
			}

			public event OnTimedOut onTimedOut;

			public bool Fired
			{
				get
				{
					return fired;
				}
			}

			public bool Remove
			{
				get
				{
					return remove;
				}
			}

			public float FireTime
			{
				get
				{
					return time;
				}
			}

			public float TimeLeft
			{
				get
				{
					return inited + time - (float)Singleton<TimeManager>.Instance.TimeFromStart.TotalSeconds;
				}
			}

			public DateTime Date
			{
				get
				{
					return date;
				}
			}

			private bool CanCheck
			{
				get
				{
					return TimeManager.realtimeSinceStartup - (double)lastCheck > CHECK_INTERVAL;
				}
			}

			public bool Check()
			{
				if (TimeLeft < 0f && !confirming && !confirmed && CanCheck)
				{
					confirming = true;
					OnServerTimeSuccessfull(0u);
				}
				return !fired && onTimedOut != null && TimeLeft < 0f && confirmed;
			}

			public void Fire()
			{
				if (onTimedOut != null)
				{
					onTimedOut((int)(time - (float)Singleton<TimeManager>.Instance.TimeFromStart.TotalSeconds));
					fired = true;
				}
			}

			public void SetRemoved()
			{
				remove = true;
			}

			private void OnServerTimeSuccessfull(ulong serverTime)
			{
				DateTime t = DateTime.Now;
				confirmed = (t >= date);
				lastCheck = (float)TimeManager.realtimeSinceStartup;
				confirming = false;
			}

			private void OnServerTimeUnsuccessfull(int errorCode, string message)
			{
				lastCheck = (float)TimeManager.realtimeSinceStartup;
				confirming = false;
			}

			public const string DATE = "date";

			public string id;

			public DateTime date;

			private bool fired;

			private bool remove;

			private bool confirming;

			private bool confirmed;

			private float time;

			private float inited;

			private float lastCheck;
		}
	}
}
